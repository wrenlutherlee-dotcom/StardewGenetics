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
}

/// <summary>已发现并观察的性状/效果条目。</summary>
internal sealed class TraitKnowledgeEntry
{
    public string SpeciesId {get;set;}="";
    public string SchemaId {get;set;}="";
    public int SchemaVersion {get;set;}
    public string EffectId {get;set;}="";
    public KnowledgeLevel Level {get;set;}=KnowledgeLevel.Observed;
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
}

/// <summary>已掌握基因型中的单个位点等位基因列表。</summary>
internal sealed class GenotypeGeneEntry
{
    public string LocusId {get;set;}="";
    public List<string> Alleles {get;set;}=new();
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
}

/// <summary>Base 存档玩法状态：农场共享遗传图鉴知识及主机权威科研难度。</summary>
internal sealed class CodexSaveState
{
    internal const int CurrentVersion=1;

    public int Version {get;set;}=CurrentVersion;
    public ResearchDifficulty Difficulty {get;set;}=ResearchDifficulty.Normal;
    public List<SpeciesKnowledgeEntry> Species {get;set;}=new();
    public List<TraitKnowledgeEntry> Traits {get;set;}=new();
    public List<AlleleKnowledgeEntry> Alleles {get;set;}=new();
    public List<GenotypeKnowledgeEntry> Genotypes {get;set;}=new();
    public List<MaterialDetectionEntry> Detections {get;set;}=new();
}

/// <summary>图鉴存档状态编解码：严格校验版本与结构，失败拒绝而不静默重置原文。</summary>
internal static class CodexSaveStateCodec
{
    internal const int MaximumJsonLength=1_000_000;
    internal const int MaximumEntriesPerKind=10_000;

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
    }

    internal static string Encode(CodexSaveState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        var normalized=Normalize(state);
        return JsonSerializer.Serialize(new SaveDto
        {
            Version=normalized.Version,
            Difficulty=normalized.Difficulty,
            Species=normalized.Species,
            Traits=normalized.Traits,
            Alleles=normalized.Alleles,
            Genotypes=normalized.Genotypes,
            Detections=normalized.Detections
        },Options);
    }

    internal static bool TryDecode(string? json,out CodexSaveState? state)
    {
        state=null;
        if(string.IsNullOrWhiteSpace(json)||json.Length>MaximumJsonLength)return false;
        SaveDto? dto;
        try
        {
            dto=JsonSerializer.Deserialize<SaveDto>(json,Options);
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        if(dto==null||dto.Version!=CodexSaveState.CurrentVersion||
            !Enum.IsDefined(typeof(ResearchDifficulty),dto.Difficulty)||
            dto.Species==null||dto.Traits==null||dto.Alleles==null||dto.Genotypes==null||dto.Detections==null)
            return false;
        var candidate=new CodexSaveState
        {
            Version=dto.Version,
            Difficulty=dto.Difficulty,
            Species=dto.Species,
            Traits=dto.Traits,
            Alleles=dto.Alleles,
            Genotypes=dto.Genotypes,
            Detections=dto.Detections
        };
        if(!IsValid(candidate))return false;
        state=Normalize(candidate);
        return true;
    }

    internal static CodexSaveState Normalize(CodexSaveState state)
    {
        if(!IsValid(state))
            throw new InvalidOperationException("Invalid codex save state.");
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
                }).ToList()
        };
    }

    private static bool IsValid(CodexSaveState state)
    {
        if(state==null||state.Version!=CodexSaveState.CurrentVersion||
            !Enum.IsDefined(typeof(ResearchDifficulty),state.Difficulty)||
            state.Species==null||state.Traits==null||state.Alleles==null||
            state.Genotypes==null||state.Detections==null)return false;
        if(state.Species.Count>MaximumEntriesPerKind||state.Traits.Count>MaximumEntriesPerKind||
            state.Alleles.Count>MaximumEntriesPerKind||state.Genotypes.Count>MaximumEntriesPerKind||
            state.Detections.Count>MaximumEntriesPerKind)return false;
        var speciesKeys=new HashSet<(string,string,int)>();
        foreach(var entry in state.Species)
        {
            if(entry==null||!ValidId(entry.SpeciesId)||!ValidId(entry.SchemaId)||entry.SchemaVersion<=0||
                !ValidStoredLevel(entry.Level)||entry.ObservedPloidies==null||
                entry.ObservedPloidies.Count>64||entry.ObservedPloidies.Any(value=>value<=0)||
                !speciesKeys.Add((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion)))return false;
        }
        var traitKeys=new HashSet<(string,string,int,string)>();
        foreach(var entry in state.Traits)
        {
            if(entry==null||!ValidId(entry.SpeciesId)||!ValidId(entry.SchemaId)||entry.SchemaVersion<=0||
                !ValidId(entry.EffectId)||!ValidStoredLevel(entry.Level)||
                !traitKeys.Add((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion,entry.EffectId)))return false;
        }
        var alleleKeys=new HashSet<(string,string,int,string,string)>();
        foreach(var entry in state.Alleles)
        {
            if(entry==null||!ValidId(entry.SpeciesId)||!ValidId(entry.SchemaId)||entry.SchemaVersion<=0||
                !ValidId(entry.LocusId)||!ValidId(entry.AlleleId)||!ValidStoredLevel(entry.Level)||
                !alleleKeys.Add((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion,entry.LocusId,entry.AlleleId)))
                return false;
        }
        var genotypeKeys=new HashSet<(string,string,int,string)>();
        foreach(var entry in state.Genotypes)
        {
            if(entry==null||!ValidId(entry.SpeciesId)||!ValidId(entry.SchemaId)||entry.SchemaVersion<=0||
                entry.Ploidy<=0||!ValidId(entry.GenotypeKey)||!ValidStoredLevel(entry.Level)||
                entry.Genes==null||entry.Genes.Count>64||
                !genotypeKeys.Add((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion,entry.GenotypeKey)))
                return false;
            var loci=new HashSet<string>(StringComparer.Ordinal);
            foreach(var gene in entry.Genes)
            {
                if(gene==null||!ValidId(gene.LocusId)||!loci.Add(gene.LocusId)||
                    gene.Alleles==null||gene.Alleles.Count==0||gene.Alleles.Count>16||
                    gene.Alleles.Any(allele=>!ValidId(allele)))return false;
            }
        }
        var detectionKeys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in state.Detections)
        {
            if(entry==null||!ValidId(entry.MaterialId)||!ValidId(entry.SpeciesId)||!ValidId(entry.SchemaId)||
                entry.SchemaVersion<=0||!ValidId(entry.GenotypeKey)||!ValidStoredLevel(entry.Level)||
                !detectionKeys.Add(entry.MaterialId))return false;
        }
        return true;
    }

    private static bool ValidId(string? value)=>!string.IsNullOrWhiteSpace(value);

    private static bool ValidStoredLevel(KnowledgeLevel level)=>
        Enum.IsDefined(typeof(KnowledgeLevel),level)&&level!=KnowledgeLevel.Unknown;
}
