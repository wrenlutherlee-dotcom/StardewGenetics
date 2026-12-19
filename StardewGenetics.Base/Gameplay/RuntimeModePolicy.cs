using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>Base 本地运行访问判定结果；只表达单人本机资格，不代表任何远端权限。</summary>
internal enum LocalRuntimeAccess
{
    Ready=0,
    AlphaMultiplayerUnsupported=1,
    HostUnavailable=2,
    SessionUnavailable=3,
    WriteUnavailable=4,
    SinglePlayerContextUnavailable=5
}

internal sealed record LocalRuntimeEligibility(LocalRuntimeAccess Access,bool CanWrite,bool MultiplayerUnsupported,
    string? ReasonKey)
{
    internal bool Ready=>Access==LocalRuntimeAccess.Ready;
}

/// <summary>
/// Alpha 单人运行策略纯逻辑：Base 仅以本机单人存档上下文和 Host 单人状态判定读写资格，
/// 不依赖多人会话、网络握手、远端授权或客机同步；多人角色统一只读并明确提示暂不支持。
/// </summary>
internal static class AlphaRuntimePolicy
{
    internal const string MultiplayerUnsupportedMessageKey="runtime.alpha.single-player-only";
    /// <summary>与 Host Alpha 门禁一致的稳定错误码；Base 不引用 Host 内部类型，仅使用同一线协议字符串。</summary>
    internal const string SinglePlayerOnlyError="host.alpha.single_player_only";

    /// <summary>当前是否处于 Alpha 暂停的多人/分屏遗传玩法上下文。</summary>
    internal static bool IsMultiplayerUnsupported(HostApiStatus? status,bool localIsMultiplayer,bool secondaryScreen=false)=>
        localIsMultiplayer||secondaryScreen||
        status?.Role is HostMultiplayerRole.Host or HostMultiplayerRole.Guest;

    /// <summary>是否为已验证初始化的单人 Host 状态。</summary>
    internal static bool IsSinglePlayerStatus(HostApiStatus? status,bool localIsMultiplayer,bool secondaryScreen=false,
        bool requireSaveAvailable=true)=>
        !IsMultiplayerUnsupported(status,localIsMultiplayer,secondaryScreen)&&status!=null&&status.IsInitialized&&
        status.Role==HostMultiplayerRole.SinglePlayer&&(!requireSaveAvailable||status.IsSaveSessionAvailable);

    /// <summary>本地遗传玩法事务写入资格：单人上下文、已加载存档、Host 写入门禁与事务门禁均开启。</summary>
    internal static bool CanWriteLocalSinglePlayer(HostApiStatus? status,bool localIsMultiplayer,bool secondaryScreen,
        bool saveLoaded,bool worldReady,bool mainPlayer,bool localPlayerPresent)=>
        saveLoaded&&worldReady&&mainPlayer&&localPlayerPresent&&
        IsSinglePlayerStatus(status,localIsMultiplayer,secondaryScreen,requireSaveAvailable:true)&&
        status!.CanWrite;

    /// <summary>
    /// 单人知识/科研结算写入资格：仅要求已验证的单人本地上下文，不受多人网络状态影响；
    /// SMAPI Saving 期间 Host 事务门禁与 SessionUsable 会关闭，但本地知识仍须落盘。
    /// </summary>
    internal static bool CanWriteLocalKnowledge(HostApiStatus? status,bool localIsMultiplayer,bool saveLoaded,
        bool worldReady,bool mainPlayer,bool localPlayerPresent)=>
        saveLoaded&&worldReady&&mainPlayer&&localPlayerPresent&&
        IsSinglePlayerStatus(status,localIsMultiplayer,secondaryScreen:false,requireSaveAvailable:false);

    /// <summary>单人知识/材料列表读取资格：不要求网络基线或多人会话已同步。</summary>
    internal static bool CanReadLocalKnowledge(HostApiStatus? status,bool localIsMultiplayer,bool saveLoaded,
        bool worldReady,bool mainPlayer,bool localPlayerPresent)=>
        saveLoaded&&worldReady&&mainPlayer&&localPlayerPresent&&
        IsSinglePlayerStatus(status,localIsMultiplayer,secondaryScreen:false,requireSaveAvailable:true);

    /// <summary>统一资格评估：按本地上下文、Host 状态与写入门禁给出稳定原因键。</summary>
    internal static LocalRuntimeEligibility Evaluate(HostApiStatus? status,bool runtimeInitialized,bool saveLoaded,
        bool worldReady,bool mainPlayer,bool localPlayerPresent,bool localIsMultiplayer,int screenId)
    {
        if(localIsMultiplayer||screenId!=0||
            status?.Role is HostMultiplayerRole.Host or HostMultiplayerRole.Guest)
            return new(LocalRuntimeAccess.AlphaMultiplayerUnsupported,false,true,MultiplayerUnsupportedMessageKey);
        if(!runtimeInitialized||status==null||!status.IsInitialized)
            return new(LocalRuntimeAccess.HostUnavailable,false,false,"host.api.uninitialized");
        if(!saveLoaded||!worldReady||!mainPlayer||!localPlayerPresent||
            status.Role!=HostMultiplayerRole.SinglePlayer)
            return new(LocalRuntimeAccess.SinglePlayerContextUnavailable,false,false,"host.world.unavailable");
        if(!status.IsSaveSessionAvailable)
            return new(LocalRuntimeAccess.SessionUnavailable,false,false,"host.save.unavailable");
        if(!status.CanWrite)
            return new(LocalRuntimeAccess.WriteUnavailable,false,false,"host.write.unavailable");
        return new(LocalRuntimeAccess.Ready,true,false,null);
    }
}
