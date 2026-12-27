using StardewGenetics.Core.Expression;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>Alpha.5-D Host 获得持续收获与抗鸟害的纯规则边界。</summary>
public sealed class Alpha5HarvestTraitRulesTests
{
    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string ReadHost(string file)=>File.ReadAllText(Path.Combine(RepoRoot(),
        "StardewGenetics.Host",file));

    private static PhenotypeEffect Effect(string id,double? value,bool blocked=false)=>
        new(id,value,Array.Empty<string>(),blocked,Array.Empty<string>(),Array.Empty<string>());

    [Fact]
    public void ContinuousHarvestFormulaUsesMatureDaysCeilingSpeedAndLowerBound()
    {
        Assert.Equal(8,HostHarvestTraits.CalculateContinuousHarvestRegrowthDays(10,2d));
        Assert.Equal(8,HostHarvestTraits.CalculateContinuousHarvestRegrowthDays(10,1.3d));
        Assert.Equal(10,HostHarvestTraits.CalculateContinuousHarvestRegrowthDays(10,null));
        Assert.Equal(4,HostHarvestTraits.CalculateContinuousHarvestRegrowthDays(5,10d));
        Assert.Equal(2,HostHarvestTraits.CalculateContinuousHarvestRegrowthDays(2,10d));
        Assert.Equal(3,HostHarvestTraits.CalculateContinuousHarvestRegrowthDays(3,10d));
        Assert.Equal(7,HostHarvestTraits.CalculateContinuousHarvestRegrowthDays(9,1.3d));
        Assert.Null(HostHarvestTraits.CalculateContinuousHarvestRegrowthDays(0,null));
    }

    [Fact]
    public void MatureDaySourceRejectsMissingNegativeZeroAndOverflow()
    {
        Assert.False(HostHarvestTraits.TryVanillaMatureDays(null,out _,out var missing));
        Assert.NotNull(missing);
        Assert.False(HostHarvestTraits.TryVanillaMatureDays(Array.Empty<int>(),out _,out _));
        Assert.False(HostHarvestTraits.TryVanillaMatureDays(new[]{1,-1},out _,out var negative));
        Assert.NotNull(negative);
        Assert.False(HostHarvestTraits.TryVanillaMatureDays(new[]{0,0},out _,out var zero));
        Assert.NotNull(zero);
        Assert.False(HostHarvestTraits.TryVanillaMatureDays(new[]{int.MaxValue,1},out _,out var overflow));
        Assert.NotNull(overflow);
        Assert.True(HostHarvestTraits.TryVanillaMatureDays(new[]{2,3,4},out int days,out var reason));
        Assert.Equal(9,days);
        Assert.Null(reason);
    }

    [Fact]
    public void RegrowthResolutionRequiresExpressedContinuousHarvestAndFailsClosedOnInvalidMatureDays()
    {
        var native=HostHarvestTraits.ResolveRegrowthDays(4,null,new HostHarvestTraitValues(null,2d,true,true,true),
            out bool nativeApplied,out var nativeReason);
        Assert.Equal(2,native);
        Assert.False(nativeApplied);
        Assert.Null(nativeReason);

        var suppressed=HostHarvestTraits.ResolveRegrowthDays(4,null,
            new HostHarvestTraitValues(null,2d,false,true,true),out _,out var suppressedReason);
        Assert.Equal(0,suppressed);
        Assert.Null(suppressedReason);

        var notApplicable=HostHarvestTraits.ResolveRegrowthDays(4,null,
            new HostHarvestTraitValues(null,2d,false,true,false),out _,out var notApplicableReason);
        Assert.Equal(2,notApplicable);
        Assert.Null(notApplicableReason);

        var noRule=HostHarvestTraits.ResolveRegrowthDays(4,null,
            new HostHarvestTraitValues(null,2d,false,false),out _,out var noRuleReason);
        Assert.Equal(2,noRule);
        Assert.Null(noRuleReason);

        var inactive=HostHarvestTraits.ResolveRegrowthDays(-1,new[]{2,3},
            new HostHarvestTraitValues(null,2d,false,true,true),out bool inactiveApplied,out var inactiveReason);
        Assert.Equal(-1,inactive);
        Assert.False(inactiveApplied);
        Assert.Null(inactiveReason);

        var continuous=HostHarvestTraits.ResolveRegrowthDays(-1,new[]{2,3,4},
            new HostHarvestTraitValues(null,2d,true,true,true),out bool applied,out var reason);
        Assert.Equal(7,continuous);
        Assert.True(applied);
        Assert.Null(reason);

        var missing=HostHarvestTraits.ResolveRegrowthDays(-1,new[]{0,0},
            new HostHarvestTraitValues(null,null,true,true,true),out bool missingApplied,out var missingReason);
        Assert.Equal(-1,missing);
        Assert.False(missingApplied);
        Assert.NotNull(missingReason);
    }

    [Fact]
    public void BirdResistanceUsesValidatedZeroPartialAndImmuneBoundaries()
    {
        Assert.False(HostHarvestTraits.ResistsBirdAttack(null,0d));
        Assert.False(HostHarvestTraits.ResistsBirdAttack(0d,0d));
        Assert.False(HostHarvestTraits.ResistsBirdAttack(-0.1d,0d));
        Assert.False(HostHarvestTraits.ResistsBirdAttack(0.6d,0.6d));
        Assert.True(HostHarvestTraits.ResistsBirdAttack(0.6d,0.599999d));
        Assert.False(HostHarvestTraits.ResistsBirdAttack(0.6d,double.NaN));
        Assert.False(HostHarvestTraits.ResistsBirdAttack(0.6d,1d));
        Assert.True(HostHarvestTraits.ResistsBirdAttack(1d,1d));
        Assert.True(HostHarvestTraits.ResistsBirdAttack(1d,double.NaN));
    }

    [Fact]
    public void ContinuousAndBirdSelectionRequireOneValidUnblockedEffect()
    {
        var ids=new HashSet<string>(StringComparer.Ordinal){"continuous","bird"};
        Assert.False(HostHarvestTraits.SelectContinuousHarvest(
            new[]{Effect("continuous",0.6d)},ids));
        Assert.True(HostHarvestTraits.SelectContinuousHarvest(
            new[]{Effect("continuous",1d)},ids));
        Assert.False(HostHarvestTraits.SelectContinuousHarvest(
            new[]{Effect("continuous",1d,true)},ids));
        Assert.False(HostHarvestTraits.SelectContinuousHarvest(
            new[]{Effect("continuous",1d),Effect("continuous",1d)},ids));
        Assert.Equal(0d,HostHarvestTraits.SelectBirdResistance(new[]{Effect("bird",0d)},ids));
        Assert.Equal(0.6d,HostHarvestTraits.SelectBirdResistance(new[]{Effect("bird",0.6d)},ids));
        Assert.Equal(1d,HostHarvestTraits.SelectBirdResistance(new[]{Effect("bird",1d)},ids));
        Assert.Null(HostHarvestTraits.SelectBirdResistance(new[]{Effect("bird",1.01d)},ids));
        Assert.Null(HostHarvestTraits.SelectBirdResistance(new[]{Effect("bird",-0.01d)},ids));
        Assert.Null(HostHarvestTraits.SelectBirdResistance(new[]{Effect("bird",double.NaN)},ids));
        Assert.Null(HostHarvestTraits.SelectBirdResistance(new[]{Effect("bird",0.6d,true)},ids));
        Assert.Null(HostHarvestTraits.SelectBirdResistance(
            new[]{Effect("bird",0.6d),Effect("bird",0.6d)},ids));
    }

    [Fact]
    public void CrowHookOnlyInterceptsVanillaSelectedFinalDestructionAndReusesRemovalTransactions()
    {
        string hook=ReadHost("SmapiCrowHook.cs");
        Assert.Contains("SmapiHarmonyTargets.Declared(typeof(Farm),nameof(Farm.addCrows),Type.EmptyTypes)",
            hook,StringComparison.Ordinal);
        Assert.Contains("if(!inCrowAttack",hook,StringComparison.Ordinal);
        Assert.Contains("handleBoundCrop?.Invoke(dirt)",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("UpdateTicked",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("Game1.random",hook,StringComparison.Ordinal);
        Assert.Equal(2,hook.Split("harmony.Patch(",StringSplitOptions.None).Length);
        Assert.Contains("SmapiCrowHook.TryHandleBoundCrop",ReadHost("SmapiPlantRemovalHook.cs"),
            StringComparison.Ordinal);

        string entry=ReadHost("ModEntry.cs");
        int start=entry.IndexOf("private bool InterceptCrowCropDestruction",StringComparison.Ordinal);
        int end=entry.IndexOf("private Random CreateCrowResistanceRoll",StringComparison.Ordinal);
        Assert.True(start>0&&end>start);
        string handler=entry[start..end];
        Assert.Contains("crop.modData.TryGetValue(SmapiMaterialBinding.Key",handler,StringComparison.Ordinal);
        Assert.Contains("HostHarvestTraits.ResolveBirdResistance",handler,StringComparison.Ordinal);
        Assert.Contains("HostHarvestTraits.ResistsBirdAttack",handler,StringComparison.Ordinal);
        Assert.Contains("CreateCrowResistanceRoll",handler,StringComparison.Ordinal);
        Assert.Contains("plantRemoval.TryRemove",handler,StringComparison.Ordinal);
        Assert.Contains("backgroundLocation:dirt.Location",handler,StringComparison.Ordinal);
        Assert.Contains("save?.BlockTransactions()",handler,StringComparison.Ordinal);
        Assert.DoesNotContain("Game1.random",handler,StringComparison.Ordinal);

        int rollStart=entry.IndexOf("private Random CreateCrowResistanceRoll",StringComparison.Ordinal);
        int rollEnd=entry.IndexOf("// Third-party and older planting paths",StringComparison.Ordinal);
        Assert.True(rollStart>0&&rollEnd>rollStart);
        string roll=entry[rollStart..rollEnd];
        Assert.Contains("new CalculationRandom(hostSecret).Create(saveId,\"crow-resistance\"",roll,
            StringComparison.Ordinal);
        Assert.Contains("Game1.stats.DaysPlayed",roll,StringComparison.Ordinal);
        Assert.DoesNotContain("Game1.random",roll,StringComparison.Ordinal);
    }

    [Fact]
    public void HarvestPreparationUsesTheUnifiedContinuousHarvestRegrowthPath()
    {
        string preparation=ReadHost("SmapiHarvestSlotPreparation.cs");
        Assert.Contains("HostHarvestTraits.ResolveRegrowthDays(vanillaRegrowDays",preparation,
            StringComparison.Ordinal);
        Assert.Contains("cropData?.DaysInPhase,traitValues",preparation,StringComparison.Ordinal);
        Assert.DoesNotContain("traitPlanner?.ApplyRegrowth",preparation,StringComparison.Ordinal);
        Assert.Contains("ReportContinuousHarvestUnavailable",preparation,StringComparison.Ordinal);
        Assert.Contains("resistance>=1d?0d:CreateCrowResistanceRoll",ReadHost("ModEntry.cs"),
            StringComparison.Ordinal);
        string traits=ReadHost("HostHarvestTraits.cs");
        Assert.Contains("value>=1d",traits,StringComparison.Ordinal);
        Assert.Contains("ContinuousHarvestPresent==true",traits,StringComparison.Ordinal);
        Assert.Contains("Math.Ceiling(requested)",traits,StringComparison.Ordinal);
        Assert.Contains("lower=(3L*vanillaMatureDays+3)/4",traits,StringComparison.Ordinal);
    }
}
