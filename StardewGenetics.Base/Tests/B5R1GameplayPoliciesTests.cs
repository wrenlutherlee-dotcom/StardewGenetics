using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B5R1GameplayPoliciesTests
{
    private static HostGameplayPolicyContext Context(HostGameplayOperationKind operation,int quantity,
        long playerId=42)=>
        new(playerId,"save",operation,quantity,"StardewGenetics.Base.species.crop.parsnip","mat-1","(O)101",
            null,5,1200,"spring",operation==HostGameplayOperationKind.ArtificialHybridization?"cross":null,
            quantity,quantity,operation==HostGameplayOperationKind.Nursery?"(O)Seedling":null);

    private static (HostGameplayPolicyEngine Engine,HostGameplayPolicyRegistry Registry) Build(
        BreedingContentPack? breeding=null,GeneticsSkillConfig? skill=null,
        Func<HostGameplayPolicyContext,string,bool>? hasProfession=null)
    {
        var registry=new HostGameplayPolicyRegistry();
        var scoped=registry.ForOwner(BaseOfficialContent.OwnerId);
        Assert.True(GameplayProfessionPolicies.Register(scoped,breeding??BaseBreedingConfig.Default(),
            skill??GeneticsSkillConfig.Default(),hasProfession??((_,_)=>false),key=>"en:"+key));
        var engine=registry.TryFreeze()!;
        return (engine,registry);
    }

    [Fact]
    public void BaseRegistersTrustedBaseRulesAndProfessionPoliciesWithOwnerNamespace()
    {
        var (engine,registry)=Build();
        var snapshot=registry.Snapshot();
        Assert.True(snapshot.Frozen);
        Assert.Equal(7,snapshot.BaseRules.Count);
        Assert.Equal(6,snapshot.Policies.Count);
        Assert.Equal(2,snapshot.EngineeringUnlocks.Count);
        Assert.All(snapshot.BaseRules,
            item=>Assert.StartsWith(BaseOfficialContent.OwnerId+".",item.Id,StringComparison.Ordinal));
        Assert.All(snapshot.Policies,
            item=>Assert.StartsWith(BaseOfficialContent.OwnerId+".",item.Id,StringComparison.Ordinal));
        Assert.Contains(snapshot.BaseRules,item=>item.Id==GameplayProfessionPolicies.NurseryGoldFeeRuleId&&
            item.BaseValue==20);
        Assert.Contains(snapshot.BaseRules,item=>item.Id==GameplayProfessionPolicies.HybridizationGoldFeeRuleId&&
            item.BaseValue==10);
        Assert.Contains(snapshot.BaseRules,item=>item.Id==GameplayProfessionPolicies.NurseryConsumptionRuleId&&
            item.BaseValue==1);
        Assert.Contains(snapshot.BaseRules,item=>item.Id==GameplayProfessionPolicies.NurseryOutputRuleId&&
            item.BaseValue==1);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Closed,
            registry.ForOwner(BaseOfficialContent.OwnerId).RegisterBaseRule(
                GameplayProfessionPolicies.BuildBaseRules(BaseBreedingConfig.Default())[0]));
        Assert.NotNull(engine);
    }

    [Fact]
    public void ProfessionPoliciesApplyRealMultipliersOnlyWhenProfessionCallbackIsActive()
    {
        var active=new HashSet<string>();
        var (engine,_)=Build(hasProfession:(context,key)=>context.PlayerId==42&&active.Contains(key));

        var noProfession=engine.Evaluate(Context(HostGameplayOperationKind.Nursery,2),0,false,
            HostGameplayRemainderState.Empty);
        Assert.True(noProfession.Success,noProfession.ErrorCode);
        Assert.Equal(40,noProfession.GoldCost);
        Assert.Equal(2,noProfession.MaterialConsumption);
        Assert.Equal(2,noProfession.OutputQuantity);
        Assert.Contains(noProfession.Quote!.Policies,line=>!line.Active&&!line.Effective);
        Assert.All(noProfession.Quote.Policies,line=>Assert.False(line.Active));

        active.Add("breeder");
        var breeder=engine.Evaluate(Context(HostGameplayOperationKind.Nursery,2),0,false,
            HostGameplayRemainderState.Empty);
        Assert.True(breeder.Success);
        Assert.Equal(30,breeder.GoldCost); // 20×2×0.75
        Assert.Equal(2,breeder.MaterialConsumption);
        Assert.Equal(0.75m,breeder.Quote!.GoldMultiplier);
        Assert.True(breeder.Quote.Policies.Single(line=>
            line.PolicyId==GameplayProfessionPolicies.BreederNurseryFeePolicyId).Effective);
        Assert.Equal(0,engine.Evaluate(Context(HostGameplayOperationKind.Nursery,2),0,false,
            HostGameplayRemainderState.Empty).GoldCost-breeder.GoldCost);
        var hybridization=engine.Evaluate(Context(HostGameplayOperationKind.ArtificialHybridization,3),0,false,
            HostGameplayRemainderState.Empty);
        Assert.True(hybridization.Success);
        Assert.Equal(23,hybridization.GoldCost); // 10×3×0.75=22.5 -> 23
        var self=engine.Evaluate(Context(HostGameplayOperationKind.ArtificialHybridization,2)
            with{Variant="self"},0,false,HostGameplayRemainderState.Empty);
        Assert.Equal(15,self.GoldCost);

        // 职业身份与 Host 权威上下文玩家不一致时不得读取本地职业状态。
        var wrongPlayer=engine.Evaluate(Context(HostGameplayOperationKind.Nursery,2,playerId:7),0,false,
            HostGameplayRemainderState.Empty);
        Assert.Equal(40,wrongPlayer.GoldCost);
        Assert.All(wrongPlayer.Quote!.Policies,line=>Assert.False(line.Active));

        active.Add("propagation_expert");
        var propagation=engine.Evaluate(Context(HostGameplayOperationKind.Nursery,2),0,false,
            HostGameplayRemainderState.Empty);
        Assert.True(propagation.Success);
        Assert.Equal(30,propagation.GoldCost);
        Assert.Equal(1,propagation.MaterialConsumption); // 2×0.8=1.6
        Assert.Equal(600_000_000_000L,propagation.NextRemainders!.Entries.Single().Units);
        Assert.Equal(0.8m,propagation.Quote!.MaterialConsumptionMultiplier);

        // 繁育专家受控无性繁殖产出 +25%：连续四次基础产出 1 累计为 5。
        var clonalState=HostGameplayRemainderState.Empty;
        var clonal=new List<int>();
        for(int i=0;i<4;i++)
        {
            var context=new HostGameplayPolicyContext(42,"save",HostGameplayOperationKind.ClonalProduction,1,
                "StardewGenetics.Base.species.crop.parsnip","mat-1","(O)101","(BC)25",5+i,1200,"spring",
                null,1,1,"(O)102");
            var step=engine.Evaluate(context,0,false,clonalState);
            Assert.True(step.Success,step.ErrorCode);
            clonal.Add(step.OutputQuantity!.Value);
            clonalState=step.NextRemainders!;
        }
        Assert.Equal(new[]{1,1,1,2},clonal);
        Assert.Equal(5,clonal.Sum());
        Assert.Empty(clonalState.Entries);
    }

    [Fact]
    public void ConfiguredBaseFeesRemainFreeCapableAndConfigChangeAltersBaseRules()
    {
        var free=new BreedingContentPack{NurseryFee=0,HybridizationFee=0};
        var (freeEngine,_)=Build(breeding:free);
        var nursery=freeEngine.Evaluate(Context(HostGameplayOperationKind.Nursery,3),0,false,
            HostGameplayRemainderState.Empty);
        Assert.True(nursery.Success);
        Assert.Equal(0,nursery.GoldCost);
        var hybridization=freeEngine.Evaluate(Context(HostGameplayOperationKind.ArtificialHybridization,3),0,
            false,HostGameplayRemainderState.Empty);
        Assert.True(hybridization.Success);
        Assert.Equal(0,hybridization.GoldCost);

        var changed=new BreedingContentPack{NurseryFee=33,HybridizationFee=7};
        var rules=GameplayProfessionPolicies.BuildBaseRules(changed);
        Assert.Equal(33,rules.Single(rule=>rule.Id==GameplayProfessionPolicies.NurseryGoldFeeRuleId).BaseValue);
        Assert.Equal(7,rules.Single(rule=>rule.Id==GameplayProfessionPolicies.HybridizationGoldFeeRuleId).BaseValue);
        var invalid=new BreedingContentPack{HybridizationFee=-1};
        Assert.False(invalid.Valid());
        var negative=GameplayProfessionPolicies.BuildBaseRules(invalid);
        Assert.Equal(10,negative.Single(rule=>rule.Id==GameplayProfessionPolicies.HybridizationGoldFeeRuleId).BaseValue);
    }

    [Fact]
    public void BaseBilingualKeysViewAndWiringReflectActiveProfessionStateAndUnblockedOverview()
    {
        foreach(var fileName in new[]{"default.json","zh.json"})
        {
            using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(
                B2TestSupport.BaseDirectory(),"i18n",fileName)));
            var keys=document.RootElement.EnumerateObject().ToDictionary(property=>property.Name,
                property=>property.Value.GetString()??string.Empty,StringComparer.Ordinal);
            foreach(var key in new[]
                    {
                        "workbench.batch.cost","workbench.details.gold","workbench.details.consumption",
                        "workbench.details.output","workbench.policy.details.show","workbench.policy.details.hide",
                        "workbench.policy.none","workbench.policy.active","workbench.policy.inactive",
                        "workbench.policy.neutral","workbench.policy.badge.active","workbench.policy.badge.inactive",
                        "workbench.error.policy_blocked","workbench.error.preview_changed",
                        "workbench.error.fee_mismatch","workbench.error.base_conflict",
                        "workbench.error.base_missing","workbench.error.policy_invalid",
                        "workbench.error.remainder_capacity","workbench.error.capacity",
                        "workbench.error.insufficient_resources","workbench.error.overflow",
                        "workbench.error.too_many_policies","workbench.error.corrupt",
                        "workbench.error.invalid_context",
                        "gameplay.rule.nursery.gold_fee","gameplay.rule.hybridization.gold_fee",
                        "gameplay.policy.breeder.nursery_fee.name",
                        "gameplay.policy.breeder.hybridization_fee.name",
                        "gameplay.policy.propagation_expert.clonal_output.name",
                        "gameplay.policy.propagation_expert.nursery_resource.name",
                        "progression.overview.effect.breeder-active",
                        "progression.overview.effect.breeder-inactive",
                        "progression.overview.effect.propagation-active",
                        "progression.overview.effect.propagation-inactive",
                        "skill.genetics.profession.breeder.description",
                        "skill.genetics.profession.propagation_expert.description"
                    })
            {
                Assert.True(keys.TryGetValue(key,out var value)&&!string.IsNullOrWhiteSpace(value),
                    fileName+":"+key);
                Assert.NotEqual(key,value);
            }
            Assert.DoesNotContain("Planned: lowers nursery",keys["skill.genetics.profession.breeder.description"],
                StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("await",keys["skill.genetics.profession.propagation_expert.description"],
                StringComparison.OrdinalIgnoreCase);
        }
        var english=JsonDocument.Parse(File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"i18n","default.json")))
            .RootElement.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.GetString()??"",StringComparer.Ordinal);
        var chinese=JsonDocument.Parse(File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"i18n","zh.json")))
            .RootElement.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value.GetString()??"",StringComparer.Ordinal);
        Assert.Equal(english.Keys.OrderBy(key=>key,StringComparer.Ordinal),
            chinese.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        foreach(var key in new[]
                {
                    "workbench.batch.cost","workbench.policy.badge.active","workbench.error.preview_changed",
                    "progression.overview.effect.breeder-active",
                    "progression.overview.effect.propagation-active",
                    "skill.genetics.profession.breeder.description",
                    "skill.genetics.profession.propagation_expert.description"
                })
            Assert.NotEqual(english[key],chinese[key]);

        var view=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"assets","views","BreedingWorkbench.sml"));
        Assert.Contains("text={NurseryCostPreview}",view,StringComparison.Ordinal);
        Assert.Contains("text={BatchCostPreview}",view,StringComparison.Ordinal);
        Assert.Contains("text={PolicyDetailsToggleLabel}",view,StringComparison.Ordinal);
        Assert.Contains("click=|^TogglePolicyDetails()|",view,StringComparison.Ordinal);
        Assert.Contains("text={PolicyDetails}",view,StringComparison.Ordinal);
        Assert.Contains("*if={ShowPolicyDetails}",view,StringComparison.Ordinal);

        string root=B2TestSupport.RepoRoot();
        string entry=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","ModEntry.cs"));
        Assert.Contains("IGeneticsHostGameplayPolicies",entry,StringComparison.Ordinal);
        Assert.Contains("RegisterGameplayPolicies",entry,StringComparison.Ordinal);
        Assert.Contains("GameplayProfessionPolicies.Register",entry,StringComparison.Ordinal);
        Assert.Contains("Game1.player.UniqueMultiplayerID==context.PlayerId",entry,StringComparison.Ordinal);
        Assert.DoesNotContain("ResolveNurseryFeePerItem",entry,StringComparison.Ordinal);
        string runtime=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","BreedingRuntime.cs"));
        Assert.Contains("PreviewGameplayOperation",runtime,StringComparison.Ordinal);
        Assert.Contains("policyQuoteProvider:PreviewGameplayOperation",runtime,StringComparison.Ordinal);
        Assert.DoesNotContain("nurseryFeeResolver",runtime,StringComparison.Ordinal);
        string contracts=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","BaseHostApiContract.cs"));
        Assert.Contains("HostApiCapabilities.GameplayPolicies",contracts,StringComparison.Ordinal);
        string overview=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","Gameplay","ProgressionOverview.cs"));
        Assert.DoesNotContain("effect.propagation\"",overview,StringComparison.Ordinal);
        Assert.Contains("effect.propagation-active",overview,StringComparison.Ordinal);
        Assert.Contains("effect.propagation-inactive",overview,StringComparison.Ordinal);
        Assert.Contains("effect.breeder-active",overview,StringComparison.Ordinal);
        Assert.Contains("effect.gene-engineer",overview,StringComparison.Ordinal);
        Assert.Contains("effect.geneticist",overview,StringComparison.Ordinal);
    }

    [Fact]
    public void SilentSettlementRemainsDisabledAndUnimplementedProfessionsStayDeferred()
    {
        var progression=ProgressionConfig.Default();
        Assert.False(progression.RealExperienceSettlementEnabled);
        Assert.False(progression.DailyPracticeSummaryEnabled);
        var effects=GeneticsSkillConfig.Default().Effects;
        Assert.Equal(0.75,effects.TraditionalBreedingCostMultiplier);
        Assert.Equal(1.25,effects.PropagationEfficiencyMultiplier);
        Assert.Equal(0.8,effects.NurseryResourceCostMultiplier);
        Assert.Equal(0.75,effects.GeneEngineeringCostMultiplier);
        Assert.Equal(1.0,effects.GeneticAnalysisEfficiencyMultiplier);
        var snapshot=GeneticsSkillConfig.Default();
        Assert.Contains(snapshot.Professions,item=>item.Key=="gene_engineer"&&item.Level==10&&item.ParentKey=="researcher");
        Assert.Contains(snapshot.Professions,item=>item.Key=="geneticist"&&item.Level==10&&item.ParentKey=="researcher");
        Assert.Contains(snapshot.Professions,item=>item.Key=="propagation_expert"&&item.ParentKey=="breeder");
    }
}
