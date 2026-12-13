using StardewGenetics.Core.Data;

namespace StardewGenetics.Core;

public sealed partial class GeneticsService
{
    private const string StabilityLocus = "Stability";

    /// <summary>计算本轮自然突变的整体触发概率。稳定性等于一减此值。</summary>
    public double GetMaturityMutationChance(GenomeData mother)
    {
        if (!CanSeedGerminate(mother))
            throw new ArgumentException("只有可存活的作物才能成熟。", nameof(mother));

        if (!mother.Genes.TryGetValue(StabilityLocus, out var stability))
            return Math.Min(1,0.75 * config.Rules.MutationRate);

        int recessive = stability.Alleles.Count(a => a.Id == "s");
        return Math.Min(1,config.BaseMutationChance * ((double)recessive / mother.Ploidy) * config.Rules.MutationRate);
    }

    /// <summary>按整体突变概率判断遗传稳定性是否至少为 99%。</summary>
    public bool IsStableVariety(GenomeData mother) => 1 - GetMaturityMutationChance(mother) >= 0.99;

    /// <summary>计算普通显性性状的表达倍率。稳定性使用独立的整体判定。</summary>
    public double GetExpressionMultiplier(GenomeData mother, string locusId)
    {
        if (locusId == StabilityLocus)
            return 1 - GetMaturityMutationChance(mother);
        if (!CanSeedGerminate(mother))
            throw new ArgumentException("作物基因组无效。", nameof(mother));
        if (!mother.Genes.TryGetValue(locusId, out var gene))
            return 0;

        double contribution = 0;
        int positive = 0;
        foreach (var copy in gene.Alleles)
        {
            int dominance = ResolveAllele(locusId, copy.Id)!.Dominance;
            if (dominance <= 0) continue;
            positive++;
            contribution += dominance;
        }
        return positive == 0 ? 0 : 1 + contribution / 100
            + (positive - 1) * config.Loci[locusId].ExtraDominantBonus;
    }

    /// <summary>从母株复制一份常规收获物。每轮只调用一次，始终保留母株原状。</summary>
    public GenomeData ApplyMaturityMutation(GenomeData mother)
    {
        double chance = GetMaturityMutationChance(mother);
        var product = mother.Clone();
        if (!Roll(chance))
            return product;

        foreach (var (id, gene) in product.Genes)
        {
            if (id == StabilityLocus && !allowStabilityMutation)
                continue;

            var locus = config.Loci[id];
            if (locus.MutationChance == 0 || locus.Mutations.Count == 0)
                continue;

            MutateCopy(gene, locus, locus.MutationChance);
        }

        return product;
    }

    private void MutateCopy(Genotype gene, GeneLocus locus, double chance)
    {
        var counts = gene.Alleles.GroupBy(a => a.Id).ToDictionary(g => g.Key, g => g.Count());
        var rules = locus.Mutations.Where(r => r.Chance > 0 && counts.ContainsKey(r.From)).ToList();
        if (rules.Count == 0 || !Roll(chance))
            return;

        // 按最大权重缩放，避免极大但有限的权重与副本数相乘后溢出。
        double scale = rules.Max(r => r.Chance);
        double Weight(MutationRule rule) => rule.Chance / scale * counts[rule.From];
        double pick = random.NextDouble() * rules.Sum(Weight);
        var selected = rules[^1];
        foreach (var rule in rules)
        {
            pick -= Weight(rule);
            if (pick < 0)
            {
                selected = rule;
                break;
            }
        }

        // 同 ID 副本等价，一次只替换其中一个，不再对替换结果判定。
        int index = gene.Alleles.FindIndex(a => a.Id == selected.From);
        gene.Alleles[index] = locus.Alleles.First(a => a.Id == selected.To);
    }

    /// <summary>生成一轮收获物。常规产物共享突变结果，随后追加未突变的高产奖励。</summary>
    public List<GenomeData> CreateHarvest(GenomeData mother, int regularCount, int extraCount = 0)
    {
        if (regularCount < 1)
            throw new ArgumentOutOfRangeException(nameof(regularCount));
        if (extraCount < 0)
            throw new ArgumentOutOfRangeException(nameof(extraCount));

        var products = new List<GenomeData>(checked(regularCount + extraCount));
        var regular = ApplyMaturityMutation(mother);
        products.Add(regular);
        for (int i = 1; i < regularCount; i++)
            products.Add(regular.Clone());
        for (int i = 0; i < extraCount; i++)
            products.Add(mother.Clone());
        return products;
    }
}
