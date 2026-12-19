namespace StardewGenetics.Base;

/// <summary>Base 品鉴会话角色：无、主机权威写入或客机只读。</summary>
internal enum TastingSessionRole
{
    None=0,
    Host=1,
    Guest=2
}

/// <summary>
/// B7.2 品鉴存档会话与持久化控制器（无 SMAPI 依赖）：
/// 主机权威加载/写入 genetics-tasting-v1，损坏/未知版本保留原始数据并暂停写入；
/// 客机只读不写入；写入采用有界重试门禁，不每帧写盘；运行时内存记录成功与实际存档持久化严格区分。
/// </summary>
internal sealed class TastingPersistenceController
{
    private readonly SaveRetryGate saveRetry;
    private TastingSaveState? state;
    private Action<string>? writeSaveData;
    private long tickCounter;
    private TastingLoadStatus lastLoadStatus=TastingLoadStatus.Fresh;

    internal TastingPersistenceController(int retryIntervalTicks=300)
    {
        saveRetry=new SaveRetryGate(retryIntervalTicks);
    }

    internal TastingSessionRole Role {get;private set;}
    internal TastingSaveState? State=>state;
    internal bool IsLoaded {get;private set;}
    internal bool IsWritable {get;private set;}
    internal bool Dirty=>saveRetry.Dirty;
    internal long TickCounter=>tickCounter;
    internal long PersistenceFailureCount=>saveRetry.FailureCount;
    internal long SuccessfulWrites {get;private set;}
    internal TastingLoadStatus LastLoadStatus=>lastLoadStatus;
    internal string? LastPersistenceError {get;private set;}

    /// <summary>主机权威加载存档资料；读取异常/损坏/未知版本时保持只读并保留原始数据。</summary>
    internal TastingLoadStatus LoadHost(Func<string?>? readSaveData,Action<string>? writeSaveData,out string diagnostic)
    {
        Reset();
        Role=TastingSessionRole.Host;
        IsLoaded=true;
        this.writeSaveData=writeSaveData;
        if(readSaveData==null)
        {
            lastLoadStatus=TastingLoadStatus.ReadFailed;
            diagnostic="Tasting save data reader is unavailable; tasting writes are disabled for this save.";
            return lastLoadStatus;
        }
        string? raw;
        try
        {
            raw=readSaveData();
        }
        catch(Exception ex)
        {
            state=new TastingSaveState();
            IsWritable=false;
            lastLoadStatus=TastingLoadStatus.ReadFailed;
            diagnostic=$"Tasting save data could not be read; original data is preserved and tasting writes are disabled for this save: {ex.GetType().Name}.";
            return lastLoadStatus;
        }
        if(string.IsNullOrWhiteSpace(raw))
        {
            state=new TastingSaveState();
            IsWritable=true;
            lastLoadStatus=TastingLoadStatus.Fresh;
            diagnostic="Tasting save data not found; a new empty genetics-tasting-v1 state is active.";
            return lastLoadStatus;
        }
        if(TastingSaveStateCodec.TryDecode(raw,out var decoded)&&decoded!=null)
        {
            state=decoded;
            IsWritable=true;
            lastLoadStatus=TastingLoadStatus.Loaded;
            diagnostic="Tasting save data loaded.";
            return lastLoadStatus;
        }
        state=new TastingSaveState();
        IsWritable=false;
        lastLoadStatus=TastingLoadStatus.Invalid;
        diagnostic="Tasting save data is invalid or uses an unknown version; original data is preserved and tasting writes are disabled for this save.";
        return lastLoadStatus;
    }

    /// <summary>客机只读会话：不读取/写入本地权威品鉴存档。</summary>
    internal void LoadGuest()
    {
        Reset();
        Role=TastingSessionRole.Guest;
        IsLoaded=true;
        IsWritable=false;
        state=null;
    }

    /// <summary>存档切换或返回标题时彻底清理运行时状态与待保存标记，不跨存档复用。</summary>
    internal void Close()
    {
        Reset();
        tickCounter=0;
    }

    /// <summary>节拍推进；仅在存在待保存状态且达到重试节拍时尝试有界写入。</summary>
    internal void OnUpdateTicked()
    {
        tickCounter++;
        if(IsLoaded&&Role==TastingSessionRole.Host&&saveRetry.Dirty&&saveRetry.ShouldAttempt(tickCounter))
            Flush();
    }

    /// <summary>日始强制尝试一次待保存状态写入。</summary>
    internal void OnDayStarted()
    {
        if(!IsLoaded||Role!=TastingSessionRole.Host||!saveRetry.Dirty)return;
        saveRetry.ForceAttempt();
        Flush();
    }

    /// <summary>SMAPI 保存生命周期节点强制尝试一次待保存状态写入。</summary>
    internal void OnSaving()
    {
        if(!IsLoaded||Role!=TastingSessionRole.Host||!saveRetry.Dirty)return;
        saveRetry.ForceAttempt();
        Flush();
    }

    /// <summary>尝试一次持久化；失败保留脏标记并按节流重试，成功后清除待保存状态。</summary>
    internal bool Flush(bool forceAttempt=false)
    {
        if(!IsLoaded||Role!=TastingSessionRole.Host||state==null||!saveRetry.Dirty)return false;
        if(!IsWritable)
        {
            saveRetry.Abandon();
            return false;
        }
        if(forceAttempt)saveRetry.ForceAttempt();
        if(!saveRetry.ShouldAttempt(tickCounter))return false;
        string? encoded;
        var encode=TastingSaveStateCodec.TryEncode(state,out encoded);
        if(encode!=TastingEncodeStatus.Ok||encoded==null||writeSaveData==null)
        {
            LastPersistenceError=encode==TastingEncodeStatus.SizeLimitExceeded
                ?"tasting.persistence_size_limit"
                :"tasting.persistence_unavailable";
            saveRetry.MarkFailure(tickCounter);
            return false;
        }
        try
        {
            writeSaveData(encoded);
        }
        catch(Exception ex)
        {
            LastPersistenceError=ex.GetType().Name;
            saveRetry.MarkFailure(tickCounter);
            return false;
        }
        saveRetry.MarkSuccess();
        SuccessfulWrites++;
        LastPersistenceError=null;
        return true;
    }

    /// <summary>记录一次成功食用的品鉴；仅内存候选完整提交成功后才标记待保存，不执行每帧磁盘写入。</summary>
    internal TastingMutationResult TryRecord(string? playerId,int day,int configuredMaxRecordsPerPlayer,
        TastingStackIdentity? identity,TastingKnowledge? knowledge)
    {
        if(!IsLoaded||Role!=TastingSessionRole.Host||!IsWritable||state==null)
            return new(TastingOutcomeStatus.PersistenceUnavailable,Error:"tasting.persistence_unavailable");
        var result=TastingLedger.TryRecord(state,true,playerId,day,configuredMaxRecordsPerPlayer,
            identity,knowledge);
        if(result.Status==TastingOutcomeStatus.RecordedFirstTime&&result.Candidate!=null)
        {
            state=result.Candidate;
            saveRetry.MarkDirty(tickCounter);
        }
        return result;
    }

    private void Reset()
    {
        saveRetry.Abandon();
        state=null;
        writeSaveData=null;
        IsLoaded=false;
        IsWritable=false;
        Role=TastingSessionRole.None;
        LastPersistenceError=null;
        lastLoadStatus=TastingLoadStatus.Fresh;
    }
}
