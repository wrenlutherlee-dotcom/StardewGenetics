using StardewGenetics.Core.Data;

namespace StardewGenetics;

/// <summary>玩家可独立控制的信息展示、功能权限和遗传平衡参数。</summary>
public sealed class ModConfig
{
    /// <summary>显示当前基因组的性状效果。</summary>
    public bool ShowPhenotype { get; set; } = true;
    /// <summary>显示基因型与配子副本。</summary>
    public bool ShowGenotype { get; set; } = true;
    /// <summary>控制工作台的亲本完整分离和基因工程分页，不改变遗传数据。</summary>
    public bool EnableGeneEngineering { get; set; }
    /// <summary>允许稳定性位点发生自然突变。</summary>
    public bool AllowStabilityMutation { get; set; }
    /// <summary>独立提取异常分离概率。</summary>
    public double? AbnormalSegregationChance { get; set; }
    /// <summary>普通组合直接生成异常种子的概率。</summary>
    public double? AbnormalSeedChance { get; set; }
    /// <summary>混合稳定性状态的基础突变概率。</summary>
    public double? BaseMutationChance { get; set; }
    /// <summary>每个位点的条件突变概率。</summary>
    public Dictionary<string, double> MutationChances { get; set; } = new();
    /// <summary>按位点和方向保存的相对权重。</summary>
    public Dictionary<string, Dictionary<string, double>> MutationWeights { get; set; } = new();
    /// <summary>普通性状的基础效果及上限。</summary>
    public Dictionary<string, TraitEffect> TraitEffects { get; set; } = new();
    /// <summary>按位点设置第二个及以后正显性副本的额外倍率。</summary>
    public Dictionary<string, double> ExtraDominantBonuses { get; set; } = new();
    /// <summary>按种子 ID 新增或覆盖完整的初始模板，未指定的作物继续使用 genetics.json。</summary>
    public Dictionary<string, GenomeDefinition> InitialCrops { get; set; } = new();
    /// <summary>使用自定义产出方法、无法从名称识别的升级制种机 ID。</summary>
    public string[]? AdditionalSeedMakerIds { get; set; }

    /// <summary>将玩家设置应用到启动时的模板，返回是否需要保存新增的默认项。</summary>
    public bool ApplyTo(GeneticsConfig config)
    {
        bool updated = AbnormalSegregationChance == null || AbnormalSeedChance == null || BaseMutationChance == null
            || AdditionalSeedMakerIds == null;
        AdditionalSeedMakerIds ??= Array.Empty<string>();
        config.AbnormalSegregationChance = AbnormalSegregationChance ??= config.AbnormalSegregationChance;
        config.AbnormalSeedChance = AbnormalSeedChance ??= config.AbnormalSeedChance;
        config.BaseMutationChance = BaseMutationChance ??= config.BaseMutationChance;
        foreach (var (seedId, definition) in InitialCrops)
            config.Crops[seedId] = definition;
        foreach (var (id, locus) in config.Loci)
        {
            updated |= MutationChances.TryAdd(id, locus.MutationChance);
            locus.MutationChance = MutationChances[id];
            if (locus.Effect != null)
            {
                updated |= TraitEffects.TryAdd(id, locus.Effect);
                updated |= ExtraDominantBonuses.TryAdd(id, locus.ExtraDominantBonus);
                locus.ExtraDominantBonus = ExtraDominantBonuses[id];
                locus.Effect = TraitEffects[id] ?? throw new ArgumentException($"性状 {id} 的效果不能为 null。");
            }
            if (!MutationWeights.TryGetValue(id, out var weights))
            {
                MutationWeights[id] = weights = new();
                updated = true;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < locus.Mutations.Count; i++)
            {
                var rule = locus.Mutations[i];
                string direction = $"{rule.From}→{rule.To}";
                string key = direction;
                for (int n = 2; !seen.Add(key); n++)
                    key = $"{direction} #{n}";
                updated |= weights.TryAdd(key, rule.Chance);
                locus.Mutations[i] = rule with { Chance = weights[key] };
            }
        }
        return updated;
    }
}
