using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

internal static class B74TestSupport
{
    internal const string Yield="StardewGenetics.Base.effect.yield_bonus";
    internal const string Growth="StardewGenetics.Host.effect.growth_speed";
    internal const string Sweetness="StardewGenetics.Base.effect.sweetness";
    internal const string Acidity="StardewGenetics.Base.effect.acidity";
    internal const string Aroma="StardewGenetics.Base.effect.aroma";
    internal const string Spiciness="StardewGenetics.Base.effect.spiciness";
    internal const string Nutrition="StardewGenetics.Base.effect.nutrition_multiplier";
    internal const string Healing="StardewGenetics.Base.effect.healing_multiplier";
    internal const string Processing="StardewGenetics.Base.effect.processing_bonus";
    internal const string Market="StardewGenetics.Base.effect.market_value_multiplier";
    internal const string Gloss="StardewGenetics.Base.effect.fruit_gloss";
    internal const string Stability="StardewGenetics.Base.effect.genetic_stability";
    internal const string ParsnipSpecies="StardewGenetics.Base.species.crop.parsnip";
    internal const string TulipSpecies="StardewGenetics.Base.species.crop.tulip";

    internal static EvaluationRuleSet OfficialRules()=>B72TestSupport.OfficialRuleSet();

    internal static EvaluationRuleSet BuildRules(IReadOnlyCollection<string>? known=null,
        Action<EvaluationContentPack>? mutateOfficial=null,
        params (string Key,EvaluationContentPack Pack)[] extraPacks)
    {
        var pack=BaseEvaluationContent.DefaultPack();
        mutateOfficial?.Invoke(pack);
        var dict=new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=pack
        };
        foreach(var (key,extra) in extraPacks)dict[key]=extra;
        var validation=EvaluationContentValidator.Validate(dict,known??BaseEvaluationContent.OfficialKnownEffectIds());
        if(validation.Diagnostics.Count>0)
            throw new InvalidOperationException("Invalid B74 test content: "+string.Join("; ",validation.Diagnostics));
        if(!validation.RuleSet.IsTrusted)
            throw new InvalidOperationException("B74 test content is not trusted.");
        return validation.RuleSet;
    }

    internal static EvaluationRuleSet RulesWithUse(string useSuffix,EvaluationCriterionConfig[] criteria,
        IEnumerable<string>? species=null)
    {
        string useId=BaseOfficialContent.OwnerId+".use."+useSuffix;
        var layer=species!=null?EvaluationRuleLayer.SpeciesOrMachine:EvaluationRuleLayer.BaseDefault;
        var rule=Rule(BaseOfficialContent.OwnerId+".rule."+useSuffix,useId,layer,criteria);
        if(species!=null)rule.SpeciesIds=species.ToList();
        var rules=new List<EvaluationRuleConfig>{rule};
        return BuildRules(mutateOfficial:pack=>{pack.Rules=rules;});
    }

    internal static EvaluationRuleConfig Rule(string ruleId,string useId,EvaluationRuleLayer layer,
        params EvaluationCriterionConfig[] criteria)=>new()
        {
            RuleId=ruleId,
            UseId=useId,
            Layer=layer,
            SubjectKinds=new List<EvaluationSubjectKind>{EvaluationSubjectKind.RawMaterial},
            Criteria=criteria.ToList()
        };

    internal static EvaluationCriterionConfig Criterion(string effectId,decimal weight,
        EvaluationMissingPolicy missing,EvaluationCurveConfig curve)=>
        new(){EffectId=effectId,Weight=weight,Missing=missing,Curve=curve};

    internal static EvaluationCurveConfig Positive(decimal min,decimal max)=>
        new(){Type=EvaluationCurveKind.Positive,Min=min,Max=max};

    internal static EvaluationCurveConfig Inverse(decimal min,decimal max)=>
        new(){Type=EvaluationCurveKind.Inverse,Min=min,Max=max};

    internal static EvaluationCurveConfig Optimal(decimal min,decimal idealMin,decimal idealMax,decimal max)=>
        new(){Type=EvaluationCurveKind.Optimal,Min=min,IdealMin=idealMin,IdealMax=idealMax,Max=max};

    internal static EvaluationCurveConfig Threshold(params (decimal? UpTo,int Score)[] points)=>new()
    {
        Type=EvaluationCurveKind.Threshold,
        Points=points.Select(point=>new EvaluationThresholdPointConfig{UpTo=point.UpTo,Score=point.Score}).ToList()
    };

    internal static EvaluationPhenotypeInput Pheno(params (string EffectId,decimal Value)[] effects)=>
        B72TestSupport.Phenotype(effects);

    internal static EvaluationRuleDefinition ResolveRule(EvaluationRuleSet ruleSet,EvaluationSubject subject,string useId)
    {
        var resolution=EvaluationRuleResolver.Resolve(ruleSet,subject,useId,null);
        Assert.Equal(EvaluationRuleResolutionStatus.Resolved,resolution.Status);
        return resolution.Rule!;
    }

    internal static UseEvaluationItem SyntheticItem(string useId,UseEvaluationDisplayState state,
        EvaluationGrade? grade=null,int? score=null,bool showScore=true,string? useName=null)
    {
        string gradeLabel=grade.HasValue?grade.Value.ToString():string.Empty;
        return new UseEvaluationItem(useId,useName??useId,state,grade,gradeLabel,
            showScore?score:null,showScore&&score.HasValue?(score.Value/100m).ToString("0.##",
                System.Globalization.CultureInfo.InvariantCulture):string.Empty,showScore,state==UseEvaluationDisplayState.HiddenOrRestricted,
            true,Array.Empty<UseEvaluationContributionView>(),Array.Empty<UseEvaluationLimitingView>(),
            Array.Empty<UseEvaluationAdvice>(),Array.Empty<UseEvaluationAdvice>(),Array.Empty<string>(),
            state.ToString());
    }

    internal static (TastingSaveState State,TastingStackIdentity Identity,TastingKnowledge Knowledge)
        StateWithTasting(string playerId="1001",int day=12)
    {
        var (core,catalog)=B72TestSupport.LoadOfficial();
        var record=core.InitialMaterials.Create(ParsnipSpecies);
        var tracked=B2TestSupport.TrackMaterial(core,record,"b74-tasting-material",1,"b74-save");
        var itemView=B72TestSupport.ItemView(modData:(TastingContract.MaterialBindingKey,"binding"));
        var identity=new TastingStackIdentity(TastingContract.StackFingerprintVersion,
            B72TestSupport.Fingerprint(core,catalog,itemView,tracked.Record));
        var knowledge=B72TestSupport.Knowledge((Sweetness,0.85m),(Aroma,0.6m));
        var recorded=TastingLedger.TryRecord(new TastingSaveState(),true,playerId,day,
            TastingContract.DefaultMaxRecordsPerPlayer,identity,knowledge);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,recorded.Status);
        return (recorded.Candidate!,identity,knowledge);
    }

    internal static string SectionText(IEnumerable<PresentationSection> sections)=>
        string.Join("\n",sections.SelectMany(section=>new[]{section.Header}.Concat(
            section.Rows.SelectMany(row=>new[]{row.Label,row.Value}))));
}
