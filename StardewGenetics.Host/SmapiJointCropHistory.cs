using StardewModdingAPI;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>只读采集真实地块历史观察；不执行恢复。</summary>
internal static class SmapiJointCropHistory
{
    internal static IReadOnlyList<IReadOnlyList<int>>? Collect(string saveId,string savedCheckpoint,
        GeneticsCore core,SpeciesBindings bindings,HostJointRecoveryJournal journal)
    {
        if(!Context.IsMainPlayer||core==null||bindings==null||journal==null||
            string.IsNullOrWhiteSpace(saveId))return null;
        var history=journal.ReadHistoryEvidence();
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
            return new HostCropHistoryObservation(item.Index,
                harvest==HostHarvestEntityState.Before||harvest==HostHarvestEntityState.Ambiguous,
                harvest==HostHarvestEntityState.RegrowthAfter||
                harvest==HostHarvestEntityState.RemovedCandidate||
                harvest==HostHarvestEntityState.Ambiguous);
        });
    }
}
