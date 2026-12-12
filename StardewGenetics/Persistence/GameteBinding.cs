using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Persistence;

/// <summary>按当前结构恢复配子，允许保存暂时无法组合的异常配子。</summary>
public sealed class GameteBinding
{
    private readonly GeneticsService genetics;
    private sealed record Stored(int Version, string SchemaId, string SourceId, int? Ploidy,
        GameteModification? Modifications, Dictionary<string, string[]> Genes);

    /// <summary>使用当前遗传配置校验配子物品。</summary>
    public GameteBinding(GeneticsService genetics) => this.genetics = genetics;

    /// <summary>按位点和副本排序，等价配子使用相同的物品数据。</summary>
    public string Encode(GameteData gamete)
    {
        if (!genetics.ValidateGameteStructure(gamete))
            throw new ArgumentException("配子结构无效。", nameof(gamete));
        var genes = gamete.Genes.OrderBy(p => p.Key, StringComparer.Ordinal)
            .ToDictionary(p => p.Key, p => p.Value.Select(a => a.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray());
        // 保持原有配子的堆叠键，只有不均衡数据使用新版本。
        int version = gamete.IsEmpty || gamete.IsBalanced ? 1 : 2;
        return JsonSerializer.Serialize(new Stored(version, gamete.SchemaId, gamete.SourceId,
            gamete.Ploidy, gamete.Modifications, genes));
    }

    /// <summary>仅恢复有效结构，组合资格仍由遗传服务动态判定。</summary>
    public bool TryDecode(string? value, out GameteData gamete)
    {
        gamete = null!;
        if (string.IsNullOrWhiteSpace(value))
            return false;
        Stored? data;
        try { data = JsonSerializer.Deserialize<Stored>(value); }
        catch (JsonException) { return false; }

        const GameteModification known = GameteModification.IgnoreSourceRestriction |
            GameteModification.LocusModified | GameteModification.SchemaConverted | GameteModification.PloidyModified;
        if (data is not { Version: 1 or 2, Ploidy: >= 0, Genes: not null } ||
            !genetics.MatchesSchema(data.SchemaId) || data.Modifications is not { } flags || (flags & ~known) != 0)
            return false;
        var candidate = new GameteData { SchemaId = genetics.SchemaId, SourceId = data.SourceId,
            Ploidy = data.Ploidy.Value, Modifications = flags };
        foreach (var (id, copies) in data.Genes)
        {
            if (copies == null || copies.Length == 0 || (data.Version == 1 && copies.Length != candidate.Ploidy))
                return false;
            var alleles = new List<AlleleDefinition>();
            foreach (string copy in copies)
            {
                var allele = genetics.ResolveAllele(id, copy);
                if (allele == null)
                    return false;
                alleles.Add(allele);
            }
            candidate.Genes.Add(id, alleles);
        }
        if (!genetics.ValidateGameteStructure(candidate) || (data.Version == 2 && (candidate.IsEmpty || candidate.IsBalanced)))
            return false;
        gamete = candidate;
        return true;
    }
}
