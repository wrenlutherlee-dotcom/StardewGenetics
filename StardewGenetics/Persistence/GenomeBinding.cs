using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Persistence;

/// <summary>将个体基因组转换为物品与作物可共用的版本化存档数据。</summary>
public sealed class GenomeBinding
{
    private readonly GeneticsService genetics;

    private sealed record StoredGenome(int Version, string SchemaId, string SourceId,
        int Ploidy, bool IsAbnormalSeed, Dictionary<string, string[]> Genes);

    /// <summary>使用当前存档的遗传规则恢复副本。</summary>
    public GenomeBinding(GeneticsService genetics)
    {
        this.genetics = genetics;
    }

    /// <summary>为无附加数据的普通种子或旧作物创建初始数据。</summary>
    public string Initial(string seedId) => Encode(genetics.CreateInitialGenome(seedId));

    /// <summary>只保存等位基因 ID，统一位点和副本顺序。</summary>
    public string Encode(GenomeData genome)
    {
        if (!genetics.ValidateSeedData(genome) || string.IsNullOrWhiteSpace(genome.SourceId))
            throw new ArgumentException("无法保存无效或未知来源的个体。", nameof(genome));

        var genes = genome.Genes.OrderBy(p => p.Key, StringComparer.Ordinal)
            .ToDictionary(p => p.Key, p => p.Value.Alleles.Select(a => a.Id)
                .OrderBy(id => id, StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);
        return JsonSerializer.Serialize(new StoredGenome(2, genome.SchemaId, genome.SourceId,
            genome.Ploidy, genome.IsAbnormalSeed, genes));
    }

    /// <summary>拒绝损坏或不兼容的数据。调用方须保留原文，不能回退为新个体。</summary>
    public bool TryDecode(string? value, out GenomeData genome) => TryDecode(value, out genome, out _);

    // 默认配置在加入再生位点前后的历史指纹。仅映射到对应结构，仍须校验当前定义。
    private string? ResolveVersion1(string id)
    {
        if (id == genetics.Version1SchemaId)
            return genetics.SchemaId;
        if (id == genetics.Version1BeforeRegrowthSchemaId)
            return genetics.BeforeRegrowthSchemaId;
        return id switch
        {
            "B720A35620ACE7EA5711959C2721DDD1E68EA7F4062F2C48BB7AA15DDCA0BD05" =>
                "D581F2AD2D4711ED51FB2D6E834525A4F69AF9B43102366A3039CC79815EE9F5",
            "69E550EC2A7D801537E7A7062E894C6ACEDE5AD6FE51992BD765B2A44CBDCB73" =>
                "1DA90FE016964685A69C9EAD614B7469942B7518AA8F2BEA7B8BE07667206427",
            _ => null
        };
    }

    internal bool TryDecode(string? value, out GenomeData genome, out string error)
        => TryDecode(value, out genome, out error, out _);

    /// <summary>仅升级已验证的旧记录，保留未知或无效数据原文。</summary>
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
        if (saved is not { Ploidy: >= 1 } || string.IsNullOrWhiteSpace(saved.SchemaId) ||
            string.IsNullOrWhiteSpace(saved.SourceId) || saved.Genes == null || saved.Genes.Count == 0)
            return false;

        if (saved.Version is not (1 or 2))
        {
            error = $"不支持的遗传数据版本 {saved.Version}";
            return false;
        }
        string? schema = saved.Version == 1 ? ResolveVersion1(saved.SchemaId) : saved.SchemaId;
        bool legacy = genetics.NeedsRegrowth(schema);
        if (!genetics.MatchesSchema(schema) && (!legacy || saved.Genes.ContainsKey("RegrowthRate")))
        {
            error = $"遗传规则不兼容，存档 v{saved.Version} {saved.SchemaId}，当前 v2 {genetics.SchemaId}";
            return false;
        }

        var result = new GenomeData
        {
            SchemaId = genetics.SchemaId, SourceId = saved.SourceId,
            Ploidy = saved.Ploidy, IsAbnormalSeed = saved.IsAbnormalSeed
        };
        foreach (var (id, copies) in saved.Genes)
        {
            if (copies == null || copies.Length != saved.Ploidy)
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
        if (legacy)
            result.Genes.Add("RegrowthRate", new Genotype
            {
                LocusId = "RegrowthRate",
                Alleles = Enumerable.Repeat(genetics.ResolveAllele("RegrowthRate", "r")!, result.Ploidy).ToList()
            });
        error = "基因组校验失败";
        if (!genetics.ValidateSeedData(result))
            return false;
        error = string.Empty;
        upgrade = saved.Version == 1 || schema != genetics.SchemaId;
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
            return true;
        return TryDecode(first, out var a) && TryDecode(second, out var b)
            && a.SourceId == b.SourceId && a.IsAbnormalSeed == b.IsAbnormalSeed && a.IsSameGenotype(b);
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
