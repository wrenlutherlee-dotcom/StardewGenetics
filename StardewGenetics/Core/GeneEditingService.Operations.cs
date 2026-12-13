using StardewGenetics.Core.Data;

namespace StardewGenetics.Core;

/// <summary>工作台支持的配子工程操作。</summary>
public enum EngineeringAction { Cut, Copy, Delete, Insert, Separate, Induce, Purify }

/// <summary>按位点和从零开始的序号指定一个副本。</summary>
public readonly record struct GeneCopy(string Locus, int Index);

/// <summary>在独立副本上执行配子工程操作。</summary>
public sealed partial class GeneEditingService
{
    /// <summary>根据已选材料生成独立产物，调用方核对耗材并提交背包变更。</summary>
    public bool TryEngineer(EngineeringAction action, GameteData source, IReadOnlyCollection<GeneCopy> selection,
        GameteData? donor, out GameteData[] products)
    {
        products = Array.Empty<GameteData>();
        if (!genetics.EngineeringEnabled || !genetics.ValidateGameteStructure(source) || genetics.IsAsexual(source.SourceId) || selection == null ||
            (action == EngineeringAction.Insert) != (donor != null))
            return false;
        var selected = selection.ToHashSet();
        if (selected.Count != selection.Count || selected.Any(p => p.Locus == null ||
            !source.Genes.TryGetValue(p.Locus, out var copies) || p.Index < 0 || p.Index >= copies.Count))
            return false;
        if ((action is EngineeringAction.Cut or EngineeringAction.Delete or EngineeringAction.Induce) != (selected.Count > 0))
            return false;

        var result = NewProduct(source);
        if (action is not EngineeringAction.Separate)
            result.Chromosomes = new(source.Chromosomes);
        foreach (var (id, copies) in source.Genes)
            result.Genes[id] = copies.ToList();
        GameteData? other = null;
        switch (action)
        {
            case EngineeringAction.Cut:
            case EngineeringAction.Delete:
                foreach (var (id, copies) in source.Genes)
                    result.Genes[id] = copies.Where((_, i) =>
                        selected.Contains(new(id, i)) == (action == EngineeringAction.Cut)).ToList();
                break;
            case EngineeringAction.Copy:
                break;
            case EngineeringAction.Purify:
                if (source.IsSourceUnrestricted) return false;
                break;
            case EngineeringAction.Insert:
                if (donor == null || !genetics.ValidateGameteStructure(donor) ||
                    genetics.SameSourceOnly && donor.SourceId != source.SourceId || genetics.IsAsexual(donor.SourceId) || !donor.IsSourceUnrestricted)
                    return false;
                foreach (var (id, copies) in donor.Genes)
                {
                    if (!genetics.CompatibleAddress(source.SourceId, donor.SourceId, id)) return false;
                    if (!result.Genes.TryGetValue(id, out var target))
                        result.Genes[id] = target = new();
                    target.AddRange(copies);
                }
                break;
            case EngineeringAction.Separate:
                if (source.IsEmpty) return false;
                other = NewProduct(source);
                foreach (var (id, copies) in source.Genes)
                {
                    var shuffled = genetics.ShuffleCopies(copies);
                    int count = genetics.SplitCount(copies.Count);
                    result.Genes[id] = shuffled.Take(count).ToList();
                    other.Genes[id] = shuffled.Skip(count).ToList();
                }
                break;
            case EngineeringAction.Induce:
                if (selected.Count != 1) return false;
                var (locus, index) = selected.Single();
                string allele = result.Genes[locus][index].Id;
                if (!genetics.CanInduce(locus, allele)) return false;
                result.Genes[locus][index] = genetics.Induce(locus, allele);
                break;
            default:
                return false;
        }
        var candidates = other == null ? new[] { result } : new[] { result, other };
        foreach (var product in candidates)
        {
            foreach (var id in product.Genes.Where(p => p.Value.Count == 0).Select(p => p.Key).ToList())
                product.Genes.Remove(id);
            if (product.IsEmpty) product.Chromosomes.Clear();
            product.Ploidy = product.Chromosomes.Count == 0 ? product.ResolvePloidy(source.Ploidy) : source.Ploidy;
            if (action is not (EngineeringAction.Purify or EngineeringAction.Copy))
                product.Modifications |= GameteModification.LocusModified;
            if (product.Ploidy != source.Ploidy)
                product.Modifications |= GameteModification.PloidyModified;
            if (!genetics.ValidateGameteStructure(product)) return false;
        }
        products = candidates;
        return true;
    }

    private static GameteData NewProduct(GameteData source) => new()
    {
        SchemaId = source.SchemaId, SourceId = source.SourceId,
        Modifications = source.Modifications | GameteModification.IgnoreSourceRestriction
    };
}
