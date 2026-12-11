using StardewGenetics.Core.Data;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace StardewGenetics.Core;

public sealed class GeneticsService
{
    private readonly GeneticsConfig config;
    private readonly Random random;

    /// <summary>当前遗传规则的稳定指纹。</summary>
    public string SchemaId { get; }

    public GeneticsService(GeneticsConfig config, Random? random = null)
    {
        this.config = config ?? throw new ArgumentNullException(nameof(config));
        this.random = random ?? new Random();

        ValidateConfiguration();

        SchemaId = ComputeSchemaId();
    }

    private string ComputeSchemaId()
    {
        var builder = new StringBuilder();

        foreach (var locusEntry in config.Loci.OrderBy(entry => entry.Key, StringComparer.Ordinal))
        {
            GeneLocus locus = locusEntry.Value;
            AppendSchemaToken(builder, locus.Id);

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
        if (config == null)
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
            if (locus.Id != locusId)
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

                // 概率必须在 0~1 之间。
                if (double.IsNaN(rule.Chance) ||
                    double.IsInfinity(rule.Chance) ||
                    rule.Chance < 0 ||
                    rule.Chance > 1)
                    return false;
            }

            // 同一个来源等位基因的突变概率总和不能超过 1。
            var mutationGroups = locus.Mutations
                .GroupBy(rule => rule.From);

            foreach (var group in mutationGroups)
            {
                if (group.Sum(rule => rule.Chance) > 1.0)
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

        if (definition.Ploidy <= 0)
            return false;

        if (definition.Genes == null || definition.Genes.Count == 0)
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

        if (definition.Genes == null || definition.Ploidy <= 0)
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

                AlleleDefinition allele = locus.Alleles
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

    /// <summary>
    /// 从基因组中随机提取一个配子。
    /// 每个位点随机继承一个等位基因。
    /// </summary>
    private bool CanCombineGametes(
    GameteData first,
    GameteData second)
    {
        // 必须使用相同遗传配置
        if (first.SchemaId != second.SchemaId)
            return false;

        // 普通配子必须来自相同作物
        if (first.Type == GameteType.Normal &&
            second.Type == GameteType.Normal)
        {
            if (first.SourceId != second.SourceId)
                return false;
        }
        else
        {
            // 非普通配子必须拥有解除来源限制的权限
            bool firstUniversal =
                first.Type == GameteType.Universal;

            bool secondUniversal =
                second.Type == GameteType.Universal;

            bool firstModified =
                first.Modifications.HasFlag(
                    GameteModification.IgnoreSourceRestriction);

            bool secondModified =
                second.Modifications.HasFlag(
                    GameteModification.IgnoreSourceRestriction);

            if (!firstUniversal && !secondUniversal &&
                !firstModified && !secondModified)
                return false;
        }

        return true;
    }

    /// <summary>
    /// 从基因组中随机提取一个配子。
    /// 每个位点随机继承一个等位基因。
    /// </summary>
    public GameteData ExtractGamete(GenomeData genome)
    {
        if (!ValidateGenome(genome))
            throw new ArgumentException("基因组数据无效。", nameof(genome));

        var gamete = new GameteData
        {
            SchemaId = genome.SchemaId,
            SourceId = genome.SourceId,
            Ploidy = 1
        };
        int ploidy = 1;
        if (genome.Ploidy % 2 != 0)
        {
            ploidy = random.Next(1, genome.Ploidy - 1);
        }
        else
        {
            ploidy = genome.Ploidy / 2;
        }

        foreach (var geneEntry in genome.Genes)
        {
            Genotype genotype = geneEntry.Value;

            List<AlleleDefinition> alleles = genotype.Alleles;

            var gameteAlleles = new List<AlleleDefinition>();
            // 有放回随机提取
            for (int i = 0; i < ploidy; i++)
            {
                int index = random.Next(alleles.Count);
                gameteAlleles.Add(alleles[index]);
            }

            gamete.Genes.Add(geneEntry.Key, gameteAlleles);
        }

        gamete.Ploidy = ploidy;

        return gamete;
    }
    /// <summary>
    /// 从基因组中有放回提取指定数量配子。
    /// 每个位点随机继承一个等位基因。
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
    /// 每个位点随机继承一个等位基因。
    /// </summary>

    /// <summary>
    /// 从基因组中无放回提取配子，完全分离得到两个配子。
    /// 每个位点随机分配等位基因副本，两个配子互为补集。
    /// </summary>
    public List<GameteData> ExtractGametesSegregation(GenomeData genome)
    {
        if (!ValidateGenome(genome))
            throw new ArgumentException("基因组数据无效。", nameof(genome));

        if (genome.Ploidy < 2)
            throw new InvalidOperationException("亲本倍性必须至少为二倍体。");

        int ploidy;

        // 奇倍体：随机决定两个配子的倍性。
        if (genome.Ploidy % 2 != 0)
        {
            ploidy = random.Next(1, genome.Ploidy);
        }
        else
        {
            ploidy = genome.Ploidy / 2;
        }

        var gamete1 = new GameteData
        {
            SchemaId = genome.SchemaId,
            SourceId=genome.SourceId,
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
            List<AlleleDefinition> shuffled =
                sourceAlleles.OrderBy(_ => random.Next()).ToList();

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
    /// 两个配子在每个位点携带的等位基因数量必须满足特定条件=》和为后代的倍性。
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

        // 只有普通配子同源结合时，子代才具有明确的单一作物来源。
        // 万能配子参与的组合暂记为未知来源，后续由种子类型/杂交来源规则处理。
        string offspringSourceId =
            first.Type == GameteType.Normal && second.Type == GameteType.Normal
                ? first.SourceId
                : string.Empty;

        genome.SchemaId = SchemaId;
        genome.SourceId = offspringSourceId;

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

        return ValidateGenome(genome);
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
    /// <summary>
    /// 验证种子是否能够正常萌发。
    /// 只验证基因组实际包含的基因位点，不要求拥有全部全局位点。
    /// </summary>
    /// <summary>
    /// 验证种子是否能够正常萌发。
    /// 子代倍性允许在原始作物倍性的 ±1 范围内。
    /// 单倍体无法正常萌发。
    /// </summary>
    public bool CanSeedGerminate(GenomeData genome)
    {
        if (!ValidateGenome(genome))
            return false;

        if (string.IsNullOrWhiteSpace(genome.SourceId))
            return false;

        int originalPloidy = GetOriginalPloidy(genome.SourceId);

        // 单倍体必然死亡
        if (genome.Ploidy <= 1)
            return false;

        // 子代倍性不能超出原始倍性的 ±1
        int minPloidy = Math.Max(2, originalPloidy - 1);
        int maxPloidy = originalPloidy + 1;

        if (genome.Ploidy < minPloidy ||
            genome.Ploidy > maxPloidy)
            return false;

        // 每个位点的等位基因数量必须与基因组倍性一致
        foreach (var geneEntry in genome.Genes)
        {
            if (geneEntry.Value.Alleles.Count != genome.Ploidy)
                return false;
        }

        return true;
    }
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

        if (genome.Ploidy <= 0)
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
            if (!ValidateGenotype(genotype, locus))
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

    /// <summary>
    /// 验证配子自身是否合法。
    /// 不限制配子的倍性，只检查等位基因是否合法且不重复。
    /// </summary>
    /// <summary>
    /// 验证配子自身是否合法。
    /// 允许多倍体和重复等位基因。
    /// </summary>
    public bool ValidateGamete(GameteData gamete)
    {
        if (gamete == null || gamete.Genes == null || gamete.Genes.Count == 0)
            return false;

        if (string.IsNullOrWhiteSpace(gamete.SchemaId) ||
            gamete.SchemaId != SchemaId ||
            gamete.Ploidy <= 0 ||
            !Enum.IsDefined(typeof(GameteType), gamete.Type))
            return false;

        if (gamete.Type == GameteType.Normal &&
            string.IsNullOrWhiteSpace(gamete.SourceId))
            return false;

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
    /// <summary>
    /// 作物成熟时执行突变。
    /// 对每个等位基因独立进行突变判定。
    /// </summary>
    public void ApplyMaturityMutation(GenomeData genome)
    {
        if (!ValidateGenome(genome))
            throw new ArgumentException("基因组数据无效。", nameof(genome));

        foreach (var geneEntry in genome.Genes)
        {
            string locusId = geneEntry.Key;
            Genotype genotype = geneEntry.Value;
            GeneLocus locus = config.Loci[locusId];

            for (int i = 0; i < genotype.Alleles.Count; i++)
            {
                AlleleDefinition currentAllele = genotype.Alleles[i];

                // 找到当前等位基因对应的所有突变规则。
                var rules = locus.Mutations
                    .Where(rule =>
                        rule.From == currentAllele.Id &&
                        rule.Chance > 0)
                    .ToList();

                if (rules.Count == 0)
                    continue;

                double totalChance = rules.Sum(rule => rule.Chance);

                // 判定是否发生突变。
                if (random.NextDouble() >= totalChance)
                    continue;

                // 按突变概率权重选择目标等位基因。
                double selection = random.NextDouble() * totalChance;
                double cumulative = 0;

                foreach (var rule in rules)
                {
                    cumulative += rule.Chance;

                    if (selection < cumulative)
                    {
                        // 从当前位点的等位基因库中获取目标定义。
                        AlleleDefinition targetAllele = locus.Alleles
                            .First(a => a.Id == rule.To);

                        genotype.Alleles[i] = targetAllele;
                        break;
                    }
                }
            }
        }
    }
    /// <summary>
    /// 验证基因型是否合法。
    /// </summary>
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
