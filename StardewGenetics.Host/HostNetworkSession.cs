using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>通信及只读观察回执；Accepted/Observed 均不是业务事务结果。
/// Authorized/Executed/NotExecuted/Committed/Pending/Quarantined 仅为远端协同事务的受控裁决信号。</summary>
internal enum NetworkStatus { Accepted, Rejected, Conflict, Unavailable, InvalidRequest, SessionMismatch, Observed,
    Authorized, Executed, NotExecuted, Indeterminate, Committed, Pending, Quarantined }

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
    internal static bool TryDecode(string? raw,out NetworkPacket? packet,bool allowPayload=false)
    {
        packet=null;
        int limit=allowPayload?MaxViewBytes:MaxBytes;
        if(raw==null||raw.Length>limit||Encoding.UTF8.GetByteCount(raw)>limit)return false;
        try
        {
            using var doc=JsonDocument.Parse(raw,new JsonDocumentOptions {MaxDepth=2});
            if(doc.RootElement.ValueKind!=JsonValueKind.Object)return false;
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var property in doc.RootElement.EnumerateObject())
                if((!Fields.Contains(property.Name)&&!(allowPayload&&property.Name=="Payload"))||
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
            if(hasPayload)
            {
                bool view=p.Kind=="result"&&p.Operation==Observe&&
                    p.Status==NetworkStatus.Observed.ToString()&&
                    RemoteInventoryView.Decode(p.Payload)!=null;
                bool authorization=p.Kind=="authorization"&&
                    p.Status==NetworkStatus.Authorized.ToString()&&
                    (HostRemoteTransactionOperations.Allowed(p.Operation)
                        ?HostInventoryAuthorization.Decode(p.Payload) is { } authorizationValue&&
                            authorizationValue.Actor==p.Actor&&authorizationValue.RequestId==p.RequestId&&
                            authorizationValue.Operation==p.Operation&&
                            authorizationValue.TransactionId==
                                HostInventoryAuthorization.TransactionIdOf(p.Actor,p.RequestId)
                        :HostRemoteFieldOperations.Allowed(p.Operation)&&
                            HostFieldAuthorization.Decode(p.Payload) is { } fieldAuthorization&&
                            fieldAuthorization.Actor==p.Actor&&fieldAuthorization.RequestId==p.RequestId&&
                            fieldAuthorization.Operation==p.Operation&&
                            fieldAuthorization.TransactionId==
                                HostInventoryAuthorization.TransactionIdOf(p.Actor,p.RequestId)||
                         HostRemoteStorageOperations.Allowed(p.Operation)&&
                            HostStorageAuthorization.Decode(p.Payload) is { } storageAuthorization&&
                            storageAuthorization.Actor==p.Actor&&storageAuthorization.RequestId==p.RequestId&&
                            storageAuthorization.Operation==p.Operation&&
                            storageAuthorization.TransactionId==
                                HostInventoryAuthorization.TransactionIdOf(p.Actor,p.RequestId));
                bool execution=p.Kind=="execution"&&
                    (p.Operation==HostRemoteTransactionOperations.Split||
                        HostRemoteFieldOperations.Allowed(p.Operation)||
                        HostRemoteStorageOperations.Allowed(p.Operation))&&
                    (p.Status==NetworkStatus.Executed.ToString()||
                        p.Status==NetworkStatus.NotExecuted.ToString()||
                        p.Status==NetworkStatus.Indeterminate.ToString())&&
                    RemoteExecutionEvidence.Decode(p.Payload) is { } executionValue&&
                    executionValue.Actor==p.Actor&&executionValue.Operation==p.Operation&&
                    executionValue.TransactionId==
                        HostInventoryAuthorization.TransactionIdOf(p.Actor,p.RequestId)&&
                    (p.Status==NetworkStatus.Indeterminate.ToString()
                        ?executionValue.Uncertain&&!executionValue.Applied
                        :p.Status==NetworkStatus.Executed.ToString()
                            ?executionValue.Applied&&!executionValue.Uncertain
                            :!executionValue.Applied&&!executionValue.Uncertain);
                bool split=p.Kind=="request"&&p.Status==""&&
                    p.Operation==HostRemoteTransactionOperations.Split&&
                    p.RequestId!=""&&p.Operation!=""&&
                    RemoteSplitRequest.Decode(p.Payload)!=null;
                bool fieldRequest=p.Kind=="request"&&p.Status==""&&
                    HostRemoteFieldOperations.Allowed(p.Operation)&&
                    p.RequestId!=""&&FieldPayloadMatches(p.Operation,p.Payload);
                bool storageRequest=p.Kind=="request"&&p.Status==""&&
                    HostRemoteStorageOperations.Allowed(p.Operation)&&
                    p.RequestId!=""&&StoragePayloadMatches(p.Operation,p.Payload);
                bool query=p.Kind=="query"&&p.Status==""&&
                    p.RequestId!=""&&p.Operation!=""&&
                    (p.Operation==HostRemoteTransactionOperations.Split&&
                        RemoteSplitRequest.Decode(p.Payload)!=null||
                     HostRemoteFieldOperations.Allowed(p.Operation)&&
                        FieldPayloadMatches(p.Operation,p.Payload)||
                     HostRemoteStorageOperations.Allowed(p.Operation)&&
                        StoragePayloadMatches(p.Operation,p.Payload));
                if(!(view||authorization||execution||split||fieldRequest||storageRequest||query))return false;
            }
            if(!hasPayload&&(p.Kind=="query"||p.Status==NetworkStatus.Observed.ToString()||
                p.Status==NetworkStatus.Authorized.ToString()||
                p.Status==NetworkStatus.Executed.ToString()||
                p.Status==NetworkStatus.NotExecuted.ToString()||
                p.Status==NetworkStatus.Indeterminate.ToString()))return false;
            packet=p;
            return true;
        }
        catch(JsonException){return false;}
        catch(ArgumentException){return false;}
        catch(InvalidOperationException){return false;}
        catch(FormatException){return false;}
    }

    private static bool FieldPayloadMatches(string operation,string payload)
        =>RemoteFieldRequest.Decode(payload) is { } request&&request.Operation==operation;

    private static bool StoragePayloadMatches(string operation,string payload)
        =>RemoteStorageRequest.Decode(payload) is { } request&&request.Operation==operation;

    internal static bool HasSession(NetworkPacket p)=>Token(p.Session)&&Token(p.Connection)&&p.ExpiresAt>0;
    internal static bool NoRequest(NetworkPacket p)=>p.RequestId==""&&p.Operation=="";
    internal static bool IsReply(NetworkPacket p,NetworkStatus status)=>p.Status==status.ToString();
}

/// <summary>主机游戏线程上的有界握手及只读探测/观察队列；执行报告经注入委托转交裁决器，不持有业务执行器。</summary>
internal sealed class HostNetworkSession
{
    internal const int MaxPeers=32, MaxQueue=64, MaxRequests=64, MaxPerSecond=12;
    internal const long LeaseMs=30000, QueueMs=3000;
    private readonly GeneticHandshake handshake;
    private readonly Func<long,RemoteInventoryView?>? observe;
    private readonly Func<long,NetworkPacket,NetworkPacket?>? execute;
    private readonly Func<long,NetworkPacket,NetworkPacket?>? split;
    private readonly Func<long,NetworkPacket,NetworkPacket?>? field;
    private readonly Func<long,NetworkPacket,NetworkPacket?>? storage;
    private readonly string session=Guid.NewGuid().ToString("N");
    private readonly Dictionary<long,Peer> peers=new();
    private readonly Queue<(long Sender,NetworkPacket Packet,long Received,bool QueryOnly)> queue=new();

    private sealed class Peer
    {
        internal long Window;
        internal int Count;
        internal NetworkPacket? Challenge;
        internal bool Confirmed;
        // 仅协议请求去重，不替代 Core 回执或实际事务幂等；拆分请求额外绑定载荷哈希与完整回执。
        internal Dictionary<string,RequestRecord> Requests=new(StringComparer.Ordinal);
    }

    private sealed class RequestRecord
    {
        internal string Operation="";
        internal string? PayloadHash;
        internal NetworkStatus? Status;
        internal NetworkPacket? Reply;
    }

    internal HostNetworkSession(GeneticHandshake handshake,Func<long,RemoteInventoryView?>? observe=null,
        Func<long,NetworkPacket,NetworkPacket?>? execute=null,
        Func<long,NetworkPacket,NetworkPacket?>? split=null,
        Func<long,NetworkPacket,NetworkPacket?>? field=null,
        Func<long,NetworkPacket,NetworkPacket?>? storage=null)
    {this.handshake=handshake;this.observe=observe;this.execute=execute;this.split=split;this.field=field;this.storage=storage;}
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
        =>Receive(sender,p,now,ready,ready);

    /// <summary>分离通信/证据接收门禁与业务授权门禁：保存冻结或开放事务期间仍允许已认证客机回传证据，
    /// 但新的远端请求只在授权门禁允许时进入队列；重复拆分请求查询由协调器最新裁决决定回执。</summary>
    internal NetworkPacket? Receive(long sender,NetworkPacket p,long now,bool sessionReady,bool authorizeReady)
    {
        NetworkPacket Error(NetworkStatus status)=>p.Reply("error",status) with {Payload=""};
        if(!peers.TryGetValue(sender,out var peer)||p.Actor!=sender)return Error(NetworkStatus.Rejected);
        if(!GeneticHostProtocol.HandshakesMatch(handshake,p.Handshake))return Error(NetworkStatus.Rejected);
        bool splitRequest=p.Kind=="request"&&p.Status==""&&
            (p.Operation==HostRemoteTransactionOperations.Split||
                HostRemoteFieldOperations.Allowed(p.Operation)||
                HostRemoteStorageOperations.Allowed(p.Operation))&&p.Payload!="";
        bool splitQuery=p.Kind=="query"&&p.Status==""&&
            (p.Operation==HostRemoteTransactionOperations.Split||
                HostRemoteFieldOperations.Allowed(p.Operation)||
                HostRemoteStorageOperations.Allowed(p.Operation))&&p.Payload!="";
        if(p.Kind!="execution"&&!splitRequest&&!splitQuery&&(p.Status!=""||p.Payload!=""))
            return Error(NetworkStatus.InvalidRequest);
        if(!sessionReady)return Error(NetworkStatus.Unavailable);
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
        if(p.Kind=="execution")
        {
            // 执行报告只允许 Executed/NotExecuted/Indeterminate；所有有效证据交由协调器裁决，
            // 相同证据保持幂等，冲突/迟到 Uncertain 不由传输层静默丢弃。
            if(!HostNetworkWire.Token(p.RequestId)||
                (p.Operation!=HostRemoteTransactionOperations.Split&&
                    !HostRemoteFieldOperations.Allowed(p.Operation)&&
                    !HostRemoteStorageOperations.Allowed(p.Operation))||p.Payload==""||
                !(p.Status==NetworkStatus.Executed.ToString()||
                    p.Status==NetworkStatus.NotExecuted.ToString()||
                    p.Status==NetworkStatus.Indeterminate.ToString()))
                return Error(NetworkStatus.InvalidRequest);
            if(!peer.Confirmed)return Error(NetworkStatus.Rejected);
            return execute?.Invoke(sender,p)??Error(NetworkStatus.Unavailable);
        }
        bool isQuery=p.Kind=="query";
        if((p.Kind!="request"&&!isQuery)||!HostNetworkWire.Token(p.RequestId))
            return Error(NetworkStatus.InvalidRequest);
        if(!peer.Confirmed)return Error(NetworkStatus.Rejected);
        bool isSplit=p.Operation==HostRemoteTransactionOperations.Split;
        bool isField=HostRemoteFieldOperations.Allowed(p.Operation);
        bool isStorage=HostRemoteStorageOperations.Allowed(p.Operation);
        bool isObserve=p.Operation==HostNetworkWire.Observe;
        bool validRequestPayload;
        if(isSplit)
            validRequestPayload=p.Payload!=""&&RemoteSplitRequest.Decode(p.Payload)!=null;
        else if(isField)
        {
            var fieldRequest=p.Payload!=""?RemoteFieldRequest.Decode(p.Payload):null;
            validRequestPayload=fieldRequest!=null&&fieldRequest.Operation==p.Operation;
        }
        else if(isStorage)
        {
            var storageRequest=p.Payload!=""?RemoteStorageRequest.Decode(p.Payload):null;
            validRequestPayload=storageRequest!=null&&storageRequest.Operation==p.Operation;
        }
        else validRequestPayload=false;
        if(isQuery)
        {
            // 历史事务结果查询与申请显式区分：不进入请求授权校验、不创建候选，也不受业务授权门禁限制。
            if(!validRequestPayload)return Error(NetworkStatus.InvalidRequest);
            if(queue.Count>=MaxQueue)return Error(NetworkStatus.Unavailable);
            queue.Enqueue((sender,p,now,true));
            return null;
        }
        string? payloadHash=(isSplit||isField||isStorage)&&p.Payload!=""?PayloadHash(p.Payload):null;
        if(peer.Requests.TryGetValue(p.RequestId,out var prior))
        {
            if(p.Operation!=prior.Operation)return Error(NetworkStatus.Conflict);
            if((isSplit||isField||isStorage)&&prior.PayloadHash!=payloadHash)return Error(NetworkStatus.Conflict);
            if(prior.Status==null&&prior.Reply==null)return null;
            if(isSplit||isField||isStorage)
            {
                // 已完成事务请求重复发送按历史查询语义交由处理链返回最新状态，不重新准备候选或签发授权。
                if(queue.Count>=MaxQueue)return Error(NetworkStatus.Unavailable);
                prior.Status=null;prior.Reply=null;
                queue.Enqueue((sender,p with {Kind="query"},now,true));
                return null;
            }
            return prior.Operation==HostNetworkWire.Observe
                ?Error(NetworkStatus.Unavailable):
                prior.Status.HasValue?p.Reply("result",prior.Status.Value):Error(NetworkStatus.Unavailable);
        }
        if(p.Operation!=HostNetworkWire.Probe&&!(isObserve&&observe!=null)&&
            !(isSplit&&split!=null)&&!(isField&&field!=null)&&!(isStorage&&storage!=null))
            return Error(NetworkStatus.InvalidRequest);
        if((isSplit||isField||isStorage)&&!validRequestPayload)
            return Error(NetworkStatus.InvalidRequest);
        if(!isSplit&&!isField&&!isStorage&&p.Payload!="")return Error(NetworkStatus.InvalidRequest);
        // 新远端授权/请求必须通过业务授权门禁；仅证据回传与状态查询不依赖本地事务发起权限。
        if((isSplit||isField||isStorage)&&!authorizeReady)return Error(NetworkStatus.Unavailable);
        if(queue.Count>=MaxQueue||peer.Requests.Count>=MaxRequests)return Error(NetworkStatus.Unavailable);
        peer.Requests.Add(p.RequestId,new RequestRecord{Operation=p.Operation,PayloadHash=payloadHash});
        queue.Enqueue((sender,p,now,false));
        return null;
    }

    private bool Matches(Peer peer,NetworkPacket p,long now)=>peer.Challenge is { } c&&
        p.Session==session&&p.Connection==c.Connection&&p.Nonce==c.Nonce&&
        p.ExpiresAt==c.ExpiresAt&&now<c.ExpiresAt;

    internal static string PayloadHash(string payload)
        =>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(payload)));

    /// <summary>向已握手客机签发受控授权；授权范围、材料与数量由 Host 裁决器决定。</summary>
    internal NetworkPacket? Authorize(long target,HostInventoryAuthorization authorization)
    {
        if(authorization==null||!peers.TryGetValue(target,out var peer)||!peer.Confirmed||
            peer.Challenge is not { } c||authorization.Actor!=target)return null;
        string? payload=authorization.Encode();
        if(payload==null)return null;
        return new NetworkPacket("authorization",handshake.ProtocolVersion,handshake.SaveId,
            handshake.RuntimeRevision,target,c.Nonce,c.Session,c.Connection,c.ExpiresAt,
            authorization.RequestId,authorization.Operation,NetworkStatus.Authorized.ToString(),payload);
    }

    /// <summary>向已握手客机签发普通田间受控授权；授权范围、材料与物品规格由 Host 决定。</summary>
    internal NetworkPacket? AuthorizeField(long target,HostFieldAuthorization authorization)
    {
        if(authorization==null||!peers.TryGetValue(target,out var peer)||!peer.Confirmed||
            peer.Challenge is not { } c||authorization.Actor!=target)return null;
        string? payload=authorization.Encode();
        if(payload==null)return null;
        return new NetworkPacket("authorization",handshake.ProtocolVersion,handshake.SaveId,
            handshake.RuntimeRevision,target,c.Nonce,c.Session,c.Connection,c.ExpiresAt,
            authorization.RequestId,authorization.Operation,NetworkStatus.Authorized.ToString(),payload);
    }

    internal void Drain(long now,bool ready,Func<long,bool> connected,Action<long,NetworkPacket> reply)
        =>Drain(now,ready,ready,connected,reply);

    /// <summary>分离通信可用性与新请求授权门禁；重复拆分状态查询及证据回传由协调器当前裁决处理。</summary>
    internal void Drain(long now,bool sessionReady,bool authorizeReady,Func<long,bool> connected,
        Action<long,NetworkPacket> reply)
    {
        for(int i=0;i<8&&queue.Count>0;i++)
        {
            var (sender,p,received,queryOnly)=queue.Dequeue();
            if(!connected(sender)){Disconnect(sender);continue;}
            if(!peers.TryGetValue(sender,out var peer)||!Matches(peer,p,now)||!peer.Confirmed)continue;
            var status=!sessionReady?NetworkStatus.Unavailable:now-received>=QueueMs?
                NetworkStatus.Rejected:NetworkStatus.Accepted;
            bool isSplit=p.Operation==HostRemoteTransactionOperations.Split;
            bool isField=HostRemoteFieldOperations.Allowed(p.Operation);
            bool isStorage=HostRemoteStorageOperations.Allowed(p.Operation);
            if(status==NetworkStatus.Accepted&&(isSplit||isField||isStorage)&&
                !queryOnly&&!authorizeReady)status=NetworkStatus.Unavailable;
            string payload="";
            NetworkPacket response;
            if(status==NetworkStatus.Accepted&&p.Operation==HostNetworkWire.Observe)
            {
                // 已通过当前会话/peer/租期/保存门禁，仅读取主机观察，不派发任何事务。
                try{payload=observe?.Invoke(sender)?.Encode()??"";}
                catch(Exception){payload="";}
                status=payload==""?NetworkStatus.Unavailable:NetworkStatus.Observed;
                if(payload!=""&&Encoding.UTF8.GetByteCount(HostNetworkWire.Encode(
                    p.Reply("result",status) with {Payload=payload}))>HostNetworkWire.MaxViewBytes)
                {payload="";status=NetworkStatus.Unavailable;}
                response=p.Reply("result",status) with {Payload=payload};
            }
            else if(status==NetworkStatus.Accepted&&isSplit)
            {
                // 拆分意图由 Host 游戏线程上的受控处理链生成候选与授权，或返回既有裁决。
                try{response=split?.Invoke(sender,p)??p.Reply("result",NetworkStatus.Unavailable);}
                catch(Exception){response=p.Reply("result",NetworkStatus.Unavailable);}
                if(response.RequestId!=p.RequestId||response.Operation!=p.Operation||response.Status=="")
                    response=p.Reply("result",NetworkStatus.Unavailable);
            }
            else if(status==NetworkStatus.Accepted&&isField)
            {
                // 普通田间意图由 Host 处理链验证、生成候选/授权或直接执行，不修改发送者身份。
                try{response=field?.Invoke(sender,p)??p.Reply("result",NetworkStatus.Unavailable);}
                catch(Exception){response=p.Reply("result",NetworkStatus.Unavailable);}
                if(response.RequestId!=p.RequestId||response.Operation!=p.Operation||response.Status=="")
                    response=p.Reply("result",NetworkStatus.Unavailable);
            }
            else if(status==NetworkStatus.Accepted&&isStorage)
            {
                // 容器/商店/出货/消耗意图由 Host 处理链验证、生成候选/授权或直接执行，不修改发送者身份。
                try{response=storage?.Invoke(sender,p)??p.Reply("result",NetworkStatus.Unavailable);}
                catch(Exception){response=p.Reply("result",NetworkStatus.Unavailable);}
                if(response.RequestId!=p.RequestId||response.Operation!=p.Operation||response.Status=="")
                    response=p.Reply("result",NetworkStatus.Unavailable);
            }
            else response=p.Reply("result",status) with {Payload=""};
            if((p.Kind=="request"||queryOnly)&&peer.Requests.TryGetValue(p.RequestId,out var record))
            {
                record.Operation=p.Operation;
                record.Status=status;
                record.Reply=response;
            }
            reply(sender,response);
        }
    }
}

/// <summary>客机维护握手、探测、本玩家只读观察视图及受控授权执行；不进行本地事务。
/// 执行器缺失（真实远端写入门禁关闭）时只报告未执行，绝不修改库存。</summary>
internal sealed class HostNetworkClient
{
    private readonly GeneticHandshake handshake;
    private readonly long actor;
    private readonly bool observeInventory;
    private readonly Func<IReadOnlyList<int>,IReadOnlyList<RemoteSlotExpectation>?>? observeSlots;
    private readonly Func<HostInventoryAuthorization,IReadOnlyList<RemoteSlotExpectation>,
        RemoteExecutionOutcome?>? execute;
    private readonly Func<HostFieldAuthorization,IReadOnlyList<RemoteSlotExpectation>,
        RemoteExecutionOutcome?>? fieldExecute;
    private readonly Func<HostStorageAuthorization,IReadOnlyList<RemoteSlotExpectation>,
        RemoteExecutionOutcome?>? storageExecute;
    // 相同授权内容只执行一次并复用报告；连接代际变化不恢复已执行事务的执行权，容量有界。
    private readonly Dictionary<string,(string Hash,NetworkPacket Report,bool Confirmed)> executions=
        new(StringComparer.Ordinal);
    // 拆分意图与结果查询记录；重连后同一请求只查询既有结果，不重新生成授权。
    private readonly Dictionary<string,(string Hash,RemoteSplitRequest Request,NetworkStatus? Result)>
        splitRequests=new(StringComparer.Ordinal);
    // 普通田间意图与结果查询记录；与拆分事务分开保存，同样只查询既有结果。
    private readonly Dictionary<string,(string Hash,RemoteFieldRequest Request,NetworkStatus? Result)>
        fieldRequests=new(StringComparer.Ordinal);
    // A3.5 容器/商店/出货/消耗意图与结果查询记录；同一 Host 会话内保留。
    private readonly Dictionary<string,(string Hash,RemoteStorageRequest Request,NetworkStatus? Result)>
        storageRequests=new(StringComparer.Ordinal);
    // 重新认证后待回传的未确认执行证据；每条复用既有有界 executions，不重新执行或签发授权。
    private readonly Queue<string> pendingRetransmissions=new();
    private bool executionFaulted;
    private NetworkPacket? hello,challenge,probe,observation;
    private long nextHello;
    private long localExpiresAt;
    private string? hostSession;
    internal bool Ready {get;private set;}
    internal NetworkStatus? LastResult {get;private set;}
    // 连接代际失效时丢弃观察视图；该视图不授权任何库存写入。
    internal GeneticClientCache? Cache {get;private set;}
    internal RemoteInventoryView? InventoryView {get;private set;}
    internal HostNetworkClient(GeneticHandshake handshake,long actor,bool observeInventory=false,
        Func<IReadOnlyList<int>,IReadOnlyList<RemoteSlotExpectation>?>? observeSlots=null,
        Func<HostInventoryAuthorization,IReadOnlyList<RemoteSlotExpectation>,
            RemoteExecutionOutcome?>? execute=null,
        Func<HostFieldAuthorization,IReadOnlyList<RemoteSlotExpectation>,
            RemoteExecutionOutcome?>? fieldExecute=null,
        Func<HostStorageAuthorization,IReadOnlyList<RemoteSlotExpectation>,
            RemoteExecutionOutcome?>? storageExecute=null)
    {
        this.handshake=handshake;this.actor=actor;this.observeInventory=observeInventory;
        this.observeSlots=observeSlots;this.execute=execute;this.fieldExecute=fieldExecute;
        this.storageExecute=storageExecute;
    }

    internal void Clear()
    {
        Ready=false;LastResult=null;hello=challenge=probe=observation=null;nextHello=0;InventoryView=null;
        localExpiresAt=0;pendingRetransmissions.Clear();
        Cache?.Clear();Cache=null;
        // executions/splitRequests/executionFaulted 保留在同一 Host 存档会话内，避免重连后重复执行。
    }

    /// <summary>客机发起一次规范拆分意图请求；只传意图与预期前态，不传材料身份或候选结果。</summary>
    internal NetworkPacket? RequestSplit(string requestId,RemoteSplitRequest? request)
    {
        if(!Ready||challenge==null||!HostNetworkWire.Token(requestId)||request==null||!request.Valid())
            return null;
        string? payload=request.Encode();
        if(payload==null)return null;
        string hash=HostNetworkSession.PayloadHash(payload);
        if(splitRequests.TryGetValue(requestId,out var prior))
            return prior.Hash==hash?BuildSplitRequest(requestId,request,payload):null;
        if(splitRequests.Count>=HostNetworkSession.MaxRequests||executionFaulted)return null;
        splitRequests.Add(requestId,(hash,request,null));
        return BuildSplitRequest(requestId,request,payload);
    }

    /// <summary>按原请求身份发起历史结果查询；使用独立查询封包语义，不申请新事务或授权。</summary>
    internal NetworkPacket? QuerySplit(string requestId)
    {
        if(!Ready||challenge==null||!splitRequests.TryGetValue(requestId,out var entry))return null;
        string? payload=entry.Request.Encode();
        return payload==null?null:BuildSplitRequest(requestId,entry.Request,payload,query:true);
    }

    internal NetworkStatus? SplitResult(string requestId)
        =>splitRequests.TryGetValue(requestId,out var entry)?entry.Result:null;

    /// <summary>客机发起一次普通田间操作意图；只传意图与预期前态，不传材料身份或候选结果。</summary>
    internal NetworkPacket? RequestField(string requestId,RemoteFieldRequest? request)
    {
        if(!Ready||challenge==null||!HostNetworkWire.Token(requestId)||request==null||!request.Valid())
            return null;
        string? payload=request.Encode();
        if(payload==null)return null;
        string hash=HostNetworkSession.PayloadHash(payload);
        if(fieldRequests.TryGetValue(requestId,out var prior))
            return prior.Hash==hash&&prior.Request.Operation==request.Operation
                ?BuildFieldRequest(requestId,request,payload):null;
        if(fieldRequests.Count>=HostNetworkSession.MaxRequests||executionFaulted)return null;
        fieldRequests.Add(requestId,(hash,request,null));
        return BuildFieldRequest(requestId,request,payload);
    }

    /// <summary>按原请求身份发起普通田间历史结果查询；不申请新事务或授权。</summary>
    internal NetworkPacket? QueryField(string requestId)
    {
        if(!Ready||challenge==null||!fieldRequests.TryGetValue(requestId,out var entry))return null;
        string? payload=entry.Request.Encode();
        return payload==null?null:BuildFieldRequest(requestId,entry.Request,payload,query:true);
    }

    internal NetworkStatus? FieldResult(string requestId)
        =>fieldRequests.TryGetValue(requestId,out var entry)?entry.Result:null;

    /// <summary>客机发起一次容器/商店/出货/消耗意图；只传意图与预期前态，不传材料身份或金额结果。</summary>
    internal NetworkPacket? RequestStorage(string requestId,RemoteStorageRequest? request)
    {
        if(!Ready||challenge==null||!HostNetworkWire.Token(requestId)||request==null||!request.Valid())
            return null;
        string? payload=request.Encode();
        if(payload==null)return null;
        string hash=HostNetworkSession.PayloadHash(payload);
        if(storageRequests.TryGetValue(requestId,out var prior))
            return prior.Hash==hash&&prior.Request.Operation==request.Operation
                ?BuildStorageRequest(requestId,request,payload):null;
        if(storageRequests.Count>=HostNetworkSession.MaxRequests||executionFaulted)return null;
        storageRequests.Add(requestId,(hash,request,null));
        return BuildStorageRequest(requestId,request,payload);
    }

    /// <summary>按原请求身份查询 A3.5 历史裁决；不申请新事务或授权。</summary>
    internal NetworkPacket? QueryStorage(string requestId)
    {
        if(!Ready||challenge==null||!storageRequests.TryGetValue(requestId,out var entry))return null;
        string? payload=entry.Request.Encode();
        return payload==null?null:BuildStorageRequest(requestId,entry.Request,payload,query:true);
    }

    internal NetworkStatus? StorageResult(string requestId)
        =>storageRequests.TryGetValue(requestId,out var entry)?entry.Result:null;

    private NetworkPacket BuildStorageRequest(string requestId,RemoteStorageRequest request,string payload,
        bool query=false)
        =>new(query?"query":"request",handshake.ProtocolVersion,handshake.SaveId,handshake.RuntimeRevision,actor,
            challenge!.Nonce,challenge.Session,challenge.Connection,challenge.ExpiresAt,requestId,
            request.Operation,"",payload);

    private NetworkPacket BuildFieldRequest(string requestId,RemoteFieldRequest request,string payload,
        bool query=false)
        =>new(query?"query":"request",handshake.ProtocolVersion,handshake.SaveId,handshake.RuntimeRevision,actor,
            challenge!.Nonce,challenge.Session,challenge.Connection,challenge.ExpiresAt,requestId,
            request.Operation,"",payload);

    private NetworkPacket BuildSplitRequest(string requestId,RemoteSplitRequest request,string payload,
        bool query=false)
        =>new(query?"query":"request",handshake.ProtocolVersion,handshake.SaveId,handshake.RuntimeRevision,actor,
            challenge!.Nonce,challenge.Session,challenge.Connection,challenge.ExpiresAt,requestId,
            HostRemoteTransactionOperations.Split,"",payload);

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
            // Host 存档会话令牌变化代表主机已重载/新会话：旧执行报告与请求记录不得迁移到新会话执行权。
            if(hostSession!=null&&hostSession!=p.Session)
            {
                executions.Clear();
                splitRequests.Clear();
                fieldRequests.Clear();
                storageRequests.Clear();
                pendingRetransmissions.Clear();
                executionFaulted=false;
            }
            hostSession=p.Session;
            challenge=p;
            // 不使用 Host 绝对时钟值决定本地权限；按本地单调时钟从认证挑战接收起维护保守有效窗口。
            localExpiresAt=now>long.MaxValue-HostNetworkSession.LeaseMs
                ?long.MaxValue:now+HostNetworkSession.LeaseMs;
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
        if(now>=localExpiresAt)
        {
            Clear();
            return null;
        }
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
            pendingRetransmissions.Clear();
            foreach(var id in executions.Where(pair=>!pair.Value.Confirmed)
                .Select(pair=>pair.Key).OrderBy(id=>id,StringComparer.Ordinal))
                pendingRetransmissions.Enqueue(id);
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
        if(Ready&&p.Kind=="authorization"&&HostNetworkWire.IsReply(p,NetworkStatus.Authorized)&&
            HostNetworkWire.Token(p.RequestId)&&HostRemoteTransactionOperations.Allowed(p.Operation)&&
            HostInventoryAuthorization.Decode(p.Payload) is { } authorization)
        {
            // 仅接受本玩家且与包内请求标识、事务身份一致的授权；非法、重复或状态不匹配均不执行。
            if(authorization.Actor!=actor||authorization.RequestId!=p.RequestId||
                authorization.Operation!=p.Operation||
                authorization.TransactionId!=HostInventoryAuthorization.TransactionIdOf(actor,authorization.RequestId)||
                !RemoteSplitPlanRules.TryParse(authorization,out _))return null;
            if(splitRequests.TryGetValue(authorization.RequestId,out var split))
                splitRequests[authorization.RequestId]=split with {Result=NetworkStatus.Authorized};
            string hash=AuthorizationHash(authorization);
            if(executions.TryGetValue(authorization.TransactionId,out var prior))
                return prior.Hash==hash?RebindTransport(p,prior.Report):RefusedReport(p,authorization);
            if(executions.Count>=HostNetworkSession.MaxRequests||executionFaulted)return null;
            var report=BuildReport(p,authorization);
            if(report!=null)executions.Add(authorization.TransactionId,(hash,report,false));
            return report;
        }
        if(Ready&&p.Kind=="authorization"&&HostNetworkWire.IsReply(p,NetworkStatus.Authorized)&&
            HostNetworkWire.Token(p.RequestId)&&HostRemoteFieldOperations.Allowed(p.Operation)&&
            HostFieldAuthorization.Decode(p.Payload) is { } fieldAuthorization)
        {
            if(fieldAuthorization.Actor!=actor||fieldAuthorization.RequestId!=p.RequestId||
                fieldAuthorization.Operation!=p.Operation||
                fieldAuthorization.TransactionId!=HostInventoryAuthorization.TransactionIdOf(actor,fieldAuthorization.RequestId))
                return null;
            if(!fieldRequests.TryGetValue(fieldAuthorization.RequestId,out var stored)||
                stored.Request.Operation!=fieldAuthorization.Operation||
                stored.Request.ContentHash()!=fieldAuthorization.RequestHash)return null;
            fieldRequests[fieldAuthorization.RequestId]=stored with {Result=NetworkStatus.Authorized};
            string hash=AuthorizationHash(fieldAuthorization);
            if(executions.TryGetValue(fieldAuthorization.TransactionId,out var priorField))
                return priorField.Hash==hash?RebindTransport(p,priorField.Report):
                    RefusedFieldReport(p,fieldAuthorization);
            if(executions.Count>=HostNetworkSession.MaxRequests||executionFaulted)
                return null;
            var fieldReport=BuildFieldReport(p,fieldAuthorization);
            if(fieldReport!=null)executions.Add(fieldAuthorization.TransactionId,(hash,fieldReport,false));
            return fieldReport;
        }
        if(Ready&&p.Kind=="authorization"&&HostNetworkWire.IsReply(p,NetworkStatus.Authorized)&&
            HostNetworkWire.Token(p.RequestId)&&HostRemoteStorageOperations.Allowed(p.Operation)&&
            HostStorageAuthorization.Decode(p.Payload) is { } storageAuthorization)
        {
            if(storageAuthorization.Actor!=actor||storageAuthorization.RequestId!=p.RequestId||
                storageAuthorization.Operation!=p.Operation||
                storageAuthorization.TransactionId!=HostInventoryAuthorization.TransactionIdOf(actor,storageAuthorization.RequestId))
                return null;
            if(!storageRequests.TryGetValue(storageAuthorization.RequestId,out var stored)||
                stored.Request.Operation!=storageAuthorization.Operation||
                stored.Request.ContentHash()!=storageAuthorization.RequestHash)return null;
            storageRequests[storageAuthorization.RequestId]=stored with {Result=NetworkStatus.Authorized};
            string hash=AuthorizationHash(storageAuthorization);
            if(executions.TryGetValue(storageAuthorization.TransactionId,out var priorStorage))
                return priorStorage.Hash==hash?RebindTransport(p,priorStorage.Report):
                    RefusedStorageReport(p,storageAuthorization);
            if(executions.Count>=HostNetworkSession.MaxRequests||executionFaulted)
                return null;
            var storageReport=BuildStorageReport(p,storageAuthorization);
            if(storageReport!=null)executions.Add(storageAuthorization.TransactionId,(hash,storageReport,false));
            return storageReport;
        }
        if(Ready&&(p.Operation==HostRemoteTransactionOperations.Split||
                HostRemoteFieldOperations.Allowed(p.Operation)||
                HostRemoteStorageOperations.Allowed(p.Operation))&&
            (p.Kind is "result" or "error")&&TryStatus(p,out var splitStatus))
        {
            if(p.Operation==HostRemoteTransactionOperations.Split)
            {
                if(splitRequests.TryGetValue(p.RequestId,out var splitRequest))
                    splitRequests[p.RequestId]=splitRequest with {Result=splitStatus};
            }
            else if(fieldRequests.TryGetValue(p.RequestId,out var fieldRequest))
                fieldRequests[p.RequestId]=fieldRequest with {Result=splitStatus};
            else if(storageRequests.TryGetValue(p.RequestId,out var storageRequest))
                storageRequests[p.RequestId]=storageRequest with {Result=splitStatus};
            if(p.Kind=="result")MarkExecutionConfirmed(p.RequestId,splitStatus);
            return null;
        }
        return null;
    }

    /// <summary>重新认证后取出一条未确认执行证据并按当前连接代际重新绑定传输字段；
    /// 仅重传既有报告，不重新执行、不重新生成候选或授权。</summary>
    internal NetworkPacket? NextRetransmission(long now)
    {
        if(!Ready||challenge==null)return null;
        if(now>=localExpiresAt)
        {
            Clear();
            return null;
        }
        while(pendingRetransmissions.Count>0)
        {
            string id=pendingRetransmissions.Dequeue();
            if(executions.TryGetValue(id,out var entry)&&!entry.Confirmed)
                return RebindTransport(challenge,entry.Report);
        }
        return null;
    }

    private void MarkExecutionConfirmed(string requestId,NetworkStatus status)
    {
        if(status is not (NetworkStatus.Committed or NetworkStatus.Rejected or NetworkStatus.Quarantined))
            return;
        foreach(var key in executions.Keys.ToArray())
        {
            var entry=executions[key];
            if(entry.Report.RequestId==requestId&&!entry.Confirmed)
                executions[key]=(entry.Hash,entry.Report,true);
        }
    }

    private static NetworkPacket RebindTransport(NetworkPacket transport,NetworkPacket packet)
        =>packet with
        {
            ProtocolVersion=transport.ProtocolVersion,
            SaveId=transport.SaveId,
            RuntimeRevision=transport.RuntimeRevision,
            Actor=transport.Actor,
            Nonce=transport.Nonce,
            Session=transport.Session,
            Connection=transport.Connection,
            ExpiresAt=transport.ExpiresAt
        };

    private static string AuthorizationHash(HostInventoryAuthorization authorization)
    {
        string? raw=authorization.Encode();
        return raw==null?"":Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    private static string AuthorizationHash(HostFieldAuthorization authorization)
    {
        string? raw=authorization.Encode();
        return raw==null?"":Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    private static string AuthorizationHash(HostStorageAuthorization authorization)
    {
        string? raw=authorization.Encode();
        return raw==null?"":Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw)));
    }

    private static IReadOnlyList<int> Indices(HostInventoryAuthorization authorization)
        =>authorization.Before.Concat(authorization.After).Select(s=>s.Index).Distinct().OrderBy(i=>i).ToArray();

    private static IReadOnlyList<int> Indices(HostFieldAuthorization authorization)
        =>authorization.Before.Concat(authorization.After).Select(s=>s.Index).Distinct().OrderBy(i=>i).ToArray();

    private static IReadOnlyList<int> Indices(IRemoteManagedAuthorization authorization)
        =>authorization.Before.Concat(authorization.After).Select(s=>s.Index).Distinct().OrderBy(i=>i).ToArray();

    private IReadOnlyList<RemoteSlotExpectation>? ObserveIndices(HostInventoryAuthorization authorization)
        =>ObserveIndices(Indices(authorization));

    private IReadOnlyList<RemoteSlotExpectation>? ObserveIndices(HostStorageAuthorization authorization)
        =>ObserveIndices(Indices(authorization));

    private IReadOnlyList<RemoteSlotExpectation>? ObserveIndices(IReadOnlyList<int> indices)
    {
        if(observeSlots==null||indices==null)return null;
        IReadOnlyList<RemoteSlotExpectation>? observed;
        try{observed=observeSlots(indices);}catch{return null;}
        if(observed==null)return null;
        var expected=new HashSet<int>(indices);
        var seen=new HashSet<int>();
        var list=new List<RemoteSlotExpectation>();
        foreach(var slot in observed)
        {
            if(slot==null||!expected.Contains(slot.Index)||!seen.Add(slot.Index)||
                !slot.Valid(requireFingerprint:true,allowUnbound:true))return null;
            list.Add(slot);
        }
        if(list.Count!=expected.Count)return null;
        return list.OrderBy(s=>s.Index).ToArray();
    }

    private static bool PreStateMatches(HostInventoryAuthorization authorization,
        IReadOnlyList<RemoteSlotExpectation> observed)
    {
        var byIndex=observed.ToDictionary(s=>s.Index);
        foreach(var slot in authorization.Before)
            if(!byIndex.TryGetValue(slot.Index,out var actual)||actual!=slot)return false;
        return true;
    }

    private static bool PreStateMatches(IRemoteManagedAuthorization authorization,
        IReadOnlyList<RemoteSlotExpectation> observed)
    {
        var byIndex=observed.ToDictionary(s=>s.Index);
        foreach(var slot in authorization.Before)
            if(!byIndex.TryGetValue(slot.Index,out var actual)||actual!=slot)return false;
        return true;
    }

    /// <summary>验证授权、执行前核对实际库存状态并派发受控执行；相同事务不重复执行，失败如实报告。</summary>
    private NetworkPacket? BuildReport(NetworkPacket p,HostInventoryAuthorization authorization)
    {
        var observed=ObserveIndices(authorization);
        if(observed==null)return null;
        if(!PreStateMatches(authorization,observed))
            return ExecutionReport(p,authorization,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null),NetworkStatus.NotExecuted);
        RemoteExecutionOutcome? outcome=null;
        if(execute!=null)
        {
            try{outcome=execute(authorization,observed);}
            catch{outcome=RemoteExecutionOutcome.Indeterminate();}
        }
        if(outcome==null||!outcome.Valid())
            outcome=outcome==null?RemoteExecutionOutcome.NotExecuted():RemoteExecutionOutcome.Indeterminate();
        if(outcome.Uncertain)
        {
            executionFaulted=true;
            return ExecutionReport(p,authorization,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null){Uncertain=true},NetworkStatus.Indeterminate);
        }
        if(!outcome.Applied||outcome.Result==null)
            return ExecutionReport(p,authorization,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null),NetworkStatus.NotExecuted);
        var report=ExecutionReport(p,authorization,new RemoteExecutionEvidence(authorization.TransactionId,
            authorization.Operation,actor,true,observed,outcome.Result),NetworkStatus.Executed);
        if(report==null)
        {
            // 已执行但结果无法形成有效证据时，不能虚报成功或未执行。
            executionFaulted=true;
            return ExecutionReport(p,authorization,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null){Uncertain=true},NetworkStatus.Indeterminate);
        }
        return report;
    }

    private NetworkPacket? RefusedReport(NetworkPacket p,HostInventoryAuthorization authorization)
    {
        var observed=ObserveIndices(authorization);
        if(observed==null)return null;
        return ExecutionReport(p,authorization,new RemoteExecutionEvidence(authorization.TransactionId,
            authorization.Operation,actor,false,observed,null),NetworkStatus.NotExecuted);
    }

    private static NetworkPacket? ExecutionReport(NetworkPacket p,HostInventoryAuthorization authorization,
        RemoteExecutionEvidence evidence,NetworkStatus status)
    {
        string? payload=evidence.Encode();
        return payload==null?null:p with {Kind="execution",Status=status.ToString(),Payload=payload};
    }

    /// <summary>普通田间授权执行前核对实际本玩家槽位，仅调用受控库存执行器并回报实际前后态。</summary>
    private NetworkPacket? BuildFieldReport(NetworkPacket p,HostFieldAuthorization authorization)
    {
        var observed=ObserveIndices(Indices(authorization));
        if(observed==null)return null;
        if(!PreStateMatches(authorization,observed))
            return FieldExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null),NetworkStatus.NotExecuted);
        RemoteExecutionOutcome? outcome=null;
        if(fieldExecute!=null)
        {
            try{outcome=fieldExecute(authorization,observed);}
            catch{outcome=RemoteExecutionOutcome.Indeterminate();}
        }
        if(outcome==null||!outcome.Valid())
            outcome=outcome==null?RemoteExecutionOutcome.NotExecuted():RemoteExecutionOutcome.Indeterminate();
        if(outcome.Uncertain)
        {
            executionFaulted=true;
            return FieldExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null){Uncertain=true},NetworkStatus.Indeterminate);
        }
        if(!outcome.Applied||outcome.Result==null)
            return FieldExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null),NetworkStatus.NotExecuted);
        var report=FieldExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
            authorization.Operation,actor,true,observed,outcome.Result),NetworkStatus.Executed);
        if(report==null)
        {
            executionFaulted=true;
            return FieldExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null){Uncertain=true},NetworkStatus.Indeterminate);
        }
        return report;
    }

    private NetworkPacket? RefusedFieldReport(NetworkPacket p,HostFieldAuthorization authorization)
    {
        var observed=ObserveIndices(Indices(authorization));
        if(observed==null)return null;
        return FieldExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
            authorization.Operation,actor,false,observed,null),NetworkStatus.NotExecuted);
    }

    /// <summary>A3.5 授权执行前核对实际本玩家槽位，仅调用受控存储执行器并回报实际前后态。</summary>
    private NetworkPacket? BuildStorageReport(NetworkPacket p,HostStorageAuthorization authorization)
    {
        var observed=ObserveIndices(Indices(authorization));
        if(observed==null)return null;
        if(!PreStateMatches(authorization,observed))
            return StorageExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null),NetworkStatus.NotExecuted);
        RemoteExecutionOutcome? outcome=null;
        if(storageExecute!=null)
        {
            try{outcome=storageExecute(authorization,observed);}
            catch{outcome=RemoteExecutionOutcome.Indeterminate();}
        }
        if(outcome==null||!outcome.Valid())
            outcome=outcome==null?RemoteExecutionOutcome.NotExecuted():RemoteExecutionOutcome.Indeterminate();
        if(outcome.Uncertain)
        {
            executionFaulted=true;
            return StorageExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null){Uncertain=true},NetworkStatus.Indeterminate);
        }
        if(!outcome.Applied||outcome.Result==null)
            return StorageExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null),NetworkStatus.NotExecuted);
        var report=StorageExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
            authorization.Operation,actor,true,observed,outcome.Result),NetworkStatus.Executed);
        if(report==null)
        {
            executionFaulted=true;
            return StorageExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
                authorization.Operation,actor,false,observed,null){Uncertain=true},NetworkStatus.Indeterminate);
        }
        return report;
    }

    private NetworkPacket? RefusedStorageReport(NetworkPacket p,HostStorageAuthorization authorization)
    {
        var observed=ObserveIndices(Indices(authorization));
        if(observed==null)return null;
        return StorageExecutionReport(p,new RemoteExecutionEvidence(authorization.TransactionId,
            authorization.Operation,actor,false,observed,null),NetworkStatus.NotExecuted);
    }

    private static NetworkPacket? StorageExecutionReport(NetworkPacket p,
        RemoteExecutionEvidence evidence,NetworkStatus status)
    {
        string? payload=evidence.Encode();
        return payload==null?null:p with {Kind="execution",Status=status.ToString(),Payload=payload};
    }

    private static NetworkPacket? FieldExecutionReport(NetworkPacket p,
        RemoteExecutionEvidence evidence,NetworkStatus status)
    {
        string? payload=evidence.Encode();
        return payload==null?null:p with {Kind="execution",Status=status.ToString(),Payload=payload};
    }
    private void RejectAttempt(NetworkStatus status,long now)
    {
        Clear();
        LastResult=status;nextHello=now+10000;
    }
    private static bool TryStatus(NetworkPacket p,out NetworkStatus status)
        =>Enum.TryParse(p.Status,out status)&&Enum.IsDefined(typeof(NetworkStatus),status)&&p.Status==status.ToString();
}
