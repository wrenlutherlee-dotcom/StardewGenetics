using System.Globalization;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Base.Tests;

internal static class B73TestSupport
{
    internal const string Owner="StardewGenetics.Base";
    internal const string EffectPrefix=Owner+".effect.";
    internal const string Sweetness=EffectPrefix+"sweetness";
    internal const string Acidity=EffectPrefix+"acidity";
    internal const string Aroma=EffectPrefix+"aroma";
    internal const string Spiciness=EffectPrefix+"spiciness";
    internal const string ProcessingBonus=EffectPrefix+"processing_bonus";
    internal const string Nutrition=EffectPrefix+"nutrition_multiplier";
    internal const string Healing=EffectPrefix+"healing_multiplier";
    internal const string Yield=EffectPrefix+"yield_bonus";
    internal const string Market=EffectPrefix+"market_value_multiplier";
    internal const string Growth="StardewGenetics.Host.effect.growth_speed";
    internal const string FlowerColor="StardewGenetics.Host.effect.flower_color";
    internal const string GrapeSpecies="StardewGenetics.Base.species.crop.grape";
    internal const string StrawberrySpecies="StardewGenetics.Base.species.crop.strawberry";
    internal const string ParsnipSpecies="StardewGenetics.Base.species.crop.parsnip";

    internal static IReadOnlyCollection<string> KnownOfficial()=>BaseEvaluationContent.OfficialKnownEffectIds();

    internal static IReadOnlyCollection<string> KnownWith(params string[] extra)
    {
        var set=new HashSet<string>(KnownOfficial(),StringComparer.Ordinal);
        foreach(var id in extra)set.Add(id);
        return set;
    }

    internal static EvaluationRuleSet OfficialRuleSet()=>B72TestSupport.OfficialRuleSet();

    internal static EvaluationRuleSet BuildRuleSet(IEnumerable<ProcessingRuleConfig> processingRules,
        IReadOnlyCollection<string>? known=null,Action<EvaluationContentPack>? mutateOfficial=null,
        params (string Key,EvaluationContentPack Pack)[] extraPacks)
    {
        var pack=BaseEvaluationContent.DefaultPack();
        pack.ProcessingMappings=new EvaluationProcessingMappingsConfig
        {
            ContractVersion=BaseEvaluationContent.ProcessingContractVersion,
            Status=BaseEvaluationContent.ProcessingActiveStatus,
            Rules=processingRules.ToList()
        };
        mutateOfficial?.Invoke(pack);
        var dict=new Dictionary<string,EvaluationContentPack>(StringComparer.Ordinal)
        {
            [Owner]=pack
        };
        foreach(var (key,extra) in extraPacks)dict[key]=extra;
        var validation=EvaluationContentValidator.Validate(dict,known??KnownOfficial());
        if(validation.Diagnostics.Count>0)
            throw new InvalidOperationException("Invalid test content: "+string.Join("; ",validation.Diagnostics));
        if(!validation.RuleSet.IsTrusted)
            throw new InvalidOperationException("Test content rule set is not trusted.");
        return validation.RuleSet;
    }

    internal static ProcessingInputConfig Input(string effectId,EvaluationMissingPolicy missing=EvaluationMissingPolicy.Optional,
        decimal weight=1m,decimal? acceptedMin=null,decimal? acceptedMax=null)=>
        new()
        {
            EffectId=effectId,Weight=weight,Missing=missing,
            AcceptedMinimum=acceptedMin,AcceptedMaximum=acceptedMax
        };

    internal static ProcessingOutputConfig DirectOutput(string effectId,string? inputEffectId=null,
        decimal? min=null,decimal? max=null,EvaluationMissingPolicy missing=EvaluationMissingPolicy.Optional,
        decimal? acceptedMin=null,decimal? acceptedMax=null)=>new()
        {
            EffectId=effectId,Operation=ProcessingOutputOperation.Direct,
            Inputs=new(){Input(inputEffectId??effectId,missing,1m,acceptedMin,acceptedMax)},
            Minimum=min,Maximum=max
        };

    internal static ProcessingOutputConfig ScaleOutput(string effectId,decimal factor,decimal min,decimal max,
        string? inputEffectId=null,EvaluationMissingPolicy missing=EvaluationMissingPolicy.Optional,
        decimal? acceptedMin=null,decimal? acceptedMax=null)=>new()
        {
            EffectId=effectId,Operation=ProcessingOutputOperation.Scale,
            Inputs=new(){Input(inputEffectId??effectId,missing,1m,acceptedMin,acceptedMax)},
            Factor=factor,Minimum=min,Maximum=max
        };

    internal static ProcessingOutputConfig LinearOutput(string effectId,decimal factor,decimal offset,
        decimal min,decimal max,string? inputEffectId=null,
        EvaluationMissingPolicy missing=EvaluationMissingPolicy.Optional,
        decimal? acceptedMin=null,decimal? acceptedMax=null)=>new()
        {
            EffectId=effectId,Operation=ProcessingOutputOperation.Linear,
            Inputs=new(){Input(inputEffectId??effectId,missing,1m,acceptedMin,acceptedMax)},
            Factor=factor,Offset=offset,Minimum=min,Maximum=max
        };

    internal static ProcessingOutputConfig RangeMapOutput(string effectId,decimal inputMin,decimal inputMax,
        decimal min,decimal max,string? inputEffectId=null,
        EvaluationMissingPolicy missing=EvaluationMissingPolicy.Optional,
        decimal? acceptedMin=null,decimal? acceptedMax=null)=>new()
        {
            EffectId=effectId,Operation=ProcessingOutputOperation.RangeMap,
            Inputs=new(){Input(inputEffectId??effectId,missing,1m,acceptedMin,acceptedMax)},
            InputMinimum=inputMin,InputMaximum=inputMax,Minimum=min,Maximum=max
        };

    internal static ProcessingOutputConfig CombineOutput(string effectId,decimal min,decimal max,
        params (string EffectId,decimal Weight,EvaluationMissingPolicy Missing)[] inputs)=>new()
        {
            EffectId=effectId,Operation=ProcessingOutputOperation.WeightedCombine,
            Inputs=inputs.Select(item=>Input(item.EffectId,item.Missing,item.Weight)).ToList(),
            Minimum=min,Maximum=max
        };

    internal static ProcessingRuleConfig Rule(string ruleId,EvaluationRuleLayer layer,
        string[]? machines=null,string[]? species=null,string[]? sourceItems=null,string[]? categories=null,
        string[]? productKinds=null,ProcessingOutputConfig[]? outputs=null,
        List<ProcessingProductEconomicEffectConfig>? economicEffects=null,
        ProcessingMachineEffectsConfig? machineEffects=null,string revision="1.0.0",string? owner=null)=>
        new()
        {
            RuleId=ruleId,RuleRevision=revision,Layer=layer,
            MachineIds=machines?.ToList()??new List<string>(),
            SpeciesIds=species?.ToList()??new List<string>(),
            SourceItemIds=sourceItems?.ToList()??new List<string>(),
            Categories=categories?.ToList()??new List<string>(),
            ProductKinds=productKinds?.ToList()??new List<string>(),
            Outputs=outputs?.ToList()??new List<ProcessingOutputConfig>(),
            ProductEconomicEffects=economicEffects,
            MachineEffects=machineEffects
        };

    internal static EvaluationCriterionConfig Criterion(string effectId,decimal weight,
        EvaluationMissingPolicy missing,EvaluationCurveConfig curve)=>new()
        {
            EffectId=effectId,Weight=weight,Missing=missing,Curve=curve
        };

    internal static EvaluationCurveConfig Positive(decimal min=0m,decimal max=1m)=>new()
    {
        Type=EvaluationCurveKind.Positive,Min=min,Max=max
    };

    internal static EvaluationCurveConfig Threshold(int score)=>new()
    {
        Type=EvaluationCurveKind.Threshold,
        Points=new(){new EvaluationThresholdPointConfig{UpTo=null,Score=score}}
    };

    internal static EvaluationRuleConfig EvalRule(string ruleId,string useId,EvaluationRuleLayer? layer,
        EvaluationCriterionConfig[] criteria,IEnumerable<string>? species=null,
        IEnumerable<string>? machines=null,IEnumerable<string>? categories=null,
        IEnumerable<string>? productKinds=null,IEnumerable<string>? items=null,
        IEnumerable<EvaluationSubjectKind>? kinds=null)=>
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

    internal static EvaluationContentPack ThirdPartyPack(string owner,IEnumerable<EvaluationRuleConfig>? rules=null,
        IEnumerable<ProcessingRuleConfig>? processingRules=null,IEnumerable<string>? sensory=null,
        EvaluationEconomicEffectsConfig? economicEffects=null,
        EvaluationProcessingMappingsConfig? mappings=null)=>
        new()
        {
            FormatVersion=BaseEvaluationContent.CurrentFormatVersion,
            OwnerId=owner,
            Version="1.0.0",
            GradeThresholds=new EvaluationGradeThresholdsConfig(),
            Rules=rules?.ToList()??new List<EvaluationRuleConfig>
            {
                EvalRule(owner+".rule.default",owner+".use.default",EvaluationRuleLayer.BaseDefault,
                    new[]{Criterion(Yield,1m,EvaluationMissingPolicy.Optional,Positive(0m,1m))})
            },
            EconomicEffects=economicEffects,
            ProcessingMappings=mappings??(processingRules!=null
                ?new EvaluationProcessingMappingsConfig
                {
                    ContractVersion=BaseEvaluationContent.ProcessingContractVersion,
                    Status=BaseEvaluationContent.ProcessingActiveStatus,
                    Rules=processingRules.ToList()
                }
                :null),
            Tasting=sensory!=null?new EvaluationTastingConfig{SensoryEffectIds=sensory.ToList()}:null
        };

    internal static ProcessingRuleDefinition BuildExplicitProcessingRule(string ruleId,ProcessingOutputConfig[] outputs,
        string[]? machines=null,string[]? species=null,string[]? categories=null,string[]? productKinds=null,
        string[]? sourceItems=null,string revision="1.0.0",string owner="StardewGenetics.Player")
    {
        static ProcessingOutputDefinition Output(ProcessingOutputConfig config)=>new(
            config.EffectId!,config.Operation!.Value,
            config.Inputs!.OrderBy(item=>item.EffectId,StringComparer.Ordinal)
                .Select(item=>new ProcessingInputDefinition(item.EffectId!,item.Weight!.Value,item.Missing!.Value,
                    item.AcceptedMinimum,item.AcceptedMaximum)).ToArray(),
            config.Factor,config.Offset,config.InputMinimum,config.InputMaximum,config.Minimum,config.Maximum);
        return new ProcessingRuleDefinition(owner,"player",owner+"."+ruleId,revision,
            EvaluationRuleLayer.PlayerExplicit,
            Array.AsReadOnly((machines??Array.Empty<string>()).OrderBy(value=>value,StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly((species??Array.Empty<string>()).OrderBy(value=>value,StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly((sourceItems??Array.Empty<string>()).OrderBy(value=>value,StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly((categories??Array.Empty<string>()).OrderBy(value=>value,StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly((productKinds??Array.Empty<string>()).OrderBy(value=>value,StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly(outputs.OrderBy(item=>item.EffectId,StringComparer.Ordinal).Select(Output).ToArray()),
            Array.Empty<ProcessingProductEconomicEffectDefinition>(),null);
    }

    internal static ProcessingInputSnapshot Genetic(string itemId,string? species,int quantity,
        params (string EffectId,decimal Value)[] effects)=>ProcessingInputSnapshot.TrustedGenetic(itemId,species,
        quantity,effects.ToDictionary(item=>item.EffectId,item=>PhenotypeEntry.Numeric(item.Value),
            StringComparer.Ordinal));

    internal static ProcessingInputSnapshot GeneticEntries(string itemId,string? species,int quantity,
        IReadOnlyDictionary<string,PhenotypeEntry> effects)=>
        ProcessingInputSnapshot.TrustedGenetic(itemId,species,quantity,effects);

    internal static ProcessingConversionPlan Plan(EvaluationRuleSet ruleSet,string machineId,string productKind,
        IEnumerable<ProcessingInputSnapshot> inputs,bool crossDay=false,string saveId="save-a",
        IReadOnlyList<ProcessingRuleDefinition>? explicitRules=null,bool allowExplicit=true)=>
        ProcessingConversionEngine.Plan(ruleSet,
            new ProcessingContext(saveId,machineId,productKind,crossDay,null,allowExplicit),inputs.ToList(),
            explicitRules);

    internal static ProcessedProductData Product(string saveId="save-a",string productKind="wine",
        string machineId=ProcessingVanillaIds.KegMachineId,string sourceItem="(O)398",
        string? species=GrapeSpecies,string ruleId="StardewGenetics.Base.processing.rule.keg.wine",
        string ruleRevision="1.0.0",(string EffectId,decimal Value)[]? phenotype=null,
        (string EffectId,decimal Value)[]? economics=null,
        (string EffectId,string[] Values)[]? discrete=null)
    {
        var entries=new List<ProcessingPhenotypeEntry>();
        var numeric=phenotype??new[]{(Sweetness,0.75m),(Aroma,0.5m)};
        foreach(var (effectId,value) in numeric)
            entries.Add(new ProcessingPhenotypeEntry(effectId,PhenotypeEntry.Numeric(value)));
        if(discrete!=null)
            foreach(var (effectId,values) in discrete)
                entries.Add(new ProcessingPhenotypeEntry(effectId,PhenotypeEntry.Discrete(values)));
        var economicList=new List<ProcessingEconomicEffect>();
        var econ=economics??new[]{(ProcessingEconomicEffectIds.ProcessedSalePriceBonus,0.25m),
            (ProcessingEconomicEffectIds.HealthRecoveryBonus,0.1m)};
        foreach(var (effectId,value) in econ)
            economicList.Add(new ProcessingEconomicEffect(effectId,value));
        bool ok=ProcessingProductCodec.TryCreateProduct(saveId,productKind,machineId,sourceItem,species,ruleId,
            ruleRevision,entries,economicList,out var product,out var error);
        if(!ok||product==null)throw new InvalidOperationException("Invalid product fixture: "+error);
        return product;
    }

    internal static string Encode(ProcessedProductData product)
    {
        var status=ProcessingProductCodec.TryEncode(product,out var json,out var error);
        if(status!=ProcessingEncodeStatus.Ok||json==null)
            throw new InvalidOperationException("Product encode failed: "+error);
        return json;
    }

    internal static ProcessingDecodeResult Decode(string json,string? expectedSaveId="save-a")
    {
        bool ok=ProcessingProductCodec.TryDecode(json,expectedSaveId,out var result);
        if(!ok||!result.IsValid)throw new InvalidOperationException("Product decode failed: "+
            result.Isolation?.ReasonCode+" "+string.Join("; ",result.Isolation?.Diagnostics??Array.Empty<string>()));
        return result;
    }

    internal static ProcessingStackRequest StackRequest(ProcessingDecodeResult left,ProcessingDecodeResult right,
        bool vanilla=true,string? currentSaveId="save-a")=>
        new(vanilla,true,true,left,right,currentSaveId);

    internal static double ToDouble(decimal value)=>(double)value;

    internal static JsonElement ParseJson(string json)
    {
        using var document=JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
