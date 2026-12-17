using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>主屏幕 SMAPI 定向传输、只读远端观察及受控远端事务承载；真实远端写入门禁保持关闭。</summary>
internal sealed class SmapiNetworkAdapter
{
    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly string modId;
    private readonly Func<bool> sessionReady;
    private readonly Func<bool> businessReady;
    private readonly Func<long,HostRemoteInventoryObservation,RemoteInventoryView?> observe;
    private HostRemoteInventoryObservation? remoteInventory;
    private HostRemoteTransactionCoordinator? remoteCoordinator;
    private string? gameId;
    private HostNetworkSession? host;
    private HostNetworkClient? client;
    private long hostId,localId;
    private bool saving;
    private long clientWindow;
    private int clientCount;

    /// <summary>只读授权视图发生变化（含清空/过期）时的最小通知；供未来 Base 订阅。</summary>
    internal event Action? AuthorizedViewChanged;

    /// <summary>真实远端库存写入门禁；双机实机与保存一致性未验收前保持关闭。</summary>
    internal static readonly bool RealRemoteWritesEnabled=false;

    internal SmapiNetworkAdapter(IModHelper helper,IMonitor monitor,string modId,Func<bool> sessionReady,
        Func<bool> businessReady,Func<long,HostRemoteInventoryObservation,RemoteInventoryView?> observe)
    {
        this.helper=helper;this.monitor=monitor;this.modId=modId;
        this.sessionReady=sessionReady;this.businessReady=businessReady;this.observe=observe;
        helper.Events.Multiplayer.ModMessageReceived+=OnMessage;
        helper.Events.Multiplayer.PeerConnected+=OnConnected;
        helper.Events.Multiplayer.PeerDisconnected+=OnDisconnected;
        helper.Events.GameLoop.UpdateTicked+=OnTick;
    }

    internal void Open(string runtimeRevision,Func<HostRemoteTransactionCoordinator>? hostCoordinatorFactory=null,
        Func<HostRemoteTransactionCoordinator,Func<long,NetworkPacket,NetworkPacket?>?>? splitHandlerFactory=null,
        Func<HostRemoteTransactionCoordinator,Func<long,NetworkPacket,NetworkPacket?>?>? fieldHandlerFactory=null,
        Func<HostRemoteTransactionCoordinator,Func<long,NetworkPacket,NetworkPacket?>?>? storageHandlerFactory=null)
    {
        Close();
        if(Context.ScreenId!=0||Game1.player==null||Game1.MasterPlayer==null)return;
        localId=Game1.player.UniqueMultiplayerID;
        hostId=Game1.MasterPlayer.UniqueMultiplayerID;
        // 客机没有本地 Host 检查点；使用两端共享的原版唯一游戏 ID，而非本地文件路径。
        gameId=CurrentGameId();
        var handshake=new GeneticHandshake(1,gameId,runtimeRevision);
        if(Context.IsMainPlayer&&localId==hostId)
        {
            remoteInventory=new HostRemoteInventoryObservation(SmapiInventoryScanner.AdapterId);
            remoteCoordinator=hostCoordinatorFactory?.Invoke();
            var splitHandler=remoteCoordinator==null?null:splitHandlerFactory?.Invoke(remoteCoordinator);
            var fieldHandler=remoteCoordinator==null?null:fieldHandlerFactory?.Invoke(remoteCoordinator);
            var storageHandler=remoteCoordinator==null?null:storageHandlerFactory?.Invoke(remoteCoordinator);
            host=new HostNetworkSession(handshake,ObserveRemoteInventory,ExecuteRemoteReport,
                splitHandler,fieldHandler,storageHandler);
        }
        else if(!Context.IsMainPlayer&&localId!=hostId)
        {
            var player=Game1.player;
            if(player==null)return;
            Func<HostInventoryAuthorization,IReadOnlyList<RemoteSlotExpectation>,RemoteExecutionOutcome?>? execute=null;
            Func<HostFieldAuthorization,IReadOnlyList<RemoteSlotExpectation>,RemoteExecutionOutcome?>? fieldExecute=null;
            if(RealRemoteWritesEnabled)
            {
                long guestId=localId;
                execute=(authorization,_)=>SmapiRemoteSplitExecutor.Execute(authorization,guestId,player);
                fieldExecute=(authorization,_)=>SmapiRemoteFieldExecutor.Execute(authorization,guestId,player);
            }
            // A3.5 容器/商店/出货/消耗客机执行器受真实权限/副作用门禁阻塞保持 null：
            // 写入门禁关闭时 execute/fieldExecute/storageExecute 均为 null，任何授权只报告未执行，绝不修改真实库存。
            Func<HostStorageAuthorization,IReadOnlyList<RemoteSlotExpectation>,RemoteExecutionOutcome?>? storageExecute=null;
            client=new HostNetworkClient(handshake,localId,true,
                indices=>SmapiRemoteSlotObservation.ReadClient(player,indices),execute,fieldExecute,
                storageExecute);
            client.ViewChanged+=_=>{
                try{AuthorizedViewChanged?.Invoke();}catch{}
            };
        }
    }

    internal void Close()
    {
        client?.Clear();
        host=null;client=null;remoteInventory=null;remoteCoordinator=null;gameId=null;localId=hostId=0;
        saving=false;
        clientCount=0;clientWindow=0;
    }

    /// <summary>是否存在未收敛（含已隔离）远端事务；保存开始时据此保留证据并冻结写入直到重载。</summary>
    internal bool HasUnresolvedRemoteTransaction=>remoteCoordinator?.HasUnresolvedTransaction==true;

    private bool AuthorizedViewContextReady=>!Context.IsMainPlayer&&!saving&&IsActive&&
        Peer(hostId) is {IsHost:true};

    /// <summary>客机当前可用的只读授权视图；上下文/保存/连接无效或缓存过期时返回 null，不授予写权限。</summary>
    internal HostAuthorizedInventoryView? CurrentAuthorizedInventoryView()
    {
        if(!AuthorizedViewContextReady||client==null||!client.HasUsableView(Environment.TickCount64)||
            client.InventoryView is not { } view)return null;
        return new(view.CoreRevision,view.PhysicalRevision,view.ViewRevision,
            Array.AsReadOnly(view.Materials.Select(m=>new HostAuthorizedMaterial(
                m.Index,m.MaterialId,m.Quantity,m.Fingerprint)).ToArray()));
    }

    /// <summary>请求下一次有界只读视图刷新；实际发送受上下文、连接就绪、在途请求和速率窗口约束。</summary>
    internal bool RequestInventoryRefresh()
        =>AuthorizedViewContextReady&&client?.RequestViewRefresh()==true;

    /// <summary>客机仅在写入门禁开放、可信握手完成且授权视图有效时提交普通田间意图。</summary>
    internal bool CanSubmitFieldRequest=>RealRemoteWritesEnabled&&client?.Ready==true&&
        client.HasUsableView(Environment.TickCount64)&&!saving&&IsActive&&!Context.IsMainPlayer;

    internal void SetSaving(bool value)
    {
        saving=value;
        if(value)
        {
            host?.Suspend();
            remoteCoordinator?.Suspend();
            remoteInventory?.InvalidateAll();
            client?.Clear();
        }
    }
    private static string CurrentGameId()=>"stardew:"+
        Game1.uniqueIDForThisGame.ToString(System.Globalization.CultureInfo.InvariantCulture);
    private bool IsActive=>Context.ScreenId==0&&Context.IsWorldReady&&gameId==CurrentGameId()&&
        Game1.player!=null&&Game1.player.UniqueMultiplayerID==localId&&
        Game1.MasterPlayer!=null&&Game1.MasterPlayer.UniqueMultiplayerID==hostId;
    // 通信/证据接收与本地业务/新授权门禁分离：在途远端事务只关闭业务门禁。
    private bool SessionReady=>IsActive&&Context.IsMainPlayer&&!saving&&sessionReady();
    private bool BusinessReady=>SessionReady&&businessReady();

    private IMultiplayerPeer? Peer(long id)
    {
        var peer=helper.Multiplayer.GetConnectedPlayer(id);
        // 分屏尚无独立会话支持；不将同机另一个屏幕认作主屏授权。
        if(peer==null||peer.PlayerID!=id||peer.IsSplitScreen||!peer.HasSmapi||peer.GetMod(modId)==null)return null;
        return peer;
    }

    private bool ObservedRemote(long id)
    {
        bool valid=Peer(id) is {IsHost:false}&&SmapiRemoteInventoryObservation.Resolve(id)!=null;
        if(!valid)remoteInventory?.Invalidate(id);
        return valid;
    }

    private RemoteInventoryView? ObserveRemoteInventory(long id)
    {
        if(!SessionReady||remoteInventory==null||!ObservedRemote(id))return null;
        return observe(id,remoteInventory);
    }

    /// <summary>客机执行报告经裁决器处理：独立观察验证通过才提交，绝不凭客机自报成功认定完成。</summary>
    private NetworkPacket? ExecuteRemoteReport(long sender,NetworkPacket p)
    {
        if(remoteCoordinator==null||RemoteExecutionEvidence.Decode(p.Payload) is not { } evidence)return null;
        long now=Environment.TickCount64;
        var status=evidence.Operation==HostRemoteTransactionOperations.Split
            ?remoteCoordinator.ReportEvidence(sender,p.RequestId,evidence,now)
            :HostRemoteFieldOperations.Allowed(evidence.Operation)||
                HostRemoteStorageOperations.Allowed(evidence.Operation)
                ?remoteCoordinator.ReportFieldEvidence(sender,p.RequestId,evidence,now)
                :RemoteTransactionStatus.Rejected;
        if(status is RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation)
            status=remoteCoordinator.Verify(evidence.TransactionId,now);
        var wire=status switch
        {
            RemoteTransactionStatus.Committed=>NetworkStatus.Committed,
            RemoteTransactionStatus.Rejected=>NetworkStatus.Rejected,
            RemoteTransactionStatus.PendingConfirmation=>NetworkStatus.Pending,
            RemoteTransactionStatus.Quarantined=>NetworkStatus.Quarantined,
            _=>NetworkStatus.Unavailable
        };
        if(status==RemoteTransactionStatus.Committed)
            monitor.Log($"Genetics remote transaction committed: {evidence.TransactionId}; host-verified.",LogLevel.Trace);
        else if(status==RemoteTransactionStatus.PendingConfirmation)
            monitor.Log($"Genetics remote transaction pending confirmation: {evidence.TransactionId}; no blind retry.",LogLevel.Trace);
        else if(status==RemoteTransactionStatus.Quarantined)
            monitor.Log($"Genetics remote transaction quarantined: {evidence.TransactionId}; host writes suspended.",LogLevel.Error);
        return p.Reply("result",wire) with {Payload=""};
    }

    /// <summary>客机本地入口提交普通田间意图；真实写入门禁关闭、会话未就绪或视图无效时拒绝且不修改游戏状态。</summary>
    internal bool TrySubmitFieldRequest(RemoteFieldRequest? request)
    {
        if(!RealRemoteWritesEnabled||client==null||saving||!IsActive||Context.IsMainPlayer||
            !client.HasUsableView(Environment.TickCount64)||request==null||!request.Valid())return false;
        try
        {
            string requestId=Guid.NewGuid().ToString("N");
            var packet=client.RequestField(requestId,request);
            if(packet==null)return false;
            Send(hostId,packet);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private void OnConnected(object? sender,PeerConnectedEventArgs e)
    {
        if(Context.ScreenId!=0)return;
        host?.Disconnect(e.Peer.PlayerID);
        remoteInventory?.Invalidate(e.Peer.PlayerID);
        remoteCoordinator?.MarkDisconnected(e.Peer.PlayerID);
        if(e.Peer.PlayerID==hostId)client?.Clear();
    }

    private void OnDisconnected(object? sender,PeerDisconnectedEventArgs e)
    {
        if(Context.ScreenId!=0)return;
        host?.Disconnect(e.Peer.PlayerID);
        remoteInventory?.Invalidate(e.Peer.PlayerID);
        remoteCoordinator?.MarkDisconnected(e.Peer.PlayerID);
        if(e.Peer.PlayerID==hostId)client?.Clear();
    }

    private void Send(long target,NetworkPacket packet)
    {
        if(!IsActive||Peer(target)==null)return;
        if(Context.IsMainPlayer?host==null||target==hostId:client==null||target!=hostId)return;
        helper.Multiplayer.SendMessage(HostNetworkWire.Encode(packet),HostNetworkWire.MessageType,
            modIDs:new[]{modId},playerIDs:new[]{target});
    }

    private void OnMessage(object? sender,ModMessageReceivedEventArgs e)
    {
        if(!IsActive||e.FromModID!=modId||e.Type!=HostNetworkWire.MessageType)return;
        var peer=Peer(e.FromPlayerID);
        if(!HostNetworkWire.TrustedSource(e.FromModID,e.Type,modId,e.FromPlayerID,localId,
            peer!=null,peer?.IsHost==true,Context.IsMainPlayer,hostId))return;
        long now=Environment.TickCount64;
        try
        {
            if(Context.IsMainPlayer)
            {
                if(host==null||!ObservedRemote(e.FromPlayerID)||!host.Admit(e.FromPlayerID,now))return;
                if(!HostNetworkWire.TryDecode(e.ReadAs<string>(),out var packet,allowPayload:true)||packet==null)return;
                var reply=host.Receive(e.FromPlayerID,packet,now,SessionReady,BusinessReady);
                if(reply!=null)Send(e.FromPlayerID,reply);
            }
            else if(client!=null&&!saving)
            {
                if(now-clientWindow>=1000){clientWindow=now;clientCount=0;}
                if(clientCount>=HostNetworkSession.MaxPerSecond)return;
                clientCount++;
                if(!HostNetworkWire.TryDecode(e.ReadAs<string>(),out var packet,allowPayload:true)||packet==null)return;
                var prior=client.LastResult;
                var priorView=client.InventoryView;
                var reply=client.Receive(packet,true,now);
                if(reply!=null)Send(hostId,reply);
                while(!saving&&client.NextRetransmission(now) is { } pending)Send(hostId,pending);
                if(prior!=client.LastResult&&client.LastResult is { } status)
                    monitor.Log($"Genetics A3.1 protocol result: {status} ({packet.RequestId}); no business transaction.",LogLevel.Trace);
                if(priorView!=client.InventoryView&&client.InventoryView is { } view)
                    monitor.Log($"Genetics A3.2 read-only inventory observation: core {view.CoreRevision}, physical {view.PhysicalRevision}, view {view.ViewRevision}; no write authority.",LogLevel.Trace);
            }
        }
        catch(Exception)
        {
            // SMAPI 外层反序列化或发送失败不触发业务操作；下一次握手重试。
        }
    }

    private void OnTick(object? sender,UpdateTickedEventArgs e)
    {
        if(!IsActive){if(Context.ScreenId==0)client?.Clear();return;}
        long now=Environment.TickCount64;
        try
        {
            if(Context.IsMainPlayer)
            {
                // 保存或会话暂停期间不推进租期、不复核待确认事务，杜绝保存窗口内的签发与提交。
                if(!saving)
                {
                    remoteCoordinator?.Expire(now);
                    if(remoteCoordinator?.HasPendingConfirmation==true&&
                        remoteCoordinator.ReconcilePending(now))host?.MarkAllViewsDirty();
                }
                host?.Drain(now,SessionReady,BusinessReady,ObservedRemote,(target,packet)=>{
                    Send(target,packet);
                    if(packet.Status==NetworkStatus.Accepted.ToString()&&packet.Operation==HostNetworkWire.Probe)
                        monitor.Log($"Genetics A3.1 probe accepted from {target}: {packet.RequestId}; no business transaction.",LogLevel.Trace);
                });
            }
            else if(Peer(hostId) is {IsHost:true}&&!saving&&client!=null)
            {
                if(client.Tick(now) is { } hello)Send(hostId,hello);
                else
                {
                    if(client.NextViewRefresh(now) is { } refresh)Send(hostId,refresh);
                    while(!saving&&client.NextRetransmission(now) is { } pending)Send(hostId,pending);
                }
            }
            else client?.Clear();
        }
        catch(Exception)
        {
            // 网络故障不改变 Core 或物理实体；有限租期内自动重新握手。
        }
    }
}
