using StardewValley;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>已装载单等位基因承载物物品的绑定读写与核验；复用 Core 版本化绑定编解码，不接触事务或持久化</summary>
internal static class SmapiInheritanceCarrierBinding
{
    internal const string Key=HostEngineeringKeys.CarrierBinding;

    internal static bool HasBinding(Item? item)=>item?.modData.ContainsKey(Key)==true;

    internal static InheritanceCarrierBindingResult Resolve(Item item,string saveId,
        Func<string,TrackedCarrier?> find,string? resourceId=null,string? payloadFingerprint=null)
    {
        string? raw=item.modData.TryGetValue(Key,out var value)?value:null;
        return InheritanceCarrierBindingCodec.Resolve(raw,saveId,item.Stack,find,resourceId,payloadFingerprint);
    }

    /// <summary>仅在实体数量/指纹/原绑定保持精确一致且候选载体有效时写入身份绑定；不提交核心或事务</summary>
    internal static bool TryBind(Item item,string saveId,string carrierId,int expectedQuantity,
        string expectedFingerprint,string? expectedRaw,Func<string,TrackedCarrier?>? find,
        string resourceId,InheritanceDefinitionRegistry? inheritance)
    {
        if(find==null||!StardewModdingAPI.Context.IsMainPlayer||item.Stack!=expectedQuantity||
            string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(carrierId)||
            string.IsNullOrWhiteSpace(resourceId)||string.IsNullOrWhiteSpace(expectedFingerprint))
            return false;
        string? raw=item.modData.TryGetValue(Key,out var value)?value:null;
        if(raw!=expectedRaw||SmapiItemFingerprint.Compute(item)!=expectedFingerprint)return false;
        string encoded=InheritanceCarrierBindingCodec.Encode(new(1,saveId,carrierId));
        if(raw!=null&&raw!=encoded)return false;
        var resolved=InheritanceCarrierBindingCodec.Resolve(encoded,saveId,item.Stack,find,resourceId);
        if(resolved.Status!=InheritanceCarrierBindingStatus.Resolved||resolved.Carrier?.Carrier==null)
            return false;
        if(inheritance!=null&&InheritanceCarrierValidation.Validate(resolved.Carrier.Carrier,inheritance).Count!=0)
            return false;
        item.modData[Key]=encoded;
        return true;
    }

    /// <summary>仅撤销本次事务写入的精确承载物绑定；物品或绑定已变化时拒绝回滚</summary>
    internal static bool TryRollbackNewBinding(Item item,string saveId,string carrierId,
        string? expectedRaw,string expectedFingerprint)
    {
        string encoded=InheritanceCarrierBindingCodec.Encode(new(1,saveId,carrierId));
        string? raw=item.modData.TryGetValue(Key,out var value)?value:null;
        if(raw==expectedRaw)return SmapiItemFingerprint.Compute(item)==expectedFingerprint;
        if(raw!=encoded)return false;
        item.modData.Remove(Key);
        return SmapiItemFingerprint.Compute(item)==expectedFingerprint;
    }
}
