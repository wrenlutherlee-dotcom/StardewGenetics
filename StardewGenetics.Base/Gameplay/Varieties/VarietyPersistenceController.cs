namespace StardewGenetics.Base;

/// <summary>
/// B9.1 品种存档会话与持久化控制器（无 SMAPI 依赖）：
/// 主机权威加载/写入 genetics-varieties-v1，损坏/未知版本保留原始数据并暂停写入；
/// 客机只读且不写入本地权威数据；写入采用有界重试门禁，不每帧写盘。
/// </summary>
internal sealed class VarietyPersistenceController
{
    private readonly SaveRetryGate saveRetry;
    private VarietyRegistry? registry;
    private Action<string>? writeSaveData;
    private long tickCounter;
    private VarietyLoadStatus lastLoadStatus=VarietyLoadStatus.Fresh;

    internal VarietyPersistenceController(int retryIntervalTicks=300)
    {
        saveRetry=new SaveRetryGate(retryIntervalTicks);
    }

    internal VarietySessionRole Role {get;private set;}
    internal bool IsLoaded {get;private set;}
    internal bool IsWritable {get;private set;}
    internal bool Dirty=>saveRetry.Dirty;
    internal long TickCounter=>tickCounter;
    internal long Revision {get;private set;}
    internal long PersistenceFailureCount=>saveRetry.FailureCount;
    internal long SuccessfulWrites {get;private set;}
    internal VarietyLoadStatus LastLoadStatus=>lastLoadStatus;
    internal string? LastPersistenceError {get;private set;}

    internal VarietySaveState? State=>registry?.State;
    internal IReadOnlyList<VarietyRecord> Records=>
        registry!=null?registry.Records:Array.Empty<VarietyRecord>();
    internal int Count=>registry?.Count??0;

    internal VarietyRecord? FindById(string? varietyId)=>registry?.FindById(varietyId);

    internal VarietyRecord? FindByGenotype(string? speciesId,string? genotypeKey)=>
        registry?.FindByGenotype(speciesId,genotypeKey);

    /// <summary>
    /// 安装一次性定义键迁移后的权威品种状态；仅在完整编码和注册校验通过后替换内存状态并标记待保存。
    /// 不在加载期直接写盘，由正常保存边界统一持久化。
    /// </summary>
    internal bool TryReplaceStateForDefinitionMigration(VarietySaveState? migrated)
    {
        if(!IsLoaded||Role!=VarietySessionRole.Host||!IsWritable||registry==null||migrated==null)return false;
        try
        {
            var candidate=new VarietyRegistry(migrated);
            if(VarietySaveStateCodec.TryEncode(candidate.State,out _)!=VarietyEncodeStatus.Ok)return false;
            registry=candidate;
            lastLoadStatus=VarietyLoadStatus.Loaded;
            saveRetry.MarkDirty(tickCounter);
            Revision++;
            return true;
        }
        catch(Exception){return false;}
    }

    /// <summary>加载迁移尚未通过完整一致性确认时阻止品种写入。</summary>
    internal void BlockDefinitionMigration()
    {
        IsWritable=false;
    }

    /// <summary>主机权威加载存档资料；读取异常/损坏/未知版本时保持只读并保留原始数据。</summary>
    internal VarietyLoadStatus LoadHost(Func<string?>? readSaveData,Action<string>? writeSaveData,
        out string diagnostic)
    {
        Reset();
        Role=VarietySessionRole.Host;
        IsLoaded=true;
        this.writeSaveData=writeSaveData;
        if(readSaveData==null)
        {
            registry=new VarietyRegistry(new VarietySaveState());
            IsWritable=false;
            lastLoadStatus=VarietyLoadStatus.ReadFailed;
            diagnostic="Variety save data reader is unavailable; variety writes are disabled for this save.";
            Revision++;
            return lastLoadStatus;
        }
        string? raw;
        try
        {
            raw=readSaveData();
        }
        catch(Exception ex)
        {
            registry=new VarietyRegistry(new VarietySaveState());
            IsWritable=false;
            lastLoadStatus=VarietyLoadStatus.ReadFailed;
            diagnostic=$"Variety save data could not be read; original data is preserved and variety writes are disabled for this save: {ex.GetType().Name}.";
            Revision++;
            return lastLoadStatus;
        }
        if(string.IsNullOrWhiteSpace(raw))
        {
            registry=new VarietyRegistry(new VarietySaveState());
            IsWritable=true;
            lastLoadStatus=VarietyLoadStatus.Fresh;
            diagnostic="Variety save data not found; a new empty genetics-varieties-v1 state is active.";
            Revision++;
            return lastLoadStatus;
        }
        if(VarietySaveStateCodec.TryDecode(raw,out var decoded)&&decoded!=null)
        {
            try
            {
                registry=new VarietyRegistry(decoded);
                IsWritable=true;
                lastLoadStatus=VarietyLoadStatus.Loaded;
                diagnostic="Variety save data loaded.";
            }
            catch(Exception)
            {
                registry=new VarietyRegistry(new VarietySaveState());
                IsWritable=false;
                lastLoadStatus=VarietyLoadStatus.Invalid;
                diagnostic="Variety save data is invalid; original data is preserved and variety writes are disabled for this save.";
            }
            Revision++;
            return lastLoadStatus;
        }
        registry=new VarietyRegistry(new VarietySaveState());
        IsWritable=false;
        lastLoadStatus=VarietyLoadStatus.Invalid;
        diagnostic="Variety save data is invalid or uses an unknown version; original data is preserved and variety writes are disabled for this save.";
        Revision++;
        return lastLoadStatus;
    }

    /// <summary>客机只读会话：不读取或写入本地权威品种存档。</summary>
    internal void LoadGuest()
    {
        Reset();
        Role=VarietySessionRole.Guest;
        IsLoaded=true;
        IsWritable=false;
        registry=null;
        Revision++;
    }

    /// <summary>存档切换或返回标题时彻底清理运行时状态与待保存标记，不跨存档复用。</summary>
    internal void Close()
    {
        Reset();
        tickCounter=0;
        Revision++;
    }

    internal void OnUpdateTicked()
    {
        tickCounter++;
        if(IsLoaded&&Role==VarietySessionRole.Host&&saveRetry.Dirty&&saveRetry.ShouldAttempt(tickCounter))
            Flush();
    }

    internal void OnDayStarted()
    {
        if(!IsLoaded||Role!=VarietySessionRole.Host||!saveRetry.Dirty)return;
        saveRetry.ForceAttempt();
        Flush();
    }

    internal void OnSaving()
    {
        if(!IsLoaded||Role!=VarietySessionRole.Host||!saveRetry.Dirty)return;
        saveRetry.ForceAttempt();
        Flush();
    }

    /// <summary>尝试一次持久化；失败保留脏标记并按节流重试，成功后清除待保存状态。</summary>
    internal bool Flush(bool forceAttempt=false)
    {
        if(!IsLoaded||Role!=VarietySessionRole.Host||registry==null||!saveRetry.Dirty)return false;
        if(!IsWritable)
        {
            saveRetry.Abandon();
            return false;
        }
        if(forceAttempt)saveRetry.ForceAttempt();
        if(!saveRetry.ShouldAttempt(tickCounter))return false;
        var encode=VarietySaveStateCodec.TryEncode(registry.State,out var encoded);
        if(encode!=VarietyEncodeStatus.Ok||encoded==null||writeSaveData==null)
        {
            LastPersistenceError=encode==VarietyEncodeStatus.SizeLimitExceeded
                ?"variety.persistence_size_limit"
                :"variety.persistence_unavailable";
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

    internal VarietyMutationResult Register(ResolvedVarietyIdentity? identity,string? name,int registeredDay,
        Func<string>? idGenerator=null)
    {
        var gate=CheckWritable();
        if(gate!=null)return gate;
        var result=registry!.Register(identity,name,registeredDay,idGenerator);
        MarkChanged(result);
        return result;
    }

    internal VarietyMutationResult Rename(string? varietyId,string? name)
    {
        var gate=CheckWritable();
        if(gate!=null)return gate;
        var result=registry!.Rename(varietyId,name);
        MarkChanged(result);
        return result;
    }

    internal VarietyMutationResult Unregister(string? varietyId)
    {
        var gate=CheckWritable();
        if(gate!=null)return gate;
        var result=registry!.Unregister(varietyId);
        MarkChanged(result);
        return result;
    }

    private VarietyMutationResult? CheckWritable()
    {
        if(!IsLoaded)return new(VarietyMutationStatus.Unavailable);
        if(Role!=VarietySessionRole.Host||!IsWritable||registry==null)
            return new(VarietyMutationStatus.ReadOnly);
        return null;
    }

    private void MarkChanged(VarietyMutationResult result)
    {
        if(!result.Changed)return;
        saveRetry.MarkDirty(tickCounter);
        Revision++;
    }

    private void Reset()
    {
        saveRetry.Abandon();
        registry=null;
        writeSaveData=null;
        IsLoaded=false;
        IsWritable=false;
        Role=VarietySessionRole.None;
        LastPersistenceError=null;
        lastLoadStatus=VarietyLoadStatus.Fresh;
    }
}
