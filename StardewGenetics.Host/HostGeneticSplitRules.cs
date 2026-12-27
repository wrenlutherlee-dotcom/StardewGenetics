using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;

namespace StardewGenetics.Host;

/// <summary>拆分准备已验证的当前来源、剩余来源及新批次材料；只读结果，不修改事务。</summary>
internal sealed record HostGeneticSplitValidation(GeneticMaterialKind Kind,string SpeciesId,
    TrackedMaterial CurrentSource,TrackedMaterial RemainingSource,TrackedMaterial Output);

/// <summary>库存物理拆分所需的 current/candidate 材料状态校验；不含游戏物品类型。</summary>
internal static class HostGeneticSplitRules
{
    /// <summary>
    /// 使用 current 校验原始来源、绑定、物种、类型和原数量，使用 candidate 校验剩余来源、新批次和数量守恒。
    /// 返回 null 时调用方必须拒绝拆分，不修改物品、Core 或任何绑定。
    /// </summary>
    internal static HostGeneticSplitValidation? Validate(string? saveId,string? sourceMaterialId,
        string? sourceQualifiedItemId,string? speciesId,int originalQuantity,GeneticInventorySlot? output,
        SpeciesBindings? bindings,Func<string,TrackedMaterial?>? current,
        Func<string,TrackedMaterial?>? candidate)
    {
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(sourceMaterialId)||
            string.IsNullOrWhiteSpace(sourceQualifiedItemId)||string.IsNullOrWhiteSpace(speciesId)||
            originalQuantity<=0||output==null||string.IsNullOrWhiteSpace(output.MaterialId)||
            output.Quantity<=0||output.Quantity>=originalQuantity||bindings==null||current==null||candidate==null)
            return null;
        var before=current(sourceMaterialId);
        if(before==null||before.State!="core.active"||before.Quantity!=originalQuantity||
            !string.Equals(before.Record.MaterialId,sourceMaterialId,StringComparison.Ordinal)||
            before.Record.Material.Kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete)||
            !string.Equals(before.Record.Material.Identity.SpeciesId,speciesId,StringComparison.Ordinal))
            return null;
        var kind=before.Record.Material.Kind;
        string beforeBinding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId!,sourceMaterialId!));
        var beforeResolved=HostMaterialEntityLookupLogic.ResolveItem(beforeBinding,sourceQualifiedItemId,
            originalQuantity,saveId,bindings,current);
        if(beforeResolved.Status!=HostMaterialLookupStatus.Available||beforeResolved.Material==null||
            beforeResolved.MaterialId!=sourceMaterialId||
            !string.Equals(beforeResolved.SpeciesId,speciesId,StringComparison.Ordinal)||
            beforeResolved.Material.Record.Material.Kind!=kind)
            return null;

        if(string.Equals(output.MaterialId,sourceMaterialId,StringComparison.Ordinal))return null;
        var remaining=candidate(sourceMaterialId);
        var afterOutput=candidate(output.MaterialId);
        int remainingQuantity=originalQuantity-output.Quantity;
        if(remaining==null||remaining.State!="core.active"||remaining.Quantity!=remainingQuantity||
            !string.Equals(remaining.Record.MaterialId,sourceMaterialId,StringComparison.Ordinal)||
            remaining.Record.Material.Kind!=kind||
            !string.Equals(remaining.Record.Material.Identity.SpeciesId,speciesId,StringComparison.Ordinal))
            return null;
        if(afterOutput==null||afterOutput.State!="core.active"||afterOutput.Quantity!=output.Quantity||
            !string.Equals(afterOutput.Record.MaterialId,output.MaterialId,StringComparison.Ordinal)||
            afterOutput.Record.Material.Kind!=kind||
            !string.Equals(afterOutput.Record.Material.Identity.SpeciesId,speciesId,StringComparison.Ordinal))
            return null;
        string remainingBinding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId!,sourceMaterialId!));
        var remainingResolved=HostMaterialEntityLookupLogic.ResolveItem(remainingBinding,sourceQualifiedItemId,
            remaining.Quantity,saveId,bindings,candidate);
        if(remainingResolved.Status!=HostMaterialLookupStatus.Available||remainingResolved.Material==null||
            remainingResolved.MaterialId!=sourceMaterialId||
            !string.Equals(remainingResolved.SpeciesId,speciesId,StringComparison.Ordinal)||
            remainingResolved.Material.Record.Material.Kind!=kind)
            return null;
        string outputBinding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId!,output.MaterialId));
        var outputResolved=HostMaterialEntityLookupLogic.ResolveItem(outputBinding,sourceQualifiedItemId,
            output.Quantity,saveId,bindings,candidate);
        if(outputResolved.Status!=HostMaterialLookupStatus.Available||outputResolved.Material==null||
            outputResolved.MaterialId!=output.MaterialId||
            !string.Equals(outputResolved.SpeciesId,speciesId,StringComparison.Ordinal)||
            outputResolved.Material.Record.Material.Kind!=kind)
            return null;

        // 拆分只改变数量与批次 ID；遗传身份、相位、来源/权限等完整记录不得被候选状态改写。
        var expectedOutput=before.Record with { MaterialId=output.MaterialId };
        if(!SameRecord(before.Record,remaining.Record)||!SameRecord(expectedOutput,afterOutput.Record))
            return null;
        return new HostGeneticSplitValidation(kind,speciesId!,before,remaining,afterOutput);
    }

    private static bool SameRecord(GeneticRecord first,GeneticRecord second)
    {
        try
        {
            return string.Equals(
                RequestFingerprint.Compute("host.inventory.split","1",new[]{first}),
                RequestFingerprint.Compute("host.inventory.split","1",new[]{second}),StringComparison.Ordinal);
        }
        catch(ArgumentException)
        {
            return false;
        }
    }
}
