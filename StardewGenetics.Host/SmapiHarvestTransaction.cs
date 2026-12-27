using System.Globalization;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Characters;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Diagnostics;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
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
    private readonly HostHarvestTraitPlanner? traitPlanner;
    private readonly CalculationRandom bonusRandom;
    private readonly HostBreedingBindingIndex? breedingMappings;
    private readonly IReadOnlyDictionary<string,string> supplementSpecies;
    private readonly HostCropFingerprintCache harvestCropFingerprints=new();

    internal SmapiHarvestTransaction(GeneticsCore core,HostSaveSession session,
        HostJointTransactionExecutor transactions,byte[] secret,
        IReadOnlySet<string>? yieldBonusEffectIds=null,IReadOnlySet<string>? regrowthSpeedEffectIds=null,
        IReadOnlySet<string>? continuousHarvestEffectIds=null,Action<string>? diagnostic=null)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.transactions=transactions??throw new ArgumentNullException(nameof(transactions));
        this.secret=secret?.ToArray()??throw new ArgumentNullException(nameof(secret));
        if(this.secret.Length<32)throw new ArgumentException("Host secret is too short.",nameof(secret));
        bonusRandom=new CalculationRandom(this.secret);
        bool hasYield=yieldBonusEffectIds!=null&&yieldBonusEffectIds.Count>0;
        bool hasRegrowth=regrowthSpeedEffectIds!=null&&regrowthSpeedEffectIds.Count>0;
        bool hasContinuous=continuousHarvestEffectIds!=null&&continuousHarvestEffectIds.Count>0;
        if(hasYield||hasRegrowth||hasContinuous)
            traitPlanner=new HostHarvestTraitPlanner(core.Phenotypes,yieldBonusEffectIds,
                regrowthSpeedEffectIds,bonusRandom,continuousHarvestEffectIds,diagnostic);
        supplementSpecies=new Dictionary<string,string>(StringComparer.Ordinal);
        try
        {
            var catalog=core.Query.GetCatalog().Bindings;
            var cultivatedSpecies=catalog.Where(binding=>binding.AdapterId=="stardew"&&
                binding.Role==MaterialRoles.Plant&&binding.CarrierDefinitionId==null&&!string.IsNullOrWhiteSpace(binding.SpeciesId))
                .Select(binding=>binding.SpeciesId!).ToHashSet(StringComparer.Ordinal);
            supplementSpecies=catalog.Where(binding=>binding.AdapterId=="stardew"&&binding.Role==MaterialRoles.Harvest&&
                binding.CarrierDefinitionId==null&&cultivatedSpecies.Contains(binding.SpeciesId)&&
                HostFounderCandidateSelection.IsEligibleAsexualHarvest(true,
                    core.Bindings.Find("stardew",binding.ObjectId,MaterialRoles.Item),binding,binding.SpeciesId,true))
                .ToDictionary(binding=>binding.ObjectId,binding=>binding.SpeciesId!,StringComparer.Ordinal);
            breedingMappings=new HostBreedingBindingIndex(core.Bindings,
                catalog,core.ReproductionRules.Export());
        }
        catch(Exception)
        {
            breedingMappings=null;
        }
    }

    private string ResolveOffspringObjectId(SmapiHarvestSlotProof proof)
    {
        string fallback="(O)"+proof.Evidence.SeedObjectId;
        if(core.Bindings.Find("stardew",fallback,HostBreeding.SeedlingRole)==null)
            return fallback;
        return breedingMappings?.CanonicalSeedItemId(proof.Evidence.SpeciesId)??fallback;
    }

    /// <summary>执行一笔受支持的普通田间收获；返回值保持 Crop.harvest 的原版语义。</summary>
    internal bool TryHarvest(Crop crop,HoeDirt dirt,int xTile,int yTile,
        JunimoHarvester? junimoHarvester,bool isForcedScytheHarvest)
    {
        long started=PerformanceDiagnostics.Start();
        try{return TryHarvestCore(crop,dirt,xTile,yTile,junimoHarvester,isForcedScytheHarvest);}
        finally{PerformanceDiagnostics.Stop("host.harvest.total.ms",started);}
    }

    /// <summary>新的一天清空跨收获复用的作物指纹，避免持有已移除作物的长期引用。</summary>
    internal void ClearCropFingerprints()=>harvestCropFingerprints.Clear();

    private bool TryHarvestCore(Crop crop,HoeDirt dirt,int xTile,int yTile,
        JunimoHarvester? junimoHarvester,bool isForcedScytheHarvest)
    {
        if(crop==null||dirt==null||!crop.modData.ContainsKey(SmapiMaterialBinding.Key))
            return false;
        if(!Context.IsMainPlayer||Game1.player==null||
            !session.CanBeginTransaction||!core.RulesFrozen||
            string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint)||
            xTile!=(int)dirt.Tile.X||yTile!=(int)dirt.Tile.Y)
            return false;
        var location=dirt.Location??HostPlantSite.FindLocation(dirt);
        if(location==null||(junimoHarvester==null&&
            (Game1.currentLocation==null||!ReferenceEquals(location,Game1.currentLocation))))
            return false;

        var currentSnapshot=session.Store.Read();
        string saveId=currentSnapshot.SaveId;
        if(string.IsNullOrWhiteSpace(saveId)||saveId!=session.SaveId)
            return false;
        var restore=session.Restore;
        long restoreStarted=PerformanceDiagnostics.Start();
        var currentState=TransactionStateCache.ReadOnlyState(currentSnapshot,restore);
        PerformanceDiagnostics.Stop("host.harvest.restore.ms",restoreStarted);
        if(currentState==null)
            return false;

        string DeriveOutputId(string parent,long cycle,int count,int index)
            =>HostHarvestPlanPreparation.DeriveOutputId(secret,saveId,parent,cycle,count,index);

        var cropFingerprints=harvestCropFingerprints;
        long observeStarted=PerformanceDiagnostics.Start();
        var proof=SmapiHarvestSlotPreparation.Observe(Game1.player,location,
            dirt,crop,saveId,core.Bindings,currentState.Lifecycle.Find,
            junimoHarvester,isForcedScytheHarvest,null,null,ShowInventoryFull,
            DeriveOutputId,null,out var observedSnapshot,out var observations,
            traitPlanner:traitPlanner,merge:core.Merge,core:core,
            cropFingerprints:cropFingerprints);
        PerformanceDiagnostics.Stop("host.harvest.observe.ms",observeStarted);
        if(proof==null||proof.OutputQuantity<1||proof.OutputSlots.Count!=proof.OutputQuantity||
            observedSnapshot==null)return false;
        proof=AssignMergeIdentities(proof,saveId);
        if(proof==null)return false;
        // 多产量使用独立遗传身份及预留槽；无法证明的中断状态仍由恢复门禁隔离。

        var plantSlot=observedSnapshot.Slots.SingleOrDefault(slot=>
            slot.Address==proof.Evidence.PlantAddress);
        if(plantSlot==null||plantSlot.MaterialId!=proof.Evidence.MaterialId||
            plantSlot.Quantity!=1)return false;
        foreach(var output in proof.OutputSlots)
        {
            var existing=observedSnapshot.Slots.SingleOrDefault(slot=>slot.Address==output.Address);
            if(output.Merge)
            {
                if(existing==null||existing.MaterialId!=output.PreviousMaterialId||
                    existing.Quantity!=output.PreviousQuantity)return false;
            }
            else if(existing!=null)return false;
        }

        long tick=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);
        var time=new GeneticTime("stardew:"+saveId,tick);
        var outputRequests=proof.OutputSlots.Select((slot,index)=>
        {
            string materialId=DeriveOutputId(proof.Evidence.MaterialId,proof.Evidence.MaturityCycle,
                proof.OutputSlots.Count,index);
            return new HarvestOutputRequest(slot.Address,materialId,1,
                proof.MaximumStackSize,slot.Quality)
            {
                IntoExistingStack=slot.Merge,
                PreviousMaterialId=slot.PreviousMaterialId,
                PreviousQuantity=slot.PreviousQuantity,
                MergedMaterialId=slot.MergedMaterialId,
                MixedFamilyId=slot.MixedFamilyId
            };
        }).ToArray();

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
            if(seedSlot==null)return false;
            proof=proof with {OffspringSlot=seedSlot,OffspringObjectId=ResolveOffspringObjectId(proof)};
        }

        // 在准备任何 Core 候选之前确定主产物、授粉子代和普通副产物的全部容量。
        if(proof.OrdinarySideProductId is { } sideProductId)
        {
            var ordinary=ItemRegistry.Create(sideProductId,1,0);
            var mixedProof=SmapiHarvestSlotPreparation.ReserveOrdinaryOutputs(proof,core.Bindings,
                new[]{ordinary});
            if(mixedProof==null)return false;
            proof=mixedProof;
        }
        if(!SmapiHarvestSlotPreparation.Revalidate(proof,saveId,
            core.Bindings,currentState.Lifecycle.Find))return false;

        long prepareStarted=PerformanceDiagnostics.Start();
        var prepared=HostHarvestPlanPreparation.Prepare(core,session.Store,restore,
            core.EffectiveRuleFingerprint!,currentSnapshot.Revision,observedSnapshot,
            proof.Evidence.PlantAddress,HostHarvestPlanPreparation.BindingAdapterId,proof.Evidence.SeedObjectId,
            proof.Evidence.HarvestObjectId,outputRequests,proof.Evidence.MaturityCycle,
            proof.Regrows,time,proof.IsFlower,proof.OffspringSlot?.Address,
            proof.OffspringSlot==null?null:proof.OffspringObjectId??"(O)"+proof.Evidence.SeedObjectId);
        PerformanceDiagnostics.Stop("host.harvest.prepare.ms",prepareStarted);
        if(prepared==null)return false;
        var intent=prepared.Intent;
        var physicalGuard=PhysicalInventoryGuard.ForPlan(
            observedSnapshot,intent.Inventory,observations);
        if(physicalGuard==null)return false;

        long executeStarted=PerformanceDiagnostics.Start();
        JointCommitStatus status=transactions.ExecuteHarvest(Game1.player,
            intent.Core,observedSnapshot,intent.Inventory,physicalGuard,proof,
            prepared.ValidateEffects);
        PerformanceDiagnostics.Stop("host.harvest.execute.ms",executeStarted);

        if(status==JointCommitStatus.Committed)
        {
            // Only the committed authoritative harvest can authorize supplemental outputs.
            if(proof.Junimo==null)
                SmapiHarvestSupplementHook.MarkCommitted(crop,saveId,proof.Evidence.MaterialId,
                    proof.Evidence.MaturityCycle,proof.Evidence.SpeciesId,proof.Evidence.HarvestObjectId,
                    currentState.Lifecycle.Find(proof.Evidence.MaterialId),supplementSpecies);
            if(proof.Junimo==null)ApplyVanillaHarvestFeedback(proof);
            // Crop.harvest returns true only for non-regrowing crops; HoeDirt then
            // performs its normal destroyCrop call against an already-empty slot.
            return !proof.Regrows;
        }

        if(status==JointCommitStatus.RecoveryRequired)
            session.BlockTransactions();
        return false;
    }

    /// <summary>为进入已有兼容堆叠的收获输出派生稳定的合并材料与混合家系身份。</summary>
    private SmapiHarvestSlotProof? AssignMergeIdentities(SmapiHarvestSlotProof proof,string saveId)
    {
        if(proof.OutputSlots.All(slot=>!slot.Merge))return proof;
        var slots=proof.OutputSlots.ToArray();
        for(int index=0;index<slots.Length;index++)
        {
            var slot=slots[index];
            if(!slot.Merge)continue;
            if(string.IsNullOrWhiteSpace(slot.PreviousMaterialId)||slot.PreviousQuantity<=0)
                return null;
            string cycle=proof.Evidence.MaturityCycle.ToString(CultureInfo.InvariantCulture);
            string indexValue=index.ToString(CultureInfo.InvariantCulture);
            string slotValue=slot.Slot.ToString(CultureInfo.InvariantCulture);
            string quantityValue=slot.PreviousQuantity.ToString(CultureInfo.InvariantCulture);
            string countValue=proof.OutputQuantity.ToString(CultureInfo.InvariantCulture);
            string? merged=HostStableIdentity.Derive(secret,"harvest-merge-material",saveId,
                proof.Evidence.MaterialId,cycle,indexValue,slot.PreviousMaterialId,quantityValue,slotValue,countValue);
            string? mixed=HostStableIdentity.Derive(secret,"harvest-merge-family",saveId,
                proof.Evidence.MaterialId,cycle,indexValue,slot.PreviousMaterialId,quantityValue,slotValue,countValue);
            if(string.IsNullOrWhiteSpace(merged)||string.IsNullOrWhiteSpace(mixed)||
                merged==slot.PreviousMaterialId||merged==mixed)return null;
            slots[index]=slot with {MergedMaterialId=merged,MixedFamilyId=mixed};
        }
        return proof with {OutputSlots=Array.AsReadOnly(slots)};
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
