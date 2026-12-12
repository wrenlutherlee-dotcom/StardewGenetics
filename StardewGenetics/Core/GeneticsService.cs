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
    }

    private string ComputeSchemaId()
    {
        var builder = new StringBuilder();
        foreach (double chance in new[] { config.AbnormalSegregationChance, config.AbnormalSeedChance, config.BaseMutationChance })
            AppendSchemaToken(builder, chance.ToString("R", CultureInfo.InvariantCulture));
        AppendSchemaToken(builder, allowStabilityMutation.ToString());

        foreach (var locusEntry in config.Loci.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            GeneLocus locus = locusEntry.Value;
            AppendSchemaToken(builder, locus.Id);
            AppendSchemaToken(builder, locus.MutationChance.ToString("R", CultureInfo.InvariantCulture));

            foreach (var allele in locus.Alleles.OrderBy(item => item.Id, StringComparer.Ordinal))
            {
                AppendSchemaToken(builder, allele.Id);
                AppendSchemaToken(builder, allele.Dominance.ToString(CultureInfo.InvariantCulture));
            }

            foreach (var mutation in locus.Mutations
                         .OrderBy(item => item.From, StringComparer.Ordinal)
                         .ThenBy(item => item.To, StringComparer.Ordinal)
                         .ThenBy(item => item.Chance))
            {
                AppendSchemaToken(builder, mutation.From);
                AppendSchemaToken(builder, mutation.To);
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
            if (locus.Id != locusId || !IsProbability(locus.MutationChance))
                return false;

            if (locus.Alleles == null || locus.Alleles.Count == 0)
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

    private static bool CanCombineGametes(GameteData first, GameteData second)
    {
        return first.IsSourceUnrestricted || second.IsSourceUnrestricted ||
               first.SourceId == second.SourceId;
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
            var shuffled = sourceAlleles.ToList();
            for (int i = shuffled.Count - 1; i > 0; i--)
            {
                int j = random.Next(i + 1);
                (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
            }

            // 按倍性分配到两个配子。
            gamete1.Genes.Add(
                geneEntry.Key,
                shuffled.Take(ploidy).ToList());

            gamete2.Genes.Add(
                geneEntry.Key,
                shuffled.Skip(ploidy).ToList());
        }

        return new List<GameteData>
    {
            gamete1,
            gamete2
    };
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

        if (!ValidateGamete(first) || !ValidateGamete(second))
            return false;

        // 校验遗传配置兼容性和配子来源规则。
        if (!CanCombineGametes(first, second))
            return false;

        genome.SchemaId = SchemaId;

        // 两个配子必须拥有相同的基因位点集合。
        if (first.Genes.Count != second.Genes.Count)
            return false;

        int offspringPloidy = first.Ploidy + second.Ploidy;

        if (offspringPloidy <= 0)
            return false;

        genome.Ploidy = offspringPloidy;

        foreach (var geneEntry in first.Genes)
        {
            string locusId = geneEntry.Key;
            List<AlleleDefinition> firstAlleles = geneEntry.Value;

            if (!second.Genes.TryGetValue(locusId, out var secondAlleles))
                return false;

            if (!config.Loci.TryGetValue(locusId, out var locus))
                return false;

            // 合并两个配子的全部等位基因。
            var combinedAlleles = new List<AlleleDefinition>(
                firstAlleles.Count + secondAlleles.Count);

            combinedAlleles.AddRange(firstAlleles);
            combinedAlleles.AddRange(secondAlleles);

            // 检查合并后的等位基因数量是否符合后代倍性。
            if (combinedAlleles.Count != offspringPloidy)
                return false;

            var genotype = new Genotype
            {
                LocusId = locusId,
                Alleles = combinedAlleles
            };

            if (!ValidateGenotype(genotype, locus))
                return false;

            genome.Genes.Add(locusId, genotype);
        }

        if (!ValidateGenome(genome))
            return false;

        bool both = first.IsSourceUnrestricted && second.IsSourceUnrestricted;
        bool same = first.SourceId == second.SourceId;
        double factor = both && same ? 0.5
            : first.IsSourceUnrestricted || second.IsSourceUnrestricted ? 0.75 : 1;
        genome.IsAbnormalSeed = Roll(config.AbnormalSeedChance * factor);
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
    public bool ValidateGenome(GenomeData genome)
    {
        if (genome == null || genome.Genes == null)
            return false;

        if (genome.Genes.Count == 0)
            return false;

        if (genome.Ploidy < 2 || genome.SchemaId != SchemaId)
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

    /// <summary>按保留的来源和初代倍性动态判断配子能否参与受精。</summary>
    public bool ValidateGamete(GameteData gamete)
    {
        if (!ValidateGameteStructure(gamete))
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

            if (alleles == null || alleles.Count != gamete.Ploidy)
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

        return true;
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
