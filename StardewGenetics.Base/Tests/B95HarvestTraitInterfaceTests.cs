using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>B9.5 官方产量/再生性状声明、Host 策略注册、表型语义、品种解耦与中英说明回归。</summary>
public sealed class B95HarvestTraitInterfaceTests
{
    private const string YieldEffect="StardewGenetics.Base.effect.yield_bonus";
    private const string RegrowthEffect="StardewGenetics.Base.effect.regrowth_speed";
    private const string MarketEffect="StardewGenetics.Base.effect.market_value_multiplier";

    [Fact]
    public void OfficialYieldAndRegrowthPoliciesRegisterOnlyDuringStartupWindowAndAppearInSnapshot()
    {
        Assert.Equal(YieldEffect,BaseOfficialContent.YieldBonusEffectId);
        Assert.Equal(RegrowthEffect,BaseOfficialContent.RegrowthSpeedEffectId);
        var (core,catalog)=B9VarietySupport.Official();
        Assert.Contains(catalog.Effects,effect=>effect.Id==BaseOfficialContent.YieldBonusEffectId);
        Assert.Contains(catalog.Effects,effect=>effect.Id==BaseOfficialContent.RegrowthSpeedEffectId);
        var official=BaseOfficialContent.LoadAsset(B2TestSupport.BaseDirectory())[BaseOfficialContent.OwnerId];
        var yieldDefinition=official.Effects.Single(effect=>effect.Id==BaseOfficialContent.YieldBonusEffectId);
        Assert.Equal(0.0,yieldDefinition.Minimum);
        Assert.Equal(1.0,yieldDefinition.Maximum);
        var regrowthDefinition=official.Effects.Single(effect=>effect.Id==BaseOfficialContent.RegrowthSpeedEffectId);
        Assert.Equal(0.8,regrowthDefinition.Minimum);
        Assert.Equal(1.5,regrowthDefinition.Maximum);

        var installed=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.OwnerId};
        var api=new StartupApi(installed.Contains);
        var traits=Assert.IsAssignableFrom<IGeneticsHostHarvestTraits>(api);
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.HarvestTraits));
        Assert.True(BaseHostApiContract.RequiredCapabilities.HasFlag(HostApiCapabilities.HarvestTraits));
        Assert.True(BaseHostApiContract.Evaluate(api).Success);
        Assert.Equal(HostHarvestTraitRegistrationStatus.Unauthorized,
            traits.RegisterHarvestTraitPolicy("Uninstalled",new(YieldEffect,HostHarvestTraitKind.YieldBonus,"x")));
        Assert.Equal(HostHarvestTraitRegistrationStatus.ForeignNamespace,
            traits.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new("Other.effect.yield_bonus",HostHarvestTraitKind.YieldBonus,"x")));
        Assert.Equal(HostHarvestTraitRegistrationStatus.InvalidOrDuplicate,
            traits.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new(YieldEffect,(HostHarvestTraitKind)99,"x")));
        HostHarvestTraitRegistrationStatus? yieldStatus=null,regrowthStatus=null;
        Assert.True(api.RegisterStartup(BaseOfficialContent.OwnerId,_=>
        {
            yieldStatus=traits.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new HostHarvestTraitPolicyDefinition(BaseOfficialContent.YieldBonusEffectId,
                    HostHarvestTraitKind.YieldBonus,"Official yield bonus",1,"desc"));
            regrowthStatus=traits.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new HostHarvestTraitPolicyDefinition(BaseOfficialContent.RegrowthSpeedEffectId,
                    HostHarvestTraitKind.RegrowthSpeed,"Official regrowth speed",1,"desc"));
        }));
        api.Complete(core);
        Assert.Equal(HostHarvestTraitRegistrationStatus.Registered,yieldStatus);
        Assert.Equal(HostHarvestTraitRegistrationStatus.Registered,regrowthStatus);
        var snapshot=Assert.IsType<HostHarvestTraitPolicySnapshot>(
            traits.GetHarvestTraitPolicies(BaseOfficialContent.OwnerId));
        Assert.True(snapshot.Frozen);
        Assert.Equal(2,snapshot.Policies.Count);
        Assert.Contains(snapshot.Policies,policy=>policy.EffectId==YieldEffect&&
            policy.Kind==HostHarvestTraitKind.YieldBonus);
        Assert.Contains(snapshot.Policies,policy=>policy.EffectId==RegrowthEffect&&
            policy.Kind==HostHarvestTraitKind.RegrowthSpeed);
        Assert.Equal(HostHarvestTraitRegistrationStatus.Closed,
            traits.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new(BaseOfficialContent.OwnerId+".effect.third",HostHarvestTraitKind.YieldBonus,"Late")));
        Assert.Null(traits.GetHarvestTraitPolicies("Uninstalled.Owner"));

        var aborted=new StartupApi(installed.Contains);
        var abortedTraits=Assert.IsAssignableFrom<IGeneticsHostHarvestTraits>(aborted);
        Assert.Equal(HostHarvestTraitRegistrationStatus.Registered,
            abortedTraits.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new(YieldEffect,HostHarvestTraitKind.YieldBonus,"x")));
        aborted.Abort();
        Assert.Equal(HostHarvestTraitRegistrationStatus.Closed,
            abortedTraits.RegisterHarvestTraitPolicy(BaseOfficialContent.OwnerId,
                new(RegrowthEffect,HostHarvestTraitKind.RegrowthSpeed,"x")));
        Assert.Empty(Assert.IsType<HostHarvestTraitPolicySnapshot>(
            abortedTraits.GetHarvestTraitPolicies(BaseOfficialContent.OwnerId)).Policies);
    }

    [Fact]
    public void OfficialPhenotypesDriveYieldRegrowthAndMarketCalculationWithoutRebalancing()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var yieldIds=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.YieldBonusEffectId};
        var regrowthIds=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.RegrowthSpeedEffectId};
        var marketIds=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.MarketValueEffectId};

        var parsnip=core.InitialMaterials.Create(BaseOfficialContent.SpeciesIdFor("parsnip"));
        var standard=B2TestSupport.WithGenes(parsnip,
            ("Yield",new[]{"B","B"}),("RegrowthRate",new[]{"R","R"}),("MarketValue",new[]{"V","V"}));
        var standardValues=HostHarvestTraits.Resolve(standard,core.Phenotypes,yieldIds,regrowthIds);
        Assert.Equal(0.40,standardValues!.YieldBonus!.Value,6);
        Assert.Equal(1.45,standardValues.RegrowthSpeed!.Value,6);
        Assert.Equal(1.35,HostMarketPricing.SelectMultiplier(core.Query.EvaluatePhenotype(standard),marketIds)!.Value,6);
        Assert.Equal(2,HostHarvestTraits.CalculateYieldQuantity(1,999,0.40,()=>0.39));
        Assert.Equal(1,HostHarvestTraits.CalculateYieldQuantity(1,999,0.40,()=>0.40));
        Assert.Equal(3,HostHarvestTraits.CalculateRegrowthDays(4,1.45));

        var hetero=B2TestSupport.WithGenes(parsnip,
            ("Yield",new[]{"B","b"}),("RegrowthRate",new[]{"R","r"}),("MarketValue",new[]{"V","v"}));
        var heteroValues=HostHarvestTraits.Resolve(hetero,core.Phenotypes,yieldIds,regrowthIds);
        Assert.Equal(0.10,heteroValues!.YieldBonus!.Value,6);
        Assert.Equal(1.12,heteroValues.RegrowthSpeed!.Value,6);
        Assert.Equal(1.10,HostMarketPricing.SelectMultiplier(core.Query.EvaluatePhenotype(hetero),marketIds)!.Value,6);
        Assert.Equal(4,HostHarvestTraits.CalculateRegrowthDays(4,1.12));

        var strawberry=core.InitialMaterials.Create(BaseOfficialContent.StrawberrySpeciesId);
        var strawberryElite=B2TestSupport.WithGenes(strawberry,
            ("Yield",new[]{"B","B","B","B"}),("RegrowthRate",new[]{"R","R","R","R"}),
            ("MarketValue",new[]{"V","V","V","V"}));
        var eliteValues=HostHarvestTraits.Resolve(strawberryElite,core.Phenotypes,yieldIds,regrowthIds);
        Assert.Equal(1.0,eliteValues!.YieldBonus!.Value,6);
        Assert.Equal(1.50,eliteValues.RegrowthSpeed!.Value,6);
        Assert.Equal(1.35,HostMarketPricing.SelectMultiplier(
            core.Query.EvaluatePhenotype(strawberryElite),marketIds)!.Value,6);
        Assert.Equal(2,HostHarvestTraits.CalculateYieldQuantity(1,999,1.0,()=>throw new InvalidOperationException()));
        var rare=B2TestSupport.WithGenes(strawberryElite,("Sweetness",new[]{"Sw","Sw","Sw","Sx"}));
        Assert.Equal(0.85,HostHarvestTraits.Resolve(rare,core.Phenotypes,yieldIds,regrowthIds)!.YieldBonus!.Value,6);
        Assert.Equal(1.50,HostMarketPricing.SelectMultiplier(core.Query.EvaluatePhenotype(rare),marketIds)!.Value,6);

        var none=B2TestSupport.WithGenes(parsnip,("Yield",new[]{"b","b"}),
            ("RegrowthRate",new[]{"r","r"}),("MarketValue",new[]{"v","v"}));
        var noneValues=HostHarvestTraits.Resolve(none,core.Phenotypes,yieldIds,regrowthIds);
        Assert.Null(noneValues?.YieldBonus);
        Assert.Null(noneValues?.RegrowthSpeed);
        Assert.Null(HostMarketPricing.SelectMultiplier(core.Query.EvaluatePhenotype(none),marketIds));
    }

    [Fact]
    public void VarietyRegistrationRenameUnregisterStayDecoupledFromYieldRegrowthAndPrice()
    {
        var (core,catalog)=B9VarietySupport.Official();
        var yieldIds=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.YieldBonusEffectId};
        var regrowthIds=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.RegrowthSpeedEffectId};
        var marketIds=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.MarketValueEffectId};
        var initial=core.InitialMaterials.Create(BaseOfficialContent.SpeciesIdFor("parsnip"));
        var record=B2TestSupport.WithGenes(initial,
            ("Yield",new[]{"B","B"}),("RegrowthRate",new[]{"R","R"}),("MarketValue",new[]{"V","V"}));
        (double? Yield,double? Regrowth,double? Market) Snapshot()
        {
            var values=HostHarvestTraits.Resolve(record,core.Phenotypes,yieldIds,regrowthIds);
            return (values?.YieldBonus,values?.RegrowthSpeed,
                HostMarketPricing.SelectMultiplier(core.Query.EvaluatePhenotype(record),marketIds));
        }
        var before=Snapshot();
        Assert.Equal(0.40,before.Yield!.Value,6);
        Assert.Equal(1.45,before.Regrowth!.Value,6);
        Assert.Equal(1.35,before.Market!.Value,6);
        var registry=new VarietyRegistry(new VarietySaveState());
        var variety=B9VarietySupport.Register(registry,record,catalog,core.Query,"Golden Parsnip",11,
            B9VarietySupport.IdGenerator(95));
        Assert.Equal(before,Snapshot());
        Assert.Equal(VarietyMutationStatus.Renamed,registry.Rename(variety.VarietyId,"Renamed Parsnip").Status);
        Assert.Equal(before,Snapshot());
        Assert.Equal(VarietyMutationStatus.Removed,registry.Unregister(variety.VarietyId).Status);
        Assert.Equal(before,Snapshot());
        Assert.Equal(record.Material.Genes["Yield"],new[]{"B","B"});
        Assert.Equal(record.Material.Genes["RegrowthRate"],new[]{"R","R"});
        Assert.Equal(record.Material.Genes["MarketValue"],new[]{"V","V"});
        Assert.Empty(registry.Records);
    }

    [Fact]
    public void BilingualLocalizationDescribesActualYieldAndRegrowthScopeAndLimitations()
    {
        foreach(var file in new[]{"default.json","zh.json"})
        {
            string path=Path.Combine(B2TestSupport.BaseDirectory(),"i18n",file);
            string json=File.ReadAllText(path);
            var translator=B2TestSupport.FileTranslator(file);
            var text=new GeneticsBrowserText(key=>translator(key));
            string yieldDescription=text.Text("trait.effect.yield_bonus.desc");
            string regrowthDescription=text.Text("trait.effect.regrowth_speed.desc");
            string growthDescription=text.Text("trait.effect.growth_speed.desc");
            string disclaimer=text.Text("material.evaluation.disclaimer");
            if(file=="default.json")
            {
                Assert.DoesNotContain("Chance of extra harvest.",json,StringComparison.Ordinal);
                Assert.Contains("integer part is guaranteed",yieldDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("rolled once per successful harvest",yieldDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("ordinary side products",yieldDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("sunflower extra seeds",yieldDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("does not affect unbound crops",yieldDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("minimum 1 day",regrowthDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("applied once after each successful harvest",regrowthDescription,
                    StringComparison.OrdinalIgnoreCase);
                Assert.Contains("does not change first growth time",regrowthDescription,
                    StringComparison.OrdinalIgnoreCase);
                Assert.Contains("single-harvest crops",regrowthDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("initial growth phase",growthDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("does not affect regrowth",growthDescription,StringComparison.OrdinalIgnoreCase);
                Assert.Contains("processing effects are implemented or applied",disclaimer,
                    StringComparison.OrdinalIgnoreCase);
                Assert.Contains("not dynamic market prices or variety registration bonuses",disclaimer,
                    StringComparison.OrdinalIgnoreCase);
                Assert.Contains("Yield bonus, regrowth speed and market value multiplier are applied by the Host",
                    disclaimer,StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                Assert.DoesNotContain("有机会获得额外收获。",json,StringComparison.Ordinal);
                Assert.Contains("整数部分固定获得",yieldDescription,StringComparison.Ordinal);
                Assert.Contains("小数部分在每次成功收获时抽取一次",yieldDescription,StringComparison.Ordinal);
                Assert.Contains("普通副产物",yieldDescription,StringComparison.Ordinal);
                Assert.Contains("向日葵额外种子",yieldDescription,StringComparison.Ordinal);
                Assert.Contains("不影响普通未绑定作物",yieldDescription,StringComparison.Ordinal);
                Assert.Contains("最低 1 天",regrowthDescription,StringComparison.Ordinal);
                Assert.Contains("每次成功收获仅应用一次",regrowthDescription,StringComparison.Ordinal);
                Assert.Contains("不改变首次生长时间",regrowthDescription,StringComparison.Ordinal);
                Assert.Contains("一次性作物",regrowthDescription,StringComparison.Ordinal);
                Assert.Contains("首次生长阶段",growthDescription,StringComparison.Ordinal);
                Assert.Contains("不影响收获后的再生周期",growthDescription,StringComparison.Ordinal);
                Assert.Contains("加工效果已经实现或生效",disclaimer,StringComparison.Ordinal);
                Assert.Contains("动态市场价格或品种登记奖励",disclaimer,StringComparison.Ordinal);
                Assert.Contains("额外产量、再生速度与市场价值倍率由 Host 按各自性状说明实际结算",disclaimer,
                    StringComparison.Ordinal);
            }
        }
    }
}
