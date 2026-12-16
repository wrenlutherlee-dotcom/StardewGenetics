using System.Globalization;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>将主机玩家普通田间 Grab 收获转换为可恢复的遗传联合事务。</summary>
internal sealed class SmapiHarvestTransaction
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointTransactionExecutor transactions;
    private readonly byte[] secret;

    internal SmapiHarvestTransaction(GeneticsCore core,HostSaveSession session,
        HostJointTransactionExecutor transactions,byte[] secret)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.transactions=transactions??throw new ArgumentNullException(nameof(transactions));
        this.secret=secret?.ToArray()??throw new ArgumentNullException(nameof(secret));
        if(this.secret.Length<32)throw new ArgumentException("Host secret is too short.",nameof(secret));
    }

    /// <summary>执行一笔受支持的普通田间收获；返回值保持 Crop.harvest 的原版语义。</summary>
    internal bool TryHarvest(Crop crop,HoeDirt dirt,int xTile,int yTile,
        JunimoHarvester? junimoHarvester,bool isForcedScytheHarvest)
    {
        if(crop==null||dirt==null||!crop.modData.ContainsKey(SmapiMaterialBinding.Key))
            return false;
        if(!Context.IsMainPlayer||Game1.player==null||Game1.currentLocation==null||
            !session.CanBeginTransaction||!core.RulesFrozen||
            string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint)||
            junimoHarvester!=null||
            xTile!=(int)dirt.Tile.X||yTile!=(int)dirt.Tile.Y)
            return false;

        var currentSnapshot=session.Store.Read();
        string saveId=currentSnapshot.SaveId;
        if(string.IsNullOrWhiteSpace(saveId)||
            !core.TryRestoreSave(saveId,currentSnapshot,out var currentState)||currentState==null)
            return false;

        string DeriveOutputId(string parent,long cycle,int count,int index)
            =>count==1
                ?HostStableIdentity.Derive(secret,"harvest-material",saveId,parent,
                    cycle.ToString(CultureInfo.InvariantCulture))
                :HostStableIdentity.Derive(secret,"harvest-material",saveId,parent,
                    cycle.ToString(CultureInfo.InvariantCulture),index.ToString(CultureInfo.InvariantCulture));

        var proof=SmapiHarvestSlotPreparation.Observe(Game1.player,Game1.currentLocation,
            dirt,crop,saveId,core.Bindings,currentState.Lifecycle.Find,
            junimoHarvester,isForcedScytheHarvest,onInsufficientSlots:ShowInventoryFull,
            deriveOutputId:DeriveOutputId);
        if(proof==null||proof.OutputQuantity<1||proof.OutputSlots.Count!=proof.OutputQuantity)return false;
        // 多产量使用独立遗传身份及预留槽；无法证明的中断状态仍由恢复门禁隔离。

        var scan=SmapiJointInventoryScanner.Scan(Game1.player,saveId,0,
            core.Bindings,currentState.Lifecycle.Find,out var observations);
        if(scan.Snapshot==null||scan.Issues.Count!=0)return false;

        var plantSlot=scan.Snapshot.Slots.SingleOrDefault(slot=>
            slot.Address==proof.Evidence.PlantAddress);
        if(plantSlot==null||plantSlot.MaterialId!=proof.Evidence.MaterialId||
            plantSlot.Quantity!=1||
            proof.OutputSlots.Any(output=>scan.Snapshot.Slots.Any(slot=>slot.Address==output.Address)))
            return false;

        long tick=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);
        var time=new GeneticTime("stardew:"+saveId,tick);
        var outputRequests=proof.OutputSlots.Select((slot,index)=>
        {
            string materialId=DeriveOutputId(proof.Evidence.MaterialId,proof.Evidence.MaturityCycle,
                proof.OutputSlots.Count,index);
            return new HarvestOutputRequest(slot.Address,materialId,1,
                proof.MaximumStackSize,slot.Quality);
        }).ToArray();
        var outputIds=outputRequests.Select(output=>output.MaterialId).ToArray();

        CoreSaveState? Restore(CoreSaveSnapshot value)
            =>core.TryRestoreSave(saveId,value,out var restored)?restored:null;
        var preparation=new HarvestPreparation(session.Store,Restore,core.Bindings);
        JointInventoryIntent? intent;
        HarvestFlowerColorPlanning? colors=null;

        // 已存在授粉事务时，缺失或损坏的受精回执不得降级为普通收获。
        var pollinationId=PollinationCycleIdentity.Create(proof.Evidence.MaterialId,
            proof.Evidence.MaturityCycle);
        bool hasPollination=session.Store.Find(pollinationId)!=null||
            session.Store.Find(pollinationId+":fertilize")!=null;
        bool hasReceipt=PollinationOffspringReceipt.TryRead(session.Store,
            proof.Evidence.MaterialId,proof.Evidence.MaturityCycle,out var offspring);
        if(hasPollination&&!hasReceipt&&!PollinationOffspringReceipt.IsTerminalWithoutTransfer(
            session.Store,proof.Evidence.MaterialId,proof.Evidence.MaturityCycle))return false;
        if(hasReceipt&&offspring?.Status==StardewGenetics.Core.Reproduction.ReproductionStatus.Formed)
        {
            if(offspring.Offspring==null||
                offspring.Offspring.Material.Identity.SpeciesId!=proof.Evidence.SpeciesId)
                return false;
            var seedSlot=SmapiHarvestSlotPreparation.ReserveOffspringSlot(proof);
            if(seedSlot==null)
            {
                if(!proof.Evidence.UsesNonIndexedOutput)ShowInventoryFull();
                return false;
            }
            proof=proof with {OffspringSlot=seedSlot};
        }

        // 在准备任何 Core 候选之前确定主产物、授粉子代和普通副产物的全部容量。
        if(proof.OrdinarySideProductId is { } sideProductId)
        {
            int reserved=proof.AllOutputSlots.Count(slot=>!slot.IsGround);
            if(proof.Player.Items.Count(item=>item==null)<=reserved)
            {
                ShowInventoryFull();
                return false;
            }
            var ordinary=ItemRegistry.Create(sideProductId,1,0);
            var mixedProof=SmapiHarvestSlotPreparation.ReserveOrdinaryOutputs(proof,core.Bindings,
                new[]{ordinary});
            if(mixedProof==null)return false;
            proof=mixedProof;
        }
        if(!SmapiHarvestSlotPreparation.Revalidate(proof,saveId,
            core.Bindings,currentState.Lifecycle.Find))return false;

        if(outputRequests.Length>1||proof.OffspringSlot!=null)
        {
            intent=preparation.PrepareMany(core.EffectiveRuleFingerprint!,
                currentSnapshot.Revision,scan.Snapshot,proof.Evidence.PlantAddress,
                "stardew",proof.Evidence.SeedObjectId,
                proof.Evidence.HarvestObjectId,outputRequests,
                proof.Evidence.MaturityCycle,proof.Regrows,time,proof.IsFlower,proof.OffspringSlot?.Address);
            if(intent!=null&&proof.IsFlower)
            {
                colors=new HarvestFlowerColorPlanning(
                    new PhenotypeEffectPlanning(core.Phenotypes,core.Effects),Restore);
                intent=outputIds.Length>1?colors.BindMany(intent,outputIds):colors.Bind(intent,outputIds[0]);
            }
        }
        else if(proof.IsFlower)
        {
            colors=new HarvestFlowerColorPlanning(
                new PhenotypeEffectPlanning(core.Phenotypes,core.Effects),Restore);
            intent=preparation.PrepareFlower(colors,core.EffectiveRuleFingerprint!,
                currentSnapshot.Revision,scan.Snapshot,proof.Evidence.PlantAddress,
                proof.OutputSlots[0].Address,"stardew",
                proof.Evidence.SeedObjectId,proof.Evidence.HarvestObjectId,
                outputRequests[0].MaterialId,proof.Evidence.MaturityCycle,
                outputRequests[0].Quantity,outputRequests[0].MaximumStackSize,
                proof.Regrows,time,proof.OutputQuality);
        }
        else
        {
            intent=preparation.Prepare(core.EffectiveRuleFingerprint!,
                currentSnapshot.Revision,scan.Snapshot,proof.Evidence.PlantAddress,
                proof.OutputSlots[0].Address,"stardew",
                proof.Evidence.SeedObjectId,proof.Evidence.HarvestObjectId,
                outputRequests[0].MaterialId,proof.Evidence.MaturityCycle,
                outputRequests[0].Quantity,outputRequests[0].MaximumStackSize,
                proof.Regrows,time,requiresFlowerColor:false,quality:proof.OutputQuality);
        }

        if(intent==null)return false;
        var physicalGuard=PhysicalInventoryGuard.ForPlan(
            scan.Snapshot,intent.Inventory,observations);
        if(physicalGuard==null)return false;

        JointCommitStatus status=transactions.ExecuteHarvest(Game1.player,
            intent.Core,scan.Snapshot,intent.Inventory,physicalGuard,proof,
            candidate=>colors==null|| (outputIds.Length>1
                ?colors.ValidateMany(candidate,outputIds)
                :colors.Validate(candidate,outputIds[0])));

        if(status==JointCommitStatus.Committed)
        {
            ApplyVanillaHarvestFeedback(proof);
            // Crop.harvest returns true only for non-regrowing crops; HoeDirt then
            // performs its normal destroyCrop call against an already-empty slot.
            return !proof.Regrows;
        }

        if(status==JointCommitStatus.RecoveryRequired)
            session.BlockTransactions();
        return false;
    }

    /// <summary>容量不足时保留 Crop 与全部材料，使用原版背包满提示。</summary>
    private static void ShowInventoryFull()
    {
        try{Game1.showRedMessage(Game1.content.LoadString("Strings\\StringsFromCSFiles:Crop.cs.588"));}
        catch{/* 提示失败不得改变收获事务。 */}
    }

    /// <summary>恢复原版 Grab 收获的动画、音效与耕种经验；表现失败不回滚已提交事务。</summary>
    private static void ApplyVanillaHarvestFeedback(SmapiHarvestSlotProof proof)
    {
        try
        {
            var player=proof.Player;
            Item sample=ItemRegistry.Create(proof.Evidence.HarvestObjectId,1,proof.OutputQuality);
            int price=sample is StardewValley.Object obj?obj.Price:0;
            float experience=(float)(16.0*Math.Log(0.018*(double)price+1.0));

            if(!proof.Evidence.IsScytheRoute)
            {
                player.animateOnce(279+player.FacingDirection);
                player.canMove=false;
                player.currentLocation.playSound("harvest");
                DelayedAction.playSoundAfterDelay("coin",260);
            }
            player.gainExperience(0,(int)Math.Round(experience));
        }
        catch
        {
            // 视觉/经验反馈不是遗传事务的一部分，不能改变已提交的收获结果。
        }
    }
}
