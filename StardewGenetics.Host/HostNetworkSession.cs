using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>通信及只读观察回执；Accepted/Observed 均不是业务事务结果。</summary>
internal enum NetworkStatus { Accepted, Rejected, Conflict, Unavailable, InvalidRequest, SessionMismatch, Observed }

internal sealed record NetworkPacket(string Kind,int ProtocolVersion,string SaveId,string RuntimeRevision,
    long Actor,string Nonce,string Session,string Connection,long ExpiresAt,string RequestId,
    string Operation,string Status,string Payload="")
{
    internal GeneticHandshake Handshake=>new(ProtocolVersion,SaveId,RuntimeRevision);
    internal static NetworkPacket Hello(GeneticHandshake handshake,long actor)=>new("hello",
        handshake.ProtocolVersion,handshake.SaveId,handshake.RuntimeRevision,actor,
        Guid.NewGuid().ToString("N"),"","",0,"","","");
    internal NetworkPacket Reply(string kind,NetworkStatus status)=>this with {Kind=kind,Status=status.ToString()};
}

/// <summary>严格限定封包字段、来源及只读观察回包；不接受库存写入载荷。</summary>
internal static class HostNetworkWire
{
    internal const string MessageType="Genetics.Protocol.A3.1";
    internal const string Probe="protocol.probe";
    internal const string Observe="inventory.observe";
    internal const int MaxBytes=2048;
    internal const int MaxViewBytes=MaxBytes+RemoteInventoryView.MaxPayloadBytes*2;
    private static readonly HashSet<string> Fields=new(StringComparer.Ordinal) {
        "Kind","ProtocolVersion","SaveId","RuntimeRevision","Actor","Nonce","Session",
        "Connection","ExpiresAt","RequestId","Operation","Status"
    };
    internal static bool TrustedSource(string modId,string type,string expectedMod,long sender,long local,
        bool knownPeer,bool sourceIsHost,bool localIsHost,long host)
        =>modId==expectedMod&&type==MessageType&&knownPeer&&sender!=local&&
            (localIsHost?!sourceIsHost&&local==host:sourceIsHost&&sender==host);

    internal static string Encode(NetworkPacket p)=>p.Payload==""?JsonSerializer.Serialize(new {
        p.Kind,p.ProtocolVersion,p.SaveId,p.RuntimeRevision,p.Actor,p.Nonce,p.Session,
        p.Connection,p.ExpiresAt,p.RequestId,p.Operation,p.Status
    }):JsonSerializer.Serialize(new {
        p.Kind,p.ProtocolVersion,p.SaveId,p.RuntimeRevision,p.Actor,p.Nonce,p.Session,
        p.Connection,p.ExpiresAt,p.RequestId,p.Operation,p.Status,p.Payload
    });
    internal static bool Token(string? value)=>value!=null&&Guid.TryParseExact(value,"N",out _)&&value.Length==32;
    internal static bool TryDecode(string? raw,out NetworkPacket? packet,bool allowInventoryView=false)
    {
        packet=null;
        int limit=allowInventoryView?MaxViewBytes:MaxBytes;
        if(raw==null||raw.Length>limit||Encoding.UTF8.GetByteCount(raw)>limit)return false;
        try
        {
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions {MaxDepth=2});
            if(doc.RootElement.ValueKind!=JsonValueKind.Object)return false;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var property in doc.RootElement.EnumerateObject())
                if((!Fields.Contains(property.Name)&&!(allowInventoryView&&property.Name=="Payload"))||
                    !seen.Add(property.Name))return false;
            if(!Fields.All(seen.Contains))return false;
            bool hasPayload=seen.Contains("Payload");
            if(!hasPayload&&Encoding.UTF8.GetByteCount(raw)>MaxBytes)return false;
            var root=doc.RootElement;
            string ReadText(string name)=>root.GetProperty(name).GetString()!;
            var p=new NetworkPacket(ReadText("Kind"),root.GetProperty("ProtocolVersion").GetInt32(),
                ReadText("SaveId"),ReadText("RuntimeRevision"),root.GetProperty("Actor").GetInt64(),
                ReadText("Nonce"),ReadText("Session"),ReadText("Connection"),root.GetProperty("ExpiresAt").GetInt64(),
                ReadText("RequestId"),ReadText("Operation"),ReadText("Status"),hasPayload?ReadText("Payload"):"");
            if(p.Kind==null||p.SaveId==null||p.SaveId.Length is <1 or >128||
                p.RuntimeRevision==null||p.RuntimeRevision.Length is <1 or >128||
                !Token(p.Nonce)||p.Session==null||p.Connection==null||p.RequestId==null||
                p.Operation==null||p.Operation.Length>64||p.Status==null||p.Status.Length>32||
                p.ExpiresAt<0)return false;
            if(p.Session!=""&&!Token(p.Session)||p.Connection!=""&&!Token(p.Connection)||
                p.RequestId!=""&&!Token(p.RequestId))return false;
            if(hasPayload&&(p.Kind!="result"||p.Operation!=Observe||p.Status!=NetworkStatus.Observed.ToString()||
                p.Payload==null||RemoteInventoryView.Decode(p.Payload)==null))return false;
            if(!hasPayload&&p.Status==NetworkStatus.Observed.ToString())return false;
            packet=p;
            return true;
        }
        catch(JsonException){return false;}
        catch(ArgumentException){return false;}
        catch(InvalidOperationException){return false;}
        catch(FormatException){return false;}
    }

    internal static bool HasSession(NetworkPacket p)=>Token(p.Session)&&Token(p.Connection)&&p.ExpiresAt>0;
    internal static bool NoRequest(NetworkPacket p)=>p.RequestId==""&&p.Operation=="";
    internal static bool IsReply(NetworkPacket p,NetworkStatus status)=>p.Status==status.ToString();
}

/// <summary>主机游戏线程上的有界握手及只读探测/观察队列，不持有任何业务执行器。</summary>
internal sealed class HostNetworkSession
{
    internal const int MaxPeers=32, MaxQueue=64, MaxRequests=64, MaxPerSecond=12;
    internal const long LeaseMs=30000, QueueMs=3000;
    private readonly GeneticHandshake handshake;
    private readonly Func<long,RemoteInventoryView?>? observe;
    private readonly string session=Guid.NewGuid().ToString("N");
    private readonly Dictionary<long,Peer> peers=new();
    private readonly Queue<(long Sender,NetworkPacket Packet,long Received)> queue=new();

    private sealed class Peer
    {
        internal long Window;
        internal int Count;
        internal NetworkPacket? Challenge;
        internal bool Confirmed;
        // 仅探测/只读观察去重，不替代 Core 回执或实际事务幂等。
        internal Dictionary<string,(string Operation,NetworkStatus? Status)> Requests=new(StringComparer.Ordinal);
    }

    internal HostNetworkSession(GeneticHandshake handshake,Func<long,RemoteInventoryView?>? observe=null)
    {this.handshake=handshake;this.observe=observe;}
    internal int QueueCount=>queue.Count;
    // 保存开始后即使没有游戏 tick，也不允许等待请求跨越保存边界。
    internal void Suspend()
    {
        queue.Clear();
        foreach(var peer in peers.Values)
        {
            peer.Challenge=null;peer.Confirmed=false;peer.Requests.Clear();
        }
    }
    internal void Disconnect(long id)
    {
        peers.Remove(id);
        int count=queue.Count;
        for(int i=0;i<count;i++)
        {
            var pending=queue.Dequeue();
            if(pending.Sender!=id)queue.Enqueue(pending);
        }
    }

    // 必须先通过实际传输层的 peer 身份检查；不由包中的 Actor 创建身份。
    internal bool Admit(long sender,long now)
    {
        if(!peers.TryGetValue(sender,out var peer))
        {
            if(peers.Count>=MaxPeers)return false;
            peers.Add(sender,peer=new Peer {Window=now});
        }
        if(now-peer.Window>=1000) {peer.Window=now;peer.Count=0;}
        if(peer.Count>=MaxPerSecond)return false;
        peer.Count++;
        return true;
    }

    internal NetworkPacket? Receive(long sender,NetworkPacket p,long now,bool ready)
    {
        NetworkPacket Error(NetworkStatus status)=>p.Reply("error",status) with {Payload=""};
        if(!peers.TryGetValue(sender,out var peer)||p.Actor!=sender)return Error(NetworkStatus.Rejected);
        if(!GeneticHostProtocol.HandshakesMatch(handshake,p.Handshake))return Error(NetworkStatus.Rejected);
        if(p.Status!=""||p.Payload!="")return Error(NetworkStatus.InvalidRequest);
        if(!ready)return Error(NetworkStatus.Unavailable);
        if(p.Kind=="hello")
        {
            if(p.Session!=""||p.Connection!=""||p.ExpiresAt!=0||!HostNetworkWire.NoRequest(p))
                return Error(NetworkStatus.InvalidRequest);
            // 同一 hello 重发复用挑战，不刷新过期窗口。
            if(peer.Challenge is { } old&&old.Nonce==p.Nonce)
                return now<old.ExpiresAt?old:Error(NetworkStatus.SessionMismatch);
            peer.Confirmed=false;
            peer.Requests.Clear();
            peer.Challenge=p with {Kind="challenge",Session=session,Connection=Guid.NewGuid().ToString("N"),
                ExpiresAt=now+LeaseMs,Status=NetworkStatus.Accepted.ToString()};
            return peer.Challenge;
        }
        if(!Matches(peer,p,now))return Error(NetworkStatus.SessionMismatch);
        if(p.Kind=="confirm")
        {
            if(!HostNetworkWire.NoRequest(p))return Error(NetworkStatus.InvalidRequest);
            peer.Confirmed=true;
            return p.Reply("ready",NetworkStatus.Accepted);
        }
        if(p.Kind!="request"||!HostNetworkWire.Token(p.RequestId))
            return Error(NetworkStatus.InvalidRequest);
        if(!peer.Confirmed)return Error(NetworkStatus.Rejected);
        if(peer.Requests.TryGetValue(p.RequestId,out var prior))
            return p.Operation!=prior.Operation?Error(NetworkStatus.Conflict):
                !prior.Status.HasValue?null:prior.Operation==HostNetworkWire.Observe
                    ?Error(NetworkStatus.Unavailable):p.Reply("result",prior.Status.Value);
        if(p.Operation!=HostNetworkWire.Probe&&(p.Operation!=HostNetworkWire.Observe||observe==null))
            return Error(NetworkStatus.InvalidRequest);
        if(queue.Count>=MaxQueue||peer.Requests.Count>=MaxRequests)return Error(NetworkStatus.Unavailable);
        peer.Requests.Add(p.RequestId,(p.Operation,null));
        queue.Enqueue((sender,p,now));
        return null;
    }

    private bool Matches(Peer peer,NetworkPacket p,long now)=>peer.Challenge is { } c&&
        p.Session==session&&p.Connection==c.Connection&&p.Nonce==c.Nonce&&
        p.ExpiresAt==c.ExpiresAt&&now<c.ExpiresAt;

    internal void Drain(long now,bool ready,Func<long,bool> connected,Action<long,NetworkPacket> reply)
    {
        for(int i=0;i<8&&queue.Count>0;i++)
        {
            var (sender,p,received)=queue.Dequeue();
            if(!connected(sender)){Disconnect(sender);continue;}
            if(!peers.TryGetValue(sender,out var peer)||!Matches(peer,p,now)||!peer.Confirmed)continue;
            var status=!ready?NetworkStatus.Unavailable:now-received>=QueueMs?
                NetworkStatus.Rejected:NetworkStatus.Accepted;
            string payload="";
            if(status==NetworkStatus.Accepted&&p.Operation==HostNetworkWire.Observe)
            {
                // 已通过当前会话/peer/租期/保存门禁，仅读取主机观察，不派发任何事务。
                try{payload=observe?.Invoke(sender)?.Encode()??"";}
                catch(Exception){payload="";}
                status=payload==""?NetworkStatus.Unavailable:NetworkStatus.Observed;
                if(payload!=""&&Encoding.UTF8.GetByteCount(HostNetworkWire.Encode(
                    p.Reply("result",status) with {Payload=payload}))>HostNetworkWire.MaxViewBytes)
                {payload="";status=NetworkStatus.Unavailable;}
            }
            peer.Requests[p.RequestId]=(p.Operation,status);
            reply(sender,p.Reply("result",status) with {Payload=payload});
        }
    }
}

/// <summary>客机维护握手、探测及本玩家只读观察视图，不进行本地事务。</summary>
internal sealed class HostNetworkClient
{
    private readonly GeneticHandshake handshake;
    private readonly long actor;
    private readonly bool observeInventory;
    private NetworkPacket? hello,challenge,probe,observation;
    private long nextHello;
    internal bool Ready {get;private set;}
    internal NetworkStatus? LastResult {get;private set;}
    // 连接代际失效时丢弃观察视图；该视图不授权任何库存写入。
    internal GeneticClientCache? Cache {get;private set;}
    internal RemoteInventoryView? InventoryView {get;private set;}
    internal HostNetworkClient(GeneticHandshake handshake,long actor,bool observeInventory=false)
    {this.handshake=handshake;this.actor=actor;this.observeInventory=observeInventory;}

    internal void Clear()
    {
        Ready=false;LastResult=null;hello=challenge=probe=observation=null;nextHello=0;InventoryView=null;
        Cache?.Clear();Cache=null;
    }

    internal NetworkPacket? Tick(long now)
    {
        if(now<nextHello)return null;
        Clear();
        nextHello=now+10000;
        return hello=NetworkPacket.Hello(handshake,actor);
    }

    // trustedHost 来自适配器实际连接身份，不从包内确定。
    internal NetworkPacket? Receive(NetworkPacket p,bool trustedHost,long now)
    {
        if(!trustedHost||hello==null||p.Actor!=actor||p.Nonce!=hello.Nonce||
            !GeneticHostProtocol.HandshakesMatch(handshake,p.Handshake))return null;
        if(now>=nextHello){Clear();return null;}
        if(p.Kind=="challenge"&&challenge==null&&HostNetworkWire.HasSession(p)&&
            HostNetworkWire.NoRequest(p)&&HostNetworkWire.IsReply(p,NetworkStatus.Accepted))
        {
            challenge=p;
            return p with {Kind="confirm",Status=""};
        }
        if(p.Kind=="error"&&challenge==null&&p.Session==""&&p.Connection==""&&
            p.ExpiresAt==0&&HostNetworkWire.NoRequest(p)&&TryStatus(p,out var helloError)&&
            helloError!=NetworkStatus.Accepted)
        {
            RejectAttempt(helloError,now);
            return null;
        }
        if(challenge==null||p.Session!=challenge.Session||p.Connection!=challenge.Connection||
            p.ExpiresAt!=challenge.ExpiresAt)return null;
        if(p.Kind=="error"&&TryStatus(p,out var error)&&error!=NetworkStatus.Accepted&&
            (probe==null?HostNetworkWire.NoRequest(p):p.RequestId==probe.RequestId&&p.Operation==probe.Operation))
        {
            RejectAttempt(error,now);
            return null;
        }
        if(p.Kind=="ready"&&!Ready&&HostNetworkWire.NoRequest(p)&&
            HostNetworkWire.IsReply(p,NetworkStatus.Accepted))
        {
            Ready=true;
            Cache=new GeneticClientCache(handshake,p.Session+":"+p.Connection);
            nextHello=now+20000;
            return probe=p with {Kind="request",Status="",Operation=HostNetworkWire.Probe,
                RequestId=Guid.NewGuid().ToString("N")};
        }
        if(Ready&&probe!=null&&p.Kind=="result"&&p.RequestId==probe.RequestId&&p.Operation==probe.Operation&&
            TryStatus(p,out var status))
        {
            if(status==NetworkStatus.Accepted&&p.Payload=="")
            {
                LastResult=status;probe=null;
                if(observeInventory)return observation=p with {Kind="request",Status="",Operation=HostNetworkWire.Observe,
                    RequestId=Guid.NewGuid().ToString("N")};
            }
            else RejectAttempt(status,now);
        }
        if(Ready&&observation!=null&&p.RequestId==observation.RequestId&&p.Operation==HostNetworkWire.Observe&&
            (p.Kind is "result" or "error"))
        {
            observation=null;
            Cache?.Clear();InventoryView=null;
            if(p.Kind=="result"&&p.Status==NetworkStatus.Observed.ToString()&&
                RemoteInventoryView.Decode(p.Payload) is { } view&&
                Cache?.Replace(view.ToCache(handshake,p.Session+":"+p.Connection))==true)
                InventoryView=view;
        }
        return null;
    }
    private void RejectAttempt(NetworkStatus status,long now)
    {
        Clear();
        LastResult=status;nextHello=now+10000;
    }
    private static bool TryStatus(NetworkPacket p,out NetworkStatus status)
        =>Enum.TryParse(p.Status,out status)&&Enum.IsDefined(typeof(NetworkStatus),status)&&p.Status==status.ToString();
}
