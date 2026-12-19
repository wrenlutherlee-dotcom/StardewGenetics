using System.Globalization;
using System.Reflection;
using System.Text.Json;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Base.Tests;

public sealed class B71EvaluationEngineTests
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
    private const string CustomUse="Example.Pack.use.nouvelle";
    private const string CustomEffect="Example.Pack.effect.umami";
    private const string CustomEffect2="Example.Pack.effect.crunch";

    private static IReadOnlyCollection<string> KnownOfficial()=>BaseEvaluationContent.OfficialKnownEffectIds();

    private static IReadOnlyCollection<string> KnownWith(params string[] extra)
    {
        var set=new HashSet<string>(KnownOfficial(),StringComparer.Ordinal);
        foreach(var id in extra)set.Add(id);
        return set;
    }

    private static EvaluationContentPack Pack(string owner,IEnumerable<EvaluationRuleConfig> rules,
        EvaluationGradeThresholdsConfig? thresholds=null,bool official=false)
    {
        var pack=new EvaluationContentPack
        {
            FormatVersion=BaseEvaluationContent.CurrentFormatVersion,
            OwnerId=owner,
            Version="1.0.0",
            GradeThresholds=thresholds??new EvaluationGradeThresholdsConfig(),
            Rules=rules.ToList()
        };
        if(official||owner==BaseOfficialContent.OwnerId)
        {
            pack.EconomicEffects=BaseEvaluationContent.DefaultEconomicEffectsConfig();
            pack.ProcessingMappings=new EvaluationProcessingMappingsConfig
            {
                ContractVersion=BaseEvaluationContent.ProcessingContractVersion,
                Status=BaseEvaluationContent.ProcessingPendingStatus
            };
            pack.Tasting=BaseEvaluationContent.DefaultTastingConfig();
        }
        return pack;
    }

    private static EvaluationRuleConfig RuleConfig(string ruleId,string useId,EvaluationRuleLayer? layer,
        params EvaluationCriterionConfig[] criteria)=>new()
        {
            RuleId=ruleId,UseId=useId,Layer=layer,
            SubjectKinds=new List<EvaluationSubjectKind>{EvaluationSubjectKind.RawMaterial},
            Criteria=criteria.ToList()
        };

    private static EvaluationCriterionConfig Crit(string effectId,decimal weight,EvaluationMissingPolicy missing,
        EvaluationCurveConfig curve)=>new(){EffectId=effectId,Weight=weight,Missing=missing,Curve=curve};

    private static EvaluationCurveConfig Pos(decimal min,decimal max)=>
        new(){Type=EvaluationCurveKind.Positive,Min=min,Max=max};

    private static EvaluationCurveConfig Inv(decimal min,decimal max)=>
        new(){Type=EvaluationCurveKind.Inverse,Min=min,Max=max};

    private static EvaluationCurveConfig Opt(decimal min,decimal idealMin,decimal idealMax,decimal max)=>
        new(){Type=EvaluationCurveKind.Optimal,Min=min,IdealMin=idealMin,IdealMax=idealMax,Max=max};

    private static EvaluationCurveConfig Thr(params (decimal? UpTo,int Score)[] points)=>
        new(){Type=EvaluationCurveKind.Threshold,
            Points=points.Select(point=>new EvaluationThresholdPointConfig{UpTo=point.UpTo,Score=point.Score}).ToList()};

    private static EvaluationContentValidationResult Validate(
        IReadOnlyCollection<string>? known,params (string Key,EvaluationContentPack Pack)[] packs)
    {
        var dict=new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal);
        foreach(var (key,pack) in packs)dict[key]=pack;
        return EvaluationContentValidator.Validate(dict,known??KnownOfficial());
    }

    private static EvaluationRuleDefinition SingleRule(EvaluationContentPack pack,string ruleId,
        IReadOnlyCollection<string>? known=null)
    {
        var result=Validate(known??KnownWith(),(pack.OwnerId!,pack));
        Assert.Empty(result.Diagnostics);
        return Assert.Single(result.RuleSet.Rules,rule=>rule.RuleId==ruleId);
    }

    private static EvaluationRuleDefinition BuildRule(string ruleId,params EvaluationCriterionConfig[] criteria)
    {
        var pack=Pack(BaseOfficialContent.OwnerId,new[]{RuleConfig(ruleId,BaseEvaluationContent.ProductionUseId,
            EvaluationRuleLayer.BaseDefault,criteria)});
        return SingleRule(pack,ruleId);
    }

    private static EvaluationPhenotypeInput Pheno(params (string EffectId,decimal Value)[] effects)=>
        EvaluationPhenotypeInput.Trusted(effects.ToDictionary(item=>item.EffectId,
            item=>PhenotypeEntry.Numeric(item.Value),StringComparer.Ordinal));

    private static EvaluationContext Context(string useId=BaseEvaluationContent.ProductionUseId,int decimals=2,
        EvaluationAuthority authority=EvaluationAuthority.LocalAuthoritative,string scope="save-a",
        bool allowExplicit=true)=>new(useId,authority,decimals,scope,allowExplicit);

    private static EvaluationSubject Raw(string? species="StardewGenetics.Base.species.crop.parsnip",
        string? category="crop",string? item="(O)24")=>EvaluationSubject.RawMaterial(species,item,category);

    private static EvaluationCurveDefinition CurveDef(EvaluationCurveKind kind,decimal? min=null,decimal? max=null,
        decimal? idealMin=null,decimal? idealMax=null,params (decimal? UpTo,int Score)[] points)=>
        new(kind,min,max,idealMin,idealMax,points.Select(point=>new EvaluationThresholdPoint(point.UpTo,point.Score))
            .ToArray());

    [Fact]
    public void PositiveCurveEvaluatesBoundsSaturationAndLinearMidpoint()
    {
        var curve=CurveDef(EvaluationCurveKind.Positive,0m,10m);
        Assert.Equal(0,EvaluationMath.EvaluateCurve(curve,-5m));
        Assert.Equal(0,EvaluationMath.EvaluateCurve(curve,0m));
        Assert.Equal(2500,EvaluationMath.EvaluateCurve(curve,2.5m));
        Assert.Equal(5000,EvaluationMath.EvaluateCurve(curve,5m));
        Assert.Equal(7500,EvaluationMath.EvaluateCurve(curve,7.5m));
        Assert.Equal(10000,EvaluationMath.EvaluateCurve(curve,10m));
        Assert.Equal(10000,EvaluationMath.EvaluateCurve(curve,15m));
        var thirds=CurveDef(EvaluationCurveKind.Positive,0m,3m);
        Assert.Equal(3333,EvaluationMath.EvaluateCurve(thirds,1m));
        Assert.Equal(6667,EvaluationMath.EvaluateCurve(thirds,2m));
    }

    [Fact]
    public void InverseCurveEvaluatesBoundsSaturationAndMidpoint()
    {
        var curve=CurveDef(EvaluationCurveKind.Inverse,0m,4m);
        Assert.Equal(10000,EvaluationMath.EvaluateCurve(curve,-1m));
        Assert.Equal(10000,EvaluationMath.EvaluateCurve(curve,0m));
        Assert.Equal(7500,EvaluationMath.EvaluateCurve(curve,1m));
        Assert.Equal(5000,EvaluationMath.EvaluateCurve(curve,2m));
        Assert.Equal(2500,EvaluationMath.EvaluateCurve(curve,3m));
        Assert.Equal(0,EvaluationMath.EvaluateCurve(curve,4m));
        Assert.Equal(0,EvaluationMath.EvaluateCurve(curve,5m));
    }

    [Fact]
    public void OptimalCurveEvaluatesIdealPlateauAndShoulders()
    {
        var curve=CurveDef(EvaluationCurveKind.Optimal,0m,6m,2m,4m);
        Assert.Equal(0,EvaluationMath.EvaluateCurve(curve,-1m));
        Assert.Equal(0,EvaluationMath.EvaluateCurve(curve,0m));
        Assert.Equal(5000,EvaluationMath.EvaluateCurve(curve,1m));
        Assert.Equal(10000,EvaluationMath.EvaluateCurve(curve,2m));
        Assert.Equal(10000,EvaluationMath.EvaluateCurve(curve,3m));
        Assert.Equal(10000,EvaluationMath.EvaluateCurve(curve,4m));
        Assert.Equal(5000,EvaluationMath.EvaluateCurve(curve,5m));
        Assert.Equal(0,EvaluationMath.EvaluateCurve(curve,6m));
        Assert.Equal(0,EvaluationMath.EvaluateCurve(curve,7m));
        var point=CurveDef(EvaluationCurveKind.Optimal,0m,6m,3m,3m);
        Assert.Equal(10000,EvaluationMath.EvaluateCurve(point,3m));
        Assert.Equal(5000,EvaluationMath.EvaluateCurve(point,1.5m));
        Assert.Equal(5000,EvaluationMath.EvaluateCurve(point,4.5m));
    }

    [Fact]
    public void ThresholdCurveUsesInclusiveUpperBoundsAndCatchAll()
    {
        var curve=CurveDef(EvaluationCurveKind.Threshold,0m,null,null,null,(1m,2000),(2m,6000),(null,10000));
        Assert.Equal(2000,EvaluationMath.EvaluateCurve(curve,-99m));
        Assert.Equal(2000,EvaluationMath.EvaluateCurve(curve,1m));
        Assert.Equal(6000,EvaluationMath.EvaluateCurve(curve,1.0001m));
        Assert.Equal(6000,EvaluationMath.EvaluateCurve(curve,2m));
        Assert.Equal(10000,EvaluationMath.EvaluateCurve(curve,2.0001m));
        Assert.Equal(10000,EvaluationMath.EvaluateCurve(curve,999m));
        var single=CurveDef(EvaluationCurveKind.Threshold,0m,null,null,null,(null,4321));
        Assert.Equal(4321,EvaluationMath.EvaluateCurve(single,-123m));
        Assert.Equal(4321,EvaluationMath.EvaluateCurve(single,123m));
    }

    [Fact]
    public void CurveValidationRejectsIllegalParametersAndUnknownFields()
    {
        void Rejects(EvaluationCurveConfig curve,string because)
        {
            var pack=Pack(BaseOfficialContent.OwnerId,new[]{RuleConfig(
                "StardewGenetics.Base.rule.bad",BaseEvaluationContent.ProductionUseId,
                EvaluationRuleLayer.BaseDefault,Crit(Yield,1m,EvaluationMissingPolicy.Optional,curve))});
            var result=Validate(KnownOfficial(),(BaseOfficialContent.OwnerId,pack));
            Assert.NotEmpty(result.Diagnostics);
            Assert.Empty(result.RuleSet.Rules);
            Assert.True(result.Diagnostics.Any(message=>
                    message.Contains("curve",StringComparison.OrdinalIgnoreCase)||
                    message.Contains("Min",StringComparison.OrdinalIgnoreCase)||
                    message.Contains("Ideal",StringComparison.OrdinalIgnoreCase)||
                    message.Contains("Threshold",StringComparison.OrdinalIgnoreCase)||
                    message.Contains("unknown",StringComparison.OrdinalIgnoreCase)),
                because);
        }
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Positive,Min=1,Max=1},"equal bounds");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Positive,Min=1},"missing max");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Inverse,Min=1,Max=2,IdealMin=1.5m},"extra ideal");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Positive,Min=1,Max=2,Points=new()},"extra points");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Optimal,Min=0,IdealMin=0,IdealMax=1,Max=2},"min equals idealMin");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Optimal,Min=0,IdealMin=0.8m,IdealMax=0.4m,Max=1},"ideal reversed");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Optimal,Min=0,IdealMin=0.4m,IdealMax=1,Max=1},"idealMax equals max");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Threshold,Points=new(){new(){UpTo=1,Score=1000}}},"missing catch-all");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Threshold,Points=new(){new(){UpTo=2,Score=1000},new(){UpTo=2,Score=2000},new(){Score=3000}}},"non-increasing");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Threshold,Points=new(){new(){Score=1000},new(){Score=2000}}},"multiple catch-all");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Threshold,Points=new(){new(){UpTo=1,Score=10001},new(){Score=2000}}},"score out of range");
        Rejects(new EvaluationCurveConfig{Type=EvaluationCurveKind.Threshold,Points=Enumerable.Range(0,17)
            .Select(index=>new EvaluationThresholdPointConfig{UpTo=index,Score=100}).Append(new(){Score=100}).ToList()},"too many points");
        Rejects(new EvaluationCurveConfig{Type=(EvaluationCurveKind)99},"unknown enum");
        var unknownJson="{\"Type\":\"Positive\",\"Min\":0,\"Max\":1,\"Bogus\":2}";
        var unknownCurve=JsonSerializer.Deserialize<EvaluationCurveConfig>(unknownJson,BaseEvaluationContent.SerializerOptions)!;
        Assert.NotNull(unknownCurve.Additional);
        var packUnknown=new EvaluationContentPack{OwnerId=BaseOfficialContent.OwnerId,Version="1.0.0",
            GradeThresholds=new(),EconomicEffects=BaseEvaluationContent.DefaultEconomicEffectsConfig(),
            ProcessingMappings=new(){ContractVersion=0,Status=BaseEvaluationContent.ProcessingPendingStatus},
            Rules=new(){RuleConfig("StardewGenetics.Base.rule.unknown",BaseEvaluationContent.ProductionUseId,
                EvaluationRuleLayer.BaseDefault,Crit(Yield,1m,EvaluationMissingPolicy.Optional,unknownCurve))}};
        Assert.NotEmpty(Validate(KnownOfficial(),(BaseOfficialContent.OwnerId,packUnknown)).Diagnostics);
        Assert.ThrowsAny<JsonException>(()=>JsonSerializer.Deserialize<EvaluationCurveConfig>(
            "{\"Type\":\"Positive\",\"Min\":\"NaN\",\"Max\":1}",BaseEvaluationContent.SerializerOptions));
        Assert.ThrowsAny<JsonException>(()=>JsonSerializer.Deserialize<EvaluationCurveConfig>(
            "{\"Type\":\"Positive\",\"Min\":0,\"Max\":\"Infinity\"}",BaseEvaluationContent.SerializerOptions));
    }

    [Fact]
    public void DefaultGradeThresholdsClassifyFiveLevelsAndCriticalPoints()
    {
        var thresholds=EvaluationGradeThresholds.Default;
        Assert.True(thresholds.IsValid(out _));
        var cases=new (int Score,EvaluationGrade Grade)[]
        {
            (0,EvaluationGrade.Unsuitable),(3999,EvaluationGrade.Unsuitable),
            (4000,EvaluationGrade.Ordinary),(5999,EvaluationGrade.Ordinary),
            (6000,EvaluationGrade.Good),(7999,EvaluationGrade.Good),
            (8000,EvaluationGrade.Excellent),(9499,EvaluationGrade.Excellent),
            (9500,EvaluationGrade.Outstanding),(10000,EvaluationGrade.Outstanding)
        };
        foreach(var (score,grade) in cases)Assert.Equal(grade,thresholds.Classify(score));
        var custom=new EvaluationGradeThresholds(1000,3000,7000,9000);
        Assert.True(custom.IsValid(out _));
        Assert.Equal(EvaluationGrade.Unsuitable,custom.Classify(999));
        Assert.Equal(EvaluationGrade.Ordinary,custom.Classify(1000));
        Assert.Equal(EvaluationGrade.Good,custom.Classify(3000));
        Assert.Equal(EvaluationGrade.Excellent,custom.Classify(7000));
        Assert.Equal(EvaluationGrade.Outstanding,custom.Classify(9000));
        foreach(var bad in new[]
                {
                    new EvaluationGradeThresholds(0,6000,8000,9500),
                    new EvaluationGradeThresholds(4000,4000,8000,9500),
                    new EvaluationGradeThresholds(4000,6000,6000,9500),
                    new EvaluationGradeThresholds(4000,6000,8000,8000),
                    new EvaluationGradeThresholds(4000,6000,9500,9000),
                    new EvaluationGradeThresholds(4000,6000,8000,10001)
                })
        {
            Assert.False(bad.IsValid(out _));
        }
        var pack=Pack(BaseOfficialContent.OwnerId,new[]{RuleConfig("StardewGenetics.Base.rule.grade",
            BaseEvaluationContent.ProductionUseId,EvaluationRuleLayer.BaseDefault,
            Crit(Yield,1m,EvaluationMissingPolicy.Required,new EvaluationCurveConfig{
                Type=EvaluationCurveKind.Threshold,Points=new(){new(){Score=5000}}}))},
            new EvaluationGradeThresholdsConfig{OrdinaryMin=2000,GoodMin=4000,ExcellentMin=6000,OutstandingMin=8000});
        var rule=SingleRule(pack,"StardewGenetics.Base.rule.grade");
        var result=EvaluationEngine.Evaluate(rule,Pheno((Yield,1m)),Context(decimals:2),"rules");
        Assert.Equal(5000,result.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Good,result.Grade);
        var invalidPack=Pack(BaseOfficialContent.OwnerId,new[]{RuleConfig("StardewGenetics.Base.rule.grade",
            BaseEvaluationContent.ProductionUseId,EvaluationRuleLayer.BaseDefault,
            Crit(Yield,1m,EvaluationMissingPolicy.Required,Thr((null,5000))))},
            new EvaluationGradeThresholdsConfig{OrdinaryMin=5000,GoodMin=4000,ExcellentMin=6000,OutstandingMin=8000});
        Assert.NotEmpty(Validate(KnownOfficial(),(BaseOfficialContent.OwnerId,invalidPack)).Diagnostics);
    }

    [Fact]
    public void DisplayRoundingAndGradeRemainConsistentAcrossAllScoresAndPrecisions()
    {
        var thresholds=EvaluationGradeThresholds.Default;
        foreach(int decimals in new[]{0,1,2})
        {
            for(int score=0;score<=10000;score++)
            {
                int display=EvaluationMath.RoundToDisplayFixed(score,decimals);
                string text=EvaluationMath.FormatDisplayScore(display,decimals);
                decimal parsed=decimal.Parse(text,CultureInfo.InvariantCulture);
                int parsedFixed=EvaluationMath.RoundAwayFromZero(parsed*100m);
                Assert.Equal(display,parsedFixed);
                var grade=thresholds.Classify(display);
                var gradeFromDisplayed=thresholds.Classify(parsedFixed);
                Assert.Equal(gradeFromDisplayed,grade);
            }
        }
        int boundary=EvaluationMath.RoundToDisplayFixed(9499,0);
        Assert.Equal(9500,boundary);
        Assert.Equal("95",EvaluationMath.FormatDisplayScore(boundary,0));
        Assert.Equal(EvaluationGrade.Outstanding,thresholds.Classify(boundary));
        int exact=EvaluationMath.RoundToDisplayFixed(9499,2);
        Assert.Equal(9499,exact);
        Assert.Equal("94.99",EvaluationMath.FormatDisplayScore(exact,2));
        Assert.Equal(EvaluationGrade.Excellent,thresholds.Classify(exact));
        Assert.Equal("95.0",EvaluationMath.FormatDisplayScore(EvaluationMath.RoundToDisplayFixed(9499,1),1));
        Assert.Equal(EvaluationGrade.Outstanding,thresholds.Classify(EvaluationMath.RoundToDisplayFixed(9499,1)));
        Assert.Equal(EvaluationGrade.Ordinary,thresholds.Classify(EvaluationMath.RoundToDisplayFixed(3999,0)));
        Assert.Equal("40",EvaluationMath.FormatDisplayScore(EvaluationMath.RoundToDisplayFixed(3999,0),0));
        var pack=Pack(BaseOfficialContent.OwnerId,new[]{RuleConfig("StardewGenetics.Base.rule.rounding",
            BaseEvaluationContent.ProductionUseId,EvaluationRuleLayer.BaseDefault,
            Crit(Yield,1m,EvaluationMissingPolicy.Required,Pos(0m,100m)))});
        var rule=SingleRule(pack,"StardewGenetics.Base.rule.rounding");
        var phenotype=Pheno((Yield,94.99m));
        var two=EvaluationEngine.Evaluate(rule,phenotype,Context(decimals:2),"rules");
        Assert.Equal(9499,two.RawScoreFixed);
        Assert.Equal(9499,two.DisplayScoreFixed);
        Assert.Equal("94.99",two.DisplayScoreText);
        Assert.Equal(EvaluationGrade.Excellent,two.Grade);
        var zero=EvaluationEngine.Evaluate(rule,phenotype,Context(decimals:0),"rules");
        Assert.Equal(9499,zero.RawScoreFixed);
        Assert.Equal(9500,zero.DisplayScoreFixed);
        Assert.Equal("95",zero.DisplayScoreText);
        Assert.Equal(EvaluationGrade.Outstanding,zero.Grade);
    }

    [Fact]
    public void WeightedScoreUsesFixedPointAndAwayFromZeroRounding()
    {
        var half=BuildRule("StardewGenetics.Base.rule.half",
            Crit(Yield,1m,EvaluationMissingPolicy.Required,Thr((0m,0),(null,1))),
            Crit(Sweetness,1m,EvaluationMissingPolicy.Required,Thr((null,0))));
        var halfResult=EvaluationEngine.Evaluate(half,Pheno((Yield,1m),(Sweetness,0m)),Context(),"rules");
        Assert.Equal(EvaluationStatus.Evaluated,halfResult.Status);
        Assert.Equal(1,halfResult.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Unsuitable,halfResult.Grade);
        var weighted=BuildRule("StardewGenetics.Base.rule.weighted",
            Crit(Yield,1m,EvaluationMissingPolicy.Required,Thr((null,3333))),
            Crit(Sweetness,2m,EvaluationMissingPolicy.Required,Thr((null,3334))));
        var weightedResult=EvaluationEngine.Evaluate(weighted,Pheno((Yield,0m),(Sweetness,0m)),Context(),"rules");
        Assert.Equal(3334,weightedResult.RawScoreFixed);
        var allHigh=BuildRule("StardewGenetics.Base.rule.high",
            Crit(Yield,3m,EvaluationMissingPolicy.Required,Pos(0m,1m)),
            Crit(Sweetness,1m,EvaluationMissingPolicy.Required,Pos(0m,1m)));
        var highResult=EvaluationEngine.Evaluate(allHigh,Pheno((Yield,1m),(Sweetness,1m)),Context(),"rules");
        Assert.Equal(10000,highResult.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Outstanding,highResult.Grade);
    }

    [Fact]
    public void OptionalMissingRenormalizesWeightsAndIsNotTreatedAsZero()
    {
        var rule=BuildRule("StardewGenetics.Base.rule.optional",
            Crit(Yield,3m,EvaluationMissingPolicy.Optional,Thr((null,8000))),
            Crit(Sweetness,1m,EvaluationMissingPolicy.Optional,Thr((null,1000))));
        var onlyFirst=EvaluationEngine.Evaluate(rule,Pheno((Yield,0m)),Context(),"rules");
        Assert.Equal(EvaluationStatus.Evaluated,onlyFirst.Status);
        Assert.Equal(8000,onlyFirst.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Excellent,onlyFirst.Grade);
        var omitted=Assert.Single(onlyFirst.Contributions,item=>item.EffectId==Sweetness);
        Assert.Equal(EvaluationContributionStatus.MissingOptionalOmitted,omitted.Status);
        Assert.Null(omitted.CriterionScoreFixed);
        var both=EvaluationEngine.Evaluate(rule,Pheno((Yield,0m),(Sweetness,0m)),Context(),"rules");
        Assert.Equal(6250,both.RawScoreFixed);
        var onlySecond=EvaluationEngine.Evaluate(rule,Pheno((Sweetness,0m)),Context(),"rules");
        Assert.Equal(1000,onlySecond.RawScoreFixed);
        Assert.Equal(EvaluationGrade.Unsuitable,onlySecond.Grade);
    }

    [Fact]
    public void RequiredMissingBlockedAndAllMissingReturnNotEvaluable()
    {
        var rule=BuildRule("StardewGenetics.Base.rule.required",
            Crit(Yield,2m,EvaluationMissingPolicy.Required,Pos(0m,1m)),
            Crit(Sweetness,1m,EvaluationMissingPolicy.Optional,Pos(0m,1m)));
        var missing=EvaluationEngine.Evaluate(rule,Pheno((Sweetness,0.5m)),Context(),"rules");
        Assert.Equal(EvaluationStatus.NotEvaluable,missing.Status);
        Assert.Null(missing.RawScoreFixed);
        Assert.Null(missing.DisplayScoreFixed);
        Assert.Null(missing.Grade);
        Assert.Null(missing.DisplayScoreText);
        Assert.Contains(missing.LimitingFactors,factor=>factor.EffectId==Yield&&
            factor.Reason==EvaluationLimitingReason.MissingRequired);
        Assert.Contains(missing.Diagnostics,message=>message.Contains(Yield,StringComparison.Ordinal));
        var blockedInput=EvaluationPhenotypeInput.Trusted(new Dictionary<string,PhenotypeEntry>
        {
            [Yield]=PhenotypeEntry.Blocked(),[Sweetness]=PhenotypeEntry.Numeric(0.5m)
        });
        var blocked=EvaluationEngine.Evaluate(rule,blockedInput,Context(),"rules");
        Assert.Equal(EvaluationStatus.NotEvaluable,blocked.Status);
        Assert.Contains(blocked.LimitingFactors,factor=>factor.EffectId==Yield&&
            factor.Reason==EvaluationLimitingReason.BlockedRequired);
        var allOptional=BuildRule("StardewGenetics.Base.rule.alloptional",
            Crit(Yield,1m,EvaluationMissingPolicy.Optional,Pos(0m,1m)),
            Crit(Sweetness,1m,EvaluationMissingPolicy.Optional,Pos(0m,1m)));
        var none=EvaluationEngine.Evaluate(allOptional,Pheno(),Context(),"rules");
        Assert.Equal(EvaluationStatus.NotEvaluable,none.Status);
        Assert.Null(none.RawScoreFixed);
        Assert.All(none.Contributions,item=>Assert.Equal(EvaluationContributionStatus.MissingOptionalOmitted,item.Status));
        var blockedOptional=EvaluationEngine.Evaluate(allOptional,new EvaluationPhenotypeInput(
            EvaluationInputStatus.Trusted,new Dictionary<string,PhenotypeEntry>
            {
                [Yield]=PhenotypeEntry.Blocked(),[Sweetness]=PhenotypeEntry.Numeric(0.5m)
            }),Context(),"rules");
        Assert.Equal(EvaluationStatus.Evaluated,blockedOptional.Status);
        Assert.Equal(5000,blockedOptional.RawScoreFixed);
        Assert.Contains(blockedOptional.Diagnostics,message=>message.Contains(Yield,StringComparison.Ordinal));
        var discreteRequired=BuildRule("StardewGenetics.Base.rule.discrete",
            Crit(Yield,1m,EvaluationMissingPolicy.Required,Pos(0m,1m)));
        var discrete=EvaluationEngine.Evaluate(discreteRequired,new EvaluationPhenotypeInput(
            EvaluationInputStatus.Trusted,new Dictionary<string,PhenotypeEntry>
            {
                [Yield]=PhenotypeEntry.Discrete(new[]{"red","blue"})
            }),Context(),"rules");
        Assert.Equal(EvaluationStatus.NotEvaluable,discrete.Status);
        Assert.Contains(discrete.LimitingFactors,factor=>factor.Reason==EvaluationLimitingReason.NonNumericRequired);
        var huge=EvaluationEngine.Evaluate(requiredRule(),Pheno((Yield,decimal.MaxValue)),Context(),"rules");
        Assert.Equal(EvaluationStatus.Evaluated,huge.Status);
        Assert.Equal(10000,huge.RawScoreFixed);
    }

    private static EvaluationRuleDefinition requiredRule()=>BuildRule("StardewGenetics.Base.rule.required-huge",
        Crit(Yield,1m,EvaluationMissingPolicy.Required,Pos(0m,1m)));

    [Fact]
    public void PhenotypeAdapterMapsCoreResultsWithoutLeakingContributorsOrInteractions()
    {
        var coreEffects=new List<PhenotypeEffect>
        {
            new(Yield,0.25,Array.Empty<string>(),false,new[]{"trait.secret"},new[]{"interaction.secret"}),
            new(Sweetness,null,new[]{"red","red","blue"},false,Array.Empty<string>(),Array.Empty<string>()),
            new(Acidity,null,Array.Empty<string>(),true,new[]{"trait.blocked"},Array.Empty<string>()),
            new(Aroma,double.NaN,Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>()),
            new(Spiciness,double.PositiveInfinity,Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>())
        };
        var input=EvaluationPhenotypeAdapter.FromCore(coreEffects);
        Assert.Equal(EvaluationInputStatus.Trusted,input.Status);
        Assert.Equal(PhenotypePresence.PresentNumeric,input.Effects[Yield].Presence);
        Assert.Equal(0.25m,input.Effects[Yield].NumericValue);
        Assert.Equal(PhenotypePresence.PresentDiscrete,input.Effects[Sweetness].Presence);
        Assert.Equal(new[]{"blue","red"},input.Effects[Sweetness].DiscreteValues);
        Assert.Equal(PhenotypePresence.Blocked,input.Effects[Acidity].Presence);
        Assert.Equal(PhenotypePresence.Blocked,input.Effects[Aroma].Presence);
        Assert.Equal(PhenotypePresence.Blocked,input.Effects[Spiciness].Presence);
        Assert.DoesNotContain("trait.secret",BaseEvaluationContent.SerializeAsset(input),StringComparison.Ordinal);
        Assert.DoesNotContain("interaction.secret",BaseEvaluationContent.SerializeAsset(input),StringComparison.Ordinal);
        Assert.Equal(EvaluationInputStatus.Unavailable,EvaluationPhenotypeAdapter.FromCore(null).Status);
        Assert.Equal(EvaluationInputStatus.Unavailable,
            EvaluationPhenotypeAdapter.FromHostLookup(null,null,null).Status);
        Assert.Equal(EvaluationInputStatus.Unavailable,EvaluationPhenotypeAdapter.FromHostLookup(
            new StardewGenetics.Host.HostMaterialEntityLookup(
                StardewGenetics.Host.HostMaterialLookupStatus.Unbound),null,null).Status);
    }

    [Fact]
    public void PhenotypeAdapterUsesRealCorePhenotypeAndHostLookup()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var material=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        var tracked=B2TestSupport.TrackMaterial(core,material,"b71-material");
        var lookup=B2TestSupport.Lookup(tracked);
        var expected=core.Query.EvaluatePhenotype(tracked.Record);
        var adapter=EvaluationPhenotypeAdapter.FromHostLookup(lookup,core.Query,catalog);
        Assert.Equal(EvaluationInputStatus.Trusted,adapter.Status);
        foreach(var effect in expected.Where(effect=>!effect.Blocked&&effect.NumericValue.HasValue))
        {
            Assert.Equal(PhenotypePresence.PresentNumeric,adapter.Effects[effect.EffectId].Presence);
            Assert.Equal((decimal)effect.NumericValue!.Value,adapter.Effects[effect.EffectId].NumericValue);
        }
        var unfrozen=EvaluationPhenotypeAdapter.FromHostLookup(lookup,core.Query,
            catalog with {RulesFrozen=false});
        Assert.Equal(EvaluationInputStatus.Unavailable,unfrozen.Status);
    }
}
