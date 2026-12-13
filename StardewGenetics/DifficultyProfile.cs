using System.Text.Json;
using StardewGenetics.Core.Data;

namespace StardewGenetics;

/// <summary>可独立控制的信息种类。</summary>
public enum GeneticInfo { Phenotype, Genotype, Ploidy, GeneticStability, GameteComposition, MutationDetails, CompatibilityDetails, OffspringPrediction, Pedigree, Chromosomes }

/// <summary>内置难度和玩家覆盖使用相同结构，未填写的字段继承上一层。</summary>
public sealed record DifficultyProfile
{
    public double? MutationRate { get; init; }
    public double? BeneficialWeight { get; init; }
    public double? HarmfulWeight { get; init; }
    public bool? AllowHarmful { get; init; }
    public bool? AllowAbnormalGametes { get; init; }
    public string? OddSegregation { get; init; }
    public double? SeedRisk { get; init; }
    public int? PloidyWindow { get; init; }
    public double? ExperienceRate { get; init; }
    public double? NurseryCostRate { get; init; }
    public int? CarrierUnits { get; init; }
    public bool? FreeCopyAndInduction { get; init; }
    public bool? EngineeringEnabled { get; init; }
    public bool? TraitForecast { get; init; }
    public string? Compatibility { get; init; }
    public string? SourcePolicy { get; init; }
    public bool? AllowStabilityMutation { get; init; }
    public int? SelfCost { get; init; }
    public Dictionary<string,string>? Information { get; init; }
    public Dictionary<string,int>? UnlockLevels { get; init; }
}

/// <summary>游戏运行期的规则快照，业务层不需要知道模式名称。</summary>
public sealed class EffectiveSettings
{
    internal static readonly string[] Presets = { "Casual", "Normal", "Hard", "Hardcore" };
    internal static readonly string[] Modes = Presets.Append("Custom").ToArray();
    public double MutationRate { get; private init; } = 1;
    public double BeneficialWeight { get; private init; } = 1;
    public double HarmfulWeight { get; private init; } = 1;
    public bool AllowHarmful { get; private init; } = true;
    public bool AllowAbnormalGametes { get; private init; } = true;
    public string OddSegregation { get; private init; } = "Random";
    public double SeedRisk { get; private init; } = 1;
    public int PloidyWindow { get; private init; } = 1;
    public double ExperienceRate { get; private init; } = 1;
    public double NurseryCostRate { get; private init; } = 1;
    public int CarrierUnits { get; private init; } = 1;
    public bool FreeCopyAndInduction { get; private init; } = false;
    public bool EngineeringEnabled { get; private init; } = true;
    public bool TraitForecast { get; private init; } = false;
    public string Compatibility { get; private init; } = "Standard";
    public string SourcePolicy { get; private init; } = "Standard";
    public bool? AllowStabilityMutation { get; private init; }
    public int? SelfCost { get; private init; }
    private Dictionary<string,string> Information { get; init; } = new();
    internal Dictionary<string,int> Levels { get; private init; } = new();

    /// <summary>读取并校验所有预设。数值与字段拼写错误在进入游戏前报告。</summary>
    public static EffectiveSettings Load(string json, ModConfig settings)
    {
        using var document = JsonDocument.Parse(json);
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new ArgumentException("difficulty.json");
        var profiles = new Dictionary<string,DifficultyProfile>();
        foreach (var entry in root.EnumerateObject())
        {
            if (!Presets.Contains(entry.Name) || entry.Value.ValueKind != JsonValueKind.Object ||
                profiles.ContainsKey(entry.Name)) throw new ArgumentException("difficulty.json · " + entry.Name);
            var keys = new HashSet<string>();
            foreach (var field in entry.Value.EnumerateObject())
                if (typeof(DifficultyProfile).GetProperty(field.Name) == null || !keys.Add(field.Name))
                    throw new ArgumentException($"difficulty.json · {entry.Name}.{field.Name}");
            var preset = entry.Value.Deserialize<DifficultyProfile>()!;
            Merge(preset,null,entry.Name);
            profiles.Add(entry.Name,preset);
        }
        foreach (string name in Presets)
            if (!profiles.ContainsKey(name)) throw new ArgumentException("difficulty.json · " + name);
        bool custom = settings.Difficulty == "Custom";
        string basis = custom ? settings.CustomBase : settings.Difficulty;
        if (basis == null || !profiles.TryGetValue(basis,out var profile))
            throw new ArgumentException("Difficulty / CustomBase · " + basis);
        return Merge(profile,custom ? settings.CustomOverrides : null,settings.Difficulty);
    }

    private static EffectiveSettings Merge(DifficultyProfile p,DifficultyProfile? c,string name)
    {
        var result = new EffectiveSettings
        {
            MutationRate = c?.MutationRate ?? p.MutationRate ?? 1,
            BeneficialWeight = c?.BeneficialWeight ?? p.BeneficialWeight ?? 1,
            HarmfulWeight = c?.HarmfulWeight ?? p.HarmfulWeight ?? 1,
            AllowHarmful = c?.AllowHarmful ?? p.AllowHarmful ?? true,
            OddSegregation = c?.OddSegregation ?? p.OddSegregation ?? "Random",
            AllowAbnormalGametes = c?.AllowAbnormalGametes ?? p.AllowAbnormalGametes ?? true,
            SeedRisk = c?.SeedRisk ?? p.SeedRisk ?? 1,
            PloidyWindow = c?.PloidyWindow ?? p.PloidyWindow ?? 1,
            ExperienceRate = c?.ExperienceRate ?? p.ExperienceRate ?? 1,
            NurseryCostRate = c?.NurseryCostRate ?? p.NurseryCostRate ?? 1,
            CarrierUnits = c?.CarrierUnits ?? p.CarrierUnits ?? 1,
            FreeCopyAndInduction = c?.FreeCopyAndInduction ?? p.FreeCopyAndInduction ?? false,
            EngineeringEnabled = c?.EngineeringEnabled ?? p.EngineeringEnabled ?? true,
            TraitForecast = c?.TraitForecast ?? p.TraitForecast ?? false,
            Compatibility = c?.Compatibility ?? p.Compatibility ?? "Standard",
            SourcePolicy = c?.SourcePolicy ?? p.SourcePolicy ?? "Standard",
            AllowStabilityMutation = c?.AllowStabilityMutation ?? p.AllowStabilityMutation,
            SelfCost = c?.SelfCost ?? p.SelfCost,
            Information = new(p.Information ?? new()),
            Levels = new(p.UnlockLevels ?? new())
        };
        if (c?.Information != null)
            foreach (var (key,value) in c.Information) result.Information[key] = value;
        if (c?.UnlockLevels != null)
            foreach (var (key,value) in c.UnlockLevels) result.Levels[key] = value;
        void Check(bool valid,string key)
        {
            if (!valid) throw new ArgumentException($"Difficulty · {name}.{key}");
        }
        Check(result.MutationRate is >= 0 and <= 10, nameof(MutationRate));
        Check(result.BeneficialWeight is >= 0 and <= 10, nameof(BeneficialWeight));
        Check(result.HarmfulWeight is >= 0 and <= 10, nameof(HarmfulWeight));
        Check(result.SeedRisk is >= 0 and <= 10, nameof(SeedRisk));
        Check(result.PloidyWindow is >= 0 and <= 10, nameof(PloidyWindow));
        Check(result.ExperienceRate is >= 0.81 and <= 10, nameof(ExperienceRate));
        Check(result.NurseryCostRate is >= 0 and <= 10, nameof(NurseryCostRate));
        Check(result.CarrierUnits is >= 1 and <= 10, nameof(CarrierUnits));
        Check(result.SelfCost is null or >= 1 and <= 999,nameof(SelfCost));
        Check(result.OddSegregation is "Random" or "Lower" or "Upper",nameof(OddSegregation));
        Check(result.Compatibility is "Standard" or "Strict" or "Assisted",nameof(Compatibility));
        Check(result.SourcePolicy is "Standard" or "SameSource",nameof(SourcePolicy));
        foreach (var (key,mode) in result.Information)
            Check(Enum.GetNames<GeneticInfo>().Contains(key) && mode is "Visible" or "Hidden" or "ResearchUnlocked" or "IdentificationRequired","Information." + key);
        foreach (var (key,level) in result.Levels)
            Check(ModConfig.IsTechnology(key) && level is >= 0 and <= 10,"UnlockLevels." + key);
        return result;
    }

    internal string Policy(GeneticInfo type) => Information.GetValueOrDefault(type.ToString(),
        type is GeneticInfo.Phenotype or GeneticInfo.GeneticStability or GeneticInfo.MutationDetails
            ? "Visible" : "ResearchUnlocked");

    /// <summary>将运行期风险与方向权重应用到新加载的配置，保留所有结构和突变方向。</summary>
    public void Apply(GeneticsConfig config)
    {
        config.Rules = this;
        if (!AllowAbnormalGametes) config.AbnormalSegregationChance = 0;
        config.AbnormalSeedChance = Math.Min(1,config.AbnormalSeedChance * SeedRisk);
        foreach (var (id,locus) in config.Loci)
        {
            if (id is "FlowerColor" or "Stability" or "Cold" or "Heat" or "Drought" || locus.Effect != null)
            {
                int Strength(string allele) => id == "Stability" ? (allele == "S" ? 1 : 0)
                    : id == "FlowerColor" ? 0 : locus.Alleles.First(a => a.Id == allele).Dominance;
                for (int i = 0; i < locus.Mutations.Count; i++)
                {
                    var rule = locus.Mutations[i];
                    int cmp = Strength(rule.To).CompareTo(Strength(rule.From));
                    double factor = cmp > 0 ? BeneficialWeight : cmp < 0 ? AllowHarmful ? HarmfulWeight : 0 : 1;
                    locus.Mutations[i] = rule with { Chance = rule.Chance * factor };
                }
            }
        }
    }
}
