using System.Globalization;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

internal enum SmapiPlantRemovalDecision { NotManaged, Removed, Blocked }

/// <summary>将已确认的田间植株破坏转换为 Core 生命周期与物理 Crop 的联合事务。</summary>
internal sealed class SmapiPlantRemovalTransaction
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointTransactionExecutor transactions;
    private readonly byte[] secret;

    internal SmapiPlantRemovalTransaction(GeneticsCore core,HostSaveSession session,
        HostJointTransactionExecutor transactions,byte[] secret)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.transactions=transactions??throw new ArgumentNullException(nameof(transactions));
        this.secret=secret?.ToArray()??throw new ArgumentNullException(nameof(secret));
        if(this.secret.Length<32)throw new ArgumentException("Host secret is too short.",nameof(secret));
    }

    /// <summary>仅处理有明确遗传绑定且原因可确认的普通田间 Crop 移除。</summary>
    internal SmapiPlantRemovalDecision TryRemove(HoeDirt dirt,Vector2 tile,
        PlantRemovalReason reason,bool showAnimation,GameLocation? backgroundLocation=null)
    {
        if(dirt?.crop is not Crop crop)return SmapiPlantRemovalDecision.NotManaged;
        if(!crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))
            return SmapiPlantRemovalDecision.NotManaged;

        bool background=backgroundLocation!=null;
        GameLocation? location=backgroundLocation??Game1.currentLocation;
        if(!Context.IsMainPlayer||location==null||!HostPlantSite.IsLoaded(location)||
            (background&&!ReferenceEquals(dirt.Location,location))||
            (!background&&!ReferenceEquals(Game1.player.currentLocation,Game1.currentLocation))||
            !session.CanBeginTransaction||!core.RulesFrozen||
            string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))
            return SmapiPlantRemovalDecision.Blocked;

        try
        {
            bool pot=HostPlantSite.IsPotDirt(location,tile,dirt);
            if(!HostPlantSite.Matches(location,tile,dirt,pot)||!ReferenceEquals(dirt.crop,crop))
                return SmapiPlantRemovalDecision.Blocked;

            var currentSnapshot=session.Store.Read();
            string saveId=currentSnapshot.SaveId;
            if(string.IsNullOrWhiteSpace(saveId))return SmapiPlantRemovalDecision.Blocked;
            CoreSaveState? Restore(CoreSaveSnapshot value)
                =>core.TryRestoreSave(saveId,value,out var restored)?restored:null;
            var currentState=Restore(currentSnapshot);
            if(currentState==null)return SmapiPlantRemovalDecision.Blocked;

            string seedObjectId=crop.netSeedIndex.Value;
            var mapping=core.Bindings.Find("stardew",seedObjectId,MaterialRoles.Plant);
            if(mapping==null||mapping.CarrierDefinitionId!=null)
                return SmapiPlantRemovalDecision.Blocked;

            var resolved=PlantBinding.Resolve(raw,saveId,"stardew",seedObjectId,
                core.Bindings,currentState.Lifecycle.Find);
            if(resolved.Status!=PlantBindingStatus.Resolved||
                resolved.Binding?.Material==null||
                resolved.Binding.Material.State!="core.active"||
                resolved.Binding.Material.Record.Material.Kind!=GeneticMaterialKind.Individual)
                return SmapiPlantRemovalDecision.Blocked;

            string materialId=resolved.Binding.Material.Record.MaterialId!;
            if(resolved.Binding.Material.Record.Material.Identity.SpeciesId!=mapping.SpeciesId)
                return SmapiPlantRemovalDecision.Blocked;

            var scan=SmapiJointInventoryScanner.Scan(Game1.player,saveId,0,
                core.Bindings,currentState.Lifecycle.Find,out var observations,null,
                currentState.Lifecycle.FindCarrier,core.InheritanceDefinitions);
            if(scan.Snapshot==null||scan.Issues.Count!=0)
                return SmapiPlantRemovalDecision.Blocked;

            var address=pot
                ?HostPlantSlotAddress.CreatePot(location.NameOrUniqueName,(int)tile.X,(int)tile.Y)
                :HostPlantSlotAddress.Create(location.NameOrUniqueName,(int)tile.X,(int)tile.Y);
            var source=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==address);
            if(source==null||source.MaterialId!=materialId||source.Quantity!=1)
                return SmapiPlantRemovalDecision.Blocked;

            long tick=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);
            var time=new GeneticTime("stardew:"+saveId,tick);
            string eventId=HostStableIdentity.Derive(secret,"plant-removal-event",
                saveId,materialId,address.ContainerId,address.SlotId,reason.ToString(),
                tick.ToString(CultureInfo.InvariantCulture));
            var preparation=new PlantRemovalPreparation(session.Store,Restore,core.Bindings);
            var prepared=preparation.Prepare(eventId,core.EffectiveRuleFingerprint!,
                currentSnapshot.Revision,scan.Snapshot,address,"stardew",seedObjectId,
                reason,time);
            if(prepared==null)return SmapiPlantRemovalDecision.Blocked;

            var guard=PhysicalInventoryGuard.ForPlan(scan.Snapshot,prepared.Inventory,observations);
            if(guard==null)return SmapiPlantRemovalDecision.Blocked;
            var proof=new SmapiPlantRemovalProof(Game1.player,location,tile,dirt,crop,
                saveId,materialId,mapping.SpeciesId,seedObjectId,raw,eventId,reason,showAnimation,background);

            var status=transactions.Execute(Game1.player,prepared.Core,scan.Snapshot,
                prepared.Inventory,guard,_=>null,_=>true,
                context=>HostPlantRemovalInventoryAdapterFactory.Create(context,proof));
            return status==JointCommitStatus.Committed
                ?SmapiPlantRemovalDecision.Removed
                :SmapiPlantRemovalDecision.Blocked;
        }
        catch(Exception ex)
        {
            session.BlockTransactions();
            throw new InvalidOperationException(
                "Managed crop removal failed; Host transactions were suspended for recovery.",ex);
        }
    }
}
