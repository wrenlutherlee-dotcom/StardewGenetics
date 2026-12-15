using StardewModdingAPI;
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

    /// <summary>仅在 SaveLoaded 的最终实体历史和库存均得到证明后清理持久化日志。</summary>
    internal static bool TryConfirmCommitted(string saveId,string savedCheckpoint,
        GeneticsCore core,SpeciesBindings bindings,HostJointRecoveryJournal journal,
        GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists)
    {
        if(!Context.IsMainPlayer||core==null||bindings==null||journal==null||
            snapshot==null||addressExists==null||string.IsNullOrWhiteSpace(saveId)||
            string.IsNullOrWhiteSpace(savedCheckpoint))return false;
        return journal.TryConfirmJointCommit(core,savedCheckpoint,snapshot,addressExists,
            history=>Collect(saveId,savedCheckpoint,core,bindings,journal,history,
                allowCommittedFounderEntries:true),
            SmapiHarvestMarkerRecovery.HasNoPhysicalMarkers);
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
        IReadOnlyList<HostTransactionHistoryEvidence> history,bool allowCommittedFounderEntries=false)
    {
        if(!SmapiHarvestMarkerRecovery.ValidateHistoricalPhysicalMarkers(saveId,history))
            return null;
        return HostCropHistoryAnalyzer.CollectBoundaries(history,item=>
        {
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
        },allowCommittedFounderEntries);
    }
}
