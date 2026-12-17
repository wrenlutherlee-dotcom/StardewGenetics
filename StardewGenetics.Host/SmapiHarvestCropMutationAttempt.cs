using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>
/// 一次普通收获的 Crop 实体变更尝试。
/// 再生作物先持久化恢复凭证，再写入原版再生字段；非再生作物只移除精确 Crop。
/// </summary>
internal sealed class SmapiHarvestCropMutationAttempt
{
    private readonly SmapiHarvestSlotProof proof;
    private readonly string saveId;
    private readonly SpeciesBindings bindings;
    private readonly Func<string,TrackedMaterial?> find;
    private readonly string transactionId;
    private readonly HostJointRecoveryJournal journal;
    private readonly int originalPaddyWater;
    private HarvestCropStateSnapshot? before;
    private string? markerRaw;
    private string? removalMarkerRaw;
    private bool applied;
    private HarvestCropMutationMarker? preparedOrdinaryMarker;

    internal SmapiHarvestCropMutationAttempt(SmapiHarvestSlotProof proof,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,string transactionId,
        HostJointRecoveryJournal journal)
    {
        this.proof=proof??throw new ArgumentNullException(nameof(proof));
        this.saveId=saveId??throw new ArgumentNullException(nameof(saveId));
        this.bindings=bindings??throw new ArgumentNullException(nameof(bindings));
        this.find=find??throw new ArgumentNullException(nameof(find));
        this.transactionId=transactionId??throw new ArgumentNullException(nameof(transactionId));
        this.journal=journal??throw new ArgumentNullException(nameof(journal));
        originalPaddyWater=proof.Dirt.nearWaterForPaddy.Value;
    }

    /// <summary>混合收获写入任何产物前捕获 Crop 前态，与普通输出证据一起持久化。</summary>
    internal HostHarvestMutationEvidence? PrepareOrdinaryEvidence()
    {
        if(applied||preparedOrdinaryMarker!=null||
            !SmapiHarvestSlotPreparation.RevalidateCrop(proof,saveId,bindings,find)||
            proof.Dirt.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey))return null;
        var snapshot=HarvestCropMutationMarkerCodec.Capture(
            proof.Crop.fullyGrown.Value,proof.Crop.dayOfCurrentPhase.Value,
            proof.Crop.currentPhase.Value,proof.Crop.modData.Pairs);
        preparedOrdinaryMarker=new HarvestCropMutationMarker(1,saveId,transactionId,
            proof.Evidence.MaterialId,proof.Evidence.MaturityCycle,snapshot,
            proof.Regrows||snapshot.FullyGrown,
            proof.Regrows?proof.RegrowDays:snapshot.DayOfCurrentPhase,snapshot.CurrentPhase,"prepared");
        return new(transactionId,HarvestCropMutationMarkerCodec.Encode(preparedOrdinaryMarker),
            proof.Location.NameOrUniqueName,(int)proof.Tile.X,(int)proof.Tile.Y,proof.Regrows);
    }

    /// <summary>产物槽写入后重验原 Crop，再应用生命周期变更；失败时只补偿本次可证明的写入。</summary>
    internal PlayerSlotWriteStatus TryApply()
    {
        if(applied||string.IsNullOrWhiteSpace(transactionId)||
            !SmapiHarvestSlotPreparation.RevalidateCrop(proof,saveId,bindings,find))
            return PlayerSlotWriteStatus.Rejected;

        try
        {
            before=HarvestCropMutationMarkerCodec.Capture(
                proof.Crop.fullyGrown.Value,
                proof.Crop.dayOfCurrentPhase.Value,
                proof.Crop.currentPhase.Value,
                proof.Crop.modData.Pairs);
            if(proof.Crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||
                (preparedOrdinaryMarker!=null&&
                 !HarvestCropMutationMarkerCodec.MatchesBefore(preparedOrdinaryMarker,before)))
                return PlayerSlotWriteStatus.Rejected;

            if(!proof.Regrows)
            {
                if(proof.Dirt.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey))
                    return PlayerSlotWriteStatus.Rejected;
                var removalMarker=preparedOrdinaryMarker??new HarvestCropMutationMarker(
                    1,saveId,transactionId,proof.Evidence.MaterialId,
                    proof.Evidence.MaturityCycle,before,before.FullyGrown,
                    before.DayOfCurrentPhase,before.CurrentPhase,"prepared");
                removalMarkerRaw=HarvestCropMutationMarkerCodec.Encode(removalMarker);
                if(preparedOrdinaryMarker==null&&!journal.RecordHarvestMutationEvidence(transactionId,removalMarkerRaw,
                    proof.Location.NameOrUniqueName,(int)proof.Tile.X,(int)proof.Tile.Y,
                    regrows:false))
                    return PlayerSlotWriteStatus.Rejected;
                // 恢复凭证先写入独立事务日志，再写入 HoeDirt，避免清理实体标记后失去前态证明。
                proof.Dirt.modData[HarvestCropMutationMarkerCodec.RemovalKey]=removalMarkerRaw;
                if(!TryReadOwnRemovalMarker(out _))
                    throw new InvalidOperationException("Prepared Crop removal marker verification failed.");

                var destroy=AccessTools.Method(typeof(HoeDirt),"destroyCrop",new[]{typeof(bool)});
                if(destroy==null)return TryRollback()
                    ?PlayerSlotWriteStatus.Rejected:PlayerSlotWriteStatus.RecoveryRequired;
                using var authorization=SmapiPlantRemovalHook.Authorize(proof.Dirt,proof.Crop);
                destroy.Invoke(proof.Dirt,new object[]{false});
                if(proof.Dirt.crop!=null)
                    throw new InvalidOperationException("Vanilla harvest removal did not clear the exact Crop.");

                removalMarkerRaw=HarvestCropMutationMarkerCodec.MarkApplied(removalMarker);
                proof.Dirt.modData[HarvestCropMutationMarkerCodec.RemovalKey]=removalMarkerRaw;
                if(!TryReadOwnRemovalMarker(out var appliedRemoval)||appliedRemoval==null||
                    appliedRemoval.Phase!="applied"||proof.Dirt.crop!=null)
                    throw new InvalidOperationException("Applied Crop removal marker verification failed.");
                applied=true;
                return PlayerSlotWriteStatus.Applied;
            }

            var marker=preparedOrdinaryMarker??new HarvestCropMutationMarker(
                1,saveId,transactionId,proof.Evidence.MaterialId,
                proof.Evidence.MaturityCycle,before,true,proof.RegrowDays,
                before.CurrentPhase,"prepared");
            markerRaw=HarvestCropMutationMarkerCodec.Encode(marker);
            if(preparedOrdinaryMarker==null&&!journal.RecordHarvestMutationEvidence(transactionId,markerRaw,
                proof.Location.NameOrUniqueName,(int)proof.Tile.X,(int)proof.Tile.Y,
                regrows:true))
                return PlayerSlotWriteStatus.Rejected;

            // 独立事务日志与实体标记均先于再生字段写入，才能识别字段只写了一半的状态。
            proof.Crop.modData[HarvestCropMutationMarkerCodec.Key]=markerRaw;
            if(!TryReadOwnMarker(out _))
                throw new InvalidOperationException("Prepared harvest marker verification failed.");

            proof.Crop.fullyGrown.Value=true;
            proof.Crop.dayOfCurrentPhase.Value=proof.RegrowDays;
            if(!ReferenceEquals(proof.Dirt.crop,proof.Crop)||
                !proof.Crop.fullyGrown.Value||
                proof.Crop.dayOfCurrentPhase.Value!=proof.RegrowDays||
                proof.Crop.currentPhase.Value!=before.CurrentPhase)
                throw new InvalidOperationException("Crop regrowth state verification failed.");

            string appliedRaw=HarvestCropMutationMarkerCodec.MarkApplied(marker);
            proof.Crop.modData[HarvestCropMutationMarkerCodec.Key]=appliedRaw;
            markerRaw=appliedRaw;
            if(!TryReadOwnMarker(out var appliedMarker)||appliedMarker==null||
                !HarvestCropMutationMarkerCodec.MatchesTarget(appliedMarker,
                    proof.Crop.fullyGrown.Value,proof.Crop.dayOfCurrentPhase.Value,
                    proof.Crop.currentPhase.Value))
                throw new InvalidOperationException("Applied harvest marker verification failed.");

            applied=true;
            return PlayerSlotWriteStatus.Applied;
        }
        catch
        {
            if(before==null)return PlayerSlotWriteStatus.Rejected;
            return TryRollback()
                ?PlayerSlotWriteStatus.Rejected
                :PlayerSlotWriteStatus.RecoveryRequired;
        }
    }

    /// <summary>核心事务提交后清除本次再生标记；未提交前不得调用。</summary>
    internal bool TryComplete()
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(Game1.player,proof.Player)||
            !HostPlantSite.IsLoaded(proof.Location)||
            !(proof.IsJunimoRoute||ReferenceEquals(Game1.currentLocation,proof.Location))||
            !HostPlantSite.Matches(proof.Location,proof.Tile,proof.Dirt,proof.IsPot))return false;

        if(!proof.Regrows)
        {
            if(proof.Dirt.crop!=null||!TryReadOwnRemovalMarker(out var removal)||removal==null||
                removal.Phase!="applied")return false;
            try
            {
                proof.Dirt.modData.Remove(HarvestCropMutationMarkerCodec.RemovalKey);
                return !proof.Dirt.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey);
            }
            catch{return false;}
        }

        if(!ReferenceEquals(proof.Dirt.crop,proof.Crop)||
            !TryReadOwnMarker(out var marker)||marker==null||
            marker.Phase!="applied"||
            !HarvestCropMutationMarkerCodec.MatchesTarget(marker,
                proof.Crop.fullyGrown.Value,proof.Crop.dayOfCurrentPhase.Value,
                proof.Crop.currentPhase.Value))return false;
        try
        {
            proof.Crop.modData.Remove(HarvestCropMutationMarkerCodec.Key);
            return !proof.Crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key);
        }
        catch{return false;}
    }

    /// <summary>恢复同一 Crop 的原始再生字段、ModData 和稻田水缓存。</summary>
    internal bool TryRollback()
    {
        // Apply 在首次实体写入前即可能拒绝；没有捕获前态也没有写入标记时，
        // 不需要伪造 Crop 恢复动作。联合库存适配器仍会验证完整前态。
        if(before==null)return !applied&&markerRaw==null&&removalMarkerRaw==null;
        if(!Context.IsMainPlayer||!ReferenceEquals(Game1.player,proof.Player)||
            !HostPlantSite.IsLoaded(proof.Location)||
            !(proof.IsJunimoRoute||ReferenceEquals(Game1.currentLocation,proof.Location))||
            !HostPlantSite.Matches(proof.Location,proof.Tile,proof.Dirt,proof.IsPot)||
            (proof.Dirt.crop!=null&&!ReferenceEquals(proof.Dirt.crop,proof.Crop))||
            !HarvestCropMutationMarkerCodec.IsValid(before))
            return false;

        try
        {
            if(proof.Regrows)
            {
                if(markerRaw==null||!proof.Crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key))
                {
                    if(!MatchesOriginalModData()||
                        proof.Crop.fullyGrown.Value!=before.FullyGrown||
                        proof.Crop.dayOfCurrentPhase.Value!=before.DayOfCurrentPhase||
                        proof.Crop.currentPhase.Value!=before.CurrentPhase)return false;
                }
                else
                {
                    if(!TryReadOwnMarker(out var marker)||marker==null||
                        !HarvestCropMutationMarkerCodec.MatchesBefore(marker,before))return false;

                    // 每个字段只能处于本次写入前态或目标态；第三方改动一律不覆盖。
                    bool fullyGrown=proof.Crop.fullyGrown.Value;
                    int day=proof.Crop.dayOfCurrentPhase.Value;
                    int phase=proof.Crop.currentPhase.Value;
                    if((fullyGrown!=before.FullyGrown&&fullyGrown!=marker.TargetFullyGrown)||
                        (day!=before.DayOfCurrentPhase&&day!=marker.TargetDayOfCurrentPhase)||
                        (phase!=before.CurrentPhase&&phase!=marker.TargetCurrentPhase)||
                        !MatchesOriginalModDataPlusMarker(proof.Crop.modData[HarvestCropMutationMarkerCodec.Key]))
                        return false;

                    proof.Crop.fullyGrown.Value=before.FullyGrown;
                    proof.Crop.dayOfCurrentPhase.Value=before.DayOfCurrentPhase;
                    proof.Crop.currentPhase.Value=before.CurrentPhase;
                    proof.Crop.modData.Remove(HarvestCropMutationMarkerCodec.Key);
                }
            }
            else
            {
                if(!MatchesOriginalModData())return false;
                bool hasRemovalMarker=proof.Dirt.modData.ContainsKey(
                    HarvestCropMutationMarkerCodec.RemovalKey);
                if(hasRemovalMarker)
                {
                    if(!TryReadOwnRemovalMarker(out var removal)||removal==null||
                        !HarvestCropMutationMarkerCodec.MatchesBefore(removal,before))
                        return false;
                }
                else if(removalMarkerRaw==null&&proof.Dirt.crop==null)
                    return false;

                if(proof.Dirt.crop==null)proof.Dirt.crop=proof.Crop;
                proof.Dirt.nearWaterForPaddy.Value=originalPaddyWater;
                proof.Dirt.updateNeighbors();
                if(hasRemovalMarker)
                    proof.Dirt.modData.Remove(HarvestCropMutationMarkerCodec.RemovalKey);
            }

            var restored=HarvestCropMutationMarkerCodec.Capture(
                proof.Crop.fullyGrown.Value,
                proof.Crop.dayOfCurrentPhase.Value,
                proof.Crop.currentPhase.Value,
                proof.Crop.modData.Pairs);
            bool valid=ReferenceEquals(proof.Dirt.crop,proof.Crop)&&
                HarvestCropMutationMarkerCodec.MatchesBefore(
                    new HarvestCropMutationMarker(1,saveId,transactionId,
                        proof.Evidence.MaterialId,proof.Evidence.MaturityCycle,before,
                        before.FullyGrown,before.DayOfCurrentPhase,before.CurrentPhase,"prepared"),
                    restored);
            if(!proof.Regrows)
                valid=valid&&proof.Dirt.nearWaterForPaddy.Value==originalPaddyWater;
            if(valid)applied=false;
            return valid;
        }
        catch{return false;}
    }

    private bool TryReadOwnRemovalMarker(out HarvestCropMutationMarker? marker)
    {
        marker=null;
        if(removalMarkerRaw==null||
            !proof.Dirt.modData.TryGetValue(HarvestCropMutationMarkerCodec.RemovalKey,out var raw)||
            raw!=removalMarkerRaw)return false;
        return HarvestCropMutationMarkerCodec.TryDecode(raw,saveId,transactionId,
            proof.Evidence.MaterialId,proof.Evidence.MaturityCycle,out marker);
    }

    private bool TryReadOwnMarker(out HarvestCropMutationMarker? marker)
    {
        marker=null;
        if(!proof.Crop.modData.TryGetValue(HarvestCropMutationMarkerCodec.Key,out var raw)||
            raw!=markerRaw)return false;
        return HarvestCropMutationMarkerCodec.TryDecode(raw,saveId,transactionId,
            proof.Evidence.MaterialId,proof.Evidence.MaturityCycle,out marker);
    }

    private bool MatchesOriginalModDataPlusMarker(string expectedMarker)
    {
        if(before==null)return false;
        var actual=SmapiCropMaterialBinding.ReadModData(proof.Crop);
        if(actual.Count!=before.ModData.Count+1||
            !actual.TryGetValue(HarvestCropMutationMarkerCodec.Key,out var raw)||
            raw!=expectedMarker)return false;
        return before.ModData.All(entry=>
            actual.TryGetValue(entry.Key,out var value)&&value==entry.Value);
    }

    private bool MatchesOriginalModData()
    {
        if(before==null)return false;
        var actual=SmapiCropMaterialBinding.ReadModData(proof.Crop);
        return actual.Count==before.ModData.Count&&
            before.ModData.All(entry=>
                actual.TryGetValue(entry.Key,out var value)&&value==entry.Value);
    }
}
