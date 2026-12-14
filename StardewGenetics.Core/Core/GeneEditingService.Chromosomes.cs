using StardewGenetics.Core.Data;

namespace StardewGenetics.Core;

/// <summary>以染色体编号和从零开始的同源副本序号指定材料。</summary>
public readonly record struct ChromosomeCopy(int Number, int Index);

public sealed partial class GeneEditingService
{
    /// <summary>基础工程只允许整条移动，诱导及局部片段处理留给高级工程。</summary>
    public bool TryEngineerChromosomes(EngineeringAction action, GameteData source,
        IReadOnlyCollection<ChromosomeCopy> selection, GameteData? donor, out GameteData[] products)
    {
        products = Array.Empty<GameteData>();
        if (!genetics.EngineeringEnabled || !genetics.ValidateGameteStructure(source) || genetics.IsAsexual(source.SourceId) ||
            selection == null || (action == EngineeringAction.Insert) != (donor != null) ||
            (action is EngineeringAction.Cut or EngineeringAction.Delete) != (selection.Count > 0))
            return false;
        if (action is EngineeringAction.Copy or EngineeringAction.Purify)
            return TryEngineer(action, source, Array.Empty<GeneCopy>(), null, out products);
        if (action is not (EngineeringAction.Cut or EngineeringAction.Delete or EngineeringAction.Insert or EngineeringAction.Separate)
            || source.IsEmpty && donor == null || !Whole(source)) return false;
        if (donor != null && (!genetics.ValidateGameteStructure(donor) ||
                    genetics.SameSourceOnly && donor.SourceId != source.SourceId || genetics.IsAsexual(donor.SourceId)
            || !donor.IsSourceUnrestricted || !Whole(donor) || donor.Genes.Keys.Any(id =>
                !genetics.CompatibleAddress(source.SourceId,donor.SourceId,id) ||
                genetics.Address(source.SourceId,id).Chromosome != genetics.Address(donor.SourceId,id).Chromosome))) return false;

        int Count(GameteData g, int number) => genetics.Copies(g.SourceId, g.Ploidy, g.Chromosomes, number);
        bool Whole(GameteData g) => g.Genes.All(pair =>
        {
            int number = genetics.Address(g.SourceId, pair.Key).Chromosome;
            return number > 0 && pair.Value.Count == Count(g, number);
        });
        var selected = selection.ToHashSet();
        if (selected.Count != selection.Count || selected.Any(c => c.Number < 1 || c.Index < 0 ||
            c.Index >= Count(source,c.Number))) return false;
        var result = NewProduct(source);
        var other = action == EngineeringAction.Separate ? NewProduct(source) : null;
        int n = Math.Max(genetics.ChromosomeCount(source.SourceId), donor == null ? 0 : genetics.ChromosomeCount(donor.SourceId));
        var numbers = Enumerable.Range(1,n).Union(source.Chromosomes.Keys)
            .Union(donor?.Chromosomes.Keys.AsEnumerable() ?? Enumerable.Empty<int>());
        foreach (int number in numbers)
        {
            int count = Count(source, number);
            var order = Enumerable.Range(0,count).ToArray();
            if (other != null) genetics.ShuffleIndices(order);
            int split = other != null ? genetics.SplitCount(count) : 0;
            int[] kept = other != null ? order.Take(split).ToArray() : action == EngineeringAction.Insert ? order :
                order.Where(i => selected.Contains(new(number,i)) == (action == EngineeringAction.Cut)).ToArray();
            int added = donor == null ? 0 : Count(donor,number);
            result.Chromosomes[number] = kept.Length + added;
            if (other != null) other.Chromosomes[number] = count - split;
            var ids = source.Genes.Keys.Union(donor?.Genes.Keys.AsEnumerable() ?? Enumerable.Empty<string>())
                .Where(id => genetics.Address(source.SourceId,id).Chromosome == number);
            foreach (string id in ids)
            {
                source.Genes.TryGetValue(id, out var genes);
                var incoming = donor?.Genes.GetValueOrDefault(id);
                if (added > 0 && kept.Length > 0 && (genes == null || incoming == null)) return false;
                var list = genes == null ? new List<AlleleDefinition>() : kept.Select(i => genes[i]).ToList();
                if (incoming != null) list.AddRange(incoming);
                if (list.Count > 0) result.Genes[id] = list;
                if (other != null && genes != null && count > split)
                    other.Genes[id] = order.Skip(split).Select(i => genes[i]).ToList();
            }
        }
        var candidates = other == null ? new[] { result } : new[] { result, other };
        foreach (var product in candidates)
        {
            if (product.IsEmpty) product.Chromosomes.Clear();
            product.Ploidy = product.Chromosomes.Values.DefaultIfEmpty(0).Max();
            foreach (var number in product.Chromosomes.Keys.ToArray())
                if (product.Chromosomes[number] == (number <= genetics.ChromosomeCount(product.SourceId) ? product.Ploidy : 0))
                    product.Chromosomes.Remove(number);
            product.Modifications |= GameteModification.LocusModified;
            if (product.Ploidy != source.Ploidy) product.Modifications |= GameteModification.PloidyModified;
            if (!genetics.ValidateGameteStructure(product)) return false;
        }
        products = candidates;
        return true;
    }
}
