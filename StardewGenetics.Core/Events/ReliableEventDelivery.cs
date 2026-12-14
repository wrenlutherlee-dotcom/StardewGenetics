using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Core.Events;

public sealed record EventCursor(long Revision,int Index);
public sealed record EventCursorEntry(string SubscriberId,EventCursor Cursor);
public sealed record EventDeliverySnapshot(int Version,IReadOnlyList<EventCursorEntry> Cursors);
public sealed record EventDeliveryResult(int Delivered,EventDeliveryFailure? Failure=null);

/// <summary>宿主串行调用。确认游标须在处理成功后持久化；订阅者必须支持重复事件。</summary>
public sealed class ReliableEventDelivery
{
    private readonly Dictionary<string,EventCursor> cursors=new(StringComparer.Ordinal);
    private bool delivering;
    public EventDeliverySnapshot Export()=>new(1,Array.AsReadOnly(cursors.OrderBy(p=>p.Key,StringComparer.Ordinal)
        .Select(p=>new EventCursorEntry(p.Key,p.Value)).ToArray()));
    public bool Restore(EventDeliverySnapshot snapshot)
    {
        if(delivering||cursors.Count!=0||snapshot==null||snapshot.Version!=1||snapshot.Cursors==null)return false;
        var incoming=new Dictionary<string,EventCursor>(StringComparer.Ordinal);
        foreach(var entry in snapshot.Cursors)
            if(entry==null||string.IsNullOrWhiteSpace(entry.SubscriberId)||entry.Cursor==null||
                entry.Cursor.Revision<=0||entry.Cursor.Index<0||!incoming.TryAdd(entry.SubscriberId,entry.Cursor))return false;
        foreach(var p in incoming)cursors.Add(p.Key,p.Value);
        return true;
    }
    public EventDeliveryResult Deliver(string subscriberId,TransactionCheckpoint checkpoint,
        Action<GeneticEvent> handler,Action<EventDeliverySnapshot> persist,int limit=100)
    {
        if(delivering)throw new InvalidOperationException("Reentrant event delivery.");
        if(string.IsNullOrWhiteSpace(subscriberId)||handler==null||persist==null||limit<=0||
            !TransactionCheckpointCodec.Valid(checkpoint))throw new ArgumentException("Invalid delivery request.");
        delivering=true;
        try
        {
            int count=0;
            var cursor=cursors.GetValueOrDefault(subscriberId);
            if(cursor!=null && !checkpoint.Receipts.Any(r=>r.Revision==cursor.Revision&&cursor.Index<r.Events.Count))
                throw new InvalidOperationException("Cursor is outside retained checkpoint history.");
            foreach(var e in checkpoint.Receipts.OrderBy(r=>r.Revision).SelectMany(r=>r.Events))
            {
                if(cursor!=null&&(e.Revision<cursor.Revision||e.Revision==cursor.Revision&&e.Index<=cursor.Index))continue;
                if(count>=limit)break;
                var next=new EventCursor(e.Revision,e.Index);
                try
                {
                    handler(e);
                    cursors[subscriberId]=next;
                    try {persist(Export());}
                    catch {if(cursor==null)cursors.Remove(subscriberId);else cursors[subscriberId]=cursor;throw;}
                }
                catch(Exception ex){return new(count,new(e,subscriberId,ex.GetType().Name));}
                cursor=next;count++;
            }
            return new(count);
        }
        finally {delivering=false;}
    }
}
