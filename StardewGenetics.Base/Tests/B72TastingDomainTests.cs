using System.Reflection;
using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B72TastingDomainTests
{
    private static EvaluationContext Context(ResearchDifficulty difficulty=ResearchDifficulty.Normal,
        string scope="save-a")=>
        new(BaseEvaluationContent.FreshEatingUseId,EvaluationAuthority.HostAuthoritative,2,scope,false);

    private static TastingSensoryProjectionResult Project(EvaluationRuleSet? ruleSet,
        EvaluationPhenotypeInput phenotype,IReadOnlyDictionary<string,TastingEffectRange>? ranges=null,
        EvaluationSubject? subject=null,EvaluationContext? context=null,EvaluationService? service=null)
    {
        var (_,catalog)=B72TestSupport.LoadOfficial();
        return TastingSensoryProjector.Project(ruleSet,phenotype,
            subject??EvaluationSubject.RawMaterial(BaseOfficialContent.ParsnipSpeciesId,"(O)24",null),
            context??Context(),
            ranges??TastingEffectRanges.FromCatalog(catalog),
            service??new EvaluationService(()=>ruleSet??B72TestSupport.OfficialRuleSet()));
    }

    [Fact]
    public void SensoryProjectionUsesOnlyConfiguredSensoryTraitsAndNeverLeaksNonSensoryEffects()
    {
        var ruleSet=B72TestSupport.OfficialRuleSet();
        var (_,catalog)=B72TestSupport.LoadOfficial();
        var ranges=TastingEffectRanges.FromCatalog(catalog);
        var service=new EvaluationService(()=>ruleSet);
        var phenotype=B72TestSupport.Phenotype(
            (B72TestSupport.Sweetness,0.8m),(B72TestSupport.Aroma,0.1m),
            (B72TestSupport.Nutrition,1.5m),(B72TestSupport.Healing,1.5m),
            (B72TestSupport.Market,1.5m),(B72TestSupport.Yield,0.6m));
        var first=Project(ruleSet,phenotype,ranges,service:service);
        Assert.True(first.Success);
        var knowledge=Assert.IsType<TastingKnowledge>(first.Knowledge);
        Assert.Equal(new[]
        {
            new SensoryObservation(B72TestSupport.Aroma,SensoryBand.Subtle),
            new SensoryObservation(B72TestSupport.Sweetness,SensoryBand.Intense)
        },knowledge.Observations.ToArray());
        Assert.NotEqual(TastingConclusion.None,knowledge.Conclusion);

        var onlySensory=EvaluationPhenotypeInput.Trusted(new Dictionary<string,PhenotypeEntry>
        {
            [B72TestSupport.Sweetness]=PhenotypeEntry.Numeric(0.8m),
            [B72TestSupport.Aroma]=PhenotypeEntry.Numeric(0.1m)
        });
        var expected=service.EvaluateAuthoritative(
            EvaluationSubject.RawMaterial(BaseOfficialContent.ParsnipSpeciesId,"(O)24",null),onlySensory,
            new EvaluationContext(BaseEvaluationContent.FreshEatingUseId,EvaluationAuthority.HostAuthoritative,
                2,"save-a",false));
        Assert.Equal(EvaluationStatus.Evaluated,expected.Status);
        Assert.Equal(TastingSensoryProjector.MapConclusion(expected.Grade!.Value),knowledge.Conclusion);

        var alteredNonSensory=Project(ruleSet,B72TestSupport.Phenotype(
            (B72TestSupport.Sweetness,0.8m),(B72TestSupport.Aroma,0.1m),
            (B72TestSupport.Nutrition,0.8m),(B72TestSupport.Healing,0.8m),
            (B72TestSupport.Market,0.8m),(B72TestSupport.Yield,0m)),ranges,service:service);
        Assert.True(alteredNonSensory.Success);
        Assert.Equal(knowledge.KnowledgeId,alteredNonSensory.Knowledge!.KnowledgeId);
        Assert.Equal(knowledge.Conclusion,alteredNonSensory.Knowledge.Conclusion);
        Assert.Equal(knowledge.Observations,alteredNonSensory.Knowledge.Observations);

        var serialized=JsonSerializer.Serialize(knowledge);
        Assert.DoesNotContain("0.8",serialized,StringComparison.Ordinal);
        Assert.DoesNotContain("0.1",serialized,StringComparison.Ordinal);
        foreach(var forbidden in new[]
                {
                    "nutrition_multiplier","healing_multiplier","market_value_multiplier","yield_bonus",
                    "growth_speed","genome","allele","locus","alleles"
                })
            Assert.DoesNotContain(forbidden,serialized,StringComparison.OrdinalIgnoreCase);
        var properties=typeof(TastingKnowledge).GetProperties(BindingFlags.Public|BindingFlags.Instance)
            .Select(property=>property.Name).ToArray();
        Assert.Equal(new[]{"Conclusion","KnowledgeId","Observations"},properties.OrderBy(name=>name).ToArray());
        var observationProperties=typeof(SensoryObservation).GetProperties(BindingFlags.Public|BindingFlags.Instance)
            .Select(property=>property.Name).ToArray();
        Assert.Equal(new[]{"Band","EffectId"},observationProperties.OrderBy(name=>name).ToArray());
    }

    [Fact]
    public void MissingSensoryTraitsDoNotFabricateFlavorOrConclusion()
    {
        var ruleSet=B72TestSupport.OfficialRuleSet();
        var (_,catalog)=B72TestSupport.LoadOfficial();
        var ranges=TastingEffectRanges.FromCatalog(catalog);
        var service=new EvaluationService(()=>ruleSet);
        var projection=Project(ruleSet,B72TestSupport.Phenotype(
            (B72TestSupport.Nutrition,1.5m),(B72TestSupport.Healing,1.5m),(B72TestSupport.Market,1.5m)),
            ranges,service:service);
        Assert.True(projection.Success);
        Assert.Empty(projection.Knowledge!.Observations);
        Assert.Equal(TastingConclusion.None,projection.Knowledge.Conclusion);
        string english=TastingFeedbackFormatter.Format("Parsnip",projection.Knowledge.Observations,
            projection.Knowledge.Conclusion,B2TestSupport.FileTranslator("default.json"));
        Assert.Contains("Parsnip",english,StringComparison.Ordinal);
        Assert.Contains("No distinct sensory traits were observed.",english,StringComparison.Ordinal);
        Assert.DoesNotContain("sweet",english,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Fresh tasting conclusion",english,StringComparison.Ordinal);
        string chinese=TastingFeedbackFormatter.Format("防风草",projection.Knowledge.Observations,
            projection.Knowledge.Conclusion,B2TestSupport.FileTranslator("zh.json"));
        Assert.Contains("防风草",chinese,StringComparison.Ordinal);
        Assert.Contains("未观察到明确的感官特征",chinese,StringComparison.Ordinal);
        Assert.DoesNotContain("鲜食品鉴结论",chinese,StringComparison.Ordinal);

        var nonNumeric=EvaluationPhenotypeInput.Trusted(new Dictionary<string,PhenotypeEntry>
        {
            [B72TestSupport.Sweetness]=PhenotypeEntry.Discrete(new[]{"red"}),
            [B72TestSupport.Aroma]=PhenotypeEntry.Blocked()
        });
        var blocked=Project(ruleSet,nonNumeric,ranges,service:service);
        Assert.True(blocked.Success);
        Assert.Empty(blocked.Knowledge!.Observations);
        Assert.Equal(TastingConclusion.None,blocked.Knowledge.Conclusion);

        var missingRange=Project(ruleSet,B72TestSupport.Phenotype((B72TestSupport.Sweetness,0.8m)),
            new Dictionary<string,TastingEffectRange>(),service:service);
        Assert.True(missingRange.Success);
        Assert.Empty(missingRange.Knowledge!.Observations);
        Assert.Equal(TastingConclusion.None,missingRange.Knowledge.Conclusion);
    }

    [Fact]
    public void CustomSensoryTraitConfigurationExtendsProjectionWithoutHardcodedWhitelist()
    {
        const string customEffect="Example.Custom.effect.umami";
        var known=new HashSet<string>(BaseEvaluationContent.OfficialKnownEffectIds(),StringComparer.Ordinal)
        {
            customEffect
        };
        var official=BaseEvaluationContent.DefaultPack();
        var custom=new EvaluationContentPack
        {
            FormatVersion=BaseEvaluationContent.CurrentFormatVersion,
            OwnerId="Example.Custom",
            Version="1.0.0",
            GradeThresholds=new EvaluationGradeThresholdsConfig(),
            Rules=new List<EvaluationRuleConfig>
            {
                new()
                {
                    RuleId="Example.Custom.rule.fresh.parsnip",
                    UseId=BaseEvaluationContent.FreshEatingUseId,
                    Layer=EvaluationRuleLayer.SpeciesOrMachine,
                    SpeciesIds=new List<string>{BaseOfficialContent.ParsnipSpeciesId},
                    SubjectKinds=new List<EvaluationSubjectKind>{EvaluationSubjectKind.RawMaterial},
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        new()
                        {
                            EffectId=customEffect,Weight=1m,
                            Missing=EvaluationMissingPolicy.Required,
                            Curve=new EvaluationCurveConfig{Type=EvaluationCurveKind.Positive,Min=0m,Max=1m}
                        },
                        new()
                        {
                            EffectId=B72TestSupport.Sweetness,Weight=1m,
                            Missing=EvaluationMissingPolicy.Optional,
                            Curve=new EvaluationCurveConfig{Type=EvaluationCurveKind.Positive,Min=0m,Max=1m}
                        }
                    }
                }
            },
            Tasting=new EvaluationTastingConfig
            {
                SensoryEffectIds=new List<string>{customEffect}
            }
        };
        var validation=EvaluationContentValidator.Validate(new Dictionary<string,EvaluationContentPack>
        {
            [BaseOfficialContent.OwnerId]=official,
            ["Example.Custom"]=custom
        },known);
        Assert.Empty(validation.Diagnostics);
        Assert.Equal(5,validation.RuleSet.TastingSensoryEffectIds.Count);
        Assert.Contains(customEffect,validation.RuleSet.TastingSensoryEffectIds);
        Assert.Equal(4,validation.RuleSet.OfficialTastingSensoryEffectIds.Count);
        var ranges=new Dictionary<string,TastingEffectRange>(TastingEffectRanges.FromCatalog(
            B72TestSupport.LoadOfficial().Catalog))
        {
            [customEffect]=new(customEffect,0m,1m)
        };
        var service=new EvaluationService(()=>validation.RuleSet);
        var projection=TastingSensoryProjector.Project(validation.RuleSet,
            B72TestSupport.Phenotype((customEffect,0.7m),(B72TestSupport.Sweetness,0.8m)),
            EvaluationSubject.RawMaterial(BaseOfficialContent.ParsnipSpeciesId,"(O)24",null),
            Context(),ranges,service);
        Assert.True(projection.Success);
        Assert.Contains(projection.Knowledge!.Observations,
            item=>item.EffectId==customEffect&&item.Band==SensoryBand.Strong);
        Assert.Equal(TastingConclusion.Good,projection.Knowledge.Conclusion);
        string feedback=TastingFeedbackFormatter.Format("Parsnip",projection.Knowledge.Observations,
            projection.Knowledge.Conclusion,B2TestSupport.FileTranslator("default.json"));
        Assert.Contains("Parsnip",feedback,StringComparison.Ordinal);
        Assert.Contains("umami",feedback,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("strong",feedback,StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void VisibilityAllowsLegalSensoryKnowledgeAcrossAllFourDifficultiesWithoutChangingGlobalContract()
    {
        var ruleSet=B72TestSupport.OfficialRuleSet();
        var (_,catalog)=B72TestSupport.LoadOfficial();
        var ranges=TastingEffectRanges.FromCatalog(catalog);
        var service=new EvaluationService(()=>ruleSet);
        var phenotype=B72TestSupport.Phenotype(
            (B72TestSupport.Sweetness,0.6m),(B72TestSupport.Acidity,0.3m),
            (B72TestSupport.Aroma,0.5m),(B72TestSupport.Spiciness,0.2m));
        TastingKnowledge? expected=null;
        foreach(var difficulty in GeneticsVisibility.All)
        {
            Assert.True(TastingKnowledgeVisibility.CanShowSensoryKnowledge(difficulty));
            var projection=Project(ruleSet,phenotype,ranges,context:Context(difficulty),service:service);
            Assert.True(projection.Success);
            expected??=projection.Knowledge;
            Assert.Equal(expected!.KnowledgeId,projection.Knowledge!.KnowledgeId);
            Assert.Equal(expected.Conclusion,projection.Knowledge.Conclusion);
            Assert.Equal(4,projection.Knowledge.Observations.Count);
            string feedback=TastingFeedbackFormatter.Format("Parsnip",projection.Knowledge.Observations,
                projection.Knowledge.Conclusion,B2TestSupport.FileTranslator("default.json"));
            Assert.DoesNotContain("Hardcore",feedback,StringComparison.OrdinalIgnoreCase);
            foreach(var forbidden in new[]
                    {
                        "allele","genome","locus","chromosome","condition","contributor","interaction"
                    })
                Assert.DoesNotContain(forbidden,feedback,StringComparison.OrdinalIgnoreCase);
        }
        Assert.False(TastingKnowledgeVisibility.CanShowSensoryKnowledge((ResearchDifficulty)99));
        Assert.True(GeneticsVisibility.Allows(ResearchDifficulty.Hardcore,GeneticInfoAccess.ObservablePhenotype));
        Assert.False(GeneticsVisibility.Allows(ResearchDifficulty.Hardcore,GeneticInfoAccess.PhenotypeValues));
        Assert.Equal(GeneticsVisibility.HardcoreAccess,GeneticsVisibility.AccessFor(ResearchDifficulty.Hardcore));
    }

    [Fact]
    public void OfficialTastingContentIsStrictlyValidatedAndFingerprinted()
    {
        var asset=BaseEvaluationContent.LoadAsset(B2TestSupport.BaseDirectory());
        var validation=EvaluationContentValidator.Validate(asset,BaseEvaluationContent.OfficialKnownEffectIds());
        Assert.Empty(validation.Diagnostics);
        Assert.Equal(new[]
        {
            B72TestSupport.Acidity,B72TestSupport.Aroma,B72TestSupport.Spiciness,B72TestSupport.Sweetness
        }.OrderBy(value=>value,StringComparer.Ordinal).ToArray(),
            validation.RuleSet.OfficialTastingSensoryEffectIds.ToArray());
        Assert.Equal(validation.RuleSet.OfficialTastingSensoryEffectIds,
            validation.RuleSet.TastingSensoryEffectIds);

        var baseFingerprint=validation.RuleSet.Fingerprint;
        var changed=BaseEvaluationContent.DefaultPack();
        changed.Tasting=new EvaluationTastingConfig
        {
            SensoryEffectIds=new List<string>{B72TestSupport.Sweetness}
        };
        var changedValidation=EvaluationContentValidator.Validate(new Dictionary<string,EvaluationContentPack>
        {
            [BaseOfficialContent.OwnerId]=changed
        },BaseEvaluationContent.OfficialKnownEffectIds());
        Assert.Empty(changedValidation.Diagnostics);
        Assert.NotEqual(baseFingerprint,changedValidation.RuleSet.Fingerprint);

        EvaluationContentPack Bad(Action<EvaluationContentPack> mutate)
        {
            var pack=BaseEvaluationContent.DefaultPack();
            mutate(pack);
            return pack;
        }
        var cases=new (string Name,EvaluationContentPack Pack,string Expected)[]
        {
            ("missing",Bad(pack=>pack.Tasting=null),"Tasting"),
            ("empty",Bad(pack=>pack.Tasting!.SensoryEffectIds=new List<string>()),"SensoryEffectIds"),
            ("unknown",Bad(pack=>pack.Tasting!.SensoryEffectIds=new List<string>{"Unknown.effect"}),"unknown effect"),
            ("duplicate",Bad(pack=>pack.Tasting!.SensoryEffectIds=new List<string>{
                B72TestSupport.Sweetness,B72TestSupport.Sweetness}),"duplicate"),
            ("unknown-field",Bad(pack=>pack.Tasting!.Additional=new Dictionary<string,JsonElement>
            {
                ["Bogus"]=JsonDocument.Parse("1").RootElement.Clone()
            }),"Tasting unknown fields"),
            ("too-many",Bad(pack=>pack.Tasting!.SensoryEffectIds=Enumerable.Range(0,65)
                .Select(index=>BaseOfficialContent.OwnerId+".effect.custom"+index).ToList()),"exceeds maximum")
        };
        foreach(var (name,pack,expected) in cases)
        {
            var result=EvaluationContentValidator.Validate(new Dictionary<string,EvaluationContentPack>
            {
                [BaseOfficialContent.OwnerId]=pack
            },BaseEvaluationContent.OfficialKnownEffectIds());
            Assert.NotEmpty(result.Diagnostics);
            Assert.Contains(result.Diagnostics,message=>message.Contains(expected,StringComparison.OrdinalIgnoreCase));
            Assert.False(result.RuleSet.IsTrusted,name);
        }

        var goodThirdParty=new EvaluationContentPack
        {
            FormatVersion=BaseEvaluationContent.CurrentFormatVersion,
            OwnerId="Example.Custom",
            Version="1.0.0",
            GradeThresholds=new EvaluationGradeThresholdsConfig(),
            Rules=new List<EvaluationRuleConfig>
            {
                new()
                {
                    RuleId="Example.Custom.rule.only",
                    UseId="Example.Custom.use.only",
                    Layer=EvaluationRuleLayer.BaseDefault,
                    Criteria=new List<EvaluationCriterionConfig>
                    {
                        new()
                        {
                            EffectId=B72TestSupport.Sweetness,Weight=1m,
                            Missing=EvaluationMissingPolicy.Optional,
                            Curve=new EvaluationCurveConfig{Type=EvaluationCurveKind.Positive,Min=0m,Max=1m}
                        }
                    }
                }
            },
            Tasting=new EvaluationTastingConfig
            {
                SensoryEffectIds=new List<string>{B72TestSupport.Sweetness}
            }
        };
        var isolated=EvaluationContentValidator.Validate(new Dictionary<string,EvaluationContentPack>
        {
            [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack(),
            ["Example.Custom"]=goodThirdParty,
            ["Example.Bad"]=Bad(pack=>{pack.OwnerId="Example.Bad";pack.Tasting=null;})
        },BaseEvaluationContent.OfficialKnownEffectIds());
        Assert.Contains("Example.Custom",isolated.ValidOwners);
        Assert.DoesNotContain("Example.Bad",isolated.ValidOwners);
        Assert.Contains(isolated.Diagnostics,message=>message.Contains("Example.Bad",StringComparison.Ordinal));
    }

    [Fact]
    public void LocalizedFeedbackContainsItemNameLegalSensoryDescriptionAndConclusionOnly()
    {
        var knowledge=B72TestSupport.Knowledge(
            (B72TestSupport.Sweetness,0.8m),(B72TestSupport.Acidity,0.3m),
            (B72TestSupport.Aroma,0.5m),(B72TestSupport.Spiciness,0.1m),
            (B72TestSupport.Nutrition,1.5m),(B72TestSupport.Healing,1.5m));
        string english=TastingFeedbackFormatter.Format("Strawberry",knowledge.Observations,
            knowledge.Conclusion,B2TestSupport.FileTranslator("default.json"));
        Assert.Contains("First tasting: Strawberry",english,StringComparison.Ordinal);
        Assert.Contains("Intensely sweet",english,StringComparison.Ordinal);
        Assert.Contains("Brightly tart",english,StringComparison.Ordinal);
        Assert.Contains("Noticeable aroma",english,StringComparison.Ordinal);
        Assert.Contains("Faintly spicy",english,StringComparison.Ordinal);
        Assert.Contains("Fresh tasting conclusion:",english,StringComparison.Ordinal);
        string chinese=TastingFeedbackFormatter.Format("草莓",knowledge.Observations,
            knowledge.Conclusion,B2TestSupport.FileTranslator("zh.json"));
        Assert.Contains("首次品鉴：草莓",chinese,StringComparison.Ordinal);
        Assert.Contains("浓郁甜香",chinese,StringComparison.Ordinal);
        Assert.Contains("酸爽",chinese,StringComparison.Ordinal);
        Assert.Contains("香气清晰",chinese,StringComparison.Ordinal);
        Assert.Contains("微辣",chinese,StringComparison.Ordinal);
        Assert.Contains("鲜食品鉴结论：",chinese,StringComparison.Ordinal);
        foreach(var text in new[]{english,chinese})
        {
            foreach(var forbidden in new[]
                    {
                        "nutrition","healing","market_value","yield_bonus","growth_speed",
                        "StardewGenetics.Base.effect","genome","allele","locus","chromosome","contributor"
                    })
                Assert.DoesNotContain(forbidden,text,StringComparison.OrdinalIgnoreCase);
        }
        Assert.Equal(SensoryBand.None,TastingSensoryProjector.ClassifyBand(0m,0m,1m));
        Assert.Equal(SensoryBand.Subtle,TastingSensoryProjector.ClassifyBand(0.25m,0m,1m));
        Assert.Equal(SensoryBand.Moderate,TastingSensoryProjector.ClassifyBand(0.5m,0m,1m));
        Assert.Equal(SensoryBand.Strong,TastingSensoryProjector.ClassifyBand(0.75m,0m,1m));
        Assert.Equal(SensoryBand.Intense,TastingSensoryProjector.ClassifyBand(0.76m,0m,1m));
    }

    [Fact]
    public void UntrustedOrInvalidProjectionInputsFailClosed()
    {
        var ruleSet=B72TestSupport.OfficialRuleSet();
        var (_,catalog)=B72TestSupport.LoadOfficial();
        var ranges=TastingEffectRanges.FromCatalog(catalog);
        var service=new EvaluationService(()=>ruleSet);
        var untrusted=TastingSensoryProjector.Project(ruleSet,EvaluationPhenotypeInput.Unavailable(),
            EvaluationSubject.RawMaterial(BaseOfficialContent.ParsnipSpeciesId,"(O)24",null),Context(),
            ranges,service);
        Assert.False(untrusted.Success);
        Assert.Equal(TastingOutcomeStatus.UntrustedInput,untrusted.Status);
        Assert.Null(untrusted.Knowledge);
        var noRuleSet=TastingSensoryProjector.Project(null,B72TestSupport.Phenotype((B72TestSupport.Sweetness,0.5m)),
            EvaluationSubject.RawMaterial(BaseOfficialContent.ParsnipSpeciesId,"(O)24",null),Context(),
            ranges,service);
        Assert.False(noRuleSet.Success);
        Assert.Equal(TastingOutcomeStatus.UntrustedInput,noRuleSet.Status);
        var noService=TastingSensoryProjector.Project(ruleSet,B72TestSupport.Phenotype((B72TestSupport.Sweetness,0.5m)),
            EvaluationSubject.RawMaterial(BaseOfficialContent.ParsnipSpeciesId,"(O)24",null),Context(),
            ranges,null);
        Assert.False(noService.Success);
        Assert.Equal(TastingOutcomeStatus.UntrustedInput,noService.Status);
        var badContext=TastingSensoryProjector.Project(ruleSet,B72TestSupport.Phenotype((B72TestSupport.Sweetness,0.5m)),
            EvaluationSubject.RawMaterial(BaseOfficialContent.ParsnipSpeciesId,"(O)24",null),
            new EvaluationContext("",EvaluationAuthority.HostAuthoritative,2,"save-a",false),ranges,service);
        Assert.False(badContext.Success);
        Assert.Equal(TastingOutcomeStatus.Invalid,badContext.Status);

        var (core,officialCatalog)=B72TestSupport.LoadOfficial();
        var record=B72TestSupport.WithMaterialId(B72TestSupport.SpeciesRecord(core),"m1");
        var lookup=B2TestSupport.Lookup(B2TestSupport.TrackMaterial(core,record,"m1"));
        Assert.Equal(EvaluationInputStatus.Trusted,
            EvaluationPhenotypeAdapter.FromHostLookup(lookup,core.Query,officialCatalog).Status);
        Assert.Equal(EvaluationInputStatus.Unavailable,
            EvaluationPhenotypeAdapter.FromHostLookup(lookup,core.Query,officialCatalog with {RulesFrozen=false}).Status);
    }
}
