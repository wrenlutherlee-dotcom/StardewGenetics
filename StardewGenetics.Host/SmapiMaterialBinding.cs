using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>物品身份解析与受保护的单物品写入；调用方负责主机事务及恢复。</summary>
internal static class SmapiMaterialBinding
{
    internal const string Key=HostGeneBank.MaterialBindingKey;
    internal static MaterialBindingResult Resolve(Item item,string saveId,
        Func<string,TrackedMaterial?> find,string? speciesId=null,GeneticMaterialKind? kind=null)
    {
        var raw=item.modData.TryGetValue(Key,out var value)?value:null;
        return MaterialBindingCodec.Resolve(raw,saveId,item.Stack,find,speciesId,kind);
    }
    /// <summary>仅在实体状态仍匹配且候选权威记录有效时写入身份；不提交核心事务。</summary>
    internal static bool TryBind(Item item,string saveId,string materialId,int expectedQuantity,
        string expectedFingerprint,string? expectedRaw,Func<string,TrackedMaterial?> find,
        string speciesId,GeneticMaterialKind kind)
    {
        if(!StardewModdingAPI.Context.IsMainPlayer||item.Stack!=expectedQuantity||
            string.IsNullOrWhiteSpace(speciesId)||string.IsNullOrWhiteSpace(materialId)||
            string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(expectedFingerprint))return false;
        var raw=item.modData.TryGetValue(Key,out var value)?value:null;
        if(raw!=expectedRaw||SmapiItemFingerprint.Compute(item)!=expectedFingerprint)return false;
        // 不覆盖损坏、跨存档或其他身份；身份替换必须由后续专用事务处理。
        var encoded=MaterialBindingCodec.Encode(new(1,saveId,materialId));
        if(raw!=null&&raw!=encoded)return false;
        if(MaterialBindingCodec.Resolve(encoded,saveId,item.Stack,find,speciesId,kind).Status
            !=MaterialBindingStatus.Resolved)return false;
        item.modData[Key]=encoded;
        return true;
    }

    /// <summary>仅撤销本次写入的精确身份；若物品或绑定已变化则拒绝回滚。</summary>
    internal static bool TryRollbackNewBinding(Item item,string saveId,string materialId,
        string? expectedRaw,string expectedFingerprint)
    {
        var encoded=MaterialBindingCodec.Encode(new(1,saveId,materialId));
        var raw=item.modData.TryGetValue(Key,out var value)?value:null;
        if(raw==expectedRaw)
            return SmapiItemFingerprint.Compute(item)==expectedFingerprint;
        if(raw!=encoded)return false;
        item.modData.Remove(Key);
        return SmapiItemFingerprint.Compute(item)==expectedFingerprint;
    }
}
