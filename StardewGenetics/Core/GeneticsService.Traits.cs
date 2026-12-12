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
            return Math.Min(effect.MaxValue, effect.BaseValue * GetExpressionMultiplier(mother, id));
        }

        return new CropTraits(Math.Min(0.8, Effect("GrowthRate")),
            Math.Min(0.8, Effect("RegrowthRate")), Effect("Yield"),
            (int)Math.Floor(Effect("Quality")), Effect("Value"), Effect("Nutrition"), Effect("Healing"));
    }

    /// <summary>整数部分固定产出，小数部分在本次成功收获时只抽取一次。</summary>
    public int RollExtraYield(GenomeData mother)
    {
        // 先转换为十进制再拆分，避免 1.1 - 1 略大于 0.1。
        decimal expected = (decimal)GetCropTraits(mother).ExtraYield;
        int guaranteed = (int)expected;
        return guaranteed + (Roll((double)(expected - guaranteed)) ? 1 : 0);
    }
}
