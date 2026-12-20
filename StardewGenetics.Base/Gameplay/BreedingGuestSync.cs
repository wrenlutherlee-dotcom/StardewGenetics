using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>主机发送给客机的已过滤育种批次摘要；不包含未掌握或被难度隐藏的遗传字段。</summary>
internal sealed class BreedingSharedBatch
{
    public string BatchId {get;set;}="";
    public string Kind {get;set;}="";
    public string Status {get;set;}="";
    public long SubmittedDay {get;set;}
    public long ReadyDay {get;set;}
    public int Attempts {get;set;}
    public int OutputCount {get;set;}
}

internal sealed record BreedingGuestSyncMessage
{
    public int Version {get;set;}=BreedingGuestSession.SyncProtocolVersion;
    public string SessionId {get;set;}="";
    public long Revision {get;set;}
    public ResearchDifficulty Difficulty {get;set;}=ResearchDifficulty.Normal;
    public long CodexRevision {get;set;}
    public List<BreedingSharedBatch>? Batches {get;set;}
}

internal sealed class BreedingGuestSyncRequest
{
    public int Version {get;set;}=BreedingGuestSession.SyncProtocolVersion;
}

/// <summary>客机只读共享育种会话：校验版本、会话绑定、递增修订与载荷边界。</summary>
internal sealed class BreedingGuestSession
{
    internal const int SyncProtocolVersion=1;
    internal const int MaximumBatches=64;
    internal const int MaximumTextLength=256;

    internal string? SessionId {get;private set;}
    internal long Revision {get;private set;}
    internal bool IsSynchronized {get;private set;}
    internal ResearchDifficulty Difficulty {get;private set;}=ResearchDifficulty.Normal;
    internal long CodexRevision {get;private set;}
    internal IReadOnlyList<BreedingSharedBatch> Batches {get;private set;}=Array.Empty<BreedingSharedBatch>();

    internal bool MatchesCodexState(ResearchDifficulty difficulty,long codexRevision)=>
        IsSynchronized&&Difficulty==difficulty&&CodexRevision==codexRevision;

    internal void Reset()
    {
        SessionId=null;
        Revision=0;
        IsSynchronized=false;
        Difficulty=ResearchDifficulty.Normal;
        CodexRevision=0;
        Batches=Array.Empty<BreedingSharedBatch>();
    }

    internal bool Apply(BreedingGuestSyncMessage? message,ResearchDifficulty expectedDifficulty,
        long expectedCodexRevision)
    {
        if(message==null||message.Version!=SyncProtocolVersion||
            !BreedingSharedSync.ValidToken(message.SessionId)||message.Revision<0||
            !Enum.IsDefined(typeof(ResearchDifficulty),message.Difficulty)||
            message.Difficulty!=expectedDifficulty||expectedCodexRevision<0||
            message.CodexRevision!=expectedCodexRevision||message.Batches==null||
            message.Batches.Count>MaximumBatches)return false;
        if(SessionId!=null&&!string.Equals(SessionId,message.SessionId,StringComparison.Ordinal))return false;
        if(IsSynchronized&&message.Revision<=Revision)return false;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var batch in message.Batches)
        {
            if(!BreedingSharedSync.Valid(batch)||!seen.Add(batch.BatchId))return false;
        }
        SessionId=message.SessionId;
        Revision=message.Revision;
        Difficulty=message.Difficulty;
        CodexRevision=message.CodexRevision;
        IsSynchronized=true;
        Batches=message.Batches.Select(batch=>new BreedingSharedBatch
        {
            BatchId=batch.BatchId,
            Kind=batch.Kind,
            Status=batch.Status,
            SubmittedDay=batch.SubmittedDay,
            ReadyDay=batch.ReadyDay,
            Attempts=batch.Attempts,
            OutputCount=batch.OutputCount
        }).ToArray();
        return true;
    }
}

internal static class BreedingSharedSync
{
    internal static bool ValidToken(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>128)return false;
        foreach(char c in value)if(char.IsControl(c)||char.IsWhiteSpace(c))return false;
        return true;
    }

    internal static bool Valid(BreedingSharedBatch? batch)
    {
        if(batch==null||!ValidToken(batch.BatchId)||
            batch.Kind is not ("Self" or "Cross" or "Nursery")||
            batch.Status is not ("InProgress" or "Ready" or "Claimed" or "Failed")||
            batch.SubmittedDay<0||batch.ReadyDay<batch.SubmittedDay||
            batch.ReadyDay>long.MaxValue/10000L||batch.Attempts<1||batch.Attempts>100||
            batch.OutputCount<0||batch.OutputCount>batch.Attempts)return false;
        return true;
    }

    internal static List<BreedingSharedBatch> FromBatches(IReadOnlyList<HostBreedingBatchView>? batches)
    {
        var result=new List<BreedingSharedBatch>();
        if(batches==null)return result;
        foreach(var batch in batches)
        {
            if(batch==null)continue;
            string status=batch.Status switch
            {
                HostBreedingBatchStatus.InProgress=>"InProgress",
                HostBreedingBatchStatus.Ready=>"Ready",
                HostBreedingBatchStatus.Claimed=>"Claimed",
                _=>"Failed"
            };
            var shared=new BreedingSharedBatch
            {
                BatchId=batch.BatchId,
                Kind=batch.Kind is "Self" or "Cross" or "Nursery"?batch.Kind:"Self",
                Status=status,
                SubmittedDay=Math.Max(0,batch.SubmittedDay),
                ReadyDay=Math.Max(Math.Max(0,batch.SubmittedDay),batch.ReadyDay),
                Attempts=Math.Clamp(batch.Attempts,1,100),
                OutputCount=Math.Clamp(batch.OutputCount,0,Math.Clamp(batch.Attempts,1,100))
            };
            if(Valid(shared))result.Add(shared);
            if(result.Count>=BreedingGuestSession.MaximumBatches)break;
        }
        return result;
    }

    internal static IReadOnlyList<HostBreedingBatchView> ToBatches(IReadOnlyList<BreedingSharedBatch> shared)
    {
        var result=new List<HostBreedingBatchView>(shared.Count);
        foreach(var batch in shared)
        {
            var status=batch.Status switch
            {
                "InProgress"=>HostBreedingBatchStatus.InProgress,
                "Ready"=>HostBreedingBatchStatus.Ready,
                "Claimed"=>HostBreedingBatchStatus.Claimed,
                _=>HostBreedingBatchStatus.Failed
            };
            result.Add(new HostBreedingBatchView(batch.BatchId,batch.Kind,"","",status,
                batch.SubmittedDay,batch.ReadyDay,batch.Attempts,batch.OutputCount,
                Array.Empty<HostBreedingParentView>(),Array.Empty<HostBreedingAttemptView>(),
                Array.Empty<HostBreedingOutputView>()));
        }
        return result.AsReadOnly();
    }
}
