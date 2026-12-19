using System.Reflection;
using HarmonyLib;
using StardewValley;
using StardewValley.Objects;
using Object=StardewValley.Object;

namespace StardewGenetics.Base;

/// <summary>
/// Base 品鉴的只读运行时探针：
/// 提取物品堆叠字段视图，检查 Item.canStackWith 的 Harmony 补丁归属并用未绑定克隆核对默认静态行为；
/// 不改动真实物品/库存/事务；无法确认的第三方动态堆叠规则一律返回 false 关闭品鉴记录。
/// </summary>
internal static class SmapiTastingRuntimeProbe
{
    internal static TastingStackItemView BuildItemView(Item item)
    {
        ArgumentNullException.ThrowIfNull(item);
        bool supported=item.GetType()==typeof(Object)||item.GetType()==typeof(ColoredObject);
        var pairs=item.modData.Pairs
            .Select(pair=>new KeyValuePair<string,string>(pair.Key,pair.Value)).ToArray();
        return new TastingStackItemView(
            supported,
            item.GetType().FullName??item.GetType().Name,
            item.QualifiedItemId??string.Empty,
            item.Name??string.Empty,
            item is Object obj?obj.Quality:0,
            item is ColoredObject colored?colored.color.Value.PackedValue:(uint?)null,
            item is Object value?value.orderData.Value??string.Empty:string.Empty,
            item.maximumStackSize(),
            pairs);
    }

    /// <summary>确认当前运行时的 Item.canStackWith 静态契约未被第三方 Harmony 补丁改变且探针一致。</summary>
    internal static bool ProbeStaticStackContract(Item? item,TastingStackItemView? expectedView,
        string? stableItemFingerprint,out string? reason)
    {
        reason=null;
        try
        {
            if(item is not Object source||expectedView==null||
                string.IsNullOrWhiteSpace(stableItemFingerprint))
            {
                reason="stack.probe_input_invalid";
                return false;
            }
            var method=AccessTools.Method(typeof(Item),nameof(Item.canStackWith),new[]{typeof(ISalable)});
            if(method==null)
            {
                reason="stack.canstack_method_missing";
                return false;
            }
            var patches=Harmony.GetPatchInfo(method);
            bool hostPrefix=patches!=null&&patches.Prefixes.Any(patch=>
                patch!=null&&TastingStackCompatibilityProbe.IsAllowedPatchOwner(patch.owner));
            IEnumerable<string> owners=((IEnumerable<string>?)patches?.Owners)??Array.Empty<string>();
            var foreign=owners
                .Where(owner=>!string.IsNullOrWhiteSpace(owner)&&
                    !TastingStackCompatibilityProbe.IsAllowedPatchOwner(owner))
                .Distinct(StringComparer.Ordinal).OrderBy(owner=>owner,StringComparer.Ordinal).ToArray();
            var patchInfo=new TastingStackPatchInfo(
                HostCanStackPrefixPresent:hostPrefix,
                ForeignPatchOwners:Array.AsReadOnly(foreign));

            var cloneA=CreateUnboundClone(source);
            var cloneB=CreateUnboundClone(source);
            var qualityClone=CreateUnboundClone(source);
            string? fingerprintA=cloneA==null?null:
                TastingStackFingerprint.TryComputeItemFingerprint(BuildItemView(cloneA));
            string? fingerprintB=cloneB==null?null:
                TastingStackFingerprint.TryComputeItemFingerprint(BuildItemView(cloneB));
            string? originalAfter=TastingStackFingerprint.TryComputeItemFingerprint(BuildItemView(source));
            bool clonesUnbound=cloneA!=null&&cloneB!=null&&qualityClone!=null&&
                !cloneA.modData.ContainsKey(TastingContract.MaterialBindingKey)&&
                !cloneA.modData.ContainsKey(TastingContract.CarrierBindingKey)&&
                !cloneB.modData.ContainsKey(TastingContract.MaterialBindingKey)&&
                !cloneB.modData.ContainsKey(TastingContract.CarrierBindingKey)&&
                !qualityClone.modData.ContainsKey(TastingContract.MaterialBindingKey)&&
                !qualityClone.modData.ContainsKey(TastingContract.CarrierBindingKey);
            bool fingerprintsStable=clonesUnbound&&
                string.Equals(fingerprintA,stableItemFingerprint,StringComparison.Ordinal)&&
                string.Equals(fingerprintB,stableItemFingerprint,StringComparison.Ordinal)&&
                string.Equals(originalAfter,stableItemFingerprint,StringComparison.Ordinal);
            bool sameItemStackable=false;
            bool differentQualityRejected=false;
            if(clonesUnbound&&fingerprintsStable)
            {
                sameItemStackable=cloneA!.canStackWith(cloneB!);
                qualityClone!.Quality=qualityClone.Quality==0?1:0;
                differentQualityRejected=!cloneA.canStackWith(qualityClone);
            }
            var cloneProbe=new TastingStackCloneProbe(clonesUnbound,fingerprintsStable,
                sameItemStackable,differentQualityRejected);
            return TastingStackCompatibilityProbe.CanConfirmStaticContract(patchInfo,cloneProbe,out reason);
        }
        catch(Exception ex)
        {
            reason="stack.probe_error:"+ex.GetType().Name;
            return false;
        }
    }

    private static Object? CreateUnboundClone(Object source)
    {
        try
        {
            var created=source.getOne();
            if(created is not Object clone||ReferenceEquals(clone,source)||
                clone.GetType()!=source.GetType()||ReferenceEquals(clone.modData,source.modData))
                return null;
            clone.modData.Remove(TastingContract.MaterialBindingKey);
            clone.modData.Remove(TastingContract.CarrierBindingKey);
            if(clone.modData.ContainsKey(TastingContract.MaterialBindingKey)||
                clone.modData.ContainsKey(TastingContract.CarrierBindingKey))
                return null;
            return clone;
        }
        catch(Exception)
        {
            return null;
        }
    }
}
