using StardewGenetics.Core.Events;

namespace StardewGenetics.Core.Api;

public interface IGeneticsEvents
{
    bool Subscribe(string subscriptionId,string eventType,Action<GeneticEvent> handler);
    bool Unsubscribe(string subscriptionId);
}

/// <summary>宿主按存档创建事件会话，订阅权限在投递时再次检查。</summary>
public sealed class EventSession
{
    private readonly GeneticEventDispatcher dispatcher;
    private readonly Func<string,GeneticEvent,bool> authorize;
    private readonly HashSet<string> subscriptions=new(StringComparer.Ordinal);
    public bool IsClosed {get;private set;}
    public EventSession(GeneticEventDispatcher dispatcher,Func<string,GeneticEvent,bool> authorize)
    {
        this.dispatcher=dispatcher??throw new ArgumentNullException(nameof(dispatcher));
        this.authorize=authorize??throw new ArgumentNullException(nameof(authorize));
    }
    public IGeneticsEvents ForOwner(string owner)
    {
        if(IsClosed) throw new InvalidOperationException("Event session closed.");
        if(string.IsNullOrWhiteSpace(owner)) throw new ArgumentException("Owner required.");
        return new Scoped(this,owner);
    }
    public void Close()
    {
        IsClosed=true;
        foreach(var id in subscriptions) dispatcher.Unsubscribe(id);
        subscriptions.Clear();
    }
    private sealed class Scoped : IGeneticsEvents
    {
        private readonly EventSession session;
        private readonly string prefix;
        private readonly string owner;
        public Scoped(EventSession session,string owner)
        {
            this.session=session;this.owner=owner;
            prefix=owner.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+owner;
        }
        public bool Subscribe(string subscriptionId,string eventType,Action<GeneticEvent> handler)
        {
            if(session.IsClosed || string.IsNullOrWhiteSpace(subscriptionId) ||
                string.IsNullOrWhiteSpace(eventType)||handler==null) return false;
            var id=prefix+subscriptionId;
            if(!session.dispatcher.Subscribe(id,e=>{
                if(!session.IsClosed && session.subscriptions.Contains(id) &&
                    e.Type==eventType && session.authorize(owner,e)) handler(e);
            })) return false;
            session.subscriptions.Add(id);
            return true;
        }
        public bool Unsubscribe(string subscriptionId)
        {
            if(session.IsClosed || string.IsNullOrWhiteSpace(subscriptionId)) return false;
            var id=prefix+subscriptionId;
            return session.subscriptions.Remove(id)&&session.dispatcher.Unsubscribe(id);
        }
    }
}
