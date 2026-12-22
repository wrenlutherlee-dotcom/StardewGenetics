using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B63EngineeringBaseTests
{
    private static HostGameplayPolicyContext ExtractionContext(int playerId=42)=>
        new(playerId,"save-b63",HostGameplayOperationKind.Extraction,1,
            BaseOfficialContent.ParsnipSpeciesId,"mat-1","(O)24",null,5,600,"spring",null,1,1,
            BaseOfficialContent.LoadedCarrierQualifiedItemId);

    private static HostGameplayPolicyContext EditContext(int modifications,int playerId=42)=>
        new(playerId,"save-b63",HostGameplayOperationKind.GeneEditing,Math.Max(1,modifications),
            BaseOfficialContent.ParsnipSpeciesId,"mat-2","(O)472",null,5,600,"spring",null,1,1,
            BaseOfficialContent.SeedlingQualifiedItemId("parsnip"))
        {
            EffectiveModificationCount=modifications
        };

    private static HostEngineeringUnlockContext UnlockContext(HostEngineeringOperation operation,
        long playerId=42)=>
        new(playerId,"save-b63",operation,BaseOfficialContent.ParsnipSpeciesId,"mat-1","(O)24",
            BaseOfficialContent.InheritanceCarrierId,null,5,600,"spring");

    private static (HostGameplayPolicyRegistry Registry,HostGameplayPolicyEngine Engine) BuildRegistry(
        BreedingContentPack? breeding=null,GeneticsSkillConfig? skill=null,
        Func<HostGameplayPolicyContext,string,bool>? hasProfession=null,
        Func<HostEngineeringUnlockContext,int?>? skillLevel=null,
        Action<HostGameplayPolicyRegistry>? extra=null,bool includeProvider=true)
    {
        var registry=new HostGameplayPolicyRegistry();
        var scoped=registry.ForOwner(BaseOfficialContent.OwnerId);
        Assert.True(GameplayProfessionPolicies.Register(scoped,breeding??BaseBreedingConfig.Default(),
            skill??GeneticsSkillConfig.Default(),hasProfession??((_,_)=>false),key=>"en:"+key,
            includeProvider?(skillLevel??(_=>10)):null));
        extra?.Invoke(registry);
        var engine=registry.TryFreeze()!;
        return (registry,engine);
    }

    [Fact]
    public void OfficialAssetDeclaresGenericCarrierCapabilitiesAndSupportsExtractionEditingRules()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var carrier=Assert.Single(catalog.InheritanceCarriers);
        Assert.Equal(BaseOfficialContent.InheritanceCarrierId,carrier.Id);
        Assert.Equal(BaseOfficialContent.LoadedCarrierQualifiedItemId,carrier.ResourceId);
        Assert.Equal(BaseOfficialContent.BlankCarrierQualifiedItemId,carrier.BlankResourceId);
        Assert.Equal(BaseOfficialContent.SpeciesSlugs.Length+BaseOfficialContent.WildSpeciesSlugs.Length,
            catalog.InheritanceCapabilities.Count);
        foreach(var slug in BaseOfficialContent.SpeciesSlugs)
        {
            var species=BaseOfficialContent.SpeciesIdFor(slug);
            var capability=Assert.Single(catalog.InheritanceCapabilities,item=>item.SpeciesId==species);
            Assert.Equal(new[]{MaterialRoles.Harvest,MaterialRoles.Seed},
                capability.ExtractionSourceRoles.OrderBy(role=>role,StringComparer.Ordinal).ToArray());
            Assert.Equal(new[]{MaterialRoles.Seed},capability.EditableRoles.ToArray());
        }
        foreach(var slug in BaseOfficialContent.WildSpeciesSlugs)
        {
            var species=BaseOfficialContent.WildSpeciesIdFor(slug);
            var capability=Assert.Single(catalog.InheritanceCapabilities,item=>item.SpeciesId==species);
            Assert.Equal(new[]{MaterialRoles.Item},capability.ExtractionSourceRoles.ToArray());
            Assert.Empty(capability.EditableRoles);
        }
        Assert.Empty(catalog.InheritanceCompatibility);
        Assert.Null(BaseOfficialContent.ValidateCatalog(catalog));

        // 官方资源在 Core 中可实际执行提取（harvest 来源）与编辑（seed 目标）
        var save=core.CreateSave("b63-base-official");
        var time=new GeneticTime("game:b63",10);
        var harvest=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        save.Lifecycle.Track(harvest,"parsnip-harvest",1,time,"seed-harvest");
        var extraction=core.InheritanceEngineering.PlanExtraction(save,
            new InheritanceExtractionRequest("parsnip-harvest",MaterialRoles.Harvest,"GrowthRate",0,
                BaseOfficialContent.InheritanceCarrierId,"carrier-out","trace-out",time));
        Assert.True(extraction.Success,extraction.Error);
        Assert.Equal(BaseOfficialContent.LoadedCarrierQualifiedItemId,extraction.Plan!.CarrierResourceId);
        Assert.Equal(BaseOfficialContent.BlankCarrierQualifiedItemId,extraction.Plan.BlankResourceId);
        var applied=core.InheritanceEngineering.ApplyExtraction(save,extraction.Plan);
        Assert.True(applied.Success,applied.Error);
        Assert.NotNull(save.Lifecycle.FindCarrier(extraction.Plan.NewCarrierMaterialId));
        var seed=B2TestSupport.WithGenes(core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId),
            ("GrowthRate",new[]{"A","a"}));
        var founded=save.Lineage.Found(seed,"node-seed","family-seed");
        save.Lifecycle.Track(founded,"parsnip-seed",1,time,"seed-edit-target");
        var edit=core.InheritanceEngineering.PlanEdit(save,new InheritanceEditRequest("parsnip-seed",
            MaterialRoles.Seed,new[]{new InheritanceReplacementRequest("GrowthRate",0,
                extraction.Plan.NewCarrierMaterialId)},"edited-result","node-edit",null,"trace-edit",
            new GeneticTime("game:b63",11)));
        Assert.True(edit.Success,edit.Error);
        Assert.Single(edit.Plan!.Changes);
        save.Lifecycle.Track(core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId),
            "parsnip-harvest-edit",1,time,"seed-harvest-edit");
        var harvestEdit=core.InheritanceEngineering.PlanEdit(save,new InheritanceEditRequest("parsnip-harvest-edit",
            MaterialRoles.Harvest,new[]{new InheritanceReplacementRequest("GrowthRate",0,
                extraction.Plan.NewCarrierMaterialId)},"edited-forbidden","node-bad",null,"trace-bad",
            new GeneticTime("game:b63",12)));
        Assert.False(harvestEdit.Success);
        Assert.Equal(InheritanceErrorCodes.TargetRoleNotAllowed,harvestEdit.Error);
    }

    [Fact]
    public void DefaultBreedingAssetAndSkillConfigCarryApprovedEngineeringBalanceDefaults()
    {
        string json=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"assets","breeding.json"));
        var config=BaseBreedingConfig.ParseSingle(json);
        Assert.Equal(30,config.ExtractionFee);
        Assert.Equal(50,config.GeneEditingFee);
        Assert.Equal(50,config.GeneEditingModificationSurcharge);
        Assert.Equal(150,config.BlankCarrierPrice);
        Assert.Equal(999,EngineeringContent.BlankCarrierMaximumStack);
        Assert.Equal(5,config.Progression.Technology.GeneEngineeringBasic);
        Assert.Equal(8,config.Progression.Technology.GeneEngineeringAdvanced);
        Assert.True(config.Progression.RealExperienceSettlementEnabled);
        Assert.True(config.Progression.DailyPracticeSummaryEnabled);
        Assert.Equal(new[]{("338",1),("334",1),("771",5)},
            config.BlankCarrierRecipe.Select(item=>(item.ItemId,item.Count)).ToArray());
        Assert.Equal(new[]{("709",20),("335",10),("336",5),("338",10),("787",1)},
            config.GeneWorkbenchRecipe.Select(item=>(item.ItemId,item.Count)).ToArray());
        Assert.Equal(new[]{("388",25),("771",10)},
            config.WorkbenchRecipe.Select(item=>(item.ItemId,item.Count)).ToArray());
        var defaults=new BreedingContentPack();
        Assert.Equal(30,defaults.ExtractionFee);
        Assert.Equal(50,defaults.GeneEditingFee);
        Assert.Equal(50,defaults.GeneEditingModificationSurcharge);
        Assert.Equal(150,defaults.BlankCarrierPrice);
        Assert.Equal(5,defaults.Progression.Technology.GeneEngineeringBasic);
        Assert.Equal(8,defaults.Progression.Technology.GeneEngineeringAdvanced);
        foreach(var invalid in new[]
                {
                    new BreedingContentPack{ExtractionFee=-1},
                    new BreedingContentPack{GeneEditingFee=-1},
                    new BreedingContentPack{GeneEditingModificationSurcharge=0},
                    new BreedingContentPack{GeneEditingModificationSurcharge=1001},
                    new BreedingContentPack{BlankCarrierPrice=-1},
                    new BreedingContentPack{BlankCarrierRecipe=new()},
                    new BreedingContentPack{GeneWorkbenchRecipe=new()}
                })
            Assert.False(invalid.Valid());
        var clone=config.Clone();
        clone.GeneWorkbenchRecipe[0].Count=999;
        Assert.Equal(20,config.GeneWorkbenchRecipe[0].Count);
        var effects=GeneticsSkillConfig.Default().Effects;
        Assert.Equal(0.75,effects.GeneEngineeringCostMultiplier);
        Assert.Equal(0.75,effects.TraditionalBreedingCostMultiplier);
        Assert.Equal(1.25,effects.PropagationEfficiencyMultiplier);
        Assert.Equal(0.8,effects.NurseryResourceCostMultiplier);
        Assert.Equal(1.0,effects.GeneticAnalysisEfficiencyMultiplier);
        var invalidSkill=GeneticsSkillConfig.Default();
        invalidSkill.Effects.GeneEngineeringCostMultiplier=0.1;
        Assert.False(invalidSkill.Valid());
    }

    [Fact]
    public void BaseRegistersDefaultEngineeringRulesProfessionPoliciesAndUnlockRules()
    {
        var active=new HashSet<string>();
        var (registry,engine)=BuildRegistry(hasProfession:(context,key)=>
            context.PlayerId==42&&active.Contains(key));
        var snapshot=registry.Snapshot();
        Assert.Equal(7,snapshot.BaseRules.Count);
        Assert.Equal(6,snapshot.Policies.Count);
        Assert.Equal(2,snapshot.EngineeringUnlocks.Count);
        Assert.Equal(30,snapshot.BaseRules.Single(rule=>
            rule.Id==GameplayProfessionPolicies.EngineeringExtractionGoldFeeRuleId).BaseValue);
        Assert.Equal(50,snapshot.BaseRules.Single(rule=>
            rule.Id==GameplayProfessionPolicies.EngineeringEditGoldFeeRuleId).BaseValue);
        Assert.Equal(50,snapshot.BaseRules.Single(rule=>
            rule.Id==GameplayProfessionPolicies.EngineeringEditSurchargeRuleId).BaseValue);
        Assert.Equal(30,engine.EvaluateEngineeringFee(ExtractionContext()).Quote!.FinalCost);
        Assert.Equal(100,engine.EvaluateEngineeringFee(EditContext(1)).Quote!.FinalCost);
        Assert.Equal(200,engine.EvaluateEngineeringFee(EditContext(3)).Quote!.FinalCost);
        active.Add("gene_engineer");
        var extraction=engine.EvaluateEngineeringFee(ExtractionContext());
        Assert.True(extraction.Success,extraction.ErrorCode);
        Assert.Equal(23,extraction.Quote!.FinalCost);
        Assert.Equal(0,extraction.Quote.ModificationCount);
        Assert.Equal(0,extraction.Quote.ModificationSurchargeTotal);
        Assert.Equal(0.75m,extraction.Quote.Multiplier);
        Assert.Contains(extraction.Quote.Policies,line=>
            line.PolicyId==GameplayProfessionPolicies.GeneEngineerExtractionFeePolicyId&&line.Active&&line.Effective);
        Assert.Equal(75,engine.EvaluateEngineeringFee(EditContext(1)).Quote!.FinalCost);
        var three=engine.EvaluateEngineeringFee(EditContext(3));
        Assert.Equal(150,three.Quote!.FinalCost);
        Assert.Equal(150,three.Quote.ModificationSurchargeTotal);
        // 职业仅作用于费用 GoldFee 策略，不改变消耗/数量（上下文与消耗由 Host 执行）
        Assert.All(three.Quote.Policies,line=>Assert.Equal(HostGameplayPolicyKind.GoldFee,line.Kind));
        // 其他玩家上下文不读取本地职业状态
        Assert.Equal(30,engine.EvaluateEngineeringFee(ExtractionContext(playerId:7)).Quote!.FinalCost);
        // 第三方 GoldFee 策略与职业策略可组合并统一向上取整
        var (_,combined)=BuildRegistry(hasProfession:(_,_)=>true,
            extra:registry=>Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
                registry.ForOwner("Third.Party").RegisterGoldFeePolicy(new HostGameplayPolicyDefinition(
                        "Third.Party.engineering_fee",HostGameplayPolicyKind.GoldFee,
                        new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),"Third party",1),
                    _=>new HostGameplayPolicyAdjustment(0.5m))));
        // 0.75 * 0.5 = 0.375; 30 * 0.375 = 11.25 -> ceil 12
        var third=combined.EvaluateEngineeringFee(ExtractionContext());
        Assert.True(third.Success,third.ErrorCode);
        Assert.Equal(12,third.Quote!.FinalCost);
        Assert.Equal(0.375m,third.Quote.Multiplier);
        // 重复初始化/冻结后注册关闭且不改变快照
        var frozen=registry.ForOwner(BaseOfficialContent.OwnerId);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Closed,frozen.RegisterBaseRule(
            new HostGameplayBaseRuleDefinition(BaseOfficialContent.OwnerId+".rule.extra",
                HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                1,"Extra",1)));
        Assert.False(GameplayProfessionPolicies.Register(frozen,BaseBreedingConfig.Default(),
            GeneticsSkillConfig.Default(),(_,_)=>false));
        Assert.Equal(7,registry.Snapshot().BaseRules.Count);
    }

    [Fact]
    public void ConfiguredFeesAndMultiplierFlowThroughWithoutChangingOtherGameplayFees()
    {
        var breeding=new BreedingContentPack
        {
            NurseryFee=21,HybridizationFee=11,
            ExtractionFee=123,GeneEditingFee=777,GeneEditingModificationSurcharge=55
        };
        Assert.True(breeding.Valid());
        var skill=GeneticsSkillConfig.Default();
        skill.Effects.GeneEngineeringCostMultiplier=0.7501;
        Assert.True(skill.Valid());
        var (registry,engine)=BuildRegistry(breeding,skill,(_,_)=>true);
        var rules=registry.Snapshot().BaseRules;
        Assert.Equal(21,rules.Single(rule=>rule.Id==GameplayProfessionPolicies.NurseryGoldFeeRuleId).BaseValue);
        Assert.Equal(11,rules.Single(rule=>rule.Id==GameplayProfessionPolicies.HybridizationGoldFeeRuleId).BaseValue);
        Assert.Equal(123,rules.Single(rule=>rule.Id==GameplayProfessionPolicies.EngineeringExtractionGoldFeeRuleId).BaseValue);
        Assert.Equal(777,rules.Single(rule=>rule.Id==GameplayProfessionPolicies.EngineeringEditGoldFeeRuleId).BaseValue);
        Assert.Equal(55,rules.Single(rule=>rule.Id==GameplayProfessionPolicies.EngineeringEditSurchargeRuleId).BaseValue);
        // 123*0.7501=92.2623 -> 93; (777+2*55)*0.7501=665.3387 -> 666
        Assert.Equal(93,engine.EvaluateEngineeringFee(ExtractionContext()).Quote!.FinalCost);
        var edit=engine.EvaluateEngineeringFee(EditContext(2));
        Assert.True(edit.Success,edit.ErrorCode);
        Assert.Equal(666,edit.Quote!.FinalCost);
        Assert.Equal(110,edit.Quote.ModificationSurchargeTotal);
        // 其他玩法费用语义不受工程配置影响（使用旧 Evaluate 路径）
        var nursery=new HostGameplayPolicyContext(42,"save-b63",HostGameplayOperationKind.Nursery,3,
            BaseOfficialContent.ParsnipSpeciesId,"mat-1","(O)101",null,5,1200,"spring",null,3,3,"(O)Seedling");
        var nurseryResult=engine.Evaluate(nursery,25,false,HostGameplayRemainderState.Empty);
        Assert.True(nurseryResult.Success,nurseryResult.ErrorCode);
        Assert.Equal(47,nurseryResult.GoldCost); // 21*3*0.75=47.25 -> 47
        // 非法配置回退默认规则；负基础值由 Host 注册拒绝
        var invalid=new BreedingContentPack{ExtractionFee=-5};
        Assert.Equal(30,GameplayProfessionPolicies.BuildBaseRules(invalid)
            .Single(rule=>rule.Id==GameplayProfessionPolicies.EngineeringExtractionGoldFeeRuleId).BaseValue);
        var raw=new HostGameplayPolicyRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate,raw.ForOwner(
            BaseOfficialContent.OwnerId).RegisterBaseRule(new HostGameplayBaseRuleDefinition(
            BaseOfficialContent.OwnerId+".rule.negative",HostGameplayPolicyKind.GoldFee,
            new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),-1,"Negative",1)));
    }

    [Fact]
    public void SkillUnlockThresholdsAreLevel5ExtractionAndLevel8EditingAndFailClosed()
    {
        var (_,engine)=BuildRegistry(skillLevel:context=>10);
        var extraction=UnlockContext(HostEngineeringOperation.Extraction);
        var editing=UnlockContext(HostEngineeringOperation.GeneEditing);
        Assert.True(engine.EvaluateEngineeringUnlocks(extraction,out var failed,out var error));
        Assert.Null(error);
        Assert.Empty(failed);
        Assert.True(engine.EvaluateEngineeringUnlocks(editing,out _,out _));

        var (_,levels)=BuildRegistry(skillLevel:context=>
            context.Operation==HostEngineeringOperation.Extraction?4:7);
        Assert.False(levels.EvaluateEngineeringUnlocks(extraction,out failed,out error));
        Assert.Null(error);
        Assert.Contains(GameplayProfessionPolicies.EngineeringExtractionUnlockId,failed);
        Assert.False(levels.EvaluateEngineeringUnlocks(editing,out failed,out _));
        Assert.Contains(GameplayProfessionPolicies.EngineeringEditUnlockId,failed);

        var (_,atThreshold)=BuildRegistry(skillLevel:context=>
            context.Operation==HostEngineeringOperation.Extraction?5:8);
        Assert.True(atThreshold.EvaluateEngineeringUnlocks(extraction,out _,out _));
        Assert.True(atThreshold.EvaluateEngineeringUnlocks(editing,out _,out _));

        var (_,above)=BuildRegistry(skillLevel:context=>
            context.Operation==HostEngineeringOperation.Extraction?6:10);
        Assert.True(above.EvaluateEngineeringUnlocks(extraction,out _,out _));
        Assert.True(above.EvaluateEngineeringUnlocks(editing,out _,out _));

        // 技能状态不确定（null/异常/越界/缺少提供器）一律不得绕过解锁
        foreach(var provider in new Func<HostEngineeringUnlockContext,int?>?[]
                {
                    _=>null,
                    _=>throw new InvalidOperationException("SpaceCore unavailable"),
                    _=>-1,
                    _=>11,
                    null
                })
        {
            var (_,failClosed)=BuildRegistry(skillLevel:provider,includeProvider:provider!=null);
            Assert.False(failClosed.EvaluateEngineeringUnlocks(extraction,out failed,out error));
            Assert.Null(error);
            Assert.Contains(GameplayProfessionPolicies.EngineeringExtractionUnlockId,failed);
            Assert.False(failClosed.EvaluateEngineeringUnlocks(editing,out failed,out _));
            Assert.Contains(GameplayProfessionPolicies.EngineeringEditUnlockId,failed);
        }
        // 提供器仅在匹配操作/上下文下被调用，且阈值可由合法配置调整
        var calls=new List<HostEngineeringUnlockContext>();
        var (_,custom)=BuildRegistry(new BreedingContentPack
            {
                Progression=new ProgressionConfig
                {
                    Technology=new TechnologyUnlockConfig
                    {
                        BreedingWorkbench=1,ArtificialHybridization=1,GeneBankRecipe=2,VarietyResearch=3,
                        ProfessionTier1=5,GeneEngineeringBasic=6,GeneEngineeringAdvanced=9,ProfessionTier2=10
                    }
                }
            },
            skillLevel:context=>{calls.Add(context);return 8;});
        Assert.True(custom.EvaluateEngineeringUnlocks(extraction,out _,out _));
        Assert.False(custom.EvaluateEngineeringUnlocks(editing,out _,out _));
        Assert.Equal(2,calls.Count);
        Assert.Equal(HostEngineeringOperation.Extraction,calls[0].Operation);
        Assert.Equal(HostEngineeringOperation.GeneEditing,calls[1].Operation);
        // 非法配置回退安全默认 Lv5/Lv8
        Assert.Equal(5,GameplayProfessionPolicies.RequiredEngineeringLevel(
            new BreedingContentPack{ExtractionFee=-1},HostEngineeringOperation.Extraction));
        Assert.Equal(8,GameplayProfessionPolicies.RequiredEngineeringLevel(
            new BreedingContentPack{ExtractionFee=-1},HostEngineeringOperation.GeneEditing));
    }

    [Fact]
    public void UnlockRegistrationFailureDoesNotLeaveUsableFeeRulesAndMissingSkillDoesNotBypass()
    {
        var registry=new HostGameplayPolicyRegistry();
        var scoped=registry.ForOwner(BaseOfficialContent.OwnerId);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterEngineeringUnlock(
            new HostEngineeringUnlockDefinition(GameplayProfessionPolicies.EngineeringEditUnlockId,
                new HostGameplayPolicyScope(HostGameplayOperationKind.GeneEditing),"conflict",1),
            _=>true));
        bool registered=GameplayProfessionPolicies.Register(registry.ForOwner(BaseOfficialContent.OwnerId),
            BaseBreedingConfig.Default(),GeneticsSkillConfig.Default(),(_,_)=>false,key=>key,skillLevelProvider:_=>10);
        Assert.False(registered);
        var snapshot=registry.Snapshot();
        Assert.Empty(snapshot.BaseRules);
        Assert.Empty(snapshot.Policies);
        var engine=registry.TryFreeze()!;
        // 缺少 Base 基础费用规则：Host 报价 BaseMissing，不能绕过解锁直接执行
        Assert.Equal(HostGameplayPolicyErrors.BaseMissing,
            engine.EvaluateEngineeringFee(ExtractionContext()).ErrorCode);
        Assert.Equal(HostGameplayPolicyErrors.BaseMissing,
            engine.EvaluateEngineeringFee(EditContext(1)).ErrorCode);
        // 无技能提供器时注册仍完成但解锁规则 fail-closed
        var (_,noSkill)=BuildRegistry(includeProvider:false);
        Assert.False(noSkill.EvaluateEngineeringUnlocks(UnlockContext(HostEngineeringOperation.Extraction),
            out var failed,out var error));
        Assert.Null(error);
        Assert.Contains(GameplayProfessionPolicies.EngineeringExtractionUnlockId,failed);
        // 无 Base 第三方契约由 Host 既有“无解锁规则默认开放”保持（Host 测试覆盖），
        // Base 自身不注册解锁规则以外的兜底放行。
    }

    [Fact]
    public void EngineeringRecipesContentStringsUnlockAndVisibilityMapping()
    {
        var config=BaseBreedingConfig.Default();
        string blank=EngineeringContent.BuildBlankCarrierRecipe(config,"Blank Carrier",out var blankDiagnostics);
        Assert.Empty(blankDiagnostics);
        Assert.Equal("338 1 334 1 771 5/Field/StardewGenetics.Base_BlankCarrier 1/false/StardewGenetics.Base.genetics 5/Blank Carrier",blank);
        string bench=EngineeringContent.BuildGeneWorkbenchRecipe(config,"Gene Workbench",out var benchDiagnostics);
        Assert.Empty(benchDiagnostics);
        Assert.Equal("709 20 335 10 336 5 338 10 787 1/Home/StardewGenetics.Base_GeneEngineeringWorkbench 1/true/StardewGenetics.Base.genetics 5/Gene Workbench",bench);
        var custom=new BreedingContentPack
        {
            BlankCarrierRecipe=new(){new(){ItemId="338",Count=2}},
            GeneWorkbenchRecipe=new(){new(){ItemId="709",Count=30}}
        };
        Assert.Equal("338 2/Field/StardewGenetics.Base_BlankCarrier 1/false/StardewGenetics.Base.genetics 5/Blank",
            EngineeringContent.BuildBlankCarrierRecipe(custom,"Blank",out _));
        Assert.Equal("709 30/Home/StardewGenetics.Base_GeneEngineeringWorkbench 1/true/StardewGenetics.Base.genetics 5/Bench",
            EngineeringContent.BuildGeneWorkbenchRecipe(custom,"Bench",out _));
        var invalid=new BreedingContentPack{ExtractionFee=-1};
        Assert.NotEmpty(EngineeringContent.BuildBlankCarrierRecipe(invalid,"X",out var invalidDiagnostics));
        Assert.NotEmpty(invalidDiagnostics);
        Assert.NotEmpty(EngineeringContent.BuildBlankCarrierRecipe(null,"X",out var missingDiagnostics));
        Assert.NotEmpty(missingDiagnostics);
        Assert.Equal(5,EngineeringContent.RequiredRecipeUnlockLevel(config));
        Assert.Equal(6,EngineeringContent.RequiredRecipeUnlockLevel(new BreedingContentPack
        {
            Progression=new ProgressionConfig
            {
                Technology=new TechnologyUnlockConfig
                {
                    BreedingWorkbench=1,ArtificialHybridization=1,GeneBankRecipe=2,VarietyResearch=3,
                    ProfessionTier1=5,GeneEngineeringBasic=6,GeneEngineeringAdvanced=8,ProfessionTier2=10
                }
            }
        }));
        Assert.False(EngineeringContent.IsRecipeUnlocked(null,5));
        Assert.False(EngineeringContent.IsRecipeUnlocked(4,5));
        Assert.True(EngineeringContent.IsRecipeUnlocked(5,5));
        Assert.True(EngineeringContent.IsRecipeUnlocked(10,5));
        Assert.False(EngineeringContent.IsRecipeUnlocked(11,5));
        Assert.False(EngineeringContent.IsRecipeUnlocked(-1,5));
        Assert.Equal(HostEngineeringInfoVisibility.Full,
            EngineeringContent.HostVisibilityFor(ResearchDifficulty.Casual));
        Assert.Equal(HostEngineeringInfoVisibility.NoChromosomeStructure,
            EngineeringContent.HostVisibilityFor(ResearchDifficulty.Normal));
        Assert.Equal(HostEngineeringInfoVisibility.NoAlleleDetails,
            EngineeringContent.HostVisibilityFor(ResearchDifficulty.Hard));
        Assert.Equal(HostEngineeringInfoVisibility.SpeciesOnly,
            EngineeringContent.HostVisibilityFor(ResearchDifficulty.Hardcore));
    }

    [Fact]
    public void BaseContentAssetsWiringLocalizationAndMissingCatalogDiagnostics()
    {
        string baseDir=B2TestSupport.BaseDirectory();
        foreach(var (name,width,height) in new[]
                {
                    ("carriers.png",32,16),("gene_engineering_workbench.png",16,32)
                })
        {
            string path=Path.Combine(baseDir,"assets","sprites",name);
            Assert.True(File.Exists(path),name);
            var bytes=File.ReadAllBytes(path);
            Assert.Equal(new byte[]{0x89,0x50,0x4E,0x47},bytes.Take(4).ToArray());
            int w=(bytes[16]<<24)|(bytes[17]<<16)|(bytes[18]<<8)|bytes[19];
            int h=(bytes[20]<<24)|(bytes[21]<<16)|(bytes[22]<<8)|bytes[23];
            Assert.Equal(width,w);
            Assert.Equal(height,h);
        }
        string project=File.ReadAllText(Path.Combine(baseDir,"StardewGenetics.Base.csproj"));
        string script=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),"scripts","package-dev.ps1"));
        foreach(var asset in new[]{"assets/sprites/carriers.png","assets/sprites/gene_engineering_workbench.png"})
        {
            Assert.Contains(asset,project,StringComparison.Ordinal);
            Assert.Contains(asset,script,StringComparison.Ordinal);
        }
        var content=File.ReadAllText(Path.Combine(baseDir,"Gameplay","WorkbenchContent.cs"));
        foreach(var expected in new[]
                {
                    "BaseOfficialContent.BlankCarrierItemId","BaseOfficialContent.LoadedCarrierItemId",
                    "EngineeringContent.BlankCarrierDescriptionKey","EngineeringContent.LoadedCarrierDescriptionKey",
                    "BaseOfficialContent.GeneWorkbenchId","EngineeringContent.GeneWorkbenchNameKey",
                    "EngineeringContent.BuildBlankCarrierRecipe","EngineeringContent.BuildGeneWorkbenchRecipe",
                    "EnsureGeneEngineeringRecipesUnlocked","TryGetTargetGeneWorkbench",
                    "BaseOfficialContent.CarrierTextureAsset","BaseOfficialContent.GeneWorkbenchTextureAsset",
                    "config.BlankCarrierPrice"
                })
            Assert.Contains(expected,content,StringComparison.Ordinal);
        Assert.DoesNotContain("Data/Shops",content,StringComparison.Ordinal);
        var entry=File.ReadAllText(Path.Combine(baseDir,"ModEntry.cs"));
        foreach(var expected in new[]
                {
                    "skillRegistrar.Registered","skillRegistrar.ReadProgress()?.Level",
                    "context.PlayerId!=Game1.player.UniqueMultiplayerID",
                    "EnsureGeneEngineeringRecipesUnlocked",
                    "EngineeringContent.GeneWorkbenchPendingNoticeKey"
                })
            Assert.Contains(expected,entry,StringComparison.Ordinal);
        Assert.DoesNotContain("AddCustomSkillExperience",entry,StringComparison.Ordinal);
        Assert.DoesNotContain("RealRemoteWritesEnabled=true",entry,StringComparison.Ordinal);
        var contract=File.ReadAllText(Path.Combine(baseDir,"BaseHostApiContract.cs"));
        Assert.Contains("HostApiCapabilities.Engineering",contract,StringComparison.Ordinal);

        var english=B2TestSupport.FileTranslator("default.json");
        var chinese=B2TestSupport.FileTranslator("zh.json");
        foreach(var key in new[]
                {
                    EngineeringContent.BlankCarrierNameKey,EngineeringContent.BlankCarrierDescriptionKey,
                    EngineeringContent.LoadedCarrierNameKey,EngineeringContent.LoadedCarrierDescriptionKey,
                    EngineeringContent.GeneWorkbenchNameKey,EngineeringContent.GeneWorkbenchDescriptionKey,
                    EngineeringContent.GeneWorkbenchPendingNoticeKey,EngineeringContent.BlankCarrierRecipeTitleKey,
                    GameplayProfessionPolicies.RuleEngineeringExtractionGoldNameKey,
                    GameplayProfessionPolicies.RuleEngineeringEditGoldNameKey,
                    GameplayProfessionPolicies.RuleEngineeringEditSurchargeNameKey,
                    GameplayProfessionPolicies.RuleEngineeringExtractionUnlockNameKey,
                    GameplayProfessionPolicies.RuleEngineeringEditUnlockNameKey,
                    GameplayProfessionPolicies.GeneEngineerExtractionFeeNameKey,
                    GameplayProfessionPolicies.GeneEngineerExtractionFeeDescriptionKey,
                    GameplayProfessionPolicies.GeneEngineerEditFeeNameKey,
                    GameplayProfessionPolicies.GeneEngineerEditFeeDescriptionKey,
                    "progression.overview.effect.gene-engineer"
                })
        {
            Assert.False(string.IsNullOrWhiteSpace(english(key)),key);
            Assert.False(string.IsNullOrWhiteSpace(chinese(key)),key);
            Assert.NotEqual(key,english(key));
            Assert.NotEqual(key,chinese(key));
            Assert.NotEqual(english(key),chinese(key));
        }
        string carrierDescription=english("item.blank_carrier.description")!;
        Assert.Contains("refined quartz",carrierDescription,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("copper",carrierDescription,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("fiber",carrierDescription,StringComparison.OrdinalIgnoreCase);

        var empty=new GeneticsCore();
        empty.FreezeRules();
        var message=BaseOfficialContent.ValidateCatalog(empty.Query.GetCatalog());
        Assert.NotNull(message);
        Assert.Contains("inheritance carrier",message,StringComparison.Ordinal);
        Assert.Contains("inheritance capability",message,StringComparison.Ordinal);
    }
}
