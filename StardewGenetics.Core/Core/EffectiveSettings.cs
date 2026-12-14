namespace StardewGenetics;

/// <summary>独立遗传引擎的规则快照；不包含科研、界面或物品成本。</summary>
public sealed class EffectiveSettings
{
    public double MutationRate { get; init; } = 1;
    public bool EngineeringEnabled { get; init; } = true;
    public string SourcePolicy { get; init; } = "Standard";
    public string Compatibility { get; init; } = "Standard";
    public string OddSegregation { get; init; } = "Random";
    public int PloidyWindow { get; init; } = 1;
    public bool? AllowStabilityMutation { get; init; }
}
