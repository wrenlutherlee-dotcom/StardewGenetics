using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Persistence;

/// <summary>按当前结构恢复配子，允许保存暂时无法组合的异常配子。</summary>
public sealed class GameteBinding
{
    private readonly GeneticsService genetics;
    private readonly RuleCompatibility compatibility;
    private string? lastValidStack;
    private sealed record Stored(int Version, string SchemaId, string SourceId, int? Ploidy,
        GameteModification? Modifications, Dictionary<string, string[]> Genes, SortedDictionary<int,int>? Chromosomes = null);

    /// <summary>使用当前遗传配置校验配子物品。</summary>
    public GameteBinding(GeneticsService genetics, RuleCompatibility compatibility = RuleCompatibility.Compatible)
    {
        this.genetics = genetics;
        this.compatibility = compatibility;
    }

    /// <summary>按有效的规范化配子比较，保留来源、倍性、异常结构和工程标记。</summary>
    public bool CanStack(string? first, string? second)
    {
        if (first == null || second == null) return false;
        if (first == second && first == lastValidStack) return true;
        if (!TryDecode(first, out var a)) return false;
        lastValidStack = first;
        return first == second || TryDecode(second, out var b) && Encode(a) == Encode(b);
    }

    /// <summary>按位点和副本排序，等价配子使用相同的物品数据。</summary>
    public string Encode(GameteData gamete)
    {
        if (!genetics.ValidateGameteStructure(gamete))
            throw new ArgumentException("配子结构无效。", nameof(gamete));
        var genes = ChromosomeOrder.Sort(gamete.Genes, genetics.LayoutFor(gamete.SourceId));
        // 保持原有配子的堆叠键，只有不均衡数据使用新版本。
        int version = gamete.IsEmpty || gamete.IsBalanced ? 1 : 2;
        return JsonSerializer.Serialize(new Stored(version, gamete.SchemaId, gamete.SourceId,
            gamete.Ploidy, gamete.Modifications, genes, new(gamete.Chromosomes)));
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
            !RuleCompatibilityPolicy.Allows(data.SchemaId, genetics.SchemaId, compatibility) || data.Modifications is not { } flags || (flags & ~known) != 0)
            return false;
        if (data.Chromosomes == null && !GenomeBinding.Migrate(data.Genes)) return false;
        var candidate = new GameteData { Chromosomes = data.Chromosomes == null ? new() : new(data.Chromosomes), SchemaId = genetics.SchemaId, SourceId = data.SourceId,
            Ploidy = data.Ploidy.Value, Modifications = flags };
        foreach (var (id, copies) in data.Genes)
        {
            if (copies == null || copies.Length == 0 || (data.Version == 1 && candidate.Chromosomes.Count == 0 && copies.Length != candidate.Ploidy))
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
