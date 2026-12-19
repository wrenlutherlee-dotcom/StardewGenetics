using StardewGenetics.Core.Api;

namespace StardewGenetics.Base.Tests;

public sealed class B73R1ConvergenceTests
{
    private const string Keg=ProcessingVanillaIds.KegMachineId;
    private const string Jar=ProcessingVanillaIds.PreservesJarMachineId;
    private const string Dehydrator=ProcessingVanillaIds.DehydratorMachineId;

    private static EvaluationRuleSet ValidateSet(IReadOnlyDictionary<string,EvaluationContentPack> packs,
        IReadOnlyCollection<string>? known=null)
    {
        var validation=EvaluationContentValidator.Validate(packs,known??B73TestSupport.KnownOfficial());
        if(validation.Diagnostics.Count>0)
            throw new InvalidOperationException("Invalid content: "+string.Join("; ",validation.Diagnostics));
        if(!validation.RuleSet.IsTrusted)
            throw new InvalidOperationException("Rule set is not trusted.");
        return validation.RuleSet;
    }

    private static EvaluationRuleSet OfficialWith(params (string Owner,EvaluationContentPack Pack)[] extras)
    {
        var dict=new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack()
        };
        foreach(var (owner,pack) in extras)dict[owner]=pack;
        return ValidateSet(dict);
    }

    private static EvaluationEconomicEffectsConfig Caps(decimal growth=0.30m,decimal harvest=0.50m,
        decimal rawSale=0.50m,decimal processingTime=0.30m,decimal processingOutput=0.25m,
        decimal processedSale=0.50m,decimal health=0.50m,decimal stamina=0.50m,bool crossDay=false)=>
        new()
        {
            GrowthTimeReductionCap=growth,HarvestQuantityBonusCap=harvest,RawSalePriceBonusCap=rawSale,
            ProcessingTimeReductionCap=processingTime,ProcessingOutputBonusCap=processingOutput,
            ProcessedSalePriceBonusCap=processedSale,HealthRecoveryBonusCap=health,
            StaminaRecoveryBonusCap=stamina,ApplyProcessingTimeReductionToCrossDayMachines=crossDay
        };

    private static ProcessingRuleConfig BonusRule(string owner,string ruleId,string machine="(BC)Custom",
        string productKind="product",string[]? species=null,EvaluationRuleLayer layer=EvaluationRuleLayer.SpeciesOrMachine,
        bool includeRecovery=true,decimal saleFactor=1m,decimal timeFactor=0.6m,decimal outputFactor=0.5m,
        decimal maxBonus=1m,string revision="1.0.0",decimal recoveryFactor=1m)
    {
        var outputs=new List<ProcessingOutputConfig>
        {
            B73TestSupport.DirectOutput(B73TestSupport.ProcessingBonus,min:0m,max:maxBonus,
                missing:EvaluationMissingPolicy.Optional,acceptedMin:0m,acceptedMax:maxBonus)
        };
        var economic=new List<ProcessingProductEconomicEffectConfig>
        {
            new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                SourceEffectId=B73TestSupport.ProcessingBonus,Factor=saleFactor,Offset=0m}
        };
        var machineEffects=new ProcessingMachineEffectsConfig
        {
            ProcessingTimeReduction=new()
            {
                SourceEffectId=B73TestSupport.ProcessingBonus,Factor=timeFactor,Offset=0m
            },
            ProcessingOutputBonus=new()
            {
                SourceEffectId=B73TestSupport.ProcessingBonus,Factor=outputFactor,Offset=0m
            }
        };
        if(includeRecovery)
        {
            outputs.Add(B73TestSupport.DirectOutput(B73TestSupport.Nutrition,min:0.8m,max:1.5m,
                missing:EvaluationMissingPolicy.Optional,acceptedMin:0.8m,acceptedMax:1.5m));
            outputs.Add(B73TestSupport.DirectOutput(B73TestSupport.Healing,min:0.8m,max:1.5m,
                missing:EvaluationMissingPolicy.Optional,acceptedMin:0.8m,acceptedMax:1.5m));
            economic.Add(new()
            {
                EffectId=ProcessingEconomicEffectIds.HealthRecoveryBonus,
                SourceEffectId=B73TestSupport.Healing,Factor=recoveryFactor,Offset=-recoveryFactor
            });
            economic.Add(new()
            {
                EffectId=ProcessingEconomicEffectIds.StaminaRecoveryBonus,
                SourceEffectId=B73TestSupport.Nutrition,Factor=recoveryFactor,Offset=-recoveryFactor
            });
        }
        return B73TestSupport.Rule(owner+".processing.rule."+ruleId,layer,machines:new[]{machine},
            species:species,productKinds:new[]{productKind},outputs:outputs.ToArray(),
            economicEffects:economic,machineEffects:machineEffects,revision:revision,owner:owner);
    }

    private static ProcessingRuleConfig SweetnessRule(string owner,string ruleId,EvaluationRuleLayer layer,
        string[]? machines=null,string[]? species=null,string[]? productKinds=null,decimal factor=1m)=>new()
        {
            RuleId=owner+".processing.rule."+ruleId,
            RuleRevision="1.0.0",
            Layer=layer,
            MachineIds=machines?.ToList()??new List<string>(),
            SpeciesIds=species?.ToList()??new List<string>(),
            ProductKinds=productKinds?.ToList()??new List<string>(),
            Outputs=new List<ProcessingOutputConfig>
            {
                B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,factor,0m,1m,
                    acceptedMin:0m,acceptedMax:1m)
            }
        };

    private static decimal Value(ProcessedProductData product,string effectId)=>
        product.ProcessedPhenotype.Single(item=>item.EffectId==effectId).Entry.NumericValue!.Value;

    private static decimal Economic(ProcessedProductData product,string effectId)=>
        product.EconomicEffects.Single(item=>item.EffectId==effectId).Value;

    private static ProcessingInputSnapshot Premium(int quantity,decimal processingBonus=0.5m,
        decimal nutrition=1.5m,decimal healing=1.5m,string itemId="(O)398",string species=B73TestSupport.GrapeSpecies)=>
        B73TestSupport.Genetic(itemId,species,quantity,
            (B73TestSupport.Sweetness,0.8m),(B73TestSupport.Acidity,0.4m),(B73TestSupport.Aroma,0.5m),
            (B73TestSupport.Spiciness,0.2m),(B73TestSupport.ProcessingBonus,processingBonus),
            (B73TestSupport.Nutrition,nutrition),(B73TestSupport.Healing,healing));

    // ---------- R1-A: mixed raw material economic contribution ----------

    [Fact]
    public void MixedOneGeneticAndFourOrdinaryScaleAllEconomicAndMachineEffectsByContribution()
    {
        var rules=B73TestSupport.OfficialRuleSet();
        var plan=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            Premium(1),
            ProcessingInputSnapshot.NonGenetic("(O)24",4)
        });
        Assert.Equal(ProcessingPlanStatus.Computed,plan.Status);
        var product=Assert.IsType<ProcessedProductData>(plan.Product);
        // 客观感官/营养表型保持已批准缺失语义：只由具有性状的遗传材料聚合，不被普通材料稀释。
        Assert.Equal(0.6m,Value(product,B73TestSupport.Sweetness));
        Assert.Equal(0.46m,Value(product,B73TestSupport.Acidity));
        Assert.Equal(0.625m,Value(product,B73TestSupport.Aroma));
        Assert.Equal(0.16m,Value(product,B73TestSupport.Spiciness));
        Assert.Equal(0.5m,Value(product,B73TestSupport.ProcessingBonus));
        Assert.Equal(1.5m,Value(product,B73TestSupport.Nutrition));
        Assert.Equal(1.5m,Value(product,B73TestSupport.Healing));
        // 经济与机器一次性效果按实际投入总量 5 归一化：贡献数量 1/5 = 20%。
        Assert.Equal(0.1m,Economic(product,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.1m,Economic(product,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.1m,Economic(product,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.06m,plan.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.05m,plan.MachineEffects.ProcessingOutputBonus);
    }

    [Fact]
    public void MixedFourGeneticAndOneOrdinaryScaleByFourFifthsAndAllGeneticStaysUnchanged()
    {
        var rules=B73TestSupport.OfficialRuleSet();
        var plan=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            Premium(4),
            ProcessingInputSnapshot.NonGenetic("(O)24",1)
        });
        var product=plan.Product!;
        Assert.Equal(0.5m,Value(product,B73TestSupport.ProcessingBonus));
        Assert.Equal(0.4m,Economic(product,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.4m,Economic(product,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.4m,Economic(product,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.24m,plan.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.2m,plan.MachineEffects.ProcessingOutputBonus);
        // 全部等价遗传材料贡献覆盖 5/5 = 100%，既有计算结果保持不变（含上限夹取）。
        var allGenetic=B73TestSupport.Plan(rules,Keg,"wine",new[]{Premium(5)});
        var allProduct=allGenetic.Product!;
        Assert.Equal(0.5m,Value(allProduct,B73TestSupport.ProcessingBonus));
        Assert.Equal(0.5m,Economic(allProduct,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.5m,Economic(allProduct,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.5m,Economic(allProduct,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.3m,allGenetic.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.25m,allGenetic.MachineEffects.ProcessingOutputBonus);
        // 全普通材料继续返回原版 NotApplicable 路径。
        var ordinary=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            ProcessingInputSnapshot.NonGenetic("(O)24",5)
        });
        Assert.Equal(ProcessingPlanStatus.NotApplicable,ordinary.Status);
        Assert.Null(ordinary.Product);
        Assert.Null(ordinary.MachineEffects);
    }

    [Fact]
    public void DifferentGeneticQuantitiesAndMissingEconomicTraitsAreQuantityWeighted()
    {
        var rules=B73TestSupport.OfficialRuleSet();
        // A 2 个具有经济相关性状，B 3 个缺失经济相关性状（仅有甜度）：经济贡献仅来自 A 的 2/5。
        var mixed=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            Premium(2,processingBonus:0.4m,nutrition:1.4m,healing:1.4m),
            B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,3,
                (B73TestSupport.Sweetness,0.4m))
        });
        Assert.Equal(ProcessingPlanStatus.Computed,mixed.Status);
        var mixedProduct=mixed.Product!;
        // 甜度表型由两种遗传材料按数量共同贡献：(2*0.8 + 3*0.4)/5 * 0.75 = 0.42；经济相关表型只来自 A。
        Assert.Equal(0.42m,Value(mixedProduct,B73TestSupport.Sweetness));
        Assert.Equal(0.4m,Value(mixedProduct,B73TestSupport.ProcessingBonus));
        Assert.Equal(1.4m,Value(mixedProduct,B73TestSupport.Nutrition));
        Assert.Equal(1.4m,Value(mixedProduct,B73TestSupport.Healing));
        Assert.Equal(0.16m,Economic(mixedProduct,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.16m,Economic(mixedProduct,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.16m,Economic(mixedProduct,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.096m,mixed.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.08m,mixed.MachineEffects.ProcessingOutputBonus);
        // 两种不同数量、不同经济效果的遗传材料全部具有性状：表型按数量加权，覆盖 5/5 = 100%。
        var both=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            Premium(2,processingBonus:0.4m,nutrition:1.4m,healing:1.4m),
            Premium(3,processingBonus:0.2m,nutrition:1.2m,healing:1.2m,itemId:"(O)400",
                species:B73TestSupport.StrawberrySpecies)
        });
        var bothProduct=both.Product!;
        Assert.Equal(0.28m,Value(bothProduct,B73TestSupport.ProcessingBonus));
        Assert.Equal(1.28m,Value(bothProduct,B73TestSupport.Nutrition));
        Assert.Equal(1.28m,Value(bothProduct,B73TestSupport.Healing));
        Assert.Equal(0.28m,Economic(bothProduct,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.28m,Economic(bothProduct,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.28m,Economic(bothProduct,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.168m,both.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.14m,both.MachineEffects.ProcessingOutputBonus);
    }

    [Fact]
    public void NeutralMultipliersMissingTraitsAndBlockedOptionalInputsAreSafe()
    {
        var rules=B73TestSupport.OfficialRuleSet();
        // 中性倍率 1.0 与 processing_bonus 0 显式存在：不产生正/负经济或机器效果。
        var neutral=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            Premium(2,processingBonus:0m,nutrition:1m,healing:1m),
            ProcessingInputSnapshot.NonGenetic("(O)24",3)
        });
        var neutralProduct=neutral.Product!;
        Assert.Equal(0m,Value(neutralProduct,B73TestSupport.ProcessingBonus));
        Assert.Equal(1m,Value(neutralProduct,B73TestSupport.Nutrition));
        Assert.Equal(1m,Value(neutralProduct,B73TestSupport.Healing));
        Assert.Empty(neutralProduct.EconomicEffects);
        Assert.Equal(0m,neutral.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0m,neutral.MachineEffects.ProcessingOutputBonus);
        // 低于中性倍率（0.8）不产生负加成（不强制负面），不把缺失倍率当作 0。
        var belowNeutral=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            Premium(1,processingBonus:0.2m,nutrition:0.8m,healing:0.8m),
            ProcessingInputSnapshot.NonGenetic("(O)24",4)
        });
        var belowProduct=belowNeutral.Product!;
        Assert.Equal(0.04m,Economic(belowProduct,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.DoesNotContain(belowProduct.EconomicEffects,
            effect=>effect.EffectId==ProcessingEconomicEffectIds.HealthRecoveryBonus);
        Assert.DoesNotContain(belowProduct.EconomicEffects,
            effect=>effect.EffectId==ProcessingEconomicEffectIds.StaminaRecoveryBonus);
        Assert.Equal(0.024m,belowNeutral.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.02m,belowNeutral.MachineEffects.ProcessingOutputBonus);
        // 可选 Blocked 性状被省略且不贡献数量/加成；不是 Untrusted 快照绕过。
        var blockedRuleSet=B73TestSupport.BuildRuleSet(new[]
        {
            BonusRule(B73TestSupport.Owner,"r1a_blocked",Keg,"wine")
        });
        var blocked= B73TestSupport.GeneticEntries("(O)400",B73TestSupport.StrawberrySpecies,4,
            new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal)
            {
                [B73TestSupport.ProcessingBonus]=PhenotypeEntry.Blocked()
            });
        var blockedPlan=B73TestSupport.Plan(blockedRuleSet,Keg,"wine",new[]
        {
            Premium(1),
            blocked
        });
        Assert.Equal(ProcessingPlanStatus.Computed,blockedPlan.Status);
        var blockedProduct=blockedPlan.Product!;
        Assert.Equal(0.5m,Value(blockedProduct,B73TestSupport.ProcessingBonus));
        Assert.Equal(0.1m,Economic(blockedProduct,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.06m,blockedPlan.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.05m,blockedPlan.MachineEffects.ProcessingOutputBonus);
        // 快照级 Untrusted/Blocked 与非法输入在混合场景仍拒绝整计划，不产生任何加成。
        foreach(var trust in new[]{ProcessingInputTrust.Blocked,ProcessingInputTrust.Untrusted})
        {
            var untrusted=ProcessingInputSnapshot.UntrustedGenetic("(O)400",B73TestSupport.StrawberrySpecies,4,
                trust,new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal)
                {
                    [B73TestSupport.ProcessingBonus]=PhenotypeEntry.Numeric(0.5m)
                });
            var rejected=B73TestSupport.Plan(rules,Keg,"wine",new[]{Premium(1),untrusted});
            Assert.Equal(ProcessingPlanStatus.Untrusted,rejected.Status);
            Assert.Null(rejected.Product);
            Assert.Null(rejected.MachineEffects);
        }
        var illegalQuantity=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            Premium(1),
            B73TestSupport.Genetic("(O)24",null,0,(B73TestSupport.Sweetness,0.4m))
        });
        Assert.Equal(ProcessingPlanStatus.Invalid,illegalQuantity.Status);
        Assert.Null(illegalQuantity.Product);
        var illegalValue=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            Premium(1),
            B73TestSupport.Genetic("(O)24",null,4,
                (B73TestSupport.Sweetness,ProcessingContract.MaxAbsoluteNumericValue+1m))
        });
        Assert.Equal(ProcessingPlanStatus.Invalid,illegalValue.Status);
        Assert.Null(illegalValue.Product);
    }

    [Fact]
    public void SensoryPhenotypeMissingSemanticsRemainUnchangedWhileEconomicsAreNormalized()
    {
        var rule=B73TestSupport.Rule("StardewGenetics.Base.processing.rule.r1a_sensory",
            EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
            outputs:new[]
            {
                B73TestSupport.DirectOutput(B73TestSupport.Sweetness,min:0m,max:1m,
                    acceptedMin:0m,acceptedMax:1m),
                B73TestSupport.DirectOutput(B73TestSupport.Aroma,min:0m,max:1m,
                    acceptedMin:0m,acceptedMax:1m),
                B73TestSupport.DirectOutput(B73TestSupport.ProcessingBonus,min:0m,max:1m,
                    acceptedMin:0m,acceptedMax:1m)
            },economicEffects:new()
            {
                new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                    SourceEffectId=B73TestSupport.ProcessingBonus,Factor=1m,Offset=0m}
            });
        var rules=B73TestSupport.BuildRuleSet(new[]{rule});
        var plan=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0.4m),(B73TestSupport.ProcessingBonus,0.5m)),
            ProcessingInputSnapshot.NonGenetic("(O)24",4)
        });
        Assert.Equal(ProcessingPlanStatus.PartiallyComputed,plan.Status);
        var product=plan.Product!;
        // 可选缺失不视为 0：甜度仍为 0.4（若把普通材料当 0 加权会变成 0.08）；缺失香气不出现。
        Assert.Equal(0.4m,Value(product,B73TestSupport.Sweetness));
        Assert.DoesNotContain(product.ProcessedPhenotype,item=>item.EffectId==B73TestSupport.Aroma);
        Assert.Equal(0.5m,Value(product,B73TestSupport.ProcessingBonus));
        Assert.Equal(0.1m,Economic(product,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        // 必需缺失仍然不可计算。
        var requiredRule=B73TestSupport.Rule("StardewGenetics.Base.processing.rule.r1a_req",
            EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
            outputs:new[]
            {
                B73TestSupport.DirectOutput(B73TestSupport.Aroma,min:0m,max:1m,
                    missing:EvaluationMissingPolicy.Required,acceptedMin:0m,acceptedMax:1m)
            });
        var requiredSet=B73TestSupport.BuildRuleSet(new[]{requiredRule});
        var notComputable=B73TestSupport.Plan(requiredSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0.4m)),
            ProcessingInputSnapshot.NonGenetic("(O)24",4)
        });
        Assert.Equal(ProcessingPlanStatus.NotComputable,notComputable.Status);
        Assert.Null(notComputable.Product);
    }

    [Fact]
    public void WeightedCombineEconomicContributionCountsEachInputQuantityOnceAndIsOrderIndependent()
    {
        var rule=B73TestSupport.Rule("StardewGenetics.Base.processing.rule.r1a_combine",
            EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
            outputs:new[]
            {
                B73TestSupport.CombineOutput(B73TestSupport.Yield,0m,1m,
                    (B73TestSupport.Sweetness,1m,EvaluationMissingPolicy.Optional),
                    (B73TestSupport.Acidity,1m,EvaluationMissingPolicy.Optional))
            },economicEffects:new()
            {
                new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                    SourceEffectId=B73TestSupport.Yield,Factor=1m,Offset=0m}
            },machineEffects:new()
            {
                ProcessingTimeReduction=new()
                {
                    SourceEffectId=B73TestSupport.Yield,Factor=1m,Offset=0m
                }
            });
        var rules=B73TestSupport.BuildRuleSet(new[]{rule});
        // 同一遗传材料单位同时提供两个性状：只计一次投入数量 1/5。
        var singleUnit=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0.5m),(B73TestSupport.Acidity,0.5m)),
            ProcessingInputSnapshot.NonGenetic("(O)24",4)
        });
        Assert.Equal(0.5m,Value(singleUnit.Product!,B73TestSupport.Yield));
        Assert.Equal(0.1m,Economic(singleUnit.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.1m,singleUnit.MachineEffects!.ProcessingTimeReduction);
        // 两个遗传材料分别提供一个性状、其余 3 个普通：并集贡献数量 2/5（每个单位只计一次）。
        var first=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
            (B73TestSupport.Sweetness,0.5m));
        var second=B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,
            (B73TestSupport.Acidity,0.5m));
        var ordinaryA=ProcessingInputSnapshot.NonGenetic("(O)24",1);
        var ordinaryB=ProcessingInputSnapshot.NonGenetic("(O)24",2);
        var combined=B73TestSupport.Plan(rules,Keg,"wine",new[]{first,second,ordinaryA,ordinaryB});
        var reordered=B73TestSupport.Plan(rules,Keg,"wine",new[]{ordinaryB,second,ordinaryA,first});
        Assert.Equal(0.5m,Value(combined.Product!,B73TestSupport.Yield));
        Assert.Equal(0.2m,Economic(combined.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.2m,combined.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(combined.Product!.IntegrityFingerprint,reordered.Product!.IntegrityFingerprint);
        Assert.Equal(B73TestSupport.Encode(combined.Product),B73TestSupport.Encode(reordered.Product!));
        Assert.Equal(combined.MachineEffects.ProcessingTimeReduction,reordered.MachineEffects!.ProcessingTimeReduction);
    }

    [Fact]
    public void InputSplittingAndOrderDoNotChangeEconomicContributionsOrFingerprints()
    {
        var rules=B73TestSupport.OfficialRuleSet();
        var single=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            Premium(2),
            ProcessingInputSnapshot.NonGenetic("(O)24",3)
        });
        var split=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            ProcessingInputSnapshot.NonGenetic("(O)24",1),
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0.8m),(B73TestSupport.Acidity,0.4m),(B73TestSupport.Aroma,0.5m),
                (B73TestSupport.Spiciness,0.2m),(B73TestSupport.ProcessingBonus,0.5m),
                (B73TestSupport.Nutrition,1.5m),(B73TestSupport.Healing,1.5m)),
            ProcessingInputSnapshot.NonGenetic("(O)24",2),
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0.8m),(B73TestSupport.Acidity,0.4m),(B73TestSupport.Aroma,0.5m),
                (B73TestSupport.Spiciness,0.2m),(B73TestSupport.ProcessingBonus,0.5m),
                (B73TestSupport.Nutrition,1.5m),(B73TestSupport.Healing,1.5m))
        });
        var product=single.Product!;
        Assert.Equal(0.2m,Economic(product,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.2m,Economic(product,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.2m,Economic(product,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.12m,single.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.1m,single.MachineEffects.ProcessingOutputBonus);
        Assert.Equal(single.Product!.IntegrityFingerprint,split.Product!.IntegrityFingerprint);
        Assert.Equal(B73TestSupport.Encode(single.Product),B73TestSupport.Encode(split.Product!));
        Assert.Equal(single.MachineEffects.ProcessingTimeReduction,split.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(single.MachineEffects.ProcessingOutputBonus,split.MachineEffects.ProcessingOutputBonus);
        // 全部等价遗传材料拆分与顺序变化同样保持既有结果。
        var whole=B73TestSupport.Plan(rules,Keg,"wine",new[]{Premium(5)});
        var pieces=B73TestSupport.Plan(rules,Keg,"wine",Enumerable.Range(0,5)
            .Select(_=>Premium(1)).Reverse().ToArray());
        Assert.Equal(whole.Product!.IntegrityFingerprint,pieces.Product!.IntegrityFingerprint);
        Assert.Equal(0.5m,Economic(whole.Product,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.5m,Economic(pieces.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
    }

    // ---------- R1-B: economic cap configuration permissions ----------

    [Fact]
    public void OfficialDefaultCapsRemainUnchangedAndPlayerFinalAssetCanAdjustWithinTechnicalBounds()
    {
        string baseDir=B2TestSupport.BaseDirectory();
        var officialRules=B73TestSupport.OfficialRuleSet();
        var defaultCaps=officialRules.OfficialEconomicEffects!;
        Assert.Equal(0.30m,defaultCaps.GrowthTimeReductionCap);
        Assert.Equal(0.50m,defaultCaps.HarvestQuantityBonusCap);
        Assert.Equal(0.50m,defaultCaps.RawSalePriceBonusCap);
        Assert.Equal(0.30m,defaultCaps.ProcessingTimeReductionCap);
        Assert.Equal(0.25m,defaultCaps.ProcessingOutputBonusCap);
        Assert.Equal(0.50m,defaultCaps.ProcessedSalePriceBonusCap);
        Assert.Equal(0.50m,defaultCaps.HealthRecoveryBonusCap);
        Assert.Equal(0.50m,defaultCaps.StaminaRecoveryBonusCap);
        Assert.False(defaultCaps.ApplyProcessingTimeReductionToCrossDayMachines);
        Assert.Equal(0.95m,EvaluationContentValidator.MaxReductionCap);
        Assert.Equal(10m,EvaluationContentValidator.MaxBonusCap);
        // 模拟玩家通过既有 Content Patcher/最终资产路径调整官方 Base 包玩法上限（不新增 UI/契约）。
        var edited=BaseEvaluationContent.LoadAsset(baseDir);
        var official=edited[B73TestSupport.Owner];
        official.EconomicEffects=Caps(growth:0.90m,harvest:2.00m,rawSale:2.00m,processingTime:0.80m,
            processingOutput:0.70m,processedSale:0.90m,health:0.80m,stamina:0.80m);
        official.ProcessingMappings!.Rules=new List<ProcessingRuleConfig>
        {
            BonusRule(B73TestSupport.Owner,"r1b_raised",Keg,"wine",saleFactor:2m,timeFactor:1.2m,
                outputFactor:1m,maxBonus:1m)
        };
        string json=BaseEvaluationContent.SerializeAsset(edited);
        var reparsed=BaseEvaluationContent.ParseFinalAsset(json);
        var rules=ValidateSet(reparsed);
        var caps=rules.OfficialEconomicEffects!;
        Assert.Equal(0.90m,caps.ProcessedSalePriceBonusCap);
        Assert.Equal(0.80m,caps.ProcessingTimeReductionCap);
        Assert.Equal(0.70m,caps.ProcessingOutputBonusCap);
        var plan=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            Premium(1,processingBonus:0.5m)
        });
        Assert.Equal(0.9m,Economic(plan.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.6m,plan.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.5m,plan.MachineEffects.ProcessingOutputBonus);
        // 磁盘官方默认资产保持不变（默认平衡未改变）。
        var fresh=BaseEvaluationContent.LoadAsset(baseDir);
        var freshCaps=ValidateSet(fresh).OfficialEconomicEffects!;
        Assert.Equal(0.50m,freshCaps.ProcessedSalePriceBonusCap);
        Assert.Equal(0.30m,freshCaps.ProcessingTimeReductionCap);
        Assert.Equal(0.25m,freshCaps.ProcessingOutputBonusCap);
        // B7.1 既有合法玩家显式评价规则优先级保持有效。
        var explicitRule=new EvaluationRuleDefinition("StardewGenetics.Player","player",
            "StardewGenetics.Player.rule.r1b_explicit",BaseEvaluationContent.ProductionUseId,
            EvaluationRuleLayer.PlayerExplicit,new[]{EvaluationSubjectKind.RawMaterial},
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),
            Array.Empty<string>(),new[]
            {
                new EvaluationCriterionDefinition(B73TestSupport.Yield,1m,EvaluationMissingPolicy.Required,
                    new EvaluationCurveDefinition(EvaluationCurveKind.Threshold,null,null,null,null,
                        new[]{new EvaluationThresholdPoint(null,9100)}))
            },EvaluationGradeThresholds.Default);
        var service=new EvaluationService(()=>rules);
        var phenotype=EvaluationPhenotypeInput.Trusted(new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal)
        {
            [B73TestSupport.Yield]=PhenotypeEntry.Numeric(0.3m)
        });
        var context=new EvaluationContext(BaseEvaluationContent.ProductionUseId,
            EvaluationAuthority.LocalAuthoritative,2,"save-a",true);
        Assert.Equal(9100,service.EvaluateAuthoritative(
            EvaluationSubject.RawMaterial(B73TestSupport.ParsnipSpecies,"(O)24","crop"),phenotype,context,
            new[]{explicitRule}).RawScoreFixed);
        Assert.NotEqual(9100,service.EvaluateAuthoritative(
            EvaluationSubject.RawMaterial(B73TestSupport.ParsnipSpecies,"(O)24","crop"),phenotype,context)
            .RawScoreFixed);
    }

    [Fact]
    public void ContentPackCanLowerOwnCapButThirdPartyCannotRaiseGlobalCapWithoutPlayerConfig()
    {
        var lowerRule=BonusRule("Example.Lower","r1b_lower","(BC)CustomLower","lower_product",
            saleFactor:2m,timeFactor:1.2m,outputFactor:1m,recoveryFactor:2m);
        var lowerPack=B73TestSupport.ThirdPartyPack("Example.Lower",processingRules:new[]{lowerRule},
            economicEffects:Caps(growth:0.1m,harvest:0.1m,rawSale:0.1m,processingTime:0.05m,
                processingOutput:0.05m,processedSale:0.1m,health:0.1m,stamina:0.1m));
        var higherRule=BonusRule("Example.Higher","r1b_higher","(BC)CustomHigher","higher_product",
            saleFactor:2m,timeFactor:1.2m,outputFactor:1m,recoveryFactor:2m);
        var higherPack=B73TestSupport.ThirdPartyPack("Example.Higher",processingRules:new[]{higherRule},
            economicEffects:Caps(growth:0.8m,harvest:2m,rawSale:2m,processingTime:0.8m,processingOutput:0.8m,
                processedSale:0.9m,health:0.9m,stamina:0.9m));
        var rules=OfficialWith(("Example.Lower",lowerPack),("Example.Higher",higherPack));
        var premium=Premium(1);
        // 内容包可合法降低其规则经济上限。
        var lowered=B73TestSupport.Plan(rules,"(BC)CustomLower","lower_product",new[]{premium});
        Assert.Equal(0.1m,Economic(lowered.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.1m,Economic(lowered.Product!,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.1m,Economic(lowered.Product!,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.05m,lowered.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.05m,lowered.MachineEffects.ProcessingOutputBonus);
        // 第三方内容包单方面声明更高上限时仍被官方（玩家控制的全局）默认上限夹取。
        var higher=B73TestSupport.Plan(rules,"(BC)CustomHigher","higher_product",new[]{premium});
        Assert.Equal(0.5m,Economic(higher.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.5m,Economic(higher.Product!,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.5m,Economic(higher.Product!,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.3m,higher.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.25m,higher.MachineEffects.ProcessingOutputBonus);
        // 玩家通过既有最终资产配置提高官方 Base 全局上限后，第三方规则最高仍不能超过玩家上限与自身声明上限。
        var dict=new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),
            ["Example.Lower"]=lowerPack,
            ["Example.Higher"]=higherPack
        };
        dict[B73TestSupport.Owner].EconomicEffects=Caps(growth:0.8m,harvest:2m,rawSale:2m,
            processingTime:0.7m,processingOutput:0.6m,processedSale:0.8m,health:0.8m,stamina:0.75m);
        var playerConfigured=ValidateSet(dict);
        var allowedHigher=B73TestSupport.Plan(playerConfigured,"(BC)CustomHigher","higher_product",
            new[]{premium});
        Assert.Equal(0.8m,Economic(allowedHigher.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.8m,Economic(allowedHigher.Product!,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.75m,Economic(allowedHigher.Product!,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.6m,allowedHigher.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.5m,allowedHigher.MachineEffects.ProcessingOutputBonus);
        var stillLowered=B73TestSupport.Plan(playerConfigured,"(BC)CustomLower","lower_product",new[]{premium});
        Assert.Equal(0.1m,Economic(stillLowered.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
    }

    [Fact]
    public void TechnicalSafetyBoundsCannotBeBypassedAndInvalidCapConfigurationsAreRejected()
    {
        string baseDir=B2TestSupport.BaseDirectory();
        var mutations=new (string Name,Action<EvaluationEconomicEffectsConfig> Mutate)[]
        {
            ("negative",config=>config.ProcessedSalePriceBonusCap=-0.01m),
            ("negative-reduction",config=>config.ProcessingTimeReductionCap=-0.01m),
            ("reduction-over",config=>config.ProcessingTimeReductionCap=0.951m),
            ("growth-over",config=>config.GrowthTimeReductionCap=0.96m),
            ("bonus-over",config=>config.ProcessedSalePriceBonusCap=10.01m),
            ("harvest-over",config=>config.HarvestQuantityBonusCap=100m),
            ("huge",config=>config.StaminaRecoveryBonusCap=decimal.MaxValue),
            ("crossday",config=>config.ApplyProcessingTimeReductionToCrossDayMachines=true)
        };
        foreach(var (name,mutate) in mutations)
        {
            var pack=BaseEvaluationContent.DefaultPack();
            mutate(pack.EconomicEffects!);
            var result=EvaluationContentValidator.Validate(new Dictionary<string,EvaluationContentPack>
            {
                [B73TestSupport.Owner]=pack
            },B73TestSupport.KnownOfficial());
            Assert.NotEmpty(result.Diagnostics);
            Assert.False(result.RuleSet.IsTrusted,name);
        }
        // 技术安全上限边界本身合法（0.95 缩减 / 10 增益 / 0 值 / 隔夜关闭）。
        var boundary=BaseEvaluationContent.DefaultPack();
        boundary.EconomicEffects=Caps(growth:0.95m,harvest:10m,rawSale:10m,processingTime:0.95m,
            processingOutput:10m,processedSale:10m,health:10m,stamina:10m);
        Assert.Empty(EvaluationContentValidator.Validate(new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=boundary
        },B73TestSupport.KnownOfficial()).Diagnostics);
        // 即使绕过内容校验直接构造超限规则集，引擎仍按 B7.1 技术安全上限夹取。
        var ruleConfig=BonusRule(B73TestSupport.Owner,"r1b_extreme",Keg,"wine",includeRecovery:false,
            saleFactor:100m,timeFactor:100m,outputFactor:100m,maxBonus:10m);
        var validated= B73TestSupport.BuildRuleSet(new[]{ruleConfig});
        var rule=validated.ProcessingRules.Single(item=>item.RuleId==ruleConfig.RuleId);
        var extreme=new EvaluationEconomicEffectsDefinition(5m,50m,50m,5m,50m,50m,50m,50m,false);
        var forgedRuleSet=new EvaluationRuleSet(
            Array.Empty<EvaluationRuleDefinition>(),Array.Empty<EvaluationPackInfo>(),
            new Dictionary<string,EvaluationEconomicEffectsDefinition>(StringComparer.Ordinal)
            {
                [B73TestSupport.Owner]=extreme
            },new Dictionary<string,EvaluationProcessingContractDefinition>(StringComparer.Ordinal),
            Array.Empty<string>(),new HashSet<string>(B73TestSupport.KnownOfficial()),true,null,null,
            new[]{rule});
        var plan=B73TestSupport.Plan(forgedRuleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.ProcessingBonus,5m))
        });
        Assert.Equal(ProcessingPlanStatus.Computed,plan.Status);
        Assert.Equal(10m,Economic(plan.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.95m,plan.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(10m,plan.MachineEffects.ProcessingOutputBonus);
        // 默认磁盘资产未被上述配置污染。
        var fresh=ValidateSet(BaseEvaluationContent.LoadAsset(baseDir));
        Assert.Equal(0.30m,fresh.OfficialEconomicEffects!.ProcessingTimeReductionCap);
    }

    [Fact]
    public void CrossDayExemptionAndHistoricalProductSnapshotsSurviveCapUpdates()
    {
        var rules=B73TestSupport.BuildRuleSet(new[]
        {
            BonusRule(B73TestSupport.Owner,"r1b_crossday",Dehydrator,"dried_fruit")
        },mutateOfficial:pack=>
        {
            pack.EconomicEffects!.ProcessingTimeReductionCap=0.8m;
            pack.EconomicEffects.ProcessingOutputBonusCap=0.6m;
            pack.EconomicEffects.ProcessedSalePriceBonusCap=0.9m;
        });
        var plan=B73TestSupport.Plan(rules,Dehydrator,"dried_fruit",new[]{Premium(1)},crossDay:true);
        Assert.Equal(0m,plan.MachineEffects!.ProcessingTimeReduction);
        Assert.True(plan.MachineEffects.CrossDayTimeReductionExempt);
        Assert.Equal(0.25m,plan.MachineEffects.ProcessingOutputBonus);
        Assert.Equal(0.5m,Economic(plan.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        // 历史产品生成时快照不因之后经济上限更新而改变。
        var defaults=B73TestSupport.OfficialRuleSet();
        var historicalPlan=B73TestSupport.Plan(defaults,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.ProcessingBonus,0.25m),(B73TestSupport.Nutrition,1.2m),
                (B73TestSupport.Healing,1.15m))
        });
        var historical=historicalPlan.Product!;
        Assert.Equal(0.25m,Economic(historical,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.15m,Economic(historical,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.2m,Economic(historical,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        string encoded=B73TestSupport.Encode(historical);
        var updated= B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.r1b_old",
                EvaluationRuleLayer.BaseDefault,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.DirectOutput(B73TestSupport.ProcessingBonus,min:0m,max:0.5m,
                        acceptedMin:0m,acceptedMax:0.5m),
                    B73TestSupport.DirectOutput(B73TestSupport.Nutrition,min:0.8m,max:1.5m,
                        acceptedMin:0.8m,acceptedMax:1.5m),
                    B73TestSupport.DirectOutput(B73TestSupport.Healing,min:0.8m,max:1.5m,
                        acceptedMin:0.8m,acceptedMax:1.5m)
                },economicEffects:new()
                {
                    new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                        SourceEffectId=B73TestSupport.ProcessingBonus,Factor=1m,Offset=0m},
                    new(){EffectId=ProcessingEconomicEffectIds.HealthRecoveryBonus,
                        SourceEffectId=B73TestSupport.Healing,Factor=1m,Offset=-1m},
                    new(){EffectId=ProcessingEconomicEffectIds.StaminaRecoveryBonus,
                        SourceEffectId=B73TestSupport.Nutrition,Factor=1m,Offset=-1m}
                })
        },mutateOfficial:pack=>
        {
            pack.EconomicEffects!.ProcessedSalePriceBonusCap=0.1m;
            pack.EconomicEffects.HealthRecoveryBonusCap=0.1m;
            pack.EconomicEffects.StaminaRecoveryBonusCap=0.1m;
        });
        var newPlan=B73TestSupport.Plan(updated,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.ProcessingBonus,0.25m),(B73TestSupport.Nutrition,1.2m),
                (B73TestSupport.Healing,1.15m))
        });
        Assert.Equal(0.1m,Economic(newPlan.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.1m,Economic(newPlan.Product!,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.1m,Economic(newPlan.Product!,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        var decoded=B73TestSupport.Decode(encoded);
        Assert.Equal(encoded,B73TestSupport.Encode(decoded.Product!));
        Assert.Equal(0.25m,Economic(decoded.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.15m,Economic(decoded.Product!,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.2m,Economic(decoded.Product!,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
    }

    // ---------- R1-C: official defaults and third-party override priority ----------

    [Fact]
    public void OfficialDefaultRulesAreConstrainedBaseDefaultFallbacks()
    {
        var rules=B73TestSupport.OfficialRuleSet();
        Assert.Equal(9,rules.ProcessingRules.Count);
        Assert.All(rules.ProcessingRules,rule=>Assert.Equal(EvaluationRuleLayer.BaseDefault,rule.Layer));
        Assert.All(rules.ProcessingRules,rule=>Assert.NotEmpty(rule.MachineIds));
        Assert.All(rules.ProcessingRules,rule=>Assert.NotEmpty(rule.ProductKinds));
        var raisins=rules.ProcessingRules.Single(rule=>rule.RuleId.EndsWith(".dehydrator.raisins",StringComparison.Ordinal));
        Assert.Equal(new[]{ProcessingVanillaIds.GrapeItemId},raisins.SourceItemIds.ToArray());
        Assert.All(rules.ProcessingRules.Where(rule=>rule.RuleId!="StardewGenetics.Base.processing.rule.dehydrator.raisins"),
            rule=>Assert.Empty(rule.SourceItemIds));
        // 官方 9 条默认规则在正确机器/产品/来源条件下正常匹配。
        var fullInput=Premium(1);
        foreach(var rule in rules.ProcessingRules)
        {
            string machine=rule.MachineIds[0];
            string productKind=rule.ProductKinds[0];
            var input=productKind==ProcessingVanillaIds.RaisinsProductKind
                ?Premium(1,itemId:ProcessingVanillaIds.GrapeItemId)
                :fullInput;
            var plan=B73TestSupport.Plan(rules,machine,productKind,new[]{input});
            Assert.Equal(ProcessingPlanStatus.Computed,plan.Status);
            Assert.Equal(rule.RuleId,plan.Product!.RuleId);
            Assert.Equal(rule.RuleRevision,plan.Product.RuleRevision);
        }
        // 不匹配机器或产品不得错误使用默认规则；葡萄干来源限制保持有效。
        var mismatchCases=new[]
        {
            (Keg,"pickle","(O)24",false),
            (Dehydrator,"wine","(O)24",false),
            (Jar,"wine","(O)24",false),
            (Dehydrator,"raisins","(O)24",false),
            (Keg,"wine","(O)24",true)
        };
        foreach(var (machine,productKind,itemId,shouldMatch) in mismatchCases)
        {
            var plan=B73TestSupport.Plan(rules,machine,productKind,new[]
            {
                Premium(1,itemId:itemId)
            });
            Assert.Equal(shouldMatch,plan.Status==ProcessingPlanStatus.Computed||plan.Status==ProcessingPlanStatus.PartiallyComputed);
            Assert.Equal(shouldMatch,plan.Product!=null);
        }
    }

    [Fact]
    public void ThirdPartySpeciesAndMachineRulesOverrideOfficialDefaultsWithoutConflict()
    {
        var speciesPack=B73TestSupport.ThirdPartyPack("Example.Species",
            processingRules:new[]
            {
                SweetnessRule("Example.Species","grape_wine",EvaluationRuleLayer.SpeciesOrMachine,
                    machines:new[]{Keg},species:new[]{B73TestSupport.GrapeSpecies},
                    productKinds:new[]{"wine"},factor:3m)
            });
        var rules=OfficialWith(("Example.Species",speciesPack));
        // 具体葡萄物种规则自然覆盖官方通用果酒默认规则。
        var grape=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.3m))
        });
        Assert.Equal(ProcessingPlanStatus.Computed,grape.Status);
        Assert.Equal(0.9m,Value(grape.Product!,B73TestSupport.Sweetness));
        Assert.Equal("Example.Species.processing.rule.grape_wine",grape.Product!.RuleId);
        // 非葡萄物种不匹配具体规则，回退官方默认规则。
        var strawberry=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,
                (B73TestSupport.Sweetness,0.3m))
        });
        Assert.Equal(ProcessingPlanStatus.PartiallyComputed,strawberry.Status);
        Assert.Equal(0.225m,Value(strawberry.Product!,B73TestSupport.Sweetness));
        Assert.Equal("StardewGenetics.Base.processing.rule.keg.wine",strawberry.Product!.RuleId);
        // 第三方具体机器规则覆盖官方通用规则；其他机器仍使用官方默认规则。
        var machinePack=B73TestSupport.ThirdPartyPack("Example.Machine",
            processingRules:new[]
            {
                SweetnessRule("Example.Machine","keg_override",EvaluationRuleLayer.SpeciesOrMachine,
                    machines:new[]{Keg},productKinds:new[]{"wine"},factor:2m)
            });
        var machineRules=OfficialWith(("Example.Machine",machinePack));
        var wine= B73TestSupport.Plan(machineRules,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,
                (B73TestSupport.Sweetness,0.3m))
        });
        Assert.Equal(0.6m,Value(wine.Product!,B73TestSupport.Sweetness));
        Assert.Equal("Example.Machine.processing.rule.keg_override",wine.Product!.RuleId);
        var jelly=B73TestSupport.Plan(machineRules,Jar,"jelly",new[]
        {
            B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,
                (B73TestSupport.Sweetness,0.3m))
        });
        Assert.Equal(0.375m,Value(jelly.Product!,B73TestSupport.Sweetness));
        Assert.Equal("StardewGenetics.Base.processing.rule.preserves_jar.jelly",jelly.Product!.RuleId);
    }

    [Fact]
    public void CategoryRuleOverridesOfficialDefaultAndFullPriorityChainIsPreserved()
    {
        var categoryPack=B73TestSupport.ThirdPartyPack("Example.Category",
            processingRules:new[]
            {
                SweetnessRule("Example.Category","wine_category",EvaluationRuleLayer.Category,
                    productKinds:new[]{"wine"},factor:1.5m)
            });
        var speciesPack=B73TestSupport.ThirdPartyPack("Example.Species",
            processingRules:new[]
            {
                SweetnessRule("Example.Species","grape_wine",EvaluationRuleLayer.SpeciesOrMachine,
                    machines:new[]{Keg},species:new[]{B73TestSupport.GrapeSpecies},
                    productKinds:new[]{"wine"},factor:2m)
            });
        var rules=OfficialWith(("Example.Category",categoryPack),("Example.Species",speciesPack));
        var grapeInput=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
            (B73TestSupport.Sweetness,0.2m));
        var strawberryInput=B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,
            (B73TestSupport.Sweetness,0.2m));
        // 类别规则覆盖官方默认规则（草莓不匹配物种规则，但匹配 wine 类别）。
        var categoryPlan=B73TestSupport.Plan(rules,Keg,"wine",new[]{strawberryInput});
        Assert.Equal(0.3m,Value(categoryPlan.Product!,B73TestSupport.Sweetness));
        Assert.Equal("Example.Category.processing.rule.wine_category",categoryPlan.Product!.RuleId);
        // 物种/机器规则覆盖类别规则。
        var speciesPlan=B73TestSupport.Plan(rules,Keg,"wine",new[]{grapeInput});
        Assert.Equal(0.4m,Value(speciesPlan.Product!,B73TestSupport.Sweetness));
        Assert.Equal("Example.Species.processing.rule.grape_wine",speciesPlan.Product!.RuleId);
        // 玩家显式规则保持最高优先级。
        var explicitRule=B73TestSupport.BuildExplicitProcessingRule("r1c_explicit",
            new[]
            {
                B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,1m,0m,1m,acceptedMin:0m,acceptedMax:1m)
            },machines:new[]{Keg},productKinds:new[]{"wine"});
        var explicitPlan=B73TestSupport.Plan(rules,Keg,"wine",new[]{grapeInput},
            explicitRules:new[]{explicitRule});
        Assert.Equal(0.2m,Value(explicitPlan.Product!,B73TestSupport.Sweetness));
        Assert.Equal("StardewGenetics.Player.r1c_explicit",explicitPlan.Product!.RuleId);
        var disabledExplicit=B73TestSupport.Plan(rules,Keg,"wine",new[]{grapeInput},
            explicitRules:new[]{explicitRule},allowExplicit:false);
        Assert.Equal(0.4m,Value(disabledExplicit.Product!,B73TestSupport.Sweetness));
        // 无覆盖规则（非 wine 类别、非葡萄物种）时官方默认规则生效。
        var defaultPlan=B73TestSupport.Plan(rules,Keg,"juice",new[]
        {
            B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,
                (B73TestSupport.Sweetness,0.2m))
        });
        Assert.Equal(0.2m,Value(defaultPlan.Product!,B73TestSupport.Sweetness));
        Assert.Equal("StardewGenetics.Base.processing.rule.keg.juice",defaultPlan.Product!.RuleId);
    }

    [Fact]
    public void SameLayerConflictsStillFailClosedAndEquivalentRulesDedupe()
    {
        var input=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
            (B73TestSupport.Sweetness,0.2m));
        var conflictA=B73TestSupport.ThirdPartyPack("Example.A",processingRules:new[]
        {
            SweetnessRule("Example.A","wine",EvaluationRuleLayer.SpeciesOrMachine,
                machines:new[]{Keg},productKinds:new[]{"wine"},factor:2m)
        });
        var conflictB=B73TestSupport.ThirdPartyPack("Example.B",processingRules:new[]
        {
            SweetnessRule("Example.B","wine",EvaluationRuleLayer.SpeciesOrMachine,
                machines:new[]{Keg},productKinds:new[]{"wine"},factor:3m)
        });
        var first=ValidateSet(new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),
            ["Example.A"]=conflictA,["Example.B"]=conflictB
        });
        var second=ValidateSet(new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),
            ["Example.B"]=conflictB,["Example.A"]=conflictA
        });
        Assert.Equal(first.Fingerprint,second.Fingerprint);
        var conflictFirst=B73TestSupport.Plan(first,Keg,"wine",new[]{input});
        var conflictSecond=B73TestSupport.Plan(second,Keg,"wine",new[]{input});
        Assert.Equal(ProcessingPlanStatus.Conflict,conflictFirst.Status);
        Assert.Equal(ProcessingPlanStatus.Conflict,conflictSecond.Status);
        Assert.Null(conflictFirst.Product);
        Assert.Null(conflictFirst.MachineEffects);
        Assert.Equal(conflictFirst.Diagnostics,conflictSecond.Diagnostics);
        Assert.Contains(conflictFirst.Diagnostics,message=>message.Contains("Conflicting processing rules",
            StringComparison.Ordinal));
        // 同级 BaseDefault 真实冲突同样 fail-closed，不回退官方默认规则掩盖错误。
        var baseConflict=B73TestSupport.ThirdPartyPack("Example.Base",processingRules:new[]
        {
            SweetnessRule("Example.Base","wine_default",EvaluationRuleLayer.BaseDefault,
                machines:new[]{Keg},productKinds:new[]{"wine"},factor:2m)
        });
        var baseRules=OfficialWith(("Example.Base",baseConflict));
        var basePlan=B73TestSupport.Plan(baseRules,Keg,"wine",new[]{input});
        Assert.Equal(ProcessingPlanStatus.Conflict,basePlan.Status);
        Assert.Null(basePlan.Product);
        Assert.Contains(basePlan.Diagnostics,message=>message.Contains("Example.Base",StringComparison.Ordinal)&&
            message.Contains("StardewGenetics.Base.processing.rule.keg.wine",StringComparison.Ordinal));
        // 同级等价规则继续确定性去重，与加载顺序无关。
        var sameA=B73TestSupport.ThirdPartyPack("Example.A",processingRules:new[]
        {
            SweetnessRule("Example.A","same",EvaluationRuleLayer.SpeciesOrMachine,
                machines:new[]{Keg},productKinds:new[]{"wine"},factor:2m)
        });
        var sameB=B73TestSupport.ThirdPartyPack("Example.B",processingRules:new[]
        {
            SweetnessRule("Example.B","same",EvaluationRuleLayer.SpeciesOrMachine,
                machines:new[]{Keg},productKinds:new[]{"wine"},factor:2m)
        });
        var dedupeFirst=ValidateSet(new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),
            ["Example.B"]=sameB,["Example.A"]=sameA
        });
        var dedupeSecond=ValidateSet(new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),
            ["Example.A"]=sameA,["Example.B"]=sameB
        });
        var dedupePlan=B73TestSupport.Plan(dedupeFirst,Keg,"wine",new[]{input});
        var reversePlan=B73TestSupport.Plan(dedupeSecond,Keg,"wine",new[]{input});
        Assert.Equal(ProcessingPlanStatus.Computed,dedupePlan.Status);
        Assert.Equal(0.4m,Value(dedupePlan.Product!,B73TestSupport.Sweetness));
        Assert.Equal("Example.A.processing.rule.same",dedupePlan.Product!.RuleId);
        Assert.Equal(dedupePlan.Product.IntegrityFingerprint,reversePlan.Product!.IntegrityFingerprint);
        Assert.Contains(dedupePlan.Diagnostics,message=>message.Contains("deduplicated",StringComparison.Ordinal));
    }

    [Fact]
    public void ContentPatcherFinalAssetPreservesDefaultFallbackAndB7Contracts()
    {
        string baseDir=B2TestSupport.BaseDirectory();
        var asset=BaseEvaluationContent.LoadAsset(baseDir);
        var official=asset[B73TestSupport.Owner];
        Assert.Equal(9,official.ProcessingMappings!.Rules!.Count);
        Assert.All(official.ProcessingMappings.Rules,rule=>Assert.Equal(EvaluationRuleLayer.BaseDefault,rule.Layer));
        Assert.All(official.ProcessingMappings.Rules,rule=>Assert.NotEmpty(rule.MachineIds!));
        Assert.All(official.ProcessingMappings.Rules,rule=>Assert.NotEmpty(rule.ProductKinds!));
        var baseRules=ValidateSet(asset);
        var defaults=ValidateSet(new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack()
        });
        Assert.Equal(defaults.Fingerprint,baseRules.Fingerprint);
        // CP 最终资产增加第三方物种覆盖规则并重新序列化解析。
        var cpPack=B73TestSupport.ThirdPartyPack("Example.CP",
            processingRules:new[]
            {
                SweetnessRule("Example.CP","grape_wine",EvaluationRuleLayer.SpeciesOrMachine,
                    machines:new[]{Keg},species:new[]{B73TestSupport.GrapeSpecies},
                    productKinds:new[]{"wine"},factor:4m)
            });
        asset["Example.CP"]=cpPack;
        string json=BaseEvaluationContent.SerializeAsset(asset);
        var reparsed=BaseEvaluationContent.ParseFinalAsset(json);
        var cpRules=ValidateSet(reparsed);
        var grape=B73TestSupport.Plan(cpRules,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.2m))
        });
        Assert.Equal(0.8m,Value(grape.Product!,B73TestSupport.Sweetness));
        Assert.Equal("Example.CP.processing.rule.grape_wine",grape.Product!.RuleId);
        var strawberry=B73TestSupport.Plan(cpRules,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,(B73TestSupport.Sweetness,0.2m))
        });
        Assert.Equal(0.15m,Value(strawberry.Product!,B73TestSupport.Sweetness));
        Assert.Equal("StardewGenetics.Base.processing.rule.keg.wine",strawberry.Product!.RuleId);
        // 磁盘资产未被修改。
        var fresh=BaseEvaluationContent.LoadAsset(baseDir);
        Assert.DoesNotContain("Example.CP",fresh.Keys);
        Assert.All(fresh[B73TestSupport.Owner].ProcessingMappings!.Rules!,rule=>
            Assert.Equal(EvaluationRuleLayer.BaseDefault,rule.Layer));
        // B7.1/B7.2 评价/品鉴内容契约行为保持。
        Assert.Equal(6,baseRules.Rules.Count);
        Assert.Equal(6,baseRules.UseIds.Count);
        Assert.Equal(4,baseRules.OfficialTastingSensoryEffectIds.Count);
        string officialJson=File.ReadAllText(Path.Combine(baseDir,"assets","evaluation.json"));
        Assert.DoesNotContain("Example.CP",officialJson,StringComparison.Ordinal);
    }
}
