using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Base;

/// <summary>种子繁育价值单条性状准则配置；复用用途评价的曲线方向与区间语义。</summary>
internal sealed class SeedPricingCriterionConfig
{
    public string? EffectId {get;set;}
    public EvaluationCurveKind? Direction {get;set;}
    public decimal? Weight {get;set;}
    public decimal? Min {get;set;}
    public decimal? Max {get;set;}
    public decimal? IdealMin {get;set;}
    public decimal? IdealMax {get;set;}
    public List<EvaluationThresholdPointConfig>? Points {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>Base 种子繁育价值内容包；最终资产按所有者字典承载并允许 Content Patcher 编辑。</summary>
internal sealed class SeedPricingContentPack
{
    public int FormatVersion {get;set;}=BaseSeedPricingContent.CurrentFormatVersion;
    public string? OwnerId {get;set;}=BaseOfficialContent.OwnerId;
    public string? Version {get;set;}="1.0.0";
    public decimal? MinimumMultiplier {get;set;}=0.85m;
    public decimal? MaximumMultiplier {get;set;}=1.30m;
    public decimal? BaselineMultiplier {get;set;}=1.0m;
    public int? BaselineScore {get;set;}=2500;
    public List<SeedPricingCriterionConfig>? Criteria {get;set;}=new();

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>已校验的不可变种子繁育价值策略；按评价分值线性映射到有界种子倍率。</summary>
internal sealed record SeedPricingPolicy(
    string OwnerId,
    string Version,
    decimal MinimumMultiplier,
    decimal MaximumMultiplier,
    decimal BaselineMultiplier,
    int BaselineScore,
    IReadOnlyList<EvaluationCriterionDefinition> Criteria)
{
    /// <summary>将 0—10000 定点评价分映射到有界倍率；劣质区间可贬值，优良区间获得合理溢价。</summary>
    internal decimal MultiplierForScore(int scoreFixed)
    {
        int score=Math.Clamp(scoreFixed,0,EvaluationMath.MaxScore);
        decimal multiplier;
        if(score<=BaselineScore)
        {
            multiplier=MinimumMultiplier+
                (BaselineMultiplier-MinimumMultiplier)*score/BaselineScore;
        }
        else
        {
            multiplier=BaselineMultiplier+
                (MaximumMultiplier-BaselineMultiplier)*(score-BaselineScore)/
                (EvaluationMath.MaxScore-BaselineScore);
        }
        return Math.Clamp(multiplier,MinimumMultiplier,MaximumMultiplier);
    }
}

/// <summary>种子繁育价值校验结果；仅当官方 Base 包有效且目录可用时发布策略。</summary>
internal sealed class SeedPricingValidationResult
{
    internal SeedPricingValidationResult(SeedPricingPolicy? policy,IReadOnlyList<string> diagnostics,
        IReadOnlySet<string> validOwners)
    {
        Policy=policy;
        Diagnostics=diagnostics;
        ValidOwners=validOwners;
    }

    internal SeedPricingPolicy? Policy {get;}
    internal IReadOnlyList<string> Diagnostics {get;}
    internal IReadOnlySet<string> ValidOwners {get;}
}

/// <summary>官方种子繁育价值默认规则、资产解析与严格校验入口。</summary>
internal static class BaseSeedPricingContent
{
    internal const int CurrentFormatVersion=1;
    internal const int MaxCriteria=32;
    internal const int MaxPacks=64;
    internal const int MaxStringLength=128;
    internal const decimal MaxWeight=1_000_000m;
    internal const decimal MaxMultiplierMagnitude=2.0m;

    internal static readonly JsonSerializerOptions SerializerOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        WriteIndented=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    private static SeedPricingCriterionConfig Criterion(string effectName,decimal weight,
        EvaluationCurveKind direction,decimal? min=null,decimal? max=null,decimal? idealMin=null,
        decimal? idealMax=null,List<EvaluationThresholdPointConfig>? points=null)=>new()
    {
        EffectId=BaseOfficialContent.OwnerId+".effect."+effectName,
        Weight=weight,
        Direction=direction,
        Min=min,
        Max=max,
        IdealMin=idealMin,
        IdealMax=idealMax,
        Points=points
    };

    private static SeedPricingCriterionConfig GrowthCriterion()=>new()
    {
        EffectId=BaseOfficialContent.GrowthSpeedEffectId,
        Weight=2.5m,
        Direction=EvaluationCurveKind.Positive,
        Min=0.9m,
        Max=1.3m
    };

    /// <summary>构造与 assets/seed_pricing.json 等价的官方种子繁育价值默认策略。</summary>
    internal static SeedPricingContentPack DefaultPack()=>new()
    {
        FormatVersion=CurrentFormatVersion,
        OwnerId=BaseOfficialContent.OwnerId,
        Version="1.0.0",
        MinimumMultiplier=0.85m,
        MaximumMultiplier=1.30m,
        BaselineMultiplier=1.0m,
        BaselineScore=2500,
        Criteria=new List<SeedPricingCriterionConfig>
        {
            GrowthCriterion(),
            Criterion("yield_bonus",3.0m,EvaluationCurveKind.Positive,-0.2m,0.6m),
            Criterion("regrowth_speed",1.0m,EvaluationCurveKind.Positive,0.9m,1.3m),
            Criterion("market_value_multiplier",1.5m,EvaluationCurveKind.Positive,0.5m,1.5m),
            Criterion("processing_bonus",1.0m,EvaluationCurveKind.Positive,-0.1m,0.5m),
            Criterion("nutrition_multiplier",0.5m,EvaluationCurveKind.Positive,0.8m,1.5m),
            Criterion("healing_multiplier",0.5m,EvaluationCurveKind.Positive,0.8m,1.5m),
            Criterion("fruit_gloss",0.5m,EvaluationCurveKind.Positive,0m,1m),
            Criterion("cold_resistance",0.5m,EvaluationCurveKind.Positive,0m,1m),
            Criterion("heat_resistance",0.5m,EvaluationCurveKind.Positive,0m,1m),
            Criterion("drought_resistance",0.5m,EvaluationCurveKind.Positive,0m,1m)
        }
    };

    /// <summary>读取官方 assets/seed_pricing.json 并包装为最终资产字典；缺失时返回默认包。</summary>
    internal static Dictionary<string,SeedPricingContentPack> LoadAsset(string modDirectory)
    {
        if(string.IsNullOrWhiteSpace(modDirectory))
            throw new ArgumentException("Mod directory required.",nameof(modDirectory));
        string path=Path.Combine(modDirectory,"assets",BaseOfficialContent.SeedPricingContentRelativePath);
        if(!File.Exists(path))
        {
            return new Dictionary<string,SeedPricingContentPack>(StringComparer.Ordinal)
            {
                [BaseOfficialContent.OwnerId]=DefaultPack()
            };
        }
        return ParseAsset(File.ReadAllText(path));
    }

    /// <summary>解析官方单包 JSON 并包装为按所有者索引字典。</summary>
    internal static Dictionary<string,SeedPricingContentPack> ParseAsset(string json)
    {
        var pack=JsonSerializer.Deserialize<SeedPricingContentPack>(json,SerializerOptions)
            ??throw new InvalidDataException("Base seed pricing content is empty.");
        if(!string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            throw new InvalidDataException(
                $"Base seed pricing content owner '{pack.OwnerId}' does not match '{BaseOfficialContent.OwnerId}'.");
        return new Dictionary<string,SeedPricingContentPack>(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=pack
        };
    }

    /// <summary>解析 Content Patcher 风格最终资产字典 JSON。</summary>
    internal static Dictionary<string,SeedPricingContentPack> ParseFinalAsset(string json)=>
        JsonSerializer.Deserialize<Dictionary<string,SeedPricingContentPack>>(json,SerializerOptions)
        ??throw new InvalidDataException("Base seed pricing final asset is empty.");

    /// <summary>序列化单包或最终资产以支持测试与诊断；不是存档写入入口。</summary>
    internal static string SerializeAsset<T>(T value)=>JsonSerializer.Serialize(value,SerializerOptions);
}

/// <summary>种子繁育价值内容严格校验；非法包或条目隔离并记录诊断，不部分发布非法策略。</summary>
internal static class SeedPricingContentValidator
{
    internal static SeedPricingValidationResult Validate(
        IReadOnlyDictionary<string,SeedPricingContentPack>? packs,
        IReadOnlyCollection<string>? knownEffectIds)
    {
        var diagnostics=new List<string>();
        var known=new HashSet<string>(
            (knownEffectIds??Array.Empty<string>()).Where(id=>!string.IsNullOrWhiteSpace(id)),
            StringComparer.Ordinal);
        var validOwners=new HashSet<string>(StringComparer.Ordinal);
        if(packs==null)
        {
            diagnostics.Add("Seed pricing content asset is unavailable.");
            return new(null,diagnostics.AsReadOnly(),validOwners);
        }
        if(known.Count==0)
        {
            diagnostics.Add("Known genetic effect catalog is unavailable; seed pricing criteria cannot be validated.");
            return new(null,diagnostics.AsReadOnly(),validOwners);
        }
        var ordered=packs.OrderBy(pair=>pair.Key??string.Empty,StringComparer.Ordinal).ToArray();
        if(ordered.Length>BaseSeedPricingContent.MaxPacks)
            diagnostics.Add($"Seed pricing content pack count {ordered.Length} exceeds maximum {BaseSeedPricingContent.MaxPacks}.");
        SeedPricingPolicy? official=null;
        int processed=0;
        foreach(var pair in ordered)
        {
            processed++;
            if(processed>BaseSeedPricingContent.MaxPacks)break;
            string key=pair.Key??string.Empty;
            string label=string.IsNullOrWhiteSpace(key)?"<null>":key;
            var pack=pair.Value;
            var local=new List<string>();
            void Add(string message)=>local.Add(message);
            if(pack==null)
            {
                diagnostics.Add($"Content pack '{label}': Pack entry is null.");
                continue;
            }
            if(!string.Equals(key,pack.OwnerId,StringComparison.Ordinal))
                Add($"Dictionary key '{key}' does not match OwnerId '{pack.OwnerId}'.");
            if(pack.FormatVersion!=BaseSeedPricingContent.CurrentFormatVersion)
                Add($"Unsupported FormatVersion {pack.FormatVersion}; expected {BaseSeedPricingContent.CurrentFormatVersion}.");
            if(!IsValidText(pack.OwnerId))
                Add("OwnerId is empty or invalid.");
            if(!IsValidText(pack.Version))
                Add("Version is empty or invalid.");
            if(HasUnknownFields(pack.Additional,out var packUnknown))
                Add("Unknown fields: "+packUnknown);
            bool officialPack=string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal);
            if(local.Count>0||!officialPack)
            {
                foreach(var message in local)
                    diagnostics.Add($"Content pack '{label}': {message}");
                if(local.Count==0)validOwners.Add(pack.OwnerId!);
                continue;
            }
            var policy=ValidatePack(pack,label,known,diagnostics);
            if(policy!=null)
            {
                official=policy;
                validOwners.Add(pack.OwnerId!);
            }
        }
        if(!validOwners.Contains(BaseOfficialContent.OwnerId))
            diagnostics.Add($"Official Base seed pricing content pack '{BaseOfficialContent.OwnerId}' is missing or invalid.");
        diagnostics.Sort(StringComparer.Ordinal);
        return new(official,diagnostics.AsReadOnly(),validOwners);
    }

    private static SeedPricingPolicy? ValidatePack(SeedPricingContentPack pack,string label,
        HashSet<string> known,List<string> diagnostics)
    {
        var local=new List<string>();
        void Add(string message)=>local.Add(message);
        decimal min=pack.MinimumMultiplier??0m,max=pack.MaximumMultiplier??0m,baseline=pack.BaselineMultiplier??0m;
        int baselineScore=pack.BaselineScore??0;
        if(pack.MinimumMultiplier==null||pack.MaximumMultiplier==null||pack.BaselineMultiplier==null)
            Add("MinimumMultiplier, MaximumMultiplier and BaselineMultiplier are required.");
        else if(min<=0m||min>BaseSeedPricingContent.MaxMultiplierMagnitude||
            max<=0m||max>BaseSeedPricingContent.MaxMultiplierMagnitude||
            baseline<=0m||baseline>BaseSeedPricingContent.MaxMultiplierMagnitude||
            min>baseline||baseline>max)
            Add("Seed pricing multipliers must satisfy 0 < Minimum <= Baseline <= Maximum <= 2.");
        if(pack.BaselineScore==null||baselineScore<=0||baselineScore>=EvaluationMath.MaxScore)
            Add("BaselineScore must be between 1 and 9999.");
        if(pack.Criteria==null||pack.Criteria.Count==0||pack.Criteria.Count>BaseSeedPricingContent.MaxCriteria)
            Add($"Criteria count must be between 1 and {BaseSeedPricingContent.MaxCriteria}.");
        var criteria=new List<EvaluationCriterionDefinition>();
        var seenEffects=new HashSet<string>(StringComparer.Ordinal);
        if(pack.Criteria!=null)
        {
            for(int index=0;index<pack.Criteria.Count;index++)
            {
                var config=pack.Criteria[index];
                if(config==null)
                {
                    Add($"Criteria[{index}] is null.");
                    continue;
                }
                bool valid=true;
                if(HasUnknownFields(config.Additional,out var unknown))
                {
                    Add($"Criteria[{index}] unknown fields: {unknown}");
                    valid=false;
                }
                if(!IsValidText(config.EffectId))
                {
                    Add($"Criteria[{index}] EffectId is empty or invalid.");
                    valid=false;
                }
                else if(!known.Contains(config.EffectId!))
                {
                    Add($"Criteria[{index}] references unknown effect '{config.EffectId}'.");
                    valid=false;
                }
                else if(!seenEffects.Add(config.EffectId!))
                {
                    Add($"Criteria[{index}] duplicates effect '{config.EffectId}'.");
                    valid=false;
                }
                decimal weight=config.Weight??0m;
                if(config.Weight==null||weight<=0m||weight>BaseSeedPricingContent.MaxWeight)
                {
                    Add($"Criteria[{index}] weight must be > 0 and <= {BaseSeedPricingContent.MaxWeight}.");
                    valid=false;
                }
                var curveConfig=new EvaluationCurveConfig
                {
                    Type=config.Direction,
                    Min=config.Min,
                    Max=config.Max,
                    IdealMin=config.IdealMin,
                    IdealMax=config.IdealMax,
                    Points=config.Points
                };
                if(!EvaluationContentValidator.TryValidateCurve(curveConfig,"SeedPricing",
                    config.EffectId??"<unknown>",out var curve,out var curveError))
                {
                    Add($"Criteria[{index}] {curveError}");
                    valid=false;
                }
                if(valid)
                    criteria.Add(new EvaluationCriterionDefinition(config.EffectId!,weight,
                        EvaluationMissingPolicy.Optional,curve!));
            }
        }
        if(local.Count>0)
        {
            foreach(var message in local)
                diagnostics.Add($"Content pack '{label}': {message}");
            return null;
        }
        return new SeedPricingPolicy(pack.OwnerId!,pack.Version!,min,max,baseline,baselineScore,
            Array.AsReadOnly(criteria.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray()));
    }

    internal static bool HasUnknownFields(Dictionary<string,JsonElement>? additional,out string unknown)
    {
        unknown=string.Empty;
        if(additional==null||additional.Count==0)return false;
        unknown=string.Join(", ",additional.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        return true;
    }

    internal static bool IsValidText(string? value,int max=BaseSeedPricingContent.MaxStringLength)=>
        !string.IsNullOrWhiteSpace(value)&&value.Length<=max&&value.Trim()==value&&
        value.All(c=>!char.IsControl(c));
}

/// <summary>
/// 种子繁育价值纯计算引擎：复用既有表型适配、曲线求值与定点舍入；
/// 旧重载仅按已表达准则归一化（兼容既有第三方/调用），物种感知重载跳过不适用准则，
/// 对适用但当前未表达/阻塞的准则按策略基准分中性计入，避免缺失重归一化造成虚高溢价。
/// </summary>
internal static class SeedPricingEngine
{
    /// <summary>按策略准则计算 0—10000 加权评价分；没有可评价性状时返回 null（旧兼容语义）。</summary>
    internal static int? EvaluateScore(SeedPricingPolicy? policy,EvaluationPhenotypeInput? phenotype)=>
        EvaluateScore(policy,phenotype,null);

    /// <summary>
    /// 物种感知评分：applicableEffectIds 为 null 时保持旧语义（仅已表达准则归一化）；
    /// 非 null 时仅统计适用准则，适用但缺失/阻塞/非数值的准则按策略基准分中性计入。
    /// 无任何适用准则时返回 null；全部适用准则均未表达时返回基准分（倍率 1.0）。
    /// </summary>
    internal static int? EvaluateScore(SeedPricingPolicy? policy,EvaluationPhenotypeInput? phenotype,
        IReadOnlySet<string>? applicableEffectIds)
    {
        if(policy==null||phenotype==null||phenotype.Status!=EvaluationInputStatus.Trusted||
            policy.Criteria.Count==0)return null;
        decimal totalWeight=0m;
        decimal weighted=0m;
        int scored=0;
        if(applicableEffectIds==null)
        {
            foreach(var criterion in policy.Criteria)
            {
                if(!phenotype.Effects.TryGetValue(criterion.EffectId,out var entry)||entry==null||
                    entry.Presence!=PhenotypePresence.PresentNumeric||!entry.NumericValue.HasValue)continue;
                int score;
                try{score=EvaluationMath.EvaluateCurve(criterion.Curve,entry.NumericValue.Value);}
                catch(OverflowException){continue;}
                totalWeight+=criterion.Weight;
                weighted+=criterion.Weight*score;
                scored++;
            }
            if(scored==0||totalWeight<=0m)return null;
        }
        else
        {
            foreach(var criterion in policy.Criteria)
            {
                if(!applicableEffectIds.Contains(criterion.EffectId))continue;
                totalWeight+=criterion.Weight;
                if(phenotype.Effects.TryGetValue(criterion.EffectId,out var entry)&&entry!=null&&
                    entry.Presence==PhenotypePresence.PresentNumeric&&entry.NumericValue.HasValue)
                {
                    try
                    {
                        int score=EvaluationMath.EvaluateCurve(criterion.Curve,entry.NumericValue.Value);
                        weighted+=criterion.Weight*score;
                        scored++;
                        continue;
                    }
                    catch(OverflowException)
                    {
                    }
                }
                weighted+=criterion.Weight*policy.BaselineScore;
            }
            if(totalWeight<=0m)return null;
            if(scored==0)return policy.BaselineScore;
        }
        try
        {
            return Math.Clamp(EvaluationMath.RoundAwayFromZero(weighted/totalWeight),0,
                EvaluationMath.MaxScore);
        }
        catch(OverflowException)
        {
            return null;
        }
    }

    /// <summary>
    /// 依据冻结目录与物种初始基因解析策略适用准则；目录/物种不可用时返回 null 以回退旧语义。
    /// 仅使用物种模板位点与目录中匹配物种/模式的性状/剂量规则，不重新解释表型。
    /// </summary>
    internal static IReadOnlySet<string>? ApplicableCriteria(SeedPricingPolicy? policy,
        GeneticsCatalog? catalog,string? speciesId)
    {
        if(policy==null||catalog==null||!catalog.RulesFrozen||string.IsNullOrWhiteSpace(speciesId))
            return null;
        var species=catalog.Species?.FirstOrDefault(item=>item!=null&&
            string.Equals(item.Id,speciesId,StringComparison.Ordinal));
        if(species?.InitialGenes==null)return null;
        if(!catalog.Schemas.Any(schema=>schema!=null&&schema.Identity==species.Schema))return null;
        var loci=new HashSet<string>(species.InitialGenes.Keys.Where(key=>!string.IsNullOrWhiteSpace(key)),
            StringComparer.Ordinal);
        if(loci.Count==0)return new HashSet<string>(StringComparer.Ordinal);
        var result=new HashSet<string>(StringComparer.Ordinal);
        foreach(var criterion in policy.Criteria)
        {
            if(string.IsNullOrWhiteSpace(criterion.EffectId))continue;
            bool applies=catalog.Traits.Any(rule=>rule!=null&&
                string.Equals(rule.EffectId,criterion.EffectId,StringComparison.Ordinal)&&
                rule.Schema==species.Schema&&
                (rule.SpeciesId==null||string.Equals(rule.SpeciesId,species.Id,StringComparison.Ordinal))&&
                rule.Conditions!=null&&rule.Conditions.Count>0&&
                rule.Conditions.All(condition=>condition!=null&&loci.Contains(condition.LocusId)));
            if(!applies)
                applies=catalog.DosageTraits.Any(rule=>rule!=null&&
                    string.Equals(rule.EffectId,criterion.EffectId,StringComparison.Ordinal)&&
                    rule.Schema==species.Schema&&
                    (rule.SpeciesId==null||string.Equals(rule.SpeciesId,species.Id,StringComparison.Ordinal))&&
                    loci.Contains(rule.LocusId));
            if(applies)result.Add(criterion.EffectId);
        }
        return result;
    }

    /// <summary>从 Host 提供的可信表型计算种子倍率；缺失、非法或无可评价性状时返回 null 回退。</summary>
    internal static double? ResolveMultiplier(SeedPricingPolicy? policy,
        IReadOnlyList<PhenotypeEffect>? effects)=>
        ResolveMultiplier(policy,effects,null);

    /// <summary>
    /// 物种感知种子倍率：applicableEffectIds 为 null 时使用旧兼容语义；
    /// 非 null 时按适用准则中性处理缺失，避免不适用/缺失性状重归一化产生虚高倍率。
    /// </summary>
    internal static double? ResolveMultiplier(SeedPricingPolicy? policy,
        IReadOnlyList<PhenotypeEffect>? effects,IReadOnlySet<string>? applicableEffectIds)
    {
        if(policy==null||effects==null||effects.Count==0)return null;
        EvaluationPhenotypeInput input;
        try{input=EvaluationPhenotypeAdapter.FromCore(effects);}
        catch(Exception){return null;}
        int? score=EvaluateScore(policy,input,applicableEffectIds);
        if(!score.HasValue)return null;
        try
        {
            double value=(double)policy.MultiplierForScore(score.Value);
            return double.IsFinite(value)&&value>0?value:null;
        }
        catch(OverflowException)
        {
            return null;
        }
    }
}

/// <summary>
/// 种子繁育价值最终资产提供器：加载、严格校验、缓存与失效刷新；官方包缺失或非法时合并内置默认包，
/// 仍非法时返回 null 让 Host 回退原版/既有市场价值策略。
/// </summary>
internal sealed class SeedPricingContentProvider
{
    private readonly Func<Dictionary<string,SeedPricingContentPack>?> loadAsset;
    private readonly Func<IReadOnlyCollection<string>> knownEffectIds;
    private readonly Action<string>? warn;
    private SeedPricingPolicy? cached;
    private bool resolving;
    private string? lastFailure;
    private long revision;

    internal SeedPricingContentProvider(Func<Dictionary<string,SeedPricingContentPack>?> loadAsset,
        Func<IReadOnlyCollection<string>> knownEffectIds,Action<string>? warn=null)
    {
        this.loadAsset=loadAsset??throw new ArgumentNullException(nameof(loadAsset));
        this.knownEffectIds=knownEffectIds??throw new ArgumentNullException(nameof(knownEffectIds));
        this.warn=warn;
    }

    internal bool IsCached=>cached!=null;
    internal long Revision=>revision;

    /// <summary>取得当前有效种子繁育价值策略；加载失败或校验不通过时安全回退并记录诊断。</summary>
    internal SeedPricingPolicy? GetPolicy(bool forceRefresh=false)
    {
        if(forceRefresh)Invalidate();
        if(cached!=null)return cached;
        var known=ReadKnownEffects();
        if(known.Count==0)
        {
            WarnOnce("Known genetic effect catalog is unavailable; seed pricing policy remains unavailable until it loads.");
            return null;
        }
        if(resolving)
        {
            WarnOnce("Base seed pricing content resolution re-entered recursively; built-in default policy used.");
            return ValidateDefault(known);
        }
        resolving=true;
        try
        {
            Dictionary<string,SeedPricingContentPack>? asset=null;
            string? loadFailure=null;
            try{asset=loadAsset();}
            catch(Exception ex){loadFailure=$"load failed ({ex.GetType().Name})";}
            SeedPricingValidationResult validation;
            if(asset==null)
            {
                WarnOnce($"Base seed pricing content asset is missing or unavailable ({loadFailure??"null"}); built-in official default policy used until it reloads.");
                validation=SeedPricingContentValidator.Validate(DefaultAsset(),known);
            }
            else
            {
                validation=SeedPricingContentValidator.Validate(asset,known);
                if(!validation.ValidOwners.Contains(BaseOfficialContent.OwnerId))
                {
                    var original=validation.Diagnostics;
                    var merged=new Dictionary<string,SeedPricingContentPack>(asset,StringComparer.Ordinal)
                    {
                        [BaseOfficialContent.OwnerId]=BaseSeedPricingContent.DefaultPack()
                    };
                    validation=SeedPricingContentValidator.Validate(merged,known);
                    var combined=original.Concat(validation.Diagnostics)
                        .Distinct(StringComparer.Ordinal).OrderBy(message=>message,StringComparer.Ordinal).ToArray();
                    validation=new SeedPricingValidationResult(validation.Policy,Array.AsReadOnly(combined),
                        validation.ValidOwners);
                }
            }
            foreach(var diagnostic in validation.Diagnostics)
                warn?.Invoke("Base seed pricing content diagnostic: "+diagnostic);
            cached=validation.Policy;
            if(cached==null)WarnOnce("Base seed pricing content policy is invalid.");
            else lastFailure=null;
            return cached;
        }
        finally
        {
            resolving=false;
        }
    }

    /// <summary>资产失效后清除缓存并递增修订号，下一次售价查询重新读取最终资产。</summary>
    internal bool Invalidate()
    {
        bool changed=cached!=null;
        cached=null;
        lastFailure=null;
        revision++;
        return changed;
    }

    private HashSet<string> ReadKnownEffects()
    {
        try
        {
            return new HashSet<string>(
                (knownEffectIds()??Array.Empty<string>()).Where(id=>!string.IsNullOrWhiteSpace(id)),
                StringComparer.Ordinal);
        }
        catch
        {
            return new HashSet<string>(StringComparer.Ordinal);
        }
    }

    private static Dictionary<string,SeedPricingContentPack> DefaultAsset()=>
        new(StringComparer.Ordinal){[BaseOfficialContent.OwnerId]=BaseSeedPricingContent.DefaultPack()};

    private static SeedPricingPolicy? ValidateDefault(HashSet<string> known)=>
        SeedPricingContentValidator.Validate(DefaultAsset(),known).Policy;

    private void WarnOnce(string message)
    {
        if(string.Equals(lastFailure,message,StringComparison.Ordinal))return;
        lastFailure=message;
        warn?.Invoke(message);
    }
}
