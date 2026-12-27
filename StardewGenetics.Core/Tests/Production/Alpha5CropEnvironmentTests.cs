using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>Alpha.5-C Host 环境纯规则、耐旱状态与阈值边界自动化覆盖。</summary>
public sealed class Alpha5CropEnvironmentTests
{
    private const string Cold="Test.effect.cold_resistance";
    private const string Heat="Test.effect.heat_resistance";
    private const string Drought="Test.effect.drought_resistance";

    private static HostCropEnvironmentPolicyDefinition Policy()=>new(
        Cold,Heat,Drought,
        new[]
        {
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,
                HostCropSeasonMask.Summer,HostCropToleranceKind.Heat,0.50,0.75),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,
                HostCropSeasonMask.Winter,HostCropToleranceKind.Cold,0.50,0.75),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Summer,
                HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,HostCropToleranceKind.Cold,0.50,0.75),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Summer,
                HostCropSeasonMask.Winter,HostCropToleranceKind.Cold,0.75,1.00),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Winter,
                HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,HostCropToleranceKind.Heat,0.50,0.75),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Winter,
                HostCropSeasonMask.Summer,HostCropToleranceKind.Heat,0.75,1.00),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring,
                HostCropSeasonMask.Fall,HostCropToleranceKind.Cold|HostCropToleranceKind.Heat,0.50,0.75),
            new HostCropSeasonExtensionRule(HostCropSeasonMask.Fall,
                HostCropSeasonMask.Spring,HostCropToleranceKind.Cold|HostCropToleranceKind.Heat,0.50,0.75)
        },
        new[]{new HostCropDroughtProtectionRule(0.60,1),new HostCropDroughtProtectionRule(1.00,2)},
        "Test policy");

    private static HostCropToleranceValues Values(double? cold=null,double? heat=null,double? drought=null)=>
        new(cold,heat,drought);

    private static readonly HostCropSeason[] AllSeasons=
    {
        HostCropSeason.Spring,HostCropSeason.Summer,HostCropSeason.Fall,HostCropSeason.Winter
    };

    [Fact]
    public void NormalAndExtremeSeasonThresholdsUseRawInclusiveBoundaries()
    {
        var policy=Policy();
        var spring=new[]{HostCropSeason.Spring};
        var summer=new[]{HostCropSeason.Summer};
        foreach(var (value,grow,plant) in new[]
                {
                    (0.49,false,false),(0.499999,false,false),(0.50,true,false),(0.74,true,false),
                    (0.749999,true,false),(0.75,true,true),(0.99,true,true),(1.0,true,true)
                })
        {
            Assert.Equal(grow,HostCropEnvironmentRules.AllowsSeason(policy,spring,HostCropSeason.Summer,
                Values(heat:value),false,false));
            Assert.Equal(plant,HostCropEnvironmentRules.AllowsSeason(policy,spring,HostCropSeason.Summer,
                Values(heat:value),true,false));
        }
        foreach(var (value,grow,plant) in new[]
                {
                    (0.49,false,false),(0.50,false,false),(0.74,false,false),(0.749999,false,false),
                    (0.75,true,false),(0.99,true,false),(1.0,true,true)
                })
        {
            Assert.Equal(grow,HostCropEnvironmentRules.AllowsSeason(policy,summer,HostCropSeason.Winter,
                Values(cold:value),false,false));
            Assert.Equal(plant,HostCropEnvironmentRules.AllowsSeason(policy,summer,HostCropSeason.Winter,
                Values(cold:value),true,false));
        }
    }

    [Fact]
    public void FourSeasonMatrixCoversAllNativeTargetPairsAndSpringFallMaximum()
    {
        var policy=Policy();
        var normal=new[]
        {
            (HostCropSeason.Spring,HostCropSeason.Summer,HostCropToleranceKind.Heat,false),
            (HostCropSeason.Spring,HostCropSeason.Fall,HostCropToleranceKind.Heat,false),
            (HostCropSeason.Spring,HostCropSeason.Winter,HostCropToleranceKind.Cold,false),
            (HostCropSeason.Summer,HostCropSeason.Spring,HostCropToleranceKind.Cold,false),
            (HostCropSeason.Summer,HostCropSeason.Fall,HostCropToleranceKind.Cold,false),
            (HostCropSeason.Summer,HostCropSeason.Winter,HostCropToleranceKind.Cold,true),
            (HostCropSeason.Fall,HostCropSeason.Spring,HostCropToleranceKind.Cold,false),
            (HostCropSeason.Fall,HostCropSeason.Summer,HostCropToleranceKind.Heat,false),
            (HostCropSeason.Fall,HostCropSeason.Winter,HostCropToleranceKind.Cold,false),
            (HostCropSeason.Winter,HostCropSeason.Spring,HostCropToleranceKind.Heat,false),
            (HostCropSeason.Winter,HostCropSeason.Summer,HostCropToleranceKind.Heat,true),
            (HostCropSeason.Winter,HostCropSeason.Fall,HostCropToleranceKind.Heat,false)
        };
        foreach(var native in AllSeasons)
        {
            foreach(var target in AllSeasons)
            {
                bool nativeTarget=native==target;
                var expected=normal.SingleOrDefault(item=>item.Item1==native&&item.Item2==target);
                if(nativeTarget)
                {
                    Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{native},target,
                        Values(),false,false));
                    Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{native},target,
                        Values(),true,false));
                    continue;
                }
                double growth=expected.Item4?0.75:0.50;
                double planting=expected.Item4?1.00:0.75;
                var below=expected.Item3==HostCropToleranceKind.Heat
                    ?Values(heat:growth-0.000001)
                    :Values(cold:growth-0.000001);
                Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,new[]{native},target,
                    below,false,false));
                Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,new[]{native},target,
                    below,true,false));
                var atGrowth=expected.Item3==HostCropToleranceKind.Heat
                    ?Values(heat:growth)
                    :Values(cold:growth);
                Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{native},target,
                    atGrowth,false,false));
                Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,new[]{native},target,
                    atGrowth,true,false));
                var atPlant=expected.Item3==HostCropToleranceKind.Heat
                    ?Values(heat:planting)
                    :Values(cold:planting);
                Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{native},target,
                    atPlant,false,false));
                Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{native},target,
                    atPlant,true,false));
                Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,new[]{native},target,
                    Values(),false,false));
            }
        }

        // 春<->秋：耐寒与耐暑取较高值，任一达到对应阈值即可。
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Spring},
            HostCropSeason.Fall,Values(cold:0.50),false,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Spring},
            HostCropSeason.Fall,Values(heat:0.50),false,false));
        Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Spring},
            HostCropSeason.Fall,Values(cold:0.499999,heat:0.499999),false,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Fall},
            HostCropSeason.Spring,Values(heat:0.50),false,false));
    }

    [Fact]
    public void MultiNativeSeasonsUseAnyLegalExtensionPathAndOriginalSeasonAlwaysPasses()
    {
        var policy=Policy();
        var native=new[]{HostCropSeason.Spring,HostCropSeason.Summer};
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,native,HostCropSeason.Spring,
            Values(),true,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,native,HostCropSeason.Summer,
            Values(),true,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,native,HostCropSeason.Fall,
            Values(cold:0.50),false,false));
        Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,native,HostCropSeason.Fall,
            Values(cold:0.50),true,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,native,HostCropSeason.Fall,
            Values(cold:0.75),true,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,native,HostCropSeason.Winter,
            Values(cold:0.50),false,false));
        Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,native,HostCropSeason.Winter,
            Values(cold:0.50),true,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,native,HostCropSeason.Winter,
            Values(cold:0.75),true,false));
        Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Spring,
            HostCropSeason.Fall},HostCropSeason.Summer,Values(heat:0.499999),true,false));
        Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Spring,
            HostCropSeason.Fall},HostCropSeason.Summer,Values(heat:0.50),false,false));
    }

    [Fact]
    public void IgnoringSeasonsAndMissingInformationPreserveVanillaFallbacks()
    {
        var policy=Policy();
        foreach(var season in AllSeasons)
        {
            Assert.True(HostCropEnvironmentRules.AllowsSeason(policy,new[]{HostCropSeason.Winter},
                season,Values(),true,true));
            Assert.True(HostCropEnvironmentRules.AllowsSeason(null,new[]{HostCropSeason.Winter},
                HostCropSeason.Winter,Values(),true,false));
            Assert.Equal(season==HostCropSeason.Winter,HostCropEnvironmentRules.AllowsSeason(null,
                new[]{HostCropSeason.Winter},season,Values(),true,false));
        }
        Assert.False(HostCropEnvironmentRules.AllowsSeason(policy,Array.Empty<HostCropSeason>(),
            HostCropSeason.Spring,Values(cold:1,heat:1),true,false));
        Assert.Equal(HostCropSeasonMask.Spring|HostCropSeasonMask.Fall,
            HostCropEnvironmentRules.AllowedSeasons(policy,new[]{HostCropSeason.Fall,HostCropSeason.Spring},
                null,true,false));
    }

    [Fact]
    public void DroughtThresholdsAndDeterministicConsecutiveDryDayProtectionCoverBoundaries()
    {
        var policy=Policy();
        foreach(var (value,days) in new[]
                {
                    (0.0,0),(0.59,0),(0.599999,0),(0.60,1),(0.99,1),(0.999999,1),(1.0,2)
                })
            Assert.Equal(days,HostCropEnvironmentRules.DroughtProtectionDays(policy,Values(drought:value)));
        Assert.Equal(0,HostCropEnvironmentRules.DroughtProtectionDays(policy,null));

        var previous=(HostCropDroughtState?)null;
        var day1=HostCropEnvironment.AdvanceDrought(previous,false,"save","material",10,true,false,1);
        Assert.True(day1.AllowGrowth);
        Assert.Equal(1,day1.NextState!.ConsecutiveDryDays);
        Assert.True(HostCropDroughtStateCodec.TryDecode(HostCropDroughtStateCodec.Encode(day1.NextState),
            "save","material",out var loaded));
        Assert.Equal(day1.NextState,loaded);
        var repeated=HostCropEnvironment.AdvanceDrought(day1.NextState,false,"save","material",10,true,false,1);
        Assert.True(repeated.AllowGrowth);
        Assert.Equal(1,repeated.NextState!.ConsecutiveDryDays);
        var day2=HostCropEnvironment.AdvanceDrought(repeated.NextState,false,"save","material",11,true,false,1);
        Assert.False(day2.AllowGrowth);
        Assert.Equal(2,day2.NextState!.ConsecutiveDryDays);
        Assert.True(HostCropDroughtStateCodec.TryDecode(HostCropDroughtStateCodec.Encode(day2.NextState),
            "save","material",out loaded));
        Assert.Equal(day2.NextState,loaded);
        var day3=HostCropEnvironment.AdvanceDrought(day2.NextState,false,"save","material",12,true,false,1);
        Assert.False(day3.AllowGrowth);
        Assert.Equal(3,day3.NextState!.ConsecutiveDryDays);

        var full=HostCropEnvironment.AdvanceDrought(null,false,"save","material",20,true,false,2);
        Assert.True(full.AllowGrowth);
        var fullDay2=HostCropEnvironment.AdvanceDrought(full.NextState,false,"save","material",21,true,false,2);
        Assert.True(fullDay2.AllowGrowth);
        Assert.Equal(2,fullDay2.NextState!.ConsecutiveDryDays);
        var fullDay3=HostCropEnvironment.AdvanceDrought(fullDay2.NextState,false,"save","material",22,true,false,2);
        Assert.False(fullDay3.AllowGrowth);

        var wet=HostCropEnvironment.AdvanceDrought(fullDay3.NextState,false,"save","material",23,true,true,1);
        Assert.True(wet.AllowGrowth);
        Assert.Null(wet.NextState);
        var afterReset=HostCropEnvironment.AdvanceDrought(null,false,"save","material",24,true,false,1);
        Assert.True(afterReset.AllowGrowth);
        Assert.Equal(1,afterReset.NextState!.ConsecutiveDryDays);

        var noWatering=HostCropEnvironment.AdvanceDrought(day2.NextState,false,"save","material",13,false,false,0);
        Assert.True(noWatering.AllowGrowth);
        Assert.Null(noWatering.NextState);
        var noProtection=HostCropEnvironment.AdvanceDrought(null,false,"save","material",14,true,false,0);
        Assert.False(noProtection.AllowGrowth);
        Assert.Null(noProtection.NextState);
    }

    [Fact]
    public void DroughtStateRoundTripsAndFailsClosedOnMissingCorruptOrForeignData()
    {
        var state=new HostCropDroughtState("save","material",42,2);
        string raw=HostCropDroughtStateCodec.Encode(state);
        Assert.True(HostCropDroughtStateCodec.TryDecode(raw,"save","material",out var restored));
        Assert.Equal(state,restored);
        Assert.False(HostCropDroughtStateCodec.TryDecode(raw,"other-save","material",out _));
        Assert.False(HostCropDroughtStateCodec.TryDecode(raw,"save","other-material",out _));
        Assert.False(HostCropDroughtStateCodec.TryDecode("{broken","save","material",out _));
        Assert.False(HostCropDroughtStateCodec.TryDecode(null,"save","material",out _));

        var corrupt=HostCropEnvironment.AdvanceDrought(null,true,"save","material",100,true,false,2);
        Assert.False(corrupt.AllowGrowth);
        Assert.Equal(1,corrupt.NextState!.ConsecutiveDryDays);
        var clock=HostCropEnvironment.AdvanceDrought(state,false,"save","material",41,true,false,2);
        Assert.False(clock.AllowGrowth);
        Assert.Equal(1,clock.NextState!.ConsecutiveDryDays);
        var foreign=HostCropEnvironment.AdvanceDrought(
            new HostCropDroughtState("save","material",100,2),false,"save","other-material",101,true,false,2);
        Assert.False(foreign.AllowGrowth);
        Assert.Equal(1,foreign.NextState!.ConsecutiveDryDays);
    }

    [Fact]
    public void PolicyValidationRejectsInvalidThresholdsMasksAndDuplicates()
    {
        Assert.True(HostCropEnvironmentRules.IsValidPolicy(Policy()));
        Assert.False(HostCropEnvironmentRules.IsValidPolicy(Policy() with
        {
            SeasonRules=new[]{new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring,
                HostCropSeasonMask.Spring,HostCropToleranceKind.Heat,0.50,0.75)}
        }));
        Assert.False(HostCropEnvironmentRules.IsValidPolicy(Policy() with
        {
            SeasonRules=new[]{new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring,
                HostCropSeasonMask.Summer,HostCropToleranceKind.Heat,0.50,0.75),
                new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring,
                    HostCropSeasonMask.Summer,HostCropToleranceKind.Heat,0.50,0.75)}
        }));
        Assert.False(HostCropEnvironmentRules.IsValidPolicy(Policy() with
        {
            SeasonRules=new[]{new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring,
                HostCropSeasonMask.Summer,HostCropToleranceKind.Heat,0.75,0.50)}
        }));
        Assert.False(HostCropEnvironmentRules.IsValidPolicy(Policy() with
        {
            DroughtProtectionRules=new[]{new HostCropDroughtProtectionRule(0.60,1),
                new HostCropDroughtProtectionRule(0.60,2)}
        }));
        Assert.False(HostCropEnvironmentRules.IsValidPolicy(Policy() with
        {
            DroughtProtectionRules=new[]{new HostCropDroughtProtectionRule(1.01,1)}
        }));
    }

    [Fact]
    public void HarmonySeasonInjectionMatchesVanillaCallOpcodeAndKeepsExactAuthorization()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null&&!File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))
            directory=directory.Parent;
        Assert.NotNull(directory);
        string hook=File.ReadAllText(Path.Combine(directory!.FullName,"StardewGenetics.Host",
            "SmapiCropEnvironmentHook.cs"));
        Assert.Contains("nameof(HoeDirt.plant)",hook,StringComparison.Ordinal);
        Assert.Contains("nameof(Crop.IsInSeason)",hook,StringComparison.Ordinal);
        Assert.Contains("nameof(Crop.newDay)",hook,StringComparison.Ordinal);
        Assert.Contains("nameof(List<Season>.Contains)",hook,StringComparison.Ordinal);
        Assert.Contains("instruction.opcode==OpCodes.Call||instruction.opcode==OpCodes.Callvirt",
            hook,StringComparison.Ordinal);
        Assert.Contains("SmapiPlantingInputHook.IsSeasonExtensionAuthorized()",hook,
            StringComparison.Ordinal);
        string transaction=File.ReadAllText(Path.Combine(directory.FullName,"StardewGenetics.Host",
            "SmapiPlantingTransaction.cs"));
        Assert.Contains("proof=proof with {AllowSeasonExtension=true};",transaction,StringComparison.Ordinal);
        Assert.Contains("SmapiCropEnvironment.CanExtendPlanting",transaction,StringComparison.Ordinal);
        string adapter=File.ReadAllText(Path.Combine(directory.FullName,"StardewGenetics.Host",
            "SmapiVanillaPlantingAdapter.cs"));
        Assert.Contains("proof.AllowSeasonExtension",adapter,StringComparison.Ordinal);
        Assert.Contains("AuthorizePlanting(proof.Dirt,seedObjectId,proof.Player)",adapter,
            StringComparison.Ordinal);
        string entry=File.ReadAllText(Path.Combine(directory.FullName,"StardewGenetics.Host","ModEntry.cs"));
        Assert.Contains("AllowCropEnvironmentGrowth",entry,StringComparison.Ordinal);
        Assert.Contains("AdjustCropEnvironmentWater",entry,StringComparison.Ordinal);
        Assert.Contains("crop.modData.ContainsKey(SmapiMaterialBinding.Key)",entry,StringComparison.Ordinal);
        string helper=File.ReadAllText(Path.Combine(directory.FullName,"StardewGenetics.Host",
            "SmapiCropEnvironment.cs"));
        Assert.Contains("SeedsIgnoreSeasonsHere",helper,StringComparison.Ordinal);
        Assert.Contains("location.IsOutdoors",helper,StringComparison.Ordinal);
    }
}
