using StardewGenetics.Core.Data;

namespace StardewGenetics.Core;

/// <summary>种植、收获和收获物使用时的性状效果。</summary>
public readonly record struct CropTraits(double Growth, double Regrowth, double ExtraYield,
    int QualityRank = 0, double Value = 0, double Nutrition = 0, double Healing = 0)
{
    /// <summary>品质按普通、银、金、铱四档取较高值，保留原有高品质。</summary>
    public int ApplyQuality(int original) => Math.Max(original, QualityRank == 3 ? 4 : QualityRank);

    /// <summary>仅提升原有的正值，非食用物和负效果不受影响。</summary>
    public static int Boost(int original, double bonus) =>
        original <= 0 || bonus <= 0 ? original :
        (int)Math.Min(int.MaxValue, Math.Round(original * (1 + bonus), MidpointRounding.AwayFromZero));

    /// <summary>时间缩短按剩余时间相乘，保留至少一天和原始周期的 20%。</summary>
    public static int CalculateDays(int originalDays, double geneticReduction, double vanillaReduction = 0)
    {
        if (originalDays < 1)
            throw new ArgumentOutOfRangeException(nameof(originalDays));
        double remaining = (1 - Math.Clamp(vanillaReduction, 0, 1)) * (1 - Math.Clamp(geneticReduction, 0, 1));
        // 与原版对节省天数向上取整一致。修正浮点误差，避免恰好整数时多减一天。
        int days = (int)Math.Floor(Math.Round(originalDays * remaining, 7));
        return Math.Max((int)Math.Ceiling(originalDays / 5d), days);
    }

    /// <summary>只缩减生长阶段，第一阶段至少一天。输入不含成熟占位阶段。</summary>
    public static void ShortenPhases(int[] phases, int target)
    {
        if (target < 1)
            throw new ArgumentOutOfRangeException(nameof(target));
        int remaining = phases.Sum() - target;
        while (remaining > 0)
        {
            int before = remaining;
            for (int i = 0; i < phases.Length && remaining > 0; i++)
            {
                if (phases[i] <= (i == 0 ? 1 : 0))
                    continue;
                phases[i]--;
                remaining--;
            }
            if (remaining == before)
                break;
        }
    }
}

public sealed partial class GeneticsService
{
    /// <summary>生长和收获效果按母株计算，出售与食用效果按产物自身计算。</summary>
    public CropTraits GetCropTraits(GenomeData mother)
    {
        double Effect(string id)
        {
            if (!config.Loci.TryGetValue(id, out var locus) || locus.Effect is not { } effect)
                return 0;
            double value = effect.BaseValue * GetExpressionMultiplier(mother, id);
            if (id == "GrowthRate" && value > 0 && GrowthPartner(mother))
                value *= 1 + config.DroughtGrowthBonus;
            foreach (var rule in config.Interactions.Values)
                if (!rule.Lethal && rule.Target == id && rule.Matches(mother, LayoutFor(mother.SourceId)))
                    value = Math.Clamp(value * rule.Factor + rule.Add, 0, effect.MaxValue);
            return Math.Min(effect.MaxValue, value);
        }

        return new CropTraits(Math.Min(0.8, Effect("GrowthRate")),
            Math.Min(0.8, Effect("RegrowthRate")), Effect("Yield"),
            (int)Math.Floor(Effect("Quality")), Effect("Value"), Effect("Nutrition"), Effect("Healing"));
    }

    /// <summary>返回满足条件的规则 ID，供科研记录去重。</summary>
    public IEnumerable<string> InteractionsOf(GenomeData genome) =>
        config.Interactions.Where(p => p.Value.Matches(genome, LayoutFor(genome.SourceId))).Select(p => p.Key);

    internal bool HasLethalInteraction(GenomeData genome) => config.Interactions.Values.Any(r =>
        r.Lethal && r.Matches(genome, LayoutFor(genome.SourceId)));

    /// <summary>仅实际提高首次生长效果时触发互作发现。</summary>
    public bool HasGrowthSynergy(GenomeData genome) =>
        config.DroughtGrowthBonus > 0 && GrowthPartner(genome) && config.Loci.TryGetValue("GrowthRate", out var locus)
        && locus.Effect is { } effect && GetExpressionMultiplier(genome, "GrowthRate") > 0
        && GetCropTraits(genome).Growth > effect.BaseValue * GetExpressionMultiplier(genome, "GrowthRate");

    /// <summary>各类抗性独立累计，每份提供六成，最多百分之百。</summary>
    public static (double Cold, double Heat, double Drought) EnvironmentOf(GenomeData genome)
    {
        double Dose(string locus, string id) => genome.Genes.TryGetValue(locus, out var gene)
            ? Math.Min(1, .6 * gene.Alleles.Count(a => a.Id == id)) : 0;
        return (Dose("Cold","C"), Dose("Heat","T"), Dose("Drought","D"));
    }

    private bool GrowthPartner(GenomeData genome)
    {
        if (EnvironmentOf(genome).Drought == 0) return false;
        if (!config.RequireSameCopy) return true;
        return Address(genome.SourceId,"GrowthRate").Chromosome == Address(genome.SourceId,"Drought").Chromosome
            && genome.Genes.TryGetValue("GrowthRate", out var growth)
            && growth.Alleles.Zip(genome.Genes["Drought"].Alleles).Any(p =>
                p.Second.Id == "D" && ResolveAllele("GrowthRate",p.First.Id)?.Dominance > 0);
    }

    /// <summary>返回花色中蓝色成分的占比，无花色时保留原色。</summary>
    public static double? BlueFraction(GenomeData genome)
    {
        if (!genome.Genes.TryGetValue("FlowerColor", out var gene)) return null;
        int blue = gene.Alleles.Count(a => a.Id == "F-");
        int total = blue + gene.Alleles.Count(a => a.Id == "F+");
        return total == 0 ? null : (double)blue / total;
    }

    /// <summary>反季时分别检查生存与播种门槛。</summary>
    public bool ResistsSeason(GenomeData genome, bool cold, bool planting)
    {
        var resistance = EnvironmentOf(genome);
        return (cold ? resistance.Cold : resistance.Heat) >
            (planting ? config.PlantingThreshold : config.SurvivalThreshold);
    }

    /// <summary>返回还能抵御的连续缺水天数上限。</summary>
    public static int DryDays(GenomeData genome) => (int)Math.Ceiling(EnvironmentOf(genome).Drought * 1.5);

    /// <summary>整数部分固定产出，小数部分在本次成功收获时只抽取一次。</summary>
    public int RollExtraYield(GenomeData mother)
    {
        // 先转换为十进制再拆分，避免 1.1 - 1 略大于 0.1。
        decimal expected = (decimal)GetCropTraits(mother).ExtraYield;
        int guaranteed = (int)expected;
        return guaranteed + (Roll((double)(expected - guaranteed)) ? 1 : 0);
    }
}
