using StardewGenetics.Core.Api;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>启动回调按所有者排序执行；失败时不发布候选核心。</summary>
internal sealed class StartupApi : IGeneticsHostApi
{
    private const HostApiCapabilities SupportedCapabilities=
        HostApiCapabilities.Query|HostApiCapabilities.Definitions|HostApiCapabilities.StartupRegistration|
        HostApiCapabilities.AuthorizedInventoryView|HostApiCapabilities.EventSubscription|
        HostApiCapabilities.SaveStatus|HostApiCapabilities.HostOperations|HostApiCapabilities.Resources;
    private readonly Func<string,bool> installed;
    private readonly Func<HostAuthorizedInventoryView?>? authorizedView;
    private readonly Func<bool>? requestViewRefresh;
    private readonly Func<bool>? isInitialized;
    private readonly Func<bool>? saveSessionAvailable;
    private readonly Func<bool>? canWrite;
    private readonly Func<HostMultiplayerRole>? role;
    private readonly Func<HostOperationRequest,HostOperationResult>? submitOperation;
    private readonly Func<string,IGeneticsResources?>? resourcesForOwner;
    private readonly SortedDictionary<string,Action<IGeneticsRegistry>> callbacks=new(StringComparer.Ordinal);
    private readonly Dictionary<string,(string Key,HostOperationResult Result)> operationResults=new(StringComparer.Ordinal);
    private Action? authorizedInventoryViewChanged;
    private Action? registrationCompleted;
    private Action<HostSaveSessionState>? saveSessionChanged;
    private bool closed;
    private IGeneticsQuery? query;
    private GeneticEventDispatcher? eventDispatcher;
    private EventSession? eventSession;
    private bool eventActive;

    internal StartupApi(Func<string,bool> installed,
        Func<HostAuthorizedInventoryView?>? authorizedView=null,
        Func<bool>? requestViewRefresh=null,
        Func<bool>? isInitialized=null,
        Func<bool>? saveSessionAvailable=null,
        Func<bool>? canWrite=null,
        Func<HostMultiplayerRole>? role=null,
        Func<HostOperationRequest,HostOperationResult>? submitOperation=null,
        Func<string,IGeneticsResources?>? resourcesForOwner=null)
    {
        this.installed=installed;
        this.authorizedView=authorizedView;
        this.requestViewRefresh=requestViewRefresh;
        this.isInitialized=isInitialized;
        this.saveSessionAvailable=saveSessionAvailable;
        this.canWrite=canWrite;
        this.role=role;
        this.submitOperation=submitOperation;
        this.resourcesForOwner=resourcesForOwner;
    }
    public string ApiVersion=>GeneticsApiVersion.Current;
    public HostApiStatus GetStatus()
    {
        bool initialized=IsInitialized;
        bool saveAvailable=initialized&&(saveSessionAvailable?.Invoke()??false);
        bool write=initialized&&(canWrite?.Invoke()??false);
        return new(ApiVersion,SupportedCapabilities,initialized,saveAvailable,write,
            role?.Invoke()??HostMultiplayerRole.Unknown,false);
    }
    public bool RegisterStartup(string ownerId,Action<IGeneticsRegistry> register)
    {
        if(closed||string.IsNullOrWhiteSpace(ownerId)||register==null||!installed(ownerId))return false;
        return callbacks.TryAdd(ownerId,register);
    }
    public IGeneticsQuery? GetQuery()=>query;
    public IGeneticsResources? GetResources(string ownerId)
    {
        if(!IsInitialized||string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId))return null;
        try{return resourcesForOwner?.Invoke(ownerId);}
        catch(InvalidOperationException){return null;}
        catch(ArgumentException){return null;}
    }
    public IReadOnlyList<SpeciesBinding>? GetMappings()=>query?.GetCatalog().Bindings;
    public IGeneticsEvents? GetEvents(string ownerId)
    {
        if(!IsInitialized||string.IsNullOrWhiteSpace(ownerId)||!installed(ownerId)||
            eventSession==null||eventSession.IsClosed)return null;
        try{return eventSession.ForOwner(ownerId);}
        catch(InvalidOperationException){return null;}
    }
    public HostOperationResult SubmitOperation(HostOperationRequest request)
    {
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(!IsInitialized)return new(HostOperationStatus.Uninitialized,"host.api.uninitialized");
        var currentRole=role?.Invoke()??HostMultiplayerRole.Unknown;
        if(currentRole==HostMultiplayerRole.Guest)
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(currentRole==HostMultiplayerRole.Unknown)
            return new(HostOperationStatus.Unavailable,"host.world.unavailable");
        if(saveSessionAvailable?.Invoke()!=true)
            return new(HostOperationStatus.Unavailable,"host.save.unavailable");
        if(canWrite?.Invoke()!=true)
            return new(HostOperationStatus.Unavailable,"host.write.unavailable");
        string key=RequestKey(request);
        if(operationResults.TryGetValue(request.RequestId,out var previous))
        {
            if(previous.Key!=key)return new(HostOperationStatus.Rejected,"host.request.conflict");
            return previous.Result.Status==HostOperationStatus.Completed
                ?previous.Result with {Status=HostOperationStatus.Reused}
                :previous.Result;
        }
        if(submitOperation==null)return new(HostOperationStatus.Unsupported,"host.operation.unsupported");
        HostOperationResult result;
        try{result=submitOperation(request)??new(HostOperationStatus.Rejected,"host.operation.empty_result");}
        catch(Exception){return new(HostOperationStatus.Rejected,"host.operation.failed");}
        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused or
            HostOperationStatus.Rejected or HostOperationStatus.RecoveryRequired)
        {
            if(operationResults.Count>=1024)operationResults.Clear();
            operationResults[request.RequestId]=(key,result);
        }
        return result;
    }
    private static string RequestKey(HostOperationRequest request)=>
        $"{(int)request.Kind}|{request.SourceSlot}|{request.TargetSlot}|{request.Quantity}";
    public HostAuthorizedInventoryView? GetAuthorizedInventoryView()=>authorizedView?.Invoke();
    public bool RequestAuthorizedInventoryViewRefresh()=>requestViewRefresh?.Invoke()==true;
    public event Action? AuthorizedInventoryViewChanged
    {
        add=>authorizedInventoryViewChanged+=value;
        remove=>authorizedInventoryViewChanged-=value;
    }
    public event Action? RegistrationCompleted
    {
        add=>registrationCompleted+=value;
        remove=>registrationCompleted-=value;
    }
    public event Action<HostSaveSessionState>? SaveSessionChanged
    {
        add=>saveSessionChanged+=value;
        remove=>saveSessionChanged-=value;
    }
    private bool IsInitialized=>query!=null||(isInitialized?.Invoke()??false);
    internal void NotifyAuthorizedInventoryViewChanged()
    {
        if(authorizedInventoryViewChanged is null)return;
        foreach(var handler in authorizedInventoryViewChanged.GetInvocationList().Cast<Action>())
        {
            try{handler();}catch{}
        }
    }
    internal void NotifySaveSessionChanged(HostSaveSessionState state)
    {
        if(saveSessionChanged is null)return;
        foreach(var handler in saveSessionChanged.GetInvocationList().Cast<Action<HostSaveSessionState>>())
        {
            try{handler(state);}catch{}
        }
    }
    internal void NotifyRegistrationCompleted()
    {
        if(registrationCompleted is null)return;
        foreach(var handler in registrationCompleted.GetInvocationList().Cast<Action>())
        {
            try{handler();}catch{}
        }
    }
    internal bool OpenEvents(string saveId)
    {
        CloseEvents();
        operationResults.Clear();
        if(string.IsNullOrWhiteSpace(saveId))return false;
        eventDispatcher=new GeneticEventDispatcher();
        eventSession=new EventSession(eventDispatcher,
            (owner,_)=>eventActive&&!string.IsNullOrWhiteSpace(owner)&&installed(owner));
        eventActive=true;
        return true;
    }
    internal void CloseEvents()
    {
        eventActive=false;
        try{eventSession?.Close();}catch{}
        eventSession=null;
        eventDispatcher=null;
        operationResults.Clear();
    }
    internal bool PublishCommitted(TransactionResult? result)
    {
        if(!eventActive||eventDispatcher==null||result==null||
            result.Status!=TransactionStatus.Committed||result.Receipt==null)return false;
        try{eventDispatcher.Dispatch(result);return true;}
        catch{return false;}
    }
    internal bool PublishCommitted(TransactionReceipt? receipt)=>receipt!=null&&
        PublishCommitted(new TransactionResult(TransactionStatus.Committed,receipt));
    internal void Complete(GeneticsCore candidate)
    {
        if(closed)throw new InvalidOperationException("Startup already closed.");
        closed=true;
        var session=new RegistrationSession(candidate);
        try
        {
            foreach(var pair in callbacks)pair.Value(session.ForOwner(pair.Key));
            candidate.FreezeRules();
            query=candidate.Query;
            NotifyRegistrationCompleted();
        }
        finally{session.Close();callbacks.Clear();}
    }
    internal void Abort()
    {
        closed=true;query=null;callbacks.Clear();CloseEvents();
    }
}
