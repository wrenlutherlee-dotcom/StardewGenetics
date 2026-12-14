using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.Materials;

public enum MergePolicy { ExactRecord, SameLineage, SameGenotype }
public sealed record MaterialMergeResult(bool Allowed,GeneticRecord? Material=null,string? Error=null,
    IReadOnlyList<string>? SourceMaterialIds=null);

/// <summary>只准备遗传合并结果；不操作数量、背包或生命周期。</summary>
public sealed class MaterialMergeService
{
    private readonly GeneticEquivalence equivalence;
    public MaterialMergeService(DefinitionRegistry definitions)=>equivalence=new(definitions);

    public MaterialMergeResult Prepare(GeneticRecord first,GeneticRecord second,MergePolicy policy,
        string? mixedFamilyId=null,Func<GeneticRecord,GeneticRecord,bool>? additionalConstraint=null)
    {
        if(!Enum.IsDefined(typeof(MergePolicy),policy) || !equivalence.Equivalent(first,second))
            return new(false,Error:"core.merge.structure");
        if(first.MaterialId!=null && first.MaterialId==second.MaterialId)
            return new(false,Error:"core.merge.same_material");
        var a=first.Annotations;var b=second.Annotations;
        // 权限及异常可能影响后续操作，不允许合并时静默丢失。
        if(!a.Permissions.OrderBy(x=>x,StringComparer.Ordinal).SequenceEqual(b.Permissions.OrderBy(x=>x,StringComparer.Ordinal)) ||
            !a.Abnormalities.SequenceEqual(b.Abnormalities) ||
            !a.Modifications.SequenceEqual(b.Modifications) ||
            first.Material.Identity.RuleFingerprint!=second.Material.Identity.RuleFingerprint)
            return new(false,Error:"core.merge.annotations");
        bool same=first.Lineage==second.Lineage;
        if(policy!=MergePolicy.SameGenotype && !same) return new(false,Error:"core.merge.lineage");
        if(policy==MergePolicy.ExactRecord && (first.DataVersion!=second.DataVersion ||
            a.Origin?.OperationId!=b.Origin?.OperationId ||
            !(a.Origin?.ParentRecordIds??Array.Empty<string>()).SequenceEqual(b.Origin?.ParentRecordIds??Array.Empty<string>())))
            return new(false,Error:"core.merge.origin");
        if(additionalConstraint!=null && !additionalConstraint(first,second))
            return new(false,Error:"core.merge.custom");
        if(!same && string.IsNullOrWhiteSpace(mixedFamilyId))
            return new(false,Error:"core.merge.mixed_id");
        var result=first with {MaterialId=null,
            Lineage=same?first.Lineage:new LineageReference(mixedFamilyId!,null,null,LineageStatus.Mixed),
            Annotations=a with {Origin=null}};
        return new(true,OperationRegistry.Snapshot(result),SourceMaterialIds:Array.AsReadOnly(
            new[]{first.MaterialId,second.MaterialId}.OfType<string>().ToArray()));
    }
}
