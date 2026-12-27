using System.Globalization;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Diagnostics;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>将主机玩家的受管理种子放置转换为可恢复的联合种植事务。</summary>
internal sealed class SmapiPlantingTransaction
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointTransactionExecutor transactions;
    private readonly byte[] secret;
    private readonly HostGameplayPolicyEngine? gameplayPolicies;
    private readonly IReadOnlyList<HostCropEnvironmentPolicyDefinition> cropEnvironmentPolicies;
    private readonly HostCropFingerprintCache cropFingerprints=new();

    internal SmapiPlantingTransaction(GeneticsCore core,HostSaveSession session,
        HostJointTransactionExecutor transactions,byte[] secret,HostGameplayPolicyEngine? gameplayPolicies=null,
        IReadOnlyList<HostCropEnvironmentPolicyDefinition>? cropEnvironmentPolicies=null)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.transactions=transactions??throw new ArgumentNullException(nameof(transactions));
        this.secret=secret?.ToArray()??throw new ArgumentNullException(nameof(secret));
        this.gameplayPolicies=gameplayPolicies;
        this.cropEnvironmentPolicies=cropEnvironmentPolicies??Array.Empty<HostCropEnvironmentPolicyDefinition>();
        if(this.secret.Length<32)throw new ArgumentException("Host secret is too short.",nameof(secret));
    }

    /// <summary>仅显式映射的普通种子由遗传种植事务接管。</summary>
    internal bool IsManagedSeed(StardewValley.Object? item)
        =>item!=null&&item.Category==-74&&
            core.Bindings.Find("stardew",item.QualifiedItemId,MaterialRoles.Seed)!=null;

    /// <summary>新的一天清空跨种植复用的作物指纹，避免持有已移除作物的长期引用。</summary>
    internal void ClearCropFingerprints()=>cropFingerprints.Clear();

    /// <summary>
    /// 通过真实目标地块预检、Core 候选准备及 Host 联合事务完成种植。
    /// 调用方必须拦截原版 placementAction 的后续执行及其独立扣种子行为。
    /// </summary>
    internal JointCommitStatus TryPlant(StardewValley.Object seed,GameLocation location,
        int pixelX,int pixelY,Farmer player,bool pot=false)
    {
        long started=PerformanceDiagnostics.Start();
        try{return TryPlantCore(seed,location,pixelX,pixelY,player,pot);}
        finally{PerformanceDiagnostics.Stop("host.planting.total.ms",started);}
    }

    private JointCommitStatus TryPlantCore(StardewValley.Object seed,GameLocation location,
        int pixelX,int pixelY,Farmer player,bool pot)
    {
        if(!IsManagedSeed(seed)||!Context.IsMainPlayer||
            !ReferenceEquals(player,Game1.player)||!ReferenceEquals(location,Game1.currentLocation)||
            !ReferenceEquals(player.currentLocation,location)||!ReferenceEquals(player.ActiveObject,seed)||
            !session.CanBeginTransaction||!core.RulesFrozen||
            string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))
            return JointCommitStatus.Rejected;

        int itemIndex=-1;
        for(int i=0;i<player.Items.Count;i++)
        {
            if(!ReferenceEquals(player.Items[i],seed))continue;
            itemIndex=i;
            break;
        }
        if(itemIndex<0||seed.Stack<=0)return JointCommitStatus.Rejected;

        var currentSnapshot=session.Store.Read();
        string saveId=currentSnapshot.SaveId;
        if(string.IsNullOrWhiteSpace(saveId)||saveId!=session.SaveId)return JointCommitStatus.Rejected;
        long restoreStarted=PerformanceDiagnostics.Start();
        var restore=session.Restore;
        var currentState=TransactionStateCache.ReadOnlyState(currentSnapshot,restore);
        PerformanceDiagnostics.Stop("host.planting.restore.ms",restoreStarted);
        if(currentState==null)return JointCommitStatus.Rejected;

        string playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        var seedAddress=new InventoryAddress(SmapiInventoryScanner.AdapterId,playerContainer,
            itemIndex.ToString(CultureInfo.InvariantCulture));
        if(!HostPlantingInputPolicy.TryGetTileCoordinates(pixelX,pixelY,out int tileX,out int tileY))
            return JointCommitStatus.Rejected;
        var proof=SmapiPlantingSlotPreparation.Observe(player,location,tileX,tileY,
            seedAddress,saveId,core.Bindings,currentState.Lifecycle.Find,pot);
        if(proof==null)return JointCommitStatus.Rejected;

        long scanStarted=PerformanceDiagnostics.Start();
        // 种植只改种子槽与目标作物槽；按相同内容复核的局部观察替代每粒种子的全世界扫描。
        var scan=SmapiPlantingScopeScanner.Scan(player,location,tileX,tileY,pot,saveId,0,core.Bindings,
            currentState.Lifecycle.Find,out var observations,currentState.Lifecycle.FindCarrier,
            core.InheritanceDefinitions,cropFingerprints);
        PerformanceDiagnostics.Stop("host.planting.initial_scan.ms",scanStarted);
        if(scan.Snapshot==null||scan.Issues.Count!=0)
            return JointCommitStatus.Rejected;

        var seedSlot=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==seedAddress);
        if(seedSlot==null||seedSlot.Quantity!=seed.Stack||
            string.IsNullOrWhiteSpace(seedSlot.MaterialId))
            return JointCommitStatus.Rejected;
        var tracked=currentState.Lifecycle.Find(seedSlot.MaterialId);
        if(tracked==null||tracked.State!="core.active"||
            tracked.Record.Material.Kind!=GeneticMaterialKind.Individual||
            tracked.Record.Material.Identity.SpeciesId!=proof.Evidence.SpeciesId)
            return JointCommitStatus.Rejected;
        bool requiresSeasonExtension=SmapiCropEnvironment.RequiresSeasonExtension(location,seed.ItemId,pot);
        if(requiresSeasonExtension&&!SmapiCropEnvironment.CanExtendPlanting(core,tracked.Record,location,
            seed.ItemId,pot,cropEnvironmentPolicies))
            return JointCommitStatus.Rejected;
        if(requiresSeasonExtension)
            proof=proof with {AllowSeasonExtension=true};

        // Alpha.2 仅对显式 seedling 角色的实验植株应用已注册玩法解锁规则；普通种子/第三方独立 Host 不受影响。
        if(gameplayPolicies!=null&&
            core.Bindings.Find("stardew",seed.QualifiedItemId,HostBreeding.SeedlingRole)!=null)
        {
            var unlockContext=new HostGameplayPolicyContext(player.UniqueMultiplayerID,saveId,
                HostGameplayOperationKind.ExperimentalPlanting,seed.Stack,proof.Evidence.SpeciesId,
                seedSlot.MaterialId,seed.QualifiedItemId,null,Game1.stats.DaysPlayed,Game1.timeOfDay,
                Game1.currentSeason,pot?"pot":"field",1,1);
            if(!gameplayPolicies.EvaluateGameplayUnlocks(unlockContext,out _,out _))
                return JointCommitStatus.Rejected;
        }

        var plantAddress=pot
            ?HostPlantSlotAddress.CreatePot(location.NameOrUniqueName,tileX,tileY)
            :HostPlantSlotAddress.Create(location.NameOrUniqueName,tileX,tileY);
        long day=Game1.stats.DaysPlayed;
        long tick=checked(day*10000L+Game1.timeOfDay);
        var time=new GeneticTime("stardew:"+saveId,tick);
        string revision=currentSnapshot.Revision.ToString(CultureInfo.InvariantCulture);
        string transactionId=HostStableIdentity.Derive(secret,"planting-transaction",
            saveId,seedSlot.MaterialId,plantAddress.ContainerId,plantAddress.SlotId,
            proof.Evidence.SeedFingerprint,revision);
        string plantMaterialId=seedSlot.Quantity==1
            ?seedSlot.MaterialId
            :HostStableIdentity.Derive(secret,"planting-material",transactionId,seedSlot.MaterialId);

        long prepareStarted=PerformanceDiagnostics.Start();
        var preparation=new PlantingPreparation(session.Store,restore,core.Bindings,core.Development);
        var prepared=preparation.Prepare(transactionId,core.EffectiveRuleFingerprint!,
            currentSnapshot.Revision,scan.Snapshot,seedAddress,plantAddress,
            seed.QualifiedItemId,seed.ItemId,"stardew",plantMaterialId,time);
        PerformanceDiagnostics.Stop("host.planting.prepare.ms",prepareStarted);
        if(prepared==null)return JointCommitStatus.Rejected;

        var physicalGuard=PhysicalInventoryGuard.ForPlan(scan.Snapshot,prepared.Inventory,observations);
        if(physicalGuard==null)return JointCommitStatus.Rejected;

        long executeStarted=PerformanceDiagnostics.Start();
        try{return transactions.ExecutePlanting(player,prepared.Core,scan.Snapshot,
            prepared.Inventory,physicalGuard,proof,_=>true,cropFingerprints);}
        finally{PerformanceDiagnostics.Stop("host.planting.execute.ms",executeStarted);}
    }
}
