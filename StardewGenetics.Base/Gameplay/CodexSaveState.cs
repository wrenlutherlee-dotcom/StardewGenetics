using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StardewGenetics.Base;

/// <summary>图鉴知识等级：未知、已接触、已观察、已掌握。</summary>
internal enum KnowledgeLevel
{
    Unknown=0,
    Encountered=1,
    Observed=2,
    Mastered=3
}

/// <summary>物种图鉴条目：基础发现、观察等级及已观察倍性。</summary>
internal sealed class SpeciesKnowledgeEntry
{
    public string SpeciesId {get;set;}="";
    public string SchemaId {get;set;}="";
    public int SchemaVersion {get;set;}
    public KnowledgeLevel Level {get;set;}=KnowledgeLevel.Observed;
    public List<int> ObservedPloidies {get;set;}=new();

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>已发现并观察的性状/效果条目。</summary>
internal sealed class TraitKnowledgeEntry
{
    public string SpeciesId {get;set;}="";
    public string SchemaId {get;set;}="";
    public int SchemaVersion {get;set;}
    public string EffectId {get;set;}="";
    public KnowledgeLevel Level {get;set;}=KnowledgeLevel.Observed;

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>已掌握的等位基因知识条目（需后续检测解锁）。</summary>
internal sealed class AlleleKnowledgeEntry
{
    public string SpeciesId {get;set;}="";
    public string SchemaId {get;set;}="";
    public int SchemaVersion {get;set;}
    public string LocusId {get;set;}="";
    public string AlleleId {get;set;}="";
    public KnowledgeLevel Level {get;set;}=KnowledgeLevel.Mastered;

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>已掌握基因型中的单个位点等位基因列表。</summary>
internal sealed class GenotypeGeneEntry
{
    public string LocusId {get;set;}="";
    public List<string> Alleles {get;set;}=new();

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>已掌握的完整基因型知识条目，按规范化遗传结构去重。</summary>
internal sealed class GenotypeKnowledgeEntry
{
    public string SpeciesId {get;set;}="";
    public string SchemaId {get;set;}="";
    public int SchemaVersion {get;set;}
    public int Ploidy {get;set;}
    public string GenotypeKey {get;set;}="";
    public KnowledgeLevel Level {get;set;}=KnowledgeLevel.Mastered;
    public List<GenotypeGeneEntry> Genes {get;set;}=new();

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>特定材料的检测掌握记录；仅在检测或满足条件的克隆继承时产生。</summary>
internal sealed class MaterialDetectionEntry
{
    public string MaterialId {get;set;}="";
    public string SpeciesId {get;set;}="";
    public string SchemaId {get;set;}="";
    public int SchemaVersion {get;set;}
    public string GenotypeKey {get;set;}="";
    public KnowledgeLevel Level {get;set;}=KnowledgeLevel.Mastered;

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>NPC 遗传性状偏好发现记录：仅有成功送礼证据支持的具体性状偏好，不保存礼物或材料身份。</summary>
internal sealed class NpcPreferenceDiscoveryEntry
{
    public string NpcId {get;set;}="";
    public string EffectId {get;set;}="";
    public NpcPreferenceDiscoveryEvidence Evidence {get;set;}=NpcPreferenceDiscoveryEvidence.HighMatch;

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>
/// Base 存档玩法状态 v2：农场共享遗传图鉴知识、主机权威科研难度、既有个人贡献引用，
/// 以及 B5.3 兼容扩展的个人永久科研成果、有界每日实践累计与近期实践幂等记录，Alpha R5 增加共享 NPC 偏好发现。
/// 不保存权威经验/等级/职业，那些状态由 SpaceCore 管理。
/// </summary>
internal sealed class CodexSaveState
{
    internal const int CurrentVersion=2;

    public int Version {get;set;}=CurrentVersion;
    public ResearchDifficulty Difficulty {get;set;}=ResearchDifficulty.Normal;
    public List<SpeciesKnowledgeEntry> Species {get;set;}=new();
    public List<TraitKnowledgeEntry> Traits {get;set;}=new();
    public List<AlleleKnowledgeEntry> Alleles {get;set;}=new();
    public List<GenotypeKnowledgeEntry> Genotypes {get;set;}=new();
    public List<MaterialDetectionEntry> Detections {get;set;}=new();
    public List<ContributionRecord> Contributions {get;set;}=new();
    public List<ResearchAwardRecord> ResearchAwards {get;set;}=new();
    public List<PracticeStateRecord> PracticeStates {get;set;}=new();
    public List<RecentPracticeEventRecord> RecentPracticeEvents {get;set;}=new();
    public List<NpcPreferenceDiscoveryEntry> NpcPreferenceDiscoveries {get;set;}=new();
}

/// <summary>科研数据编码结果：成功、结构非法或超过总长度上限。</summary>
internal enum CodexEncodeStatus
{
    Ok,
    Invalid,
    SizeLimitExceeded
}

/// <summary>
/// 图鉴科研数据编解码：v2 严格校验版本、结构、唯一键与未知字段；
/// 旧 v1 仅通过专用迁移解码读取，不覆盖旧键；失败拒绝而不静默重置原文。
/// </summary>
internal static class CodexSaveStateCodec
{
    internal const int MaximumJsonLength=4_000_000;
    internal const int LegacyMaximumJsonLength=1_000_000;
    internal const int MaximumEntriesPerKind=10_000;
    internal const int MaximumContributions=10_000;
    internal const int MaximumResearchAwards=10_000;
    internal const int MaximumPracticeStates=16;
    internal const int MaximumRecentPracticeEvents=512;
    internal const int MaximumNpcPreferenceDiscoveries=4096;
    internal const int MaximumStoredPracticeBase=1_000_000;
    internal const int PracticeUnitScale=100;

    private static readonly JsonSerializerOptions Options=new()
    {
        WriteIndented=false,
        Converters={new JsonStringEnumConverter()}
    };

    private sealed class SaveDto
    {
        public int Version {get;set;}
        public ResearchDifficulty Difficulty {get;set;}=ResearchDifficulty.Normal;
        public List<SpeciesKnowledgeEntry>? Species {get;set;}
        public List<TraitKnowledgeEntry>? Traits {get;set;}
        public List<AlleleKnowledgeEntry>? Alleles {get;set;}
        public List<GenotypeKnowledgeEntry>? Genotypes {get;set;}
        public List<MaterialDetectionEntry>? Detections {get;set;}
        public List<ContributionRecord>? Contributions {get;set;}
        public List<ResearchAwardRecord>? ResearchAwards {get;set;}
        public List<PracticeStateRecord>? PracticeStates {get;set;}
        public List<RecentPracticeEventRecord>? RecentPracticeEvents {get;set;}
        public List<NpcPreferenceDiscoveryEntry>? NpcPreferenceDiscoveries {get;set;}

        [JsonExtensionData]
        public Dictionary<string,JsonElement>? Additional {get;set;}
    }

    private sealed class LegacySaveDto
    {
        public int Version {get;set;}
        public ResearchDifficulty Difficulty {get;set;}=ResearchDifficulty.Normal;
        public List<SpeciesKnowledgeEntry>? Species {get;set;}
        public List<TraitKnowledgeEntry>? Traits {get;set;}
        public List<AlleleKnowledgeEntry>? Alleles {get;set;}
        public List<GenotypeKnowledgeEntry>? Genotypes {get;set;}
        public List<MaterialDetectionEntry>? Detections {get;set;}

        [JsonExtensionData]
        public Dictionary<string,JsonElement>? Additional {get;set;}
    }

    internal static CodexEncodeStatus TryEncode(CodexSaveState? state,out string? json)
    {
        json=null;
        if(state==null||!IsValid(state))return CodexEncodeStatus.Invalid;
        var normalized=NormalizeCore(state,includeContributions:true);
        return TrySerialize(normalized,out json);
    }

    /// <summary>调用方保证状态已经过 <see cref="Normalize"/> 且为独占可变副本；避免重复构造整份状态。</summary>
    internal static CodexEncodeStatus TryEncodeNormalized(CodexSaveState? normalized,out string? json)
    {
        json=null;
        if(normalized==null||!IsValid(normalized))return CodexEncodeStatus.Invalid;
        return TrySerialize(normalized,out json);
    }

    private static CodexEncodeStatus TrySerialize(CodexSaveState normalized,out string? json)
    {
        json=null;
        string serialized=JsonSerializer.Serialize(new SaveDto
        {
            Version=normalized.Version,
            Difficulty=normalized.Difficulty,
            Species=normalized.Species,
            Traits=normalized.Traits,
            Alleles=normalized.Alleles,
            Genotypes=normalized.Genotypes,
            Detections=normalized.Detections,
            Contributions=normalized.Contributions,
            ResearchAwards=normalized.ResearchAwards,
            PracticeStates=normalized.PracticeStates,
            RecentPracticeEvents=normalized.RecentPracticeEvents,
            NpcPreferenceDiscoveries=normalized.NpcPreferenceDiscoveries
        },Options);
        if(serialized.Length>MaximumJsonLength)return CodexEncodeStatus.SizeLimitExceeded;
        json=serialized;
        return CodexEncodeStatus.Ok;
    }

    internal static string Encode(CodexSaveState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        return TryEncode(state,out var json) switch
        {
            CodexEncodeStatus.Ok=>json!,
            CodexEncodeStatus.SizeLimitExceeded=>
                throw new InvalidOperationException("Codex save state exceeds maximum size."),
            _=>throw new InvalidOperationException("Invalid codex save state.")
        };
    }

    internal static bool TryDecode(string? json,out CodexSaveState? state)
    {
        state=null;
        if(string.IsNullOrWhiteSpace(json)||json.Length>MaximumJsonLength)return false;
        if(HasExplicitNullProgressionField(json))return false;
        SaveDto? dto;
        try
        {
            dto=JsonSerializer.Deserialize<SaveDto>(json,Options);
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        if(dto==null||!NoExtra(dto.Additional)||dto.Version!=CodexSaveState.CurrentVersion||
            !Enum.IsDefined(typeof(ResearchDifficulty),dto.Difficulty)||
            dto.Species==null||dto.Traits==null||dto.Alleles==null||dto.Genotypes==null||
            dto.Detections==null||dto.Contributions==null)
            return false;
        var candidate=new CodexSaveState
        {
            Version=dto.Version,
            Difficulty=dto.Difficulty,
            Species=dto.Species,
            Traits=dto.Traits,
            Alleles=dto.Alleles,
            Genotypes=dto.Genotypes,
            Detections=dto.Detections,
            Contributions=dto.Contributions,
            ResearchAwards=dto.ResearchAwards??new List<ResearchAwardRecord>(),
            PracticeStates=dto.PracticeStates??new List<PracticeStateRecord>(),
            RecentPracticeEvents=dto.RecentPracticeEvents??new List<RecentPracticeEventRecord>(),
            NpcPreferenceDiscoveries=dto.NpcPreferenceDiscoveries??new List<NpcPreferenceDiscoveryEntry>()
        };
        if(!IsValid(candidate))return false;
        state=Normalize(candidate);
        return true;
    }

    private static bool HasExplicitNullProgressionField(string json)
    {
        try
        {
            using var document=JsonDocument.Parse(json);
            if(document.RootElement.ValueKind!=JsonValueKind.Object)return false;
            foreach(var name in new[]{"ResearchAwards","PracticeStates","RecentPracticeEvents",
                        "NpcPreferenceDiscoveries"})
            {
                if(document.RootElement.TryGetProperty(name,out var value)&&
                    value.ValueKind==JsonValueKind.Null)return true;
            }
            return false;
        }
        catch(JsonException){return true;}
    }

    internal static bool TryDecodeLegacyV1(string? json,out CodexSaveState? state)
    {
        state=null;
        if(string.IsNullOrWhiteSpace(json)||json.Length>LegacyMaximumJsonLength)return false;
        LegacySaveDto? dto;
        try
        {
            dto=JsonSerializer.Deserialize<LegacySaveDto>(json,Options);
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        if(dto==null||!NoExtra(dto.Additional)||dto.Version!=1||
            !Enum.IsDefined(typeof(ResearchDifficulty),dto.Difficulty)||
            dto.Species==null||dto.Traits==null||dto.Alleles==null||dto.Genotypes==null||
            dto.Detections==null)
            return false;
        var candidate=new CodexSaveState
        {
            Version=1,
            Difficulty=dto.Difficulty,
            Species=dto.Species,
            Traits=dto.Traits,
            Alleles=dto.Alleles,
            Genotypes=dto.Genotypes,
            Detections=dto.Detections,
            Contributions=new List<ContributionRecord>(),
            ResearchAwards=new List<ResearchAwardRecord>(),
            PracticeStates=new List<PracticeStateRecord>(),
            RecentPracticeEvents=new List<RecentPracticeEventRecord>(),
            NpcPreferenceDiscoveries=new List<NpcPreferenceDiscoveryEntry>()
        };
        if(!IsValidCore(candidate,includeContributions:false))return false;
        state=NormalizeCore(candidate,includeContributions:false);
        return true;
    }

    internal static CodexSaveState MigrateV1ToCurrent(CodexSaveState legacy)
    {
        ArgumentNullException.ThrowIfNull(legacy);
        if(legacy.Version!=1||!IsValidCore(legacy,includeContributions:false))
            throw new InvalidOperationException("Invalid legacy codex save state.");
        var migrated=new CodexSaveState
        {
            Version=CodexSaveState.CurrentVersion,
            Difficulty=legacy.Difficulty,
            Species=legacy.Species,
            Traits=legacy.Traits,
            Alleles=legacy.Alleles,
            Genotypes=legacy.Genotypes,
            Detections=legacy.Detections,
            Contributions=new List<ContributionRecord>(),
            ResearchAwards=new List<ResearchAwardRecord>(),
            PracticeStates=new List<PracticeStateRecord>(),
            RecentPracticeEvents=new List<RecentPracticeEventRecord>(),
            NpcPreferenceDiscoveries=new List<NpcPreferenceDiscoveryEntry>()
        };
        return Normalize(migrated);
    }

    internal static string EncodeForGuestSnapshot(CodexSaveState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var normalized=Normalize(state);
        ClearPersonal(normalized);
        return Encode(normalized);
    }

    private static void ClearPersonal(CodexSaveState state)
    {
        state.Contributions.Clear();
        state.ResearchAwards.Clear();
        state.PracticeStates.Clear();
        state.RecentPracticeEvents.Clear();
    }

    internal static CodexSaveState Normalize(CodexSaveState state)
    {
        if(!IsValid(state))
            throw new InvalidOperationException("Invalid codex save state.");
        return NormalizeCore(state,includeContributions:true);
    }

    private static CodexSaveState NormalizeCore(CodexSaveState state,bool includeContributions)
    {
        return new CodexSaveState
        {
            Version=state.Version,
            Difficulty=state.Difficulty,
            Species=state.Species
                .OrderBy(entry=>entry.SpeciesId,StringComparer.Ordinal)
                .ThenBy(entry=>entry.SchemaId,StringComparer.Ordinal)
                .ThenBy(entry=>entry.SchemaVersion)
                .Select(entry=>new SpeciesKnowledgeEntry
                {
                    SpeciesId=entry.SpeciesId,
                    SchemaId=entry.SchemaId,
                    SchemaVersion=entry.SchemaVersion,
                    Level=entry.Level,
                    ObservedPloidies=entry.ObservedPloidies.Distinct().OrderBy(value=>value).ToList()
                }).ToList(),
            Traits=state.Traits
                .OrderBy(entry=>entry.SpeciesId,StringComparer.Ordinal)
                .ThenBy(entry=>entry.SchemaId,StringComparer.Ordinal)
                .ThenBy(entry=>entry.SchemaVersion)
                .ThenBy(entry=>entry.EffectId,StringComparer.Ordinal)
                .Select(entry=>new TraitKnowledgeEntry
                {
                    SpeciesId=entry.SpeciesId,
                    SchemaId=entry.SchemaId,
                    SchemaVersion=entry.SchemaVersion,
                    EffectId=entry.EffectId,
                    Level=entry.Level
                }).ToList(),
            Alleles=state.Alleles
                .OrderBy(entry=>entry.SpeciesId,StringComparer.Ordinal)
                .ThenBy(entry=>entry.SchemaId,StringComparer.Ordinal)
                .ThenBy(entry=>entry.SchemaVersion)
                .ThenBy(entry=>entry.LocusId,StringComparer.Ordinal)
                .ThenBy(entry=>entry.AlleleId,StringComparer.Ordinal)
                .Select(entry=>new AlleleKnowledgeEntry
                {
                    SpeciesId=entry.SpeciesId,
                    SchemaId=entry.SchemaId,
                    SchemaVersion=entry.SchemaVersion,
                    LocusId=entry.LocusId,
                    AlleleId=entry.AlleleId,
                    Level=entry.Level
                }).ToList(),
            Genotypes=state.Genotypes
                .OrderBy(entry=>entry.SpeciesId,StringComparer.Ordinal)
                .ThenBy(entry=>entry.SchemaId,StringComparer.Ordinal)
                .ThenBy(entry=>entry.SchemaVersion)
                .ThenBy(entry=>entry.GenotypeKey,StringComparer.Ordinal)
                .Select(entry=>new GenotypeKnowledgeEntry
                {
                    SpeciesId=entry.SpeciesId,
                    SchemaId=entry.SchemaId,
                    SchemaVersion=entry.SchemaVersion,
                    Ploidy=entry.Ploidy,
                    GenotypeKey=entry.GenotypeKey,
                    Level=entry.Level,
                    Genes=entry.Genes.OrderBy(gene=>gene.LocusId,StringComparer.Ordinal)
                        .Select(gene=>new GenotypeGeneEntry
                        {
                            LocusId=gene.LocusId,
                            Alleles=gene.Alleles.ToList()
                        }).ToList()
                }).ToList(),
            Detections=state.Detections
                .OrderBy(entry=>entry.MaterialId,StringComparer.Ordinal)
                .Select(entry=>new MaterialDetectionEntry
                {
                    MaterialId=entry.MaterialId,
                    SpeciesId=entry.SpeciesId,
                    SchemaId=entry.SchemaId,
                    SchemaVersion=entry.SchemaVersion,
                    GenotypeKey=entry.GenotypeKey,
                    Level=entry.Level
                }).ToList(),
            Contributions=includeContributions
                ?state.Contributions
                    .OrderBy(entry=>entry.EventId,StringComparer.Ordinal)
                    .Select(entry=>new ContributionRecord
                    {
                        EventId=entry.EventId,
                        PlayerId=entry.PlayerId,
                        Kind=entry.Kind,
                        ReferenceKey=entry.ReferenceKey,
                        GameDay=entry.GameDay
                    }).ToList()
                :new List<ContributionRecord>(),
            ResearchAwards=includeContributions
                ?state.ResearchAwards
                    .OrderBy(entry=>entry.AwardId,StringComparer.Ordinal)
                    .Select(entry=>new ResearchAwardRecord
                    {
                        AwardId=entry.AwardId,
                        PlayerId=entry.PlayerId,
                        Kind=entry.Kind,
                        FactKey=entry.FactKey,
                        GameDay=entry.GameDay,
                        RewardState=entry.RewardState
                    }).ToList()
                :new List<ResearchAwardRecord>(),
            PracticeStates=includeContributions
                ?state.PracticeStates
                    .OrderBy(entry=>entry.PlayerId,StringComparer.Ordinal)
                    .ThenBy(entry=>entry.GameDay)
                    .Select(entry=>new PracticeStateRecord
                    {
                        PlayerId=entry.PlayerId,
                        GameDay=entry.GameDay,
                        BaseAccumulated=entry.BaseAccumulated,
                        PendingUnits=entry.PendingUnits
                    }).ToList()
                :new List<PracticeStateRecord>(),
            RecentPracticeEvents=includeContributions
                ?state.RecentPracticeEvents
                    .OrderBy(entry=>entry.EventId,StringComparer.Ordinal)
                    .Select(entry=>new RecentPracticeEventRecord
                    {
                        EventId=entry.EventId,
                        PlayerId=entry.PlayerId,
                        GameDay=entry.GameDay
                    }).ToList()
                :new List<RecentPracticeEventRecord>(),
            NpcPreferenceDiscoveries=state.NpcPreferenceDiscoveries
                .OrderBy(entry=>entry.NpcId,StringComparer.Ordinal)
                .ThenBy(entry=>entry.EffectId,StringComparer.Ordinal)
                .Select(entry=>new NpcPreferenceDiscoveryEntry
                {
                    NpcId=entry.NpcId,
                    EffectId=entry.EffectId,
                    Evidence=entry.Evidence
                }).ToList()
        };
    }

    private static bool IsValid(CodexSaveState state)
    {
        if(state==null||state.Version!=CodexSaveState.CurrentVersion||
            state.Contributions==null||state.ResearchAwards==null||state.PracticeStates==null||
            state.RecentPracticeEvents==null||state.NpcPreferenceDiscoveries==null)return false;
        return IsValidCore(state,includeContributions:true);
    }

    private static bool IsValidCore(CodexSaveState state,bool includeContributions)
    {
        if(state==null||!Enum.IsDefined(typeof(ResearchDifficulty),state.Difficulty)||
            state.Species==null||state.Traits==null||state.Alleles==null||
            state.Genotypes==null||state.Detections==null||state.NpcPreferenceDiscoveries==null)return false;
        if(state.Species.Count>MaximumEntriesPerKind||state.Traits.Count>MaximumEntriesPerKind||
            state.Alleles.Count>MaximumEntriesPerKind||state.Genotypes.Count>MaximumEntriesPerKind||
            state.Detections.Count>MaximumEntriesPerKind)return false;
        if(state.NpcPreferenceDiscoveries.Count>MaximumNpcPreferenceDiscoveries)return false;
        var discoveryKeys=new HashSet<(string NpcId,string EffectId)>();
        foreach(var entry in state.NpcPreferenceDiscoveries)
        {
            if(entry==null||!NoExtra(entry.Additional)||!ValidId(entry.NpcId)||!ValidId(entry.EffectId)||
                entry.Evidence is not (NpcPreferenceDiscoveryEvidence.HighMatch or
                    NpcPreferenceDiscoveryEvidence.SevereMismatch)||
                !discoveryKeys.Add((entry.NpcId,entry.EffectId)))return false;
        }
        var speciesKeys=new HashSet<(string,string,int)>();
        foreach(var entry in state.Species)
        {
            if(entry==null||!NoExtra(entry.Additional)||!ValidId(entry.SpeciesId)||!ValidId(entry.SchemaId)||
                entry.SchemaVersion<=0||!ValidStoredLevel(entry.Level)||entry.ObservedPloidies==null||
                entry.ObservedPloidies.Count>64||entry.ObservedPloidies.Any(value=>value<=0)||
                !speciesKeys.Add((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion)))return false;
        }
        var traitKeys=new HashSet<(string,string,int,string)>();
        foreach(var entry in state.Traits)
        {
            if(entry==null||!NoExtra(entry.Additional)||!ValidId(entry.SpeciesId)||!ValidId(entry.SchemaId)||
                entry.SchemaVersion<=0||!ValidId(entry.EffectId)||!ValidStoredLevel(entry.Level)||
                !traitKeys.Add((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion,entry.EffectId)))return false;
        }
        var alleleKeys=new HashSet<(string,string,int,string,string)>();
        foreach(var entry in state.Alleles)
        {
            if(entry==null||!NoExtra(entry.Additional)||!ValidId(entry.SpeciesId)||!ValidId(entry.SchemaId)||
                entry.SchemaVersion<=0||!ValidId(entry.LocusId)||!ValidId(entry.AlleleId)||
                !ValidStoredLevel(entry.Level)||
                !alleleKeys.Add((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion,entry.LocusId,entry.AlleleId)))
                return false;
        }
        var genotypeKeys=new HashSet<(string,string,int,string)>();
        foreach(var entry in state.Genotypes)
        {
            if(entry==null||!NoExtra(entry.Additional)||!ValidId(entry.SpeciesId)||!ValidId(entry.SchemaId)||
                entry.SchemaVersion<=0||entry.Ploidy<=0||!ValidId(entry.GenotypeKey)||
                !ValidStoredLevel(entry.Level)||entry.Genes==null||entry.Genes.Count>64||
                !genotypeKeys.Add((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion,entry.GenotypeKey)))
                return false;
            var loci=new HashSet<string>(StringComparer.Ordinal);
            foreach(var gene in entry.Genes)
            {
                if(gene==null||!NoExtra(gene.Additional)||!ValidId(gene.LocusId)||!loci.Add(gene.LocusId)||
                    gene.Alleles==null||gene.Alleles.Count==0||gene.Alleles.Count>16||
                    gene.Alleles.Any(allele=>!ValidId(allele)))return false;
            }
        }
        var detectionKeys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in state.Detections)
        {
            if(entry==null||!NoExtra(entry.Additional)||!ValidId(entry.MaterialId)||!ValidId(entry.SpeciesId)||
                !ValidId(entry.SchemaId)||entry.SchemaVersion<=0||!ValidId(entry.GenotypeKey)||
                !ValidStoredLevel(entry.Level)||!detectionKeys.Add(entry.MaterialId))return false;
        }
        if(!includeContributions)return true;
        if(state.Contributions==null||state.Contributions.Count>MaximumContributions)return false;
        var eventIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in state.Contributions)
        {
            if(entry==null||!NoExtra(entry.Additional)||!ContributionIdentity.ValidToken(entry.EventId)||
                !ContributionIdentity.ValidToken(entry.PlayerId)||
                !Enum.IsDefined(typeof(ContributionKind),entry.Kind)||
                !ContributionIdentity.ValidToken(entry.ReferenceKey)||entry.GameDay<0||
                !eventIds.Add(entry.EventId))return false;
        }
        if(state.ResearchAwards==null||state.PracticeStates==null||state.RecentPracticeEvents==null||
            state.ResearchAwards.Count>MaximumResearchAwards||
            state.PracticeStates.Count>MaximumPracticeStates||
            state.RecentPracticeEvents.Count>MaximumRecentPracticeEvents)return false;
        var awardIds=new HashSet<string>(StringComparer.Ordinal);
        var researchFacts=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in state.ResearchAwards)
        {
            if(entry==null||!NoExtra(entry.Additional)||!ContributionIdentity.ValidToken(entry.AwardId)||
                !ContributionIdentity.ValidToken(entry.PlayerId)||
                !Enum.IsDefined(typeof(ResearchKind),entry.Kind)||
                !ContributionIdentity.ValidToken(entry.FactKey)||entry.GameDay<0||
                !Enum.IsDefined(typeof(ResearchRewardState),entry.RewardState)||
                !awardIds.Add(entry.AwardId)||
                !researchFacts.Add(((int)entry.Kind).ToString(CultureInfo.InvariantCulture)+"|"+entry.FactKey))
                return false;
        }
        var practiceKeys=new HashSet<(string,int)>();
        foreach(var entry in state.PracticeStates)
        {
            if(entry==null||!NoExtra(entry.Additional)||!ContributionIdentity.ValidToken(entry.PlayerId)||
                entry.GameDay<0||entry.BaseAccumulated<0||entry.BaseAccumulated>MaximumStoredPracticeBase||
                entry.PendingUnits<0||entry.PendingUnits>=PracticeUnitScale||
                !practiceKeys.Add((entry.PlayerId,entry.GameDay)))return false;
        }
        var practiceEventIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in state.RecentPracticeEvents)
        {
            if(entry==null||!NoExtra(entry.Additional)||!ContributionIdentity.ValidToken(entry.EventId)||
                !ContributionIdentity.ValidToken(entry.PlayerId)||entry.GameDay<0||
                !practiceEventIds.Add(entry.EventId))return false;
        }
        return true;
    }

    private static bool ValidId(string? value)=>!string.IsNullOrWhiteSpace(value);

    private static bool ValidStoredLevel(KnowledgeLevel level)=>
        Enum.IsDefined(typeof(KnowledgeLevel),level)&&level!=KnowledgeLevel.Unknown;

    private static bool NoExtra(Dictionary<string,JsonElement>? additional)=>
        additional==null||additional.Count==0;
}
