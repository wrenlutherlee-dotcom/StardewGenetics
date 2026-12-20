using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace StardewGenetics.Base;

/// <summary>科研贡献类别：仅标识贡献来源结构，不携带经验数值、等级或结算状态。</summary>
internal enum ContributionKind
{
    Discovery=0,
    Observation=1,
    Detection=2,
    Breeding=3,
    Experiment=4,
    Commission=5
}

/// <summary>个人科研贡献记录：仅引用农场共享知识事实或稳定事件，不复制基因型或任何经验数值。</summary>
internal sealed class ContributionRecord
{
    public string EventId {get;set;}="";
    public string PlayerId {get;set;}="";
    public ContributionKind Kind {get;set;}
    public string ReferenceKey {get;set;}="";
    public int GameDay {get;set;}

    [JsonExtensionData]
    public Dictionary<string,JsonElement>? Additional {get;set;}
}

/// <summary>贡献写入结果：新增、重复事件去重、非法输入、数量上限或总编码长度上限。</summary>
internal enum ContributionOutcome
{
    Added,
    Duplicate,
    Invalid,
    LimitReached,
    CapacityExceeded
}

/// <summary>科研贡献稳定事件标识与事实引用键生成：确定性、带长度前缀避免歧义，不包含知识或基因组副本。</summary>
internal static class ContributionIdentity
{
    internal const int MaximumTokenLength=512;

    internal static bool ValidToken(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>MaximumTokenLength||
            value.Trim().Length!=value.Length)return false;
        foreach(char c in value)
        {
            if(char.IsControl(c)||char.IsWhiteSpace(c))return false;
        }
        return true;
    }

    internal static string CreateReference(string kind,params string[] parts)
    {
        if(!ValidToken(kind))throw new ArgumentException("Invalid fact reference kind.",nameof(kind));
        ArgumentNullException.ThrowIfNull(parts);
        var builder=new StringBuilder(kind);
        foreach(var part in parts)
        {
            if(part==null)throw new ArgumentException("Fact reference part required.",nameof(parts));
            builder.Append('|').Append(part.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(part);
        }
        return builder.ToString();
    }

    internal static string SpeciesReference(string speciesId,string schemaId,int schemaVersion)=>
        CreateReference("species",speciesId,schemaId,schemaVersion.ToString(CultureInfo.InvariantCulture));

    internal static string TraitReference(string speciesId,string schemaId,int schemaVersion,string effectId)=>
        CreateReference("trait",speciesId,schemaId,schemaVersion.ToString(CultureInfo.InvariantCulture),effectId);

    internal static string AlleleReference(string speciesId,string schemaId,int schemaVersion,string locusId,string alleleId)=>
        CreateReference("allele",speciesId,schemaId,schemaVersion.ToString(CultureInfo.InvariantCulture),locusId,alleleId);

    internal static string GenotypeReference(string speciesId,string schemaId,int schemaVersion,string genotypeKey)=>
        CreateReference("genotype",speciesId,schemaId,schemaVersion.ToString(CultureInfo.InvariantCulture),genotypeKey);

    internal static string DetectionReference(string materialId)=>CreateReference("detection",materialId);

    internal static string MutationReference(string speciesId,string schemaId,int schemaVersion,
        string triggerId,string mutationRuleId,string locusId,string fromAllele,string toAllele)=>CreateReference(
            "mutation",speciesId,schemaId,schemaVersion.ToString(CultureInfo.InvariantCulture),triggerId,
            mutationRuleId,locusId,fromAllele,toAllele);

    internal static string CrossSpeciesReference(string firstSpeciesId,string secondSpeciesId)
    {
        if(string.IsNullOrWhiteSpace(firstSpeciesId)||string.IsNullOrWhiteSpace(secondSpeciesId))
            throw new ArgumentException("Canonical parent species pair required.");
        string first=firstSpeciesId,second=secondSpeciesId;
        if(string.CompareOrdinal(first,second)>0)(first,second)=(second,first);
        return CreateReference("cross_species",first,second);
    }

    internal static string StableVarietyReference(string speciesId,string schemaId,int schemaVersion,
        string genotypeKey)=>CreateReference("stable_variety",speciesId,schemaId,
            schemaVersion.ToString(CultureInfo.InvariantCulture),genotypeKey);

    internal static string CreateEventId(ContributionKind kind,string playerId,string referenceKey,string? discriminator=null)
    {
        if(!Enum.IsDefined(typeof(ContributionKind),kind)||!ValidToken(playerId)||!ValidToken(referenceKey))
            throw new ArgumentException("Invalid contribution identity input.");
        string extra=string.IsNullOrEmpty(discriminator)?"":discriminator;
        if(extra.Length>0&&!ValidToken(extra))
            throw new ArgumentException("Invalid contribution discriminator.",nameof(discriminator));
        var builder=new StringBuilder("sg-contribution-event-v1");
        AppendPart(builder,kind.ToString());
        AppendPart(builder,playerId);
        AppendPart(builder,referenceKey);
        AppendPart(builder,extra);
        var hash=SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return "sgce1-"+Convert.ToHexString(hash).ToLowerInvariant();
    }

    private static void AppendPart(StringBuilder builder,string value)=>
        builder.Append('|').Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value);
}

/// <summary>个人贡献记录基础操作：按稳定事件标识去重并限制记录数量，不计算或保存经验。</summary>
internal static class ContributionLedger
{
    internal static ContributionOutcome Record(CodexSaveState? state,string? playerId,ContributionKind kind,
        string? referenceKey,int gameDay,string? eventDiscriminator,out ContributionRecord? record)
    {
        record=null;
        if(state==null||state.Version!=CodexSaveState.CurrentVersion||state.Contributions==null||
            !Enum.IsDefined(typeof(ContributionKind),kind)||!ContributionIdentity.ValidToken(playerId)||
            !ContributionIdentity.ValidToken(referenceKey)||gameDay<0||
            (!string.IsNullOrEmpty(eventDiscriminator)&&!ContributionIdentity.ValidToken(eventDiscriminator)))
            return ContributionOutcome.Invalid;
        string eventId=ContributionIdentity.CreateEventId(kind,playerId!,referenceKey!,eventDiscriminator);
        if(state.Contributions.Any(item=>item!=null&&
            string.Equals(item.EventId,eventId,StringComparison.Ordinal)))
            return ContributionOutcome.Duplicate;
        if(state.Contributions.Count>=CodexSaveStateCodec.MaximumContributions)
            return ContributionOutcome.LimitReached;
        var candidate=new ContributionRecord
        {
            EventId=eventId,
            PlayerId=playerId!,
            Kind=kind,
            ReferenceKey=referenceKey!,
            GameDay=gameDay
        };
        var trial=new CodexSaveState
        {
            Version=state.Version,
            Difficulty=state.Difficulty,
            Species=state.Species,
            Traits=state.Traits,
            Alleles=state.Alleles,
            Genotypes=state.Genotypes,
            Detections=state.Detections,
            Contributions=new List<ContributionRecord>(state.Contributions){candidate},
            ResearchAwards=state.ResearchAwards,
            PracticeStates=state.PracticeStates,
            RecentPracticeEvents=state.RecentPracticeEvents,
            NpcPreferenceDiscoveries=state.NpcPreferenceDiscoveries
        };
        var status=CodexSaveStateCodec.TryEncode(trial,out _);
        if(status==CodexEncodeStatus.SizeLimitExceeded)return ContributionOutcome.CapacityExceeded;
        if(status!=CodexEncodeStatus.Ok)return ContributionOutcome.Invalid;
        state.Contributions.Add(candidate);
        record=candidate;
        return ContributionOutcome.Added;
    }
}
