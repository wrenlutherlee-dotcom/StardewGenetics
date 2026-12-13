using StardewGenetics.Persistence;

namespace StardewGenetics.Game;

/// <summary>按作物表反查未绑定物品的模板，缓存有效期与作物表及遗传配置一致。</summary>
public sealed class CropItemTemplates
{
    private readonly GenomeBinding binding;
    private readonly Dictionary<string, string> sources = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> templates = new(StringComparer.Ordinal);

    /// <summary>同一产物缺少来源时沿用制种机的首个匹配规则。</summary>
    public CropItemTemplates(GenomeBinding binding, IEnumerable<(string Seed, string? Harvest)> crops)
    {
        this.binding = binding;
        foreach (var (seed, harvest) in crops)
        {
            if (string.IsNullOrWhiteSpace(seed) || seed is "770" or "MixedFlowerSeeds" ||
                string.IsNullOrWhiteSpace(harvest)) continue;
            string id = harvest.StartsWith("(O)", StringComparison.Ordinal) ? harvest[3..] : harvest;
            if (id.Length > 0 && !id.StartsWith('(')) sources.TryAdd(id, seed);
        }
    }

    /// <summary>取得产物对应的默认种子编号。</summary>
    public string? Source(string itemId) => sources.GetValueOrDefault(itemId);

    /// <summary>只为无历史记录的物品提供初始模板，兼作种子的产物优先按种子处理。</summary>
    public string? Initial(string itemId, bool isSeed, bool hasIdentity)
    {
        if (hasIdentity) return null;
        string? seed = isSeed ? itemId : Source(itemId);
        if (seed == null) return null;
        if (!templates.TryGetValue(seed, out string? data))
            templates[seed] = data = binding.Initial(seed);
        return data;
    }
}
