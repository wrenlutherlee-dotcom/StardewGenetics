using StardewModdingAPI;
using HarmonyLib;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewModdingAPI.Events;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Transactions;
using System.Security.Cryptography;

namespace StardewGenetics.Host;

/// <summary>开发宿主入口，初始化规则并管理主机存档会话。</summary>
public sealed class ModEntry : Mod
{
    private const string EmbeddedCheckpointKey="StardewGenetics.Host/CheckpointV1";
    private GeneticsCore? core;
    private StartupApi? startup;
    private HostSaveSession? save;
    private HostSaveLifecycle? saveLifecycle;
    private SmapiFounderBootstrap? founderBootstrap;
    private SmapiPlantingTransaction? planting;
    private SmapiMaturityTransaction? maturity;
    private byte[]? hostSecret;
    private bool founderBootstrapBlocked;
    private bool plantingBlocked;
    private bool maturityBlocked;
    private bool founderBootstrapPending;
    private bool blocked;
    private bool growthBlocked;
    private bool colorBlocked;

    /// <summary>注册生命周期事件。</summary>
    public override void Entry(IModHelper helper)
    {
        startup=new StartupApi(id=>helper.ModRegistry.IsLoaded(id));
        helper.Events.GameLoop.UpdateTicked+=OnFirstTick;
        helper.Events.GameLoop.SaveLoaded+=OnSaveLoaded;
        helper.Events.GameLoop.Saving+=OnSaving;
        helper.Events.GameLoop.Saved+=OnSaved;
        helper.Events.GameLoop.ReturnedToTitle+=OnReturnedToTitle;
        helper.Events.Player.InventoryChanged+=OnInventoryChanged;
    }

    /// <summary>返回启动能力，不暴露核心实例。</summary>
    public override object GetApi()=>startup??throw new InvalidOperationException("Host not initialized.");

    private void OnFirstTick(object? sender,UpdateTickedEventArgs e)
    {
        Helper.Events.GameLoop.UpdateTicked-=OnFirstTick;
        if(Helper.ModRegistry.IsLoaded("StardewGenetics.Core"))
        {
            blocked=true;
            startup?.Abort();
            Monitor.Log("Legacy preview detected. Development host disabled.",LogLevel.Warn);
            return;
        }
        try
        {
            var key=HostRandomSecret.LoadOrCreate(Path.Combine(Helper.DirectoryPath,"host-secret.bin"));
            hostSecret=key.ToArray();
            var loaded=ContentPackLoader.Load(SmapiContentDiscovery.Read(Helper),
                ()=>new GeneticsCore(logger:new SmapiGeneticsLogger(Monitor),calculationRandom:new CalculationRandom(key)));
            if(loaded.Core==null)
            {
                foreach(var error in loaded.Errors)
                    Monitor.Log($"Content error: {error.OwnerId} / {error.Stage} / {error.Index} / {error.Code}",LogLevel.Error);
                blocked=true;
                startup?.Abort();
                return;
            }
            startup!.Complete(loaded.Core);
            core=loaded.Core;
            var harmony=new Harmony(ModManifest.UniqueID);
            SmapiGrowthHook.Install(harmony,ApplyGrowth);
            SmapiFlowerColorHook.Install(harmony,ApplyFlowerColor);
            SmapiPlantingInputHook.Install(harmony,InterceptManagedPlanting);
            SmapiMaturityHook.Install(harmony,ApplyMaturity);
            Monitor.Log($"Independent genetics host initialized. Content revision: {loaded.ContentRevision}",LogLevel.Info);
        }
        catch(Exception ex)
        {
            blocked=true;
            startup?.Abort();
            Monitor.Log($"Genetics host initialization failed: {ex}",LogLevel.Error);
        }
    }

    private void OnSaveLoaded(object? sender,SaveLoadedEventArgs e)
    {
        if(blocked||core==null||!Context.IsMainPlayer)return;
        CloseSave();
        growthBlocked=false;
        colorBlocked=false;
        try
        {
            var saveId=Constants.SaveFolderName;
            if(string.IsNullOrWhiteSpace(saveId))throw new InvalidOperationException("Missing save ID.");
            // 内嵌检查点存在时绝不回退到独立文件，包括内容损坏的情况。
            var embedded=Game1.player.modData.TryGetValue(EmbeddedCheckpointKey,out var value);
            var saved=HostCheckpointStorage.Select(saveId,embedded,value,()=>Helper.Data.ReadSaveData<string>("genetics-checkpoint"));
            var journalKey=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(saveId)));
            var journalDirectory=Path.Combine(Helper.DirectoryPath,"joint-recovery");
            Directory.CreateDirectory(journalDirectory);
            var journal=new HostJointRecoveryJournal(Path.Combine(journalDirectory,journalKey+".json"),saveId);
            var recovery=journal.Inspect(saved);
            if(recovery!=HostRecoveryStatus.Clear)
            {
                var evidence=HostInventoryEvidence.Invalid;
                bool reconciled=false;
                if(saved!=null&&(recovery==HostRecoveryStatus.CheckpointMatches||
                    recovery==HostRecoveryStatus.CheckpointBeforeIntent))
                {
                    using var evidenceSession=HostSaveSession.Open(core,saveId,saved);
                    var snapshot=evidenceSession.Store.Read();
                    if(core.TryRestoreSave(saveId,snapshot,out var state)&&state!=null)
                    {
                        var observed=SmapiItemContainer.Player(Game1.player,core.Bindings).Read();
                        var scan=InventoryScan.Scan(SmapiInventoryScanner.AdapterId,0,saveId,observed,state.Lifecycle.Find);
                        if(scan.Snapshot!=null)
                        {
                            if(recovery==HostRecoveryStatus.CheckpointMatches)
                            {
                                evidence=journal.InspectInventory(scan.Snapshot);
                                reconciled=evidence==HostInventoryEvidence.After&&
                                    journal.TryConfirmCommit(saved,scan.Snapshot,IsCurrentPlayerSlot);
                            }
                            else
                            {
                                evidence=journal.InspectCurrentIntentInventory(scan.Snapshot,IsCurrentPlayerSlot);
                                if(evidence==HostInventoryEvidence.Before&&
                                    journal.TryConfirmRollback(saved,scan.Snapshot,IsCurrentPlayerSlot))
                                {
                                    // 若存在此前已持久化的事务链，再独立确认并清除该历史。
                                    reconciled=journal.Read()==null||
                                        journal.TryConfirmCommit(saved,scan.Snapshot,IsCurrentPlayerSlot);
                                }
                            }
                        }
                        Monitor.Log($"Genetics inventory recovery evidence: {evidence}; scan issues: {scan.Issues.Count}.",LogLevel.Warn);
                    }
                }
                if(!reconciled)
                {
                    Monitor.Log($"Genetics recovery required: {saveId} / {recovery} / {HostJointRecoveryJournal.Decide(recovery,evidence)}. Existing checkpoint and journal preserved.",LogLevel.Error);
                    return;
                }
                Monitor.Log($"Genetics recovery reconciled from the loaded save: {saveId} / {recovery}.",LogLevel.Info);
            }
            save=HostSaveSession.Open(core,saveId,saved);
            saveLifecycle=new HostSaveLifecycle(save);
            if(hostSecret==null)throw new InvalidOperationException("Host identity secret unavailable.");
            var transactionExecutor=new HostJointTransactionExecutor(core,save,journal);
            founderBootstrap=new SmapiFounderBootstrap(core,save,transactionExecutor,hostSecret);
            planting=new SmapiPlantingTransaction(core,save,transactionExecutor,hostSecret);
            maturity=new SmapiMaturityTransaction(core,save,hostSecret);
            plantingBlocked=false;
            maturityBlocked=false;
            founderBootstrapBlocked=false;
            founderBootstrapPending=true;
            Helper.Events.GameLoop.UpdateTicked+=OnFounderBootstrapTick;
            Monitor.Log($"Genetics checkpoint opened: {saveId}. Bound-crop growth hook available.",LogLevel.Info);
        }
        catch(Exception ex)
        {
            Monitor.Log($"Genetics save unavailable; existing data preserved: {ex}",LogLevel.Error);
        }
    }

    /// <summary>接管明确映射的普通种子；失败时也阻止原版绕过遗传绑定。</summary>
    private bool InterceptManagedPlanting(StardewValley.Object seed,GameLocation location,
        int pixelX,int pixelY,Farmer? player)
    {
        if(core==null||!HostPlantingInputPolicy.ShouldIntercept(
            seed.Category==-74,
            core.Bindings.Find("stardew",seed.QualifiedItemId,MaterialRoles.Seed)!=null))
            return false;

        // 农场工人端及 Host 会话不可用时 fail-closed，避免生成没有遗传身份的植株。
        if(!Context.IsMainPlayer||player==null||!ReferenceEquals(player,Game1.player)||
            planting==null||plantingBlocked||save==null||!save.CanBeginTransaction)
            return true;

        try
        {
            var status=planting.TryPlant(seed,location,pixelX,pixelY,player);
            if(status==JointCommitStatus.Committed)
                Monitor.Log($"Genetic planting committed at {location.NameOrUniqueName} ({pixelX/64},{pixelY/64}).",LogLevel.Trace);
            else
            {
                if(status==JointCommitStatus.RecoveryRequired)
                {
                    plantingBlocked=true;
                    save.BlockTransactions();
                }
                Monitor.Log($"Managed seed planting was blocked: {status}.",LogLevel.Warn);
            }
        }
        catch(Exception ex)
        {
            plantingBlocked=true;
            save.BlockTransactions();
            Monitor.Log($"Managed seed planting failed; Host writes suspended for recovery: {ex}",LogLevel.Error);
        }

        return true;
    }

    private void OnFounderBootstrapTick(object? sender,UpdateTickedEventArgs e)
    {
        Helper.Events.GameLoop.UpdateTicked-=OnFounderBootstrapTick;
        if(!founderBootstrapPending)return;
        founderBootstrapPending=false;
        TryRegisterFounders(Game1.player);
    }

    private void OnInventoryChanged(object? sender,InventoryChangedEventArgs e)
    {
        if(!e.IsLocalPlayer||!Context.IsMainPlayer||
            !ReferenceEquals(e.Player,Game1.player))return;
        TryRegisterFounders(e.Player);
    }

    /// <summary>仅主机本地玩家库存变化后登记明确映射的种子；事务不确定时停止后续登记。</summary>
    private void TryRegisterFounders(Farmer player)
    {
        if(blocked||founderBootstrapBlocked||core==null||save==null||
            founderBootstrap==null||!save.CanBeginTransaction||
            !Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return;
        try
        {
            var report=founderBootstrap.RegisterMappedPlayerItems(player);
            if(report.Issues.Count>0)
            {
                founderBootstrapBlocked=true;
                Monitor.Log($"Founder registration paused: inventory validation reported {report.Issues.Count} issue(s).",LogLevel.Warn);
                return;
            }
            if(report.Registered>0)
                Monitor.Log($"Registered {report.Registered} mapped seed stack(s) as genetic founders.",LogLevel.Info);
            if(report.LastStatus==JointCommitStatus.RecoveryRequired)
            {
                founderBootstrapBlocked=true;
                Monitor.Log("Founder registration paused: transaction recovery is required.",LogLevel.Error);
            }
        }
        catch(Exception ex)
        {
            founderBootstrapBlocked=true;
            save.BlockTransactions();
            Monitor.Log($"Founder registration failed; host writes suspended for recovery: {ex}",LogLevel.Error);
        }
    }

    private static bool IsCurrentPlayerSlot(InventoryAddress address)
    {
        if(address.AdapterId!=SmapiInventoryScanner.AdapterId||
            address.ContainerId!="player:"+Game1.player.UniqueMultiplayerID.ToString(
                System.Globalization.CultureInfo.InvariantCulture)||
            !int.TryParse(address.SlotId,System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,out int index))
            return false;
        return index>=0&&index<Game1.player.Items.Count&&
            index.ToString(System.Globalization.CultureInfo.InvariantCulture)==address.SlotId;
    }

    private void ApplyMaturity(Crop crop,GameLocation environment,int tileX,int tileY)
    {
        if(blocked||maturityBlocked||core==null||save==null||maturity==null||
            !save.CanBeginTransaction)return;
        try
        {
            if(maturity.TryApply(crop,environment,tileX,tileY,out bool applied)&&applied)
                ApplyFlowerColor(crop);
            else if(!maturity.TryApply(crop,environment,tileX,tileY,out _))
                throw new InvalidOperationException("Maturity transaction could not be committed or reconciled.");
        }
        catch(Exception ex)
        {
            maturityBlocked=true;
            save.BlockTransactions();
            Monitor.Log($"Maturity writes suspended for reconciliation: {ex}",LogLevel.Error);
        }
    }

    private void ApplyGrowth(HoeDirt dirt)
    {
        if(blocked||growthBlocked||core==null||save==null||!save.CanBeginTransaction)return;
        try{SmapiGrowthHook.Apply(dirt,core,save);}
        catch(Exception ex){growthBlocked=true;Monitor.Log($"Growth writes suspended for reconciliation: {ex}",LogLevel.Error);}
    }

    private void ApplyFlowerColor(Crop crop)
    {
        if(blocked||colorBlocked||core==null||save==null||!save.CanBeginTransaction)return;
        try{SmapiFlowerColorHook.Apply(crop,core,save);}
        catch(Exception ex){colorBlocked=true;Monitor.Log($"Flower color writes suspended: {ex}",LogLevel.Error);}
    }

    private void OnSaving(object? sender,SavingEventArgs e)
    {
        if(!Context.IsMainPlayer||saveLifecycle==null)return;
        try
        {
            saveLifecycle.StageCheckpoint(checkpoint=>
                HostCheckpointStorage.Stage(Constants.SaveFolderName,checkpoint,
                    value=>Game1.player.modData[EmbeddedCheckpointKey]=value,
                    ()=>Game1.player.modData.TryGetValue(EmbeddedCheckpointKey,out var staged)?staged:null));
        }
        catch(Exception ex)
        {
            Monitor.Log($"Genetics checkpoint staging failed; transaction writes disabled: {ex}",LogLevel.Error);
            throw;
        }
    }

    /// <summary>游戏保存结束只退出内存保存阶段，不确认磁盘事务原子性。</summary>
    private void OnSaved(object? sender,SavedEventArgs e)
    {
        if(Context.IsMainPlayer)saveLifecycle?.OnSaved();
    }

    private void OnReturnedToTitle(object? sender,ReturnedToTitleEventArgs e)
    {
        if(Context.ScreenId!=0)return;
        CloseSave();
    }

    private void CloseSave()
    {
        Helper.Events.GameLoop.UpdateTicked-=OnFounderBootstrapTick;
        save?.Dispose();
        save=null;
        saveLifecycle=null;
        founderBootstrap=null;
        planting=null;
        maturity=null;
        founderBootstrapBlocked=false;
        plantingBlocked=false;
        maturityBlocked=false;
        founderBootstrapPending=false;
    }
}
