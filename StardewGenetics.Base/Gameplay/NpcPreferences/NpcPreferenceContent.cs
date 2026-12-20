using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Base;

/// <summary>NPC 遗传性状匹配等级；严重不匹配与高度匹配可调整一个原版喜好等级。</summary>
internal enum NpcPreferenceMatchLevel
{
    SevereMismatch=-1,
    Normal=0,
    HighMatch=1
}

/// <summary>原版礼物喜好等级数值；保留原版常量值以便与游戏结算直接对齐。</summary>
internal enum NpcGiftTaste
{
    Love=0,
    Like=2,
    Dislike=4,
    Hate=6,
    Special=7,
    Neutral=8
}

/// <summary>偏好发现证据类型；仅存储有实际送礼证据支持的正向/负向显著匹配。</summary>
internal enum NpcPreferenceDiscoveryEvidence
{
    HighMatch=1,
    SevereMismatch=2
}

/// <summary>NPC 偏好全局阈值与额外好感度奖励配置。</summary>
internal sealed class NpcPreferenceSettingsConfig
{
    public int? HighMatchMin {get;set;}=7000;
    public int? SevereMismatchMax {get;set;}=3000;
    public int? HighMatchLoveBonusPercent {get;set;}=10;

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>单条 NPC 遗传性状偏好配置：复用评价曲线方向、区间与权重语义。</summary>
internal sealed class NpcTraitPreferenceConfig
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

/// <summary>单个 NPC 的偏好配置；NpcId 使用游戏内稳定 NPC 标识（NPC.Name），不使用本地化显示名。</summary>
internal sealed class NpcPreferenceNpcConfig
{
    public string? NpcId {get;set;}
    public string? DisplayName {get;set;}
    public int? Priority {get;set;}
    public List<NpcTraitPreferenceConfig>? Preferences {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>Base NPC 偏好内容包；最终资产按所有者字典承载并允许 Content Patcher 扩展与覆盖。</summary>
internal sealed class NpcPreferenceContentPack
{
    public int FormatVersion {get;set;}=BaseNpcPreferenceContent.CurrentFormatVersion;
    public string? OwnerId {get;set;}=BaseOfficialContent.OwnerId;
    public string? Version {get;set;}="1.0.0";
    public NpcPreferenceSettingsConfig? Settings {get;set;}=new();
    public List<NpcPreferenceNpcConfig>? Npcs {get;set;}=new();

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>已校验的单条 NPC 偏好定义。</summary>
internal sealed record NpcTraitPreferenceDefinition(
    string EffectId,
    decimal Weight,
    EvaluationCurveDefinition Curve);

/// <summary>已校验的单个 NPC 偏好档案。</summary>
internal sealed record NpcPreferenceProfile(
    string NpcId,
    string? DisplayName,
    IReadOnlyList<NpcTraitPreferenceDefinition> Preferences);

/// <summary>已校验的全局匹配阈值与额外好感度奖励百分比。</summary>
internal sealed record NpcPreferenceThresholds(
    int HighMatchMin,
    int SevereMismatchMax,
    int HighMatchLoveBonusPercent)
{
    internal static NpcPreferenceThresholds Default {get;}=new(7000,3000,10);
}

/// <summary>不可变 NPC 偏好表；按稳定 NPC 标识精确匹配，未配置 NPC 返回 null 保持原版行为。</summary>
internal sealed class NpcPreferenceTable
{
    private readonly Dictionary<string,NpcPreferenceProfile> profiles;

    private NpcPreferenceTable(IReadOnlyList<NpcPreferenceProfile> entries,NpcPreferenceThresholds thresholds)
    {
        Entries=entries;
        Thresholds=thresholds;
        profiles=new Dictionary<string,NpcPreferenceProfile>(StringComparer.Ordinal);
        foreach(var entry in entries)profiles[entry.NpcId]=entry;
    }

    internal IReadOnlyList<NpcPreferenceProfile> Entries {get;}
    internal NpcPreferenceThresholds Thresholds {get;}
    internal int Count=>Entries.Count;

    internal static NpcPreferenceTable Create(IEnumerable<NpcPreferenceProfile> entries,
        NpcPreferenceThresholds thresholds)=>new(Array.AsReadOnly(entries
            .OrderBy(entry=>entry.NpcId,StringComparer.Ordinal).ToArray()),thresholds);

    /// <summary>按稳定 NPC 标识查找配置；未配置返回 null。</summary>
    internal NpcPreferenceProfile? Find(string? npcId)=>
        !string.IsNullOrWhiteSpace(npcId)&&profiles.TryGetValue(npcId,out var profile)?profile:null;
}

/// <summary>NPC 偏好内容校验结果；非法 NPC 条目隔离跳过并保留其他合法配置。</summary>
internal sealed class NpcPreferenceValidationResult
{
    internal NpcPreferenceValidationResult(NpcPreferenceTable? table,IReadOnlyList<string> diagnostics,
        IReadOnlySet<string> validOwners)
    {
        Table=table;
        Diagnostics=diagnostics;
        ValidOwners=validOwners;
    }

    internal NpcPreferenceTable? Table {get;}
    internal IReadOnlyList<string> Diagnostics {get;}
    internal IReadOnlySet<string> ValidOwners {get;}
}

/// <summary>官方 NPC 偏好默认内容、资产解析、序列化与严格校验入口。</summary>
internal static class BaseNpcPreferenceContent
{
    internal const int CurrentFormatVersion=1;
    internal const int MaxPacks=64;
    internal const int MaxNpcsPerPack=256;
    internal const int MaxNpcsTotal=512;
    internal const int MaxPreferencesPerNpc=16;
    internal const int MaxStringLength=128;
    internal const decimal MaxWeight=1_000_000m;
    internal const int MinPriority=-1000;
    internal const int MaxPriority=1000;

    internal static readonly JsonSerializerOptions SerializerOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        WriteIndented=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    private static NpcTraitPreferenceConfig Preference(string effectName,decimal weight,
        EvaluationCurveKind direction,decimal? min,decimal? max,decimal? idealMin=null,
        decimal? idealMax=null)=>new()
    {
        EffectId=effectName=="growth_speed"
            ?BaseOfficialContent.GrowthSpeedEffectId
            :BaseOfficialContent.OwnerId+".effect."+effectName,
        Direction=direction,
        Weight=weight,
        Min=min,
        Max=max,
        IdealMin=idealMin,
        IdealMax=idealMax
    };

    private static NpcTraitPreferenceConfig Positive(string effectName,decimal weight,decimal min,decimal max)=>
        Preference(effectName,weight,EvaluationCurveKind.Positive,min,max);

    private static NpcTraitPreferenceConfig Inverse(string effectName,decimal weight,decimal min,decimal max)=>
        Preference(effectName,weight,EvaluationCurveKind.Inverse,min,max);

    private static NpcTraitPreferenceConfig Optimal(string effectName,decimal weight,decimal min,
        decimal idealMin,decimal idealMax,decimal max)=>
        Preference(effectName,weight,EvaluationCurveKind.Optimal,min,max,idealMin,idealMax);

    private static NpcPreferenceNpcConfig Npc(string npcId,params NpcTraitPreferenceConfig[] preferences)=>new()
    {
        NpcId=npcId,
        Priority=0,
        Preferences=new List<NpcTraitPreferenceConfig>(preferences)
    };

    internal static NpcPreferenceSettingsConfig DefaultSettings()=>new()
    {
        HighMatchMin=7000,
        SevereMismatchMax=3000,
        HighMatchLoveBonusPercent=10
    };

    /// <summary>按原版 NPC 人物设定与当前实际存在的数值遗传性状构造默认偏好；不新增任何性状。</summary>
    internal static List<NpcPreferenceNpcConfig> DefaultNpcs()
    {
        var growth=("growth_speed",0.9m,1.3m);
        var yield=("yield_bonus",-0.2m,0.6m);
        var market=("market_value_multiplier",0.5m,1.5m);
        var processing=("processing_bonus",-0.1m,0.5m);
        var nutrition=("nutrition_multiplier",0.8m,1.5m);
        var healing=("healing_multiplier",0.8m,1.5m);
        var gloss=("fruit_gloss",0m,1m);
        var aroma=("aroma",0m,1m);
        var sweetness=("sweetness",0m,1m);
        var acidity=("acidity",0m,1m);
        var spiciness=("spiciness",0m,1m);
        var cold=("cold_resistance",-0.1m,1m);
        var heat=("heat_resistance",-0.1m,1m);
        var drought=("drought_resistance",-0.1m,1m);
        return new List<NpcPreferenceNpcConfig>
        {
            Npc("Abigail",Positive(spiciness.Item1,1.5m,spiciness.Item2,spiciness.Item3),
                Positive(sweetness.Item1,1m,sweetness.Item2,sweetness.Item3)),
            Npc("Alex",Positive(nutrition.Item1,1.5m,nutrition.Item2,nutrition.Item3),
                Positive(healing.Item1,1m,healing.Item2,healing.Item3)),
            Npc("Caroline",Positive(aroma.Item1,1.5m,aroma.Item2,aroma.Item3),
                Positive(sweetness.Item1,1m,sweetness.Item2,sweetness.Item3)),
            Npc("Clint",Positive(processing.Item1,1.5m,processing.Item2,processing.Item3),
                Positive(market.Item1,1m,market.Item2,market.Item3)),
            Npc("Demetrius",Positive(yield.Item1,1.5m,yield.Item2,yield.Item3),
                Positive(growth.Item1,1m,growth.Item2,growth.Item3)),
            Npc("Dwarf",Positive(heat.Item1,1.5m,heat.Item2,heat.Item3),
                Positive(market.Item1,1m,market.Item2,market.Item3)),
            Npc("Elliott",Positive(aroma.Item1,1.5m,aroma.Item2,aroma.Item3),
                Positive(gloss.Item1,1m,gloss.Item2,gloss.Item3)),
            Npc("Emily",Positive(gloss.Item1,1.5m,gloss.Item2,gloss.Item3),
                Positive(sweetness.Item1,1m,sweetness.Item2,sweetness.Item3)),
            Npc("Evelyn",Positive(gloss.Item1,1.5m,gloss.Item2,gloss.Item3),
                Positive(aroma.Item1,1m,aroma.Item2,aroma.Item3)),
            Npc("George",Inverse(spiciness.Item1,1.5m,spiciness.Item2,spiciness.Item3),
                Positive(nutrition.Item1,1m,nutrition.Item2,nutrition.Item3)),
            Npc("Gus",Positive(sweetness.Item1,1.5m,sweetness.Item2,sweetness.Item3),
                Optimal(acidity.Item1,1m,0m,0.15m,0.5m,1m)),
            Npc("Haley",Positive(gloss.Item1,1.5m,gloss.Item2,gloss.Item3),
                Positive(aroma.Item1,0.75m,aroma.Item2,aroma.Item3)),
            Npc("Harvey",Positive(healing.Item1,1.5m,healing.Item2,healing.Item3),
                Positive(nutrition.Item1,1.5m,nutrition.Item2,nutrition.Item3)),
            Npc("Jas",Positive(sweetness.Item1,1.5m,sweetness.Item2,sweetness.Item3)),
            Npc("Jodi",Positive(yield.Item1,1.5m,yield.Item2,yield.Item3),
                Positive(nutrition.Item1,1m,nutrition.Item2,nutrition.Item3)),
            Npc("Kent",Positive(nutrition.Item1,1.5m,nutrition.Item2,nutrition.Item3),
                Positive(spiciness.Item1,1m,spiciness.Item2,spiciness.Item3)),
            Npc("Krobus",Positive(drought.Item1,1.5m,drought.Item2,drought.Item3),
                Inverse(spiciness.Item1,1m,spiciness.Item2,spiciness.Item3)),
            Npc("Leah",Positive(aroma.Item1,1.5m,aroma.Item2,aroma.Item3),
                Positive(acidity.Item1,1m,acidity.Item2,acidity.Item3)),
            Npc("Leo",Positive(growth.Item1,1.5m,growth.Item2,growth.Item3),
                Positive(aroma.Item1,1m,aroma.Item2,aroma.Item3)),
            Npc("Lewis",Positive(market.Item1,1.5m,market.Item2,market.Item3),
                Positive(growth.Item1,1m,growth.Item2,growth.Item3)),
            Npc("Linus",Positive(drought.Item1,1.5m,drought.Item2,drought.Item3),
                Positive(aroma.Item1,1m,aroma.Item2,aroma.Item3)),
            Npc("Marnie",Positive(growth.Item1,1.5m,growth.Item2,growth.Item3),
                Positive(yield.Item1,1m,yield.Item2,yield.Item3)),
            Npc("Maru",Positive(processing.Item1,1.5m,processing.Item2,processing.Item3),
                Positive(yield.Item1,1m,yield.Item2,yield.Item3)),
            Npc("Pam",Positive(sweetness.Item1,1.5m,sweetness.Item2,sweetness.Item3),
                Positive(spiciness.Item1,1m,spiciness.Item2,spiciness.Item3)),
            Npc("Penny",Positive(sweetness.Item1,1.5m,sweetness.Item2,sweetness.Item3),
                Positive(aroma.Item1,1m,aroma.Item2,aroma.Item3)),
            Npc("Pierre",Positive(market.Item1,1.5m,market.Item2,market.Item3),
                Positive(yield.Item1,1.5m,yield.Item2,yield.Item3)),
            Npc("Robin",Positive(growth.Item1,1.5m,growth.Item2,growth.Item3),
                Positive(yield.Item1,1m,yield.Item2,yield.Item3)),
            Npc("Sam",Positive(spiciness.Item1,1.5m,spiciness.Item2,spiciness.Item3),
                Positive(sweetness.Item1,1m,sweetness.Item2,sweetness.Item3)),
            Npc("Sandy",Positive(heat.Item1,1.5m,heat.Item2,heat.Item3),
                Positive(sweetness.Item1,1m,sweetness.Item2,sweetness.Item3)),
            Npc("Sebastian",Positive(spiciness.Item1,1.5m,spiciness.Item2,spiciness.Item3),
                Inverse(aroma.Item1,1m,aroma.Item2,aroma.Item3)),
            Npc("Shane",Positive(spiciness.Item1,1.5m,spiciness.Item2,spiciness.Item3),
                Positive(nutrition.Item1,1m,nutrition.Item2,nutrition.Item3)),
            Npc("Vincent",Positive(sweetness.Item1,1.5m,sweetness.Item2,sweetness.Item3)),
            Npc("Willy",Positive(cold.Item1,1.5m,cold.Item2,cold.Item3),
                Positive(yield.Item1,1m,yield.Item2,yield.Item3)),
            Npc("Wizard",Positive(aroma.Item1,1.5m,aroma.Item2,aroma.Item3),
                Optimal("recombination_tendency",1m,0m,0.4m,0.6m,1m))
        };
    }

    /// <summary>构造与 assets/npc_preferences.json 等价的官方默认内容包。</summary>
    internal static NpcPreferenceContentPack DefaultPack()=>new()
    {
        FormatVersion=CurrentFormatVersion,
        OwnerId=BaseOfficialContent.OwnerId,
        Version="1.0.0",
        Settings=DefaultSettings(),
        Npcs=DefaultNpcs()
    };

    /// <summary>从 Base 模组目录读取官方 NPC 偏好资产；缺失时返回内置默认包。</summary>
    internal static Dictionary<string,NpcPreferenceContentPack> LoadAsset(string modDirectory)
    {
        if(string.IsNullOrWhiteSpace(modDirectory))
            throw new ArgumentException("Mod directory required.",nameof(modDirectory));
        string path=Path.Combine(modDirectory,"assets",BaseOfficialContent.NpcPreferenceContentRelativePath);
        if(!File.Exists(path))
        {
            return new Dictionary<string,NpcPreferenceContentPack>(StringComparer.Ordinal)
            {
                [BaseOfficialContent.OwnerId]=DefaultPack()
            };
        }
        return ParseAsset(File.ReadAllText(path));
    }

    /// <summary>解析官方单包 JSON 并包装为最终资产字典。</summary>
    internal static Dictionary<string,NpcPreferenceContentPack> ParseAsset(string json)
    {
        var pack=JsonSerializer.Deserialize<NpcPreferenceContentPack>(json,SerializerOptions)
            ??throw new InvalidDataException("Base NPC preference content is empty.");
        if(!string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            throw new InvalidDataException(
                $"Base NPC preference content owner '{pack.OwnerId}' does not match '{BaseOfficialContent.OwnerId}'.");
        return new Dictionary<string,NpcPreferenceContentPack>(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=pack
        };
    }

    /// <summary>解析 Content Patcher 风格最终资产字典 JSON。</summary>
    internal static Dictionary<string,NpcPreferenceContentPack> ParseFinalAsset(string json)=>
        JsonSerializer.Deserialize<Dictionary<string,NpcPreferenceContentPack>>(json,SerializerOptions)
        ??throw new InvalidDataException("Base NPC preference final asset is empty.");

    /// <summary>序列化单包或最终资产以支持测试与诊断；不是存档写入入口。</summary>
    internal static string SerializeAsset<T>(T value)=>JsonSerializer.Serialize(value,SerializerOptions);
}

/// <summary>NPC 偏好内容校验：非法包整体跳过，包内非法 NPC 单独跳过，跨包冲突按优先级确定或安全拒绝。</summary>
internal static class NpcPreferenceContentValidator
{
    private sealed record Candidate(string OwnerId,int Priority,NpcPreferenceProfile Profile);

    internal static NpcPreferenceValidationResult Validate(
        IReadOnlyDictionary<string,NpcPreferenceContentPack>? packs,GeneticsCatalog? catalog)
    {
        var diagnostics=new List<string>();
        var validOwners=new HashSet<string>(StringComparer.Ordinal);
        if(catalog==null||!catalog.RulesFrozen)
        {
            diagnostics.Add("Frozen genetic catalog is unavailable; NPC preference content cannot be validated.");
            return new(null,diagnostics.AsReadOnly(),validOwners);
        }
        if(packs==null)
        {
            diagnostics.Add("NPC preference content asset is unavailable.");
            return new(null,diagnostics.AsReadOnly(),validOwners);
        }
        var knownEffects=new HashSet<string>(
            (catalog.Effects??Array.Empty<EffectDefinition>())
                .Where(effect=>effect!=null&&!string.IsNullOrWhiteSpace(effect.Id))
                .Select(effect=>effect.Id),StringComparer.Ordinal);
        if(knownEffects.Count==0)
        {
            diagnostics.Add("Known genetic effect catalog is empty; NPC preference content cannot be validated.");
            return new(null,diagnostics.AsReadOnly(),validOwners);
        }
        var ordered=packs.OrderBy(pair=>pair.Key??string.Empty,StringComparer.Ordinal).ToArray();
        if(ordered.Length>BaseNpcPreferenceContent.MaxPacks)
            diagnostics.Add($"NPC preference content pack count {ordered.Length} exceeds maximum {BaseNpcPreferenceContent.MaxPacks}.");
        var candidates=new List<Candidate>();
        NpcPreferenceThresholds? officialThresholds=null;
        int processed=0;
        foreach(var pair in ordered)
        {
            processed++;
            if(processed>BaseNpcPreferenceContent.MaxPacks)break;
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
            if(pack.FormatVersion!=BaseNpcPreferenceContent.CurrentFormatVersion)
                Add($"Unsupported FormatVersion {pack.FormatVersion}; expected {BaseNpcPreferenceContent.CurrentFormatVersion}.");
            if(!IsValidText(pack.OwnerId))
                Add("OwnerId is empty or invalid.");
            if(!IsValidText(pack.Version))
                Add("Version is empty or invalid.");
            if(HasUnknownFields(pack.Additional,out var packUnknown))
                Add("Unknown fields: "+packUnknown);
            if(local.Count>0)
            {
                foreach(var message in local)
                    diagnostics.Add($"Content pack '{label}': {message}");
                continue;
            }
            var thresholds=ValidateSettings(pack.Settings,label,local);
            if(pack.Npcs==null)
                local.Add("Npcs is required.");
            else if(pack.Npcs.Count>BaseNpcPreferenceContent.MaxNpcsPerPack)
                local.Add($"Npcs count {pack.Npcs.Count} exceeds maximum {BaseNpcPreferenceContent.MaxNpcsPerPack}.");
            if(local.Count>0)
            {
                foreach(var message in local)
                    diagnostics.Add($"Content pack '{label}': {message}");
                continue;
            }
            bool official=string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal);
            validOwners.Add(pack.OwnerId!);
            if(official)officialThresholds=thresholds;
            var seenNpcIds=new HashSet<string>(StringComparer.Ordinal);
            for(int index=0;index<pack.Npcs!.Count;index++)
            {
                var config=pack.Npcs[index];
                string? profileError=null;
                var profile=ValidateNpc(config,pack.OwnerId!,index,knownEffects,out profileError);
                if(profile==null)
                {
                    diagnostics.Add($"Content pack '{label}': {profileError}");
                    continue;
                }
                if(!seenNpcIds.Add(profile.NpcId))
                {
                    diagnostics.Add($"Content pack '{label}': duplicate NpcId '{profile.NpcId}' was skipped.");
                    continue;
                }
                candidates.Add(new Candidate(pack.OwnerId!,config?.Priority??0,profile));
            }
        }
        var merged=new List<NpcPreferenceProfile>();
        int total=0;
        foreach(var group in candidates.GroupBy(candidate=>candidate.Profile.NpcId,StringComparer.Ordinal)
            .OrderBy(group=>group.Key,StringComparer.Ordinal))
        {
            int highest=group.Max(candidate=>candidate.Priority);
            var winners=group.Where(candidate=>candidate.Priority==highest).ToArray();
            if(winners.Length!=1)
            {
                diagnostics.Add($"NPC '{group.Key}' has conflicting preference overrides at priority {highest} "+
                    $"from owners {string.Join(", ",winners.Select(item=>item.OwnerId))}; all were skipped.");
                continue;
            }
            total++;
            if(total>BaseNpcPreferenceContent.MaxNpcsTotal)
            {
                diagnostics.Add($"NPC preference entries beyond maximum {BaseNpcPreferenceContent.MaxNpcsTotal} were ignored.");
                break;
            }
            merged.Add(winners[0].Profile);
        }
        diagnostics.Sort(StringComparer.Ordinal);
        var table=NpcPreferenceTable.Create(merged,officialThresholds??NpcPreferenceThresholds.Default);
        return new(table,diagnostics.AsReadOnly(),validOwners);
    }

    private static NpcPreferenceThresholds ValidateSettings(NpcPreferenceSettingsConfig? config,string label,
        List<string> diagnostics)
    {
        if(config==null)return NpcPreferenceThresholds.Default;
        if(HasUnknownFields(config.Additional,out var unknown))
            diagnostics.Add("Settings unknown fields: "+unknown);
        if(config.HighMatchMin is not int high||config.SevereMismatchMax is not int severe||
            high<=0||high>EvaluationMath.MaxScore||severe<0||severe>=high)
            diagnostics.Add("Settings must satisfy 0 <= SevereMismatchMax < HighMatchMin <= 10000.");
        if(config.HighMatchLoveBonusPercent is not int bonus||bonus<0||bonus>100)
            diagnostics.Add("Settings.HighMatchLoveBonusPercent must be between 0 and 100.");
        if(diagnostics.Count>0)return NpcPreferenceThresholds.Default;
        return new(config.HighMatchMin!.Value,config.SevereMismatchMax!.Value,
            config.HighMatchLoveBonusPercent!.Value);
    }

    private static NpcPreferenceProfile? ValidateNpc(NpcPreferenceNpcConfig? config,string owner,int index,
        HashSet<string> knownEffects,out string? error)
    {
        error=null;
        if(config==null)
        {
            error=$"Npcs[{index}] is null.";
            return null;
        }
        string npcLabel=string.IsNullOrWhiteSpace(config.NpcId)?$"Npcs[{index}]":$"Npcs[{index}] ('{config.NpcId}')";
        if(HasUnknownFields(config.Additional,out var unknown))
        {
            error=$"{npcLabel} unknown fields: {unknown}";
            return null;
        }
        if(!IsValidText(config.NpcId))
        {
            error=$"{npcLabel} NpcId is missing or invalid.";
            return null;
        }
        if(config.DisplayName!=null&&!IsValidText(config.DisplayName))
        {
            error=$"{npcLabel} DisplayName is invalid.";
            return null;
        }
        int priority=config.Priority??0;
        if(priority<BaseNpcPreferenceContent.MinPriority||priority>BaseNpcPreferenceContent.MaxPriority)
        {
            error=$"{npcLabel} Priority must be between {BaseNpcPreferenceContent.MinPriority} and {BaseNpcPreferenceContent.MaxPriority}.";
            return null;
        }
        if(config.Preferences==null||config.Preferences.Count==0||
            config.Preferences.Count>BaseNpcPreferenceContent.MaxPreferencesPerNpc)
        {
            error=$"{npcLabel} Preferences count must be between 1 and {BaseNpcPreferenceContent.MaxPreferencesPerNpc}.";
            return null;
        }
        var preferences=new List<NpcTraitPreferenceDefinition>();
        var seenEffects=new HashSet<string>(StringComparer.Ordinal);
        for(int prefIndex=0;prefIndex<config.Preferences.Count;prefIndex++)
        {
            var pref=config.Preferences[prefIndex];
            if(pref==null)
            {
                error=$"{npcLabel}.Preferences[{prefIndex}] is null.";
                return null;
            }
            if(HasUnknownFields(pref.Additional,out var prefUnknown))
            {
                error=$"{npcLabel}.Preferences[{prefIndex}] unknown fields: {prefUnknown}";
                return null;
            }
            if(!IsValidText(pref.EffectId)||!knownEffects.Contains(pref.EffectId!))
            {
                error=$"{npcLabel}.Preferences[{prefIndex}] references missing or unknown effect '{pref.EffectId}'.";
                return null;
            }
            if(!seenEffects.Add(pref.EffectId!))
            {
                error=$"{npcLabel}.Preferences[{prefIndex}] duplicates effect '{pref.EffectId}'.";
                return null;
            }
            if(pref.Weight is not decimal weight||weight<=0m||weight>BaseNpcPreferenceContent.MaxWeight)
            {
                error=$"{npcLabel}.Preferences[{prefIndex}] weight must be > 0 and <= {BaseNpcPreferenceContent.MaxWeight}.";
                return null;
            }
            var curveConfig=new EvaluationCurveConfig
            {
                Type=pref.Direction,
                Min=pref.Min,
                Max=pref.Max,
                IdealMin=pref.IdealMin,
                IdealMax=pref.IdealMax,
                Points=pref.Points
            };
            if(!EvaluationContentValidator.TryValidateCurve(curveConfig,"NpcPreference",pref.EffectId!,
                out var curve,out var curveError))
            {
                error=$"{npcLabel}.Preferences[{prefIndex}] {curveError}";
                return null;
            }
            preferences.Add(new NpcTraitPreferenceDefinition(pref.EffectId!,weight,curve!));
        }
        return new NpcPreferenceProfile(config.NpcId!,config.DisplayName,
            Array.AsReadOnly(preferences.OrderBy(item=>item.EffectId,StringComparer.Ordinal).ToArray()));
    }

    private static bool HasUnknownFields(Dictionary<string,JsonElement>? additional,out string unknown)
    {
        unknown=string.Empty;
        if(additional==null||additional.Count==0)return false;
        unknown=string.Join(", ",additional.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        return true;
    }

    private static bool IsValidText(string? value,int max=BaseNpcPreferenceContent.MaxStringLength)=>
        !string.IsNullOrWhiteSpace(value)&&value.Length<=max&&value.Trim()==value&&
        value.All(c=>!char.IsControl(c));
}

/// <summary>
/// NPC 偏好最终资产提供器：冻结目录校验、缓存、失效刷新与官方默认安全合并；
/// 非法内容包或条目隔离并记录诊断，目录未就绪时返回 null 保持原版行为。
/// </summary>
internal sealed class NpcPreferenceContentProvider
{
    private readonly Func<Dictionary<string,NpcPreferenceContentPack>?> loadAsset;
    private readonly Func<GeneticsCatalog?> catalogProvider;
    private readonly Action<string>? warn;
    private NpcPreferenceValidationResult? cached;
    private bool resolving;
    private string? lastLoggedSignature;

    internal NpcPreferenceContentProvider(Func<Dictionary<string,NpcPreferenceContentPack>?> loadAsset,
        Func<GeneticsCatalog?> catalogProvider,Action<string>? warn=null)
    {
        this.loadAsset=loadAsset??throw new ArgumentNullException(nameof(loadAsset));
        this.catalogProvider=catalogProvider??throw new ArgumentNullException(nameof(catalogProvider));
        this.warn=warn;
    }

    internal bool IsCached=>cached!=null;

    /// <summary>取得当前有效 NPC 偏好表；目录未冻结、递归或加载失败时安全回退默认/空表并记录诊断。</summary>
    internal NpcPreferenceTable? GetTable(bool forceRefresh=false)
    {
        if(forceRefresh)Invalidate();
        if(cached!=null)return cached.Table;
        if(resolving)
        {
            return Log(new NpcPreferenceValidationResult(null,new[]
            {
                "NPC preference content resolution re-entered recursively; preferences disabled for this query."
            },new HashSet<string>(StringComparer.Ordinal))).Table;
        }
        resolving=true;
        try
        {
            GeneticsCatalog? catalog=null;
            try{catalog=catalogProvider();}
            catch(Exception){catalog=null;}
            if(catalog==null||!catalog.RulesFrozen)
            {
                return Log(new NpcPreferenceValidationResult(null,new[]
                {
                    "Frozen genetic catalog is unavailable; NPC preference content cannot be validated."
                },new HashSet<string>(StringComparer.Ordinal))).Table;
            }
            Dictionary<string,NpcPreferenceContentPack>? asset=null;
            string? loadFailure=null;
            try{asset=loadAsset();}
            catch(Exception ex){loadFailure=ex.GetType().Name;}
            NpcPreferenceValidationResult validation;
            if(asset==null)
            {
                validation=ValidateDefault(catalog);
                if(loadFailure!=null)
                {
                    var diagnostics=validation.Diagnostics.ToList();
                    diagnostics.Add($"NPC preference content asset load failed ({loadFailure}); built-in official default content used.");
                    validation=new NpcPreferenceValidationResult(validation.Table,diagnostics.AsReadOnly(),
                        validation.ValidOwners);
                }
            }
            else
            {
                validation=NpcPreferenceContentValidator.Validate(asset,catalog);
                if(!validation.ValidOwners.Contains(BaseOfficialContent.OwnerId))
                {
                    var original=validation.Diagnostics;
                    var merged=new Dictionary<string,NpcPreferenceContentPack>(asset,StringComparer.Ordinal)
                    {
                        [BaseOfficialContent.OwnerId]=BaseNpcPreferenceContent.DefaultPack()
                    };
                    var fallback=NpcPreferenceContentValidator.Validate(merged,catalog);
                    var combined=original.Concat(fallback.Diagnostics)
                        .Distinct(StringComparer.Ordinal).OrderBy(message=>message,StringComparer.Ordinal).ToArray();
                    validation=new NpcPreferenceValidationResult(fallback.Table,Array.AsReadOnly(combined),
                        new HashSet<string>(fallback.ValidOwners, StringComparer.Ordinal)
                        {
                            BaseOfficialContent.OwnerId
                        });
                }
            }
            cached=validation;
            return Log(validation).Table;
        }
        finally
        {
            resolving=false;
        }
    }

    /// <summary>资产失效后清除缓存；下一次查询重新读取最终资产。</summary>
    internal bool Invalidate()
    {
        bool changed=cached!=null;
        cached=null;
        lastLoggedSignature=null;
        return changed;
    }

    private static NpcPreferenceValidationResult ValidateDefault(GeneticsCatalog catalog)
    {
        var asset=new Dictionary<string,NpcPreferenceContentPack>(StringComparer.Ordinal)
        {
            [BaseOfficialContent.OwnerId]=BaseNpcPreferenceContent.DefaultPack()
        };
        return NpcPreferenceContentValidator.Validate(asset,catalog);
    }

    private NpcPreferenceValidationResult Log(NpcPreferenceValidationResult result)
    {
        if(warn!=null&&result.Diagnostics.Count>0)
        {
            string signature=string.Join("\n",result.Diagnostics);
            if(!string.Equals(signature,lastLoggedSignature,StringComparison.Ordinal))
            {
                lastLoggedSignature=signature;
                foreach(var diagnostic in result.Diagnostics)
                    warn("Base NPC preference content diagnostic: "+diagnostic);
            }
        }
        return result;
    }
}
