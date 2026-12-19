using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B73ProcessingContentAndEvaluationTests
{
    private const string Keg=ProcessingVanillaIds.KegMachineId;
    private const string Jar=ProcessingVanillaIds.PreservesJarMachineId;

    private static string Effect(string name)=>B73TestSupport.EffectPrefix+name;

    private static EvaluationContentValidationResult Validate(
        IReadOnlyDictionary<string,EvaluationContentPack> packs,IReadOnlyCollection<string>? known=null)=>
        EvaluationContentValidator.Validate(packs,known??B73TestSupport.KnownOfficial());

    private static EvaluationContentPack BasePackWith(Action<EvaluationContentPack>? mutate=null)
    {
        var pack=BaseEvaluationContent.DefaultPack();
        mutate?.Invoke(pack);
        return pack;
    }

    private static ProcessingRuleConfig CustomRule(string owner,string ruleId,decimal factor=1m,
        string[]? machines=null,string[]? productKinds=null,string revision="1.0.0",
        EvaluationRuleLayer? layer=EvaluationRuleLayer.SpeciesOrMachine)=>
        new()
        {
            RuleId=owner+".processing.rule."+ruleId,
            RuleRevision=revision,
            Layer=layer,
            MachineIds=(machines??new[]{Keg}).ToList(),
            SpeciesIds=new List<string>(),
            SourceItemIds=new List<string>(),
            Categories=new List<string>(),
            ProductKinds=(productKinds??new[]{"wine"}).ToList(),
            Outputs=new List<ProcessingOutputConfig>
            {
                B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,factor,0m,1m,
                    acceptedMin:0m,acceptedMax:1m)
            }
        };

    [Fact]
    public void OfficialProcessingContentContractDefaultsAndFingerprint()
    {
        string baseDir=B2TestSupport.BaseDirectory();
        var asset=BaseEvaluationContent.LoadAsset(baseDir);
        var validation=Validate(asset);
        Assert.Empty(validation.Diagnostics);
        Assert.True(validation.RuleSet.IsTrusted);
        var defaults=Validate(new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack()
        });
        Assert.Empty(defaults.Diagnostics);
        Assert.Equal(defaults.RuleSet.Fingerprint,validation.RuleSet.Fingerprint);
        // 保留既有评价规则、八项经济上限、品鉴四项感官。
        Assert.Equal(6,validation.RuleSet.Rules.Count);
        Assert.Equal(6,validation.RuleSet.UseIds.Count);
        Assert.Equal(new[]
        {
            B73TestSupport.Acidity,B73TestSupport.Aroma,B73TestSupport.Spiciness,B73TestSupport.Sweetness
        }.OrderBy(value=>value,StringComparer.Ordinal).ToArray(),
            validation.RuleSet.OfficialTastingSensoryEffectIds.ToArray());
        var economic=validation.RuleSet.OfficialEconomicEffects!;
        Assert.Equal(0.30m,economic.GrowthTimeReductionCap);
        Assert.Equal(0.50m,economic.HarvestQuantityBonusCap);
        Assert.Equal(0.50m,economic.RawSalePriceBonusCap);
        Assert.Equal(0.30m,economic.ProcessingTimeReductionCap);
        Assert.Equal(0.25m,economic.ProcessingOutputBonusCap);
        Assert.Equal(0.50m,economic.ProcessedSalePriceBonusCap);
        Assert.Equal(0.50m,economic.HealthRecoveryBonusCap);
        Assert.Equal(0.50m,economic.StaminaRecoveryBonusCap);
        Assert.False(economic.ApplyProcessingTimeReductionToCrossDayMachines);
        // ProcessingMappings 已从占位扩展为 Active 契约并包含 9 条默认规则。
        var contract=Assert.Single(validation.RuleSet.ProcessingContracts);
        Assert.Equal(B73TestSupport.Owner,contract.Key);
        Assert.Equal(BaseEvaluationContent.ProcessingContractVersion,contract.Value.ContractVersion);
        Assert.Equal(1,contract.Value.ContractVersion);
        Assert.Equal(BaseEvaluationContent.ProcessingActiveStatus,contract.Value.Status);
        Assert.Equal("Active",contract.Value.Status);
        Assert.Equal(9,contract.Value.RuleCount);
        Assert.Equal(9,validation.RuleSet.ProcessingRules.Count);
        Assert.All(validation.RuleSet.ProcessingRules,rule=>Assert.Equal("1.0.0",rule.RuleRevision));
        Assert.DoesNotContain(validation.RuleSet.ProcessingRules.SelectMany(rule=>rule.Outputs)
            .Select(output=>output.EffectId),effectId=>effectId is "StardewGenetics.Base.effect.oil_content"
                or "StardewGenetics.Base.effect.firmness" or "StardewGenetics.Base.effect.water_content");
        // 加工规则内容变化会改变规则集指纹，但保留既有评价/品鉴指纹一致性。
        var changed=BaseEvaluationContent.DefaultPack();
        var target=changed.ProcessingMappings!.Rules!.Single(rule=>
            rule.RuleId=="StardewGenetics.Base.processing.rule.keg.wine");
        target.Outputs!.Single(output=>output.EffectId==Effect("sweetness")).Factor=1.5m;
        var changedValidation=Validate(new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=changed
        });
        Assert.Empty(changedValidation.Diagnostics);
        Assert.NotEqual(validation.RuleSet.Fingerprint,changedValidation.RuleSet.Fingerprint);
        // 官方资产仍保持既有资源规模，未新增遗传性状/物种。
        var genetics=BaseOfficialContent.LoadAsset(baseDir)[BaseOfficialContent.OwnerId];
        Assert.Equal(60,genetics.Species.Count);
        Assert.Equal(16,genetics.Effects.Count);
        Assert.Equal(16,BaseOfficialContent.BaseEffectNames.Length);
        Assert.Equal(46,BaseOfficialContent.SpeciesSlugs.Length);
        Assert.Equal(14,BaseOfficialContent.WildSpeciesSlugs.Length);
        string json=File.ReadAllText(Path.Combine(baseDir,"assets","evaluation.json"));
        Assert.Contains("\"ContractVersion\": 1",json,StringComparison.Ordinal);
        Assert.Contains("\"Status\": \"Active\"",json,StringComparison.Ordinal);
        Assert.DoesNotContain("PendingB7.3A",json,StringComparison.Ordinal);
    }

    [Fact]
    public void RulePriorityFourLayersAndExplicitOverride()
    {
        static ProcessingRuleConfig LayerRule(string id,EvaluationRuleLayer? layer,decimal factor,
            string[]? machines=null,string[]? species=null,string[]? productKinds=null)=>new()
            {
                RuleId=B73TestSupport.Owner+".processing.rule."+id,
                RuleRevision="1.0.0",
                Layer=layer,
                MachineIds=machines?.ToList()??new List<string>(),
                ProductKinds=productKinds?.ToList()??new List<string>(),
                SpeciesIds=species?.ToList()??new List<string>(),
                Outputs=new List<ProcessingOutputConfig>
                {
                    B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,factor,0m,1m,
                        acceptedMin:0m,acceptedMax:1m)
                }
            };
        var set=B73TestSupport.BuildRuleSet(new[]
        {
            LayerRule("base",EvaluationRuleLayer.BaseDefault,1m),
            LayerRule("category",EvaluationRuleLayer.Category,2m,productKinds:new[]{"wine"}),
            LayerRule("species_machine",EvaluationRuleLayer.SpeciesOrMachine,3m,machines:new[]{Keg})
        });
        var input=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.1m));
        var speciesPlan=B73TestSupport.Plan(set,Keg,"wine",new[]{input});
        Assert.Equal(ProcessingPlanStatus.Computed,speciesPlan.Status);
        Assert.Equal(0.3m,speciesPlan.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        Assert.Equal(B73TestSupport.Owner+".processing.rule.species_machine",speciesPlan.Product.RuleId);
        var categoryPlan=B73TestSupport.Plan(set,Jar,"wine",new[]{input});
        Assert.Equal(0.2m,categoryPlan.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        Assert.Equal(B73TestSupport.Owner+".processing.rule.category",categoryPlan.Product.RuleId);
        var basePlan=B73TestSupport.Plan(set,Jar,"juice",new[]{input});
        Assert.Equal(0.1m,basePlan.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        Assert.Equal(B73TestSupport.Owner+".processing.rule.base",basePlan.Product.RuleId);
        // 层推断：按约束推断 Category / SpeciesOrMachine。
        var inferredLayerPack=B73TestSupport.ThirdPartyPack("Example.Inferred",
            processingRules:new[]
            {
                LayerRule("inferred_category",null,1m,productKinds:new[]{"wine"}),
                LayerRule("inferred_species",null,1m,species:new[]{B73TestSupport.GrapeSpecies})
            });
        var dict=new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),
            ["Example.Inferred"]=inferredLayerPack
        };
        inferredLayerPack.ProcessingMappings!.Rules![0].RuleId="Example.Inferred.processing.rule.inferred_category";
        inferredLayerPack.ProcessingMappings.Rules[1].RuleId="Example.Inferred.processing.rule.inferred_species";
        var inferredValidation=Validate(dict);
        Assert.Empty(inferredValidation.Diagnostics);
        Assert.Equal(EvaluationRuleLayer.Category,inferredValidation.RuleSet.ProcessingRules
            .Single(rule=>rule.RuleId.EndsWith(".inferred_category",StringComparison.Ordinal)).Layer);
        Assert.Equal(EvaluationRuleLayer.SpeciesOrMachine,inferredValidation.RuleSet.ProcessingRules
            .Single(rule=>rule.RuleId.EndsWith(".inferred_species",StringComparison.Ordinal)).Layer);
        // 玩家显式规则优先；关闭显式开关或规则不匹配时回落到低层。
        var explicitRule=B73TestSupport.BuildExplicitProcessingRule("explicit",
            new[]
            {
                B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,4m,0m,1m,acceptedMin:0m,acceptedMax:1m)
            },machines:new[]{Keg},productKinds:new[]{"wine"});
        var overridden=B73TestSupport.Plan(set,Keg,"wine",new[]{input},explicitRules:new[]{explicitRule});
        Assert.Equal(0.4m,overridden.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        Assert.Equal("StardewGenetics.Player.explicit",overridden.Product.RuleId);
        var disabled=B73TestSupport.Plan(set,Keg,"wine",new[]{input},explicitRules:new[]{explicitRule},
            allowExplicit:false);
        Assert.Equal(0.3m,disabled.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        var nonMatchingExplicit=B73TestSupport.BuildExplicitProcessingRule("explicit_other",
            new[]
            {
                B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,4m,0m,1m,acceptedMin:0m,acceptedMax:1m)
            },machines:new[]{Jar},productKinds:new[]{"wine"});
        Assert.Equal(0.3m,B73TestSupport.Plan(set,Keg,"wine",new[]{input},
            explicitRules:new[]{nonMatchingExplicit}).Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        // 非法显式规则（非 PlayerExplicit 层）整体拒绝且不产生加成。
        var invalidExplicit=explicitRule with {Layer=EvaluationRuleLayer.BaseDefault};
        var rejected=B73TestSupport.Plan(set,Keg,"wine",new[]{input},explicitRules:new[]{invalidExplicit});
        Assert.Equal(ProcessingPlanStatus.Invalid,rejected.Status);
        Assert.Null(rejected.Product);
        Assert.Contains(rejected.Diagnostics,message=>message.Contains("PlayerExplicit",StringComparison.Ordinal));
    }

    [Fact]
    public void SameLayerConflictDiagnosticAndEquivalentDedupeAreDeterministic()
    {
        const string machine="(BC)Custom";
        const string productKind="custom_product";
        var official=BaseEvaluationContent.DefaultPack();
        var packA=BasePackFor("Example.A",CustomRule("Example.A","x",1m,new[]{machine},new[]{productKind}));
        var packB=BasePackFor("Example.B",CustomRule("Example.B","x",2m,new[]{machine},new[]{productKind}));
        var first=Validate(new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [B73TestSupport.Owner]=official,["Example.A"]=packA,["Example.B"]=packB
        });
        var second=Validate(new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),["Example.B"]=packB,["Example.A"]=packA
        });
        Assert.Empty(first.Diagnostics);
        Assert.Empty(second.Diagnostics);
        Assert.Equal(first.RuleSet.Fingerprint,second.RuleSet.Fingerprint);
        var input=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.4m));
        var conflictA=B73TestSupport.Plan(first.RuleSet,machine,productKind,new[]{input});
        var conflictB=B73TestSupport.Plan(second.RuleSet,machine,productKind,new[]{input});
        Assert.Equal(ProcessingPlanStatus.Conflict,conflictA.Status);
        Assert.Equal(ProcessingPlanStatus.Conflict,conflictB.Status);
        Assert.Null(conflictA.Product);
        Assert.Null(conflictA.MachineEffects);
        Assert.Equal(conflictA.Diagnostics,conflictB.Diagnostics);
        string diagnostic=Assert.Single(conflictA.Diagnostics);
        Assert.Contains("Conflicting processing rules",diagnostic,StringComparison.Ordinal);
        Assert.True(diagnostic.IndexOf("Example.A/Example.A.processing.rule.x",StringComparison.Ordinal)<
            diagnostic.IndexOf("Example.B/Example.B.processing.rule.x",StringComparison.Ordinal));

        var equivalentA=BasePackFor("Example.A",CustomRule("Example.A","same",1m,new[]{machine},new[]{productKind}));
        var equivalentB=BasePackFor("Example.B",CustomRule("Example.B","same",1m,new[]{machine},new[]{productKind}));
        var dedupeFirst=Validate(new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),
            ["Example.B"]=equivalentB,["Example.A"]=equivalentA
        });
        var dedupeSecond=Validate(new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),
            ["Example.A"]=equivalentA,["Example.B"]=equivalentB
        });
        Assert.Empty(dedupeFirst.Diagnostics);
        Assert.Equal(dedupeFirst.RuleSet.Fingerprint,dedupeSecond.RuleSet.Fingerprint);
        var resolved= B73TestSupport.Plan(dedupeFirst.RuleSet,machine,productKind,new[]{input});
        Assert.Equal(ProcessingPlanStatus.Computed,resolved.Status);
        Assert.Equal("Example.A.processing.rule.same",resolved.Product!.RuleId);
        Assert.Contains(resolved.Diagnostics,message=>message.Contains("deduplicated",StringComparison.Ordinal));
        Assert.Contains(resolved.Diagnostics,message=>message.Contains("Example.B",StringComparison.Ordinal));
        Assert.Equal(0.4m,resolved.Product.ProcessedPhenotype.Single().Entry.NumericValue);
    }

    private static EvaluationContentPack BasePackFor(string owner,ProcessingRuleConfig processingRule)=>
        B73TestSupport.ThirdPartyPack(owner,processingRules:new[]{processingRule});

    [Fact]
    public void ThirdPartyCustomEffectsProductKindsAndMachinesAreValidated()
    {
        const string umami="Example.Pack.effect.umami";
        const string richness="Example.Pack.effect.richness";
        const string machine="(BC)ExampleMachine";
        const string productKind="Example.Pack.product.kombucha";
        var known=B73TestSupport.KnownWith(umami,richness);
        var rule=new ProcessingRuleConfig
        {
            RuleId="Example.Pack.processing.rule.kombucha",
            RuleRevision="1.2.3",
            Layer=EvaluationRuleLayer.SpeciesOrMachine,
            MachineIds=new List<string>{machine},
            ProductKinds=new List<string>{productKind},
            Outputs=new List<ProcessingOutputConfig>
            {
                new()
                {
                    EffectId=umami,Operation=ProcessingOutputOperation.Direct,
                    Inputs=new(){B73TestSupport.Input(umami,EvaluationMissingPolicy.Optional,1m,0m,1m)},
                    Minimum=0m,Maximum=1m
                },
                new()
                {
                    EffectId=richness,Operation=ProcessingOutputOperation.Linear,
                    Inputs=new(){B73TestSupport.Input(umami,EvaluationMissingPolicy.Optional,1m,0m,1m)},
                    Factor=0.5m,Offset=0.25m,Minimum=0m,Maximum=1m
                }
            }
        };
        var pack=B73TestSupport.ThirdPartyPack("Example.Pack",processingRules:new[]{rule});
        var validation=Validate(new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),["Example.Pack"]=pack
        },known);
        Assert.Empty(validation.Diagnostics);
        Assert.Contains("Example.Pack",validation.ValidOwners);
        Assert.Contains(validation.RuleSet.ProcessingRules,item=>item.RuleId==rule.RuleId);
        var input=B73TestSupport.Genetic("(O)ExampleFruit","Example.Pack.species.kiwi",1,(umami,0.6m));
        var plan=B73TestSupport.Plan(validation.RuleSet,machine,productKind,new[]{input});
        Assert.Equal(ProcessingPlanStatus.Computed,plan.Status);
        var product=plan.Product!;
        Assert.Equal(productKind,product.ProductKind);
        Assert.Equal(machine,product.MachineId);
        Assert.Equal("1.2.3",product.RuleRevision);
        Assert.Equal(0.6m,product.ProcessedPhenotype.Single(item=>item.EffectId==umami).Entry.NumericValue);
        Assert.Equal(0.55m,product.ProcessedPhenotype.Single(item=>item.EffectId==richness).Entry.NumericValue);
        var decoded=B73TestSupport.Decode(B73TestSupport.Encode(product));
        Assert.Equal(umami,decoded.Product!.ProcessedPhenotype.Single(item=>item.EffectId==umami).EffectId);
        // 未注册效果引用被拒绝并隔离整包。
        var unknownRule=CustomRule("Example.Unknown","unknown",1m,new[]{machine},new[]{productKind});
        unknownRule.RuleId="Example.Unknown.processing.rule.unknown";
        var unknownOutput=unknownRule.Outputs!.Single();
        unknownOutput.EffectId="Example.Unknown.effect.not_registered";
        unknownOutput.Inputs!.Single().EffectId="Example.Unknown.effect.not_registered";
        var unknownPack=BasePackFor("Example.Unknown",unknownRule);
        var rejected=Validate(new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),["Example.Unknown"]=unknownPack
        });
        Assert.NotEmpty(rejected.Diagnostics);
        Assert.DoesNotContain("Example.Unknown",rejected.ValidOwners);
        Assert.DoesNotContain(rejected.RuleSet.ProcessingRules,item=>item.OwnerId=="Example.Unknown");
        Assert.Contains(rejected.Diagnostics,message=>message.Contains("unknown effect",StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void MalformedProcessingMappingsAreIsolatedWithDeterministicDiagnostics()
    {
        const string owner="Example.Bad";
        ProcessingRuleConfig ValidRule()=>CustomRule(owner,"valid",1m,new[]{Keg},new[]{"wine"});
        EvaluationContentPack Pack(Action<EvaluationProcessingMappingsConfig>? mappings=null,
            Action<ProcessingRuleConfig>? rule=null,Action<EvaluationContentPack>? pack=null)
        {
            var config=ValidRule();
            rule?.Invoke(config);
            var content=B73TestSupport.ThirdPartyPack(owner,processingRules:new[]{config});
            mappings?.Invoke(content.ProcessingMappings!);
            pack?.Invoke(content);
            return content;
        }
        var cases=new List<(string Name,EvaluationContentPack Pack)>();
        cases.Add(("contract-version",Pack(m=>m.ContractVersion=2)));
        cases.Add(("contract-status",Pack(m=>m.Status="PendingB7.3A")));
        cases.Add(("rules-null",Pack(m=>m.Rules=null)));
        cases.Add(("rules-empty",Pack(m=>m.Rules=new List<ProcessingRuleConfig>())));
        cases.Add(("legacy-rules",Pack(m=>{m.ContractVersion=0;m.Status="PendingB7.3A";})));
        cases.Add(("legacy-status",Pack(m=>{m.ContractVersion=0;m.Status="Active";m.Rules=new();})));
        cases.Add(("mappings-unknown",Pack(m=>m.Additional=new Dictionary<string,JsonElement>
        {
            ["Bogus"]=JsonDocument.Parse("1").RootElement.Clone()
        })));
        cases.Add(("rule-null",Pack(m=>m.Rules=new List<ProcessingRuleConfig>{null!})));
        cases.Add(("rule-unknown",Pack(rule:r=>r.Additional=new Dictionary<string,JsonElement>
        {
            ["Bogus"]=JsonDocument.Parse("1").RootElement.Clone()
        })));
        cases.Add(("rule-id-empty",Pack(rule:r=>r.RuleId="")));
        cases.Add(("rule-id-namespace",Pack(rule:r=>r.RuleId="Other.processing.rule.x")));
        cases.Add(("rule-duplicate-id",Pack(m=>m.Rules!.Add(ValidRule()))));
        cases.Add(("rule-revision",Pack(rule:r=>r.RuleRevision="bad revision")));
        cases.Add(("player-explicit-layer",Pack(rule:r=>{r.Layer=EvaluationRuleLayer.PlayerExplicit;r.MachineIds=new();r.ProductKinds=new();})));
        cases.Add(("category-machine",Pack(rule:r=>r.Layer=EvaluationRuleLayer.Category)));
        cases.Add(("species-without-constraint",Pack(rule:r=>{r.Layer=EvaluationRuleLayer.SpeciesOrMachine;r.MachineIds=new();r.ProductKinds=new();})));
        cases.Add(("outputs-null",Pack(rule:r=>r.Outputs=null)));
        cases.Add(("output-null",Pack(rule:r=>r.Outputs=new List<ProcessingOutputConfig>{null!})));
        cases.Add(("output-unknown-effect",Pack(rule:r=>r.Outputs![0].EffectId="Unknown.effect")));
        cases.Add(("output-duplicate-effect",Pack(rule:r=>r.Outputs!.Add(B73TestSupport.ScaleOutput(
            B73TestSupport.Sweetness,2m,0m,1m,acceptedMin:0m,acceptedMax:1m)))));
        cases.Add(("output-unknown-field",Pack(rule:r=>r.Outputs![0].Additional=new Dictionary<string,JsonElement>
        {
            ["Bogus"]=JsonDocument.Parse("1").RootElement.Clone()
        })));
        cases.Add(("operation-invalid",Pack(rule:r=>r.Outputs![0].Operation=(ProcessingOutputOperation)99)));
        cases.Add(("direct-factor",Pack(rule:r=>
        {
            r.Outputs![0].Operation=ProcessingOutputOperation.Direct;
            r.Outputs[0].Factor=1m;
            r.Outputs[0].Minimum=0m;r.Outputs[0].Maximum=1m;
        })));
        cases.Add(("direct-single-bound",Pack(rule:r=>
        {
            r.Outputs![0].Operation=ProcessingOutputOperation.Direct;
            r.Outputs[0].Factor=null;r.Outputs[0].Minimum=0m;r.Outputs[0].Maximum=null;
        })));
        cases.Add(("scale-factor-zero",Pack(rule:r=>r.Outputs![0].Factor=0m)));
        cases.Add(("scale-missing-max",Pack(rule:r=>r.Outputs![0].Maximum=null)));
        cases.Add(("linear-missing-offset",Pack(rule:r=>
        {
            r.Outputs![0].Operation=ProcessingOutputOperation.Linear;
            r.Outputs[0].Offset=null;
        })));
        cases.Add(("rangemap-bad-range",Pack(rule:r=>
        {
            r.Outputs![0].Operation=ProcessingOutputOperation.RangeMap;
            r.Outputs[0].Factor=null;
            r.Outputs[0].InputMinimum=1m;r.Outputs[0].InputMaximum=0m;
        })));
        cases.Add(("combine-single-input",Pack(rule:r=>
        {
            r.Outputs![0].Operation=ProcessingOutputOperation.WeightedCombine;
            r.Outputs[0].Factor=null;
        })));
        cases.Add(("combine-duplicate-input",Pack(rule:r=>
        {
            r.Outputs![0].Operation=ProcessingOutputOperation.WeightedCombine;
            r.Outputs[0].Factor=null;
            r.Outputs[0].Inputs=new List<ProcessingInputConfig>
            {
                B73TestSupport.Input(B73TestSupport.Sweetness),B73TestSupport.Input(B73TestSupport.Sweetness)
            };
        })));
        cases.Add(("input-null",Pack(rule:r=>r.Outputs![0].Inputs=new List<ProcessingInputConfig>{null!})));
        cases.Add(("input-unknown-effect",Pack(rule:r=>
        {
            r.Outputs![0].Inputs![0].EffectId="Unknown.effect";
        })));
        cases.Add(("input-weight-zero",Pack(rule:r=>r.Outputs![0].Inputs![0].Weight=0m)));
        cases.Add(("input-missing-null",Pack(rule:r=>r.Outputs![0].Inputs![0].Missing=null)));
        cases.Add(("input-accepted-range",Pack(rule:r=>
        {
            r.Outputs![0].Inputs![0].AcceptedMinimum=0.8m;
            r.Outputs[0].Inputs![0].AcceptedMaximum=0.2m;
        })));
        cases.Add(("input-unknown-field",Pack(rule:r=>r.Outputs![0].Inputs![0].Additional=
            new Dictionary<string,JsonElement>
            {
                ["Bogus"]=JsonDocument.Parse("1").RootElement.Clone()
            })));
        cases.Add(("economic-unknown",Pack(rule:r=>r.ProductEconomicEffects=new List<ProcessingProductEconomicEffectConfig>
        {
            new(){EffectId="Example.Bad.economic.unknown",SourceEffectId=B73TestSupport.Sweetness,Factor=1m,Offset=0m}
        })));
        cases.Add(("economic-source",Pack(rule:r=>r.ProductEconomicEffects=new List<ProcessingProductEconomicEffectConfig>
        {
            new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                SourceEffectId=B73TestSupport.Aroma,Factor=1m,Offset=0m}
        })));
        cases.Add(("economic-duplicate",Pack(rule:r=>r.ProductEconomicEffects=new List<ProcessingProductEconomicEffectConfig>
        {
            new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                SourceEffectId=B73TestSupport.Sweetness,Factor=1m,Offset=0m},
            new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                SourceEffectId=B73TestSupport.Sweetness,Factor=1m,Offset=0m}
        })));
        cases.Add(("economic-factor-missing",Pack(rule:r=>r.ProductEconomicEffects=new List<ProcessingProductEconomicEffectConfig>
        {
            new(){EffectId=ProcessingEconomicEffectIds.ProcessedSalePriceBonus,
                SourceEffectId=B73TestSupport.Sweetness,Factor=null,Offset=0m}
        })));
        cases.Add(("machine-source",Pack(rule:r=>r.MachineEffects=new ProcessingMachineEffectsConfig
        {
            ProcessingTimeReduction=new(){SourceEffectId=B73TestSupport.Aroma,Factor=1m,Offset=0m}
        })));
        cases.Add(("machine-unknown-field",Pack(rule:r=>r.MachineEffects=new ProcessingMachineEffectsConfig
        {
            Additional=new Dictionary<string,JsonElement>
            {
                ["Bogus"]=JsonDocument.Parse("1").RootElement.Clone()
            }
        })));
        cases.Add(("machine-binding-unknown-field",Pack(rule:r=>r.MachineEffects=new ProcessingMachineEffectsConfig
        {
            ProcessingOutputBonus=new()
            {
                SourceEffectId=B73TestSupport.Sweetness,Factor=1m,Offset=0m,
                Additional=new Dictionary<string,JsonElement>
                {
                    ["Bogus"]=JsonDocument.Parse("1").RootElement.Clone()
                }
            }
        })));
        cases.Add(("too-many-outputs",Pack(rule:r=>
        {
            r.Outputs=Enumerable.Range(0,17).Select(_=>B73TestSupport.ScaleOutput(
                B73TestSupport.Sweetness,1m,0m,1m,acceptedMin:0m,acceptedMax:1m)).ToList();
        })));
        var tooManyRules=B73TestSupport.ThirdPartyPack(owner,processingRules:Enumerable.Range(0,129)
            .Select(index=>CustomRule(owner,"r"+index,1m,new[]{Keg},new[]{"wine"})).ToArray());
        cases.Add(("too-many-rules",tooManyRules));
        foreach(var (name,pack) in cases)
        {
            var validation=Validate(new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
            {
                [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),[owner]=pack
            });
            Assert.NotEmpty(validation.Diagnostics);
            Assert.DoesNotContain(owner,validation.ValidOwners);
            Assert.DoesNotContain(validation.RuleSet.ProcessingRules,rule=>rule.OwnerId==owner);
            Assert.Contains(validation.Diagnostics,message=>message.Contains(owner,StringComparison.Ordinal));
            Assert.Contains(B73TestSupport.Owner,validation.ValidOwners);
            Assert.Equal(9,validation.RuleSet.ProcessingRules.Count(rule=>rule.OwnerId==B73TestSupport.Owner));
            // 非法内容包不得影响官方规则集可信度和既有评价规则。
            Assert.True(validation.RuleSet.IsTrusted);
            Assert.NotEqual(name,string.Empty);
            var reversed=Validate(new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
            {
                [owner]=pack,[B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack()
            });
            Assert.Equal(validation.Diagnostics,reversed.Diagnostics);
            Assert.Equal(validation.RuleSet.Fingerprint,reversed.RuleSet.Fingerprint);
        }
    }

    [Fact]
    public void LegacyPlaceholderAndOldContentPacksKeepEvaluationAndTasting()
    {
        // B7.1 旧官方内容（ProcessingMappings 仍为 v0 占位）继续有效，评价/品鉴/经济契约不丢失。
        var oldOfficial=BaseEvaluationContent.DefaultPack();
        oldOfficial.ProcessingMappings=BaseProcessingContent.LegacyPlaceholderConfig();
        var oldValidation=Validate(new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=oldOfficial
        });
        Assert.Empty(oldValidation.Diagnostics);
        Assert.True(oldValidation.RuleSet.IsTrusted);
        Assert.Empty(oldValidation.RuleSet.ProcessingRules);
        var oldContract=Assert.Single(oldValidation.RuleSet.ProcessingContracts);
        Assert.Equal(0,oldContract.Value.ContractVersion);
        Assert.Equal("PendingB7.3A",oldContract.Value.Status);
        Assert.Equal(0,oldContract.Value.RuleCount);
        Assert.Equal(6,oldValidation.RuleSet.Rules.Count);
        Assert.Equal(4,oldValidation.RuleSet.OfficialTastingSensoryEffectIds.Count);
        Assert.NotNull(oldValidation.RuleSet.OfficialEconomicEffects);
        var legacyService=new EvaluationService(()=>oldValidation.RuleSet);
        var evaluation=legacyService.EvaluateAuthoritative(
            EvaluationSubject.RawMaterial(B73TestSupport.ParsnipSpecies,"(O)24","crop"),
            EvaluationPhenotypeInput.Trusted(new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal)
            {
                [B73TestSupport.Yield]=PhenotypeEntry.Numeric(0.3m),
                [B73TestSupport.Growth]=PhenotypeEntry.Numeric(1.15m)
            }),new EvaluationContext(BaseEvaluationContent.ProductionUseId,EvaluationAuthority.LocalAuthoritative,
                2,"save-a",false));
        Assert.Equal(EvaluationStatus.Evaluated,evaluation.Status);
        Assert.Equal(5000,evaluation.RawScoreFixed);
        var legacyPlan=B73TestSupport.Plan(oldValidation.RuleSet,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.4m))
        });
        Assert.Equal(ProcessingPlanStatus.NotApplicable,legacyPlan.Status);
        Assert.Null(legacyPlan.Product);

        // 旧第三方占位配置/无 ProcessingMappings 的旧内容包保留评价与品鉴能力。
        var legacyThirdParty=B73TestSupport.ThirdPartyPack("Example.Old",
            rules:new[]
            {
                B73TestSupport.EvalRule("Example.Old.rule.old","Example.Old.use.old",
                    EvaluationRuleLayer.BaseDefault,
                    new[]{B73TestSupport.Criterion(B73TestSupport.Yield,1m,
                        EvaluationMissingPolicy.Required,B73TestSupport.Threshold(7000))})
            },
            mappings:BaseProcessingContent.LegacyPlaceholderConfig(),
            sensory:new[]{B73TestSupport.Aroma});
        var plainThirdParty=B73TestSupport.ThirdPartyPack("Example.Plain",
            rules:new[]
            {
                B73TestSupport.EvalRule("Example.Plain.rule.old","Example.Plain.use.old",
                    EvaluationRuleLayer.BaseDefault,
                    new[]{B73TestSupport.Criterion(B73TestSupport.Yield,1m,
                        EvaluationMissingPolicy.Required,B73TestSupport.Threshold(6000))})
            },
            sensory:new[]{B73TestSupport.Sweetness});
        var combined=Validate(new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),
            ["Example.Old"]=legacyThirdParty,
            ["Example.Plain"]=plainThirdParty
        });
        Assert.Empty(combined.Diagnostics);
        Assert.Contains("Example.Old",combined.ValidOwners);
        Assert.Contains("Example.Plain",combined.ValidOwners);
        Assert.Contains(B73TestSupport.Aroma,combined.RuleSet.TastingSensoryEffectIds);
        Assert.Contains(B73TestSupport.Sweetness,combined.RuleSet.TastingSensoryEffectIds);
        var combinedService=new EvaluationService(()=>combined.RuleSet);
        var oldResult=combinedService.EvaluateAuthoritative(
            EvaluationSubject.RawMaterial(B73TestSupport.ParsnipSpecies,"(O)24","crop"),
            EvaluationPhenotypeInput.Trusted(new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal)
            {
                [B73TestSupport.Yield]=PhenotypeEntry.Numeric(0.3m)
            }),new EvaluationContext("Example.Old.use.old",EvaluationAuthority.LocalAuthoritative,2,"save-a",false));
        Assert.Equal(EvaluationStatus.Evaluated,oldResult.Status);
        Assert.Equal(7000,oldResult.RawScoreFixed);
        var plainResult=combinedService.EvaluateAuthoritative(
            EvaluationSubject.RawMaterial(B73TestSupport.ParsnipSpecies,"(O)24","crop"),
            EvaluationPhenotypeInput.Trusted(new Dictionary<string,PhenotypeEntry>(StringComparer.Ordinal)
            {
                [B73TestSupport.Yield]=PhenotypeEntry.Numeric(0.3m)
            }),new EvaluationContext("Example.Plain.use.old",EvaluationAuthority.LocalAuthoritative,2,"save-a",false));
        Assert.Equal(6000,plainResult.RawScoreFixed);
        // 旧占位若声明 Rules 或状态错误仍拒绝。
        var legacyWithRules=BasePackFor("Example.BadLegacy",CustomRule("Example.BadLegacy","x"));
        legacyWithRules.ProcessingMappings!.ContractVersion=0;
        legacyWithRules.ProcessingMappings.Status="PendingB7.3A";
        var rejected=Validate(new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),["Example.BadLegacy"]=legacyWithRules
        });
        Assert.NotEmpty(rejected.Diagnostics);
        Assert.DoesNotContain("Example.BadLegacy",rejected.ValidOwners);
    }

    [Fact]
    public void ContentPatcherFinalAssetEditsAndProviderCacheInvalidation()
    {
        string baseDir=B2TestSupport.BaseDirectory();
        var edited=BaseEvaluationContent.LoadAsset(baseDir);
        var wineRule=edited[B73TestSupport.Owner].ProcessingMappings!.Rules!.Single(rule=>
            rule.RuleId=="StardewGenetics.Base.processing.rule.keg.wine");
        wineRule.Outputs!.Single(output=>output.EffectId==Effect("sweetness")).Factor=1.5m;
        var cpPack=B73TestSupport.ThirdPartyPack("Example.CP",
            rules:new[]
            {
                B73TestSupport.EvalRule("Example.CP.rule.only","Example.CP.use.only",
                    EvaluationRuleLayer.BaseDefault,
                    new[]{B73TestSupport.Criterion(B73TestSupport.Yield,1m,
                        EvaluationMissingPolicy.Required,B73TestSupport.Threshold(9100))})
            },
            processingRules:new[]
            {
                CustomRule("Example.CP","patched",2m,new[]{"(BC)Patched"},new[]{"patched_product"})
            });
        edited["Example.CP"]=cpPack;
        string serialized=BaseEvaluationContent.SerializeAsset(edited);
        var reparsed=BaseEvaluationContent.ParseFinalAsset(serialized);
        var validation=Validate(reparsed);
        Assert.Empty(validation.Diagnostics);
        Assert.Contains("Example.CP",validation.ValidOwners);
        var input=B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.4m));
        var patchedWine=B73TestSupport.Plan(validation.RuleSet,Keg,"wine",new[]{input});
        Assert.Equal(0.6m,patchedWine.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        var patchedCustom=B73TestSupport.Plan(validation.RuleSet,"(BC)Patched","patched_product",new[]{input});
        Assert.Equal(ProcessingPlanStatus.Computed,patchedCustom.Status);
        Assert.Equal(0.8m,patchedCustom.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        // 磁盘官方资产不被 CP 模拟编辑修改。
        var fresh=BaseEvaluationContent.LoadAsset(baseDir);
        var originalRule=fresh[B73TestSupport.Owner].ProcessingMappings!.Rules!.Single(rule=>
            rule.RuleId=="StardewGenetics.Base.processing.rule.keg.wine");
        Assert.Equal(0.75m,originalRule.Outputs!.Single(output=>output.EffectId==Effect("sweetness")).Factor);
        Assert.DoesNotContain("Example.CP",fresh.Keys);
        Assert.DoesNotContain("Example.CP",File.ReadAllText(Path.Combine(baseDir,"assets","evaluation.json")),
            StringComparison.Ordinal);
        // Provider 缓存/失效重载：规则更新后规则集指纹变化，新计划采用新系数。
        int loads=0;
        bool updated=false;
        var warnings=new List<string>();
        var provider=new EvaluationContentProvider(()=>
        {
            loads++;
            var pack=BaseEvaluationContent.DefaultPack();
            var rule=pack.ProcessingMappings!.Rules!.Single(item=>
                item.RuleId=="StardewGenetics.Base.processing.rule.keg.wine");
            rule.Outputs!.Single(output=>output.EffectId==Effect("sweetness")).Factor=updated?2m:1m;
            return new Dictionary<string,EvaluationContentPack>{[B73TestSupport.Owner]=pack};
        },()=>B73TestSupport.KnownOfficial(),warnings.Add);
        var first=provider.GetRuleSet();
        Assert.True(first.IsTrusted);
        Assert.True(provider.IsCached);
        Assert.Same(first,provider.GetRuleSet());
        Assert.Equal(1,loads);
        var planOnce=B73TestSupport.Plan(first,Keg,"wine",new[]{input});
        Assert.Equal(0.4m,planOnce.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        updated=true;
        var cached=provider.GetRuleSet();
        Assert.Same(first,cached);
        Assert.Equal(1,loads);
        Assert.True(provider.Invalidate());
        Assert.False(provider.IsCached);
        var reloaded=provider.GetRuleSet();
        Assert.Equal(2,loads);
        Assert.NotEqual(first.Fingerprint,reloaded.Fingerprint);
        var planTwice=B73TestSupport.Plan(reloaded,Keg,"wine",new[]{input});
        Assert.Equal(0.8m,planTwice.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        Assert.Contains(planOnce.Product.IntegrityFingerprint,planOnce.Product.IntegrityFingerprint);
        Assert.NotEqual(planOnce.Product.IntegrityFingerprint,planTwice.Product.IntegrityFingerprint);
        Assert.Empty(warnings);
    }

    [Fact]
    public void OfficialDefaultFallbackIncludesDefaultProcessingRules()
    {
        var warnings=new List<string>();
        var provider=new EvaluationContentProvider(
            ()=>throw new InvalidOperationException("asset unavailable"),
            ()=>B73TestSupport.KnownOfficial(),warnings.Add);
        var rules=provider.GetRuleSet();
        Assert.True(rules.IsTrusted);
        Assert.Equal(9,rules.ProcessingRules.Count);
        var contract=Assert.Single(rules.ProcessingContracts);
        Assert.Equal(1,contract.Value.ContractVersion);
        Assert.Equal("Active",contract.Value.Status);
        Assert.Equal(9,contract.Value.RuleCount);
        Assert.Contains(warnings,message=>message.Contains("built-in official default",StringComparison.Ordinal));
        var plan=B73TestSupport.Plan(rules,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.4m))
        });
        Assert.Equal(ProcessingPlanStatus.PartiallyComputed,plan.Status);
        Assert.Equal(0.3m,plan.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
    }

    [Fact]
    public void RuleUpdateDoesNotRewriteHistoricalProductAndCurrentEvaluationReevaluates()
    {
        string useId="StardewGenetics.Base.use.processed_eval";
        EvaluationRuleSet Build(bool revised)
        {
            var processing=B73TestSupport.Rule("StardewGenetics.Base.processing.rule.historical",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]
                {
                    B73TestSupport.ScaleOutput(B73TestSupport.Sweetness,revised?2m:1m,0m,1m,
                        acceptedMin:0m,acceptedMax:1m)
                },revision:revised?"r2":"r1");
            return B73TestSupport.BuildRuleSet(new[]{processing},mutateOfficial:pack=>
            {
                pack.Rules!.Add(B73TestSupport.EvalRule("StardewGenetics.Base.rule.processed_eval",useId,
                    EvaluationRuleLayer.BaseDefault,
                    new[]
                    {
                        B73TestSupport.Criterion(B73TestSupport.Sweetness,1m,EvaluationMissingPolicy.Required,
                            B73TestSupport.Positive(0m,revised?0.5m:1m))
                    },kinds:new[]{EvaluationSubjectKind.ProcessedProduct}));
            });
        }
        var rulesA=Build(false);
        var rulesB=Build(true);
        Assert.NotEqual(rulesA.Fingerprint,rulesB.Fingerprint);
        var historyService=new ProcessingEvaluationHistory(rulesA);
        var context=new EvaluationContext(useId,EvaluationAuthority.LocalAuthoritative,2,"save-a",false);
        var planA=B73TestSupport.Plan(rulesA,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.4m))
        });
        var productA=planA.Product!;
        Assert.Equal(0.4m,productA.ProcessedPhenotype.Single().Entry.NumericValue);
        Assert.Equal("r1",productA.RuleRevision);
        string historicalJson=B73TestSupport.Encode(productA);
        var historicalDecoded=B73TestSupport.Decode(historicalJson);
        var serviceA=new EvaluationService(()=>historyService.Current);
        var before=ProcessingEvaluationAdapter.EvaluateAuthoritative(serviceA,historicalDecoded,context);
        Assert.Equal(EvaluationStatus.Evaluated,before.Status);
        Assert.Equal(4000,before.RawScoreFixed);
        // 规则更新：历史产品表型与版本保持不变；新计划采用新规则。
        historyService.Current=rulesB;
        var planB=B73TestSupport.Plan(historyService.Current,Keg,"wine",new[]
        {
            B73TestSupport.Genetic("(O)398",B73TestSupport.GrapeSpecies,1,(B73TestSupport.Sweetness,0.4m))
        });
        var productB=planB.Product!;
        Assert.Equal(0.8m,productB.ProcessedPhenotype.Single().Entry.NumericValue);
        Assert.Equal("r2",productB.RuleRevision);
        Assert.Equal(historicalJson,B73TestSupport.Encode(historicalDecoded.Product!));
        Assert.Equal(0.4m,historicalDecoded.Product!.ProcessedPhenotype.Single().Entry.NumericValue);
        Assert.Equal("r1",historicalDecoded.Product.RuleRevision);
        Assert.True(ProcessingProductCodec.TryValidateProduct(historicalDecoded.Product,"save-a",out _));
        // 当前评价规则对历史产品重新评价：使用历史持久化表型（0.4），按新曲线得到 8000。
        var after=ProcessingEvaluationAdapter.EvaluateAuthoritative(serviceA,historicalDecoded,context);
        Assert.Equal(EvaluationStatus.Evaluated,after.Status);
        Assert.Equal(8000,after.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Excellent,after.Grade);
        Assert.NotEqual(before.RulesFingerprint,after.RulesFingerprint);
        Assert.Equal(historicalJson,B73TestSupport.Encode(historicalDecoded.Product));
        // 评价不查询原材料身份/数据库，不修改历史加工表型或产品经济效果参数。
        Assert.Equal(0.4m,historicalDecoded.Product.ProcessedPhenotype.Single().Entry.NumericValue);
        Assert.Empty(historicalDecoded.Product.EconomicEffects);
        Assert.Equal(historicalJson,B73TestSupport.Encode(historicalDecoded.Product));
    }

    private sealed class ProcessingEvaluationHistory
    {
        internal ProcessingEvaluationHistory(EvaluationRuleSet current)=>Current=current;
        internal EvaluationRuleSet Current {get;set;}
    }

    [Fact]
    public void StackEquivalentProductsEvaluateIdenticallyRegardlessOfSourceSummary()
    {
        string useId="StardewGenetics.Base.use.processed_consistency";
        var rules=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.consistency",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]{B73TestSupport.DirectOutput(B73TestSupport.Sweetness,min:0m,max:1m)})
        },mutateOfficial:pack=>
        {
            pack.Rules!.Add(B73TestSupport.EvalRule("StardewGenetics.Base.rule.processed_source",useId,
                EvaluationRuleLayer.SpeciesOrMachine,
                new[]{B73TestSupport.Criterion(B73TestSupport.Sweetness,1m,EvaluationMissingPolicy.Required,
                    B73TestSupport.Threshold(1000))},
                species:new[]{B73TestSupport.GrapeSpecies},kinds:new[]{EvaluationSubjectKind.ProcessedProduct}));
            pack.Rules.Add(B73TestSupport.EvalRule("StardewGenetics.Base.rule.processed_base",useId,
                EvaluationRuleLayer.BaseDefault,
                new[]{B73TestSupport.Criterion(B73TestSupport.Sweetness,1m,EvaluationMissingPolicy.Required,
                    B73TestSupport.Positive(0m,1m))},
                kinds:new[]{EvaluationSubjectKind.ProcessedProduct}));
        });
        var productLeft=B73TestSupport.Product(saveId:"save-a",productKind:"wine",machineId:Keg,
            sourceItem:"(O)398",species:B73TestSupport.GrapeSpecies,
            ruleId:"StardewGenetics.Base.processing.rule.keg.wine",ruleRevision:"1.0.0",
            phenotype:new[]{(B73TestSupport.Sweetness,0.4m)},
            economics:new[]{(ProcessingEconomicEffectIds.ProcessedSalePriceBonus,0.25m)});
        var productRight=B73TestSupport.Product(saveId:"save-a",productKind:"wine",
            machineId:ProcessingVanillaIds.PreservesJarMachineId,sourceItem:"(O)400",
            species:B73TestSupport.StrawberrySpecies,ruleId:"Example.Other.rule",ruleRevision:"9.0.0",
            phenotype:new[]{(B73TestSupport.Sweetness,0.4m)},
            economics:new[]{(ProcessingEconomicEffectIds.ProcessedSalePriceBonus,0.25m)});
        var decodedLeft=B73TestSupport.Decode(B73TestSupport.Encode(productLeft));
        var decodedRight=B73TestSupport.Decode(B73TestSupport.Encode(productRight));
        var decision=ProcessingStackPolicy.Evaluate(B73TestSupport.StackRequest(decodedLeft,decodedRight));
        Assert.Equal(ProcessingStackDecisionStatus.Allowed,decision.Status);
        var subjectLeft=ProcessingEvaluationAdapter.BuildSubject(decodedLeft.Product!);
        var subjectRight=ProcessingEvaluationAdapter.BuildSubject(decodedRight.Product!);
        Assert.Equal(EvaluationSubjectKind.ProcessedProduct,subjectLeft.Kind);
        Assert.Equal("wine",subjectLeft.ProductKind);
        // 评价主体不携带来源摘要，避免相同行为产品因来源不同得到不同评价。
        Assert.Null(subjectLeft.SpeciesId);
        Assert.Null(subjectLeft.MachineId);
        Assert.Null(subjectLeft.ItemId);
        Assert.Null(subjectLeft.Category);
        Assert.Equal(subjectLeft,subjectRight);
        var service=new EvaluationService(()=>rules);
        var context=new EvaluationContext(useId,EvaluationAuthority.LocalAuthoritative,2,"save-a",false);
        var leftResult=ProcessingEvaluationAdapter.EvaluateAuthoritative(service,decodedLeft,context);
        var rightResult=ProcessingEvaluationAdapter.EvaluateAuthoritative(service,decodedRight,context);
        Assert.Equal(EvaluationStatus.Evaluated,leftResult.Status);
        Assert.Equal(4000,leftResult.RawScoreFixed);
        Assert.Equal(leftResult.RawScoreFixed,rightResult.RawScoreFixed);
        Assert.Equal(leftResult.Grade,rightResult.Grade);
        Assert.Equal(leftResult.RuleSource,rightResult.RuleSource);
        Assert.Equal("StardewGenetics.Base.rule.processed_base",leftResult.RuleSource!.RuleId);
        // 源码证据：B7.1 EvaluationRuleResolver.Matches 会按主体 SpeciesIds 匹配；若适配器传入来源物种，
        // 相同堆叠等价产品将得到不同评价（因此适配器刻意仅传 ProductKind）。
        var directSubject=EvaluationSubject.ProcessedProduct("wine",B73TestSupport.GrapeSpecies,Keg,"processed");
        var directResult=service.EvaluateAuthoritative(directSubject,
            ProcessingEvaluationAdapter.BuildPhenotypeInput(decodedLeft.Product!),context);
        Assert.Equal(1000,directResult.RawScoreFixed);
    }

    [Fact]
    public void InvalidIsolatedAndCrossSaveProductsProduceNoTrustedEvaluation()
    {
        string useId="StardewGenetics.Base.use.processed_invalid";
        var rules=B73TestSupport.BuildRuleSet(new[]
        {
            B73TestSupport.Rule("StardewGenetics.Base.processing.rule.invalid_eval",
                EvaluationRuleLayer.SpeciesOrMachine,machines:new[]{Keg},productKinds:new[]{"wine"},
                outputs:new[]{B73TestSupport.DirectOutput(B73TestSupport.Sweetness,min:0m,max:1m)})
        },mutateOfficial:pack=>
        {
            pack.Rules!.Add(B73TestSupport.EvalRule("StardewGenetics.Base.rule.processed_eval",useId,
                EvaluationRuleLayer.BaseDefault,
                new[]{B73TestSupport.Criterion(B73TestSupport.Sweetness,1m,EvaluationMissingPolicy.Required,
                    B73TestSupport.Positive(0m,1m))},
                kinds:new[]{EvaluationSubjectKind.ProcessedProduct}));
        });
        var product=B73TestSupport.Product(saveId:"save-a",phenotype:new[]{(B73TestSupport.Sweetness,0.4m)},
            economics:Array.Empty<(string,decimal)>());
        string json=B73TestSupport.Encode(product);
        var validDecoded=B73TestSupport.Decode(json);
        ProcessingProductCodec.TryDecode(json.Replace("\"NumericValue\":0.4","\"NumericValue\":0.5"),"save-a",
            out var isolated);
        Assert.Equal(ProcessingDecodeStatus.Isolated,isolated.Status);
        var service=new EvaluationService(()=>rules);
        var context=new EvaluationContext(useId,EvaluationAuthority.LocalAuthoritative,2,"save-a",false);
        foreach(var invalid in new[]{(ProcessingDecodeResult?)null,isolated})
        {
            var result=ProcessingEvaluationAdapter.EvaluateAuthoritative(service,invalid,context);
            Assert.Equal(EvaluationStatus.MissingTrustedInput,result.Status);
            Assert.False(result.IsAuthoritative);
            Assert.Null(result.RawScoreFixed);
            Assert.Null(result.Grade);
            Assert.Null(result.DisplayScoreText);
            Assert.Empty(result.Contributions);
            Assert.Empty(result.Diagnostics);
            var casual=ProcessingEvaluationAdapter.EvaluateProjected(service,invalid,context,
                ResearchDifficulty.Casual);
            Assert.Equal(EvaluationStatus.MissingTrustedInput,casual.Status);
            Assert.False(casual.IsAuthoritative);
            var hardcore=ProcessingEvaluationAdapter.EvaluateProjected(service,invalid,context,
                ResearchDifficulty.Hardcore);
            Assert.Equal(EvaluationStatus.MissingTrustedInput,hardcore.Status);
            string serialized=JsonSerializer.Serialize(hardcore,BaseEvaluationContent.SerializerOptions);
            Assert.DoesNotContain("0.4",serialized,StringComparison.Ordinal);
            Assert.DoesNotContain("StardewGenetics.Base.effect.sweetness",serialized,StringComparison.Ordinal);
        }
        // 跨存档与客机未确认权威返回缺失可信输入。
        var crossSaveContext=context with {SaveScopeId="save-b"};
        Assert.Equal(EvaluationStatus.MissingTrustedInput,
            ProcessingEvaluationAdapter.EvaluateAuthoritative(service,validDecoded,crossSaveContext).Status);
        var guestContext=context with {Authority=EvaluationAuthority.GuestUnverified};
        Assert.Equal(EvaluationStatus.MissingTrustedInput,
            ProcessingEvaluationAdapter.EvaluateAuthoritative(service,validDecoded,guestContext).Status);
        // 合法产品按当前规则评价；Hardcore 投影不泄露分值、等级或诊断。
        var evaluated=ProcessingEvaluationAdapter.EvaluateAuthoritative(service,validDecoded,context);
        Assert.Equal(EvaluationStatus.Evaluated,evaluated.Status);
        Assert.Equal(4000,evaluated.RawScoreFixed);
        var projected=ProcessingEvaluationAdapter.EvaluateProjected(service,validDecoded,context,
            ResearchDifficulty.Hardcore);
        Assert.Equal(EvaluationStatus.HiddenOrRestricted,projected.Status);
        Assert.True(projected.Restricted);
        Assert.Null(projected.Grade);
        Assert.Null(projected.VisibleScoreFixed);
        Assert.Null(projected.DisplayScoreText);
        Assert.Empty(projected.Contributions);
        Assert.Empty(projected.LimitingFactors);
        Assert.Empty(projected.Diagnostics);
        string projectedJson=JsonSerializer.Serialize(projected,BaseEvaluationContent.SerializerOptions);
        foreach(var secret in new[]{"4000","40","Ordinary","StardewGenetics.Base.effect.sweetness",
                    "StardewGenetics.Base.rule.processed_eval","StardewGenetics.Base.species.crop.grape"})
            Assert.DoesNotContain(secret,projectedJson,StringComparison.Ordinal);
        // 默认官方评价规则仅面向原材料 → 合法加工产品默认评价为 NotApplicable（不伪造评价）。
        var official= B73TestSupport.OfficialRuleSet();
        var officialService=new EvaluationService(()=>official);
        var notApplicable=ProcessingEvaluationAdapter.EvaluateAuthoritative(officialService,validDecoded,
            context with {UseId=BaseEvaluationContent.ProductionUseId});
        Assert.Equal(EvaluationStatus.NotApplicable,notApplicable.Status);
        Assert.True(notApplicable.IsAuthoritative);
        Assert.Null(notApplicable.RawScoreFixed);
        // 服务或上下文缺失安全返回缺失可信输入。
        Assert.Equal(EvaluationStatus.MissingTrustedInput,
            ProcessingEvaluationAdapter.EvaluateAuthoritative(null,validDecoded,context).Status);
        Assert.Equal(EvaluationStatus.MissingTrustedInput,
            ProcessingEvaluationAdapter.EvaluateAuthoritative(service,validDecoded,null).Status);
    }

    [Fact]
    public void TastingReuseUsesPersistedProductInputsWithoutChangingB72Contracts()
    {
        var product=B73TestSupport.Product(phenotype:new[]
        {
            (B73TestSupport.Sweetness,0.8m),(B73TestSupport.Aroma,0.5m)
        },economics:Array.Empty<(string,decimal)>());
        var decoded=B73TestSupport.Decode(B73TestSupport.Encode(product));
        var subject=ProcessingEvaluationAdapter.BuildSubject(decoded.Product!);
        var phenotype=ProcessingEvaluationAdapter.BuildPhenotypeInput(decoded.Product);
        Assert.Equal(EvaluationInputStatus.Trusted,phenotype.Status);
        Assert.Equal(2,phenotype.Effects.Count);
        Assert.Equal(0.8m,phenotype.Effects[B73TestSupport.Sweetness].NumericValue);
        Assert.Equal(0.5m,phenotype.Effects[B73TestSupport.Aroma].NumericValue);
        Assert.Equal("wine",subject.ProductKind);
        Assert.Null(subject.SpeciesId);
        var (_,catalog)=B2TestSupport.LoadOfficial();
        var official= B73TestSupport.OfficialRuleSet();
        var service=new EvaluationService(()=>official);
        var context=new EvaluationContext(BaseEvaluationContent.FreshEatingUseId,
            EvaluationAuthority.HostAuthoritative,2,"save-a",false);
        var projection=TastingSensoryProjector.Project(official,phenotype,subject,context,
            TastingEffectRanges.FromCatalog(catalog),service);
        Assert.True(projection.Success);
        Assert.NotNull(projection.Knowledge);
        Assert.Equal(2,projection.Knowledge!.Observations.Count);
        Assert.Equal(SensoryBand.Intense,
            projection.Knowledge.Observations.Single(item=>item.EffectId==B73TestSupport.Sweetness).Band);
        Assert.Equal(SensoryBand.Moderate,
            projection.Knowledge.Observations.Single(item=>item.EffectId==B73TestSupport.Aroma).Band);
        Assert.Equal(TastingConclusion.None,projection.Knowledge.Conclusion);
        // 若未来配置加工品鲜食评价规则，既有投影器可直接复用同一声官输入得到结论。
        var reusePack=B73TestSupport.ThirdPartyPack("Example.ProcessedTasting",
            rules:new[]
            {
                B73TestSupport.EvalRule("Example.ProcessedTasting.rule.fresh",
                    BaseEvaluationContent.FreshEatingUseId,EvaluationRuleLayer.BaseDefault,
                    new[]{B73TestSupport.Criterion(B73TestSupport.Sweetness,1m,
                        EvaluationMissingPolicy.Optional,B73TestSupport.Positive(0m,1m))},
                    kinds:new[]{EvaluationSubjectKind.ProcessedProduct}),
                B73TestSupport.EvalRule("Example.ProcessedTasting.rule.other","Example.ProcessedTasting.use.other",
                    EvaluationRuleLayer.BaseDefault,
                    new[]{B73TestSupport.Criterion(B73TestSupport.Yield,1m,
                        EvaluationMissingPolicy.Optional,B73TestSupport.Positive(0m,1m))})
            });
        var reuseValidation=Validate(new Dictionary<string,EvaluationContentPack>
        {
            [B73TestSupport.Owner]=BaseEvaluationContent.DefaultPack(),
            ["Example.ProcessedTasting"]=reusePack
        });
        Assert.Empty(reuseValidation.Diagnostics);
        var reuseService=new EvaluationService(()=>reuseValidation.RuleSet);
        var reuseProjection=TastingSensoryProjector.Project(reuseValidation.RuleSet,phenotype,subject,context,
            TastingEffectRanges.FromCatalog(catalog),reuseService);
        Assert.True(reuseProjection.Success);
        Assert.Equal(TastingConclusion.Excellent,reuseProjection.Knowledge!.Conclusion);
        Assert.NotEqual(projection.Knowledge.KnowledgeId,reuseProjection.Knowledge.KnowledgeId);
        // B7.2 品鉴契约未扩展主体类别/存档键，且本阶段不写入品鉴记录。
        Assert.Equal(new[]{"RawMaterial"},Enum.GetNames(typeof(TastingSubjectKind)));
        Assert.Equal("genetics-tasting-v1",TastingContract.SaveDataKey);
        Assert.Empty(typeof(ProcessingEvaluationAdapter).GetMethods(BindingFlags.Public|BindingFlags.Static));
        // 无品鉴账本、记录或 XP/贡献调用。
        string adapter=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"Gameplay","Processing",
            "ProcessingEvaluationAdapter.cs"));
        foreach(var forbidden in new[]
                {
                    "TastingLedger","TryRecord","ProgressionEngine","RecordContribution","AddCustomSkillExperience",
                    "WriteSaveData","ReadSaveData","StardewValley","HarmonyLib","StardewModdingAPI"
                })
            Assert.DoesNotContain(forbidden,adapter,StringComparison.Ordinal);
    }

    [Fact]
    public void ProcessingBoundariesSecurityGatesPublicApiAndDependenciesRemainClosed()
    {
        string repo=B2TestSupport.RepoRoot();
        string baseDir=B2TestSupport.BaseDirectory();
        Assert.Equal("0.3.0-alpha",GeneticsApiVersion.Current);
        var breeding=BaseBreedingConfig.ParseSingle(File.ReadAllText(
            Path.Combine(baseDir,"assets","breeding.json")));
        Assert.False(breeding.Progression.RealExperienceSettlementEnabled);
        Assert.False(breeding.Progression.DailyPracticeSummaryEnabled);
        string network=File.ReadAllText(Path.Combine(repo,"StardewGenetics.Host","SmapiNetworkAdapter.cs"));
        Assert.Contains("RealRemoteWritesEnabled=false",network,StringComparison.Ordinal);
        string? packageVersion=null;
        foreach(var project in new[]
                {
                    "StardewGenetics.Core/StardewGenetics.Core.csproj",
                    "StardewGenetics.Host/StardewGenetics.Host.csproj",
                    "StardewGenetics.Base/StardewGenetics.Base.csproj"
                })
        {
            string projectText=File.ReadAllText(Path.Combine(repo,project));
            string version=Regex.Match(projectText,@"<Version>([^<]+)</Version>").Groups[1].Value;
            Assert.False(string.IsNullOrWhiteSpace(version),project);
            Assert.Contains($"<Version>{version}</Version>",projectText,StringComparison.Ordinal);
            packageVersion??=version;
            Assert.Equal(packageVersion,version);
        }
        foreach(var manifest in new[]{"StardewGenetics.Host/manifest.json","StardewGenetics.Base/manifest.json"})
        {
            using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(repo,manifest)));
            Assert.Equal(packageVersion,document.RootElement.GetProperty("Version").GetString());
        }
        string baseProject=File.ReadAllText(Path.Combine(baseDir,"StardewGenetics.Base.csproj"));
        Assert.Equal(2,Regex.Matches(baseProject,@"<ProjectReference ").Count);
        Assert.Single(Regex.Matches(baseProject,@"<PackageReference "));
        Assert.DoesNotContain("Automate",baseProject,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GenericModConfigMenu",baseProject,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("ContentPatcher",baseProject,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("assets/evaluation.json",baseProject,StringComparison.Ordinal);
        // 加工模块全部 internal、纯逻辑、无游戏/Harmony/存档写入/自动化/第三方依赖。
        var processingFiles=Directory.GetFiles(Path.Combine(baseDir,"Gameplay","Processing"),"*.cs");
        Assert.NotEmpty(processingFiles);
        foreach(var file in processingFiles)
        {
            string text=File.ReadAllText(file);
            Assert.DoesNotMatch(new Regex(
                @"^\s*public\s+(sealed\s+|static\s+|abstract\s+)?(class|record|enum|interface|struct)\b",
                RegexOptions.Multiline),text);
            foreach(var forbidden in new[]
                    {
                        "StardewValley","HarmonyLib","StardewModdingAPI","Automate","ContentPatcher","SpaceCore",
                        "RealRemoteWritesEnabled=true","RealExperienceSettlementEnabled=true",
                        "DailyPracticeSummaryEnabled=true","File.Write","WriteSaveData","ReadSaveData",
                        "performObjectDropInAction","EatPrefix","SubmitOperation","SubmitGeneBankOperation",
                        "RecordContribution","ProgressionEngine","AddCustomSkillExperience","OpenTastingKey"
                    })
                Assert.DoesNotContain(forbidden,text,StringComparison.OrdinalIgnoreCase);
        }
        string modEntry=File.ReadAllText(Path.Combine(baseDir,"ModEntry.cs"));
        Assert.DoesNotContain("ProcessingContract",modEntry,StringComparison.Ordinal);
        Assert.DoesNotContain("ProcessingConversionEngine",modEntry,StringComparison.Ordinal);
        Assert.DoesNotContain("ProcessingProductCodec",modEntry,StringComparison.Ordinal);
        Assert.DoesNotContain("ProcessingRuntime",modEntry,StringComparison.Ordinal);
        string config=File.ReadAllText(Path.Combine(baseDir,"BaseConfig.cs"));
        Assert.DoesNotContain("Processing",config,StringComparison.OrdinalIgnoreCase);
        foreach(var type in typeof(BaseEvaluationContent).Assembly.GetTypes()
                     .Where(type=>type.Namespace=="StardewGenetics.Base"&&
                         (type.Name.Contains("Processing",StringComparison.Ordinal)||
                          type.Name.Contains("ProcessedProduct",StringComparison.Ordinal))))
        {
            Assert.False(type.IsPublic,type.FullName);
            Assert.False(type.IsNestedPublic,type.FullName);
        }
        // Host/Core 公共 API 与能力位未新增加工接口。
        foreach(var publicFile in new[]
                {
                    "IGeneticsHostApi.cs","IGeneticsHostBreeding.cs","IGeneticsHostEngineering.cs",
                    "IGeneticsHostGeneBank.cs","IGeneticsHostGameplayPolicies.cs","StartupApi.cs",
                    "HostGameplayPolicies.cs"
                })
        {
            string text=File.ReadAllText(Path.Combine(repo,"StardewGenetics.Host",publicFile));
            Assert.DoesNotContain("Processing",text,StringComparison.Ordinal);
            Assert.DoesNotContain("ProcessedProduct",text,StringComparison.Ordinal);
        }
        Assert.DoesNotContain(typeof(HostApiCapabilities).GetEnumNames(),
            name=>name.Contains("Processing",StringComparison.OrdinalIgnoreCase)||
                name.Contains("ProcessedProduct",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(typeof(GeneticsCapability).GetEnumNames(),
            name=>name.Contains("Processing",StringComparison.OrdinalIgnoreCase)||
                name.Contains("ProcessedProduct",StringComparison.OrdinalIgnoreCase));
        // 未新增默认遗传效果/物种资源。
        Assert.Equal(16,BaseOfficialContent.BaseEffectNames.Length);
        Assert.Equal(46,BaseOfficialContent.SpeciesSlugs.Length);
        Assert.Equal(14,BaseOfficialContent.WildSpeciesSlugs.Length);
        var genetics=BaseOfficialContent.LoadAsset(baseDir)[BaseOfficialContent.OwnerId];
        Assert.Equal(60,genetics.Species.Count);
        Assert.Equal(16,genetics.Effects.Count);
        // 内容资产仍由既有最终资产管线提供，不新建重复加载框架。
        string workbench=File.ReadAllText(Path.Combine(baseDir,"Gameplay","WorkbenchContent.cs"));
        Assert.Contains("EvaluationContentAssetName",workbench,StringComparison.Ordinal);
        Assert.Contains("BaseEvaluationContent.LoadAsset",workbench,StringComparison.Ordinal);
        Assert.Single(Directory.GetFiles(baseDir,"*.cs",SearchOption.TopDirectoryOnly)
            .Where(path=>File.ReadAllText(path).Contains("EvaluationContentProvider",StringComparison.Ordinal)));
    }
}
