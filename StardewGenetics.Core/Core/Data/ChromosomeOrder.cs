namespace StardewGenetics.Core.Data;

/// <summary>一套染色体内的固定地址，编号从一开始。</summary>
public readonly record struct LocusAddress(int Chromosome, int Position);

internal static class ChromosomeOrder
{
    // 等长副本列表按整列排序。工程中尚未配平的片段保持原序，避免压缩空位。
    internal static Dictionary<string, string[]> Sort(Dictionary<string, List<AlleleDefinition>> genes,
        IReadOnlyDictionary<string, LocusAddress>? layout)
    {
        var result = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var group in genes.OrderBy(p => p.Key, StringComparer.Ordinal)
            .GroupBy(p => layout != null && layout.TryGetValue(p.Key, out var address)
                ? (address.Chromosome, "") : (0, p.Key)))
        {
            var loci = group.ToArray();
            int n = loci[0].Value.Count;
            if (loci.Any(p => p.Value.Count != n))
            {
                foreach (var p in loci) result[p.Key] = p.Value.Select(a => a.Id).ToArray();
                continue;
            }
            var indices = Enumerable.Range(0, n).ToArray();
            Array.Sort(indices, (a,b) =>
            {
                foreach (var p in loci)
                {
                    int cmp = string.CompareOrdinal(p.Value[a].Id, p.Value[b].Id);
                    if (cmp != 0) return cmp;
                }
                return 0;
            });
            foreach (var p in loci) result[p.Key] = indices.Select(i => p.Value[i].Id).ToArray();
        }
        return result.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value);
    }
}
