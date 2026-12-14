using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Reproduction;

public enum FusionStatus
{
    Formed, InvalidGamete, IncompatibleSpecies, IncompatibleSchema,
    UnresolvedOffspring, IncompatibleCopies, EmptyOffspring, CapacityExceeded, PolicyRejected
}

/// <summary>融合限制独立于发育规则；默认保留不同倍性组合能力。</summary>
public sealed record FusionPolicy(bool RequireEqualPloidy=false,bool RequireEqualChromosomeCopies=false,
    int MaxOffspringPloidy=int.MaxValue);

public sealed record FusionResult(FusionStatus Status, GeneticRecord? Offspring = null);

/// <summary>同结构配子的确定性融合。身份策略不豁免结构校验，成种不代表存活。</summary>
public sealed class GameteFusion
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly GametePermissions permissions;
    public GameteFusion(DefinitionRegistry definitions, GametePermissions permissions)
    {
        this.definitions = definitions;
        this.permissions = permissions;
        validation = new MaterialValidation(definitions);
    }

    public FusionResult Combine(GeneticRecord first, GeneticRecord second,
        Func<GeneticRecord, GeneticRecord, string?>? resolveOffspring = null,
        Func<string,string,bool>? allowCrossSpecies = null, FusionPolicy? policy=null)
    {
        bool Valid(GeneticRecord r) => validation.Validate(r).Count == 0 &&
            r.Material.Kind == GeneticMaterialKind.Gamete;
        if (!Valid(first) || !Valid(second)) return new(FusionStatus.InvalidGamete);
        var a = first.Material;
        var b = second.Material;
        if (a.Identity.Schema != b.Identity.Schema) return new(FusionStatus.IncompatibleSchema);
        bool ua = permissions.Has(first, GametePermissions.IgnoreSpeciesRestriction);
        bool ub = permissions.Has(second, GametePermissions.IgnoreSpeciesRestriction);
        string sa = a.Identity.SpeciesId, sb = b.Identity.SpeciesId;
        if (sa != sb && !ua && !ub && !(allowCrossSpecies?.Invoke(sa,sb) ?? false))
            return new(FusionStatus.IncompatibleSpecies);
        // 一个普通配子确定来源；两个不同来源的万能配子或授权杂交需要显式策略。
        string? target = ua != ub ? (ua ? sb : sa) :
            sa == sb ? sa : resolveOffspring?.Invoke(first,second);
        if (target == null || !definitions.TryGetSpecies(target, out var species) ||
            species!.Schema != a.Identity.Schema)
            return new(FusionStatus.UnresolvedOffspring);
        if (!definitions.TryGetSchema(a.Identity.Schema, out var schema))
            return new(FusionStatus.IncompatibleSchema);
        // 空载体的参与规则留给独立工程策略。
        if (a.Genes.Count == 0 || b.Genes.Count == 0) return new(FusionStatus.InvalidGamete);
        policy??=new FusionPolicy();
        if(policy.MaxOffspringPloidy<1 ||
            policy.RequireEqualPloidy && a.Ploidy!=b.Ploidy ||
            policy.RequireEqualChromosomeCopies && schema!.Chromosomes.Any(c=>
                a.Chromosomes.GetValueOrDefault(c.Number,a.Ploidy)!=b.Chromosomes.GetValueOrDefault(c.Number,b.Ploidy)))
            return new(FusionStatus.PolicyRejected);
        long ploidy = (long)a.Ploidy + b.Ploidy;
        if (ploidy <= 0) return new(FusionStatus.EmptyOffspring);
        if (ploidy > int.MaxValue) return new(FusionStatus.CapacityExceeded);
        if(ploidy>policy.MaxOffspringPloidy) return new(FusionStatus.PolicyRejected);
        var counts = new Dictionary<int,int>();
        foreach (var c in schema!.Chromosomes)
        {
            long total = (long)a.Chromosomes.GetValueOrDefault(c.Number,a.Ploidy) +
                b.Chromosomes.GetValueOrDefault(c.Number,b.Ploidy);
            if (total > int.MaxValue) return new(FusionStatus.CapacityExceeded);
            counts.Add(c.Number,(int)total);
        }
        var genes = new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var locus in schema.Loci)
        {
            var x = a.Genes.GetValueOrDefault(locus.Id) ?? Array.Empty<string>();
            var y = b.Genes.GetValueOrDefault(locus.Id) ?? Array.Empty<string>();
            // 未明确位置的局部缺失不能参与融合；完整缺失位点仍交给存活规则。
            if(!CopyPositions.TryGet(a,locus.Id,locus.Chromosome,out _) ||
                !CopyPositions.TryGet(b,locus.Id,locus.Chromosome,out _) ||
                x.Count>0 && x.Count!=a.Chromosomes.GetValueOrDefault(locus.Chromosome,a.Ploidy) ||
                y.Count>0 && y.Count!=b.Chromosomes.GetValueOrDefault(locus.Chromosome,b.Ploidy))
                return new(FusionStatus.IncompatibleCopies);
            long total = (long)x.Count + y.Count;
            if (total == 0) continue; // 缺失位点由后续存活规则判定。
            if (total != counts[locus.Chromosome]) return new(FusionStatus.IncompatibleCopies);
            genes.Add(locus.Id,Array.AsReadOnly(x.Concat(y).ToArray()));
        }
        if (genes.Count == 0) return new(FusionStatus.EmptyOffspring);
        var child = new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity(target,a.Identity.Schema,DefinitionFingerprint.Compute(schema,species)),
            GeneticMaterialKind.Individual,(int)ploidy,
            new System.Collections.ObjectModel.ReadOnlyDictionary<int,int>(counts),
            new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes)));
        if (validation.Validate(child).Count != 0) return new(FusionStatus.IncompatibleCopies);
        return new(FusionStatus.Formed,child);
    }
}
