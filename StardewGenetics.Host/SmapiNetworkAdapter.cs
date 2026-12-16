using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>仅在主屏幕使用 SMAPI 定向传输；不调用任何遗传业务入口。</summary>
internal sealed class SmapiNetworkAdapter
{
    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly string modId;
    private readonly Func<bool> hostReady;
    private HostNetworkSession? host;
    private HostNetworkClient? client;
    private long hostId,localId;
    private bool saving;
    private long clientWindow;
    private int clientCount;

    internal SmapiNetworkAdapter(IModHelper helper,IMonitor monitor,string modId,Func<bool> hostReady)
    {
        this.helper=helper;this.monitor=monitor;this.modId=modId;this.hostReady=hostReady;
        helper.Events.Multiplayer.ModMessageReceived+=OnMessage;
        helper.Events.Multiplayer.PeerConnected+=OnConnected;
        helper.Events.Multiplayer.PeerDisconnected+=OnDisconnected;
        helper.Events.GameLoop.UpdateTicked+=OnTick;
    }

    internal void Open(string runtimeRevision)
    {
        Close();
        if(Context.ScreenId!=0||Game1.player==null||Game1.MasterPlayer==null)return;
        localId=Game1.player.UniqueMultiplayerID;
        hostId=Game1.MasterPlayer.UniqueMultiplayerID;
        // 客机没有本地 Host 检查点；使用两端共享的原版唯一游戏 ID，而非本地文件路径。
        var handshake=new GeneticHandshake(1,"stardew:"+
            Game1.uniqueIDForThisGame.ToString(System.Globalization.CultureInfo.InvariantCulture),runtimeRevision);
        if(Context.IsMainPlayer&&localId==hostId)host=new HostNetworkSession(handshake);
        else if(!Context.IsMainPlayer&&localId!=hostId)client=new HostNetworkClient(handshake,localId);
    }

    internal void Close()
    {
        client?.Clear();
        host=null;client=null;localId=hostId=0;saving=false;
        clientCount=0;clientWindow=0;
    }

    internal void SetSaving(bool value)
    {
        saving=value;
        if(value)host?.Suspend();
    }
    private bool IsActive=>Context.ScreenId==0&&Context.IsWorldReady&&
        Game1.player!=null&&Game1.player.UniqueMultiplayerID==localId&&
        Game1.MasterPlayer!=null&&Game1.MasterPlayer.UniqueMultiplayerID==hostId;
    private bool Ready=>IsActive&&Context.IsMainPlayer&&!saving&&hostReady();

    private IMultiplayerPeer? Peer(long id)
    {
        var peer=helper.Multiplayer.GetConnectedPlayer(id);
        // 分屏尚无独立会话支持；不将同机另一个屏幕认作主屏授权。
        if(peer==null||peer.PlayerID!=id||peer.IsSplitScreen||!peer.HasSmapi||peer.GetMod(modId)==null)return null;
        return peer;
    }

    private bool ObservedRemote(long id)=>Peer(id) is {IsHost:false}&&
        Game1.getOnlineFarmers().Any(f=>f.UniqueMultiplayerID==id);

    private void OnConnected(object? sender,PeerConnectedEventArgs e)
    {
        if(Context.ScreenId!=0)return;
        host?.Disconnect(e.Peer.PlayerID);
        if(e.Peer.PlayerID==hostId)client?.Clear();
    }

    private void OnDisconnected(object? sender,PeerDisconnectedEventArgs e)
    {
        if(Context.ScreenId!=0)return;
        host?.Disconnect(e.Peer.PlayerID);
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
                if(!HostNetworkWire.TryDecode(e.ReadAs<string>(),out var packet)||packet==null)return;
                var reply=host.Receive(e.FromPlayerID,packet,now,Ready);
                if(reply!=null)Send(e.FromPlayerID,reply);
            }
            else if(client!=null&&!saving)
            {
                if(now-clientWindow>=1000){clientWindow=now;clientCount=0;}
                if(clientCount>=HostNetworkSession.MaxPerSecond)return;
                clientCount++;
                if(!HostNetworkWire.TryDecode(e.ReadAs<string>(),out var packet)||packet==null)return;
                var prior=client.LastResult;
                var reply=client.Receive(packet,true,now);
                if(reply!=null)Send(hostId,reply);
                if(prior!=client.LastResult&&client.LastResult is { } status)
                    monitor.Log($"Genetics A3.1 protocol result: {status} ({packet.RequestId}); no business transaction.",LogLevel.Trace);
            }
        }
        catch(Exception)
        {
            // SMAPI 外层反序列化或发送失败不触发业务操作；下一次握手重试。
        }
    }

    private void OnTick(object? sender,UpdateTickedEventArgs e)
    {
        if(!IsActive)return;
        long now=Environment.TickCount64;
        try
        {
            if(Context.IsMainPlayer)
                host?.Drain(now,Ready,ObservedRemote,(target,packet)=>{
                    Send(target,packet);
                    if(packet.Status==NetworkStatus.Accepted.ToString())
                        monitor.Log($"Genetics A3.1 probe accepted from {target}: {packet.RequestId}; no business transaction.",LogLevel.Trace);
                });
            else if(Peer(hostId) is {IsHost:true}&&!saving&&client?.Tick(now) is { } hello)
                Send(hostId,hello);
        }
        catch(Exception)
        {
            // 网络故障不改变 Core 或物理实体；有限租期内自动重新握手。
        }
    }
}
