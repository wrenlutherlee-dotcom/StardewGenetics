using System.Text.Json;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Persistence;

/// <summary>由游戏层解析的展示属性，不参与库存记录身份。</summary>
public sealed record GeneBankDisplay(string Crop, string Resource, string Genotype, int Ploidy,
    bool Abnormal, string Family, string Strain, int? Quality = 0, int? Generation = null);

/// <summary>展示分组键；关闭高级分组时忽略家系及品系。</summary>
public sealed record GeneBankGroupKey(string Crop, string Resource, string Genotype, int Ploidy,
    bool Abnormal, string Family, string Strain, int? Generation = null);

/// <summary>只读分组结果，保留底层记录及其顺序。</summary>
public sealed record GeneBankGroup(GeneBankGroupKey Key, IReadOnlyList<GeneBankEntry> Entries)
{
    /// <summary>使用 decimal 汇总，避免多个 long 数量相加溢出。</summary>
    public decimal Quantity => Entries.Sum(e => (decimal)e.Quantity);
    /// <summary>可取出的数量，不包含锁定记录。</summary>
    public decimal Available => Entries.Where(e => !e.Locked).Sum(e => (decimal)e.Quantity);

    /// <summary>按原始快照统计各品质的数量。</summary>
    public IReadOnlyDictionary<int, decimal> QualityCounts => Entries
        .GroupBy(GeneBank.QualityOf).ToDictionary(g => g.Key, g => g.Sum(e => (decimal)e.Quantity));
}

/// <summary>独立于存档的搜索、筛选和展示分组。</summary>
public static class GeneBankView
{
    /// <summary>按可见权限生成基因型分组键；只有提供染色体布局时才区分连锁排列。</summary>
    public static string GenotypeIdentity(Dictionary<string, List<AlleleDefinition>> genes,
        IReadOnlyDictionary<string, LocusAddress>? layout = null, Dictionary<int, int>? chromosomes = null) =>
        JsonSerializer.Serialize(new
        {
            Genes = ChromosomeOrder.Sort(genes, layout),
            Chromosomes = layout != null && chromosomes != null ? new SortedDictionary<int, int>(chromosomes) : null
        });

    /// <summary>单字母及其加减号变体使用区分大小写的等位基因检索。</summary>
    public static bool IsAlleleQuery(string query) =>
        (query.Length is 1 or 2) && (query[0] is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z')) &&
        (query.Length == 1 || query[1] is '+' or '-');

    /// <summary>按可见等位基因或完整展示基因型过滤库存。</summary>
    public static bool MatchesGenotype(string query, string summary,
        IEnumerable<List<AlleleDefinition>> genes)
    {
        if (query.Length == 0 || summary.Length == 0) return false;
        if (IsAlleleQuery(query))
            return genes.SelectMany(copies => copies).Any(allele => allele.Id == query);

        static string Compact(string value) => new(value.Where(c => !char.IsWhiteSpace(c) && c != '/').ToArray());
        return Compact(query) == Compact(summary);
    }

    /// <summary>构建展示分组，不改变原始记录或数量。无法解析的记录单独保留。</summary>
    public static IReadOnlyList<GeneBankGroup> Build(IEnumerable<GeneBankEntry> entries,
        Func<GeneBankEntry, GeneBankDisplay?> describe, bool family, bool strain,
        string search = "", string? resource = null, int? ploidy = null,
        bool? abnormal = null, bool favoritesOnly = false, bool quantityOrder = false, int? quality = null, bool generation = false)
    {
        var rows = entries.Select(e => (Entry: e, Display: describe(e) ??
            new GeneBankDisplay("", "unknown", e.Id.ToString(), 0, false, "", "",
                GeneBankSnapshot.TryDecode(e.Snapshot, out var snapshot) ? snapshot?.Quality : null)))
            .Where(x => (!favoritesOnly || x.Entry.Favorite) &&
                (string.IsNullOrWhiteSpace(search) || x.Display.Crop.Contains(search.Trim(), StringComparison.OrdinalIgnoreCase)) &&
                (resource == null || x.Display.Resource == resource) &&
                (ploidy == null || x.Display.Ploidy == ploidy) &&
                (abnormal == null || x.Display.Abnormal == abnormal) &&
                (quality == null || x.Display.Quality == quality));
        var groups = rows.GroupBy(x => new GeneBankGroupKey(x.Display.Crop, x.Display.Resource,
            x.Display.Genotype, x.Display.Ploidy, x.Display.Abnormal,
            family ? x.Display.Family : "", strain ? x.Display.Strain : "",
            generation ? x.Display.Generation : null))
            .Select(g => new GeneBankGroup(g.Key, g.Select(x => x.Entry).ToArray()));
        return (quantityOrder ? groups.OrderByDescending(g => g.Quantity) :
            groups.OrderBy(g => g.Key.Crop, StringComparer.OrdinalIgnoreCase)).ToArray();
    }
}
