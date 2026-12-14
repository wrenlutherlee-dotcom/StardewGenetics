using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Persistence;

/// <summary>将个体基因组转换为物品与作物可共用的版本化存档数据。</summary>
public sealed class GenomeBinding
{
    private readonly GeneticsService genetics;
    private readonly RuleCompatibility compatibility;
    private string? lastValidStack;

    private sealed record StoredGenome(int Version, string SchemaId, string SourceId,
        int Ploidy, bool IsAbnormalSeed, Dictionary<string, string[]> Genes, SortedDictionary<int,int>? Chromosomes = null,
        [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        int? BirthWindow = null);

    /// <summary>使用当前存档的遗传规则恢复副本。</summary>
    public GenomeBinding(GeneticsService genetics, RuleCompatibility compatibility = RuleCompatibility.Compatible)
    {
        this.genetics = genetics;
        this.compatibility = compatibility;
    }

    /// <summary>为无附加数据的普通种子或旧作物创建初始数据。</summary>
    public string Initial(string seedId) => Encode(genetics.CreateInitialGenome(seedId));

    /// <summary>只保存等位基因 ID，统一位点和副本顺序。</summary>
    public string Encode(GenomeData genome)
    {
        if (!genetics.ValidateSeedData(genome) || string.IsNullOrWhiteSpace(genome.SourceId))
            throw new ArgumentException("无法保存无效或未知来源的个体。", nameof(genome));

        var genes = ChromosomeOrder.Sort(genome.Genes.ToDictionary(p => p.Key, p => p.Value.Alleles),
            genetics.LayoutFor(genome.SourceId));
        return JsonSerializer.Serialize(new StoredGenome(2, genome.SchemaId, genome.SourceId,
            genome.Ploidy, genome.IsAbnormalSeed, genes, new(genome.Chromosomes), genome.BirthWindow == 1 ? null : genome.BirthWindow));
    }

    /// <summary>拒绝损坏或不兼容的数据。调用方须保留原文，不能回退为新个体。</summary>
    public bool TryDecode(string? value, out GenomeData genome) => TryDecode(value, out genome, out _);

    internal bool TryDecode(string? value, out GenomeData genome, out string error)
        => TryDecode(value, out genome, out error, out _);

    /// <summary>按当前定义恢复并升级可读记录，保留未知版本或无效数据原文。</summary>
    public string Upgrade(string value) =>
        TryDecode(value, out var genome, out _, out bool upgrade) && upgrade ? Encode(genome) : value;

    private bool TryDecode(string? value, out GenomeData genome, out string error, out bool upgrade)
    {
        upgrade = false;
        genome = null!;
        error = value == null ? "尚未绑定" : "遗传数据为空";
        if (string.IsNullOrWhiteSpace(value))
            return false;

        StoredGenome? saved;
        try
        {
            saved = JsonSerializer.Deserialize<StoredGenome>(value);
        }
        catch (JsonException)
        {
            error = "遗传数据 JSON 格式错误";
            return false;
        }

        error = "遗传数据字段缺失或倍性无效";
        if (saved is not { Ploidy: >= 1 } || !RuleCompatibilityPolicy.Allows(saved.SchemaId, genetics.SchemaId, compatibility) ||
            string.IsNullOrWhiteSpace(saved.SourceId) || saved.Genes == null || saved.Genes.Count == 0)
            return false;

        if (saved.Version is not (1 or 2))
        {
            error = $"不支持的遗传数据版本 {saved.Version}";
            return false;
        }
        if (saved.Chromosomes == null && !Migrate(saved.Genes)) return false;
        var result = new GenomeData
        {
            Layout = genetics.LayoutFor(saved.SourceId), BirthWindow = saved.BirthWindow ?? 1,
            Chromosomes = saved.Chromosomes == null ? new() : new(saved.Chromosomes),
            SchemaId = genetics.SchemaId, SourceId = saved.SourceId,
            Ploidy = saved.Ploidy, IsAbnormalSeed = saved.IsAbnormalSeed
        };
        foreach (var (id, copies) in saved.Genes)
        {
            if (!genetics.HasLocus(id))
            {
                error = $"无法识别基因位点 {id}";
                return false;
            }
            if (copies == null || copies.Length != genetics.Copies(saved.SourceId, saved.Ploidy, result.Chromosomes, genetics.Address(saved.SourceId, id).Chromosome))
            {
                error = $"位点 {id} 的副本数与倍性不符";
                return false;
            }
            var gene = new Genotype { LocusId = id };
            foreach (string alleleId in copies)
            {
                var allele = genetics.ResolveAllele(id, alleleId);
                if (allele == null)
                {
                    error = $"无法识别位点 {id} 的等位基因 {alleleId}";
                    return false;
                }
                gene.Alleles.Add(allele);
            }
            result.Genes.Add(id, gene);
        }
        // 仅补齐准确匹配上一版规则的存档，旧个体不凭空获得再生加速。
        if (!result.Genes.ContainsKey("RegrowthRate") && compatibility != RuleCompatibility.Ignore && !string.IsNullOrWhiteSpace(saved.SchemaId) && genetics.NeedsRegrowth(saved.Version, saved.SchemaId))
            result.Genes.Add("RegrowthRate", new Genotype
            {
                LocusId = "RegrowthRate",
                Alleles = Enumerable.Repeat(genetics.ResolveAllele("RegrowthRate", "r")!, result.Ploidy).ToList()
            });
        error = "基因组校验失败";
        if (!genetics.ValidateSeedData(result))
            return false;
        error = string.Empty;
        upgrade = saved.Chromosomes == null || saved.Version == 1 || saved.SchemaId != genetics.SchemaId;
        genome = result;
        return true;
    }

    /// <summary>同步模板物品。未标记的旧物品仅在与旧版默认或当前模板完全匹配时跟随。</summary>
    public string SyncTemplate(string value, string seedId, bool? followsTemplate, out bool follows)
    {
        follows = false;
        if (!TryDecode(value, out var saved, out _, out bool upgrade) || saved.SourceId != seedId)
            return value;
        if (!saved.IsAbnormalSeed && saved.Ploidy >= 2 && followsTemplate != false)
        {
            var initial = genetics.CreateInitialGenome(seedId);
            follows = followsTemplate == true || saved.IsSameGenotype(initial) || MatchesPreviousDefault(saved);
            if (follows)
                return Encode(initial);
        }
        return upgrade ? Encode(saved) : value;
    }

    // 旧档没有相位。按原始 ID 确定性对齐，不能声称恢复了历史连锁关系。
    internal static bool Migrate(Dictionary<string,string[]> genes, bool sort = true)
    {
        foreach (var copies in genes.Values)
        {
            if (copies == null || copies.Any(string.IsNullOrWhiteSpace)) return false;
            if (sort) Array.Sort(copies, StringComparer.Ordinal);
        }
        if (genes.Remove("Environment", out var env))
        {
            if (env.Length == 0 || env.Any(a => a is not ("C" or "D" or "T"))) return false;
            foreach (string id in env.Distinct())
            {
                string locus = id == "C" ? "Cold" : id == "T" ? "Heat" : "Drought";
                if (!genes.TryAdd(locus, env.Select(a => a == id ? id : id.ToLowerInvariant()).ToArray())) return false;
            }
        }
        if (genes.TryGetValue("FlowerColor", out var pigment))
            genes["FlowerColor"] = pigment.Select(a => a switch { "a" => "F+", "b" => "F-", _ => a }).ToArray();
        return true;
    }

    private static bool MatchesPreviousDefault(GenomeData genome)
    {
        if (genome.Ploidy != 2) return false;
        bool Matches(string id, string first, string second) => genome.Genes.TryGetValue(id, out var gene)
            && gene.Alleles.Select(a => a.Id).OrderBy(a => a, StringComparer.Ordinal)
                .SequenceEqual(new[] { first, second });
        if (!Matches("Stability", "S", "s")) return false;
        if (genome.Genes.Count == 3)
            return Matches("GrowthRate", "a", "a") && Matches("Yield", "b", "b");
        if (genome.Genes.Count != 4) return false;
        bool Pair(string a, string b, string c, string d, string e, string f) =>
            Matches("GrowthRate", a, b) && Matches("Yield", c, d) && Matches("RegrowthRate", e, f);
        return genome.SourceId switch
        {
            "472" => Pair("a", "a", "B", "b", "r", "r"),
            "745" => Pair("A", "a", "B", "B", "R", "r"),
            _ => Pair("A", "a", "B", "B", "r", "r") || genome.SourceId switch
            {
                "473" => Pair("A-", "a", "B+", "b", "R+", "r"),
                "475" => Pair("A+", "a", "B-", "b", "r", "r"),
                "481" => Pair("A", "A", "B", "b", "R-", "r"),
                _ => false
            }
        };
    }

    /// <summary>恢复适用于种植或制种的有效个体，不重新抽取异常状态。</summary>
    public bool TryDecodeViable(string value, out GenomeData genome) =>
        TryDecode(value, out genome) && genetics.CanSeedGerminate(genome);

    /// <summary>只允许来源与种子一致且能存活的个体进入种植流程。</summary>
    public bool CanPlant(string seedId, string value) =>
        TryDecodeViable(value, out var seed) && seed.SourceId == seedId;

    /// <summary>在游戏允许堆叠的前提下，额外比较来源、种子状态和无序基因型。</summary>
    public bool CanStack(string? first, string? second)
    {
        if (first == second)
        {
            if (first == null || first == lastValidStack) return true;
            if (!TryDecode(first, out _)) return false;
            lastValidStack = first;
            return true;
        }
        return TryDecode(first, out var a) && TryDecode(second, out var b)
            && a.SourceId == b.SourceId && a.BirthWindow == b.BirthWindow && a.IsAbnormalSeed == b.IsAbnormalSeed && a.IsSameGenotype(b);
    }

    /// <summary>每轮只生成一次常规产物，读档及收获重试复用原结果。</summary>
    public string? PrepareHarvest(string seedId, string mother, string? pending)
    {
        if (!TryDecode(mother, out var genome) || genome.SourceId != seedId ||
            !genetics.CanSeedGerminate(genome))
            return null;
        if (pending != null)
            return TryDecode(pending, out var product) && product.SourceId == seedId &&
                product.Ploidy == genome.Ploidy && genetics.CanSeedGerminate(product) ? pending : null;

        return Encode(genetics.ApplyMaturityMutation(genome));
    }
}
