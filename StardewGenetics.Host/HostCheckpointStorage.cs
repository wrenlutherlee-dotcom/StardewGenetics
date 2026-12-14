using StardewGenetics.Core.Transactions;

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

    private static void Validate(string saveId,string? checkpoint)
    {
        if(string.IsNullOrWhiteSpace(checkpoint)||
            !TransactionCheckpointCodec.TryDecode(checkpoint,out var decoded)||decoded==null||
            decoded.State.SaveId!=saveId)
            throw new InvalidDataException("Invalid genetics checkpoint or save identity.");
    }
}
