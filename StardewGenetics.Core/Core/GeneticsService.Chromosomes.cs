using StardewGenetics.Core.Data;

namespace StardewGenetics.Core;

public sealed partial class GeneticsService
{
    private readonly Dictionary<GenomeDefinition, Dictionary<string, LocusAddress>> layouts = new();

    private Dictionary<string, LocusAddress> BuildLayout(GenomeDefinition definition)
    {
        var map = new Dictionary<string, LocusAddress>(config.Positions);
        foreach (var (id, address) in definition.Positions) map[id] = address;
        return map;
    }

    internal IReadOnlyDictionary<string, LocusAddress> LayoutFor(string source) =>
        layouts[GetDefinition(source)];

    /// <summary>返回来源的单套染色体数。</summary>
    public int ChromosomeCount(string source) => GetDefinition(source).ChromosomeCount;

    /// <summary>返回位点固定地址。没有配置地址的旧位点仍独立遗传。</summary>
    public LocusAddress Address(string source, string locus) => LayoutFor(source).GetValueOrDefault(locus);

    internal bool CompatibleAddress(string a, string b, string id) =>
        config.IgnoreCoordinates || Address(a, id) == Address(b, id);

    private static bool ValidCounts(Dictionary<int,int> counts) =>
        counts != null && counts.All(p => p.Key > 0 && p.Key <= 1024 && p.Value is >= 0 and <= 1000000);

    internal int Copies(string source, int ploidy, Dictionary<int,int> counts, int number) =>
        number == 0 ? ploidy : counts.GetValueOrDefault(number, number <= ChromosomeCount(source) ? ploidy : 0);

    /// <summary>按目标作物及实际倍性逐号核对，额外染色体不能抵消缺失。</summary>
    public (long Missing, long Extra) ChromosomeDifference(GenomeData genome)
    {
        long missing = 0, extra = 0;
        foreach (var (number, actual) in genome.Chromosomes)
        {
            long delta = actual - (number <= ChromosomeCount(genome.SourceId) ? genome.Ploidy : 0);
            if (delta < 0) missing -= delta;
            else extra += delta;
        }
        return (missing, extra);
    }

    internal bool ChromosomesViable(GenomeData genome)
    {
        var diff = ChromosomeDifference(genome);
        return diff.Extra == 0 && diff.Missing <= config.MaxMissingChromosomes;
    }

    /// <summary>列出所有可能来源的染色体差额，不抽取来源或异常概率。</summary>
    public IEnumerable<(string Source, long Missing, long Extra)> PreviewChromosomes(GameteData a, GameteData b)
    {
        if (!TryGetCombinedPloidy(a,b,out int ploidy)) yield break;
        var sources = !a.IsSourceUnrestricted ? new[] { a.SourceId } :
            !b.IsSourceUnrestricted ? new[] { b.SourceId } : new[] { a.SourceId,b.SourceId };
        foreach (string source in sources.Distinct())
        {
            var child = new GenomeData { SourceId = source, Ploidy = ploidy };
            InheritCounts(a,b,child);
            var diff = ChromosomeDifference(child);
            yield return (source,diff.Missing,diff.Extra);
        }
    }

    private void InheritCounts(GameteData a, GameteData b, GenomeData child)
    {
        child.Layout = LayoutFor(child.SourceId);
        if (a.IsEmpty || b.IsEmpty)
        {
            var full = a.IsEmpty ? b : a;
            child.Chromosomes = new(full.Chromosomes);
            int donorCount = ChromosomeCount(full.SourceId);
            int targetCount = ChromosomeCount(child.SourceId);
            for (int n = Math.Min(donorCount,targetCount) + 1; n <= Math.Max(donorCount,targetCount); n++)
                child.Chromosomes[n] = Copies(full.SourceId,full.Ploidy,full.Chromosomes,n);
            return;
        }
        if (a.Chromosomes.Count == 0 && b.Chromosomes.Count == 0 &&
            ChromosomeCount(a.SourceId) == ChromosomeCount(b.SourceId)) return;
        int count = Math.Max(ChromosomeCount(a.SourceId), ChromosomeCount(b.SourceId));
        foreach (int number in Enumerable.Range(1, count).Union(a.Chromosomes.Keys).Union(b.Chromosomes.Keys))
        {
            int total = Copies(a.SourceId, a.Ploidy, a.Chromosomes, number)
                + Copies(b.SourceId, b.Ploidy, b.Chromosomes, number);
            int expected = number <= ChromosomeCount(child.SourceId) ? child.Ploidy : 0;
            if (child.Ploidy != a.Ploidy + b.Ploidy && number <= Math.Min(ChromosomeCount(a.SourceId), ChromosomeCount(b.SourceId)))
                total = child.Ploidy;
            if (total != expected) child.Chromosomes[number] = total;
        }
    }

    private IEnumerable<IGrouping<(int Number, string Independent), string>> Groups(string source, IEnumerable<string> ids)
    {
        return ids.GroupBy(id =>
        {
            int number = Address(source, id).Chromosome;
            return (number, number == 0 ? id : "");
        });
    }

    internal void ShuffleIndices(int[] order)
    {
        for (int i = order.Length - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (order[i],order[j]) = (order[j],order[i]);
        }
    }

    private void Distribute(GenomeData parent, GameteData first, GameteData? complement)
    {
        foreach (var (number, total) in parent.Chromosomes)
        {
            int take = complement == null ? Math.Min(first.Ploidy, GetNormalGametePloidy(total))
                : Math.Clamp(GetNormalGametePloidy(total), Math.Max(0,total - complement.Ploidy), Math.Min(total, first.Ploidy));
            if (take != first.Ploidy) first.Chromosomes[number] = take;
            if (complement != null && total - take != complement.Ploidy)
                complement.Chromosomes[number] = total - take;
        }
        foreach (var group in Groups(parent.SourceId, parent.Genes.Keys))
        {
            var ids = group.OrderBy(id => Address(parent.SourceId, id).Position).ToArray();
            int total = parent.Genes[ids[0]].Alleles.Count;
            int take = first.Chromosomes.GetValueOrDefault(group.Key.Number, first.Ploidy);
            if (complement != null)
            {
                var order = Enumerable.Range(0,total).ToArray();
                ShuffleIndices(order);
                foreach (var id in ids)
                {
                    var copies = parent.Genes[id].Alleles;
                    if (take > 0) first.Genes[id] = order.Take(take).Select(i => copies[i]).ToList();
                    if (total > take) complement.Genes[id] = order.Skip(take).Select(i => copies[i]).ToList();
                }
                continue;
            }
            for (int k = 0; k < take; k++)
            {
                int index = random.Next(total);
                int? last = null;
                foreach (var id in ids)
                {
                    int pos = Address(parent.SourceId,id).Position;
                    if (total > 1 && last.HasValue &&
                        Roll(Math.Min(.5, (pos - last.Value) / 100d * config.RecombinationPer100)))
                        index = (index + 1 + random.Next(total - 1)) % total;
                    if (!first.Genes.TryGetValue(id, out var list)) first.Genes[id] = list = new();
                    list.Add(parent.Genes[id].Alleles[index]);
                    last = pos;
                }
            }
        }
    }
}
