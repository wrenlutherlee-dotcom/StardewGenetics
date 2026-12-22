using StardewGenetics.Core.Api;
using StardewGenetics.Core.History;

namespace StardewGenetics.Base;

/// <summary>图鉴会话权威角色：无、本机/主机权威或客机只读。</summary>
internal enum CodexSessionRole
{
    None,
    Host,
    Guest
}

/// <summary>图鉴状态写入结果；CapacityExceeded 表示贡献数量或总编码长度已达边界且状态未被修改。</summary>
internal enum CodexMutationResult
{
    Applied,
    NoChange,
    DeniedGuestReadOnly,
    DeniedUnavailable,
    Invalid,
    CapacityExceeded
}

/// <summary>主机向客机同步的只读图鉴状态快照消息；包含数据版本、会话标识、修订与状态编码。</summary>
internal sealed record CodexSyncMessage
{
    /// <summary>创建空的同步消息以支持序列化。</summary>
    public CodexSyncMessage(){}

    /// <summary>同步协议版本。</summary>
    public int Version {get;set;}=CodexSession.SyncProtocolVersion;

    /// <summary>主机存档会话标识；客机仅接受同一会话内的递增快照。</summary>
    public string SessionId {get;set;}="";

    /// <summary>主机共享状态修订号。</summary>
    public long Revision {get;set;}

    /// <summary>经 CodexSaveStateCodec 编码的只读共享知识 v2 状态 JSON（不含个人贡献）。</summary>
    public string StateJson {get;set;}="";
}

/// <summary>客机向主机发送的只读同步请求；不携带任何写入或发现伪造数据。</summary>
internal sealed class CodexSyncRequest
{
    /// <summary>创建空的同步请求以支持序列化。</summary>
    public CodexSyncRequest(){}

    /// <summary>同步协议版本。</summary>
    public int Version {get;set;}=CodexSession.SyncProtocolVersion;
}

/// <summary>
/// Base 存档级图鉴知识会话：主机权威写入与持久化，客机只读接收主机快照；
/// 难度切换不删除知识，所有写入（含个人贡献基础记录）受权威角色与可写状态约束。
/// </summary>
internal sealed class CodexSession
{
    internal const int SyncProtocolVersion=2;
    private const int MaximumStateJsonLength=CodexSaveStateCodec.MaximumJsonLength;

    internal CodexSessionRole Role {get;private set;}
    internal CodexSaveState? State {get;private set;}
    internal bool IsWritable {get;private set;}
    internal bool IsSynchronized {get;private set;}
    internal bool RuntimeWriteSuspended {get;private set;}
    internal string? SessionId {get;private set;}
    internal long Revision {get;private set;}

    internal bool HasState=>State!=null&&Role!=CodexSessionRole.None;
    internal bool IsGuestReadOnly=>Role==CodexSessionRole.Guest;
    internal bool IsHostAuthoritative=>Role==CodexSessionRole.Host;
    internal bool CanWriteSharedState=>Role==CodexSessionRole.Host&&State!=null&&IsWritable&&!RuntimeWriteSuspended;

    /// <summary>运行时暂停/恢复本机写入（用于多人模式暂停写入），不改变存档原可写状态。</summary>
    internal void SetRuntimeWriteSuspended(bool suspended)=>RuntimeWriteSuspended=suspended;

    internal void LoadHost(CodexSaveState state,bool writable,string sessionId)
    {
        ArgumentNullException.ThrowIfNull(state);
        if(string.IsNullOrWhiteSpace(sessionId))
            throw new ArgumentException("Session ID required.",nameof(sessionId));
        State=state;
        Role=CodexSessionRole.Host;
        IsWritable=writable;
        IsSynchronized=true;
        RuntimeWriteSuspended=false;
        SessionId=sessionId;
        Revision=1;
    }

    internal void LoadGuest()
    {
        State=null;
        Role=CodexSessionRole.Guest;
        IsWritable=false;
        IsSynchronized=false;
        RuntimeWriteSuspended=false;
        SessionId=null;
        Revision=0;
    }

    internal void Close()
    {
        State=null;
        Role=CodexSessionRole.None;
        IsWritable=false;
        IsSynchronized=false;
        RuntimeWriteSuspended=false;
        SessionId=null;
        Revision=0;
    }

    internal CodexMutationResult SetDifficulty(ResearchDifficulty difficulty)
    {
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        if(!Enum.IsDefined(typeof(ResearchDifficulty),difficulty))return CodexMutationResult.Invalid;
        if(State.Difficulty==difficulty)return CodexMutationResult.NoChange;
        State.Difficulty=difficulty;
        Revision++;
        return CodexMutationResult.Applied;
    }

    internal CodexMutationResult ObserveMaterial(TrackedMaterial? material,ObserveMode mode,
        GeneticsCatalog? catalog,IGeneticsQuery? query)=>ObserveMaterialTracked(material,mode,catalog,query,out _);

    /// <summary>与 ObserveMaterial 相同的观察写入，同时输出去重后的知识增量供可信事件科研贡献分析。</summary>
    internal CodexMutationResult ObserveMaterialTracked(TrackedMaterial? material,ObserveMode mode,
        GeneticsCatalog? catalog,IGeneticsQuery? query,out DiscoveryChange change)
    {
        change=DiscoveryChange.Invalid;
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        if(catalog==null||query==null)return CodexMutationResult.Invalid;
        change=CodexDiscovery.ObserveTracked(State,material,mode,State.Difficulty,catalog,query);
        if(change.Outcome==DiscoveryOutcome.Changed)
        {
            Revision++;
            return CodexMutationResult.Applied;
        }
        return change.Outcome==DiscoveryOutcome.Unchanged?CodexMutationResult.NoChange:CodexMutationResult.Invalid;
    }

    internal CodexMutationResult RecordDetection(string? materialId,TrackedMaterial? material,
        GeneticsCatalog? catalog,IGeneticsQuery? query)
    {
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        if(string.IsNullOrWhiteSpace(materialId)||catalog==null||query==null)return CodexMutationResult.Invalid;
        if(!CodexDiscovery.RecordDetection(State,materialId,material,catalog,query))
            return CodexMutationResult.NoChange;
        Revision++;
        return CodexMutationResult.Applied;
    }

    internal CodexMutationResult InheritCloneDetection(string? parentMaterialId,string? cloneMaterialId,
        TrackedMaterial? cloneMaterial,GeneticsCatalog? catalog,IGeneticsQuery? query)
    {
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        if(string.IsNullOrWhiteSpace(parentMaterialId)||string.IsNullOrWhiteSpace(cloneMaterialId)||
            catalog==null||query==null)return CodexMutationResult.Invalid;
        if(!CodexDiscovery.InheritCloneDetection(State,parentMaterialId,cloneMaterialId,cloneMaterial,catalog,query))
            return CodexMutationResult.NoChange;
        Revision++;
        return CodexMutationResult.Applied;
    }

    internal CodexMutationResult InheritSexualOffspringDetection(string? parentMaterialId,
        string? offspringMaterialId,TrackedMaterial? offspringMaterial,GeneticsCatalog? catalog,IGeneticsQuery? query)
    {
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        _=CodexDiscovery.InheritSexualOffspringDetection(State,parentMaterialId,offspringMaterialId,
            offspringMaterial,catalog,query);
        return CodexMutationResult.NoChange;
    }

    /// <summary>主机记录个人贡献基础事件；不写入经验数值，重复事件去重，客机与只读状态拒绝。</summary>
    internal CodexMutationResult RecordContribution(string? playerId,ContributionKind kind,string? referenceKey,
        int gameDay,string? eventDiscriminator=null)
    {
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        var outcome=ContributionLedger.Record(State,playerId,kind,referenceKey,gameDay,eventDiscriminator,out _);
        if(outcome==ContributionOutcome.Added)
        {
            Revision++;
            return CodexMutationResult.Applied;
        }
        if(outcome==ContributionOutcome.Duplicate)return CodexMutationResult.NoChange;
        if(outcome is ContributionOutcome.LimitReached or ContributionOutcome.CapacityExceeded)
            return CodexMutationResult.CapacityExceeded;
        return CodexMutationResult.Invalid;
    }

    /// <summary>
    /// 主机以预检后的候选状态原子替换科研进度状态：先验证完整编码与容量，再递增修订；
    /// 失败时不修改当前状态且调用方不得继续发放经验。
    /// </summary>
    internal CodexMutationResult TryApplyProgression(CodexSaveState? candidate)
    {
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        if(candidate==null)return CodexMutationResult.Invalid;
        var status=CodexSaveStateCodec.TryEncode(candidate,out _);
        if(status==CodexEncodeStatus.SizeLimitExceeded)return CodexMutationResult.CapacityExceeded;
        if(status!=CodexEncodeStatus.Ok)return CodexMutationResult.Invalid;
        State=candidate;
        Revision++;
        return CodexMutationResult.Applied;
    }

    /// <summary>
    /// 仅用于批量结算的临时工作会话：候选来自已经完整规范化的 Plan 输出，最终批次提交前
    /// 仍会统一编码校验一次；真实会话不应通过本方法接收未经规范化或验证的状态。
    /// </summary>
    internal CodexMutationResult TryStageProgressionCandidate(CodexSaveState? candidate)
    {
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        if(candidate==null)return CodexMutationResult.Invalid;
        State=candidate;
        Revision++;
        return CodexMutationResult.Applied;
    }

    /// <summary>
    /// 批量结算一次性登记：调用方传入独占且已规范化的候选状态；完整编码与大小校验通过后
    /// 才替换当前状态并返回编码结果，避免每个事件重复整份规范化与序列化。
    /// </summary>
    internal CodexMutationResult TryApplyNormalizedProgression(CodexSaveState? candidate,out string? json)
    {
        json=null;
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        if(candidate==null)return CodexMutationResult.Invalid;
        var status=CodexSaveStateCodec.TryEncodeNormalized(candidate,out json);
        if(status==CodexEncodeStatus.SizeLimitExceeded)return CodexMutationResult.CapacityExceeded;
        if(status!=CodexEncodeStatus.Ok)return CodexMutationResult.Invalid;
        State=candidate;
        Revision++;
        return CodexMutationResult.Applied;
    }

    /// <summary>
    /// 单次 SpaceCore 调用返回后更新登记状态：仅将本次 Attempted 记录更新为 Granted；
    /// 不修改/补发已经处于 Unsettled 或 Granted 的记录，也不重算或保存任何经验数值。
    /// </summary>
    internal bool MarkResearchSettlementOutcome(IEnumerable<string>? awardIds,bool granted)
    {
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState||awardIds==null)return false;
        var ids=new HashSet<string>(awardIds.Where(id=>!string.IsNullOrWhiteSpace(id)),StringComparer.Ordinal);
        if(ids.Count==0)return false;
        bool changed=false;
        foreach(var award in State.ResearchAwards)
        {
            if(award==null||award.RewardState!=ResearchRewardState.Attempted||!ids.Contains(award.AwardId))continue;
            award.RewardState=granted?ResearchRewardState.Granted:ResearchRewardState.Attempted;
            if(granted)changed=true;
        }
        if(changed)Revision++;
        return changed;
    }

    /// <summary>记录有成功送礼证据支持的 NPC 偏好发现；客机与只读状态拒绝，重复发现不重复写入。</summary>
    internal CodexMutationResult RecordNpcPreferenceDiscoveries(IEnumerable<NpcPreferenceDiscoveryEntry>? entries,
        out IReadOnlyList<NpcPreferenceDiscoveryEntry> added)
    {
        added=Array.Empty<NpcPreferenceDiscoveryEntry>();
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        if(entries==null)return CodexMutationResult.Invalid;
        var candidate=new List<NpcPreferenceDiscoveryEntry>();
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in entries)
        {
            if(entry==null||string.IsNullOrWhiteSpace(entry.NpcId)||entry.NpcId.Length>128||
                entry.NpcId.Trim()!=entry.NpcId||entry.NpcId.Any(char.IsControl)||
                string.IsNullOrWhiteSpace(entry.EffectId)||entry.EffectId.Length>128||
                entry.EffectId.Trim()!=entry.EffectId||entry.EffectId.Any(char.IsControl)||
                entry.Evidence is not (NpcPreferenceDiscoveryEvidence.HighMatch or
                    NpcPreferenceDiscoveryEvidence.SevereMismatch))
                return CodexMutationResult.Invalid;
            string key=entry.NpcId+"/"+entry.EffectId;
            if(!seen.Add(key))continue;
            if(State.NpcPreferenceDiscoveries.Any(existing=>existing!=null&&
                string.Equals(existing.NpcId,entry.NpcId,StringComparison.Ordinal)&&
                string.Equals(existing.EffectId,entry.EffectId,StringComparison.Ordinal)))continue;
            candidate.Add(entry);
        }
        if(candidate.Count==0)return CodexMutationResult.NoChange;
        if(State.NpcPreferenceDiscoveries.Count+candidate.Count>
            CodexSaveStateCodec.MaximumNpcPreferenceDiscoveries)
            return CodexMutationResult.CapacityExceeded;
        int before=State.NpcPreferenceDiscoveries.Count;
        State.NpcPreferenceDiscoveries.AddRange(candidate);
        var status=CodexSaveStateCodec.TryEncode(State,out _);
        if(status!=CodexEncodeStatus.Ok)
        {
            State.NpcPreferenceDiscoveries.RemoveRange(before,State.NpcPreferenceDiscoveries.Count-before);
            return status==CodexEncodeStatus.SizeLimitExceeded
                ?CodexMutationResult.CapacityExceeded
                :CodexMutationResult.Invalid;
        }
        Revision++;
        added=Array.AsReadOnly(candidate.ToArray());
        return CodexMutationResult.Applied;
    }

    /// <summary>清理日期早于当前游戏日的实践累计与近期幂等记录；研究永久成果不删除。</summary>
    internal CodexMutationResult PruneProgression(int currentDay)
    {
        if(Role==CodexSessionRole.Guest)return CodexMutationResult.DeniedGuestReadOnly;
        if(Role!=CodexSessionRole.Host||State==null||!CanWriteSharedState)return CodexMutationResult.DeniedUnavailable;
        if(currentDay<0)return CodexMutationResult.Invalid;
        if(State.PracticeStates.All(item=>item.GameDay>=currentDay)&&
            State.RecentPracticeEvents.All(item=>item.GameDay>=currentDay))
            return CodexMutationResult.NoChange;
        var candidate=CodexSaveStateCodec.Normalize(State);
        candidate.PracticeStates.RemoveAll(item=>item.GameDay<currentDay);
        candidate.RecentPracticeEvents.RemoveAll(item=>item.GameDay<currentDay);
        return TryApplyProgression(candidate);
    }

    internal CodexSyncMessage? CreateHostSnapshot()
    {
        if(Role!=CodexSessionRole.Host||State==null||string.IsNullOrWhiteSpace(SessionId))return null;
        string encoded;
        try{encoded=CodexSaveStateCodec.EncodeForGuestSnapshot(State);}
        catch(InvalidOperationException){return null;}
        return new CodexSyncMessage
        {
            Version=SyncProtocolVersion,
            SessionId=SessionId,
            Revision=Revision,
            StateJson=encoded
        };
    }

    internal CodexMutationResult ApplyGuestSnapshot(CodexSyncMessage? message)
    {
        if(Role!=CodexSessionRole.Guest||RuntimeWriteSuspended)return CodexMutationResult.DeniedUnavailable;
        if(message==null||message.Version!=SyncProtocolVersion||
            string.IsNullOrWhiteSpace(message.SessionId)||message.Revision<0||
            string.IsNullOrWhiteSpace(message.StateJson)||
            message.StateJson.Length>MaximumStateJsonLength)
            return CodexMutationResult.Invalid;
        if(SessionId!=null&&!string.Equals(SessionId,message.SessionId,StringComparison.Ordinal))
            return CodexMutationResult.Invalid;
        if(State!=null)
        {
            if(message.Revision==Revision)return CodexMutationResult.NoChange;
            if(message.Revision<Revision)return CodexMutationResult.Invalid;
        }
        if(!CodexSaveStateCodec.TryDecode(message.StateJson,out var decoded)||decoded==null)
            return CodexMutationResult.Invalid;
        decoded.Contributions.Clear();
        decoded.ResearchAwards.Clear();
        decoded.PracticeStates.Clear();
        decoded.RecentPracticeEvents.Clear();
        State=decoded;
        SessionId=message.SessionId;
        Revision=message.Revision;
        IsSynchronized=true;
        return CodexMutationResult.Applied;
    }
}
