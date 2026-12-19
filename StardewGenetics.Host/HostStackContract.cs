using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Host;

/// <summary>堆叠判定所需的纯数据视图；不包含数量、槽位、材料身份或基因组信息</summary>
internal sealed record HostStackView(
    bool Supported,
    string RuntimeType,
    string QualifiedItemId,
    string Name,
    int Quality,
    uint? Color,
    string OrderData,
    int MaximumStackSize,
    IReadOnlyList<KeyValuePair<string,string>> ModData);

/// <summary>
/// 现有 Host 遗传堆叠契约的纯逻辑提取；保持原版堆叠字段与稳定物品指纹判定语义不变，
/// 供 Host 生产路径与自动化一致性测试共同复用，不包含游戏类型或事务副作用。
/// </summary>
internal static class HostStackContract
{
    internal const string MaterialBindingKey="StardewGenetics.Host/material";
    internal const string CarrierBindingKey="StardewGenetics.Host/inheritanceCarrier";

    /// <summary>
    /// 堆叠稳定比较忽略绑定身份与 Host 内部技术元数据（批次、创建时间等），
    /// 但保留实际玩法属性（如实验植株移栽减免/已使用标记），避免不同玩法效果误堆叠。
    /// </summary>
    internal static bool IsTechnicalMetadataKey(string key)=>
        key==MaterialBindingKey||key==CarrierBindingKey||
        key.StartsWith("StardewGenetics.Host/",StringComparison.Ordinal)&&
            key!=HostBreeding.TransplantDaysKey&&key!=HostBreeding.TransplantUsedKey;

    /// <summary>判断原版 Item.canStackWith 的确定性字段条件是否满足（不含第三方动态补丁）</summary>
    internal static bool VanillaStackFieldsCompatible(HostStackView first,HostStackView second)
    {
        ArgumentNullException.ThrowIfNull(first);
        ArgumentNullException.ThrowIfNull(second);
        if(!first.Supported||!second.Supported)return false;
        if(!string.Equals(first.RuntimeType,second.RuntimeType,StringComparison.Ordinal))return false;
        if(first.Color.HasValue||second.Color.HasValue)
        {
            if(!first.Color.HasValue||!second.Color.HasValue||first.Color.Value!=second.Color.Value)return false;
        }
        if(first.MaximumStackSize<=1||second.MaximumStackSize<=1)return false;
        if(!string.Equals(first.OrderData,second.OrderData,StringComparison.Ordinal))return false;
        if(first.Quality!=second.Quality)return false;
        if(!string.Equals(first.QualifiedItemId,second.QualifiedItemId,StringComparison.Ordinal))return false;
        return string.Equals(first.Name,second.Name,StringComparison.Ordinal);
    }

    /// <summary>
    /// 计算稳定物品指纹；excludeBindingKeys=true 时忽略材料/载体身份绑定键，
    /// 与原有 SmapiItemFingerprint 的 JSON 形状和摘要字节保持完全一致。
    /// </summary>
    internal static string ComputeFingerprint(HostStackView view,bool excludeBindingKeys)
    {
        ArgumentNullException.ThrowIfNull(view);
        var data=view.ModData
            .Where(pair=>!excludeBindingKeys||!IsTechnicalMetadataKey(pair.Key))
            .OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>new[]{pair.Key,pair.Value}).ToArray();
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new
        {
            view.QualifiedItemId,
            view.Quality,
            view.Color,
            Data=data
        });
        return Convert.ToHexString(SHA256.HashData(bytes));
    }

    /// <summary>
    /// 按现有 Host 批次转移堆叠守卫判断两个不同物品是否可合法堆叠：
    /// 同时要求受支持物品、原版字段兼容（由调用方传入原版兼容结果）与稳定指纹一致。
    /// </summary>
    internal static bool IsMergeCompatible(HostStackView source,HostStackView target,bool vanillaCanStackWith,
        bool sameReference=false)
    {
        if(sameReference||!vanillaCanStackWith)return false;
        if(!source.Supported||!target.Supported)return false;
        if(!string.Equals(source.RuntimeType,target.RuntimeType,StringComparison.Ordinal))return false;
        return string.Equals(ComputeFingerprint(source,true),ComputeFingerprint(target,true),
            StringComparison.Ordinal);
    }

    /// <summary>模板颜色的原版打包值；与 ColoredObject.color.Value.PackedValue 保持一致</summary>
    internal static uint? PackColor(HostGeneBankColor? color)=>color==null?null:
        (uint)(color.Red|(color.Green<<8)|(color.Blue<<16)|(color.Alpha<<24));

    /// <summary>
    /// 以当前已存在的目标堆叠视图校验待创建模板是否属于同一堆叠模板；
    /// 复用稳定指纹与临时释放的模板物品原版兼容性结果，不改变手动堆叠规则。
    /// </summary>
    internal static bool TemplateStackCompatible(HostGeneBankTemplate? template,HostStackView target,
        bool vanillaCanStackWith)
    {
        if(template==null||!template.Valid()||target==null||!target.Supported||!vanillaCanStackWith||
            target.MaximumStackSize<=1)return false;
        if(!string.Equals(target.QualifiedItemId,template.QualifiedItemId,StringComparison.Ordinal)||
            target.Quality!=template.Quality)return false;
        string expectedType=template.Color==null?"StardewValley.Object":"StardewValley.Objects.ColoredObject";
        if(!string.Equals(target.RuntimeType,expectedType,StringComparison.Ordinal))return false;
        uint? packed=PackColor(template.Color);
        if(target.Color!=packed)return false;
        var expected=target with
        {
            RuntimeType=expectedType,
            QualifiedItemId=template.QualifiedItemId,
            Quality=template.Quality,
            Color=packed,
            ModData=template.ModData
        };
        return string.Equals(ComputeFingerprint(expected,true),ComputeFingerprint(target,true),
            StringComparison.Ordinal);
    }
}
