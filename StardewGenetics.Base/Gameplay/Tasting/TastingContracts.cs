using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>B7.2 品鉴契约版本、容量与序列化限制常量。</summary>
internal static class TastingContract
{
    internal const int SaveSchemaVersion=1;
    internal const string SaveDataKey="genetics-tasting-v1";
    internal const int StackFingerprintVersion=1;
    internal const int KnowledgeSchemaVersion=1;
    internal const int DefaultMaxRecordsPerPlayer=16384;
    internal const int HardMaxRecordsPerPlayer=32768;
    internal const int SharedKnowledgeCapacity=4096;
    internal const int MaximumPlayers=256;
    internal const int MaximumSensoryEntriesPerKnowledge=64;
    internal const int MaximumJsonLength=12_000_000;
    internal const int MaximumSharedKnowledgeJsonLength=2_000_000;
    internal const int MaximumPlayerRecordsJsonLength=8_000_000;
    internal const int MaxEffectIdLength=128;
    internal const int MaxDisplayNameLength=128;
    internal const int MaxPlayerIdLength=20;
    internal const string MaterialBindingKey="StardewGenetics.Host/material";
    internal const string CarrierBindingKey="StardewGenetics.Host/inheritanceCarrier";
}

/// <summary>品鉴主体类别；B7.2 仅支持原材料，加工产品留待 B7.3-C。</summary>
internal enum TastingSubjectKind
{
    RawMaterial=0
}

/// <summary>合法感官描述强度档位；共享知识仅保存档位，不保存精确表型数值。</summary>
internal enum SensoryBand
{
    None=0,
    Subtle=1,
    Moderate=2,
    Strong=3,
    Intense=4
}

/// <summary>鲜食品鉴结论档位；None 表示不可合法评价，不伪造结论。</summary>
internal enum TastingConclusion
{
    None=0,
    Unsuitable=1,
    Ordinary=2,
    Good=3,
    Excellent=4,
    Outstanding=5
}

/// <summary>品鉴记录写入结果状态；区分首次记录、重复、容量不足、输入不可信与持久化不可用。</summary>
internal enum TastingOutcomeStatus
{
    RecordedFirstTime=0,
    Duplicate=1,
    CapacityExceeded=2,
    UntrustedInput=3,
    PersistenceUnavailable=4,
    Invalid=5
}

/// <summary>品鉴存档加载结果状态。</summary>
internal enum TastingLoadStatus
{
    Fresh=0,
    Loaded=1,
    Invalid=2,
    ReadFailed=3
}

/// <summary>合法感官观察（仅效果 ID 与粗粒度强度档位）。</summary>
internal sealed record SensoryObservation(string EffectId,SensoryBand Band);

/// <summary>农场共享感官知识条目；仅包含合法感官观察与必要鲜食品鉴结论，不含基因组/材料身份/精确数值。</summary>
internal sealed record TastingKnowledge(
    string KnowledgeId,
    IReadOnlyList<SensoryObservation> Observations,
    TastingConclusion Conclusion);

/// <summary>个人首次品鉴记录；按玩家与堆叠等价指纹区分，引用共享知识。</summary>
internal sealed record TastingRecord(
    int FingerprintVersion,
    string StackFingerprint,
    int FirstTastedDay,
    string KnowledgeId);

/// <summary>按稳定玩家身份隔离的个人品鉴状态；记录列表仅通过账本追加，避免每次食用复制全部历史。</summary>
internal sealed class PlayerTastingState
{
    private readonly List<TastingRecord> records;
    private readonly Dictionary<(int FingerprintVersion,string StackFingerprint),TastingRecord> recordByKey;

    internal PlayerTastingState(string playerId,IEnumerable<TastingRecord>? records)
    {
        PlayerId=playerId??string.Empty;
        this.records=new List<TastingRecord>(records??Array.Empty<TastingRecord>());
        recordByKey=new Dictionary<(int,string),TastingRecord>();
        foreach(var record in this.records)
        {
            if(record!=null)
                recordByKey[(record.FingerprintVersion,record.StackFingerprint)]=record;
        }
    }

    internal string PlayerId {get;}
    internal IReadOnlyList<TastingRecord> Records=>records;
    internal int RecordCount=>records.Count;
    internal long SerializedRecordElementsChars {get;set;}
    internal long SerializedPlayerJsonLength {get;set;}

    internal bool TryGetRecord(int fingerprintVersion,string stackFingerprint,out TastingRecord? record)=>
        recordByKey.TryGetValue((fingerprintVersion,stackFingerprint),out record);

    internal bool TryAppendRecord(TastingRecord record)
    {
        var key=(record.FingerprintVersion,record.StackFingerprint);
        if(recordByKey.ContainsKey(key))return false;
        records.Add(record);
        try
        {
            recordByKey.Add(key,record);
        }
        catch
        {
            records.RemoveAt(records.Count-1);
            throw;
        }
        return true;
    }

    internal void RemoveLastRecord(TastingRecord record)
    {
        if(records.Count==0||!ReferenceEquals(records[records.Count-1],record))return;
        records.RemoveAt(records.Count-1);
        recordByKey.Remove((record.FingerprintVersion,record.StackFingerprint));
    }
}

/// <summary>genetics-tasting-v1 持久化根状态；个人记录与农场共享感官知识分离且引用一致。</summary>
internal sealed class TastingSaveState
{
    internal int Version {get;set;}=TastingContract.SaveSchemaVersion;
    internal List<TastingKnowledge> SharedKnowledge {get;set;}=new();
    internal List<PlayerTastingState> Players {get;set;}=new();
    internal TastingStateIndex? Index {get;set;}
}

/// <summary>品鉴记录写入结果；Candidate 仅在成功时为完整一致的新状态，失败时不修改当前状态。</summary>
internal sealed record TastingMutationResult(
    TastingOutcomeStatus Status,
    TastingSaveState? Candidate=null,
    string? KnowledgeId=null,
    IReadOnlyList<SensoryObservation>? Observations=null,
    TastingConclusion Conclusion=TastingConclusion.None,
    bool AddedSharedKnowledge=false,
    string? Error=null);

/// <summary>确定性共享感官知识指纹；相同合法感官观察与结论生成相同 KnowledgeId。</summary>
internal static class TastingKnowledgeFingerprint
{
    internal static string Compute(IReadOnlyList<SensoryObservation>? observations,TastingConclusion conclusion)
    {
        if(observations==null)throw new ArgumentNullException(nameof(observations));
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            writer.WriteString("Schema","stardew-genetics-tasting-knowledge-v1");
            writer.WriteStartArray("Sensory");
            foreach(var observation in observations.OrderBy(item=>item.EffectId,StringComparer.Ordinal))
            {
                writer.WriteStartObject();
                writer.WriteString("EffectId",observation.EffectId);
                writer.WriteNumber("Band",(int)observation.Band);
                writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteNumber("Conclusion",(int)conclusion);
            writer.WriteEndObject();
        }
        return Convert.ToHexString(SHA256.HashData(stream.ToArray()));
    }
}

/// <summary>品鉴感官知识可见性策略：实际品鉴获得的合法感官知识在四档难度均可展示，不修改全局 GeneticsVisibility。</summary>
internal static class TastingKnowledgeVisibility
{
    internal static bool CanShowSensoryKnowledge(ResearchDifficulty difficulty)=>
        Enum.IsDefined(typeof(ResearchDifficulty),difficulty);
}

/// <summary>品鉴写入权威判定：仅单人/主机本地玩家可写入，客机只读不写入。</summary>
internal static class TastingAuthority
{
    internal static bool CanWriteHostRecord(bool isMainPlayer,bool isLocalPlayer,bool matchesGamePlayer,
        HostMultiplayerRole role)=>isMainPlayer&&isLocalPlayer&&matchesGamePlayer&&
            role is HostMultiplayerRole.SinglePlayer or HostMultiplayerRole.Host;
}

/// <summary>食用观测目标判定：仅当前主机本地玩家（主屏）是品鉴事件关联对象，其他 Farmer 事件被忽略。</summary>
internal static class TastingEatingAuthority
{
    internal static bool IsObservedFarmer(bool worldReady,bool mainPlayer,bool localPlayer,
        bool sameAsGamePlayer)=>worldReady&&mainPlayer&&localPlayer&&sameAsGamePlayer;
}

/// <summary>品鉴反馈本地化文本生成；仅使用合法感官观察与鲜食结论，不调用外部 AI。</summary>
internal static class TastingFeedbackFormatter
{
    internal static string Format(string? itemDisplayName,IReadOnlyList<SensoryObservation>? observations,
        TastingConclusion conclusion,Func<string,string?>? translate,bool firstTime=true)
    {
        string Resolve(string key)=>translate?.Invoke(key) is { Length: > 0 } value?value:key;
        string FormatKey(string key,string fallback,params object?[] args)
        {
            string template=translate?.Invoke(key) is { Length: > 0 } value?value:fallback;
            try{return string.Format(CultureInfo.InvariantCulture,template,args);}
            catch(FormatException){return template;}
        }
        string name=string.IsNullOrWhiteSpace(itemDisplayName)?Resolve("tasting.feedback.unknown-item"):
            itemDisplayName.Trim();
        if(name.Length>TastingContract.MaxDisplayNameLength)
            name=name[..TastingContract.MaxDisplayNameLength];
        var lines=new List<string>
        {
            firstTime
                ?FormatKey("tasting.feedback.title","First tasting: {0}",name)
                :FormatKey("tasting.feedback.repeat-title","Tasting notes: {0}",name)
        };
        if(observations==null||observations.Count==0)
        {
            lines.Add(Resolve("tasting.sensory.none"));
        }
        else
        {
            foreach(var observation in observations.OrderBy(item=>item.EffectId,StringComparer.Ordinal))
            {
                string shortId=ShortEffectId(observation.EffectId);
                string bandKey=BandKey(observation.Band);
                string specificKey="tasting.sensory."+shortId+"."+bandKey;
                string? specific=translate?.Invoke(specificKey);
                if(!string.IsNullOrWhiteSpace(specific)&&!string.Equals(specific,specificKey,StringComparison.Ordinal))
                {
                    lines.Add(specific);
                    continue;
                }
                string effectLabel=translate?.Invoke("trait.effect."+shortId) is { Length: > 0 } label
                    ?label:shortId.Replace('_',' ');
                string bandLabel=translate?.Invoke("tasting.band."+bandKey) is { Length: > 0 } band
                    ?band:bandKey;
                lines.Add(FormatKey("tasting.sensory.generic","{0}: {1}",effectLabel,bandLabel));
            }
        }
        if(conclusion!=TastingConclusion.None)
        {
            string gradeKey="evaluation.grade."+GradeSuffix(conclusion);
            string? grade=translate?.Invoke(gradeKey);
            if(string.IsNullOrWhiteSpace(grade)||string.Equals(grade,gradeKey,StringComparison.Ordinal))
                grade=ConclusionFallback(conclusion);
            lines.Add(FormatKey("tasting.conclusion.grade","Fresh tasting conclusion: {0}",grade));
        }
        return string.Join("\n",lines);
    }

    private static string ShortEffectId(string effectId)
    {
        if(string.IsNullOrWhiteSpace(effectId))return string.Empty;
        int index=effectId.LastIndexOf('.');
        string shortId=index>=0&&index+1<effectId.Length?effectId[(index+1)..]:effectId;
        return shortId.Length>TastingContract.MaxEffectIdLength
            ?shortId[..TastingContract.MaxEffectIdLength]:shortId;
    }

    private static string BandKey(SensoryBand band)=>band switch
    {
        SensoryBand.None=>"none",
        SensoryBand.Subtle=>"subtle",
        SensoryBand.Moderate=>"moderate",
        SensoryBand.Strong=>"strong",
        SensoryBand.Intense=>"intense",
        _=>"none"
    };

    private static string GradeSuffix(TastingConclusion conclusion)=>conclusion switch
    {
        TastingConclusion.Unsuitable=>"unsuitable",
        TastingConclusion.Ordinary=>"ordinary",
        TastingConclusion.Good=>"good",
        TastingConclusion.Excellent=>"excellent",
        TastingConclusion.Outstanding=>"outstanding",
        _=>"ordinary"
    };

    private static string ConclusionFallback(TastingConclusion conclusion)=>conclusion switch
    {
        TastingConclusion.Unsuitable=>"Unsuitable",
        TastingConclusion.Ordinary=>"Ordinary",
        TastingConclusion.Good=>"Good",
        TastingConclusion.Excellent=>"Excellent",
        TastingConclusion.Outstanding=>"Outstanding",
        _=>string.Empty
    };
}
