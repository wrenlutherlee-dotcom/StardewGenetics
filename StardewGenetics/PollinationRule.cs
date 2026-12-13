namespace StardewGenetics;

/// <summary>单一作物的授粉窗口、繁殖方式及环境权重。</summary>
public sealed class PollinationRule
{
    /// <summary>允许自交。</summary>
    public bool Self { get; set; } = true;

    /// <summary>作物覆盖优先，旧的自交和异交禁用项始终有效。</summary>
    public PollinationRule Restrict(string? mode)
    {
        var rule = (PollinationRule)MemberwiseClone();
        rule.Self &= mode is not ("CrossOnly" or "Sterile");
        rule.Cross &= mode is not ("SelfOnly" or "Sterile");
        return rule;
    }

    /// <summary>自然授粉双方都要允许异交，自交只检查自身。</summary>
    public bool Accepts(PollinationRule? donor, bool samePlant) => samePlant ? Self : Cross && donor?.Cross == true;

    /// <summary>返回实际允许的自然繁殖方式。</summary>
    public string Mode() => Self ? Cross ? "Both" : "SelfOnly" : Cross ? "CrossOnly" : "Sterile";
    /// <summary>允许异交。</summary>
    public bool Cross { get; set; } = true;
    /// <summary>授粉半径，单位为格。</summary>
    public int Radius { get; set; } = 1;

    /// <summary>按正方形取候选格，中心为自交，其他格为异交。</summary>
    public IEnumerable<(int X, int Y)> Candidates()
    {
        int r = Math.Clamp(Radius, 0, 16);
        for (int x = -r; x <= r; x++)
            for (int y = -r; y <= r; y++)
                if (x == 0 && y == 0 ? Self : Cross) yield return (x, y);
    }

    /// <summary>根据有效异交候选数计算总异交概率。默认各格等权。</summary>
    public double CrossProbability(int donors, bool hive)
    {
        if (!Cross || donors < 1) return 0;
        if (!Self) return 1;
        double weight = Math.Clamp(CrossShare + (hive ? HiveBonus : 0), 0, 1);
        return donors * weight / (donors * weight + 1 - weight);
    }
    /// <summary>成熟前可参与的阶段数，再生时按剩余天数。</summary>
    public int Window { get; set; } = 1;
    /// <summary>自然授粉尝试率。</summary>
    public double Chance { get; set; } = .25;
    /// <summary>单个异交候选相对自交的权重参数。</summary>
    public double CrossShare { get; set; } = .5;
    /// <summary>蜂房半径。</summary>
    public int HiveRadius { get; set; } = 5;
    /// <summary>蜂房对异交权重的加成。</summary>
    public double HiveBonus { get; set; } = .25;
    /// <summary>室外降雨倍率。</summary>
    public double Rain { get; set; } = .6;
    /// <summary>温室倍率。</summary>
    public double Greenhouse { get; set; } = 1.1;
    /// <summary>非温室按季节名设置的倍率。</summary>
    public Dictionary<string,double> Seasons { get; set; } = new() { ["spring"]=1, ["summer"]=1, ["fall"]=1, ["winter"]=1 };

    /// <summary>再生时使用倒计时，初次成熟使用剩余阶段。</summary>
    public bool InWindow(bool regrowing, int phasesLeft, int daysLeft) =>
        (Self || Cross) && (regrowing ? daysLeft : phasesLeft) <= Math.Max(0, Window);

    /// <summary>计算一次自然授粉的尝试概率。</summary>
    public double Rate(bool greenhouse, bool rain, string season) => Math.Clamp(Chance *
        (greenhouse ? Greenhouse : (rain ? Rain : 1) * (Seasons?.GetValueOrDefault(season.ToLowerInvariant(), 1) ?? 1)), 0, 1);
}
