using StardewGenetics.Core.History;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>B10 全局收敛：会话快照缓存/修订追踪、检查点验证与高频路径回归审计。</summary>
public sealed class B10ConvergenceTests
{
    [Fact]
    public void HostSaveSessionTracksRevisionReceiptsAndCapturesWithoutStaleState()
    {
        var core=new GeneticsCore();
        core.FreezeRules();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            core.TryRestoreSave("save",snapshot,out var state)?state:null;
        using var session=HostSaveSession.Open(core,"save",null);
        Assert.Equal(0,session.CoreRevision);
        string initial=session.Capture();
        Assert.True(TransactionCheckpointCodec.TryDecode(initial,out var initialCheckpoint));
        Assert.Equal(0,initialCheckpoint!.State.Revision);
        Assert.Empty(initialCheckpoint.Receipts);

        var transactions=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,
            transactions.Prepare("b10-tx","fp",0,_=>true,out var prepared).Status);
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(prepared!).Status);
        Assert.Equal(1,session.CoreRevision);
        Assert.Equal(1,session.Store.Read().Revision);
        Assert.NotNull(session.Store.Find("b10-tx"));

        // 重复读取同一修订共享缓存快照，回执不会被重复追加；同一快照的检查点编码保持稳定。
        Assert.Equal(1,session.Store.Read().Revision);
        string first=session.Capture(),second=session.Capture();
        Assert.Equal(first,second);
        Assert.True(TransactionCheckpointCodec.TryDecode(first,out var afterCommit));
        Assert.Equal(1,afterCommit!.State.Revision);
        Assert.Single(afterCommit.Receipts);
        Assert.Equal("b10-tx",afterCommit.Receipts[0].Id);
        // 幂等重放不推进修订、不复制回执。
        Assert.Equal(TransactionStatus.Reused,transactions.Commit(prepared!).Status);
        Assert.Equal(1,session.CoreRevision);
        Assert.Equal(first,session.Capture());

        using var reopened=HostSaveSession.Open(core,"save",first);
        Assert.Equal(1,reopened.CoreRevision);
        Assert.NotNull(reopened.Store.Find("b10-tx"));
        Assert.Equal(1,reopened.Store.Read().Revision);
        Assert.True(TransactionCheckpointCodec.TryDecode(reopened.Capture(),out var reopenedCheckpoint));
        Assert.Equal(1,reopenedCheckpoint!.State.Revision);
        Assert.Single(reopenedCheckpoint.Receipts);
    }

    [Fact]
    public void TransactionCheckpointRejectsInvalidSnapshotWithoutJsonRoundTrip()
    {
        var valid=new CoreSaveSnapshot(1,"save",0,new LineageSnapshot(1,Array.Empty<LineageNode>()),
            new LifecycleSnapshot(1,0,Array.Empty<TrackedMaterial>(),Array.Empty<string>(),
                Array.Empty<MaterialHistoryEntry>(),Array.Empty<GeneticChangeEntry>()));
        string encoded=TransactionCheckpointCodec.Encode(
            new TransactionCheckpoint(1,valid,Array.Empty<TransactionReceipt>()));
        Assert.True(TransactionCheckpointCodec.TryDecode(encoded,out _));
        foreach(var invalid in new[]{
            valid with {Version=2},valid with {SaveId=""},valid with {Revision=-1},
            valid with {Lineage=null!},valid with {Lifecycle=null!}})
        {
            var checkpoint=new TransactionCheckpoint(1,invalid,Array.Empty<TransactionReceipt>());
            Assert.Throws<ArgumentException>(()=>TransactionCheckpointCodec.Encode(checkpoint));
        }
    }

    [Fact]
    public void HighFrequencyPerformanceGuardsAndJunimoQualityParityStayWired()
    {
        string checkpoint=Read("StardewGenetics.Core","Transactions","TransactionCheckpoint.cs");
        Assert.Contains("CoreSaveCodec.Valid(value.State)",checkpoint,StringComparison.Ordinal);
        Assert.DoesNotContain("CoreSaveCodec.Encode(value.State)",checkpoint,StringComparison.Ordinal);
        Assert.DoesNotContain("CoreSaveCodec.TryDecode(CoreSaveCodec.Encode",checkpoint,StringComparison.Ordinal);
        string coreSave=Read("StardewGenetics.Core","Persistence","CoreSaveState.cs");
        Assert.Contains("internal static bool Valid(CoreSaveSnapshot? value)",coreSave,StringComparison.Ordinal);

        string session=Read("StardewGenetics.Host","HostSaveSession.cs");
        Assert.Contains("private sealed class TrackedStore",session,StringComparison.Ordinal);
        Assert.Contains("internal long CoreRevision=>tracked.Revision;",session,StringComparison.Ordinal);
        Assert.Contains("Snapshot=next;",session,StringComparison.Ordinal);
        Assert.Contains("internal string EncodeCheckpoint()",session,StringComparison.Ordinal);

        string hostEntry=Read("StardewGenetics.Host","ModEntry.cs");
        Assert.Contains("TryGetCachedCoreState(out var state)",hostEntry,StringComparison.Ordinal);
        Assert.Contains("SmapiGrowthHook.Apply(dirt,core,save,state,save.CoreRevision)",hostEntry,StringComparison.Ordinal);
        Assert.Contains("SmapiFlowerColorHook.Apply(crop,core,save,state,save.CoreRevision)",hostEntry,StringComparison.Ordinal);
        int adjust=hostEntry.IndexOf("private int AdjustGeneticSalePrice(",StringComparison.Ordinal);
        Assert.True(adjust>=0);
        int rawCheck=hostEntry.IndexOf("var raw=item.modData.TryGetValue(SmapiMaterialBinding.Key",
            adjust,StringComparison.Ordinal);
        int indexEnsure=hostEntry.IndexOf("if(!TryEnsureMaterialIndex())return vanillaPrice;",
            adjust,StringComparison.Ordinal);
        Assert.True(rawCheck>adjust&&indexEnsure>rawCheck);

        string growth=Read("StardewGenetics.Host","SmapiGrowthHook.cs");
        string flower=Read("StardewGenetics.Host","SmapiFlowerColorHook.cs");
        foreach(var source in new[]{growth,flower})
        {
            Assert.DoesNotContain("Store.Read()",source,StringComparison.Ordinal);
            Assert.DoesNotContain("TryRestoreSave(",source,StringComparison.Ordinal);
            Assert.Contains("save.CoreRevision!=revision",source,StringComparison.Ordinal);
        }
        Assert.Contains("GrowthActionSelection.Select(plan)",growth,StringComparison.Ordinal);

        string founder=Read("StardewGenetics.Host","SmapiFounderBootstrap.cs");
        int prefilter=founder.IndexOf(
            "var targets=CollectUnboundBindingTargets(player,allowMappedHarvest,onlyIndex,includeWorld);",
            StringComparison.Ordinal);
        int initialRead=founder.IndexOf("var snapshot=session.Store.Read();",prefilter,
            StringComparison.Ordinal);
        Assert.True(prefilter>=0&&initialRead>prefilter);
        Assert.Contains("private string? ResolveItemSpecies(Item? item,bool explicitHarvestInput)",founder,
            StringComparison.Ordinal);
        Assert.Contains("SmapiBatchHook.IsManaged(item)",founder,StringComparison.Ordinal);

        string plantSite=Read("StardewGenetics.Host","HostPlantSite.cs");
        int loadedStart=plantSite.IndexOf("internal static bool IsLoaded(GameLocation? location)",
            StringComparison.Ordinal);
        int loadedEnd=plantSite.IndexOf("internal static GameLocation? FindLocation(",loadedStart,
            StringComparison.Ordinal);
        Assert.True(loadedStart>=0&&loadedEnd>loadedStart);
        Assert.DoesNotContain("LoadedLocations()",plantSite[loadedStart..loadedEnd],StringComparison.Ordinal);

        string habitat=Read("StardewGenetics.Host","SmapiHarvestSlotPreparation.cs");
        Assert.Contains("slot.Quality!=(index==0?harvest.Quality:0)",habitat,StringComparison.Ordinal);
        Assert.Contains("slots[index],index==0?harvest.Quality:0)",habitat,StringComparison.Ordinal);
        Assert.DoesNotContain("slots[index],harvest.Quality)",habitat,StringComparison.Ordinal);

        string codex=Read("StardewGenetics.Base","CodexRuntime.cs");
        int tooltip=codex.IndexOf("internal string? BuildTooltipSuffix(Item item)",StringComparison.Ordinal);
        int bindingFastPath=codex.IndexOf("item.modData.ContainsKey(TastingContract.MaterialBindingKey)",
            tooltip,StringComparison.Ordinal);
        int signature=codex.IndexOf("string signature=TooltipSignature(item);",tooltip,StringComparison.Ordinal);
        Assert.True(tooltip>=0&&bindingFastPath>tooltip&&signature>bindingFastPath);
        Assert.Contains("TastingContract.CarrierBindingKey",codex[tooltip..signature],StringComparison.Ordinal);
    }

    [Fact]
    public void SaveStagingSkipsLiveConfirmationWithoutOrdinaryHarvestEvidence()
    {
        string entry=Read("StardewGenetics.Host","ModEntry.cs");
        int stage=entry.IndexOf("private void StageSave()",StringComparison.Ordinal);
        int precheck=entry.IndexOf("if(allowConfirmation&&recoveryJournal?.IntentCount>0)",
            stage,StringComparison.Ordinal);
        Assert.True(stage>=0&&precheck>stage);
        string block=entry[precheck..entry.IndexOf("recoveryJournal?.FlushSessionEvidence();",precheck,
            StringComparison.Ordinal)];
        Assert.Contains("if(!hasOrdinaryHarvestOutputs)",block,StringComparison.Ordinal);
        Assert.Contains("if(quickSaveLifecycle==null)",block,StringComparison.Ordinal);
        Assert.Contains("TryConfirmLiveJournal(checkpoint,clearJournal:false,omissions:omissions)",block,
            StringComparison.Ordinal);
        Assert.Contains("TryStageOrdinarySaveConfirmation(checkpoint,confirmation)",block,
            StringComparison.Ordinal);
        string journal=Read("StardewGenetics.Host","HostJointRecoveryJournal.cs");
        Assert.Contains("out bool hasOrdinaryHarvestOutputs",journal,StringComparison.Ordinal);
        Assert.Contains("hasOrdinaryHarvestOutputs=entry!=null&&HasOrdinaryOutputs(entry);",journal,
            StringComparison.Ordinal);
    }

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

    private static string Read(params string[] parts)=>File.ReadAllText(
        Path.Combine(new[]{RepoRoot()}.Concat(parts).ToArray()));
}
