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
    int MaxOffspringPloidy=int.MaxValue, bool AllowSparseOffspring=false);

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
        bool aEmpty = a.Genes.Count == 0, bEmpty = b.Genes.Count == 0;
        if (aEmpty && bEmpty) return new(FusionStatus.EmptyOffspring);
        bool ua = permissions.Has(first, GametePermissions.IgnoreSpeciesRestriction);
        bool ub = permissions.Has(second, GametePermissions.IgnoreSpeciesRestriction);
        // 普通零倍体需先纯化；解除来源限制后的空载体可直接参与互补。
        if (aEmpty && !ua || bEmpty && !ub) return new(FusionStatus.InvalidGamete);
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
        policy??=new FusionPolicy();
        int ChromosomeCopies(GeneticMaterial m, bool empty, int number)=>
            empty ? 0 : m.Chromosomes.GetValueOrDefault(number,m.Ploidy);
        if(policy.MaxOffspringPloidy<1 ||
            policy.RequireEqualPloidy && a.Ploidy!=b.Ploidy ||
            policy.RequireEqualChromosomeCopies && schema!.Chromosomes.Any(c=>
                ChromosomeCopies(a,aEmpty,c.Number)!=ChromosomeCopies(b,bEmpty,c.Number)))
            return new(FusionStatus.PolicyRejected);
        long ploidy = (long)a.Ploidy + b.Ploidy;
        if (ploidy <= 0) return new(FusionStatus.EmptyOffspring);
        if (ploidy > int.MaxValue) return new(FusionStatus.CapacityExceeded);
        if(ploidy>policy.MaxOffspringPloidy) return new(FusionStatus.PolicyRejected);
        var counts = new Dictionary<int,int>();
        foreach (var c in schema!.Chromosomes)
        {
            long total = (long)ChromosomeCopies(a,aEmpty,c.Number) +
                ChromosomeCopies(b,bEmpty,c.Number);
            if (total > int.MaxValue) return new(FusionStatus.CapacityExceeded);
            counts.Add(c.Number,(int)total);
        }
        var genes = new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        var positions = new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        foreach (var locus in schema.Loci)
        {
            var x = a.Genes.GetValueOrDefault(locus.Id) ?? Array.Empty<string>();
            var y = b.Genes.GetValueOrDefault(locus.Id) ?? Array.Empty<string>();
            int ac=ChromosomeCopies(a,aEmpty,locus.Chromosome);
            int bc=ChromosomeCopies(b,bEmpty,locus.Chromosome);
            if(!CopyPositions.TryGet(a,locus.Id,locus.Chromosome,out var xp) ||
                !CopyPositions.TryGet(b,locus.Id,locus.Chromosome,out var yp))
                return new(FusionStatus.IncompatibleCopies);
            long total=(long)x.Count+y.Count;
            if(total==0) continue;
            if(total>counts[locus.Chromosome] || !policy.AllowSparseOffspring &&
                (x.Count!=ac || y.Count!=bc))
                return new(FusionStatus.IncompatibleCopies);
            genes.Add(locus.Id,Array.AsReadOnly(x.Concat(y).ToArray()));
            if(total!=counts[locus.Chromosome])
                positions.Add(locus.Id,Array.AsReadOnly(xp.Concat(yp.Select(i=>ac+i)).ToArray()));
        }
        if (genes.Count == 0) return new(FusionStatus.EmptyOffspring);
        var child = new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity(target,a.Identity.Schema,DefinitionFingerprint.Compute(schema,species)),
            GeneticMaterialKind.Individual,(int)ploidy,
            new System.Collections.ObjectModel.ReadOnlyDictionary<int,int>(counts),
            new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes)) {
                CopyIndices=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<int>>(positions)
            });
        if (validation.Validate(child).Count != 0) return new(FusionStatus.IncompatibleCopies);
        return new(FusionStatus.Formed,child);
    }
}
