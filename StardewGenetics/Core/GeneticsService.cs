using StardewGenetics.Core.Data;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace StardewGenetics.Core;

/// <summary>按固定遗传配置处理个体、配子和突变。</summary>
public sealed partial class GeneticsService
{
    private readonly GeneticsConfig config;
    private readonly Random random;
    private readonly bool allowStabilityMutation;

    private static bool IsProbability(double value) => value >= 0 && value <= 1;

    private bool Roll(double chance) => chance >= 1 || (chance > 0 && random.NextDouble() < chance);

    /// <summary>当前遗传规则的稳定指纹。</summary>
    public string SchemaId { get; }
    internal string? BeforeRegrowthSchemaId { get; }
    internal string Version1SchemaId { get; }
    internal string? Version1BeforeRegrowthSchemaId { get; }

    /// <summary>校验配置并保存独立的规则快照。</summary>
    public GeneticsService(GeneticsConfig config, Random? random = null, bool allowStabilityMutation = false)
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.random = random ?? new Random();
        this.allowStabilityMutation = allowStabilityMutation;

        if (!ValidateConfiguration())
            throw new ArgumentException("遗传配置无效，请检查位点、突变概率和作物模板（至少二倍体）。", nameof(config));

        this.config = config.Snapshot();
        SchemaId = ComputeSchemaId();
        Version1SchemaId = ComputeSchemaId(version1: true);
        BeforeTraitsSchemaId = ComputeSchemaId(beforeTraits: true);
        BeforeVariantsSchemaId = ComputeSchemaId(beforeVariants: true, beforeTraits: true);
        if (ResolveAllele("RegrowthRate", "r") != null)
        {
            BeforeRegrowthSchemaId = ComputeSchemaId(excludeRegrowth: true);
            BeforeBothSchemaId = ComputeSchemaId(excludeRegrowth: true, beforeVariants: true, beforeTraits: true);
            Version1BeforeRegrowthSchemaId = ComputeSchemaId(excludeRegrowth: true, version1: true);
        }
    }

    // 仅排除对应历史版本尚未加入的位点和变体，其他结构仍须精确匹配。
    private string BeforeTraitsSchemaId { get; }
    private string BeforeVariantsSchemaId { get; }
    private string? BeforeBothSchemaId { get; }
    internal bool MatchesSchema(string? schema) =>
        schema == SchemaId || schema == BeforeTraitsSchemaId || schema == BeforeVariantsSchemaId;
    internal bool NeedsRegrowth(string? schema) =>
        schema != null && (schema == BeforeRegrowthSchemaId || schema == BeforeBothSchemaId);

    private static bool IsVariant(string locus, string id) => locus switch
    {
        "GrowthRate" => id is "A+" or "A-",
        "Yield" => id is "B+" or "B-",
        "RegrowthRate" => id is "R+" or "R-",
        _ => false
    };

    private string ComputeSchemaId(bool excludeRegrowth = false, bool version1 = false, bool beforeVariants = false, bool beforeTraits = false)
    {
        var builder = new StringBuilder();
        // 仅为核验旧存档保留原来的参数和顺序。
        if (version1)
        {
            foreach (double chance in new[] { config.AbnormalSegregationChance, config.AbnormalSeedChance, config.BaseMutationChance })
                AppendSchemaToken(builder, chance.ToString("R", CultureInfo.InvariantCulture));
            AppendSchemaToken(builder, allowStabilityMutation.ToString());
        }
        else
            AppendSchemaToken(builder, "sg-v2");

        foreach (var locusEntry in config.Loci.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            GeneLocus locus = locusEntry.Value;
            if (beforeTraits && locus.Id is "Quality" or "Value" or "Nutrition" or "Healing")
                continue;
            if (excludeRegrowth && locus.Id == "RegrowthRate")
                continue;
            var alleles = locus.Alleles.Where(a => !beforeVariants || !IsVariant(locus.Id, a.Id)).ToList();
            var directions = locus.Mutations.Where(r => !beforeVariants ||
                (!IsVariant(locus.Id, r.From) && !IsVariant(locus.Id, r.To))).ToList();
            AppendSchemaToken(builder, locus.Id);
            AppendSchemaToken(builder, version1 ? locus.MutationChance.ToString("R", CultureInfo.InvariantCulture)
                : alleles.Count.ToString(CultureInfo.InvariantCulture));

            foreach (var allele in alleles.OrderBy(item => item.Id, StringComparer.Ordinal))
            {
                AppendSchemaToken(builder, allele.Id);
                AppendSchemaToken(builder, allele.Dominance.ToString(CultureInfo.InvariantCulture));
            }

            if (!version1)
                AppendSchemaToken(builder, directions.Count.ToString(CultureInfo.InvariantCulture));
            foreach (var mutation in directions
                         .OrderBy(item => item.From, StringComparer.Ordinal)
                         .ThenBy(item => item.To, StringComparer.Ordinal)
                         .ThenBy(item => item.Chance))
            {
                AppendSchemaToken(builder, mutation.From);
                AppendSchemaToken(builder, mutation.To);
                if (version1)
                    AppendSchemaToken(builder, mutation.Chance.ToString("R", CultureInfo.InvariantCulture));
            }
        }

        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexString(hash);
    }
    private static void AppendSchemaToken(StringBuilder builder, string value)
    {
        builder.Append(value.Length.ToString(CultureInfo.InvariantCulture));
        builder.Append(':');
        builder.Append(value);
        builder.Append(';');
    }

    /// <summary>
    /// 验证整个遗传配置是否合法。
    /// </summary>
    public bool ValidateConfiguration()
    {
        if (!IsProbability(config.AbnormalSegregationChance) ||
            !IsProbability(config.AbnormalSeedChance) ||
            !IsProbability(config.BaseMutationChance))
            return false;

        if (config.Loci == null || config.Loci.Count == 0)
            return false;

        // 验证全局基因位点库。
        foreach (var entry in config.Loci)
        {
            string locusId = entry.Key;
            GeneLocus locus = entry.Value;

            if (string.IsNullOrWhiteSpace(locusId) || locus == null)
                return false;

            // 位点 ID 必须与字典 Key 一致。
            if (locus.Id != locusId || !IsProbability(locus.MutationChance) ||
                !double.IsFinite(locus.ExtraDominantBonus) || locus.ExtraDominantBonus < 0)
                return false;

            if (locus.Alleles == null || locus.Alleles.Count == 0)
                return false;

            if (locus.Effect is { } effect &&
                (!double.IsFinite(effect.BaseValue) || effect.BaseValue < 0 ||
                 !double.IsFinite(effect.MaxValue) || effect.MaxValue < 0 ||
                 (locusId is "GrowthRate" or "RegrowthRate" && effect.MaxValue > 1) ||
                 (locusId == "Quality" && effect.MaxValue > 3) ||
                 (locusId == "Yield" && effect.MaxValue > int.MaxValue)))
                return false;

            // 检查等位基因定义。
            var alleleIds = new HashSet<string>(StringComparer.Ordinal);

            foreach (var allele in locus.Alleles)
            {
                if (allele == null ||
                    string.IsNullOrWhiteSpace(allele.Id))
                    return false;

                // 同一个位点不能存在重复的等位基因 ID。
                if (!alleleIds.Add(allele.Id))
                    return false;
            }

            // 稳定性计算只定义了 S 和 s，避免其他 ID 被误判为完全稳定。
            if (locusId == StabilityLocus && alleleIds.Any(id => id != "S" && id != "s"))
                return false;

            // 检查突变规则。
            if (locus.Mutations == null)
                return false;

            foreach (var rule in locus.Mutations)
            {
                if (rule == null)
                    return false;

                if (string.IsNullOrWhiteSpace(rule.From) ||
                    string.IsNullOrWhiteSpace(rule.To))
                    return false;

                // 突变来源和目标必须属于当前位点。
                if (!alleleIds.Contains(rule.From) ||
                    !alleleIds.Contains(rule.To))
                    return false;

                if (!double.IsFinite(rule.Chance) || rule.Chance < 0 || rule.From == rule.To)
                    return false;
            }
        }

        // 验证全局默认基因组。
        if (!ValidateGenomeDefinition(config.Global))
            return false;

        // 验证作物专属基因组。
        if (config.Crops == null)
            return false;

        foreach (var entry in config.Crops)
        {
            if (string.IsNullOrWhiteSpace(entry.Key))
                return false;

            if (!ValidateGenomeDefinition(entry.Value))
                return false;
        }

        return true;
    }

    /// <summary>
    /// 验证初始基因组配置。
    /// </summary>
    private bool ValidateGenomeDefinition(GenomeDefinition definition)
    {
        if (definition == null)
            return false;

        if (definition.Ploidy < 2)
            return false;

        if (definition.Genes == null || definition.Genes.Count == 0)
            return false;

        var required = definition.RequiredLoci ?? config.Global.RequiredLoci;
        if (required != null && required.Any(id =>
                string.IsNullOrWhiteSpace(id) || !definition.Genes.ContainsKey(id)))
            return false;

        foreach (var entry in definition.Genes)
        {
            string locusId = entry.Key;
            List<string> alleleIds = entry.Value;

            if (string.IsNullOrWhiteSpace(locusId))
                return false;

            if (!config.Loci.TryGetValue(locusId, out var locus))
                return false;

            if (alleleIds == null || alleleIds.Count != definition.Ploidy)
                return false;

            foreach (string alleleId in alleleIds)
            {
                if (string.IsNullOrWhiteSpace(alleleId))
                    return false;

                if (!locus.Alleles.Any(a => a.Id == alleleId))
                    return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 根据作物 ID 创建初始基因组。
    /// 优先使用作物专属配置，否则使用全局配置。
    /// 初始化时不执行突变。
    /// </summary>
    /// 
    public GenomeData CreateInitialGenome(string cropId)
    {
        if (string.IsNullOrWhiteSpace(cropId))
            throw new ArgumentException("作物 ID 不能为空。", nameof(cropId));

        GenomeDefinition definition;

        if (config.Crops.TryGetValue(cropId, out var cropDefinition))
        {
            definition = cropDefinition;
        }
        else
        {
            definition = config.Global;
        }

        if (definition == null)
            throw new InvalidOperationException("基因组配置不存在。");

        if (definition.Genes == null || definition.Ploidy < 2)
            throw new InvalidOperationException(
                $"作物 {cropId} 的基因组配置无效。");

        var genome = new GenomeData
        {
            SourceId = cropId,
            Ploidy = definition.Ploidy,
            SchemaId = this.SchemaId
           
        };

        foreach (var geneEntry in definition.Genes)
        {
            string locusId = geneEntry.Key;
            List<string> alleleIds = geneEntry.Value;

            if (!config.Loci.TryGetValue(locusId, out var locus))
            {
                throw new InvalidOperationException(
                    $"作物 {cropId} 引用了不存在的基因位点 {locusId}。");
            }

            if (alleleIds == null || alleleIds.Count != definition.Ploidy)
            {
                throw new InvalidOperationException(
                    $"作物 {cropId} 的位点 {locusId} 必须配置 {definition.Ploidy} 个等位基因。");
            }

            var genotype = new Genotype
            {
                LocusId = locusId
            };

            foreach (string alleleId in alleleIds)
            {
                if (string.IsNullOrWhiteSpace(alleleId))
                {
                    throw new InvalidOperationException(
                        $"作物 {cropId} 的位点 {locusId} 存在空等位基因 ID。");
                }

                AlleleDefinition? allele = locus.Alleles
                    .FirstOrDefault(a => a.Id == alleleId);

                if (allele == null)
                {
                    throw new InvalidOperationException(
                        $"作物 {cropId} 的位点 {locusId} 不存在等位基因 {alleleId}。");
                }

                genotype.Alleles.Add(allele);
            }

            if (!ValidateGenotype(genotype, locus))
            {
                throw new InvalidOperationException(
                    $"作物 {cropId} 的位点 {locusId} 存在非法基因型。");
            }

            genome.Genes.Add(locusId, genotype);
        }

        return genome;
    }

    /// <summary>判断指定副本是否存在有效的人工诱导方向。</summary>
    public bool CanInduce(string locus, string allele) =>
        config.Loci.TryGetValue(locus, out var definition) &&
        definition.Mutations.Any(r => r.From == allele && r.To != allele && r.Chance > 0);

    internal AlleleDefinition Induce(string locus, string allele)
    {
        var rules = config.Loci[locus].Mutations
            .Where(r => r.From == allele && r.To != allele && r.Chance > 0).ToList();
        double scale = rules.Max(r => r.Chance);
        double pick = random.NextDouble() * rules.Sum(r => r.Chance / scale);
        foreach (var rule in rules)
        {
            pick -= rule.Chance / scale;
            if (pick < 0)
                return ResolveAllele(locus, rule.To)!;
        }
        return ResolveAllele(locus, rules[^1].To)!;
    }

    internal int SplitCount(int count) => GetNormalGametePloidy(count);

    internal List<AlleleDefinition> ShuffleCopies(List<AlleleDefinition> source)
    {
        var shuffled = source.ToList();
        for (int i = shuffled.Count - 1; i > 0; i--)
        {
            int j = random.Next(i + 1);
            (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
        }
        return shuffled;
    }

    /// <summary>只检查配子组合资格，不抽取异常结果或子代来源。</summary>
    public bool CanCombineGametes(GameteData first, GameteData second) =>
        TryGetCombinedPloidy(first, second, out _);

    /// <summary>逐位点合计实际副本，返回互补子代的唯一倍性。</summary>
    public bool TryGetCombinedPloidy(GameteData first, GameteData second, out int ploidy)
    {
        ploidy = 0;
        if (!ValidateGameteStructure(first) || !ValidateGameteStructure(second)
            || (!first.IsSourceUnrestricted && !second.IsSourceUnrestricted && first.SourceId != second.SourceId)
            || (first.IsEmpty && !first.IsSourceUnrestricted) || (second.IsEmpty && !second.IsSourceUnrestricted))
            return false;

        int expected = 0;
        foreach (var id in first.Genes.Keys.Union(second.Genes.Keys))
        {
            int count = (first.Genes.GetValueOrDefault(id)?.Count ?? 0)
                + (second.Genes.GetValueOrDefault(id)?.Count ?? 0);
            if (expected != 0 && count != expected)
                return false;
            expected = count;
        }
        ploidy = expected;
        return expected > 0;
    }

    private void ValidateParent(GenomeData genome)
    {
        if (!ValidateGenome(genome))
            throw new ArgumentException("亲本必须为有效的二倍体或多倍体。", nameof(genome));

        if (!CanSeedGerminate(genome))
            throw new InvalidOperationException("异常种子或未知来源不能作为亲本。");
    }

    private int GetNormalGametePloidy(int n) => n / 2 + (n % 2 == 0 ? 0 : random.Next(2));

    private int GetGametePloidy(int n)
    {
        if (!Roll(config.AbnormalSegregationChance))
            return GetNormalGametePloidy(n);

        // 条件二项分布：两侧对称，先选一侧，再从靠近中间处向外递推组合数比值。
        // 避免大倍性下阶乘溢出，也避免极端随机源导致无限拒绝采样。
        int edge = n / 2 - 1;
        double total = 1, weight = 1;
        for (int i = edge; i > 0; i--)
        {
            weight *= (double)i / (n - i + 1);
            total += weight;
        }

        double pick = random.NextDouble() * total;
        int k = edge;
        weight = 1;
        while (k > 0 && pick >= weight)
        {
            pick -= weight;
            weight *= (double)k / (n - k + 1);
            k--;
        }
        return random.Next(2) == 0 ? k : n - k;
    }

    /// <summary>从至少为二倍体的可存活亲本中有放回抽取配子。</summary>
    public GameteData ExtractGamete(GenomeData genome)
    {
        ValidateParent(genome);

        var gamete = new GameteData
        {
            SchemaId = genome.SchemaId,
            SourceId = genome.SourceId,
            Ploidy = GetGametePloidy(genome.Ploidy)
        };

        if (gamete.Ploidy == 0)
            return gamete;

        foreach (var geneEntry in genome.Genes)
        {
            Genotype genotype = geneEntry.Value;

            List<AlleleDefinition> alleles = genotype.Alleles;

            var gameteAlleles = new List<AlleleDefinition>();
            // 有放回随机提取
            for (int i = 0; i < gamete.Ploidy; i++)
            {
                int index = random.Next(alleles.Count);
                gameteAlleles.Add(alleles[index]);
            }

            gamete.Genes.Add(geneEntry.Key, gameteAlleles);
        }

        gamete.Ploidy = gamete.ResolvePloidy(genome.Ploidy / 2);
        return gamete;
    }
    /// <summary>
    /// 从基因组中有放回提取指定数量配子。
    /// </summary>
    public List<GameteData> ExtractGametes(
        GenomeData genome,
        int count)
    {
        if (count <= 0)
            throw new ArgumentOutOfRangeException(nameof(count));

        var gametes = new List<GameteData>(count);

        for (int i = 0; i < count; i++)
        {
            gametes.Add(ExtractGamete(genome));
        }

        return gametes;
    }

    /// <summary>
    /// 从基因组中无放回提取配子，完全分离得到两个配子。
    /// 每个位点随机分配等位基因副本，两个配子互为补集。
    /// </summary>
    public List<GameteData> ExtractGametesSegregation(GenomeData genome)
    {
        ValidateParent(genome);
        int ploidy = GetNormalGametePloidy(genome.Ploidy);

        var gamete1 = new GameteData
        {
            SchemaId = genome.SchemaId,
            SourceId = genome.SourceId,
            Ploidy = ploidy
        };

        var gamete2 = new GameteData
        {
            SchemaId = genome.SchemaId,
            SourceId = genome.SourceId,
            Ploidy = genome.Ploidy - ploidy
        };

        foreach (var geneEntry in genome.Genes)
        {
            List<AlleleDefinition> sourceAlleles =
                geneEntry.Value.Alleles;

            // 随机打乱所有等位基因副本。
            var shuffled = ShuffleCopies(sourceAlleles);

            // 按倍性分配到两个配子。
            gamete1.Genes.Add(
                geneEntry.Key,
                shuffled.Take(ploidy).ToList());

            gamete2.Genes.Add(
                geneEntry.Key,
                shuffled.Skip(ploidy).ToList());
        }

        gamete1.Ploidy = gamete1.ResolvePloidy(genome.Ploidy / 2);
        gamete2.Ploidy = gamete2.ResolvePloidy(genome.Ploidy / 2);
        return new List<GameteData> { gamete1, gamete2 };
    }

    /// <summary>
    /// 尝试组合两个配子，生成新的基因组。
    /// 组合成功后另行调用 GetSeedStatus 判断种子能否存活。
    /// </summary>
    public bool TryCombineGametes(
        GameteData first,
        GameteData second,
        out GenomeData genome)
    {

        genome = new GenomeData();

        if (!TryGetCombinedPloidy(first, second, out int ploidy))
            return false;
        genome.SchemaId = SchemaId;
        genome.Ploidy = ploidy;
        foreach (string id in first.Genes.Keys.Union(second.Genes.Keys))
        {
            var gene = new Genotype { LocusId = id, Alleles = new() };
            if (first.Genes.TryGetValue(id, out var a)) gene.Alleles.AddRange(a);
            if (second.Genes.TryGetValue(id, out var b)) gene.Alleles.AddRange(b);
            genome.Genes.Add(id, gene);
        }

        bool both = first.IsSourceUnrestricted && second.IsSourceUnrestricted;
        bool same = first.SourceId == second.SourceId;
        double factor = both && same ? 0.5
            : first.IsSourceUnrestricted || second.IsSourceUnrestricted ? 0.75 : 1;
        genome.IsAbnormalSeed = Roll(config.AbnormalSeedChance * factor) || ploidy == 1;
        genome.SourceId = !first.IsSourceUnrestricted ? first.SourceId
            : !second.IsSourceUnrestricted ? second.SourceId
            : same || random.Next(2) == 0 ? first.SourceId : second.SourceId;
        return true;
    }
    /// <summary>
    /// 获取作物的原始倍性。
    /// </summary>
    public int GetOriginalPloidy(string cropId)
    {
        if (string.IsNullOrWhiteSpace(cropId))
            throw new ArgumentException("作物 ID 不能为空。", nameof(cropId));

        return GetDefinition(cropId).Ploidy;
    }

    /// <summary>区分正常种子、异常种子与尚无确定作物来源的组合结果。</summary>
    public SeedStatus GetSeedStatus(GenomeData genome)
    {
        if (!ValidateGenome(genome) || genome.IsAbnormalSeed)
            return SeedStatus.Abnormal;
        if (string.IsNullOrWhiteSpace(genome.SourceId))
            return SeedStatus.UnknownSource;

        var definition = GetDefinition(genome.SourceId);
        var required = definition.RequiredLoci ?? config.Global.RequiredLoci;
        if (Math.Abs(genome.Ploidy - definition.Ploidy) > 1 ||
            (required != null && !required.All(genome.Genes.ContainsKey)))
            return SeedStatus.Abnormal;

        return SeedStatus.Normal;
    }

    /// <summary>仅允许来源确定且符合原始倍性窗口及生存位点要求的种子萌发。</summary>
    public bool CanSeedGerminate(GenomeData genome) => GetSeedStatus(genome) == SeedStatus.Normal;

    /// <summary>
    /// 验证基因组是否合法。
    /// 只验证基因组实际包含的基因位点，不要求拥有全部全局位点。
    /// </summary>
    public bool ValidateGenome(GenomeData genome) =>
        genome is { Ploidy: >= 2 } && ValidateSeedData(genome);

    // 单倍体异常种子允许存档，但不得作为植株或亲本。
    internal bool ValidateSeedData(GenomeData genome)
    {
        if (genome == null || genome.Genes == null)
            return false;

        if (genome.Genes.Count == 0)
            return false;

        if (genome.Ploidy < 1 || (genome.Ploidy == 1 && !genome.IsAbnormalSeed) || genome.SchemaId != SchemaId)
            return false;

        foreach (var geneEntry in genome.Genes)
        {
            string locusId = geneEntry.Key;
            Genotype genotype = geneEntry.Value;

            // 检查基因位点是否存在于全局配置。
            if (!config.Loci.TryGetValue(locusId, out var locus))
                return false;

            if (genotype == null)
                return false;

            // 检查基因型所属位点是否与字典 Key 一致。
            if (genotype.LocusId != locusId)
                return false;

            // 验证基因型及其等位基因。
            if (!ValidateGenotype(genotype, locus) || genotype.Alleles.Count != genome.Ploidy)
                return false;
        }

        return true;
    }

    private GenomeDefinition GetDefinition(string cropId)
    {
        if (config.Crops.TryGetValue(cropId, out var definition))
            return definition;

        return config.Global;
    }

    /// <summary>判断是否处于自然受精窗口。互补资格另按双方实际副本判断。</summary>
    public bool ValidateGamete(GameteData gamete)
    {
        if (!ValidateGameteStructure(gamete) || !gamete.IsBalanced)
            return false;

        int p = GetOriginalPloidy(gamete.SourceId);
        return gamete.Ploidy >= p / 2 && gamete.Ploidy <= p / 2 + p % 2;
    }

    // 编辑数据只提供 ID，属性一律取自当前配置快照。
    internal AlleleDefinition? ResolveAllele(string locusId, string id)
    {
        return config.Loci.TryGetValue(locusId, out var locus)
            ? locus.Alleles.FirstOrDefault(a => a.Id == id)
            : null;
    }

    /// <summary>检查可供编辑的配子数据，允许倍性异常，不允许丢失来源。</summary>
    public bool ValidateGameteStructure(GameteData gamete)
    {
        if (gamete == null || gamete.Genes == null ||
            gamete.SchemaId != SchemaId || gamete.Ploidy < 0 ||
            string.IsNullOrWhiteSpace(gamete.SourceId))
            return false;

        if (gamete.Ploidy == 0 || gamete.Genes.Count == 0)
            return gamete.Ploidy == 0 && gamete.Genes.Count == 0;

        foreach (var geneEntry in gamete.Genes)
        {
            string locusId = geneEntry.Key;
            List<AlleleDefinition> alleles = geneEntry.Value;

            if (!config.Loci.TryGetValue(locusId, out var locus))
                return false;

            if (alleles == null || alleles.Count == 0)
                return false;

            foreach (var allele in alleles)
            {
                if (allele == null || string.IsNullOrWhiteSpace(allele.Id))
                    return false;

                // 只检查等位基因是否属于当前位点。
                // 不限制重复数量。
                if (!locus.Alleles.Any(a => a.Id == allele.Id))
                    return false;
            }
        }

        return !gamete.IsBalanced || gamete.Genes.First().Value.Count == gamete.Ploidy;
    }

    /// <summary>验证基因型是否合法。</summary>
    private bool ValidateGenotype(Genotype genotype, GeneLocus locus)
    {
        if (genotype == null || locus == null)
            return false;

        if (genotype.LocusId != locus.Id)
            return false;

        if (genotype.Alleles == null || genotype.Alleles.Count == 0)
            return false;

        foreach (var allele in genotype.Alleles)
        {
            if (allele == null || string.IsNullOrWhiteSpace(allele.Id))
                return false;

            if (!locus.Alleles.Any(a => a.Id == allele.Id))
                return false;
        }

        return true;
    }
}
