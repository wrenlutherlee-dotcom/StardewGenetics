using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

internal enum BreedingPredictionMode
{
    Exact,
    Approximate,
    Restricted,
    Unavailable
}

internal sealed record BreedingPredictionRow(
    string Key,
    string Label,
    double Probability,
    long Count,
    string DenominatorKey)
{
    public string PercentText=>(Probability*100).ToString("0.##",CultureInfo.InvariantCulture)+"%";
}

/// <summary>可信预测候选：携带纯预测子代记录与其在可存活子代分布中的概率份额。</summary>
internal sealed record BreedingPredictionCandidate(
    GeneticRecord Record,
    double Probability,
    string Signature);

internal sealed record BreedingPredictionInput(
    string RuleId,
    ReproductionParent First,
    ReproductionParent? Second,
    string? FirstMaterialId,
    string? SecondMaterialId,
    CodexSaveState? State,
    ResearchDifficulty Difficulty,
    IReadOnlyList<string>? TargetEffectIds=null,
    int? SampleCount=null,
    long SaveGeneration=0,
    long CodexRevision=0,
    string? RuleFingerprint=null,
    CancellationToken CancellationToken=default,
    Random? Random=null);

internal sealed class BreedingPredictionResult
{
    internal BreedingPredictionMode Mode {get;init;}
    internal bool IsEstimate=>Mode==BreedingPredictionMode.Approximate;
    internal bool IsComplete {get;init;}
    internal string StrategyLabel {get;init;}="";
    internal string ReasonCode {get;init;}="";
    internal string ReasonText {get;init;}="";
    internal bool Compatible {get;init;}
    internal string? BlockingStatus {get;init;}
    internal string CompatibilityStatus {get;init;}="";
    internal int RequestedSamples {get;init;}
    internal int ValidSamples {get;init;}
    internal long TotalCombinations {get;init;}
    internal int MaxCombinations {get;init;}
    internal bool ShowGenotype {get;init;}
    internal bool ShowAlleles {get;init;}
    internal bool ShowChromosome {get;init;}
    internal bool ShowPloidy {get;init;}
    internal bool ShowPhenotype {get;init;}
    internal bool ShowViability {get;init;}
    internal bool ShowFertility {get;init;}
    internal bool ShowTargets {get;init;}
    internal double? ViableRate {get;init;}
    internal double? FertilityRate {get;init;}
    internal double? TargetCombinationProbability {get;init;}
    internal string ViableRateText {get;init;}="";
    internal string FertilityRateText {get;init;}="";
    internal string TargetCombinationText {get;init;}="";
    internal string UncertaintyNote {get;init;}="";
    internal IReadOnlyList<BreedingPredictionRow> OutcomeRows {get;init;}=Array.Empty<BreedingPredictionRow>();
    internal IReadOnlyList<BreedingPredictionRow> GenotypeRows {get;init;}=Array.Empty<BreedingPredictionRow>();
    internal IReadOnlyList<BreedingPredictionRow> PhenotypeRows {get;init;}=Array.Empty<BreedingPredictionRow>();
    internal IReadOnlyList<BreedingPredictionRow> ResistanceRows {get;init;}=Array.Empty<BreedingPredictionRow>();
    internal IReadOnlyList<BreedingPredictionRow> PloidyRows {get;init;}=Array.Empty<BreedingPredictionRow>();
    internal IReadOnlyList<BreedingPredictionRow> ChromosomeRows {get;init;}=Array.Empty<BreedingPredictionRow>();
    internal IReadOnlyList<BreedingPredictionRow> LinkageRows {get;init;}=Array.Empty<BreedingPredictionRow>();
    internal IReadOnlyList<BreedingPredictionRow> TargetRows {get;init;}=Array.Empty<BreedingPredictionRow>();
    internal IReadOnlyList<PresentationRow> ParentSummary {get;init;}=Array.Empty<PresentationRow>();
    internal string DenominatorAttemptsLabel {get;init;}="";
    internal string DenominatorOffspringLabel {get;init;}="";
    internal IReadOnlyList<BreedingPredictionCandidate> Candidates {get;init;}=Array.Empty<BreedingPredictionCandidate>();
    internal IReadOnlyList<BreedingUsePredictionItem> UsePredictions {get;set;}=Array.Empty<BreedingUsePredictionItem>();
}

/// <summary>有限容量预测缓存；输入身份或难度/知识/存档变化由调用方纳入键。</summary>
internal sealed class BreedingPredictionCache
{
    private readonly int capacity;
    private readonly Dictionary<string,BreedingPredictionResult> entries=new(StringComparer.Ordinal);
    private readonly LinkedList<string> order=new();

    internal BreedingPredictionCache(int capacity=32)=>this.capacity=Math.Max(1,capacity);
    internal int Count=>entries.Count;

    internal bool TryGet(string key,out BreedingPredictionResult? result)
    {
        if(!entries.TryGetValue(key,out result))return false;
        var node=order.Find(key);
        if(node!=null)
        {
            order.Remove(node);
            order.AddFirst(node);
        }
        return true;
    }

    internal void Set(string key,BreedingPredictionResult result)
    {
        if(entries.ContainsKey(key))
        {
            entries[key]=result;
            var existing=order.Find(key);
            if(existing!=null){order.Remove(existing);order.AddFirst(existing);}
            return;
        }
        entries[key]=result;
        order.AddFirst(key);
        while(order.Count>capacity)
        {
            var last=order.Last;
            if(last==null)break;
            entries.Remove(last.Value);
            order.RemoveLast();
        }
    }

    internal void Clear()
    {
        entries.Clear();
        order.Clear();
    }
}

/// <summary>
/// B4 子代预测组织器：只通过 Core 正式查询精确枚举或纯模拟统计，不复制遗传算法，
/// 并按科研难度/图鉴知识过滤全部可见结果。
/// </summary>
internal sealed class BreedingPredictionEngine
{
    private readonly IGeneticsQuery query;
    private readonly GeneticsCatalog catalog;
    private readonly BreedingContentPack config;
    private readonly GeneticsBrowserText text;
    private readonly EvaluationService? evaluationService;
    private readonly Func<EvaluationRuleSet?>? ruleSetProvider;
    private readonly EvaluationAuthority evaluationAuthority;
    private readonly Func<string>? saveScopeProvider;
    private readonly int evaluationDisplayDecimals;
    private readonly Func<string,IReadOnlyList<HostCropSeason>?> seasonResolver;
    private readonly Func<string,CropNativeTiming?> timingResolver;

    internal BreedingPredictionEngine(IGeneticsQuery query,GeneticsCatalog catalog,
        BreedingContentPack config,GeneticsBrowserText text,EvaluationService? evaluationService=null,
        Func<EvaluationRuleSet?>? ruleSetProvider=null,
        EvaluationAuthority evaluationAuthority=EvaluationAuthority.LocalAuthoritative,
        Func<string>? saveScopeProvider=null,int evaluationDisplayDecimals=1,
        Func<string,IReadOnlyList<HostCropSeason>?>? seasonResolver=null,
        Func<string,CropNativeTiming?>? timingResolver=null)
    {
        this.query=query??throw new ArgumentNullException(nameof(query));
        this.catalog=catalog??throw new ArgumentNullException(nameof(catalog));
        this.config=config??throw new ArgumentNullException(nameof(config));
        this.text=text??throw new ArgumentNullException(nameof(text));
        this.evaluationService=evaluationService;
        this.ruleSetProvider=ruleSetProvider;
        this.evaluationAuthority=evaluationAuthority;
        this.saveScopeProvider=saveScopeProvider;
        this.evaluationDisplayDecimals=Math.Clamp(evaluationDisplayDecimals,0,2);
        this.seasonResolver=seasonResolver??CropSeasonSource.Resolve;
        this.timingResolver=timingResolver??CropTraitSource.Resolve;
    }

    internal static string CacheKey(BreedingPredictionInput input,GeneticsCatalog catalog,
        BreedingContentPack config,string? evaluationRuleFingerprint=null)
    {
        var schema=ResolveSchema(input.First.Record,catalog);
        string first=GenotypeSignature.Compute(input.First.Record,schema)??"invalid";
        string second=input.Second==null?"":GenotypeSignature.Compute(input.Second.Record,schema)??"invalid";
        string targets=string.Join(",",(input.TargetEffectIds??Array.Empty<string>())
            .Select(id=>id??string.Empty).Distinct(StringComparer.Ordinal).OrderBy(id=>id,StringComparer.Ordinal));
        var builder=new StringBuilder();
        void Part(string? value)
        {
            string v=value??string.Empty;
            builder.Append(v.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(v).Append('|');
        }
        Part("breeding-prediction-v1");
        Part(input.SaveGeneration.ToString(CultureInfo.InvariantCulture));
        Part(input.CodexRevision.ToString(CultureInfo.InvariantCulture));
        Part(((int)input.Difficulty).ToString(CultureInfo.InvariantCulture));
        Part(catalog.EffectiveRuleFingerprint??input.RuleFingerprint??string.Empty);
        Part(input.RuleId);
        Part(input.First.IndividualId);
        Part(input.FirstMaterialId??string.Empty);
        Part(first);
        Part(input.First.Record.Material.Ploidy.ToString(CultureInfo.InvariantCulture));
        Part(input.Second?.IndividualId??string.Empty);
        Part(input.SecondMaterialId??string.Empty);
        Part(second);
        Part(input.Second?.Record.Material.Ploidy.ToString(CultureInfo.InvariantCulture)??string.Empty);
        Part((input.SampleCount??config.PredictionDefaultSamples).ToString(CultureInfo.InvariantCulture));
        Part(config.PredictionMaxCombinations.ToString(CultureInfo.InvariantCulture));
        Part(targets);
        Part(evaluationRuleFingerprint??string.Empty);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString())));
    }

    private static GenomeSchema? ResolveSchema(GeneticRecord record,GeneticsCatalog catalog)
    {
        if(record?.Material?.Identity?.Schema==null)return null;
        return catalog.Schemas.FirstOrDefault(schema=>schema.Identity==record.Material.Identity.Schema);
    }

    private static ReproductionParent? NormalizeSecond(ReproductionParent first,ReproductionParent? second,
        ReproductionDefinition? rule)
    {
        if(rule?.Mode==ReproductionMode.SelfFertilization)return first;
        return second;
    }

    private IReadOnlyList<HostCropSeason>? ResolveSeasons(string? speciesId)
    {
        if(string.IsNullOrWhiteSpace(speciesId))return null;
        try{return seasonResolver(speciesId!);}
        catch(Exception){return null;}
    }

    private CropNativeTiming? ResolveTiming(string? speciesId)=>
        string.IsNullOrWhiteSpace(speciesId)?null:timingResolver(speciesId);

    /// <summary>
    /// 基于已可见的权威表型，将可行后代按实际季节能力与缺水保护分组为概率行；
    /// 每行均表示“可存活后代中的概率”，绝不把潜在能力描述为已确定结果。
    /// </summary>
    private IReadOnlyList<BreedingPredictionRow> BuildResistanceRows(
        IReadOnlyList<BreedingPredictionCandidate>? candidates,string? speciesId)
    {
        if(candidates==null||candidates.Count==0)return Array.Empty<BreedingPredictionRow>();
        var native=ResolveSeasons(speciesId);
        var timing=ResolveTiming(speciesId);
        if(native==null||native.Count==0)return Array.Empty<BreedingPredictionRow>();
        var policy=CropResistanceRules.OfficialPolicy;
        var nativeMask=HostCropEnvironmentRules.NativeMask(native);
        var readings=new List<(double Probability,HostCropToleranceValues Values,
            IReadOnlyList<PhenotypeEffect> Effects,GeneticRecord Record)>(candidates.Count);
        var cache=new Dictionary<string,IReadOnlyList<PhenotypeEffect>>(StringComparer.Ordinal);
        foreach(var candidate in candidates)
        {
            if(candidate?.Record==null||!double.IsFinite(candidate.Probability)||candidate.Probability<=0)continue;
            if(!cache.TryGetValue(candidate.Signature,out var effects))
            {
                try{effects=query.EvaluatePhenotype(candidate.Record);}
                catch(Exception){effects=Array.Empty<PhenotypeEffect>();}
                cache[candidate.Signature]=effects;
            }
            readings.Add((candidate.Probability,CropResistanceRules.ReadValues(effects),effects,candidate.Record));
        }
        if(readings.Count==0)return Array.Empty<BreedingPredictionRow>();
        var rows=new List<BreedingPredictionRow>();
        foreach(var season in new[]{
                    HostCropSeason.Spring,HostCropSeason.Summer,HostCropSeason.Fall,HostCropSeason.Winter})
        {
            var target=HostCropEnvironmentRules.MaskFor(season);
            if((nativeMask&target)!=HostCropSeasonMask.None)continue;
            double grow=readings.Where(item=>HostCropEnvironmentRules.AllowsSeason(policy,native,season,
                item.Values,forPlanting:false,ignoreSeasons:false)).Sum(item=>item.Probability);
            double plant=readings.Where(item=>HostCropEnvironmentRules.AllowsSeason(policy,native,season,
                item.Values,forPlanting:true,ignoreSeasons:false)).Sum(item=>item.Probability);
            if(grow>0)
                rows.Add(new($"resistance-grow-{season}",text.Format("breeding.resistance.grow",SeasonName(season)),
                    grow,-1,"offspring"));
            if(plant>0)
                rows.Add(new($"resistance-plant-{season}",text.Format("breeding.resistance.plant",SeasonName(season)),
                    plant,-1,"offspring"));
        }
        foreach(int days in policy.DroughtProtectionRules.Select(rule=>rule.ProtectedDays).Distinct().OrderBy(value=>value))
        {
            double probability=readings.Where(item=>
                HostCropEnvironmentRules.DroughtProtectionDays(policy,item.Values)>=days)
                .Sum(item=>item.Probability);
            if(probability<=0)continue;
            string label=days==1
                ?text.Text("breeding.resistance.drought.one")
                :text.Format("breeding.resistance.drought.many",days.ToString(CultureInfo.InvariantCulture));
            rows.Add(new($"resistance-drought-{days}",label,probability,-1,"offspring"));
        }
        if(timing!=null&&!timing.HasNativeRegrowth)
        {
            double expressed=readings.Where(item=>CropTraitRules.ContinuousHarvestActive(item.Effects))
                .Sum(item=>item.Probability);
            double carrierNotExpressed=readings.Where(item=>!CropTraitRules.ContinuousHarvestActive(item.Effects)&&
                    item.Record.Material.Genes.TryGetValue(BaseOfficialContent.ContinuousHarvestLocusId,
                        out var alleles)&&alleles.Contains(BaseOfficialContent.ContinuousHarvestAlleleId))
                .Sum(item=>item.Probability);
            if(expressed>0)
                rows.Add(new("continuous-harvest-expressed",
                    text.Text("breeding.continuous.expressed"),expressed,-1,"offspring"));
            if(carrierNotExpressed>0)
                rows.Add(new("continuous-harvest-carrier",
                    text.Text("breeding.continuous.carrier"),carrierNotExpressed,-1,"offspring"));
        }
        double birdNone=readings.Where(item=>CropTraitRules.BirdResistanceValue(item.Effects)<=0d)
            .Sum(item=>item.Probability);
        double birdPartial=readings.Where(item=>CropTraitRules.BirdResistanceValue(item.Effects) is >0d and <1d)
            .Sum(item=>item.Probability);
        double birdFull=readings.Where(item=>CropTraitRules.BirdResistanceValue(item.Effects)>=1d)
            .Sum(item=>item.Probability);
        if(birdNone>0)rows.Add(new("bird-resistance-none",text.Text("material.bird.none"),birdNone,-1,"offspring"));
        if(birdPartial>0)rows.Add(new("bird-resistance-partial",
            text.Format("material.bird.partial","60%","60%"),birdPartial,-1,"offspring"));
        if(birdFull>0)rows.Add(new("bird-resistance-immune",text.Text("material.bird.immune"),birdFull,-1,"offspring"));
        return rows.AsReadOnly();
    }

    private string SeasonName(HostCropSeason season)=>text.Text(season switch
    {
        HostCropSeason.Spring=>"season.spring",
        HostCropSeason.Summer=>"season.summer",
        HostCropSeason.Fall=>"season.fall",
        _=>"season.winter"
    });

    private IReadOnlyList<PresentationRow> BuildParentSummary(ReproductionParent first,ReproductionParent? second,
        ResearchDifficulty difficulty)
    {
        var rows=new List<PresentationRow>();
        void Add(string prefix,ReproductionParent parent)
        {
            try
            {
                foreach(var row in CodexPresentation.BuildPhenotypePresentation(parent.Record,query,difficulty,text).Rows)
                    rows.Add(new PresentationRow(prefix+": "+row.Label,row.Value));
                var effects=query.EvaluatePhenotype(parent.Record);
                var seasons=ResolveSeasons(parent.Record.Material?.Identity.SpeciesId);
                foreach(var row in CropResistancePresentation.BuildParentSummaryRows(parent.Record,effects,
                    difficulty,text,seasons))
                    rows.Add(new PresentationRow(prefix+": "+row.Label,row.Value));
                foreach(var row in CropTraitPresentation.BuildParentSummaryRows(parent.Record,effects,
                    difficulty,text,ResolveTiming(parent.Record.Material?.Identity.SpeciesId)))
                    rows.Add(new PresentationRow(prefix+": "+row.Label,row.Value));
            }
            catch(Exception)
            {
            }
        }
        Add(text.Text("breeding.parent.first"),first);
        if(second!=null)Add(text.Text("breeding.parent.second"),second);
        return rows.AsReadOnly();
    }

    internal BreedingPredictionResult Analyze(BreedingPredictionInput input)
    {
        var job=CreateJob(input,out var immediate);
        if(immediate!=null)return immediate;
        job!.Advance(int.MaxValue,input.CancellationToken);
        return job.Result!;
    }

    /// <summary>
    /// 只准备分析：可立即完成的精确/受限结果直接返回；需要蒙特卡洛时返回可分批推进的任务。
    /// </summary>
    internal BreedingMonteCarloJob? CreateJob(BreedingPredictionInput input,
        out BreedingPredictionResult? immediateResult)
    {
        ArgumentNullException.ThrowIfNull(input);
        immediateResult=null;
        ReproductionDefinition? rule=null;
        if(!string.IsNullOrWhiteSpace(input.RuleId))
            rule=catalog.ReproductionRules.FirstOrDefault(item=>item.Id==input.RuleId);
        var second=NormalizeSecond(input.First,input.Second,rule);
        ReproductionCompatibility compatibility;
        try{compatibility=query.CheckReproduction(input.RuleId,input.First,second);}
        catch(Exception)
        {
            immediateResult=Restricted(input,new ReproductionCompatibility(input.RuleId,false,null,null,false,false,
                Array.Empty<ReproductionError>(),ReproductionStatus.Rejected),"invalid_parents",
                "breeding.prediction.reason.invalid_parents",false);
            return null;
        }
        var summary=BuildParentSummary(input.First,second,input.Difficulty);
        if(!compatibility.Compatible)
        {
            string code=compatibility.BlockingStatus==ReproductionStatus.ParentInfertile
                ?"parent_infertile":"incompatible";
            immediateResult=Restricted(input,compatibility,code,"breeding.prediction.reason."+code,false,summary);
            return null;
        }
        var policy=BreedingPredictionPolicy.Evaluate(input.Difficulty);
        if(!policy.ExactAllowed)
        {
            immediateResult=Restricted(input,compatibility,policy.RestrictedReasonCode??"difficulty_restricted",
                policy.RestrictedReasonKey??"breeding.prediction.reason.difficulty_restricted",false,summary);
            return null;
        }
        int maxCombinations=Math.Clamp(config.PredictionMaxCombinations,1,100_000);
        ReproductionPrediction prediction;
        try
        {
            prediction=query.PredictReproduction(input.RuleId,input.First,second,null,maxCombinations);
        }
        catch(Exception)
        {
            immediateResult=Restricted(input,compatibility,"prediction_failed",
                "breeding.prediction.reason.prediction_failed",false,summary);
            return null;
        }
        if(prediction.Capability==ReproductionPredictionCapability.Exact)
        {
            if(!ValidExactDistribution(prediction,out long totalCombinations))
                immediateResult=Restricted(input,compatibility,"invalid_prediction",
                    "breeding.prediction.reason.invalid_prediction",false,summary);
            else
                immediateResult=AnalyzeExact(input,prediction,compatibility,policy,maxCombinations,
                    totalCombinations,summary);
            return null;
        }
        string limitation=prediction.Limitation??"core.prediction.unsupported";
        if(IsCustomKernel(input,input.First))
        {
            immediateResult=Restricted(input,compatibility,"core.prediction.custom_kernel",
                "breeding.prediction.reason.custom_kernel",true,summary,prediction.TotalCombinations,maxCombinations);
            return null;
        }
        if(limitation is "core.prediction.incompatible_parents" or "core.prediction.parent_infertile")
        {
            immediateResult=Restricted(input,compatibility,limitation,"breeding.prediction.reason.incompatible",
                false,summary);
            return null;
        }
        return new BreedingMonteCarloJob(this,input,prediction,compatibility,second,policy,
            maxCombinations,summary);
    }

    private bool IsCustomKernel(BreedingPredictionInput input,ReproductionParent first)
    {
        var species=first.Record.Material.Identity.SpeciesId;
        return catalog.SpeciesKernels.Any(kernel=>kernel.SpeciesId==species);
    }

    private static bool ValidExactDistribution(ReproductionPrediction prediction,out long total)
    {
        total=prediction.TotalCombinations;
        if(prediction.Outcomes==null||prediction.Outcomes.Count==0||total<=0||
            prediction.MaxCombinations<=0||total>prediction.MaxCombinations)return false;
        double sum=0;
        foreach(var outcome in prediction.Outcomes)
        {
            if(outcome==null||!double.IsFinite(outcome.Probability)||outcome.Probability<=0)return false;
            sum+=outcome.Probability;
        }
        return Math.Abs(sum-1d)<=1e-4;
    }

    private BreedingPredictionResult Restricted(BreedingPredictionInput input,ReproductionCompatibility compatibility,
        string code,string textKey,bool limitRelated,IReadOnlyList<PresentationRow>? parentSummary=null,
        long total=0,int max=0)
    {
        return new BreedingPredictionResult
        {
            Mode=BreedingPredictionMode.Restricted,
            IsComplete=false,
            StrategyLabel=text.Text("breeding.prediction.strategy.restricted"),
            ReasonCode=code,
            ReasonText=text.SafeText(textKey,
                text.SafeText("breeding.prediction.reason.prediction_failed",
                    "Prediction is restricted by current visibility rules.")),
            Compatible=compatibility.Compatible,
            BlockingStatus=compatibility.BlockingStatus?.ToString(),
            CompatibilityStatus=CompatibilityText(compatibility),
            TotalCombinations=total,
            MaxCombinations=max,
            RequestedSamples=input.SampleCount??config.PredictionDefaultSamples,
            ParentSummary=parentSummary??Array.Empty<PresentationRow>(),
            DenominatorAttemptsLabel=text.Text("breeding.denominator.attempts"),
            DenominatorOffspringLabel=text.Text("breeding.denominator.offspring")
        };
    }

    private string CompatibilityText(ReproductionCompatibility compatibility)
    {
        if(compatibility.Compatible)return text.Text("breeding.compatible.yes");
        if(compatibility.BlockingStatus==ReproductionStatus.ParentInfertile)
            return text.Text("breeding.compatible.infertile");
        if(compatibility.Errors.Contains(ReproductionError.UnknownRule))
            return text.Text("breeding.compatible.unknown_rule");
        if(compatibility.Errors.Contains(ReproductionError.WrongSpecies))
            return text.Text("breeding.compatible.wrong_species");
        if(compatibility.Errors.Contains(ReproductionError.IncompatibleSpecies)||
            compatibility.Errors.Contains(ReproductionError.IncompatibleSchema))
            return text.Text("breeding.compatible.incompatible");
        if(compatibility.Errors.Contains(ReproductionError.WrongIndividualRelation))
            return text.Text("breeding.compatible.wrong_relation");
        if(compatibility.Errors.Contains(ReproductionError.ParentNotViable))
            return text.Text("breeding.compatible.not_viable");
        return text.Text("breeding.compatible.incompatible");
    }

    private BreedingPredictionResult AnalyzeExact(BreedingPredictionInput input,ReproductionPrediction prediction,
        ReproductionCompatibility compatibility,BreedingPredictionPolicy policy,int maxCombinations,
        long totalCombinations,IReadOnlyList<PresentationRow> parentSummary)
    {
        var schema=ResolveSchema(input.First.Record,catalog);
        var targets=NormalizeTargets(input.TargetEffectIds);
        var outcomeCounts=new Dictionary<string,(string Label,double Probability)>(StringComparer.Ordinal);
        var genotypeMass=new Dictionary<string,(string Label,double Probability,GeneticRecord Record)>(StringComparer.Ordinal);
        var phenotypeMass=new Dictionary<string,(string Label,double Probability)>(StringComparer.Ordinal);
        var ploidyMass=new Dictionary<int,double>();
        var chromosomeMass=new Dictionary<string,double>(StringComparer.Ordinal);
        var linkageMass=new Dictionary<string,double>(StringComparer.Ordinal);
        var targetMass=new Dictionary<string,double>(StringComparer.Ordinal);
        var phenotypeCache=new Dictionary<string,IReadOnlyList<PhenotypeEffect>>(StringComparer.Ordinal);
        double viableMass=0,fertileMass=0,targetSatisfiedMass=0;
        foreach(var outcome in prediction.Outcomes)
        {
            if(input.CancellationToken.IsCancellationRequested)
                return Restricted(input,compatibility,"cancelled","breeding.prediction.reason.cancelled",false,parentSummary);
            double probability=outcome.Probability;
            bool formed=outcome.Status==ReproductionStatus.Formed&&outcome.Offspring!=null;
            var assessment=formed
                ?(outcome.Assessment??(outcome.Offspring!=null?query.AssessDevelopment(outcome.Offspring):null))
                :null;
            bool viable=formed&&assessment?.Viable==true;
            bool fertile=viable&&assessment?.Fertile==true;
            string outcomeKey=OutcomeKey(outcome.Status,outcome.Fusion,formed,assessment);
            if(outcomeCounts.TryGetValue(outcomeKey,out var current))
                outcomeCounts[outcomeKey]=current with {Probability=current.Probability+probability};
            else outcomeCounts[outcomeKey]=(OutcomeLabel(outcomeKey),probability);
            if(!viable||outcome.Offspring==null)continue;
            viableMass+=probability;
            if(fertile)fertileMass+=probability;
            var record=outcome.Offspring;
            var offspringSchema=ResolveSchema(record,catalog)??schema;
            string signature=GenotypeSignature.Compute(record,offspringSchema)??("unresolved:"+outcomeKey);
            string genotypeLabel=FormatGenotype(record);
            if(genotypeMass.TryGetValue(signature,out var existingGenotype))
                genotypeMass[signature]=existingGenotype with {Probability=existingGenotype.Probability+probability};
            else genotypeMass[signature]=(genotypeLabel,probability,record);
            if(ploidyMass.TryGetValue(record.Material.Ploidy,out double existingPloidy))
                ploidyMass[record.Material.Ploidy]=existingPloidy+probability;
            else ploidyMass[record.Material.Ploidy]=probability;
            string chromosomeKey=ChromosomeKey(record,offspringSchema);
            if(chromosomeMass.TryGetValue(chromosomeKey,out double existingChromosome))
                chromosomeMass[chromosomeKey]=existingChromosome+probability;
            else chromosomeMass[chromosomeKey]=probability;
            string linkageKey=LinkageKey(record,offspringSchema);
            if(linkageMass.TryGetValue(linkageKey,out double existingLinkage))
                linkageMass[linkageKey]=existingLinkage+probability;
            else linkageMass[linkageKey]=probability;
            var phenotype=PhenotypeFor(record,signature,phenotypeCache);
            foreach(var effect in phenotype.Where(effect=>!string.IsNullOrWhiteSpace(effect.EffectId)&&!effect.Blocked&&
                (effect.NumericValue.HasValue||effect.DiscreteValues.Count>0)))
            {
                string key=effect.EffectId;
                string label=text.EffectName(key);
                if(phenotypeMass.TryGetValue(key,out var existingPhenotype))
                    phenotypeMass[key]=existingPhenotype with {Probability=existingPhenotype.Probability+probability};
                else phenotypeMass[key]=(label,probability);
            }
            if(targets.Count>0&&TraitPresent(phenotype,targets))
            {
                targetSatisfiedMass+=probability;
                string key=string.Join(",",targets);
                targetMass[key]=targetMass.GetValueOrDefault(key)+probability;
            }
        }
        var outcomeRows=outcomeCounts.Select(pair=>new BreedingPredictionRow(pair.Key,pair.Value.Label,
            pair.Value.Probability,-1,"attempts")).OrderByDescending(row=>row.Probability)
            .ThenBy(row=>row.Key,StringComparer.Ordinal).ToArray();
        var genotypeRows=viableMass<=0?Array.Empty<BreedingPredictionRow>():
            genotypeMass.Select(pair=>new BreedingPredictionRow(pair.Key,pair.Value.Label,
                pair.Value.Probability/viableMass,-1,"offspring")).OrderByDescending(row=>row.Probability)
                .ThenBy(row=>row.Label,StringComparer.Ordinal).ToArray();
        var phenotypeRows=viableMass<=0?Array.Empty<BreedingPredictionRow>():
            phenotypeMass.Select(pair=>new BreedingPredictionRow(pair.Key,pair.Value.Label,
                pair.Value.Probability/viableMass,-1,"offspring")).OrderByDescending(row=>row.Probability)
                .ThenBy(row=>row.Key,StringComparer.Ordinal).ToArray();
        var ploidyRows=viableMass<=0?Array.Empty<BreedingPredictionRow>():
            ploidyMass.Select(pair=>new BreedingPredictionRow(pair.Key.ToString(CultureInfo.InvariantCulture),
                text.PloidyText(pair.Key),pair.Value/viableMass,-1,"offspring"))
                .OrderByDescending(row=>row.Probability).ThenBy(row=>row.Key,StringComparer.Ordinal).ToArray();
        var chromosomeRows=viableMass<=0?Array.Empty<BreedingPredictionRow>():
            chromosomeMass.Select(pair=>new BreedingPredictionRow(pair.Key,pair.Key,
                pair.Value/viableMass,-1,"offspring")).OrderByDescending(row=>row.Probability)
                .ThenBy(row=>row.Key,StringComparer.Ordinal).ToArray();
        var linkageRows=viableMass<=0?Array.Empty<BreedingPredictionRow>():
            linkageMass.Select(pair=>new BreedingPredictionRow(pair.Key,pair.Key,
                pair.Value/viableMass,-1,"offspring")).OrderByDescending(row=>row.Probability)
                .ThenBy(row=>row.Key,StringComparer.Ordinal).ToArray();
        BreedingPredictionRow[] targetRows=Array.Empty<BreedingPredictionRow>();
        double? targetProbability=null;
        string targetText="";
        if(targets.Count>0)
        {
            double probability=viableMass<=0?0:targetSatisfiedMass/viableMass;
            targetProbability=probability;
            targetText=text.Format("breeding.prediction.target.result",
                targets.Count,FormatPercent(probability),text.Text("breeding.denominator.offspring"));
            targetRows=new[]
            {
                new BreedingPredictionRow(string.Join(",",targets),
                    string.Join(" + ",targets.Select(id=>text.EffectName(id))),probability,-1,"offspring")
            };
        }
        string viableText=FormatPercent(viableMass);
        string? fertilityText=viableMass>0?FormatPercent(fertileMass/viableMass):null;
        var candidates=viableMass<=0
            ?Array.Empty<BreedingPredictionCandidate>()
            :genotypeMass.Select(pair=>new BreedingPredictionCandidate(pair.Value.Record,
                pair.Value.Probability/viableMass,pair.Key)).ToArray();
        var resistanceRows=BuildResistanceRows(candidates,input.First.Record.Material?.Identity.SpeciesId);
        var raw=new BreedingPredictionResult
        {
            Mode=BreedingPredictionMode.Exact,
            IsComplete=true,
            StrategyLabel=text.Text("breeding.prediction.strategy.exact"),
            ReasonCode="core.prediction.exact",
            ReasonText=text.Format("breeding.prediction.reason.exact",maxCombinations.ToString(
                CultureInfo.InvariantCulture)),
            Compatible=true,
            CompatibilityStatus=CompatibilityText(compatibility),
            RequestedSamples=0,
            ValidSamples=0,
            TotalCombinations=totalCombinations,
            MaxCombinations=maxCombinations,
            ShowGenotype=true,
            ShowAlleles=true,
            ShowChromosome=true,
            ShowPloidy=true,
            ShowPhenotype=true,
            ShowViability=true,
            ShowFertility=true,
            ShowTargets=targets.Count>0,
            ViableRate=viableMass,
            FertilityRate=viableMass>0?fertileMass/viableMass:null,
            TargetCombinationProbability=targetProbability,
            ViableRateText=viableText,
            FertilityRateText=fertilityText??text.Text("breeding.prediction.not_available"),
            TargetCombinationText=targetText,
            OutcomeRows=outcomeRows,
            GenotypeRows=genotypeRows,
            PhenotypeRows=phenotypeRows,
            ResistanceRows=resistanceRows,
            PloidyRows=ploidyRows,
            ChromosomeRows=chromosomeRows,
            LinkageRows=linkageRows,
            TargetRows=targetRows,
            ParentSummary=parentSummary,
            DenominatorAttemptsLabel=text.Text("breeding.denominator.attempts"),
            DenominatorOffspringLabel=text.Text("breeding.denominator.offspring"),
            Candidates=candidates
        };
        var applied=BreedingPredictionPresentation.Apply(raw,policy);
        AttachUsePredictions(applied,input);
        return applied;
    }

    private void AttachUsePredictions(BreedingPredictionResult result,BreedingPredictionInput input)
    {
        if(evaluationService==null||ruleSetProvider==null||result==null)return;
        if(result.Mode is not (BreedingPredictionMode.Exact or BreedingPredictionMode.Approximate))return;
        if(result.Candidates.Count==0)return;
        EvaluationRuleSet? rules;
        try{rules=ruleSetProvider();}
        catch(Exception){rules=null;}
        if(rules==null||!rules.IsTrusted)return;
        string? speciesId=input.First?.Record?.Material?.Identity?.SpeciesId;
        if(string.IsNullOrWhiteSpace(speciesId))return;
        string scope="default";
        try
        {
            var provided=saveScopeProvider?.Invoke();
            if(!string.IsNullOrWhiteSpace(provided))scope=provided!;
        }
        catch(Exception)
        {
        }
        try
        {
            result.UsePredictions=BreedingUseEvaluation.Build(evaluationService,rules,query,
                result.Candidates,speciesId,null,null,evaluationAuthority,scope,
                evaluationDisplayDecimals,input.Difficulty,text,
                result.Mode==BreedingPredictionMode.Approximate,catalog:catalog);
        }
        catch(Exception)
        {
            result.UsePredictions=Array.Empty<BreedingUsePredictionItem>();
        }
    }

    private static IReadOnlyList<string> NormalizeTargets(IReadOnlyList<string>? targets)=>
        (targets??Array.Empty<string>()).Where(id=>!string.IsNullOrWhiteSpace(id))
        .Distinct(StringComparer.Ordinal).OrderBy(id=>id,StringComparer.Ordinal).ToArray();

    private static string FormatPercent(double probability)=>
        (Math.Clamp(probability,0,1)*100).ToString("0.##",CultureInfo.InvariantCulture)+"%";

    internal sealed class BreedingMonteCarloJob
    {
        private readonly BreedingPredictionEngine engine;
        private readonly BreedingPredictionInput input;
        private readonly ReproductionPrediction prediction;
        private readonly ReproductionCompatibility compatibility;
        private readonly ReproductionParent? second;
        private readonly BreedingPredictionPolicy policy;
        private readonly int maxCombinations;
        private readonly IReadOnlyList<PresentationRow> parentSummary;
        private readonly IReadOnlyList<string> targets;
        private readonly GenomeSchema? schema;
        private readonly int samples;
        private readonly Random random;
        private readonly Dictionary<string,long> outcomeCounts=new(StringComparer.Ordinal);
        private readonly Dictionary<string,(string Label,long Count)> genotypeCounts=new(StringComparer.Ordinal);
        private readonly Dictionary<string,GeneticRecord> genotypeRecords=new(StringComparer.Ordinal);
        private readonly Dictionary<string,(string Label,long Count)> phenotypeCounts=new(StringComparer.Ordinal);
        private readonly Dictionary<int,long> ploidyCounts=new();
        private readonly Dictionary<string,long> chromosomeCounts=new(StringComparer.Ordinal);
        private readonly Dictionary<string,long> linkageCounts=new(StringComparer.Ordinal);
        private readonly Dictionary<string,IReadOnlyList<PhenotypeEffect>> phenotypeCache=new(StringComparer.Ordinal);
        private long viable;
        private long fertile;
        private long targetSatisfied;
        private int processed;
        private bool completed;

        internal int RequestedSamples=>samples;
        internal int ProcessedSamples=>processed;
        internal bool IsCompleted=>completed;
        internal bool IsFailed {get;private set;}
        internal bool IsCancelled {get;private set;}
        internal BreedingPredictionResult? Result {get;private set;}

        internal BreedingMonteCarloJob(BreedingPredictionEngine engine,BreedingPredictionInput input,
            ReproductionPrediction prediction,ReproductionCompatibility compatibility,ReproductionParent? second,
            BreedingPredictionPolicy policy,int maxCombinations,IReadOnlyList<PresentationRow> parentSummary)
        {
            this.engine=engine;
            this.input=input;
            this.prediction=prediction;
            this.compatibility=compatibility;
            this.second=second;
            this.policy=policy;
            this.maxCombinations=maxCombinations;
            this.parentSummary=parentSummary;
            targets=NormalizeTargets(input.TargetEffectIds);
            schema=ResolveSchema(input.First.Record,engine.catalog);
            samples=Math.Clamp(input.SampleCount??engine.config.PredictionDefaultSamples,1,
                engine.config.PredictionHighPrecisionSamples);
            random=input.Random??new Random(RandomNumberGenerator.GetInt32(int.MaxValue));
        }

        internal void Advance(int maxSamples,CancellationToken cancellationToken)
        {
            if(completed)return;
            if(cancellationToken.IsCancellationRequested){CompleteCancelled();return;}
            int limit=Math.Max(1,maxSamples);
            int target=(int)Math.Min(samples,(long)processed+limit);
            try
            {
                while(processed<target)
                {
                    if(cancellationToken.IsCancellationRequested){CompleteCancelled();return;}
                    SampleOne();
                    processed++;
                }
                if(processed>=samples)CompleteSuccess();
            }
            catch(Exception)
            {
                IsFailed=true;
                completed=true;
                Result=engine.Restricted(input,compatibility,"simulation_failed",
                    "breeding.prediction.reason.simulation_failed",true,parentSummary,
                    prediction.TotalCombinations,maxCombinations);
            }
        }

        internal void Cancel()=>Advance(1,new CancellationToken(true));

        private void CompleteCancelled()
        {
            IsCancelled=true;
            completed=true;
            Result=engine.Restricted(input,compatibility,"cancelled","breeding.prediction.reason.cancelled",
                true,parentSummary,prediction.TotalCombinations,maxCombinations);
        }

        private void SampleOne()
        {
            var outcome=engine.query.SimulateReproduction(input.RuleId,input.First,second,random);
            bool formed=outcome.Status==ReproductionStatus.Formed&&outcome.Offspring!=null;
            var assessment=formed
                ?(outcome.Assessment??(outcome.Offspring!=null?engine.query.AssessDevelopment(outcome.Offspring):null))
                :null;
            bool isViable=formed&&assessment?.Viable==true;
            bool isFertile=isViable&&assessment?.Fertile==true;
            string outcomeKey=OutcomeKey(outcome.Status,outcome.Fusion,formed,assessment);
            outcomeCounts[outcomeKey]=outcomeCounts.GetValueOrDefault(outcomeKey)+1;
            if(!isViable||outcome.Offspring==null)return;
            viable++;
            if(isFertile)fertile++;
            var record=outcome.Offspring;
            var offspringSchema=ResolveSchema(record,engine.catalog)??schema;
            string signature=GenotypeSignature.Compute(record,offspringSchema)??("unresolved:"+outcomeKey);
            string genotypeLabel=engine.FormatGenotype(record);
            if(genotypeCounts.TryGetValue(signature,out var existingGenotype))
                genotypeCounts[signature]=existingGenotype with {Count=existingGenotype.Count+1};
            else
            {
                genotypeCounts[signature]=(genotypeLabel,1);
                genotypeRecords[signature]=record;
            }
            ploidyCounts[record.Material.Ploidy]=ploidyCounts.GetValueOrDefault(record.Material.Ploidy)+1;
            string chromosomeKey=ChromosomeKey(record,offspringSchema);
            chromosomeCounts[chromosomeKey]=chromosomeCounts.GetValueOrDefault(chromosomeKey)+1;
            string linkageKey=LinkageKey(record,offspringSchema);
            linkageCounts[linkageKey]=linkageCounts.GetValueOrDefault(linkageKey)+1;
            var phenotype=engine.PhenotypeFor(record,signature,phenotypeCache);
            foreach(var effect in phenotype.Where(effect=>!string.IsNullOrWhiteSpace(effect.EffectId)&&
                !effect.Blocked&&(effect.NumericValue.HasValue||effect.DiscreteValues.Count>0)))
            {
                string key=effect.EffectId;
                string label=engine.text.EffectName(key);
                if(phenotypeCounts.TryGetValue(key,out var existingPhenotype))
                    phenotypeCounts[key]=existingPhenotype with {Count=existingPhenotype.Count+1};
                else phenotypeCounts[key]=(label,1);
            }
            if(targets.Count>0&&TraitPresent(phenotype,targets))targetSatisfied++;
        }

        private void CompleteSuccess()
        {
            completed=true;
            long attemptCount=samples;
            var outcomeRows=outcomeCounts.Select(pair=>new BreedingPredictionRow(pair.Key,
                engine.OutcomeLabel(pair.Key),pair.Value/(double)attemptCount,pair.Value,"attempts"))
                .OrderByDescending(row=>row.Probability).ThenBy(row=>row.Key,StringComparer.Ordinal).ToArray();
            var genotypeRows=viable<=0?Array.Empty<BreedingPredictionRow>():
                genotypeCounts.Select(pair=>new BreedingPredictionRow(pair.Key,pair.Value.Label,
                    pair.Value.Count/(double)viable,pair.Value.Count,"offspring"))
                    .OrderByDescending(row=>row.Probability).ThenBy(row=>row.Label,StringComparer.Ordinal).ToArray();
            var phenotypeRows=viable<=0?Array.Empty<BreedingPredictionRow>():
                phenotypeCounts.Select(pair=>new BreedingPredictionRow(pair.Key,pair.Value.Label,
                    pair.Value.Count/(double)viable,pair.Value.Count,"offspring"))
                    .OrderByDescending(row=>row.Probability).ThenBy(row=>row.Key,StringComparer.Ordinal).ToArray();
            var ploidyRows=viable<=0?Array.Empty<BreedingPredictionRow>():
                ploidyCounts.Select(pair=>new BreedingPredictionRow(pair.Key.ToString(CultureInfo.InvariantCulture),
                    engine.text.PloidyText(pair.Key),pair.Value/(double)viable,pair.Value,"offspring"))
                    .OrderByDescending(row=>row.Probability).ThenBy(row=>row.Key,StringComparer.Ordinal).ToArray();
            var chromosomeRows=viable<=0?Array.Empty<BreedingPredictionRow>():
                chromosomeCounts.Select(pair=>new BreedingPredictionRow(pair.Key,pair.Key,
                    pair.Value/(double)viable,pair.Value,"offspring")).OrderByDescending(row=>row.Probability)
                    .ThenBy(row=>row.Key,StringComparer.Ordinal).ToArray();
            var linkageRows=viable<=0?Array.Empty<BreedingPredictionRow>():
                linkageCounts.Select(pair=>new BreedingPredictionRow(pair.Key,pair.Key,
                    pair.Value/(double)viable,pair.Value,"offspring")).OrderByDescending(row=>row.Probability)
                    .ThenBy(row=>row.Key,StringComparer.Ordinal).ToArray();
            double? targetProbability=null;
            string targetText="";
            BreedingPredictionRow[] targetRows=Array.Empty<BreedingPredictionRow>();
            if(targets.Count>0)
            {
                double probability=viable<=0?0:targetSatisfied/(double)viable;
                targetProbability=probability;
                targetText=engine.text.Format("breeding.prediction.target.result",targets.Count,
                    FormatPercent(probability),engine.text.Text("breeding.denominator.offspring"));
                targetRows=new[]{new BreedingPredictionRow(string.Join(",",targets),
                    string.Join(" + ",targets.Select(id=>engine.text.EffectName(id))),probability,
                    targetSatisfied,"offspring")};
            }
            string limitation=prediction.Limitation??"core.prediction.unsupported";
            string reasonKey=limitation switch
            {
                "core.prediction.combination_limit"=>"breeding.prediction.reason.limit_exceeded",
                "core.prediction.segregation_rule"=>"breeding.prediction.reason.segregation_complex",
                "core.prediction.mutation_rules"=>"breeding.prediction.reason.mutation_rules",
                "core.prediction.random_development"=>"breeding.prediction.reason.random_development",
                _=>"breeding.prediction.reason.approximate"
            };
            var candidates=viable<=0
                ?Array.Empty<BreedingPredictionCandidate>()
                :genotypeCounts.Where(pair=>genotypeRecords.ContainsKey(pair.Key))
                    .Select(pair=>new BreedingPredictionCandidate(genotypeRecords[pair.Key],
                        pair.Value.Count/(double)viable,pair.Key)).ToArray();
            var resistanceRows=engine.BuildResistanceRows(candidates,
                input.First.Record.Material?.Identity.SpeciesId);
            var raw=new BreedingPredictionResult
            {
                Mode=BreedingPredictionMode.Approximate,
                IsComplete=true,
                StrategyLabel=engine.text.Text("breeding.prediction.strategy.approximate"),
                ReasonCode=limitation,
                ReasonText=engine.text.SafeText(reasonKey,
                    engine.text.SafeText("breeding.prediction.reason.approximate",
                        "Complex genetic rules require statistical estimation.")),
                Compatible=true,
                CompatibilityStatus=engine.CompatibilityText(compatibility),
                RequestedSamples=samples,
                ValidSamples=samples,
                TotalCombinations=prediction.TotalCombinations,
                MaxCombinations=maxCombinations,
                ShowGenotype=true,
                ShowAlleles=true,
                ShowChromosome=true,
                ShowPloidy=true,
                ShowPhenotype=true,
                ShowViability=true,
                ShowFertility=true,
                ShowTargets=targets.Count>0,
                ViableRate=viable/(double)samples,
                FertilityRate=viable>0?fertile/(double)viable:null,
                TargetCombinationProbability=targetProbability,
                ViableRateText=FormatPercent(viable/(double)samples),
                FertilityRateText=viable>0?FormatPercent(fertile/(double)viable):
                    engine.text.Text("breeding.prediction.not_available"),
                TargetCombinationText=targetText,
                UncertaintyNote=engine.text.Format("breeding.prediction.estimate.note",samples),
                OutcomeRows=outcomeRows,
                GenotypeRows=genotypeRows,
                PhenotypeRows=phenotypeRows,
                ResistanceRows=resistanceRows,
                PloidyRows=ploidyRows,
                ChromosomeRows=chromosomeRows,
                LinkageRows=linkageRows,
                TargetRows=targetRows,
                ParentSummary=parentSummary,
                DenominatorAttemptsLabel=engine.text.Text("breeding.denominator.attempts"),
                DenominatorOffspringLabel=engine.text.Text("breeding.denominator.offspring"),
                Candidates=candidates
            };
            var applied=BreedingPredictionPresentation.Apply(raw,policy);
            engine.AttachUsePredictions(applied,input);
            Result=applied;
        }
    }

    private IReadOnlyList<PhenotypeEffect> PhenotypeFor(GeneticRecord record,string signature,
        Dictionary<string,IReadOnlyList<PhenotypeEffect>> cache)
    {
        if(cache.TryGetValue(signature,out var cached))return cached;
        IReadOnlyList<PhenotypeEffect> effects;
        try{effects=query.EvaluatePhenotype(record);}
        catch(Exception){effects=Array.Empty<PhenotypeEffect>();}
        cache[signature]=effects;
        return effects;
    }

    private static bool TraitPresent(IReadOnlyList<PhenotypeEffect> phenotype,IReadOnlyList<string> targets)
    {
        foreach(var target in targets)
        {
            bool found=false;
            foreach(var effect in phenotype)
            {
                if(effect.EffectId!=target||effect.Blocked||
                    !effect.NumericValue.HasValue&&effect.DiscreteValues.Count==0)continue;
                found=true;
                break;
            }
            if(!found)return false;
        }
        return true;
    }

    private string OutcomeLabel(string key)=>text.SafeText("breeding.outcome."+key,
        text.SafeText("breeding.outcome.unknown","Unknown outcome"));

    private static string OutcomeKey(ReproductionStatus status,FusionStatus? fusion,bool formed,
        DevelopmentAssessment? assessment)
    {
        if(status!=ReproductionStatus.Formed)return status.ToString().ToLowerInvariant()+
            (fusion.HasValue?"."+fusion.Value.ToString().ToLowerInvariant():"");
        if(assessment==null)return "formed_unresolved";
        if(!assessment.Viable)return "formed_nonviable";
        return assessment.Fertile?"formed_viable_fertile":"formed_viable_sterile";
    }

    private string FormatGenotype(GeneticRecord record)
    {
        var genes=record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>text.LocusName(pair.Key)+" "+
                string.Join("/",pair.Value.OrderBy(allele=>allele,StringComparer.Ordinal)));
        return string.Join(text.Text("tooltip.list-separator"),genes);
    }

    private static string ChromosomeKey(GeneticRecord record,GenomeSchema? schema)
    {
        if(schema==null)return "unresolved";
        return string.Join(";",schema.Chromosomes.OrderBy(c=>c.Number)
            .Select(c=>c.Number+":"+record.Material.Chromosomes.GetValueOrDefault(c.Number,record.Material.Ploidy)));
    }

    private static string LinkageKey(GeneticRecord record,GenomeSchema? schema)
    {
        if(schema==null)return "unresolved";
        var parts=new List<string>();
        foreach(var chromosome in schema.Chromosomes.OrderBy(c=>c.Number))
        {
            int copies=record.Material.Chromosomes.GetValueOrDefault(chromosome.Number,record.Material.Ploidy);
            var loci=schema.Loci.Where(l=>l.Chromosome==chromosome.Number)
                .OrderBy(l=>l.Position).ThenBy(l=>l.Id,StringComparer.Ordinal).ToArray();
            var slots=Enumerable.Range(0,copies).Select(_=>new string?[loci.Length]).ToArray();
            bool any=false;
            for(int j=0;j<loci.Length;j++)
            {
                var locus=loci[j];
                if(!record.Material.Genes.TryGetValue(locus.Id,out var alleles)||
                    !CopyPositions.TryGet(record.Material,locus.Id,chromosome.Number,out var positions))continue;
                any=true;
                for(int k=0;k<positions.Count&&k<alleles.Count;k++)
                {
                    int slot=positions[k];
                    if(slot>=0&&slot<copies)slots[slot][j]=alleles[k];
                }
            }
            if(!any)continue;
            var signatures=slots.Select(slot=>string.Join(",",slot.Select(a=>a??"!")))
                .OrderBy(s=>s,StringComparer.Ordinal);
            parts.Add("C"+chromosome.Number+"["+string.Join("|",signatures)+"]");
        }
        return parts.Count==0?"none":string.Join(" ",parts);
    }
}
