using StardewGenetics.Core.Api;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>启动回调按所有者排序执行；失败时不发布候选核心。</summary>
internal sealed class StartupApi : IGeneticsHostApi
{
    private readonly Func<string,bool> installed;
    private readonly SortedDictionary<string,Action<IGeneticsRegistry>> callbacks=new(StringComparer.Ordinal);
    private bool closed;
    private IGeneticsQuery? query;
    internal StartupApi(Func<string,bool> installed)=>this.installed=installed;
    public string ApiVersion=>"0.1.0-alpha";
    public bool RegisterStartup(string ownerId,Action<IGeneticsRegistry> register)
    {
        if(closed||string.IsNullOrWhiteSpace(ownerId)||register==null||!installed(ownerId))return false;
        return callbacks.TryAdd(ownerId,register);
    }
    public IGeneticsQuery? GetQuery()=>query;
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
