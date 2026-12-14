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
            var saved=embedded?value:Helper.Data.ReadSaveData<string>("genetics-checkpoint");
            if(embedded&&string.IsNullOrWhiteSpace(saved))
                throw new InvalidDataException("Empty embedded genetics checkpoint.");
            var journalKey=Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(saveId)));
            var journalDirectory=Path.Combine(Helper.DirectoryPath,"joint-recovery");
            Directory.CreateDirectory(journalDirectory);
            var journal=new HostJointRecoveryJournal(Path.Combine(journalDirectory,journalKey+".json"),saveId);
            var recovery=journal.Inspect(saved);
            if(recovery!=HostRecoveryStatus.Clear)
            {
                var evidence=HostInventoryEvidence.Invalid;
                if(saved!=null&&(recovery==HostRecoveryStatus.CheckpointMatches||
                    recovery==HostRecoveryStatus.CheckpointBeforeIntent))
                {
                    using var evidenceSession=HostSaveSession.Open(core,saveId,saved);
                    var snapshot=evidenceSession.Store.Read();
                    if(core.TryRestoreSave(saveId,snapshot,out var state)&&state!=null)
                    {
                        var observed=SmapiItemContainer.Player(Game1.player,core.Bindings).Read();
                        var scan=InventoryScan.Scan(SmapiInventoryScanner.AdapterId,0,saveId,observed,state.Lifecycle.Find);
                        evidence=scan.Snapshot==null?HostInventoryEvidence.Invalid:journal.InspectInventory(scan.Snapshot);
                        Monitor.Log($"Genetics inventory recovery evidence: {evidence}; scan issues: {scan.Issues.Count}.",LogLevel.Warn);
                    }
                }
                Monitor.Log($"Genetics recovery required: {saveId} / {recovery} / {HostJointRecoveryJournal.Decide(recovery,evidence)}. Existing checkpoint and journal preserved.",LogLevel.Error);
                return;
            }
            save=HostSaveSession.Open(core,saveId,saved);
            Monitor.Log($"Genetics checkpoint opened: {saveId}. Bound-crop growth hook available.",LogLevel.Info);
        }
        catch(Exception ex)
        {
            Monitor.Log($"Genetics save unavailable; existing data preserved: {ex}",LogLevel.Error);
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
        if(blocked||colorBlocked||core==null||save==null)return;
        try{SmapiFlowerColorHook.Apply(crop,core,save);}
        catch(Exception ex){colorBlocked=true;Monitor.Log($"Flower color writes suspended: {ex}",LogLevel.Error);}
    }

    private void OnSaving(object? sender,SavingEventArgs e)
    {
        if(!Context.IsMainPlayer||save==null)return;
        // 核心检查点随游戏保存。
        try
        {
            var checkpoint=save.CaptureForSaving();
            Game1.player.modData[EmbeddedCheckpointKey]=checkpoint;
            if(!Game1.player.modData.TryGetValue(EmbeddedCheckpointKey,out var staged)||staged!=checkpoint)
                throw new InvalidOperationException("Embedded checkpoint staging failed.");
        }
        catch(Exception ex)
        {
            save.OnSaveFailed();
            Monitor.Log($"Genetics checkpoint staging failed; transaction writes disabled: {ex}",LogLevel.Error);
            throw;
        }
    }

    /// <summary>游戏保存结束只退出内存保存阶段，不确认磁盘事务原子性。</summary>
    private void OnSaved(object? sender,SavedEventArgs e)
    {
        if(Context.IsMainPlayer)save?.OnSaved();
    }

    private void OnReturnedToTitle(object? sender,ReturnedToTitleEventArgs e)
    {
        if(Context.ScreenId!=0)return;
        CloseSave();
    }

    private void CloseSave(){save?.Dispose();save=null;}
}
