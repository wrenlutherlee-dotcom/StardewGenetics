using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Core.Events;

public sealed record GeneticEventDraft(string Type,string SubjectId,string Payload);
public sealed record GeneticEvent(string TransactionId,int Index,long Revision,string Type,string SubjectId,string Payload);
public sealed record EventDeliveryFailure(GeneticEvent Event,string SubscriberId,string Error);

/// <summary>提交后通知；订阅者异常不影响已提交事务。宿主负责串行调用及持久化消费游标。</summary>
public sealed class GeneticEventDispatcher
{
    private readonly Dictionary<string,Action<GeneticEvent>> subscribers=new(StringComparer.Ordinal);
    public bool Subscribe(string id,Action<GeneticEvent> handler)=>
        !string.IsNullOrWhiteSpace(id)&&handler!=null&&subscribers.TryAdd(id,handler);
    public bool Unsubscribe(string id)=>subscribers.Remove(id);

    public IReadOnlyList<EventDeliveryFailure> Dispatch(TransactionResult result)
    {
        var failures=new List<EventDeliveryFailure>();
        if(result.Status!=TransactionStatus.Committed || result.Receipt==null) return failures.AsReadOnly();
        var receipt=result.Receipt;
        var listeners=subscribers.OrderBy(p=>p.Key,StringComparer.Ordinal).ToArray();
        foreach(var e in receipt.Events)
            foreach(var listener in listeners)
                try{listener.Value(e);}
                catch(Exception ex){failures.Add(new(e,listener.Key,ex.GetType().Name));}
        return failures.AsReadOnly();
    }
}

public static class GeneticEventTypes
{
    public const string MaterialCreated="core.material.created";
    public const string MaterialChanged="core.material.changed";
    public const string LifecycleChanged="core.lifecycle.changed";
    public const string ReproductionCompleted="core.reproduction.completed";
    public const string PollinationTransferred="core.pollination.transferred";
    public const string EngineeringCompleted="core.engineering.completed";
    public const string MutationApplied="core.mutation.applied";
    public const string LineageCreated="core.lineage.created";
}
