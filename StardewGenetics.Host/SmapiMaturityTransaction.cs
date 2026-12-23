using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>将原版成熟转换提交为幂等 Core 成熟事务，并将周期标记写回 Crop modData。</summary>
internal sealed class SmapiMaturityTransaction
{
    private const string Trigger="stardew.maturity";
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly byte[] secret;
    private readonly CalculationRandom random;
    private readonly Action<TransactionReceipt>? committedReceipt;

    internal SmapiMaturityTransaction(GeneticsCore core,HostSaveSession session,byte[] secret,
        Action<TransactionReceipt>? committedReceipt=null)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.secret=secret?.ToArray()??throw new ArgumentNullException(nameof(secret));
        this.committedReceipt=committedReceipt;
        random=new CalculationRandom(this.secret);
    }

    internal bool TryCommit(HoeDirt dirt,Crop crop)
    {
        if(!Context.IsMainPlayer||!session.CanBeginTransaction||
            !ReferenceEquals(dirt.crop,crop)||!SmapiMaturityHook.IsMature(crop)||
            crop.dead.Value||crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var binding))
            return false;

        var location=HostPlantSite.FindLocation(dirt);
        if(location==null)return false;
        bool pot=HostPlantSite.IsPotDirt(location,dirt.Tile,dirt);
        if(!HostPlantSite.Matches(location,dirt.Tile,dirt,pot))return false;
        var snapshot=session.Store.Read();
        if(!core.TryRestoreSave(snapshot.SaveId,snapshot,out var state)||state==null)
            return false;

        string seedId=crop.netSeedIndex.Value;
        var mapping=core.Bindings.Find("stardew",seedId,MaterialRoles.Plant);
        if(mapping==null||mapping.CarrierDefinitionId!=null)return false;
        var resolved=PlantBinding.Resolve(binding,snapshot.SaveId,"stardew",seedId,
            core.Bindings,state.Lifecycle.Find);
        if(resolved.Status!=PlantBindingStatus.Resolved||
            resolved.Binding?.Material?.State!="core.active"||
            resolved.Binding.Material.Record.Material.Identity.SpeciesId!=mapping.SpeciesId)
            return false;

        string materialId=resolved.Binding.Material.Record.MaterialId!;
        if(!SmapiMaturityCycleStateCodec.TryGetNext(
            crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var raw)?raw:null,
            snapshot.SaveId,materialId,out long cycle))
            return false;

        long previousHarvest=0;
        if(cycle>0)
        {
            if(!MaturityPreparation.TryGetReceiptRevision(session.Store,materialId,cycle-1,out var previousMaturity)||
                previousMaturity>snapshot.Revision)return false;
            if(!HarvestPreparation.TryGetRegrowthReceiptRevision(session.Store,materialId,cycle-1,out previousHarvest))
                return !HarvestPreparation.HasAnyReceipt(session.Store,materialId,cycle-1)&&
                    !MaturityPreparation.HasReceipt(session.Store,materialId,cycle); // 无收获证据才允许保持当前周期。
            if(!crop.fullyGrown.Value||previousHarvest<=previousMaturity||previousHarvest>snapshot.Revision)return false;
        }
        else if(crop.fullyGrown.Value&&!HasAdoptedReceipt(dirt,crop,snapshot.SaveId,materialId,mapping.SpeciesId))return false;

        if(MaturityPreparation.TryGetReceiptRevision(session.Store,materialId,cycle,out var existing))
        {
            if(existing<=previousHarvest||existing>snapshot.Revision||
                HarvestPreparation.HasAnyReceipt(session.Store,materialId,cycle))return false;
            return WriteMarker(crop,snapshot.SaveId,materialId,cycle);
        }

        if(HarvestPreparation.HasAnyReceipt(session.Store,materialId,cycle))return false;

        long tick=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);
        var time=new GeneticTime("stardew:"+snapshot.SaveId,tick);
        var preparation=new MaturityPreparation(session.Store,
            value=>core.TryRestoreSave(snapshot.SaveId,value,out var restored)?restored:null,
            core.Mutations,random);
        var result=preparation.Prepare(materialId,cycle,core.EffectiveRuleFingerprint!,
            snapshot.Revision,Trigger,time,1.0,out var prepared);
        TransactionResult? committedResult=null;
        bool committed=result.Status switch
        {
            TransactionStatus.Prepared when prepared!=null=>
                (committedResult=new CoreTransactions(session.Store,
                    value=>core.TryRestoreSave(snapshot.SaveId,value,out var restored)?restored:null)
                    .Commit(prepared)).Status==TransactionStatus.Committed,
            TransactionStatus.Reused=>true,
            _=>false
        };
        if(!committed)return false;

        bool marked=WriteMarker(crop,snapshot.SaveId,materialId,cycle);
        if(marked&&committedResult?.Status==TransactionStatus.Committed&&
            committedResult.Receipt!=null&&committedReceipt!=null)
        {
            try{committedReceipt(committedResult.Receipt);}catch{}
        }
        return marked;
    }

    internal bool IsAdoptedFirstCycle(HoeDirt dirt,Crop crop)
    {
        if(crop.modData.ContainsKey(SmapiMaturityCycleStateCodec.Key)||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null)return false;
        var species=core.Bindings.Find("stardew",crop.netSeedIndex.Value,MaterialRoles.Plant)?.SpeciesId;
        string saveId=session.Store.Read().SaveId;
        return binding.SaveId==saveId&&species!=null&&HasAdoptedReceipt(dirt,crop,saveId,binding.MaterialId,species);
    }

    private bool HasAdoptedReceipt(HoeDirt dirt,Crop crop,string saveId,string materialId,string speciesId)
    {
        var location=HostPlantSite.FindLocation(dirt);
        return location!=null&&HostJointRecoveryJournal.HasAdoptedPlantReceipt(session.Store,saveId,
            materialId,HostPlantSite.Address(location,dirt.Tile,dirt),speciesId,crop.netSeedIndex.Value);
    }

    private static bool WriteMarker(Crop crop,string saveId,string materialId,long cycle)
    {
        string marker=SmapiMaturityCycleStateCodec.Encode(saveId,materialId,cycle);
        crop.modData[SmapiMaturityCycleStateCodec.Key]=marker;
        if(!SmapiMaturityCycleStateCodec.IsCurrent(
            crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var written)?written:null,
            saveId,materialId,cycle))
            throw new InvalidOperationException("Maturity cycle marker verification failed.");

        return true;
    }

}
