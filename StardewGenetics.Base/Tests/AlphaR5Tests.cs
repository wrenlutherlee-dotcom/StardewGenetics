using StardewGenetics.Core.Api;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>Alpha R5 种子繁育价值与 NPC 性状偏好纯逻辑、配置校验、难度投影及持久化定向回归。</summary>
public sealed class AlphaR5Tests
{
    private static PhenotypeEffect Effect(string id,double value)=>
        new(id,value,Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>());

    [Fact]
    public void OfficialSeedPricingContentIsValidAndMapsOrdinaryPremiumDepreciationAndBounds()
    {
        string directory=B2TestSupport.BaseDirectory();
        var asset=BaseSeedPricingContent.LoadAsset(directory);
        var validation=SeedPricingContentValidator.Validate(asset,BaseEvaluationContent.OfficialKnownEffectIds());
        Assert.Empty(validation.Diagnostics);
        var policy=Assert.IsType<SeedPricingPolicy>(validation.Policy);
        var official=BaseSeedPricingContent.ParseAsset(File.ReadAllText(
            Path.Combine(directory,"assets","seed_pricing.json")))[BaseOfficialContent.OwnerId];
        var defaults=BaseSeedPricingContent.DefaultPack();
        Assert.Equal(defaults.MinimumMultiplier,official.MinimumMultiplier);
        Assert.Equal(defaults.MaximumMultiplier,official.MaximumMultiplier);
        Assert.Equal(defaults.BaselineMultiplier,official.BaselineMultiplier);
        Assert.Equal(defaults.BaselineScore,official.BaselineScore);
        Assert.Equal(defaults.Criteria!.Select(item=>item.EffectId),
            official.Criteria!.Select(item=>item.EffectId));
        Assert.Equal(defaults.Criteria!.Select(item=>item.Weight),
            official.Criteria!.Select(item=>item.Weight));
        Assert.Equal(0.85m,policy.MinimumMultiplier);
        Assert.Equal(1.30m,policy.MaximumMultiplier);
        Assert.Equal(1.0m,policy.MultiplierForScore(policy.BaselineScore));
        Assert.Equal(0.85m,policy.MultiplierForScore(0));
        Assert.Equal(1.30m,policy.MultiplierForScore(EvaluationMath.MaxScore));
        Assert.InRange(policy.MultiplierForScore(5000),1.0m,1.30m);

        string yield=BaseOfficialContent.OwnerId+".effect.yield_bonus";
        Assert.Null(SeedPricingEngine.ResolveMultiplier(policy,Array.Empty<PhenotypeEffect>()));
        double? weak=SeedPricingEngine.ResolveMultiplier(policy,new[]{Effect(yield,0.1)});
        double? strong=SeedPricingEngine.ResolveMultiplier(policy,new[]{Effect(yield,0.4)});
        double? max=SeedPricingEngine.ResolveMultiplier(policy,new[]{Effect(yield,0.6)});
        double? poor=SeedPricingEngine.ResolveMultiplier(policy,new[]{Effect(yield,-0.2)});
        Assert.True(weak.HasValue&&weak.Value>1.0&&weak.Value<strong!.Value);
        Assert.True(strong!.Value<max!.Value);
        Assert.Equal(1.30,Math.Round(max!.Value,6));
        Assert.Equal(0.85,Math.Round(poor!.Value,6));

        var invalid=BaseSeedPricingContent.DefaultPack();
        invalid.Criteria!.Add(new SeedPricingCriterionConfig
        {
            EffectId=BaseOfficialContent.OwnerId+".effect.unknown",
            Weight=1,
            Direction=EvaluationCurveKind.Positive,
            Min=0,
            Max=1
        });
        var invalidResult=SeedPricingContentValidator.Validate(
            new Dictionary<string,SeedPricingContentPack>{[BaseOfficialContent.OwnerId]=invalid},
            BaseEvaluationContent.OfficialKnownEffectIds());
        Assert.Null(invalidResult.Policy);
        Assert.NotEmpty(invalidResult.Diagnostics);
    }

    [Fact]
    public void HostPriceCacheSeparatesSeedBreedingValueFromHarvestMarketValueAndResetsOnRevision()
    {
        var (core,_)=B2TestSupport.LoadOfficial();
        string species=B2TestSupport.SpeciesId("parsnip");
        var initial=core.InitialMaterials.Create(species);
        var elite=B2TestSupport.WithGenes(initial,("MarketValue",new[]{"V","V"}));
        var tracked=B2TestSupport.TrackMaterial(core,elite,"m-r5");
        string binding=MaterialBindingCodec.Encode(new(1,"b2-save","m-r5"));
        TrackedMaterial? Find(string id)=>id=="m-r5"?tracked:null;
        var effects=new HashSet<string>(StringComparer.Ordinal){BaseOfficialContent.MarketValueEffectId};
        var cache=new HostMarketPriceCache();
        long revision=1;
        double seedValue=1.12;
        Func<HostSeedValueRequest,double?> resolver=_=>seedValue;
        double? Resolve(object item,string itemId)=>cache.Resolve(item,binding,itemId,1,"b2-save",1,
            "rules",core.Bindings,core.Phenotypes,effects,Find,resolver,revision);

        object seedItem=new();
        object harvestItem=new();
        Assert.Equal(1.12,Resolve(seedItem,"(O)472"));
        Assert.Equal(1.35,Resolve(harvestItem,"(O)24"));
        Assert.Equal(1,cache.SeedPolicyEvaluationCount);
        seedValue=1.25;
        revision=2;
        object seedItem2=new();
        Assert.Equal(1.25,Resolve(seedItem2,"(O)472"));
        Assert.Equal(1.35,cache.Resolve(new object(),binding,"(O)24",1,"b2-save",1,"rules",
            core.Bindings,core.Phenotypes,effects,Find,resolver,revision));
        Assert.True(cache.ContextResetCount>=1);
        Assert.Equal(2,cache.SeedPolicyEvaluationCount);
    }

    [Fact]
    public void OfficialNpcPreferenceContentCoversConfiguredVanillaResidentsAndSupportsOverrides()
    {
        var (_,catalog)=B2TestSupport.LoadOfficial();
        string directory=B2TestSupport.BaseDirectory();
        var asset=BaseNpcPreferenceContent.LoadAsset(directory);
        var validation=NpcPreferenceContentValidator.Validate(asset,catalog);
        Assert.Empty(validation.Diagnostics);
        var table=Assert.IsType<NpcPreferenceTable>(validation.Table);
        var official=BaseNpcPreferenceContent.ParseAsset(File.ReadAllText(
            Path.Combine(directory,"assets","npc_preferences.json")))[BaseOfficialContent.OwnerId];
        var defaults=BaseNpcPreferenceContent.DefaultPack();
        Assert.Equal(defaults.Settings!.HighMatchMin,official.Settings!.HighMatchMin);
        Assert.Equal(defaults.Settings.SevereMismatchMax,official.Settings.SevereMismatchMax);
        Assert.Equal(defaults.Settings.HighMatchLoveBonusPercent,official.Settings.HighMatchLoveBonusPercent);
        Assert.Equal(defaults.Npcs!.Select(item=>item.NpcId),official.Npcs!.Select(item=>item.NpcId));
        Assert.Equal(defaults.Npcs!.Select(item=>item.Preferences!.Count),
            official.Npcs!.Select(item=>item.Preferences!.Count));
        Assert.Equal(34,table.Count);
        Assert.Equal(NpcPreferenceThresholds.Default,table.Thresholds);
        Assert.NotNull(table.Find("Abigail"));
        Assert.NotNull(table.Find("Evelyn"));
        Assert.Null(table.Find("UnconfiguredResident"));
        var known=catalog.Effects.Select(effect=>effect.Id).ToHashSet(StringComparer.Ordinal);
        Assert.All(table.Entries.SelectMany(entry=>entry.Preferences),
            preference=>Assert.Contains(preference.EffectId,known));

        var thirdParty=new NpcPreferenceContentPack
        {
            OwnerId="Example.R5",
            Version="1.0.0",
            Npcs=new List<NpcPreferenceNpcConfig>
            {
                new()
                {
                    NpcId="Abigail",
                    Priority=5,
                    Preferences=new List<NpcTraitPreferenceConfig>
                    {
                        new()
                        {
                            EffectId=BaseOfficialContent.OwnerId+".effect.sweetness",
                            Direction=EvaluationCurveKind.Positive,
                            Weight=2,
                            Min=0,
                            Max=1
                        }
                    }
                },
                new()
                {
                    NpcId="ThirdParty.Resident",
                    Preferences=new List<NpcTraitPreferenceConfig>
                    {
                        new()
                        {
                            EffectId=BaseOfficialContent.OwnerId+".effect.aroma",
                            Direction=EvaluationCurveKind.Positive,
                            Weight=1,
                            Min=0,
                            Max=1
                        }
                    }
                },
                new()
                {
                    NpcId="Invalid.Resident",
                    Preferences=new List<NpcTraitPreferenceConfig>
                    {
                        new()
                        {
                            EffectId="Missing.effect",
                            Direction=EvaluationCurveKind.Positive,
                            Weight=1,
                            Min=0,
                            Max=1
                        }
                    }
                }
            }
        };
        var merged=new Dictionary<string,NpcPreferenceContentPack>(asset,StringComparer.Ordinal)
        {
            [thirdParty.OwnerId]=thirdParty
        };
        var overridden=NpcPreferenceContentValidator.Validate(merged,catalog);
        Assert.Contains(overridden.Diagnostics,message=>message.Contains("Invalid.Resident",StringComparison.Ordinal));
        var overrideTable=Assert.IsType<NpcPreferenceTable>(overridden.Table);
        Assert.Single(Assert.IsType<NpcPreferenceProfile>(overrideTable.Find("Abigail")).Preferences);
        Assert.NotNull(overrideTable.Find("ThirdParty.Resident"));
        Assert.Null(overrideTable.Find("Invalid.Resident"));
    }

    [Fact]
    public void NpcPreferenceEngineAppliesBoundedTasteTableBonusAndEvidenceDiscoveryRules()
    {
        var thresholds=NpcPreferenceThresholds.Default;
        var loveProfile=new NpcPreferenceProfile("Resident",null,
            new[]
            {
                new NpcTraitPreferenceDefinition(BaseOfficialContent.OwnerId+".effect.sweetness",1,
                    new EvaluationCurveDefinition(EvaluationCurveKind.Positive,0,1))
            });
        string sweetness=BaseOfficialContent.OwnerId+".effect.sweetness";
        var high=EvaluationPhenotypeInput.Trusted(new Dictionary<string,PhenotypeEntry>
        {
            [sweetness]=PhenotypeEntry.Numeric(0.9m)
        });
        var loved=NpcPreferenceEngine.Evaluate(loveProfile,high,thresholds,(int)NpcGiftTaste.Love);
        Assert.Equal(NpcPreferenceMatchLevel.HighMatch,loved.MatchLevel);
        Assert.Equal((int)NpcGiftTaste.Love,loved.FinalTaste);
        Assert.True(loved.BonusEligible);
        Assert.Equal(10,loved.BonusPercent);
        Assert.Single(loved.EffectiveTraits);
        Assert.Single(NpcPreferenceEngine.CreateDiscoveries(loved));
        var liked=NpcPreferenceEngine.Evaluate(loveProfile,high,thresholds,(int)NpcGiftTaste.Like);
        Assert.Equal((int)NpcGiftTaste.Love,liked.FinalTaste);
        Assert.False(liked.BonusEligible);
        var hated=NpcPreferenceEngine.Evaluate(loveProfile,high,thresholds,(int)NpcGiftTaste.Hate);
        Assert.Equal((int)NpcGiftTaste.Hate,hated.FinalTaste);
        Assert.False(hated.BonusEligible);

        var inverseProfile=new NpcPreferenceProfile("Resident",null,
            new[]
            {
                new NpcTraitPreferenceDefinition(BaseOfficialContent.OwnerId+".effect.spiciness",1,
                    new EvaluationCurveDefinition(EvaluationCurveKind.Inverse,0,1))
            });
        var severe=EvaluationPhenotypeInput.Trusted(new Dictionary<string,PhenotypeEntry>
        {
            [BaseOfficialContent.OwnerId+".effect.spiciness"]=PhenotypeEntry.Numeric(0.95m)
        });
        foreach(var (vanilla,expected) in new[]
                {
                    ((int)NpcGiftTaste.Love,(int)NpcGiftTaste.Like),
                    ((int)NpcGiftTaste.Like,(int)NpcGiftTaste.Neutral),
                    ((int)NpcGiftTaste.Neutral,(int)NpcGiftTaste.Dislike),
                    ((int)NpcGiftTaste.Dislike,(int)NpcGiftTaste.Hate),
                    ((int)NpcGiftTaste.Hate,(int)NpcGiftTaste.Hate)
                })
        {
            var result=NpcPreferenceEngine.Evaluate(inverseProfile,severe,thresholds,vanilla);
            Assert.Equal(NpcPreferenceMatchLevel.SevereMismatch,result.MatchLevel);
            Assert.Equal(expected,result.FinalTaste);
            Assert.False(result.BonusEligible);
        }

        var missing=EvaluationPhenotypeInput.Trusted(new Dictionary<string,PhenotypeEntry>
        {
            [BaseOfficialContent.OwnerId+".effect.aroma"]=PhenotypeEntry.Blocked(),
            [BaseOfficialContent.OwnerId+".effect.sweetness"]=PhenotypeEntry.Discrete(new[]{"#FF0000"})
        });
        var neutral=NpcPreferenceEngine.Evaluate(loveProfile,missing,thresholds,(int)NpcGiftTaste.Love);
        Assert.Equal(NpcPreferenceMatchLevel.Normal,neutral.MatchLevel);
        Assert.Equal((int)NpcGiftTaste.Love,neutral.FinalTaste);
        Assert.Empty(neutral.EffectiveTraits);
        Assert.Empty(NpcPreferenceEngine.CreateDiscoveries(neutral));
    }

    [Fact]
    public void NpcPreferenceDifficultyProjectionPersistsDiscoveriesAndFeedsGenericHudText()
    {
        var (_,catalog)=B2TestSupport.LoadOfficial();
        var profile=new NpcPreferenceProfile("Abigail","Abigail",
            new[]
            {
                new NpcTraitPreferenceDefinition(BaseOfficialContent.OwnerId+".effect.sweetness",1.5m,
                    new EvaluationCurveDefinition(EvaluationCurveKind.Positive,0,1))
            });
        string key=NpcPreferencePresentation.DiscoveryKey("Abigail",profile.Preferences[0].EffectId);
        foreach(var file in new[]{"default.json","zh.json"})
        {
            var text=new GeneticsBrowserText(B2TestSupport.FileTranslator(file));
            string effectName=text.EffectName(profile.Preferences[0].EffectId);
            var casual=NpcPreferencePresentation.BuildDetail(profile,new HashSet<string>(),ResearchDifficulty.Casual,text);
            Assert.Single(casual.Sections);
            Assert.Equal(effectName,casual.Sections[0].Rows[0].Label);
            var normalHidden=NpcPreferencePresentation.BuildDetail(profile,new HashSet<string>(),
                ResearchDifficulty.Normal,text);
            Assert.Empty(normalHidden.Sections);
            var normalKnown=NpcPreferencePresentation.BuildDetail(profile,new HashSet<string>(new[]{key},StringComparer.Ordinal),
                ResearchDifficulty.Normal,text);
            Assert.Single(normalKnown.Sections);
            var hard=NpcPreferencePresentation.BuildDetail(profile,new HashSet<string>(new[]{key},StringComparer.Ordinal),
                ResearchDifficulty.Hard,text);
            Assert.Empty(hard.Sections);
            Assert.DoesNotContain(effectName,hard.Note,StringComparison.OrdinalIgnoreCase);
        }

        var state=new CodexSaveState();
        var session=new CodexSession();
        session.LoadHost(state,true,"r5-session");
        var discovery=new NpcPreferenceDiscoveryEntry
        {
            NpcId="Abigail",EffectId=BaseOfficialContent.OwnerId+".effect.sweetness",
            Evidence=NpcPreferenceDiscoveryEvidence.HighMatch
        };
        Assert.Equal(CodexMutationResult.Applied,
            session.RecordNpcPreferenceDiscoveries(new[]{discovery},out var added));
        Assert.Single(added);
        Assert.Equal(CodexMutationResult.NoChange,
            session.RecordNpcPreferenceDiscoveries(new[]{discovery},out var duplicate));
        Assert.Empty(duplicate);
        string encoded=CodexSaveStateCodec.Encode(state);
        Assert.True(CodexSaveStateCodec.TryDecode(encoded,out var decoded));
        Assert.Single(decoded!.NpcPreferenceDiscoveries);
        Assert.False(CodexSaveStateCodec.TryDecode(encoded.Replace("\"NpcPreferenceDiscoveries\":[",
            "\"NpcPreferenceDiscoveries\":null,\"Ignored\":[",StringComparison.Ordinal),out _));
        var guest=new CodexSession();
        guest.LoadGuest();
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.RecordNpcPreferenceDiscoveries(new[]{discovery},out _));

        var evaluation=new NpcPreferenceEvaluation("Abigail",(int)NpcGiftTaste.Love,(int)NpcGiftTaste.Love,
            NpcPreferenceMatchLevel.HighMatch,9000,true,10,
            new[]{new NpcPreferenceTraitEvidence(discovery.EffectId,1.5m,9000)});
        var plan=new NpcGiftPreferencePlan(profile,evaluation,
            NpcPreferenceEngine.CreateDiscoveries(evaluation));
        var en=new GeneticsBrowserText(B2TestSupport.FileTranslator("default.json"));
        string detailed=NpcPreferenceFeedbackFormatter.Format(plan,new[]{discovery},ResearchDifficulty.Normal,en);
        Assert.Contains("strong match",detailed,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Sweetness",detailed,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("+10%",detailed,StringComparison.Ordinal);
        string vague=NpcPreferenceFeedbackFormatter.Format(plan,new[]{discovery},ResearchDifficulty.Hard,en);
        Assert.DoesNotContain("Sweetness",vague,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("10%",vague,StringComparison.Ordinal);
    }
}
