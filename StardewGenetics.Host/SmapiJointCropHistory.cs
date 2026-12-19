using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>只读采集真实地块历史观察；不执行恢复。</summary>
internal static class SmapiJointCropHistory
{
    /// <summary>统一游戏实体与联合库存的只读恢复诊断入口。</summary>
    internal static HostJointHistoryAnalysis Analyze(string saveId,string savedCheckpoint,
        GeneticsCore core,SpeciesBindings bindings,HostJointRecoveryJournal journal,
        GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists)
    {
        if(!Context.IsMainPlayer||core==null||bindings==null||journal==null||
            string.IsNullOrWhiteSpace(saveId))
            return new(HostJointHistoryKind.Unknown,Array.Empty<int>());
        return journal.AnalyzeJointHistory(core,savedCheckpoint,snapshot,addressExists,
            history=>Collect(saveId,savedCheckpoint,core,bindings,journal,history),
            history=>SmapiHarvestMarkerRecovery.ValidateHistoricalPhysicalMarkers(saveId,history));
    }

    /// <summary>复用同一最终实体和库存检查；保存前只读预检，持久化确认后方可清理。</summary>
    internal static bool TryConfirmCommitted(string saveId,string savedCheckpoint,
        GeneticsCore core,SpeciesBindings bindings,HostJointRecoveryJournal journal,
        GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists,bool clearJournal=true,
        Func<bool>? verifyOrdinaryOutputs=null,HostGroundSaveOmissions? omissions=null,
        bool loadedOmissions=false)
    {
        if(!Context.IsMainPlayer||core==null||bindings==null||journal==null||
            snapshot==null||addressExists==null||string.IsNullOrWhiteSpace(saveId)||
            string.IsNullOrWhiteSpace(savedCheckpoint))return false;
        return journal.TryConfirmJointCommit(core,savedCheckpoint,snapshot,addressExists,
            history=>Collect(saveId,savedCheckpoint,core,bindings,journal,history,
                allowCommittedFinalEntries:true),
            SmapiHarvestMarkerRecovery.HasNoPhysicalMarkers,
            committedPlayerContainerId:"player:"+Game1.player.UniqueMultiplayerID.ToString(
                System.Globalization.CultureInfo.InvariantCulture),clearJournal:clearJournal,
            verifyOrdinaryOutputs:verifyOrdinaryOutputs,omissions:omissions,loadedOmissions:loadedOmissions,
            verifyWildForageRemoved:(forage,committed)=>{
                if(!HostWildForagePickupEvidenceCodec.TryGetTransactionDay(committed,saveId,
                    forage.MaterialId,out long transactionDay))return false;
                var state=SmapiWildForagePickupHook.InspectOriginalForageState(forage);
                return HostWildForageEntityStateInspector.MatchesCommitted(state,transactionDay,
                    Game1.stats.DaysPlayed);
            },
            verifyQuestRewardClaimed:SmapiSpecialOrderRewardHook.VerifyCommittedClaim,
            verifyMailClaimed:(evidence,committed)=>
                SmapiMailAttachmentHook.VerifyCommittedClaim(evidence,committed,saveId));
    }

    /// <summary>使用真实作物历史与标记证据识别部分补偿候选，不执行实体写入。</summary>
    internal static bool TryIdentifyPartialRollback(string saveId,string savedCheckpoint,
        GeneticsCore core,SpeciesBindings bindings,HostJointRecoveryJournal journal,
        GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists,
        out HostJointRecoveryJournal.PartialRollbackCandidate? candidate)
    {
        candidate=null;
        if(!Context.IsMainPlayer||core==null||bindings==null||journal==null||
            snapshot==null||addressExists==null||string.IsNullOrWhiteSpace(saveId)||
            string.IsNullOrWhiteSpace(savedCheckpoint))return false;
        if(!journal.TryIdentifyPartialRollback(core,savedCheckpoint,snapshot,addressExists,
            history=>Collect(saveId,savedCheckpoint,core,bindings,journal,history),
            history=>SmapiHarvestMarkerRecovery.ValidateHistoricalPhysicalMarkers(saveId,history),
            out var identified)||identified==null||identified.SaveId!=saveId)return false;
        candidate=identified;
        return true;
    }

    internal static IReadOnlyList<HostCropHistoryBoundaryEvidence>? Collect(string saveId,string savedCheckpoint,
        GeneticsCore core,SpeciesBindings bindings,HostJointRecoveryJournal journal)
    {
        if(!Context.IsMainPlayer||core==null||bindings==null||journal==null||
            string.IsNullOrWhiteSpace(saveId))return null;
        return Collect(saveId,savedCheckpoint,core,bindings,journal,journal.ReadHistoryEvidence());
    }

    internal static IReadOnlyList<HostCropHistoryBoundaryEvidence>? Collect(string saveId,string savedCheckpoint,
        GeneticsCore core,SpeciesBindings bindings,HostJointRecoveryJournal journal,
        IReadOnlyList<HostTransactionHistoryEvidence> history,bool allowCommittedFinalEntries=false)
    {
        if(!SmapiHarvestMarkerRecovery.ValidateHistoricalPhysicalMarkers(saveId,history))
            return null;
        CoreSaveState? committed=null;
        TransactionCheckpoint? checkpoint=null;
        if(allowCommittedFinalEntries)
        {
            if(!TransactionCheckpointCodec.TryDecode(savedCheckpoint,out checkpoint)||checkpoint==null||
                !core.TryRestoreSave(saveId,checkpoint.State,out committed)||committed==null)
                return null;
            // 地面终止不占用 Crop 地块；仍须独立核对最终 Core 终态和实际地面物品确已移除。
            foreach(var item in history.Where(HostCropHistoryAnalyzer.IsCommittedGroundRemoval))
            {
                var removal=item.GroundRemoval!;
                if(!removal.MatchesTerminalMaterial(bindings,committed.Lifecycle.Find)||
                    !SmapiGroundInventoryScanner.MatchesAddress(removal.Address,false,Game1.player))
                    return null;
            }
        }
        return HostCropHistoryAnalyzer.CollectBoundaries(history,item=>
        {
            if(allowCommittedFinalEntries&&item.CommittedRemoval is { } removal)
                return committed==null?null:InspectCommittedRemoval(item.Index,removal,bindings,committed);
            if(allowCommittedFinalEntries&&committed!=null&&checkpoint!=null)
            {
                if(item.PlantingMutation is { } planting)
                {
                    bool matches=TryReadCommittedCrop(saveId,planting.CropAddress,planting.PlantObjectId,
                        planting.PlantMaterialId,bindings,committed,checkpoint,out var actual,out _)&&
                        HostCommittedCropGrowth.MatchesPlanting(planting,actual!);
                    return new(item.Index,false,matches);
                }
                if(item.HarvestMutation is {Regrows:true} harvestProof)
                {
                    bool matches=MatchesCommittedRegrowth(saveId,savedCheckpoint,core,bindings,
                        journal,item,harvestProof,committed,checkpoint);
                    return new(item.Index,false,matches);
                }
            }
            if(item.PlantingMutation!=null)
            {
                var state=SmapiPlantingEntityRecovery.InspectHistory(saveId,savedCheckpoint,
                    item.Index,item.TransactionId,core,bindings,journal);
                return new HostCropHistoryObservation(item.Index,
                    state==HostPlantingEntityState.Before,
                    state==HostPlantingEntityState.AfterSnapshotMatches);
            }
            var harvest=SmapiHarvestMarkerRecovery.InspectJointHistory(saveId,savedCheckpoint,
                item.Index,item.TransactionId,core,bindings,journal,history);
            // Ambiguous is not a physical boundary. Treating it as both before and after
            // can make an unrelated candidate appear compensable; quarantine instead.
            if(harvest==HostHarvestEntityState.Ambiguous)return null;
            return new HostCropHistoryObservation(item.Index,
                harvest==HostHarvestEntityState.Before,
                harvest==HostHarvestEntityState.RegrowthAfter||
                harvest==HostHarvestEntityState.RemovedCandidate);
        },allowCommittedFinalEntries);
    }

    // 最终确认只核对当前有效绑定、物种、地块和成熟回执；不用历史快照覆盖正常生长。
    private static bool TryReadCommittedCrop(string saveId,InventoryAddress address,string plantObjectId,
        string materialId,SpeciesBindings bindings,CoreSaveState committed,TransactionCheckpoint checkpoint,
        out HarvestCropStateSnapshot? actual,out long? cycle)
    {
        actual=null;
        cycle=null;
        if(!HostPlantSlotAddress.TryParse(address,out var name,out int x,out int y,out bool pot))return false;
        var location=HostPlantSite.FindUniqueLoaded(name);
        if(location==null||!HostPlantSite.TryGetDirt(location,x,y,pot,out var dirt)||dirt==null||
            dirt.crop is not Crop crop||crop.dead.Value||
            dirt.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey)||
            crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||crop.netSeedIndex.Value!=plantObjectId||
            !crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))return false;
        var resolved=PlantBinding.Resolve(raw,saveId,"stardew",plantObjectId,bindings,committed.Lifecycle.Find);
        if(resolved.Status!=PlantBindingStatus.Resolved||
            resolved.Binding?.Material?.Record.MaterialId!=materialId)return false;
        if(crop.modData.TryGetValue(SmapiMaturityCycleStateCodec.Key,out var cycleRaw))
        {
            if(!SmapiMaturityCycleStateCodec.TryReadCurrent(cycleRaw,saveId,materialId,out long current))
                return false;
            cycle=current;
        }
        if(!HostCommittedCropGrowth.MatchesMaturity(checkpoint,materialId,cycle))return false;
        try
        {
            actual=HarvestCropMutationMarkerCodec.Capture(crop.fullyGrown.Value,
                crop.dayOfCurrentPhase.Value,crop.currentPhase.Value,crop.modData.Pairs);
            return true;
        }
        catch(ArgumentException){return false;}
    }

    private static bool MatchesCommittedRegrowth(string saveId,string savedCheckpoint,GeneticsCore core,
        SpeciesBindings bindings,HostJointRecoveryJournal journal,HostTransactionHistoryEvidence item,
        HostHarvestMutationEvidence proof,CoreSaveState committed,TransactionCheckpoint checkpoint)
    {
        if(!journal.TryOpenHistoricalEntity(core,savedCheckpoint,item.Index,item.TransactionId,
            out var evidence,out var intent,out _)||evidence?.HarvestMutation!=proof||intent==null)return false;
        var evt=intent.Core.Events?.SingleOrDefault(x=>x!=null&&x.Type=="core.harvest");
        if(evt==null||!HarvestCropMutationMarkerCodec.TryDecode(proof.MarkerRaw,saveId,item.TransactionId,
            evt.SubjectId,SmapiHarvestMarkerRecovery.ReadHarvestCycle(intent),out var marker)||marker==null)return false;
        string plantObjectId=SmapiHarvestMarkerRecovery.ReadPlantObjectId(evt.Payload);
        return TryReadCommittedCrop(saveId,HostPlantSlotAddress.Create(proof.LocationName,proof.TileX,proof.TileY),
            plantObjectId,marker.MaterialId,bindings,committed,checkpoint,out var actual,out var cycle)&&
            cycle.HasValue&&HostCommittedCropGrowth.MatchesRegrowth(marker,actual!,cycle.Value);
    }

    // 只确认已加载最终 Core 中真实结束的植株与精确地块；绝不恢复已删除的 Crop。
    private static HostCropHistoryObservation? InspectCommittedRemoval(int index,
        HostPlantRemovalHistoryEvidence proof,SpeciesBindings bindings,CoreSaveState committed)
    {
        if(!Context.IsMainPlayer||
            !HostPlantSlotAddress.TryParse(proof.CropAddress,out var name,out int x,out int y,out bool pot))
            return null;
        if(!proof.MatchesTerminalMaterial(bindings,committed.Lifecycle.Find))return null;
        var location=HostPlantSite.FindUniqueLoaded(name);
        if(location==null||!HostPlantSite.TryGetDirt(location,x,y,pot,out var dirt)||dirt==null||
            dirt.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey))
            return null;
        // 若之后同一地块又有种植事务，由最新实体证明确认最终边界；不反推本次移除前态。
        return new(index,false,dirt.crop==null);
    }
}
