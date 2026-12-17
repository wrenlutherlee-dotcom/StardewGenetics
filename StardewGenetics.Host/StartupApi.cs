using StardewGenetics.Core.Api;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>启动回调按所有者排序执行；失败时不发布候选核心。</summary>
internal sealed class StartupApi : IGeneticsHostApi
{
    private readonly Func<string,bool> installed;
    private readonly Func<HostAuthorizedInventoryView?>? authorizedView;
    private readonly Func<bool>? requestViewRefresh;
    private readonly SortedDictionary<string,Action<IGeneticsRegistry>> callbacks=new(StringComparer.Ordinal);
    private Action? authorizedInventoryViewChanged;
    private bool closed;
    private IGeneticsQuery? query;
    internal StartupApi(Func<string,bool> installed,
        Func<HostAuthorizedInventoryView?>? authorizedView=null,
        Func<bool>? requestViewRefresh=null)
    {
        this.installed=installed;
        this.authorizedView=authorizedView;
        this.requestViewRefresh=requestViewRefresh;
    }
    public string ApiVersion=>"0.1.0-alpha";
    public bool RegisterStartup(string ownerId,Action<IGeneticsRegistry> register)
    {
        if(closed||string.IsNullOrWhiteSpace(ownerId)||register==null||!installed(ownerId))return false;
        return callbacks.TryAdd(ownerId,register);
    }
    public IGeneticsQuery? GetQuery()=>query;
    public HostAuthorizedInventoryView? GetAuthorizedInventoryView()=>authorizedView?.Invoke();
    public bool RequestAuthorizedInventoryViewRefresh()=>requestViewRefresh?.Invoke()==true;
    public event Action? AuthorizedInventoryViewChanged
    {
        add=>authorizedInventoryViewChanged+=value;
        remove=>authorizedInventoryViewChanged-=value;
    }
    internal void NotifyAuthorizedInventoryViewChanged()
    {
        if(authorizedInventoryViewChanged is null)return;
        foreach(var handler in authorizedInventoryViewChanged.GetInvocationList().Cast<Action>())
        {
            try{handler();}catch{}
        }
    }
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
        }
        finally{session.Close();callbacks.Clear();}
    }
    internal void Abort(){closed=true;query=null;callbacks.Clear();}
}
