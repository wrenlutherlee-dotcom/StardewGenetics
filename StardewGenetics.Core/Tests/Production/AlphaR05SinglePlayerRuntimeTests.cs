using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Production.Tests;

/// <summary>
/// Alpha R05 单人运行模式回归：Host 本地上下文门禁、外部事务门禁可逆暂停、单人存档不初始化多人网络、
/// 既有保存/恢复/事务门禁不被绕过。
/// </summary>
public sealed class AlphaR05SinglePlayerRuntimeTests
{
    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string ReadHostFile(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{RepoRoot(),"StardewGenetics.Host"}.Concat(parts).ToArray()))
            .Replace("\r\n","\n");

    [Fact]
    public void AlphaHostRuntimeResolvesLocalRoleAndValidatesSinglePlayerContext()
    {
        Assert.Equal(HostMultiplayerRole.Unknown,
            HostAlphaRuntime.ResolveRole(worldReady:false,screenId:0,isMainPlayer:true,isMultiplayer:false));
        Assert.Equal(HostMultiplayerRole.Unknown,
            HostAlphaRuntime.ResolveRole(worldReady:true,screenId:1,isMainPlayer:true,isMultiplayer:false));
        Assert.Equal(HostMultiplayerRole.Guest,
            HostAlphaRuntime.ResolveRole(worldReady:true,screenId:0,isMainPlayer:false,isMultiplayer:true));
        Assert.Equal(HostMultiplayerRole.Host,
            HostAlphaRuntime.ResolveRole(worldReady:true,screenId:0,isMainPlayer:true,isMultiplayer:true));
        Assert.Equal(HostMultiplayerRole.SinglePlayer,
            HostAlphaRuntime.ResolveRole(worldReady:true,screenId:0,isMainPlayer:true,isMultiplayer:false));

        bool Check(bool worldReady=true,int screenId=0,bool isMainPlayer=true,bool isLocalPlayer=true,
            bool isMultiplayer=false,bool samePlayer=true,long localId=1001,long sessionId=1001,
            string? currentSave="save-a",string? sessionSave="save-a")=>
            HostAlphaRuntime.IsSinglePlayerContext(worldReady,screenId,isMainPlayer,isLocalPlayer,
                isMultiplayer,samePlayer,localId,sessionId,currentSave,sessionSave);

        Assert.True(Check());
        Assert.False(Check(worldReady:false));
        Assert.False(Check(screenId:1));
        Assert.False(Check(isMainPlayer:false));
        Assert.False(Check(isLocalPlayer:false));
        Assert.False(Check(isMultiplayer:true));
        Assert.False(Check(samePlayer:false));
        Assert.False(Check(localId:1001,sessionId:1002));
        Assert.True(Check(localId:-1,sessionId:-1));
        Assert.True(Check(localId:-9007199254740993L,sessionId:-9007199254740993L));
        Assert.False(Check(localId:-1,sessionId:-2));
        Assert.False(Check(currentSave:"save-b"));
        Assert.False(Check(currentSave:null));
        Assert.False(Check(sessionSave:""));
    }

    [Fact]
    public void AlphaHostRuntimeWriteGateRequiresEveryLocalConditionAndReportsReason()
    {
        Assert.Equal("host.alpha.single_player_only",HostAlphaRuntime.SinglePlayerOnlyError);
        Assert.True(HostAlphaRuntime.CanWrite(initialized:true,singlePlayerContext:true,saveSessionUsable:true,
            transactionGateOpen:true,blocked:false));
        Assert.False(HostAlphaRuntime.CanWrite(initialized:false,singlePlayerContext:true,saveSessionUsable:true,
            transactionGateOpen:true,blocked:false));
        Assert.False(HostAlphaRuntime.CanWrite(initialized:true,singlePlayerContext:false,saveSessionUsable:true,
            transactionGateOpen:true,blocked:false));
        Assert.False(HostAlphaRuntime.CanWrite(initialized:true,singlePlayerContext:true,saveSessionUsable:false,
            transactionGateOpen:true,blocked:false));
        Assert.False(HostAlphaRuntime.CanWrite(initialized:true,singlePlayerContext:true,saveSessionUsable:true,
            transactionGateOpen:false,blocked:false));
        Assert.False(HostAlphaRuntime.CanWrite(initialized:true,singlePlayerContext:true,saveSessionUsable:true,
            transactionGateOpen:true,blocked:true));

        string? Reason(bool initialized=true,bool blocked=false,bool worldReady=true,int screenId=0,
            bool isMainPlayer=true,bool isMultiplayer=false,bool singlePlayerContext=true,
            bool saveSessionUsable=true,bool transactionGateOpen=true)=>
            HostAlphaRuntime.WriteUnavailableReason(initialized,blocked,worldReady,screenId,isMainPlayer,
                isMultiplayer,singlePlayerContext,saveSessionUsable,transactionGateOpen);

        Assert.Null(Reason());
        Assert.Equal("host.api.uninitialized",Reason(initialized:false));
        Assert.Equal("host.write.unavailable",Reason(blocked:true));
        Assert.Equal("host.world.unavailable",Reason(worldReady:false));
        Assert.Equal("host.world.unavailable",Reason(screenId:1));
        Assert.Equal("host.main_player_required",Reason(isMainPlayer:false));
        Assert.Equal(HostAlphaRuntime.SinglePlayerOnlyError,Reason(isMultiplayer:true));
        Assert.Equal(HostAlphaRuntime.RuntimeContextInvalidError,Reason(singlePlayerContext:false));
        Assert.Equal("host.save.unavailable",Reason(saveSessionUsable:false));
        Assert.Equal("host.transaction_gate_closed",Reason(transactionGateOpen:false));
    }

    [Fact]
    public void ExternalSinglePlayerGateBlocksAndReopensWithoutDisposingSaveSession()
    {
        var core=new GeneticsCore();
        core.FreezeRules();
        using var session=HostSaveSession.Open(core,"r05-single-save",null);
        bool contextActive=true;
        session.SetExternalGate(()=>contextActive);

        Assert.True(session.CanBeginTransaction);
        string before=session.Capture();
        Assert.False(string.IsNullOrWhiteSpace(before));

        // 运行中切换多人/上下文失效：门禁立即拒绝新事务与检查点捕获，但不销毁会话。
        contextActive=false;
        Assert.False(session.CanBeginTransaction);
        Assert.Throws<InvalidOperationException>(()=>session.Capture());

        // 回到合法单人上下文后恢复可用，不要求重载或重建会话。
        contextActive=true;
        Assert.True(session.CanBeginTransaction);
        Assert.False(string.IsNullOrWhiteSpace(session.Capture()));

        // 既有保存阶段门禁仍独立生效，不被单人门禁替代。
        Assert.False(string.IsNullOrWhiteSpace(session.CaptureForSaving()));
        Assert.False(session.CanBeginTransaction);
        session.OnSaved();
        Assert.True(session.CanBeginTransaction);

        session.BlockTransactions();
        Assert.False(session.CanBeginTransaction);
        Assert.Throws<InvalidOperationException>(()=>session.Capture());
    }

    [Fact]
    public void HostModEntrySinglePlayerSaveLoadSkipsNetworkAndKeepsExistingTransactionGates()
    {
        string entry=ReadHostFile("ModEntry.cs");
        foreach(string marker in new[]
                {
                    "()=>SaveSessionAvailableForApi()",
                    "()=>CanWriteSinglePlayerGameplay()",
                    "private bool SinglePlayerContextActive()",
                    "private bool SaveSessionAvailableForApi()",
                    "private bool CanWriteSinglePlayerGameplay()",
                    "private void OnAlphaRuntimeWatch(object? sender,UpdateTickedEventArgs e)",
                    "ReferenceEquals(Game1.player,sessionPlayer)",
                    "Game1.player.UniqueMultiplayerID!=sessionPlayerId",
                    "string.Equals(Constants.SaveFolderName,sessionSaveId,StringComparison.Ordinal)",
                    "hostRuntimeReady&&!blocked&&SinglePlayerContextActive()&&save?.CanBeginTransaction==true",
                    "startup?.NotifySaveSessionChanged(HostSaveSessionState.Frozen);",
                    "()=>!blocked&&!founderBootstrapBlocked&&founderBootstrap!=null&&save!=null&&",
                    "save.CanBeginTransaction",
                    "HostJointRecoveryJournal"
                })
            Assert.Contains(marker,entry,StringComparison.Ordinal);

        int singleBranch=entry.IndexOf("// 单人模式不初始化多人网络握手",StringComparison.Ordinal);
        Assert.True(singleBranch>=0);
        string singleCode=entry.Substring(singleBranch,Math.Min(900,entry.Length-singleBranch));
        Assert.Contains("network?.Close();",singleCode,StringComparison.Ordinal);
        Assert.Contains("activeSession.SetExternalGate(()=>SinglePlayerContextActive());",singleCode,
            StringComparison.Ordinal);
        Assert.DoesNotContain("CreateRemoteTransactionCoordinator",singleCode,StringComparison.Ordinal);

        int multiplayerBranch=entry.IndexOf("// 多人游戏遗传玩法写入",StringComparison.Ordinal);
        Assert.True(multiplayerBranch>=0&&multiplayerBranch<singleBranch);
        int multiplayerCondition=entry.LastIndexOf("if(Context.IsMultiplayer)",multiplayerBranch,StringComparison.Ordinal);
        Assert.True(multiplayerCondition>=0&&multiplayerCondition<multiplayerBranch);
        string multiplayerCode=entry.Substring(multiplayerCondition,singleBranch-multiplayerCondition);
        Assert.Contains("if(Context.IsMultiplayer)",multiplayerCode,StringComparison.Ordinal);
        Assert.Contains("network?.Open(runtimeRevision,CreateRemoteTransactionCoordinator(saveId)",multiplayerCode,
            StringComparison.Ordinal);
        Assert.Contains("supports single-player only",multiplayerCode,StringComparison.Ordinal);
        // 旧的无条件网关分支已被替换：CanWrite 必须经过本地单人上下文，而不是仅检查主玩家与存档。
        Assert.DoesNotContain("()=>Context.IsWorldReady&&Context.IsMainPlayer&&!blocked&&save?.CanBeginTransaction==true",
            entry,StringComparison.Ordinal);
    }

    [Fact]
    public void HostRuntimePolicySourceHasNoFabricatedIdentityOrGlobalWriteBypass()
    {
        string policy=ReadHostFile("HostAlphaRuntime.cs");
        Assert.Contains("host.alpha.single_player_only",policy,StringComparison.Ordinal);
        Assert.Contains("HostMultiplayerRole.SinglePlayer",policy,StringComparison.Ordinal);
        Assert.DoesNotContain("UniqueMultiplayerID",policy,StringComparison.Ordinal);
        Assert.DoesNotContain("return true",policy,StringComparison.Ordinal);
        Assert.DoesNotContain("Context.",policy,StringComparison.Ordinal);
        Assert.DoesNotContain("Mains.Player",policy,StringComparison.Ordinal);
    }
}
