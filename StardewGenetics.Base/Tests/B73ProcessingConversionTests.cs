using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Base.Tests;

public sealed class B73ProcessingConversionTests
{
    private const string Keg=ProcessingVanillaIds.KegMachineId;

    private static Dictionary<string,PhenotypeEntry> Entries(params (string EffectId,PhenotypeEntry Entry)[] entries)=>
        entries.ToDictionary(item=>item.EffectId,item=>item.Entry,StringComparer.Ordinal);

    [Fact]
    public void ProcessedProductIsNotGeneticMaterialAndOmitsGenomeOrMaterialIdentity()
    {
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.test",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]{B73TestSupport.DirectOutput(B73TestSupport.ProcessingBonus,min:0m,max:0.5m,
                    acceptedMin:0m,acceptedMax:0.5m)})
        });
        var input=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
            (B73TestSupport.ProcessingBonus,0.25m));
        var plan=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]{input});
        Assert.Equal(ProcessingPlanStatus.Computed,plan.Status);
        var product=Assert.IsType<ProcessedProductData>(plan.Product);
        Assert.IsNotType<GeneticRecord>(product);
        var names=typeof(ProcessedProductData).GetProperties().Select(property=>property.Name).ToArray();
        Assert.Equal(new[]
        {
            "SchemaVersion","SaveId","ProductKind","MachineId","SourceItemId","SourceSpeciesId","RuleId",
            "RuleRevision","ProcessedPhenotype","EconomicEffects","IntegrityFingerprintVersion",
            "StackFingerprintVersion","IntegrityFingerprint"
        },names);
        foreach(var forbidden in new[]
                {
                    "MaterialId","Genome","Alleles","Locus","Chromosome","Genotype","Lineage","Parent","Contributors",
                    "PlayerId","Day","History"
                })
            Assert.DoesNotContain(names,property=>property.Contains(forbidden,StringComparison.OrdinalIgnoreCase));
        string json=B73TestSupport.Encode(product);
        foreach(var forbidden in new[]
                {
                    "MaterialId","Genome","Alleles","Chromosome","Genotype","Lineage","Parent","Contributors",
                    "StardewGenetics.Host/material","StardewGenetics.Host/inheritanceCarrier"
                })
            Assert.DoesNotContain(forbidden,json,StringComparison.Ordinal);
        var decoded=B73TestSupport.Decode(json);
        Assert.Equal(product.IntegrityFingerprint,decoded.Product!.IntegrityFingerprint);
        // 加工产品不进入 Core 遗传材料数据库/材料身份：持久化数据只有来源摘要字段，没有材料标识。
        Assert.Null(typeof(ProcessedProductData).GetProperty("MaterialId"));
        Assert.Equal("mixed",B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.ProcessingBonus,0.2m)),
            B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,(B73TestSupport.ProcessingBonus,0.3m))
        }).Product!.SourceItemId);
    }

    [Fact]
    public void FiveOperationsProduceDeterministicExpectedResults()
    {
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.five",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.DirectOutput(B73TestSupport.Sweetness,min:0m,max:1m,
                        acceptedMin:0m,acceptedMax:1m),
                    B73TestSupport.ScaleOutput(B73TestSupport.Acidity,1.5m,0m,1m,
                        acceptedMin:0m,acceptedMax:1m),
                    B73TestSupport.LinearOutput(B73TestSupport.Aroma,0.5m,0.1m,0m,1m,
                        acceptedMin:0m,acceptedMax:1m),
                    B73TestSupport.RangeMapOutput(B73TestSupport.Spiciness,0m,1m,0m,0.8m),
                    B73TestSupport.CombineOutput(B73TestSupport.Yield,0m,1m,
                        (B73TestSupport.Sweetness,3m,EvaluationMissingPolicy.Required),
                        (B73TestSupport.Acidity,1m,EvaluationMissingPolicy.Required))
                })
        });
        var input=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
            (B73TestSupport.Sweetness,0.4m),(B73TestSupport.Acidity,0.4m),
            (B73TestSupport.Aroma,0.2m),(B73TestSupport.Spiciness,0.25m));
        var first=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]{input});
        var second=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]{input});
        Assert.Equal(ProcessingPlanStatus.Computed,first.Status);
        var product=first.Product!;
        Assert.Equal(0.4m,Value(product,B73TestSupport.Sweetness));
        Assert.Equal(0.6m,Value(product,B73TestSupport.Acidity));
        Assert.Equal(0.2m,Value(product,B73TestSupport.Aroma));
        Assert.Equal(0.2m,Value(product,B73TestSupport.Spiciness));
        Assert.Equal(0.4m,Value(product,B73TestSupport.Yield));
        Assert.Equal(product.IntegrityFingerprint,second.Product!.IntegrityFingerprint);
        Assert.Equal(product.IntegrityFingerprint,
            B73TestSupport.Decode(B73TestSupport.Encode(product)).Product!.IntegrityFingerprint);
        // RangeMap 边界钳制：低于输入下限映射到输出下限，高于输入上限映射到输出上限。
        var low=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0m),(B73TestSupport.Acidity,0m),
                (B73TestSupport.Aroma,0m),(B73TestSupport.Spiciness,-0.5m))
        });
        Assert.Equal(0m,Value(low.Product!,B73TestSupport.Spiciness));
        var high=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0m),(B73TestSupport.Acidity,0m),
                (B73TestSupport.Aroma,0m),(B73TestSupport.Spiciness,2m))
        });
        Assert.Equal(0.8m,Value(high.Product!,B73TestSupport.Spiciness));
    }

    private static decimal Value(ProcessedProductData product,string effectId)
    {
        var entry=product.ProcessedPhenotype.Single(item=>item.EffectId==effectId);
        Assert.Equal(PhenotypePresence.PresentNumeric,entry.Entry.Presence);
        return entry.Entry.NumericValue!.Value;
    }

    [Fact]
    public void OutputRangeLimitsRoundingAndPrecisionAreDeterministic()
    {
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.round",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,2m,0m,1m,
                        acceptedMin:0m,acceptedMax:1m),
                    B73TestSupport.CombineOutput(B73TestSupport.Yield,0m,1m,
                        (B73TestSupport.Sweetness,1m,EvaluationMissingPolicy.Required),
                        (B73TestSupport.Acidity,2m,EvaluationMissingPolicy.Required)),
                    B73TestSupport.CombineOutput(B73TestSupport.Aroma,0m,1m,
                        (B73TestSupport.Sweetness,1m,EvaluationMissingPolicy.Required),
                        (B73TestSupport.Acidity,1m,EvaluationMissingPolicy.Required))
                })
        });
        var third=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0m),(B73TestSupport.Acidity,1m))
        });
        // 2/3 = 0.666666... → 6 位小数远离零舍入为 0.666667。
        Assert.Equal(0.666667m,Value(third.Product!,B73TestSupport.Yield));
        // (0 + 0.000001) / 2 = 0.0000005 → 远离零舍入为 0.000001。
        var half=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0m),(B73TestSupport.Acidity,0.000001m))
        });
        Assert.Equal(0.000001m,Value(half.Product!,B73TestSupport.Aroma));
        var clamp=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.8m))
        });
        // 0.8 * 2 = 1.6 被输出范围 [0,1] 钳制到 1。
        Assert.Equal(1m,Value(clamp.Product!,B73TestSupport.Sweetness));
        // 非法数值与溢出规范拒绝。
        Assert.False(ProcessingMath.TryFinalizeNumeric(decimal.MaxValue,null,null,out _));
        Assert.False(ProcessingMath.TryFinalizeNumeric(-decimal.MaxValue,null,null,out _));
        Assert.False(ProcessingMath.TryFromDouble(double.NaN,out _));
        Assert.False(ProcessingMath.TryFromDouble(double.PositiveInfinity,out _));
        Assert.False(ProcessingMath.TryFromDouble(double.NegativeInfinity,out _));
        Assert.False(ProcessingMath.TryFromDouble(1e300,out _));
        Assert.True(ProcessingMath.TryFromDouble(1.25,out var converted));
        Assert.Equal(1.25m,converted);
        Assert.True(ProcessingMath.TryFinalizeNumeric(-0.0000001m,null,null,out var zero));
        Assert.Equal(0m,zero);
        Assert.Equal("0",ProcessingMath.CanonicalDecimal(zero));
    }

    [Fact]
    public void MissingTraitIsNotZeroAndOptionalRenormalizationDiffersFromPresentZero()
    {
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.missing",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.CombineOutput(B73TestSupport.Yield,0m,1m,
                        (B73TestSupport.Sweetness,1m,EvaluationMissingPolicy.Optional),
                        (B73TestSupport.Acidity,3m,EvaluationMissingPolicy.Optional)),
                    B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,1m,0m,1m,
                        missing:EvaluationMissingPolicy.Required,acceptedMin:0m,acceptedMax:1m)
                })
        });
        var missingAcidity=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.2m))
        });
        // 可选缺失重新归一化：(0.2*1)/1 = 0.2，而不是当作 0 的 (0.2*1+0*3)/4 = 0.05。
        Assert.Equal(0.2m,Value(missingAcidity.Product!,B73TestSupport.Yield));
        var zeroAcidity=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0.2m),(B73TestSupport.Acidity,0m))
        });
        Assert.Equal(0.05m,Value(zeroAcidity.Product!,B73TestSupport.Yield));
        Assert.NotEqual(missingAcidity.Product!.IntegrityFingerprint,zeroAcidity.Product!.IntegrityFingerprint);
        // 必需缺失（缺失或阻塞）时对应输出不可计算；缺失不等于零。
        var requiredRuleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.required",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.DirectOutput(B73TestSupport.ProcessingBonus,min:0m,max:0.5m,
                        missing:EvaluationMissingPolicy.Required,acceptedMin:0m,acceptedMax:0.5m)
                })
        });
        var missingRequired=B73TestSupport.Plan(requiredRuleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.5m))
        });
        Assert.Equal(ProcessingPlanStatus.NotComputable,missingRequired.Status);
        Assert.Null(missingRequired.Product);
        Assert.Null(missingRequired.MachineEffects);
        Assert.False(missingRequired.Outputs.Single().Computed);
        Assert.Null(missingRequired.Outputs.Single().Value);
        var blockedRequired=B73TestSupport.Plan(requiredRuleSet,Keg,"wine",new[]
        {
            B73TestSupport.GeneticEntries("(O)398",B73TestSupport.GrapeSpecies,1,Entries(
                (B73TestSupport.ProcessingBonus,PhenotypeEntry.Blocked())))
        });
        Assert.Equal(ProcessingPlanStatus.NotComputable,blockedRequired.Status);
        Assert.Null(blockedRequired.Product);
        // 多原材料中部分快照缺失必需性状也拒绝对应输出，不以其他快照伪装完整结果。
        var partialRequired=B73TestSupport.Plan(requiredRuleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.ProcessingBonus,0.25m)),
            B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,(B73TestSupport.Sweetness,0.4m))
        });
        Assert.Equal(ProcessingPlanStatus.NotComputable,partialRequired.Status);
        Assert.Null(partialRequired.Product);
    }

    [Fact]
    public void OptionalBlockedTraitIsOmittedWithoutBonusWhileOtherOutputsCompute()
    {
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.blocked_optional",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.DirectOutput(B73TestSupport.ProcessingBonus,min:0m,max:0.5m,
                        missing:EvaluationMissingPolicy.Optional,acceptedMin:0m,acceptedMax:0.5m),
                    B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,1m,0m,1m,
                        missing:EvaluationMissingPolicy.Optional,acceptedMin:0m,acceptedMax:1m)
                })
        });
        var plan=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.GeneticEntries("(O)398",B73TestSupport.GrapeSpecies,1,Entries(
                (B73TestSupport.ProcessingBonus,PhenotypeEntry.Blocked()),
                (B73TestSupport.Sweetness,PhenotypeEntry.Numeric(0.4m))))
        });
        Assert.Equal(ProcessingPlanStatus.PartiallyComputed,plan.Status);
        var product=Assert.IsType<ProcessedProductData>(plan.Product);
        Assert.Single(product.ProcessedPhenotype);
        Assert.Equal(B73TestSupport.Sweetness,product.ProcessedPhenotype[0].EffectId);
        Assert.Equal(0.4m,product.ProcessedPhenotype[0].Entry.NumericValue!.Value);
        Assert.Empty(product.EconomicEffects);
        Assert.Contains(plan.Outputs,output=>output.EffectId==B73TestSupport.ProcessingBonus&&!output.Computed);
        Assert.Contains(plan.Diagnostics,message=>message.Contains("required",StringComparison.OrdinalIgnoreCase)||
            message.Contains("not computable",StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void MultiMaterialQuantityWeightedAggregationIsOrderIndependent()
    {
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.multi",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,1m,0m,1m,
                        acceptedMin:0m,acceptedMax:1m),
                    B73TestSupport.CombineOutput(B73TestSupport.Yield,0m,1m,
                        (B73TestSupport.Sweetness,3m,EvaluationMissingPolicy.Required),
                        (B73TestSupport.Acidity,1m,EvaluationMissingPolicy.Required))
                })
        });
        var first=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,2,
            (B73TestSupport.Sweetness,0.2m),(B73TestSupport.Acidity,0.1m));
        var second=B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,3,
            (B73TestSupport.Sweetness,0.6m),(B73TestSupport.Acidity,0.4m));
        var planAB=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]{first,second});
        var planBA=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]{second,first});
        var splitA=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
            (B73TestSupport.Sweetness,0.2m),(B73TestSupport.Acidity,0.1m));
        var planSplit=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]{splitA,second,splitA});
        Assert.Equal(ProcessingPlanStatus.Computed,planAB.Status);
        // 数量加权平均：(2*0.2 + 3*0.6)/5 = 0.44；不能取最高值或随机代表。
        Assert.Equal(0.44m,Value(planAB.Product!,B73TestSupport.Sweetness));
        Assert.DoesNotContain(planAB.Product!.ProcessedPhenotype,
            entry=>entry.EffectId==B73TestSupport.Acidity);
        // 加权组合：(3*0.44 + 1*0.28)/4 = 0.40。
        Assert.Equal(0.40m,Value(planAB.Product!,B73TestSupport.Yield));
        Assert.Equal(planAB.Product!.IntegrityFingerprint,planBA.Product!.IntegrityFingerprint);
        Assert.Equal(planAB.Product.IntegrityFingerprint,planSplit.Product!.IntegrityFingerprint);
        Assert.Equal(B73TestSupport.Encode(planAB.Product),B73TestSupport.Encode(planBA.Product!));
        Assert.Equal("mixed",planAB.Product.SourceItemId);
        Assert.Null(planAB.Product.SourceSpeciesId);
    }

    [Fact]
    public void InvalidQuantitiesCountsAndMalformedInputsAreRejected()
    {
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.invalid_input",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]{B73TestSupport.DirectOutput(B73TestSupport.Sweetness,min:0m,max:1m)})
        });
        var cases=new List<ProcessingInputSnapshot[]>
        {
            new[]{B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,0,(B73TestSupport.Sweetness,0.4m))},
            new[]{B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,-1,(B73TestSupport.Sweetness,0.4m))},
            new[]{B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,
                ProcessingContract.MaxInputQuantity+1,(B73TestSupport.Sweetness,0.4m))},
            new[]
            {
                B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,600_000,(B73TestSupport.Sweetness,0.4m)),
                B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,600_000,(B73TestSupport.Sweetness,0.4m))
            },
            Enumerable.Range(0,65).Select(_=>B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0.4m))).ToArray(),
            new[]{B73TestSupport.Genetic("bad id",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.4m))},
            new[]{B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,ProcessingContract.MaxAbsoluteNumericValue+1m))},
            new[]{B73TestSupport.Genetic("(O)398","bad species",1,(B73TestSupport.Sweetness,0.4m))},
            new[]{new ProcessingInputSnapshot("(O)398",B73TestSupport.GrapeSpecies,1,true,
                ProcessingInputTrust.Trusted,null!)}
        };
        foreach(var inputs in cases)
        {
            var plan=B73TestSupport.Plan(ruleSet,Keg,"wine",inputs);
            Assert.Equal(ProcessingPlanStatus.Invalid,plan.Status);
            Assert.Null(plan.Product);
            Assert.Null(plan.MachineEffects);
            Assert.Empty(plan.Outputs);
            Assert.NotEmpty(plan.Diagnostics);
            Assert.True(plan.Diagnostics.Count<=32);
            Assert.All(plan.Diagnostics,message=>Assert.True(message.Length<=ProcessingContract.MaxDiagnosticLength));
        }
        var emptyInputs=B73TestSupport.Plan(ruleSet,Keg,"wine",Array.Empty<ProcessingInputSnapshot>());
        Assert.Equal(ProcessingPlanStatus.Invalid,emptyInputs.Status);
        var invalidContext=ProcessingConversionEngine.Plan(ruleSet,new ProcessingContext("",Keg,"wine"),
            new[]{B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.4m))});
        Assert.Equal(ProcessingPlanStatus.Invalid,invalidContext.Status);
        Assert.Null(invalidContext.Product);
    }

    [Fact]
    public void BlockedAndUntrustedInputsRejectEntirePlan()
    {
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.untrusted",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]{B73TestSupport.DirectOutput(B73TestSupport.ProcessingBonus,min:0m,max:0.5m)})
        });
        var good=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
            (B73TestSupport.ProcessingBonus,0.3m));
        foreach(var trust in new[]{ProcessingInputTrust.Blocked,ProcessingInputTrust.Untrusted})
        {
            var bad=ProcessingInputSnapshot.UntrustedGenetic("(O)400",B73TestSupport.StrawberrySpecies,1,trust,
                Entries((B73TestSupport.ProcessingBonus,PhenotypeEntry.Numeric(0.5m))));
            var plan=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]{good,bad});
            Assert.Equal(ProcessingPlanStatus.Untrusted,plan.Status);
            Assert.Null(plan.Product);
            Assert.Null(plan.MachineEffects);
            Assert.Empty(plan.Outputs);
            Assert.Contains(plan.Diagnostics,message=>message.Contains("blocked or untrusted",StringComparison.Ordinal));
        }
    }

    [Fact]
    public void DiscreteTraitsUseExplicitDeterministicContractWithoutArithmeticAveraging()
    {
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.discrete",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.DirectOutput(B73TestSupport.FlowerColor,
                        inputEffectId:B73TestSupport.FlowerColor,missing:EvaluationMissingPolicy.Optional),
                    B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,1m,0m,1m,
                        inputEffectId:B73TestSupport.FlowerColor,missing:EvaluationMissingPolicy.Required)
                })
        });
        var first=B73TestSupport.GeneticEntries("(O)398",B73TestSupport.GrapeSpecies,1,Entries(
            (B73TestSupport.FlowerColor,PhenotypeEntry.Discrete(new[]{"red","pink"}))));
        var second=B73TestSupport.GeneticEntries("(O)398",B73TestSupport.GrapeSpecies,1,Entries(
            (B73TestSupport.FlowerColor,PhenotypeEntry.Discrete(new[]{"pink","red"}))));
        var plan=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]{first,second});
        Assert.Equal(ProcessingPlanStatus.PartiallyComputed,plan.Status);
        var product=Assert.IsType<ProcessedProductData>(plan.Product);
        var entry=Assert.Single(product.ProcessedPhenotype);
        Assert.Equal(B73TestSupport.FlowerColor,entry.EffectId);
        Assert.Equal(PhenotypePresence.PresentDiscrete,entry.Entry.Presence);
        Assert.Equal(new[]{"pink","red"},entry.Entry.DiscreteValues.ToArray());
        Assert.Null(entry.Entry.NumericValue);
        // 离散输入不能用于数值算术转换（不产生平均值）。
        var numericOutput=plan.Outputs.Single(output=>output.EffectId==B73TestSupport.Sweetness);
        Assert.False(numericOutput.Computed);
        Assert.Null(numericOutput.Value);
        // 不同离散集合不可计算，绝不取并集或平均。
        var conflicting=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            first,
            B73TestSupport.GeneticEntries("(O)400",B73TestSupport.StrawberrySpecies,1,Entries(
                (B73TestSupport.FlowerColor,PhenotypeEntry.Discrete(new[]{"blue"}))))
        });
        Assert.Equal(ProcessingPlanStatus.NotComputable,conflicting.Status);
        Assert.Null(conflicting.Product);
        // 同一输出混合数值与离散也不可计算。
        var mixed=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            first,
            B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,(B73TestSupport.FlowerColor,0.5m))
        });
        Assert.Equal(ProcessingPlanStatus.NotComputable,mixed.Status);
        Assert.Null(mixed.Product);
        Assert.Equal(new[]{"pink","red"},
            B73TestSupport.Decode(B73TestSupport.Encode(product)).Product!.ProcessedPhenotype.Single().Entry
                .DiscreteValues.ToArray());
    }

    [Fact]
    public void OrdinaryNonGeneticInputsStayOnVanillaPathAndDoNotFabricateEffects()
    {
        var official=B73TestSupport.OfficialRuleSet();
        var vanilla=B73TestSupport.Plan(official,Keg,"wine",new[]
        {
            ProcessingInputSnapshot.NonGenetic("(O)398",5)
        });
        Assert.Equal(ProcessingPlanStatus.NotApplicable,vanilla.Status);
        Assert.Null(vanilla.Product);
        Assert.Null(vanilla.MachineEffects);
        Assert.Contains(vanilla.Diagnostics,message=>message.Contains("vanilla",StringComparison.OrdinalIgnoreCase));
        // 非遗传快照即使被塞入表型字典也必须被忽略，不得生成虚假遗传效果。
        var spoofed=new ProcessingInputSnapshot("(O)400",null,5,false,ProcessingInputTrust.Trusted,
            Entries((B73TestSupport.Sweetness,PhenotypeEntry.Numeric(1m)),
                (B73TestSupport.ProcessingBonus,PhenotypeEntry.Numeric(0.5m))));
        var spoofPlan=B73TestSupport.Plan(official,Keg,"wine",new[]{spoofed});
        Assert.Equal(ProcessingPlanStatus.NotApplicable,spoofPlan.Status);
        Assert.Null(spoofPlan.Product);
        // 混合输入：普通非遗传原材料不提供遗传效果或加成，遗传原材料正常计算。
        var genetic=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,5,
            (B73TestSupport.Sweetness,0.4m));
        var mixed=B73TestSupport.Plan(official,Keg,"wine",new[]{genetic,spoofed});
        Assert.Equal(ProcessingPlanStatus.PartiallyComputed,mixed.Status);
        var product=Assert.IsType<ProcessedProductData>(mixed.Product);
        Assert.Single(product.ProcessedPhenotype);
        Assert.Equal(B73TestSupport.Sweetness,product.ProcessedPhenotype[0].EffectId);
        Assert.Equal(0.3m,product.ProcessedPhenotype[0].Entry.NumericValue!.Value);
        Assert.Empty(product.EconomicEffects);
        Assert.Equal("mixed",product.SourceItemId);
        Assert.Null(product.SourceSpeciesId);
    }

    [Fact]
    public void AcceptedInputRangesAndTraitBlockedSemanticsPreventUnauthorizedBonuses()
    {
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.accepted",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,1m,0m,1m,
                        missing:EvaluationMissingPolicy.Required,acceptedMin:0.2m,acceptedMax:0.8m),
                    B73TestSupport.ScaleOutput(B73TestSupport.Aroma,1m,0m,1m,
                        missing:EvaluationMissingPolicy.Optional,acceptedMin:0.2m,acceptedMax:0.8m)
                })
        });
        var outOfRange=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0.9m),(B73TestSupport.Aroma,0.9m))
        });
        Assert.Equal(ProcessingPlanStatus.NotComputable,outOfRange.Status);
        Assert.Null(outOfRange.Product);
        var optionalOutOfRange=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0.4m),(B73TestSupport.Aroma,0.1m))
        });
        Assert.Equal(ProcessingPlanStatus.PartiallyComputed,optionalOutOfRange.Status);
        Assert.Single(optionalOutOfRange.Product!.ProcessedPhenotype);
        Assert.Equal(B73TestSupport.Sweetness,optionalOutOfRange.Product.ProcessedPhenotype[0].EffectId);
        // 可选输入在多个快照中超出接受范围时被省略且不贡献任何权重。
        var multiOutOfRange=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
                (B73TestSupport.Sweetness,0.4m),(B73TestSupport.Aroma,0.9m)),
            B73TestSupport.Genetic("(O)400",B73TestSupport.StrawberrySpecies,1,
                (B73TestSupport.Sweetness,0.6m),(B73TestSupport.Aroma,0.6m))
        });
        Assert.Equal(0.5m,Value(multiOutOfRange.Product!,B73TestSupport.Sweetness));
        Assert.Equal(0.6m,Value(multiOutOfRange.Product!,B73TestSupport.Aroma));
    }

    [Fact]
    public void SnapshotsAreDefensivelyCopiedAndRuleUpdatesDoNotChangeHistoricalProducts()
    {
        var mutable=new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal)
        {
            [B73TestSupport.Sweetness]=PhenotypeEntry.Numeric(0.4m)
        };
        var snapshot=B73TestSupport.GeneticEntries("(O)398",B73TestSupport.GrapeSpecies,1,mutable);
        mutable[B73TestSupport.Sweetness]=PhenotypeEntry.Numeric(0.9m);
        mutable[B73TestSupport.Aroma]=PhenotypeEntry.Numeric(0.8m);
        var ruleA=B73TestSupport.Rule("StardewGenetics.Base.processing.rule.historical",
            EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
            outputs:new[]{B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,1m,0m,1m,
                acceptedMin:0m,acceptedMax:1m)},revision:"r1");
        var ruleB=B73TestSupport.Rule("StardewGenetics.Base.processing.rule.historical",
            EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
            outputs:new[]{B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,2m,0m,1m,
                acceptedMin:0m,acceptedMax:1m)},revision:"r2");
        var setA=B73TestSupport.BuildRuleSet(new[]{ruleA});
        var setB=B73TestSupport.BuildRuleSet(new[]{ruleB});
        var planA=B73TestSupport.Plan(setA,Keg,"wine",new[]{snapshot});
        Assert.Equal(0.4m,Value(planA.Product!,B73TestSupport.Sweetness));
        Assert.Equal("r1",planA.Product!.RuleRevision);
        string historical=B73TestSupport.Encode(planA.Product);
        var planB=B73TestSupport.Plan(setB,Keg,"wine",new[]{snapshot});
        Assert.Equal(0.8m,Value(planB.Product!,B73TestSupport.Sweetness));
        Assert.Equal("r2",planB.Product!.RuleRevision);
        // 规则更新后历史产品快照及完整性指纹保持不变。
        Assert.Equal(0.4m,Value(planA.Product,B73TestSupport.Sweetness));
        Assert.Equal(ProcessingDecodeStatus.Valid,B73TestSupport.Decode(historical).Status);
        Assert.Equal(historical,B73TestSupport.Encode(B73TestSupport.Decode(historical).Product!));
        Assert.True(ProcessingProductCodec.TryValidateProduct(planA.Product,null,out _));
        Assert.True(((ICollection<ProcessingPhenotypeEntry>)planA.Product.ProcessedPhenotype).IsReadOnly);
        Assert.True(((ICollection<ProcessingEconomicEffect>)planA.Product.EconomicEffects).IsReadOnly);
    }

    [Fact]
    public void PartialOutputsNoBonusProductsAndEmptyInputsFollowSafeSemantics()
    {
        var economic=new List<ProcessingProductEconomicEffectConfig>
        {
            new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                SourceEffectId=B73TestSupport.ProcessingBonus,Factor=1m,Offset=0m}
        };
        var machine=new ProcessingMachineEffectsConfig
        {
            ProcessingTimeReduction=new()
            {
                SourceEffectId=B73TestSupport.ProcessingBonus,Factor=0.6m,Offset=0m
            },
            ProcessingOutputBonus=new()
            {
                SourceEffectId=B73TestSupport.ProcessingBonus,Factor=0.5m,Offset=0m
            }
        };
        var ruleSet=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.partial",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,1m,0m,1m,acceptedMin:0m,acceptedMax:1m),
                    B73TestSupport.DirectOutput(B73TestSupport.ProcessingBonus,min:0m,max:0.5m,
                        acceptedMin:0m,acceptedMax:0.5m)
                },economicEffects:economic,machineEffects:machine)
        });
        var partial=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.4m))
        });
        Assert.Equal(ProcessingPlanStatus.PartiallyComputed,partial.Status);
        var product=Assert.IsType<ProcessedProductData>(partial.Product);
        Assert.Single(product.ProcessedPhenotype);
        Assert.Empty(product.EconomicEffects);
        var machinePlan=Assert.IsType<ProcessingMachineEffectPlan>(partial.MachineEffects);
        Assert.Equal(0m,machinePlan.ProcessingTimeReduction);
        Assert.Equal(0m,machinePlan.ProcessingOutputBonus);
        Assert.False(machinePlan.CrossDayTimeReductionExempt);
        // 没有匹配性状的遗传输入不产生伪造加工结果或载荷。
        var noTraits=B73TestSupport.Plan(ruleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Yield,0.2m))
        });
        Assert.Equal(ProcessingPlanStatus.NotComputable,noTraits.Status);
        Assert.Null(noTraits.Product);
        Assert.Null(noTraits.MachineEffects);
        Assert.All(noTraits.Outputs,output=>Assert.False(output.Computed));
        // 合法产品允许无加工表型与无经济效果（无遗传加成），但仍遵循完整契约。
        Assert.True(ProcessingProductCodec.TryCreateProduct("save-a","wine",Keg,"(O)398",
            B73TestSupport.GrapeSpecies,"Example.rule","r1",Array.Empty<ProcessingPhenotypeEntry>(),
            Array.Empty<ProcessingEconomicEffect>(),out var emptyProduct,out _));
        Assert.NotNull(emptyProduct);
        Assert.Empty(B73TestSupport.Decode(B73TestSupport.Encode(emptyProduct!)).Product!.ProcessedPhenotype);
    }

    [Fact]
    public void DefaultRulesCoverFourMachinesNineProductsAndDeclaredCoefficients()
    {
        var ruleSet=B73TestSupport.OfficialRuleSet();
        Assert.Equal(9,ruleSet.ProcessingRules.Count);
        Assert.Equal(new[]
        {
            ProcessingVanillaIds.DehydratorMachineId,ProcessingVanillaIds.KegMachineId,
            ProcessingVanillaIds.OilMakerMachineId,ProcessingVanillaIds.PreservesJarMachineId
        }.OrderBy(value=>value,StringComparer.Ordinal).ToArray(),
            ruleSet.ProcessingRules.SelectMany(rule=>rule.MachineIds).Distinct(StringComparer.Ordinal)
                .OrderBy(value=>value,StringComparer.Ordinal).ToArray());
        Assert.Equal(new[]
        {
            ProcessingVanillaIds.DriedFruitProductKind,ProcessingVanillaIds.DriedMushroomsProductKind,
            ProcessingVanillaIds.JellyProductKind,ProcessingVanillaIds.JuiceProductKind,
            ProcessingVanillaIds.OilProductKind,ProcessingVanillaIds.PickleProductKind,
            ProcessingVanillaIds.RaisinsProductKind,ProcessingVanillaIds.TruffleOilProductKind,
            ProcessingVanillaIds.WineProductKind
        }.OrderBy(value=>value,StringComparer.Ordinal).ToArray(),
            ruleSet.ProcessingRules.SelectMany(rule=>rule.ProductKinds).Distinct(StringComparer.Ordinal)
                .OrderBy(value=>value,StringComparer.Ordinal).ToArray());
        Assert.Equal("(O)348",ProcessingVanillaIds.ProductKindItemIds["wine"]);
        Assert.Equal("(O)350",ProcessingVanillaIds.ProductKindItemIds["juice"]);
        Assert.Equal("(O)344",ProcessingVanillaIds.ProductKindItemIds["jelly"]);
        Assert.Equal("(O)342",ProcessingVanillaIds.ProductKindItemIds["pickle"]);
        Assert.Equal("(O)247",ProcessingVanillaIds.ProductKindItemIds["oil"]);
        Assert.Equal("(O)432",ProcessingVanillaIds.ProductKindItemIds["truffle_oil"]);
        Assert.Equal("(O)DriedFruit",ProcessingVanillaIds.ProductKindItemIds["dried_fruit"]);
        Assert.Equal("(O)DriedMushrooms",ProcessingVanillaIds.ProductKindItemIds["dried_mushrooms"]);
        Assert.Equal("(O)Raisins",ProcessingVanillaIds.ProductKindItemIds["raisins"]);
        var expectedFactors=new Dictionary<string,(decimal Sweet,decimal Acid,decimal Aroma,decimal Spice)>
        {
            ["keg.wine"]=(0.75m,1.15m,1.25m,0.80m),
            ["keg.juice"]=(1.00m,1.00m,1.00m,0.90m),
            ["preserves_jar.jelly"]=(1.25m,0.90m,1.15m,0.85m),
            ["preserves_jar.pickle"]=(0.80m,1.25m,1.05m,1.20m),
            ["oil_maker.oil"]=(0.85m,0.85m,1.10m,0.90m),
            ["oil_maker.truffle_oil"]=(0.80m,0.90m,1.30m,0.95m),
            ["dehydrator.dried_fruit"]=(1.30m,1.10m,1.15m,0.90m),
            ["dehydrator.dried_mushrooms"]=(0.75m,0.85m,1.30m,1.10m),
            ["dehydrator.raisins"]=(1.35m,1.05m,1.15m,0.85m)
        };
        foreach(var rule in ruleSet.ProcessingRules)
        {
            string slug=rule.RuleId["StardewGenetics.Base.processing.rule.".Length..];
            var factor=expectedFactors[slug];
            Assert.Equal(factor.Sweet,rule.Outputs.Single(output=>output.EffectId==B73TestSupport.Sweetness).Factor);
            Assert.Equal(factor.Acid,rule.Outputs.Single(output=>output.EffectId==B73TestSupport.Acidity).Factor);
            Assert.Equal(factor.Aroma,rule.Outputs.Single(output=>output.EffectId==B73TestSupport.Aroma).Factor);
            Assert.Equal(factor.Spice,rule.Outputs.Single(output=>output.EffectId==B73TestSupport.Spiciness).Factor);
            Assert.All(rule.Outputs,output=>Assert.Contains(output.EffectId,B73TestSupport.KnownOfficial()));
            Assert.All(rule.Outputs.SelectMany(output=>output.Inputs),
                input=>Assert.Contains(input.EffectId,B73TestSupport.KnownOfficial()));
            Assert.Equal(3,rule.ProductEconomicEffects.Count);
            Assert.Equal(0.6m,rule.MachineEffects!.ProcessingTimeReduction!.Factor);
            Assert.Equal(0.5m,rule.MachineEffects.ProcessingOutputBonus!.Factor);
            Assert.Equal("1.0.0",rule.RuleRevision);
            foreach(var forbidden in new[]
                    {
                        "oil_content","firmness","water_content","dry_matter","flavor","umami","bitterness"
                    })
            {
                Assert.DoesNotContain(rule.Outputs,output=>output.EffectId.Contains(forbidden,
                    StringComparison.OrdinalIgnoreCase));
            }
        }
        foreach(var productKind in ProcessingVanillaIds.ProductKindItemIds.Keys)
        {
            var machine=ruleSet.ProcessingRules.First(rule=>rule.ProductKinds.Contains(productKind)).MachineIds[0];
            string itemId=productKind==ProcessingVanillaIds.RaisinsProductKind
                ?ProcessingVanillaIds.GrapeItemId:"(O)24";
            var input=B73TestSupport.Genetic(itemId,B73TestSupport.GrapeSpecies,5,
                (B73TestSupport.Sweetness,0.8m),(B73TestSupport.Acidity,0.4m),
                (B73TestSupport.Aroma,0.5m),(B73TestSupport.Spiciness,0.2m),
                (B73TestSupport.ProcessingBonus,0.25m),(B73TestSupport.Nutrition,1.2m),
                (B73TestSupport.Healing,1.15m));
            bool crossDay=machine==ProcessingVanillaIds.DehydratorMachineId;
            var plan=B73TestSupport.Plan(ruleSet,machine,productKind,new[]{input},crossDay);
            Assert.Equal(ProcessingPlanStatus.Computed,plan.Status);
            Assert.Equal(productKind,plan.Product!.ProductKind);
            Assert.Equal(machine,plan.Product.MachineId);
            Assert.Equal(7,plan.Product.ProcessedPhenotype.Count);
            Assert.Equal(3,plan.Product.EconomicEffects.Count);
            Assert.Equal(crossDay?0m:0.15m,plan.MachineEffects!.ProcessingTimeReduction);
            Assert.Equal(crossDay,plan.MachineEffects.CrossDayTimeReductionExempt);
            Assert.Equal(0.125m,plan.MachineEffects.ProcessingOutputBonus);
        }
    }

    [Fact]
    public void DefaultConversionAndEconomicCapsAndMachineSeparationAreDeterministic()
    {
        var official=B73TestSupport.OfficialRuleSet();
        var input=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,5,
            (B73TestSupport.Sweetness,0.8m),(B73TestSupport.Acidity,0.4m),
            (B73TestSupport.Aroma,0.5m),(B73TestSupport.Spiciness,0.2m),
            (B73TestSupport.ProcessingBonus,0.25m),(B73TestSupport.Nutrition,1.2m),
            (B73TestSupport.Healing,1.15m));
        var wine=B73TestSupport.Plan(official,Keg,"wine",new[]{input});
        Assert.Equal(ProcessingPlanStatus.Computed,wine.Status);
        var product=wine.Product!;
        Assert.Equal(0.6m,Value(product,B73TestSupport.Sweetness));
        Assert.Equal(0.46m,Value(product,B73TestSupport.Acidity));
        Assert.Equal(0.625m,Value(product,B73TestSupport.Aroma));
        Assert.Equal(0.16m,Value(product,B73TestSupport.Spiciness));
        Assert.Equal(0.25m,Value(product,B73TestSupport.ProcessingBonus));
        Assert.Equal(1.2m,Value(product,B73TestSupport.Nutrition));
        Assert.Equal(1.15m,Value(product,B73TestSupport.Healing));
        Assert.Equal(0.25m,Economic(product,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.15m,Economic(product,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.2m,Economic(product,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.15m,wine.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.125m,wine.MachineEffects.ProcessingOutputBonus);
        Assert.False(wine.MachineEffects.CrossDayTimeReductionExempt);
        string json=B73TestSupport.Encode(product);
        foreach(var persistedOnly in new[]
                {
                    "ProcessingTimeReduction","ProcessingOutputBonus","MachineEffects","CrossDay","Tiller","Artisan",
                    "Quality","FinalPrice","RecoveredHealth","RecoveredStamina"
                })
            Assert.DoesNotContain(persistedOnly,json,StringComparison.Ordinal);
        // 脱水机等隔夜完成机器不应用普通加工时间缩短，但加工产量一次性效果仍保留在计划中。
        var dehydrator=B73TestSupport.Plan(official,ProcessingVanillaIds.DehydratorMachineId,"dried_fruit",
            new[]{input},crossDay:true);
        Assert.Equal(0m,dehydrator.MachineEffects!.ProcessingTimeReduction);
        Assert.True(dehydrator.MachineEffects.CrossDayTimeReductionExempt);
        Assert.Equal(0.125m,dehydrator.MachineEffects.ProcessingOutputBonus);
        var dehydratorWithoutFlag=B73TestSupport.Plan(official,ProcessingVanillaIds.DehydratorMachineId,
            "dried_fruit",new[]{input});
        Assert.Equal(0m,dehydratorWithoutFlag.MachineEffects!.ProcessingTimeReduction);
        Assert.True(dehydratorWithoutFlag.MachineEffects.CrossDayTimeReductionExempt);
        Assert.Equal(B73TestSupport.Encode(dehydrator.Product!),
            B73TestSupport.Encode(dehydratorWithoutFlag.Product!));
        // 经济上限取官方与规则所属内容包上限的较严者，并拒绝负面/零加成写入参数。
        var capped=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.cap_test",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.DirectOutput(B73TestSupport.ProcessingBonus,min:0m,max:0.5m,
                        acceptedMin:0m,acceptedMax:0.5m),
                    B73TestSupport.DirectOutput(B73TestSupport.Nutrition,min:0.8m,max:1.5m,
                        acceptedMin:0.8m,acceptedMax:1.5m),
                    B73TestSupport.DirectOutput(B73TestSupport.Healing,min:0.8m,max:1.5m,
                        acceptedMin:0.8m,acceptedMax:1.5m)
                },
                economicEffects:new()
                {
                    new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                        SourceEffectId=B73TestSupport.ProcessingBonus,Factor=1m,Offset=0m},
                    new(){EffectId=ProcessingEconomicEffectIds.HealthRecoveryBonus,
                        SourceEffectId=B73TestSupport.Healing,Factor=1m,Offset=-1m},
                    new(){EffectId=ProcessingEconomicEffectIds.StaminaRecoveryBonus,
                        SourceEffectId=B73TestSupport.Nutrition,Factor=1m,Offset=-1m}
                },
                machineEffects:new()
                {
                    ProcessingTimeReduction=new()
                    {
                        SourceEffectId=B73TestSupport.ProcessingBonus,Factor=1m,Offset=0m
                    },
                    ProcessingOutputBonus=new()
                    {
                        SourceEffectId=B73TestSupport.ProcessingBonus,Factor=1m,Offset=0m
                    }
                })
        },mutateOfficial:pack=>{
                pack.EconomicEffects!.ProcessingTimeReductionCap=0.1m;
                pack.EconomicEffects.ProcessingOutputBonusCap=0.05m;
                pack.EconomicEffects.ProcessedSalePriceBonusCap=0.2m;
                pack.EconomicEffects.HealthRecoveryBonusCap=0.1m;
                pack.EconomicEffects.StaminaRecoveryBonusCap=0.15m;
            });
        var cappedInput=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
            (B73TestSupport.ProcessingBonus,0.5m),(B73TestSupport.Nutrition,1.5m),
            (B73TestSupport.Healing,1.5m));
        var cappedPlan=B73TestSupport.Plan(capped,Keg,"wine",new[]{cappedInput});
        Assert.Equal(0.2m,Economic(cappedPlan.Product!,ProcessingEconomicEffectIds.ProcessedSalePriceBonus));
        Assert.Equal(0.1m,Economic(cappedPlan.Product!,ProcessingEconomicEffectIds.HealthRecoveryBonus));
        Assert.Equal(0.15m,Economic(cappedPlan.Product!,ProcessingEconomicEffectIds.StaminaRecoveryBonus));
        Assert.Equal(0.1m,cappedPlan.MachineEffects!.ProcessingTimeReduction);
        Assert.Equal(0.05m,cappedPlan.MachineEffects.ProcessingOutputBonus);
        var negativeInput=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,
            (B73TestSupport.Nutrition,0.8m),(B73TestSupport.Healing,0.8m));
        var negative=B73TestSupport.Plan(capped,Keg,"wine",new[]{negativeInput});
        Assert.DoesNotContain(negative.Product!.EconomicEffects,
            effect=>effect.EffectId==ProcessingEconomicEffectIds.HealthRecoveryBonus);
        Assert.DoesNotContain(negative.Product.EconomicEffects,
            effect=>effect.EffectId==ProcessingEconomicEffectIds.StaminaRecoveryBonus);
        var officialEconomic=official.OfficialEconomicEffects!;
        Assert.Equal(0.30m,officialEconomic.ProcessingTimeReductionCap);
        Assert.Equal(0.25m,officialEconomic.ProcessingOutputBonusCap);
        Assert.Equal(0.50m,officialEconomic.ProcessedSalePriceBonusCap);
        Assert.Equal(0.50m,officialEconomic.HealthRecoveryBonusCap);
        Assert.Equal(0.50m,officialEconomic.StaminaRecoveryBonusCap);
        Assert.False(officialEconomic.ApplyProcessingTimeReductionToCrossDayMachines);
    }

    private static decimal Economic(ProcessedProductData product,string effectId)=>
        product.EconomicEffects.Single(effect=>effect.EffectId==effectId).Value;
}
