using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Persistence;

namespace StardewGenetics.Game;

/// <summary>按配置方向生成商店商品和掉落奖励的有效变异。</summary>
public sealed class ShopVariants
{
    private readonly GeneticsConfig config;
    private readonly GeneticsService genetics;
    private readonly GenomeBinding binding;
    private readonly bool allowStability;

    /// <summary>复用当前作物规则，不改变成熟时的自然突变概率。</summary>
    public ShopVariants(GeneticsConfig config, GeneticsService genetics, GenomeBinding binding, bool allowStability)
    {
        this.config = config;
        this.genetics = genetics;
        this.binding = binding;
        this.allowStability = allowStability;
    }

    /// <summary>非商店奖励仅对新种子整堆判定一次，返回空值时沿用模板。</summary>
    public string? RollReward(string initial, bool newSeed, double chance, Random random) =>
        newSeed && chance > 0 ? Roll(initial, 1, chance, random).Keys.SingleOrDefault() : null;

    /// <summary>返回本次购买中需要分出的变异堆，未命中或没有有效方向的商品沿用模板。</summary>
    public Dictionary<string, int> Roll(string initial, int count, double chance, Random random)
    {
        var result = new Dictionary<string, int>();
        if (count <= 0 || chance <= 0) return result;
        int hits = 0;
        for (int i = 0; i < count; i++)
            if (random.NextDouble() < chance) hits++;
        if (hits == 0 || !binding.TryDecodeViable(initial, out var genome)) return result;

        // 来源概率控制是否出现变异。命中后只换一个副本，位点按配置加权。
        var options = new List<(string Data, double Weight)>();
        foreach (var (id, gene) in genome.Genes)
        {
            var locus = config.Loci[id];
            if (locus.MutationChance <= 0 || id == "Stability" && !allowStability) continue;
            var candidates = new List<(string Data, double Weight)>();
            double scale = locus.Mutations.Select(r => r.Chance).DefaultIfEmpty().Max();
            foreach (var rule in locus.Mutations)
            {
                if (rule.Chance <= 0 || rule.From == rule.To) continue;
                int index = gene.Alleles.FindIndex(a => a.Id == rule.From);
                if (index < 0) continue;
                var variant = genome.Clone();
                variant.Genes[id].Alleles[index] = locus.Alleles.First(a => a.Id == rule.To);
                if (!genetics.CanSeedGerminate(variant)) continue;
                double weight = rule.Chance / scale * gene.Alleles.Count(a => a.Id == rule.From);
                candidates.Add((binding.Encode(variant), weight));
            }
            double sum = candidates.Sum(c => c.Weight);
            if (sum > 0)
                foreach (var c in candidates)
                    options.Add((c.Data, c.Weight / sum * locus.MutationChance));
        }
        double total = options.Sum(o => o.Weight);
        if (total <= 0) return result;
        for (int i = 0; i < hits; i++)
        {
            double pick = random.NextDouble() * total;
            string data = options[^1].Data;
            foreach (var option in options)
            {
                pick -= option.Weight;
                if (pick < 0) { data = option.Data; break; }
            }
            result[data] = result.GetValueOrDefault(data) + 1;
        }
        return result;
    }
}
