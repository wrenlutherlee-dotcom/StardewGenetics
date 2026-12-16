using StardewGenetics.Core.Transactions;
using System.Xml;
using System.Xml.Linq;

namespace StardewGenetics.Host;

/// <summary>检查点来源选择与暂存校验，不依赖游戏对象。</summary>
internal static class HostCheckpointStorage
{
    internal static string? Select(string saveId,bool embedded,string? value,Func<string?> readLegacy)
    {
        var selected=embedded?value:readLegacy();
        if(!embedded&&selected==null)return null;
        Validate(saveId,selected);
        return selected;
    }

    internal static void Stage(string saveId,string checkpoint,Action<string> write,Func<string?> read)
    {
        Validate(saveId,checkpoint);
        write(checkpoint);
        if(!string.Equals(checkpoint,read(),StringComparison.Ordinal))
            throw new InvalidOperationException("Embedded checkpoint staging failed.");
    }

    /// <summary>只读验证实际主存档中主机玩家的内嵌检查点及本次唯一保存标记。</summary>
    internal static bool MatchesSavedCheckpoint(Stream stream,string checkpointKey,string checkpoint,
        string confirmationKey,string confirmation,string? additionalKey=null,string? additionalValue=null)
    {
        ArgumentNullException.ThrowIfNull(stream);
        if(string.IsNullOrWhiteSpace(checkpointKey)||string.IsNullOrEmpty(checkpoint)||
            string.IsNullOrWhiteSpace(confirmationKey)||string.IsNullOrWhiteSpace(confirmation)||
            checkpointKey==confirmationKey||
            (additionalKey!=null&&(string.IsNullOrWhiteSpace(additionalKey)||
                additionalKey==checkpointKey||additionalKey==confirmationKey))||
            (additionalKey==null&&additionalValue!=null))return false;
        try
        {
            using var reader=XmlReader.Create(stream,new XmlReaderSettings
            {
                DtdProcessing=DtdProcessing.Prohibit,
                XmlResolver=null,
                CloseInput=false
            });
            if(reader.MoveToContent()!=XmlNodeType.Element||reader.Depth!=0||reader.Name!="SaveGame")
                return false;
            bool playerFound=false;
            bool matched=false;
            // 只加载主玩家子树；继续读取直到文件结尾，拒绝包含有效字段但被截断的存档。
            while(reader.Read())
            {
                if(reader.NodeType!=XmlNodeType.Element||reader.Depth!=1||reader.Name!="player")continue;
                if(playerFound)return false;
                playerFound=true;
                using var playerReader=reader.ReadSubtree();
                var player=XElement.Load(playerReader);
                var modData=player.Elements("modData").SingleOrDefault();
                if(modData==null)return false;
                bool Matches(string key,string? expected)
                {
                    var pairs=modData.Elements("item").Where(item=>
                        item.Elements("key").Elements("string").Any(value=>value.Value==key)).ToArray();
                    if(expected==null)return pairs.Length==0;
                    return pairs.Length==1&&pairs[0].Elements("key").Count()==1&&
                        pairs[0].Elements("key").Elements("string").Count()==1&&
                        pairs[0].Elements("value").Count()==1&&
                        pairs[0].Elements("value").Elements("string").Count()==1&&
                        pairs[0].Elements("value").Elements("string").Single().Value==expected;
                }
                matched=Matches(checkpointKey,checkpoint)&&Matches(confirmationKey,confirmation)&&
                    (additionalKey==null||Matches(additionalKey,additionalValue));
            }
            return playerFound&&matched;
        }
        catch(XmlException){return false;}
        catch(InvalidOperationException){return false;}
        catch(IOException){return false;}
    }

    private static void Validate(string saveId,string? checkpoint)
    {
        if(string.IsNullOrWhiteSpace(checkpoint)||
            !TransactionCheckpointCodec.TryDecode(checkpoint,out var decoded)||decoded==null||
            decoded.State.SaveId!=saveId)
            throw new InvalidDataException("Invalid genetics checkpoint or save identity.");
    }
}
