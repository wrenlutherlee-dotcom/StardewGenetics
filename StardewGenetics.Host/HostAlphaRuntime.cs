using StardewGenetics.Core.Api;

namespace StardewGenetics.Host;

/// <summary>
/// Alpha 单人运行策略纯逻辑：以当前本地玩家、当前存档和世界状态作为唯一本地运行上下文，
/// 不依赖多人会话、握手、远端授权或客机同步；多人模式下统一停止遗传玩法写入。
/// </summary>
internal static class HostAlphaRuntime
{
    internal const string SinglePlayerOnlyError="host.alpha.single_player_only";
    internal const string RuntimeContextInvalidError="host.alpha.runtime_context_invalid";

    /// <summary>按当前游戏上下文解析多人角色；主屏之外的屏幕视为非本地可写上下文。</summary>
    internal static HostMultiplayerRole ResolveRole(bool worldReady,int screenId,bool isMainPlayer,
        bool isMultiplayer)
    {
        if(!worldReady||screenId!=0)return HostMultiplayerRole.Unknown;
        if(!isMainPlayer)return HostMultiplayerRole.Guest;
        return isMultiplayer?HostMultiplayerRole.Host:HostMultiplayerRole.SinglePlayer;
    }

    /// <summary>验证当前本地玩家与会话玩家、当前存档与会话存档归属一致且处于单人主屏上下文。</summary>
    internal static bool IsSinglePlayerContext(bool worldReady,int screenId,bool isMainPlayer,
        bool isLocalPlayer,bool isMultiplayer,bool samePlayerReference,long localPlayerId,long sessionPlayerId,
        string? currentSaveId,string? sessionSaveId)
    {
        if(!worldReady||screenId!=0||!isMainPlayer||!isLocalPlayer||isMultiplayer||!samePlayerReference)
            return false;
        if(localPlayerId<0||sessionPlayerId<0||localPlayerId!=sessionPlayerId)return false;
        if(string.IsNullOrWhiteSpace(sessionSaveId)||string.IsNullOrWhiteSpace(currentSaveId))
            return false;
        return string.Equals(currentSaveId,sessionSaveId,StringComparison.Ordinal);
    }

    /// <summary>本地写入资格：已初始化、已验证单人运行上下文、存档会话可写且外部事务门禁开启。</summary>
    internal static bool CanWrite(bool initialized,bool singlePlayerContext,bool saveSessionUsable,
        bool transactionGateOpen,bool blocked)=>
        initialized&&singlePlayerContext&&saveSessionUsable&&transactionGateOpen&&!blocked;

    /// <summary>解析本地写入不可用原因；多人角色明确返回 Alpha 单人模式限制码。</summary>
    internal static string? WriteUnavailableReason(bool initialized,bool blocked,bool worldReady,int screenId,
        bool isMainPlayer,bool isMultiplayer,bool singlePlayerContext,bool saveSessionUsable,
        bool transactionGateOpen)
    {
        if(!initialized)return "host.api.uninitialized";
        if(blocked)return "host.write.unavailable";
        if(!worldReady||screenId!=0)return "host.world.unavailable";
        if(!isMainPlayer)return "host.main_player_required";
        if(isMultiplayer)return SinglePlayerOnlyError;
        if(!singlePlayerContext)return RuntimeContextInvalidError;
        if(!saveSessionUsable)return "host.save.unavailable";
        if(!transactionGateOpen)return "host.transaction_gate_closed";
        return null;
    }
}
