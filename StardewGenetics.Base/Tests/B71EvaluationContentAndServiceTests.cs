using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B71EvaluationContentAndServiceTests
{
    private const string Yield="StardewGenetics.Base.effect.yield_bonus";
    private const string Growth="StardewGenetics.Host.effect.growth_speed";
    private const string Sweetness="StardewGenetics.Base.effect.sweetness";
    private const string Acidity="StardewGenetics.Base.effect.acidity";
    private const string Aroma="StardewGenetics.Base.effect.aroma";
    private const string Spiciness="StardewGenetics.Base.effect.spiciness";
    private const string Nutrition="StardewGenetics.Base.effect.nutrition_multiplier";
    private const string Healing="StardewGenetics.Base.effect.healing_multiplier";
    private const string Processing="StardewGenetics.Base.effect.processing_bonus";
    private const string Market="StardewGenetics.Base.effect.market_value_multiplier";
    private const string Gloss="StardewGenetics.Base.effect.fruit_gloss";

    private static IReadOnlyCollection<string> KnownOfficial()=>BaseEvaluationContent.OfficialKnownEffectIds();

    private static IReadOnlyCollection<string> KnownWith(params string[] extra)
    {
        var set=new HashSet<string>(KnownOfficial(),StringComparer.Ordinal);
        foreach(var id in extra)set.Add(id);
        return set;
    }

    private static EvaluationGradeThresholds GradeThresholds()=>new();
    private static EvaluationGradeThresholdsConfig GradeThresholdsConfig()=>new();

    private static EvaluationEconomicEffectsConfig EconomicConfig()=>BaseEvaluationContent.DefaultEconomicEffectsConfig();

    private static EvaluationProcessingMappingsConfig ProcessingConfig()=>
        BaseProcessingContent.DefaultMappingsConfig();

    private static EvaluationContentPack Pack(string owner,IEnumerable<EvaluationRuleConfig> rules,
        EvaluationGradeThresholdsConfig? thresholds=null,bool includeContracts=false)
    {
        var pack=new EvaluationContentPack
        {
            FormatVersion=BaseEvaluationContent.CurrentFormatVersion,
            OwnerId=owner,
            Version="1.0.0",
            GradeThresholds=thresholds??GradeThresholdsConfig(),
            Rules=rules.ToList()
        };
        if(includeContracts||owner==BaseOfficialContent.OwnerId)
        {
            pack.EconomicEffects=EconomicConfig();
            pack.ProcessingMappings=ProcessingConfig();
        }
        if(owner==BaseOfficialContent.OwnerId)pack.Tasting=BaseEvaluationContent.DefaultTastingConfig();
        return pack;
    }

    private static EvaluationRuleConfig RuleCfg(string ruleId,string useId,EvaluationRuleLayer? layer,
        EvaluationCriterionConfig[] criteria,IEnumerable<string>? species=null,IEnumerable<string>? machines=null,
        IEnumerable<string>? categories=null,IEnumerable<string>? items=null,
        IEnumerable<string>? productKinds=null,IEnumerable<EvaluationSubjectKind>? kinds=null)=>
        new()
        {
            RuleId=ruleId,UseId=useId,Layer=layer,
            SubjectKinds=(kinds??new[]{EvaluationSubjectKind.RawMaterial}).ToList(),
            SpeciesIds=species?.ToList()??new List<string>(),
            MachineIds=machines?.ToList()??new List<string>(),
            Categories=categories?.ToList()??new List<string>(),
            ItemIds=items?.ToList()??new List<string>(),
            ProductKinds=productKinds?.ToList()??new List<string>(),
            Criteria=criteria.ToList()
        };

    private static EvaluationCriterionConfig Crit(string effectId,decimal weight,EvaluationMissingPolicy missing,
        EvaluationCurveConfig curve)=>new(){EffectId=effectId,Weight=weight,Missing=missing,Curve=curve};

    private static EvaluationCurveConfig ConstCurve(int score)=>
        new(){Type=EvaluationCurveKind.Threshold,Points=new(){new(){UpTo=null,Score=score}}};

    private static EvaluationCurveConfig Pos(decimal min,decimal max)=>
        new(){Type=EvaluationCurveKind.Positive,Min=min,Max=max};

    private static EvaluationCurveConfig Thr(params (decimal? UpTo,int Score)[] points)=>new()
    {
        Type=EvaluationCurveKind.Threshold,
        Points=points.Select(point=>new EvaluationThresholdPointConfig{UpTo=point.UpTo,Score=point.Score}).ToList()
    };

    private static EvaluationCriterionConfig ConstCriterion(string effectId,int score,
        EvaluationMissingPolicy missing=EvaluationMissingPolicy.Required)=>Crit(effectId,1m,missing,ConstCurve(score));

    private static EvaluationRuleConfig ConstRule(string ruleId,string useId,EvaluationRuleLayer? layer,int score,
        IEnumerable<string>? species=null,IEnumerable<string>? machines=null,IEnumerable<string>? categories=null,
        IEnumerable<string>? items=null,IEnumerable<string>? productKinds=null,
        IEnumerable<EvaluationSubjectKind>? kinds=null)=>RuleCfg(ruleId,useId,layer,
            new[]{ConstCriterion(Yield,score)},species,machines,categories,items,productKinds,kinds);

    private static EvaluationContentValidationResult Validate(IReadOnlyCollection<string>? known,
        params (string Key,EvaluationContentPack Pack)[] packs)
    {
        var dict=new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal);
        foreach(var (key,pack) in packs)dict[key]=pack;
        return EvaluationContentValidator.Validate(dict,known??KnownOfficial());
    }

    private static EvaluationRuleSet OfficialRuleSet()
    {
        var asset=BaseEvaluationContent.LoadAsset(B2TestSupport.BaseDirectory());
        var result=EvaluationContentValidator.Validate(asset,KnownOfficial());
        Assert.Empty(result.Diagnostics);
        return result.RuleSet;
    }

    private static EvaluationRuleSet BaseRuleSet(params EvaluationRuleConfig[] rules)
    {
        var result=Validate(KnownOfficial(),(BaseOfficialContent.OwnerId,
            Pack(BaseOfficialContent.OwnerId,rules)));
        Assert.Empty(result.Diagnostics);
        return result.RuleSet;
    }

    private static EvaluationPhenotypeInput Pheno(params (string EffectId,decimal Value)[] effects)=>
        EvaluationPhenotypeInput.Trusted(effects.ToDictionary(item=>item.EffectId,
            item=>PhenotypeEntry.Numeric(item.Value),StringComparer.Ordinal));

    private static EvaluationContext Context(string useId,int decimals=2,
        EvaluationAuthority authority=EvaluationAuthority.LocalAuthoritative,string scope="save-a",
        bool allowExplicit=true)=>new(useId,authority,decimals,scope,allowExplicit);

    private static EvaluationSubject Raw(string? species="StardewGenetics.Base.species.crop.parsnip",
        string? category="crop",string? item="(O)24")=>EvaluationSubject.RawMaterial(species,item,category);

    private static EvaluationRuleDefinition ExplicitRule(string id,string useId,int score,
        IEnumerable<string>? species=null,IEnumerable<string>? categories=null,
        EvaluationRuleLayer layer=EvaluationRuleLayer.PlayerExplicit,
        decimal weight=1m,string effectId=Yield)=>
        new("StardewGenetics.Player","player","StardewGenetics.Player."+id,useId,layer,
            new[]{EvaluationSubjectKind.RawMaterial},
            (species??Array.Empty<string>()).ToArray(),Array.Empty<string>(),
            (categories??Array.Empty<string>()).ToArray(),Array.Empty<string>(),Array.Empty<string>(),
            new[]
            {
                new EvaluationCriterionDefinition(effectId,weight,EvaluationMissingPolicy.Required,
                    new EvaluationCurveDefinition(EvaluationCurveKind.Threshold,null,null,null,null,
                        new[]{new EvaluationThresholdPoint(null,score)}))
            },GradeThresholds());

    [Fact]
    public void MultipleUsesEvaluateIndependentlyWithoutAggregateScore()
    {
        var service=new EvaluationService(()=>OfficialRuleSet());
        var phenotype=Pheno((Yield,0.3m),(Growth,1.15m),(Nutrition,1.25m),(Healing,1.2m),
            (Sweetness,0.8m),(Acidity,0.3m),(Aroma,0.5m),(Spiciness,0.2m),
            (Processing,0.25m),(Market,1.15m),(Gloss,0.6m));
        var subject=Raw(category:"flower");
        var results=service.EvaluateAllAuthoritative(subject,phenotype,
            Context(BaseEvaluationContent.ProductionUseId));
        Assert.Equal(6,results.Count);
        Assert.Equal(new[]
        {
            BaseEvaluationContent.CommercialUseId,BaseEvaluationContent.CookingUseId,
            BaseEvaluationContent.FreshEatingUseId,BaseEvaluationContent.OrnamentalUseId,
            BaseEvaluationContent.ProcessingUseId,BaseEvaluationContent.ProductionUseId
        }.OrderBy(id=>id,StringComparer.Ordinal),results.Select(result=>result.UseId).ToArray());
        Assert.All(results,result=>Assert.Equal(EvaluationStatus.Evaluated,result.Status));
        int fresh=results.Single(result=>result.UseId==BaseEvaluationContent.FreshEatingUseId).RawScoreFixed!.Value;
        int processing=results.Single(result=>result.UseId==BaseEvaluationContent.ProcessingUseId).RawScoreFixed!.Value;
        int commercial=results.Single(result=>result.UseId==BaseEvaluationContent.CommercialUseId).RawScoreFixed!.Value;
        Assert.NotEqual(fresh,processing);
        Assert.NotEqual(fresh,commercial);
        Assert.NotEqual(processing,commercial);
        Assert.DoesNotContain(typeof(EvaluationResult).GetProperties(),
            property=>property.Name.Contains("Total",StringComparison.OrdinalIgnoreCase)||
                property.Name.Contains("Aggregate",StringComparison.OrdinalIgnoreCase)||
                property.Name.Contains("Composite",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(typeof(EvaluationProjection).GetProperties(),
            property=>property.Name.Contains("Total",StringComparison.OrdinalIgnoreCase)||
                property.Name.Contains("Aggregate",StringComparison.OrdinalIgnoreCase)||
                property.Name.Contains("Composite",StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SpeciesMachineCategoryItemAndProductKindMatchingSelectCorrectRules()
    {
        string useSpecies=BaseOfficialContent.OwnerId+".use.test_species";
        string useMachine=BaseOfficialContent.OwnerId+".use.test_machine";
        string useInferred=BaseOfficialContent.OwnerId+".use.test_inferred";
        var set=BaseRuleSet(
            ConstRule(BaseOfficialContent.OwnerId+".rule.sp.base",useSpecies,
                EvaluationRuleLayer.BaseDefault,1000),
            ConstRule(BaseOfficialContent.OwnerId+".rule.sp.category",useSpecies,
                EvaluationRuleLayer.Category,2000,categories:new[]{"fruit"}),
            ConstRule(BaseOfficialContent.OwnerId+".rule.sp.species",useSpecies,
                EvaluationRuleLayer.SpeciesOrMachine,3000,species:new[]{"species.alpha"}),
            ConstRule(BaseOfficialContent.OwnerId+".rule.mc.base",useMachine,
                EvaluationRuleLayer.BaseDefault,1000),
            RuleCfg(BaseOfficialContent.OwnerId+".rule.mc.item",useMachine,EvaluationRuleLayer.Category,
                new[]{ConstCriterion(Yield,2000)},items:new[]{"(O)24"}),
            RuleCfg(BaseOfficialContent.OwnerId+".rule.mc.machine",useMachine,
                EvaluationRuleLayer.SpeciesOrMachine,new[]{ConstCriterion(Yield,3000)},
                machines:new[]{"keg"},kinds:new[]{EvaluationSubjectKind.ProcessedProduct}),
            RuleCfg(BaseOfficialContent.OwnerId+".rule.mc.product",useMachine,EvaluationRuleLayer.Category,
                new[]{ConstCriterion(Yield,4000)},productKinds:new[]{"wine"},
                kinds:new[]{EvaluationSubjectKind.ProcessedProduct}),
            ConstRule(BaseOfficialContent.OwnerId+".rule.inf.base",useInferred,
                EvaluationRuleLayer.BaseDefault,1000),
            RuleCfg(BaseOfficialContent.OwnerId+".rule.inf.species",useInferred,null,
                new[]{ConstCriterion(Yield,5000)},species:new[]{"species.beta"}));
        Assert.Equal(EvaluationRuleLayer.SpeciesOrMachine,
            set.Rules.Single(rule=>rule.RuleId.EndsWith(".inf.species",StringComparison.Ordinal)).Layer);
        var service=new EvaluationService(()=>set);
        var phenotype=Pheno((Yield,0.5m));
        Assert.Equal(3000,service.EvaluateAuthoritative(Raw(species:"species.alpha",category:"fruit"),
            phenotype,Context(useSpecies)).RawScoreFixed);
        Assert.Equal(2000,service.EvaluateAuthoritative(Raw(species:"species.beta",category:"fruit"),
            phenotype,Context(useSpecies)).RawScoreFixed);
        Assert.Equal(1000,service.EvaluateAuthoritative(Raw(species:"species.gamma",category:"vegetable"),
            phenotype,Context(useSpecies)).RawScoreFixed);
        Assert.Equal(5000,service.EvaluateAuthoritative(Raw(species:"species.beta",category:"vegetable"),
            phenotype,Context(useInferred)).RawScoreFixed);
        Assert.Equal(1000,service.EvaluateAuthoritative(Raw(species:"species.gamma",category:"vegetable"),
            phenotype,Context(useInferred)).RawScoreFixed);
        var kegWine=EvaluationSubject.ProcessedProduct("wine","species.alpha","keg","processed");
        var jarWine=EvaluationSubject.ProcessedProduct("wine","species.alpha","jar","processed");
        var kegJuice=EvaluationSubject.ProcessedProduct("juice","species.alpha","keg","processed");
        Assert.Equal(3000,service.EvaluateAuthoritative(kegWine,phenotype,Context(useMachine)).RawScoreFixed);
        Assert.Equal(4000,service.EvaluateAuthoritative(jarWine,phenotype,Context(useMachine)).RawScoreFixed);
        Assert.Equal(3000,service.EvaluateAuthoritative(kegJuice,phenotype,Context(useMachine)).RawScoreFixed);
        Assert.Equal(2000,service.EvaluateAuthoritative(Raw(item:"(O)24",category:"vegetable"),
            phenotype,Context(useMachine)).RawScoreFixed);
        Assert.Equal(1000,service.EvaluateAuthoritative(Raw(item:"(O)99",category:"vegetable"),
            phenotype,Context(useMachine)).RawScoreFixed);
    }

    [Fact]
    public void PriorityChainFallsBackThroughLayersAndExplicitOverride()
    {
        string useId=BaseOfficialContent.OwnerId+".use.test_priority";
        var set=BaseRuleSet(
            ConstRule(BaseOfficialContent.OwnerId+".rule.pr.base",useId,EvaluationRuleLayer.BaseDefault,1000),
            ConstRule(BaseOfficialContent.OwnerId+".rule.pr.category",useId,EvaluationRuleLayer.Category,2000,
                categories:new[]{"fruit"}),
            ConstRule(BaseOfficialContent.OwnerId+".rule.pr.species",useId,
                EvaluationRuleLayer.SpeciesOrMachine,3000,species:new[]{"species.alpha"}));
        var service=new EvaluationService(()=>set);
        var phenotype=Pheno((Yield,0.5m));
        var alpha=Raw(species:"species.alpha",category:"fruit");
        Assert.Equal(3000,service.EvaluateAuthoritative(alpha,phenotype,Context(useId)).RawScoreFixed);
        Assert.Equal(2000,service.EvaluateAuthoritative(Raw(species:"species.beta",category:"fruit"),
            phenotype,Context(useId)).RawScoreFixed);
        Assert.Equal(1000,service.EvaluateAuthoritative(Raw(species:"species.gamma",category:"vegetable"),
            phenotype,Context(useId)).RawScoreFixed);
        var matchingExplicit=ExplicitRule("matching",useId,4000,species:new[]{"species.alpha"});
        var overridden=service.EvaluateAuthoritative(alpha,phenotype,Context(useId),new[]{matchingExplicit});
        Assert.Equal(4000,overridden.RawScoreFixed);
        Assert.Equal(EvaluationRuleLayer.PlayerExplicit,overridden.RuleSource!.Layer);
        Assert.Equal("StardewGenetics.Player",overridden.RuleSource.OwnerId);
        var nonMatching=ExplicitRule("other",useId,4000,species:new[]{"species.beta"});
        Assert.Equal(3000,service.EvaluateAuthoritative(alpha,phenotype,Context(useId),new[]{nonMatching}).RawScoreFixed);
        Assert.Equal(3000,service.EvaluateAuthoritative(alpha,phenotype,Context(useId,allowExplicit:false),
            new[]{matchingExplicit}).RawScoreFixed);
        Assert.Equal(4000,service.EvaluateAuthoritative(alpha,phenotype,
            Context(useId,authority:EvaluationAuthority.HostAuthoritative),new[]{matchingExplicit}).RawScoreFixed);
        Assert.Equal(EvaluationStatus.MissingTrustedInput,service.EvaluateAuthoritative(alpha,phenotype,
            Context(useId,authority:EvaluationAuthority.GuestUnverified),new[]{matchingExplicit}).Status);
        var invalidLayer=ExplicitRule("bad-layer",useId,4000,species:new[]{"species.alpha"},
            layer:EvaluationRuleLayer.BaseDefault);
        var invalidLayerResult=service.EvaluateAuthoritative(alpha,phenotype,Context(useId),new[]{invalidLayer});
        Assert.Equal(EvaluationStatus.NotEvaluable,invalidLayerResult.Status);
        Assert.Null(invalidLayerResult.RawScoreFixed);
        Assert.Contains(invalidLayerResult.Diagnostics,message=>message.Contains("PlayerExplicit",StringComparison.Ordinal));
        var invalidWeight=ExplicitRule("bad-weight",useId,4000,species:new[]{"species.alpha"},weight:0m);
        var invalidWeightResult=service.EvaluateAuthoritative(alpha,phenotype,Context(useId),new[]{invalidWeight});
        Assert.Equal(EvaluationStatus.NotEvaluable,invalidWeightResult.Status);
        var explicitCategory=ExplicitRule("category",useId,5000,categories:new[]{"fruit"});
        Assert.Equal(5000,service.EvaluateAuthoritative(alpha,phenotype,Context(useId),
            new[]{explicitCategory}).RawScoreFixed);
    }

    [Fact]
    public void SamePriorityIdenticalRulesDeduplicateDeterministicallyAndConflictsFailClosed()
    {
        string useId=BaseOfficialContent.OwnerId+".use.test_conflict";
        var basePack=Pack(BaseOfficialContent.OwnerId,new[]
        {
            ConstRule(BaseOfficialContent.OwnerId+".rule.cf.base",useId,
                EvaluationRuleLayer.BaseDefault,1000)
        });
        var identicalA=Pack("Example.A",new[]
        {
            ConstRule("Example.A.rule.same",useId,EvaluationRuleLayer.SpeciesOrMachine,7000,
                species:new[]{"species.alpha"})
        });
        var identicalB=Pack("Example.B",new[]
        {
            ConstRule("Example.B.rule.same",useId,EvaluationRuleLayer.SpeciesOrMachine,7000,
                species:new[]{"species.alpha"})
        });
        var first=Validate(KnownOfficial(),(BaseOfficialContent.OwnerId,basePack),
            ("Example.A",identicalA),("Example.B",identicalB));
        var second=Validate(KnownOfficial(),(BaseOfficialContent.OwnerId,basePack),
            ("Example.B",identicalB),("Example.A",identicalA));
        Assert.Empty(first.Diagnostics);
        Assert.Empty(second.Diagnostics);
        Assert.Equal(first.RuleSet.Fingerprint,second.RuleSet.Fingerprint);
        var serviceA=new EvaluationService(()=>first.RuleSet);
        var serviceB=new EvaluationService(()=>second.RuleSet);
        var phenotype=Pheno((Yield,0.5m));
        var resultA=serviceA.EvaluateAuthoritative(Raw(species:"species.alpha"),phenotype,Context(useId));
        var resultB=serviceB.EvaluateAuthoritative(Raw(species:"species.alpha"),phenotype,Context(useId));
        Assert.Equal(EvaluationStatus.Evaluated,resultA.Status);
        Assert.Equal(7000,resultA.RawScoreFixed);
        Assert.Equal(resultA.RawScoreFixed,resultB.RawScoreFixed);
        Assert.Equal(resultA.RuleSource,resultB.RuleSource);
        Assert.Equal("Example.A",resultA.RuleSource!.OwnerId);
        Assert.Equal(resultA.Diagnostics,resultB.Diagnostics);
        Assert.Contains(resultA.Diagnostics,message=>message.Contains("deduplicated",StringComparison.Ordinal));

        var conflictA=Pack("Example.A",new[]
        {
            ConstRule("Example.A.rule.conflict",useId,EvaluationRuleLayer.SpeciesOrMachine,7000,
                species:new[]{"species.alpha"})
        });
        var conflictB=Pack("Example.B",new[]
        {
            ConstRule("Example.B.rule.conflict",useId,EvaluationRuleLayer.SpeciesOrMachine,8000,
                species:new[]{"species.alpha"})
        });
        var conflictFirst=Validate(KnownOfficial(),(BaseOfficialContent.OwnerId,basePack),
            ("Example.A",conflictA),("Example.B",conflictB));
        var conflictSecond=Validate(KnownOfficial(),(BaseOfficialContent.OwnerId,basePack),
            ("Example.B",conflictB),("Example.A",conflictA));
        var conflictResultA=new EvaluationService(()=>conflictFirst.RuleSet).EvaluateAuthoritative(
            Raw(species:"species.alpha"),phenotype,Context(useId));
        var conflictResultB=new EvaluationService(()=>conflictSecond.RuleSet).EvaluateAuthoritative(
            Raw(species:"species.alpha"),phenotype,Context(useId));
        Assert.Equal(EvaluationStatus.NotEvaluable,conflictResultA.Status);
        Assert.Null(conflictResultA.RawScoreFixed);
        Assert.Null(conflictResultA.Grade);
        Assert.Equal(conflictResultA.Diagnostics,conflictResultB.Diagnostics);
        Assert.Equal(conflictResultA.RulesFingerprint,conflictResultB.RulesFingerprint);
        string diagnostic=Assert.Single(conflictResultA.Diagnostics);
        Assert.Contains("Conflicting rules",diagnostic,StringComparison.Ordinal);
        Assert.True(diagnostic.IndexOf("Example.A/Example.A.rule.conflict",StringComparison.Ordinal)<
            diagnostic.IndexOf("Example.B/Example.B.rule.conflict",StringComparison.Ordinal));
        // 高优先级层冲突不回退到低优先级默认规则。
        Assert.Equal(EvaluationStatus.NotEvaluable,conflictResultA.Status);
        Assert.NotEqual(1000,conflictResultA.RawScoreFixed);
    }

    [Fact]
    public void CustomTraitAndCustomUseParticipateWithoutAlgorithmChanges()
    {
        string customUse="Example.Pack.use.nouvelle";
        string umami="Example.Pack.effect.umami";
        string crunch="Example.Pack.effect.crunch";
        var thirdParty=Pack("Example.Pack",new[]
        {
            RuleCfg("Example.Pack.rule.nouvelle",customUse,EvaluationRuleLayer.BaseDefault,new[]
            {
                Crit(umami,2m,EvaluationMissingPolicy.Required,Pos(0m,1m)),
                Crit(crunch,1m,EvaluationMissingPolicy.Optional,
                    Thr((0.5m,3000),(null,9000)))
            })
        });
        var official=BaseEvaluationContent.LoadAsset(B2TestSupport.BaseDirectory())[BaseOfficialContent.OwnerId];
        var result=Validate(KnownWith(umami,crunch),(BaseOfficialContent.OwnerId,official),
            ("Example.Pack",thirdParty));
        Assert.Empty(result.Diagnostics);
        var rule=Assert.Single(result.RuleSet.Rules,item=>item.RuleId=="Example.Pack.rule.nouvelle");
        var both=EvaluationEngine.Evaluate(rule,Pheno((umami,0.75m),(crunch,0.5m)),
            Context(customUse),"rules");
        Assert.Equal(EvaluationStatus.Evaluated,both.Status);
        Assert.Equal(6000,both.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Good,both.Grade);
        var onlyUmami=EvaluationEngine.Evaluate(rule,Pheno((umami,0.75m)),Context(customUse),"rules");
        Assert.Equal(7500,onlyUmami.RawScoreFixed);
        var missing=EvaluationEngine.Evaluate(rule,Pheno((crunch,0.5m)),Context(customUse),"rules");
        Assert.Equal(EvaluationStatus.NotEvaluable,missing.Status);
        Assert.Contains(missing.LimitingFactors,factor=>factor.EffectId==umami);
        var rejected=Validate(KnownOfficial(),(BaseOfficialContent.OwnerId,official),("Example.Pack",thirdParty));
        Assert.NotEmpty(rejected.Diagnostics);
        Assert.DoesNotContain(rejected.RuleSet.Rules,item=>item.RuleId=="Example.Pack.rule.nouvelle");
        Assert.Contains(rejected.Diagnostics,message=>message.Contains(umami,StringComparison.Ordinal));
    }

    [Fact]
    public void MalformedContentPacksAreIsolatedWithDiagnostics()
    {
        var basePack=EvaluationContentValidator.Validate(
            new Dictionary<string,EvaluationContentPack>
            {
                [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack()
            },KnownOfficial()).RuleSet;
        var baseRule=basePack.Rules[0];
        var good=Pack("Example.Good",new[]
        {
            ConstRule("Example.Good.rule.custom","Example.Good.use.custom",
                EvaluationRuleLayer.BaseDefault,9000)
        });
        var badVersion=Pack("Example.BadVersion",new[]
        {
            ConstRule("Example.BadVersion.rule.x","Example.BadVersion.use.x",
                EvaluationRuleLayer.BaseDefault,1000)
        });
        badVersion.FormatVersion=2;
        var badEffect=Pack("Example.BadEffect",new[]
        {
            RuleCfg("Example.BadEffect.rule.x","Example.BadEffect.use.x",
                EvaluationRuleLayer.BaseDefault,new[]
                {
                    Crit("Unknown.effect",1m,EvaluationMissingPolicy.Required,Pos(0m,1m))
                })
        });
        var badLayer=Pack("Example.BadLayer",new[]
        {
            ConstRule("Example.BadLayer.rule.x","Example.BadLayer.use.x",
                EvaluationRuleLayer.PlayerExplicit,1000)
        });
        var badEconomic=Pack("Example.BadEconomic",new[]
        {
            ConstRule("Example.BadEconomic.rule.x","Example.BadEconomic.use.x",
                EvaluationRuleLayer.BaseDefault,1000)
        },includeContracts:true);
        badEconomic.EconomicEffects!.GrowthTimeReductionCap=-0.1m;
        badEconomic.EconomicEffects.ApplyProcessingTimeReductionToCrossDayMachines=true;
        var badProcessing=Pack("Example.BadProcessing",new[]
        {
            ConstRule("Example.BadProcessing.rule.x","Example.BadProcessing.use.x",
                EvaluationRuleLayer.BaseDefault,1000)
        },includeContracts:true);
        badProcessing.ProcessingMappings!.ContractVersion=1;
        badProcessing.ProcessingMappings.Status="Implemented";
        var unknownField=Pack("Example.UnknownField",new[]
        {
            ConstRule("Example.UnknownField.rule.x","Example.UnknownField.use.x",
                EvaluationRuleLayer.BaseDefault,1000)
        });
        unknownField.Additional=new Dictionary<string,JsonElement>
        {
            ["Bogus"]=JsonDocument.Parse("1").RootElement.Clone()
        };
        var badThresholds=Pack("Example.BadThresholds",new[]
        {
            ConstRule("Example.BadThresholds.rule.x","Example.BadThresholds.use.x",
                EvaluationRuleLayer.BaseDefault,1000)
        },new EvaluationGradeThresholdsConfig{OrdinaryMin=5000,GoodMin=5000,
            ExcellentMin=8000,OutstandingMin=9500});
        var validMismatchOwner=Pack("Example.Mismatch",new[]
        {
            ConstRule("Example.Mismatch.rule.valid","Example.Mismatch.use.valid",
                EvaluationRuleLayer.BaseDefault,7777)
        });
        var mismatch=Pack("Example.Mismatch",new[]
        {
            ConstRule("Example.Mismatch.rule.x","Example.Mismatch.use.x",
                EvaluationRuleLayer.BaseDefault,1000)
        });
        var badCriteria=Pack("Example.BadCriteria",new[]
        {
            RuleCfg("Example.BadCriteria.rule.x","Example.BadCriteria.use.x",
                EvaluationRuleLayer.BaseDefault,new[]
                {
                    Crit(Yield,1m,EvaluationMissingPolicy.Required,Pos(0m,1m)),
                    Crit(Yield,1m,EvaluationMissingPolicy.Required,Pos(0m,1m))
                })
        });
        var packs=new (string Key,EvaluationContentPack Pack)[]
        {
            (BaseOfficialContent.OwnerId,BaseEvaluationContent.DefaultPack()),
            ("Example.Good",good),
            ("Example.BadVersion",badVersion),
            ("Example.BadEffect",badEffect),
            ("Example.BadLayer",badLayer),
            ("Example.BadEconomic",badEconomic),
            ("Example.BadProcessing",badProcessing),
            ("Example.UnknownField",unknownField),
            ("Example.BadThresholds",badThresholds),
            ("Example.Mismatch",validMismatchOwner),
            ("Example.NotMismatch",mismatch),
            ("Example.BadCriteria",badCriteria)
        };
        var first=Validate(KnownOfficial(),packs);
        var reversed=Validate(KnownOfficial(),packs.Reverse().ToArray());
        Assert.Equal(first.RuleSet.Fingerprint,reversed.RuleSet.Fingerprint);
        Assert.Equal(first.Diagnostics,reversed.Diagnostics);
        Assert.Contains(BaseOfficialContent.OwnerId,first.ValidOwners);
        Assert.Contains("Example.Good",first.ValidOwners);
        Assert.Contains("Example.Mismatch",first.ValidOwners);
        Assert.Contains(first.RuleSet.Rules,rule=>rule.RuleId=="Example.Mismatch.rule.valid");
        foreach(var owner in new[]
                {
                    "Example.BadVersion","Example.BadEffect","Example.BadLayer","Example.BadEconomic",
                    "Example.BadProcessing","Example.UnknownField","Example.BadThresholds",
                    "Example.NotMismatch","Example.BadCriteria"
                })
        {
            Assert.DoesNotContain(owner,first.ValidOwners);
            Assert.Contains(first.Diagnostics,message=>message.Contains(owner,StringComparison.Ordinal));
        }
        Assert.Contains(first.Diagnostics,message=>message.Contains("Unsupported FormatVersion",StringComparison.Ordinal));
        Assert.Contains(first.Diagnostics,message=>message.Contains("Unknown.effect",StringComparison.Ordinal));
        Assert.Contains(first.Diagnostics,message=>message.Contains("PlayerExplicit",StringComparison.Ordinal));
        Assert.Contains(first.Diagnostics,message=>message.Contains("Bogus",StringComparison.Ordinal));
        Assert.Contains(first.Diagnostics,message=>message.Contains("duplicate EffectId",StringComparison.Ordinal));
        Assert.DoesNotContain(first.RuleSet.Rules,rule=>rule.OwnerId==badEffect.OwnerId);
        var service=new EvaluationService(()=>first.RuleSet);
        var goodResult=service.EvaluateAuthoritative(Raw(),Pheno((Yield,0.5m)),
            Context("Example.Good.use.custom"));
        Assert.Equal(EvaluationStatus.Evaluated,goodResult.Status);
        Assert.Equal(9000,goodResult.RawScoreFixed);
        Assert.NotNull(baseRule);
    }

    [Fact]
    public void OfficialEvaluationAssetIsValidAndMatchesDefaultPackAndContracts()
    {
        var asset=BaseEvaluationContent.LoadAsset(B2TestSupport.BaseDirectory());
        var entry=Assert.Single(asset);
        Assert.Equal(BaseOfficialContent.OwnerId,entry.Key);
        Assert.Equal(BaseOfficialContent.OwnerId,entry.Value.OwnerId);
        Assert.Equal(BaseEvaluationContent.CurrentFormatVersion,entry.Value.FormatVersion);
        var validation=EvaluationContentValidator.Validate(asset,KnownOfficial());
        Assert.Empty(validation.Diagnostics);
        Assert.True(validation.RuleSet.IsTrusted);
        var defaults=EvaluationContentValidator.Validate(new Dictionary<string,EvaluationContentPack>
        {
            [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack()
        },KnownOfficial());
        Assert.Empty(defaults.Diagnostics);
        Assert.Equal(defaults.RuleSet.Fingerprint,validation.RuleSet.Fingerprint);
        Assert.Equal(6,validation.RuleSet.UseIds.Count);
        Assert.Contains(BaseEvaluationContent.ProductionUseId,validation.RuleSet.UseIds);
        Assert.Contains(BaseEvaluationContent.FreshEatingUseId,validation.RuleSet.UseIds);
        Assert.Contains(BaseEvaluationContent.ProcessingUseId,validation.RuleSet.UseIds);
        Assert.Contains(BaseEvaluationContent.CookingUseId,validation.RuleSet.UseIds);
        Assert.Contains(BaseEvaluationContent.OrnamentalUseId,validation.RuleSet.UseIds);
        Assert.Contains(BaseEvaluationContent.CommercialUseId,validation.RuleSet.UseIds);
        var curveKinds=validation.RuleSet.Rules.SelectMany(rule=>rule.Criteria)
            .Select(criterion=>criterion.Curve.Kind).Distinct().ToArray();
        foreach(var kind in Enum.GetValues<EvaluationCurveKind>())Assert.Contains(kind,curveKinds);
        var economic=validation.RuleSet.OfficialEconomicEffects;
        Assert.NotNull(economic);
        Assert.Equal(0.30m,economic!.GrowthTimeReductionCap);
        Assert.Equal(0.50m,economic.HarvestQuantityBonusCap);
        Assert.Equal(0.50m,economic.RawSalePriceBonusCap);
        Assert.Equal(0.30m,economic.ProcessingTimeReductionCap);
        Assert.Equal(0.25m,economic.ProcessingOutputBonusCap);
        Assert.Equal(0.50m,economic.ProcessedSalePriceBonusCap);
        Assert.Equal(0.50m,economic.HealthRecoveryBonusCap);
        Assert.Equal(0.50m,economic.StaminaRecoveryBonusCap);
        Assert.False(economic.ApplyProcessingTimeReductionToCrossDayMachines);
        var processing=Assert.Single(validation.RuleSet.ProcessingContracts);
        Assert.Equal(BaseOfficialContent.OwnerId,processing.Key);
        Assert.Equal(1,processing.Value.ContractVersion);
        Assert.Equal("Active",processing.Value.Status);
        Assert.Equal(9,processing.Value.RuleCount);
        Assert.Equal(9,validation.RuleSet.ProcessingRules.Count);
        var known=KnownOfficial();
        Assert.All(validation.RuleSet.Rules.SelectMany(rule=>rule.Criteria),
            criterion=>Assert.Contains(criterion.EffectId,known));

        string baseDir=B2TestSupport.BaseDirectory();
        string project=File.ReadAllText(Path.Combine(baseDir,"StardewGenetics.Base.csproj"));
        Assert.Contains("assets/evaluation.json",project,StringComparison.Ordinal);
        string script=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),"scripts","package-dev.ps1"));
        Assert.Contains("assets/evaluation.json",script,StringComparison.Ordinal);
        string workbench=File.ReadAllText(Path.Combine(baseDir,"Gameplay","WorkbenchContent.cs"));
        Assert.Contains("EvaluationContentAssetName",workbench,StringComparison.Ordinal);
        Assert.Contains("BaseEvaluationContent.LoadAsset",workbench,StringComparison.Ordinal);

        var genetics=BaseOfficialContent.LoadAsset(baseDir)[BaseOfficialContent.OwnerId];
        Assert.Equal(BaseOfficialContent.SpeciesSlugs.Length+BaseOfficialContent.WildSpeciesSlugs.Length,
            genetics.Species.Count);
        Assert.Equal(BaseOfficialContent.BaseEffectNames.Length,genetics.Effects.Count);
        Assert.DoesNotContain(BaseOfficialContent.BaseEffectNames,
            name=>name is "pectin" or "hardness" or "water_content" or "oil_content" or "dry_matter"
                or "flavor" or "umami" or "bitterness");
    }

    [Fact]
    public void DefaultRulesProduceExpectedEvaluationsForSixUses()
    {
        var service=new EvaluationService(OfficialRuleSet);
        var production=service.EvaluateAuthoritative(Raw(),Pheno((Yield,0.3m),(Growth,1.15m)),
            Context(BaseEvaluationContent.ProductionUseId));
        Assert.Equal(EvaluationStatus.Evaluated,production.Status);
        Assert.Equal(5000,production.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Ordinary,production.Grade);
        var commercialLow=service.EvaluateAuthoritative(Raw(),Pheno((Market,1.0m)),
            Context(BaseEvaluationContent.CommercialUseId));
        var commercialMid=service.EvaluateAuthoritative(Raw(),Pheno((Market,1.2m)),
            Context(BaseEvaluationContent.CommercialUseId));
        var commercialHigh=service.EvaluateAuthoritative(Raw(),Pheno((Market,1.21m)),
            Context(BaseEvaluationContent.CommercialUseId));
        Assert.Equal(2500,commercialLow.RawScoreFixed);
        Assert.Equal(7000,commercialMid.RawScoreFixed);
        Assert.Equal(10000,commercialHigh.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Outstanding,commercialHigh.Grade);
        var ornamentalFlower=service.EvaluateAuthoritative(Raw(category:"flower"),Pheno((Gloss,0.5m)),
            Context(BaseEvaluationContent.OrnamentalUseId));
        Assert.Equal(5000,ornamentalFlower.RawScoreFixed);
        var ornamentalCrop=service.EvaluateAuthoritative(Raw(category:"crop"),Pheno((Gloss,0.5m)),
            Context(BaseEvaluationContent.OrnamentalUseId));
        Assert.Equal(EvaluationStatus.NotApplicable,ornamentalCrop.Status);
        var ornamentalMissing=service.EvaluateAuthoritative(Raw(category:"flower"),Pheno((Sweetness,0.5m)),
            Context(BaseEvaluationContent.OrnamentalUseId));
        Assert.Equal(EvaluationStatus.NotEvaluable,ornamentalMissing.Status);
        var freshSweet=service.EvaluateAuthoritative(Raw(),Pheno((Sweetness,0.8m)),
            Context(BaseEvaluationContent.FreshEatingUseId));
        Assert.Equal(8000,freshSweet.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Excellent,freshSweet.Grade);
        var freshNone=service.EvaluateAuthoritative(Raw(),Pheno(),Context(BaseEvaluationContent.FreshEatingUseId));
        Assert.Equal(EvaluationStatus.NotEvaluable,freshNone.Status);
        var processed=service.EvaluateAuthoritative(EvaluationSubject.ProcessedProduct("wine"),
            Pheno((Yield,0.3m)),Context(BaseEvaluationContent.ProductionUseId));
        Assert.Equal(EvaluationStatus.NotApplicable,processed.Status);
    }

    [Fact]
    public void ContentPatcherStyleDictionaryEditsExtendRulesWithoutModifyingBaseFiles()
    {
        var edited=BaseEvaluationContent.LoadAsset(B2TestSupport.BaseDirectory());
        var thirdParty=Pack("Example.CP",new[]
        {
            ConstRule("Example.CP.rule.production.potato",
                BaseEvaluationContent.ProductionUseId,EvaluationRuleLayer.SpeciesOrMachine,5000,
                species:new[]{BaseOfficialContent.PotatoSpeciesId})
        },new EvaluationGradeThresholdsConfig
        {
            OrdinaryMin=1000,GoodMin=2000,ExcellentMin=3000,OutstandingMin=4000
        });
        edited["Example.CP"]=thirdParty;
        string json=BaseEvaluationContent.SerializeAsset(edited);
        var reparsed=BaseEvaluationContent.ParseFinalAsset(json);
        var validation=EvaluationContentValidator.Validate(reparsed,KnownOfficial());
        Assert.Empty(validation.Diagnostics);
        Assert.Contains("Example.CP",validation.ValidOwners);
        var service=new EvaluationService(()=>validation.RuleSet);
        var phenotype=Pheno((Yield,0.3m));
        var potato=service.EvaluateAuthoritative(Raw(species:BaseOfficialContent.PotatoSpeciesId),phenotype,
            Context(BaseEvaluationContent.ProductionUseId));
        Assert.Equal(5000,potato.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Outstanding,potato.Grade);
        Assert.Equal("Example.CP",potato.RuleSource!.OwnerId);
        var parsnip=service.EvaluateAuthoritative(Raw(species:BaseOfficialContent.ParsnipSpeciesId),phenotype,
            Context(BaseEvaluationContent.ProductionUseId));
        Assert.Equal(5000,parsnip.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Ordinary,parsnip.Grade);
        Assert.Equal(BaseOfficialContent.OwnerId,parsnip.RuleSource!.OwnerId);
        // 原始磁盘官方资产未被修改，仍不包含第三方内容包。
        var official=BaseEvaluationContent.LoadAsset(B2TestSupport.BaseDirectory());
        Assert.DoesNotContain("Example.CP",official.Keys);
    }

    [Fact]
    public void ProviderCachesInvalidatesReloadsAndFallsBackSafely()
    {
        int loads=0;
        var warnings=new List<string>();
        string useId=BaseOfficialContent.OwnerId+".use.provider_test";
        bool second=false;
        var provider=new EvaluationContentProvider(
            ()=>{
                loads++;
                int score=second?6000:5000;
                return new Dictionary<string,EvaluationContentPack>
                {
                    [BaseOfficialContent.OwnerId]=Pack(BaseOfficialContent.OwnerId,new[]
                    {
                        ConstRule(BaseOfficialContent.OwnerId+".rule.provider",useId,
                            EvaluationRuleLayer.BaseDefault,score)
                    })
                };
            },
            ()=>KnownOfficial(),warnings.Add);
        var first=provider.GetRuleSet();
        Assert.True(first.IsTrusted);
        Assert.Same(first,provider.GetRuleSet());
        Assert.Equal(1,loads);
        Assert.Empty(warnings);
        Assert.True(provider.Invalidate());
        Assert.False(provider.IsCached);
        second=true;
        var reloaded=provider.GetRuleSet();
        Assert.Equal(2,loads);
        Assert.NotEqual(first.Fingerprint,reloaded.Fingerprint);
        var service=new EvaluationService(provider);
        var result=service.EvaluateAuthoritative(Raw(),Pheno((Yield,0.5m)),Context(useId));
        Assert.Equal(6000,result.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Good,result.Grade);

        // 递归解析安全拒绝并回退默认规则。
        int recursiveLoads=0;
        var recursiveWarnings=new List<string>();
        EvaluationContentProvider? recursive=null;
        recursive=new EvaluationContentProvider(
            ()=>{
                recursiveLoads++;
                Assert.True(recursive!.GetRuleSet().IsTrusted);
                return new Dictionary<string,EvaluationContentPack>
                {
                    [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack()
                };
            },
            ()=>KnownOfficial(),recursiveWarnings.Add);
        var recursiveSet=recursive.GetRuleSet();
        Assert.True(recursiveSet.IsTrusted);
        Assert.Equal(1,recursiveLoads);
        Assert.Contains(recursiveWarnings,message=>message.Contains("recursively",StringComparison.Ordinal));

        // 加载异常回退内置官方默认规则。
        var failingWarnings=new List<string>();
        var failing=new EvaluationContentProvider(
            ()=>throw new InvalidOperationException("not ready"),
            ()=>KnownOfficial(),failingWarnings.Add);
        var fallback=failing.GetRuleSet();
        Assert.True(fallback.IsTrusted);
        Assert.Equal(6,fallback.UseIds.Count);
        Assert.Contains(failingWarnings,message=>message.Contains("missing or unavailable",StringComparison.Ordinal));

        // 缺失官方 Base 包时默认规则与合法第三方包合并，非法包仍隔离诊断。
        var mergeWarnings=new List<string>();
        var good=Pack("Example.Good",new[]
        {
            ConstRule("Example.Good.rule.merge","Example.Good.use.merge",
                EvaluationRuleLayer.BaseDefault,9100)
        });
        var invalid=Pack("Example.Invalid",new[]
        {
            RuleCfg("Example.Invalid.rule.bad","Example.Invalid.use.bad",
                EvaluationRuleLayer.BaseDefault,new[]
                {
                    Crit("Unknown.effect",1m,EvaluationMissingPolicy.Required,Pos(0m,1m))
                })
        });
        var merging=new EvaluationContentProvider(
            ()=>new Dictionary<string,EvaluationContentPack>
            {
                ["Example.Good"]=good,
                ["Example.Invalid"]=invalid
            },
            ()=>KnownOfficial(),mergeWarnings.Add);
        var merged=merging.GetRuleSet();
        Assert.True(merged.IsTrusted);
        Assert.Contains(BaseOfficialContent.OwnerId,merged.Packs.Select(pack=>pack.OwnerId));
        Assert.Contains("Example.Good",merged.Packs.Select(pack=>pack.OwnerId));
        Assert.DoesNotContain("Example.Invalid",merged.Packs.Select(pack=>pack.OwnerId));
        Assert.Contains(merged.Rules,rule=>rule.RuleId=="Example.Good.rule.merge");
        Assert.Contains(mergeWarnings,message=>message.Contains("built-in official default",StringComparison.Ordinal)||
            message.Contains("merged",StringComparison.Ordinal));
        Assert.Contains(mergeWarnings,message=>message.Contains("Example.Invalid",StringComparison.Ordinal));

        // 效果目录不可用时规则集不可信且不缓存；目录就绪后可恢复。
        bool catalogReady=false;
        var catalogWarnings=new List<string>();
        var catalogProvider=new EvaluationContentProvider(
            ()=>new Dictionary<string,EvaluationContentPack>
            {
                [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack()
            },
            ()=>catalogReady?KnownOfficial():Array.Empty<string>(),catalogWarnings.Add);
        var untrusted=catalogProvider.GetRuleSet();
        Assert.False(untrusted.IsTrusted);
        Assert.False(catalogProvider.IsCached);
        Assert.Contains(catalogWarnings,message=>message.Contains("catalog is unavailable",StringComparison.Ordinal));
        catalogReady=true;
        var trusted=catalogProvider.GetRuleSet();
        Assert.True(trusted.IsTrusted);
        Assert.True(catalogProvider.IsCached);
    }

    [Fact]
    public void CacheHitsEvictionsRuleChangeAndCrossSaveIsolation()
    {
        string useId=BaseOfficialContent.OwnerId+".use.cache_test";
        var setA=BaseRuleSet(ConstRule(BaseOfficialContent.OwnerId+".rule.cache.a",useId,
            EvaluationRuleLayer.BaseDefault,4000));
        var setB=BaseRuleSet(ConstRule(BaseOfficialContent.OwnerId+".rule.cache.b",useId,
            EvaluationRuleLayer.BaseDefault,8000));
        Assert.NotEqual(setA.Fingerprint,setB.Fingerprint);
        var current=setA;
        var service=new EvaluationService(()=>current,cacheCapacity:3);
        var subject=Raw(species:"species.cache");
        var phenotype=Pheno((Yield,0.5m));
        var context=Context(useId);
        var first=service.EvaluateAuthoritative(subject,phenotype,context);
        Assert.Equal(EvaluationStatus.Evaluated,first.Status);
        Assert.Equal(4000,first.RawScoreFixed);
        Assert.Equal(1,service.Cache.Misses);
        Assert.Equal(0,service.Cache.Hits);
        Assert.Equal(1,service.Cache.Count);
        var second=service.EvaluateAuthoritative(subject,phenotype,context);
        Assert.Equal(1,service.Cache.Hits);
        Assert.Same(first,second);
        Assert.Equal(first.RawScoreFixed,second.RawScoreFixed);
        Assert.Equal(first.Grade,second.Grade);
        Assert.Equal(first.DisplayScoreText,second.DisplayScoreText);
        Assert.Equal(first.RuleSource,second.RuleSource);
        Assert.Equal(first.Contributions,second.Contributions);
        // 与直接计算比较，缓存命中结果完全一致。
        var directRule=setA.Rules.Single(rule=>rule.UseId==useId);
        var direct=EvaluationEngine.Evaluate(directRule,phenotype,context,setA.Fingerprint);
        Assert.Equal(direct.RawScoreFixed,second.RawScoreFixed);
        Assert.Equal(direct.DisplayScoreFixed,second.DisplayScoreFixed);
        Assert.Equal(direct.Grade,second.Grade);
        Assert.Equal(direct.DisplayScoreText,second.DisplayScoreText);
        Assert.Equal(direct.RuleFingerprint,second.RuleFingerprint);
        Assert.Equal(direct.RuleSource,second.RuleSource);
        Assert.Equal(direct.Diagnostics,second.Diagnostics);
        // 等价表型（不同 decimal 标度）命中同一缓存。
        var equivalent=Pheno((Yield,0.50m));
        service.EvaluateAuthoritative(subject,equivalent,context);
        Assert.Equal(2,service.Cache.Hits);
        // 上下文或表型变化不错误命中。
        service.EvaluateAuthoritative(subject,phenotype,context with {DisplayDecimals=0});
        Assert.Equal(2,service.Cache.Misses);
        service.EvaluateAuthoritative(subject,Pheno((Yield,0.6m)),context);
        Assert.Equal(3,service.Cache.Misses);
        service.EvaluateAuthoritative(Raw(species:"species.other"),phenotype,context);
        Assert.Equal(4,service.Cache.Misses);
        Assert.True(service.Cache.Count<=3);
        Assert.True(service.Cache.Evictions>=1);

        // 容量与 LRU 淘汰。
        var capacity=new EvaluationService(()=>setA,cacheCapacity:2);
        var a=Raw(species:"species.a");
        var b=Raw(species:"species.b");
        var c=Raw(species:"species.c");
        capacity.EvaluateAuthoritative(a,phenotype,context);
        capacity.EvaluateAuthoritative(b,phenotype,context);
        capacity.EvaluateAuthoritative(a,phenotype,context);
        Assert.Equal(1,capacity.Cache.Hits);
        capacity.EvaluateAuthoritative(c,phenotype,context);
        Assert.Equal(2,capacity.Cache.Count);
        Assert.Equal(1,capacity.Cache.Evictions);
        capacity.EvaluateAuthoritative(b,phenotype,context);
        Assert.Equal(4,capacity.Cache.Misses);
        // b 被淘汰后重新写入并淘汰最久未使用的 a；c 仍命中。
        capacity.EvaluateAuthoritative(c,phenotype,context);
        Assert.Equal(2,capacity.Cache.Hits);

        // 规则变化自动清空缓存并重新计算。
        var ruleService=new EvaluationService(()=>current,cacheCapacity:8);
        Assert.Equal(4000,ruleService.EvaluateAuthoritative(subject,phenotype,context).RawScoreFixed);
        Assert.Equal(1,ruleService.Cache.Count);
        current=setB;
        var changed=ruleService.EvaluateAuthoritative(subject,phenotype,context);
        Assert.Equal(8000,changed.RawScoreFixed);
        Assert.Equal(1,ruleService.Cache.Count);
        Assert.Equal(2,ruleService.Cache.Misses);
        ruleService.NotifyRulesChanged();
        Assert.Equal(0,ruleService.Cache.Count);
        Assert.Equal(8000,ruleService.EvaluateAuthoritative(subject,phenotype,context).RawScoreFixed);

        // 跨存档隔离：即使输入与规则相同也不复用旧存档缓存。
        var saveService=new EvaluationService(()=>setA,cacheCapacity:8);
        saveService.EvaluateAuthoritative(subject,phenotype,Context(useId,scope:"save-a"));
        Assert.Equal(1,saveService.Cache.Misses);
        saveService.EvaluateAuthoritative(subject,phenotype,Context(useId,scope:"save-a"));
        Assert.Equal(1,saveService.Cache.Hits);
        saveService.EvaluateAuthoritative(subject,phenotype,Context(useId,scope:"save-b"));
        Assert.Equal(2,saveService.Cache.Misses);
        Assert.Equal(1,saveService.Cache.Count);
        saveService.EvaluateAuthoritative(subject,phenotype,Context(useId,scope:"save-b"));
        Assert.Equal(2,saveService.Cache.Hits);
        saveService.EvaluateAuthoritative(subject,phenotype,Context(useId,scope:"save-a"));
        Assert.Equal(3,saveService.Cache.Misses);
        saveService.NotifySaveChanged("save-c");
        Assert.Equal(0,saveService.Cache.Count);
        saveService.EvaluateAuthoritative(subject,phenotype,Context(useId,scope:"save-c"));
        Assert.Equal(4,saveService.Cache.Misses);

        // 显式规则纳入缓存键。
        var explicitRule=ExplicitRule("cache",useId,6000,species:new[]{"species.cache"});
        var explicitService=new EvaluationService(()=>setA,cacheCapacity:8);
        Assert.Equal(6000,explicitService.EvaluateAuthoritative(subject,phenotype,context,
            new[]{explicitRule}).RawScoreFixed);
        Assert.Equal(1,explicitService.Cache.Misses);
        Assert.Equal(6000,explicitService.EvaluateAuthoritative(subject,phenotype,context,
            new[]{explicitRule}).RawScoreFixed);
        Assert.Equal(1,explicitService.Cache.Hits);
        Assert.Equal(4000,explicitService.EvaluateAuthoritative(subject,phenotype,context).RawScoreFixed);
        Assert.Equal(2,explicitService.Cache.Misses);
        Assert.Equal(4000,explicitService.EvaluateAuthoritative(subject,phenotype,
            context with {AllowPlayerExplicitRules=false},new[]{explicitRule}).RawScoreFixed);
        Assert.Equal(3,explicitService.Cache.Misses);
    }

    [Fact]
    public void VisibilityProjectionHidesRestrictedInfoAcrossFourDifficulties()
    {
        string useId=BaseOfficialContent.OwnerId+".use.visibility_test";
        var set=BaseRuleSet(
            RuleCfg(BaseOfficialContent.OwnerId+".rule.vis",useId,EvaluationRuleLayer.BaseDefault,new[]
            {
                Crit(Yield,1m,EvaluationMissingPolicy.Required,Pos(0m,1m)),
                Crit(Sweetness,1m,EvaluationMissingPolicy.Optional,Pos(0m,1m))
            }));
        var service=new EvaluationService(()=>set);
        var phenotype=Pheno((Yield,0.4m),(Sweetness,0.1m));
        var subject=Raw();
        var context=Context(useId);
        var authoritative=service.EvaluateAuthoritative(subject,phenotype,context);
        Assert.Equal(EvaluationStatus.Evaluated,authoritative.Status);
        Assert.Equal(2500,authoritative.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Unsuitable,authoritative.Grade);
        Assert.Equal(2,authoritative.Contributions.Count);
        Assert.Equal(2,authoritative.LimitingFactors.Count);
        foreach(var difficulty in new[]{ResearchDifficulty.Casual,ResearchDifficulty.Normal,ResearchDifficulty.Hard})
        {
            var projection=service.EvaluateProjected(subject,phenotype,context,difficulty);
            Assert.Equal(EvaluationStatus.Evaluated,projection.Status);
            Assert.Equal(EvaluationGrade.Unsuitable,projection.Grade);
            Assert.Equal(2500,projection.VisibleScoreFixed);
            Assert.Equal("25.00",projection.DisplayScoreText);
            Assert.Equal(2,projection.Contributions.Count);
            Assert.Equal(2,projection.LimitingFactors.Count);
            Assert.False(projection.Restricted);
            Assert.True(projection.IsAuthoritative);
            string json=JsonSerializer.Serialize(projection,BaseEvaluationContent.SerializerOptions);
            Assert.DoesNotContain("Genes",json,StringComparison.Ordinal);
            Assert.DoesNotContain("Alleles",json,StringComparison.Ordinal);
            Assert.DoesNotContain("Contributors",json,StringComparison.Ordinal);
            Assert.DoesNotContain("Interactions",json,StringComparison.Ordinal);
        }
        var restricted=service.EvaluateProjected(subject,phenotype,context,ResearchDifficulty.Hardcore);
        Assert.Equal(EvaluationStatus.HiddenOrRestricted,restricted.Status);
        Assert.Null(restricted.Grade);
        Assert.Null(restricted.VisibleScoreFixed);
        Assert.Null(restricted.DisplayScoreText);
        Assert.Empty(restricted.Contributions);
        Assert.Empty(restricted.LimitingFactors);
        Assert.Empty(restricted.Diagnostics);
        Assert.True(restricted.Restricted);
        string restrictedJson=JsonSerializer.Serialize(restricted,BaseEvaluationContent.SerializerOptions);
        foreach(var secret in new[]{Yield,Sweetness,"2500","25","Unsuitable","rule.vis",
                    "Scoring","Scored","LowScore","Missing"})
        {
            Assert.DoesNotContain(secret,restrictedJson,StringComparison.Ordinal);
        }
        // 隐藏可见性不影响内部权威评价结果。
        Assert.Equal(authoritative.RawScoreFixed,
            service.EvaluateAuthoritative(subject,phenotype,context).RawScoreFixed);

        var missing=service.EvaluateProjected(subject,Pheno((Sweetness,0.5m)),context,
            ResearchDifficulty.Casual);
        Assert.Equal(EvaluationStatus.NotEvaluable,missing.Status);
        Assert.Contains(missing.Diagnostics,message=>message.Contains(Yield,StringComparison.Ordinal));
        Assert.Contains(missing.LimitingFactors,factor=>factor.EffectId==Yield);
        var missingHidden=service.EvaluateProjected(subject,Pheno((Sweetness,0.5m)),context,
            ResearchDifficulty.Hardcore);
        Assert.Equal(EvaluationStatus.HiddenOrRestricted,missingHidden.Status);
        Assert.Empty(missingHidden.Diagnostics);
        Assert.Empty(missingHidden.LimitingFactors);
        Assert.DoesNotContain(Yield,JsonSerializer.Serialize(missingHidden,BaseEvaluationContent.SerializerOptions),
            StringComparison.Ordinal);
        var notApplicable=service.EvaluateProjected(EvaluationSubject.ProcessedProduct("wine"),phenotype,
            context,ResearchDifficulty.Hardcore);
        Assert.Equal(EvaluationStatus.NotApplicable,notApplicable.Status);
        Assert.False(notApplicable.Restricted);
        var missingInput=GoldenMissingProjection(service,subject,context);
        Assert.Equal(EvaluationStatus.MissingTrustedInput,missingInput.Status);
        Assert.False(missingInput.IsAuthoritative);
        Assert.Null(missingInput.VisibleScoreFixed);
        Assert.Empty(missingInput.Contributions);
        foreach(var type in new[]{typeof(EvaluationProjection),typeof(EvaluationContribution),
                    typeof(EvaluationLimitingFactor),typeof(EvaluationResult)})
        {
            var names=type.GetProperties(BindingFlags.Public|BindingFlags.Instance)
                .Select(property=>property.Name).ToArray();
            foreach(var forbidden in new[]{"Genes","Alleles","Genotype","Contributors","Interactions"})
                Assert.DoesNotContain(forbidden,names);
        }
    }

    private static EvaluationProjection GoldenMissingProjection(EvaluationService service,
        EvaluationSubject subject,EvaluationContext context)=>service.EvaluateProjected(subject,
        EvaluationPhenotypeInput.Unavailable(),context,ResearchDifficulty.Hardcore);

    [Fact]
    public void UnavailableAndUntrustedInputsReturnSafeStates()
    {
        string useId=BaseOfficialContent.OwnerId+".use.safe_state";
        var set=BaseRuleSet(ConstRule(BaseOfficialContent.OwnerId+".rule.safe",useId,
            EvaluationRuleLayer.BaseDefault,7000));
        var service=new EvaluationService(()=>set);
        var phenotype=Pheno((Yield,0.5m));
        var context=Context(useId);
        var nullInput=service.EvaluateAuthoritative(Raw(),null,context);
        Assert.Equal(EvaluationStatus.MissingTrustedInput,nullInput.Status);
        Assert.False(nullInput.IsAuthoritative);
        Assert.Null(nullInput.RawScoreFixed);
        Assert.Equal(0,service.Cache.Count);
        var unavailable=service.EvaluateAuthoritative(Raw(),EvaluationPhenotypeInput.Unavailable(),context);
        Assert.Equal(EvaluationStatus.MissingTrustedInput,unavailable.Status);
        Assert.Equal(0,service.Cache.Count);
        var guest=service.EvaluateAuthoritative(Raw(),phenotype,Context(useId,
            authority:EvaluationAuthority.GuestUnverified));
        Assert.Equal(EvaluationStatus.MissingTrustedInput,guest.Status);
        Assert.False(guest.IsAuthoritative);
        Assert.Equal(0,service.Cache.Count);
        var invalidUse=service.EvaluateAuthoritative(Raw(),phenotype,Context(""));
        Assert.Equal(EvaluationStatus.NotEvaluable,invalidUse.Status);
        Assert.False(invalidUse.IsAuthoritative);
        Assert.NotEmpty(invalidUse.Diagnostics);
        var invalidDecimals=service.EvaluateAuthoritative(Raw(),phenotype,Context(useId,decimals:3));
        Assert.Equal(EvaluationStatus.NotEvaluable,invalidDecimals.Status);
        Assert.NotEmpty(invalidDecimals.Diagnostics);
        var invalidScope=service.EvaluateAuthoritative(Raw(),phenotype,Context(useId,scope:""));
        Assert.Equal(EvaluationStatus.NotEvaluable,invalidScope.Status);
        Assert.NotEmpty(invalidScope.Diagnostics);

        var untrustedSet=EvaluationContentValidator.Validate(new Dictionary<string,EvaluationContentPack>
        {
            [BaseOfficialContent.OwnerId]=BaseEvaluationContent.DefaultPack()
        },Array.Empty<string>()).RuleSet;
        Assert.False(untrustedSet.IsTrusted);
        var untrusted= new EvaluationService(()=>untrustedSet).EvaluateAuthoritative(
            Raw(),phenotype,Context(BaseEvaluationContent.ProductionUseId));
        Assert.Equal(EvaluationStatus.MissingTrustedInput,untrusted.Status);
        Assert.False(untrusted.IsAuthoritative);
        var throwing=new EvaluationService(()=>throw new InvalidOperationException("no rules")).EvaluateAuthoritative(
            Raw(),phenotype,context);
        Assert.Equal(EvaluationStatus.MissingTrustedInput,throwing.Status);
        var invalidExplicit=new EvaluationRuleDefinition("StardewGenetics.Player","player",
            "StardewGenetics.Player.bad",useId,EvaluationRuleLayer.PlayerExplicit,
            new[]{EvaluationSubjectKind.RawMaterial},Array.Empty<string>(),Array.Empty<string>(),
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),
            new[]{new EvaluationCriterionDefinition("Unknown.effect",1m,EvaluationMissingPolicy.Required,
                new EvaluationCurveDefinition(EvaluationCurveKind.Threshold,null,null,null,null,
                    new[]{new EvaluationThresholdPoint(null,9000)}))},GradeThresholds());
        var explicitResult=service.EvaluateAuthoritative(Raw(),phenotype,context,new[]{invalidExplicit});
        Assert.Equal(EvaluationStatus.NotEvaluable,explicitResult.Status);
        Assert.Null(explicitResult.RawScoreFixed);
        Assert.NotEmpty(explicitResult.Diagnostics);
        var projected=service.EvaluateProjected(Raw(),phenotype,context with {UseId=""},
            ResearchDifficulty.Casual);
        Assert.Equal(EvaluationStatus.NotEvaluable,projected.Status);
        Assert.NotEmpty(projected.Diagnostics);
        var missingProjected=service.EvaluateProjected(Raw(),EvaluationPhenotypeInput.Unavailable(),
            context,ResearchDifficulty.Casual);
        Assert.Equal(EvaluationStatus.MissingTrustedInput,missingProjected.Status);
        Assert.False(missingProjected.IsAuthoritative);
        Assert.False(missingProjected.Restricted);
    }

    [Fact]
    public void NonGeneticItemsAndProcessedProductsStayUntouchedByEvaluationEngine()
    {
        string baseDir=B2TestSupport.BaseDirectory();
        string evaluationDir=Path.Combine(baseDir,"Gameplay","Evaluation");
        var files=Directory.GetFiles(evaluationDir,"*.cs",SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        foreach(var file in files)
        {
            string text=File.ReadAllText(file);
            foreach(var forbidden in new[]
                    {
                        "StardewValley","HarmonyLib","StardewModdingAPI","EatPrefix",
                        "performObjectDropInAction","AddCustomSkillExperience","RecordContribution",
                        "ProgressionEngine","SpaceCore","Automate","ContentPatcher","File.Write",
                        "WriteSaveData","SaveLoaded","ReturnedToTitle"
                    })
            {
                Assert.DoesNotContain(forbidden,text,StringComparison.Ordinal);
            }
            Assert.DoesNotMatch(new Regex(@"^\s*public\s+(sealed\s+|static\s+|abstract\s+)?(class|record|enum|interface|struct)\b",
                RegexOptions.Multiline),text);
        }
        var config=File.ReadAllText(Path.Combine(baseDir,"BaseConfig.cs"));
        Assert.Contains("ShowTastingFeedback",config,StringComparison.Ordinal);
        Assert.Contains("MaxTastingRecordsPerPlayer",config,StringComparison.Ordinal);
        Assert.DoesNotContain("Evaluation",config,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Difficulty",config,StringComparison.OrdinalIgnoreCase);
        var official=OfficialRuleSet();
        var service=new EvaluationService(()=>official);
        var processed=service.EvaluateAllAuthoritative(EvaluationSubject.ProcessedProduct("wine"),
            Pheno((Yield,0.5m),(Market,1.2m)),Context(BaseEvaluationContent.ProductionUseId));
        Assert.Equal(6,processed.Count);
        Assert.All(processed,result=>Assert.Equal(EvaluationStatus.NotApplicable,result.Status));
        var unbound=EvaluationPhenotypeAdapter.FromHostLookup(new HostMaterialEntityLookup(
            HostMaterialLookupStatus.Unbound),null,null);
        Assert.Equal(EvaluationInputStatus.Unavailable,unbound.Status);
        var nonGenetic=service.EvaluateAuthoritative(Raw(species:null,item:"(O)388",category:null),
            unbound,Context(BaseEvaluationContent.ProductionUseId));
        Assert.Equal(EvaluationStatus.MissingTrustedInput,nonGenetic.Status);
        var modEntry=File.ReadAllText(Path.Combine(baseDir,"ModEntry.cs"));
        Assert.Contains("KnownEvaluationEffectIds",modEntry,StringComparison.Ordinal);
        Assert.Contains("NotifySaveChanged",modEntry,StringComparison.Ordinal);
        Assert.DoesNotContain("EatPrefix",modEntry,StringComparison.Ordinal);
        Assert.DoesNotContain("performObjectDropInAction",modEntry,StringComparison.Ordinal);
    }

    [Fact]
    public void SecurityGatesAndPublicApiRemainClosedAndInternal()
    {
        string repo=B2TestSupport.RepoRoot();
        string baseDir=B2TestSupport.BaseDirectory();
        var breeding=BaseBreedingConfig.ParseSingle(File.ReadAllText(
            Path.Combine(baseDir,"assets","breeding.json")));
        Assert.False(breeding.Progression.RealExperienceSettlementEnabled);
        Assert.False(breeding.Progression.DailyPracticeSummaryEnabled);
        string hostNetwork=File.ReadAllText(Path.Combine(repo,"StardewGenetics.Host","SmapiNetworkAdapter.cs"));
        Assert.Contains("RealRemoteWritesEnabled=false",hostNetwork,StringComparison.Ordinal);
        foreach(var file in Directory.GetFiles(baseDir,"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.Combine("Tests",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal)))
        {
            string text=File.ReadAllText(file);
            Assert.DoesNotContain("RealRemoteWritesEnabled=true",text,StringComparison.Ordinal);
            Assert.DoesNotContain("RealExperienceSettlementEnabled=true",text,StringComparison.Ordinal);
            Assert.DoesNotContain("DailyPracticeSummaryEnabled=true",text,StringComparison.Ordinal);
        }
        string project=File.ReadAllText(Path.Combine(baseDir,"StardewGenetics.Base.csproj"));
        string packageVersion=Regex.Match(project,@"<Version>([^<]+)</Version>").Groups[1].Value;
        Assert.False(string.IsNullOrWhiteSpace(packageVersion));
        Assert.Contains($"<Version>{packageVersion}</Version>",project,StringComparison.Ordinal);
        using var manifest=JsonDocument.Parse(File.ReadAllText(Path.Combine(baseDir,"manifest.json")));
        Assert.Equal(packageVersion,manifest.RootElement.GetProperty("Version").GetString());
        foreach(var type in new[]
                {
                    typeof(EvaluationService),typeof(EvaluationCache),typeof(EvaluationContentProvider),
                    typeof(EvaluationRuleSet),typeof(EvaluationContentValidator),typeof(EvaluationEngine),
                    typeof(EvaluationRuleResolver),typeof(EvaluationVisibilityProjector),typeof(EvaluationPhenotypeAdapter),
                    typeof(BaseEvaluationContent),typeof(EvaluationContentPack),typeof(EvaluationRuleDefinition),
                    typeof(EvaluationResult),typeof(EvaluationProjection),typeof(EvaluationMath)
                })
        {
            Assert.False(type.IsPublic,type.FullName);
            Assert.False(type.IsNestedPublic,type.FullName);
        }
        var hostDocs=File.ReadAllText(Path.Combine(repo,"StardewGenetics.Host","IGeneticsHostApi.cs"));
        Assert.DoesNotContain("Evaluation",hostDocs,StringComparison.Ordinal);
        Assert.DoesNotContain("Tasting",hostDocs,StringComparison.Ordinal);
    }
}
