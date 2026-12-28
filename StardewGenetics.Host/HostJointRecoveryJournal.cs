using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Runtime.CompilerServices;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Host;

internal interface IHostRecoveryFileSystem
{
    bool Exists(string path);
    string ReadAllText(string path);
    void WriteTemporaryAndFlush(string path,string contents);
    void ReplaceTemporary(string path);
    void Delete(string path);
    // 可选枚举仅用于在主日志确认删除后回收孤立的只读快照。
    IReadOnlyList<string> EnumerateSnapshotFiles(string journalPath)=>Array.Empty<string>();

    // 测试或其他宿主可使用原子替换的默认实现；生产文件系统提供真正的增量写入。
    byte[] ReadHistoryPrefix(string path,long length)
    {
        if(length<0||length>int.MaxValue)throw new InvalidDataException("Invalid archive length.");
        if(length==0)return Array.Empty<byte>();
        byte[] bytes=Encoding.UTF8.GetBytes(ReadAllText(path));
        if(bytes.LongLength<length)throw new InvalidDataException("Truncated recovery archive.");
        return bytes[..(int)length];
    }

    void AppendHistoryAndFlush(string path,long prefixLength,byte[] suffix)
    {
        var prefix=ReadHistoryPrefix(path,prefixLength);
        WriteTemporaryAndFlush(path,new UTF8Encoding(false,true).GetString(prefix.Concat(suffix).ToArray()));
        ReplaceTemporary(path);
    }
}

internal enum HostInventoryEvidence { Before, After, MixedOrDifferent, Invalid }

/// <summary>单个受影响库存槽相对于当前事务的提交前/提交后证据。</summary>
internal sealed record HostInventoryChangeEvidence(
    InventoryAddress Address,HostInventoryEvidence State);

/// <summary>槽位实际状态匹配的全部历史边界；空集合表示未知状态。</summary>
internal sealed record HostInventoryHistoryEvidence(
    InventoryAddress Address,IReadOnlyList<int> MatchingBoundaries);

internal enum HostInventoryHistoryKind { Invalid, Unknown, UniqueBoundary, MultipleBoundaries, PartialCandidate, Mixed }

internal sealed record HostInventoryHistoryAnalysis(HostInventoryHistoryKind Kind,
    IReadOnlyList<int> CommonBoundaries,IReadOnlyList<int> PartialTransactionIndices);

/// <summary>以不重叠的闭区间表示历史边界，避免数千地块各自展开全部事务索引。</summary>
internal sealed class HostBoundarySet : IReadOnlyList<int>, ICollection<int>
{
    private readonly (int Start,int End)[] ranges;
    internal static readonly HostBoundarySet Empty=new(Array.Empty<(int,int)>());
    private HostBoundarySet((int Start,int End)[] ranges)
    {
        this.ranges=ranges;
        Count=checked((int)ranges.Sum(r=>(long)r.End-r.Start+1));
    }
    // 事务边界包括 0，必须能由 IReadOnlyList<int>.Count 表示。
    internal static bool ValidIntentCount(int count)=>count>0&&count<int.MaxValue;
    public int Count {get;}
    public int this[int index]
    {
        get
        {
            if(index<0||index>=Count)throw new ArgumentOutOfRangeException(nameof(index));
            foreach(var range in ranges)
            {
                int length=range.End-range.Start+1;
                if(index<length)return range.Start+index;
                index-=length;
            }
            throw new ArgumentOutOfRangeException(nameof(index));
        }
    }
    public bool Contains(int value)
    {
        int low=0,high=ranges.Length-1;
        while(low<=high)
        {
            int mid=low+(high-low)/2;
            var range=ranges[mid];
            if(value<range.Start)high=mid-1;
            else if(value>range.End)low=mid+1;
            else return true;
        }
        return false;
    }
    public IEnumerator<int> GetEnumerator()
    {
        foreach(var range in ranges)
            for(int value=range.Start;value<=range.End;value++)yield return value;
    }
    System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator()=>GetEnumerator();
    bool ICollection<int>.IsReadOnly=>true;
    void ICollection<int>.Add(int item)=>throw new NotSupportedException();
    void ICollection<int>.Clear()=>throw new NotSupportedException();
    bool ICollection<int>.Remove(int item)=>throw new NotSupportedException();
    void ICollection<int>.CopyTo(int[] array,int arrayIndex)
    {
        ArgumentNullException.ThrowIfNull(array);
        if(arrayIndex<0||arrayIndex>array.Length||Count>array.Length-arrayIndex)
            throw new ArgumentOutOfRangeException(nameof(arrayIndex));
        foreach(int value in this)array[arrayIndex++]=value;
    }

    internal static HostBoundarySet FromRanges(IEnumerable<(int Start,int End)> source)
    {
        var result=new List<(int Start,int End)>();
        foreach(var range in source.OrderBy(x=>x.Start))
        {
            if(range.Start<0||range.End<range.Start||range.End==int.MaxValue)
                throw new ArgumentOutOfRangeException(nameof(source));
            if(result.Count>0&&range.Start<=result[^1].End+1)
                result[^1]=(result[^1].Start,Math.Max(result[^1].End,range.End));
            else result.Add(range);
        }
        return result.Count==0?Empty:new(result.ToArray());
    }

    // 外部证据可能是任意列表；重复/越界仍严格拒绝，内部区间只校验端点。
    internal static bool TryCreate(IReadOnlyList<int>? source,int max,out HostBoundarySet result)
    {
        result=Empty;
        if(source==null||max<0||max==int.MaxValue)return false;
        if(source is HostBoundarySet compact)
        {
            if(compact.ranges.Length>0&&compact.ranges[^1].End>max)return false;
            result=compact;
            return true;
        }
        var sorted=source.OrderBy(x=>x).ToArray();
        var spans=new List<(int Start,int End)>();
        foreach(int value in sorted)
        {
            if(value<0||value>max||spans.Count>0&&value<=spans[^1].End)return false;
            if(spans.Count>0&&value==spans[^1].End+1)
                spans[^1]=(spans[^1].Start,value);
            else spans.Add((value,value));
        }
        result=spans.Count==0?Empty:new(spans.ToArray());
        return true;
    }

    internal HostBoundarySet Intersect(HostBoundarySet other)
    {
        var result=new List<(int Start,int End)>();
        int i=0,j=0;
        while(i<ranges.Length&&j<other.ranges.Length)
        {
            var a=ranges[i];var b=other.ranges[j];
            int start=Math.Max(a.Start,b.Start),end=Math.Min(a.End,b.End);
            if(start<=end)result.Add((start,end));
            if(a.End<=b.End)i++;
            if(b.End<=a.End)j++;
        }
        return result.Count==0?Empty:new(result.ToArray());
    }

    // b 或 b+1 匹配某槽位时，b 才可能是部分应用事务索引。
    internal HostBoundarySet AdjacentTransactions(int count)
        =>FromRanges(ranges.Select(r=>(Start:Math.Max(0,r.Start-1),End:Math.Min(count-1,r.End)))
            .Where(r=>r.Start<=r.End));
}

/// <summary>只读分析库存历史证据；候选事务不代表已证明的执行中断。</summary>
internal static class HostInventoryHistoryAnalyzer
{
    internal static HostInventoryHistoryAnalysis Analyze(
        IReadOnlyList<HostInventoryHistoryEvidence>? evidence,int intentCount)
    {
        HostInventoryHistoryAnalysis Result(HostInventoryHistoryKind kind,
            IReadOnlyList<int>? common=null,IReadOnlyList<int>? partial=null)
            =>new(kind,common??HostBoundarySet.Empty,partial??HostBoundarySet.Empty);
        if(!HostBoundarySet.ValidIntentCount(intentCount)||evidence==null||evidence.Count==0)
            return Result(HostInventoryHistoryKind.Invalid);
        var sets=new List<HostBoundarySet>(evidence.Count);
        var addresses=new HashSet<InventoryAddress>();
        foreach(var item in evidence)
        {
            if(item==null||item.Address==null||!addresses.Add(item.Address)||
                !HostBoundarySet.TryCreate(item.MatchingBoundaries,intentCount,out var set))
                return Result(HostInventoryHistoryKind.Invalid);
            sets.Add(set);
        }
        if(sets.Any(x=>x.Count==0))return Result(HostInventoryHistoryKind.Unknown);
        var common=sets[0];
        for(int i=1;i<sets.Count&&common.Count>0;i++)common=common.Intersect(sets[i]);
        if(common.Count>0)
            return Result(common.Count==1?HostInventoryHistoryKind.UniqueBoundary:
                HostInventoryHistoryKind.MultipleBoundaries,common);
        // 无全局共同边界时，如果每槽匹配 b 或 b+1，必然同时有仅前态、仅后态的槽。
        var partial=sets[0].AdjacentTransactions(intentCount);
        for(int i=1;i<sets.Count&&partial.Count>0;i++)
            partial=partial.Intersect(sets[i].AdjacentTransactions(intentCount));
        return Result(partial.Count>0?HostInventoryHistoryKind.PartialCandidate:
            HostInventoryHistoryKind.Mixed,partial:partial);
    }
}

internal enum HostRecoveryDecision { OpenSession, AwaitCommitProof, AwaitRollbackProof, Quarantine }

/// <summary>在游戏 Crop 标记清理前写入恢复日志的实体变更证明。</summary>
internal sealed record HostHarvestMutationEvidence(
    string TransactionId,string MarkerRaw,string LocationName,int TileX,int TileY,bool Regrows);

/// <summary>普通收获产物的精确空槽前态及预期后态，不创建 Core 材料身份。</summary>
internal sealed record HostOrdinaryHarvestOutputEvidence(InventoryAddress Address,
    string QualifiedItemId,int Quantity,string Fingerprint)
{
    // 仅事务交付证据，不是 Core 材料地址或持久化物品身份。
    internal static InventoryAddress CreateGroundAddress(string location,string parentId,long cycle,string itemId)
        =>new("stardew.inventory","location:"+Uri.EscapeDataString(location),
            "ordinary-debris:"+Uri.EscapeDataString(parentId)+":"+
            cycle.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+Uri.EscapeDataString(itemId));

    internal static bool IsGroundAddress(InventoryAddress address)
        =>address.AdapterId=="stardew.inventory"&&
            address.ContainerId.StartsWith("location:",StringComparison.Ordinal)&&
            address.SlotId.StartsWith("ordinary-debris:",StringComparison.Ordinal);
}

/// <summary>绑定同一次真实主存档保存标记与完整 Core 检查点。</summary>
internal sealed record HostOrdinaryHarvestSaveConfirmation(string CheckpointFingerprint,string Confirmation);

/// <summary>育苗金币结算证据；用于证明金币副作用与联合事务意图一致。</summary>
internal sealed record HostBreedingMoneyEvidence(string TransactionId,int MoneyBefore,int MoneyAfter);

/// <summary>B6.2 工程联合事务金币与普通空白载体资源证据；记录在物理写入前并用于恢复/保存门禁核验</summary>
internal sealed record HostEngineeringResourceEvidence(
    string TransactionId,
    int MoneyBefore,
    int MoneyAfter,
    IReadOnlyList<HostEngineeringPlainChange> PlainChanges);

/// <summary>普通种植前的空地块状态及预期植株身份。</summary>
internal sealed record HostPlantingMutationEvidence(string TransactionId,InventoryAddress CropAddress,
    string PlantMaterialId,string PlantObjectId,int DirtState,string? Fertilizer,int PaddyCache,uint SeedsSown,HostPlantingAfterState? After=null);

internal sealed record HostPlantingAfterState(int DirtState,string? Fertilizer,int PaddyCache,uint SeedsSown,
    HarvestCropStateSnapshot Crop);

internal enum HostPlantingEntityState { Unknown, Before, UnboundCandidate, BoundCandidate, AfterSnapshotMatches }

/// <summary>仅分类可观察种植实体；候选状态不证明事务因果关系。</summary>
internal static class HostPlantingEntityInspector
{
    internal static HostPlantingEntityState Classify(HostPlantingMutationEvidence? proof,
        InventoryAddress address,int dirtState,string? fertilizer,int paddyCache,
        bool hasCrop,string? plantObjectId,string? bindingRaw,string? expectedBinding,
        bool hasHarvestMarker,HarvestCropStateSnapshot? actual=null)
    {
        if(proof==null||proof.CropAddress!=address||hasHarvestMarker)
            return HostPlantingEntityState.Unknown;
        if(!hasCrop)
            return plantObjectId==null&&bindingRaw==null&&dirtState==proof.DirtState&&
                fertilizer==proof.Fertilizer&&paddyCache==proof.PaddyCache
                ?HostPlantingEntityState.Before:HostPlantingEntityState.Unknown;
        if(plantObjectId!=proof.PlantObjectId||fertilizer!=(proof.After==null?proof.Fertilizer:proof.After.Fertilizer))
            return HostPlantingEntityState.Unknown;
        if(bindingRaw==null)return HostPlantingEntityState.UnboundCandidate;
        if(string.IsNullOrWhiteSpace(expectedBinding)||bindingRaw!=expectedBinding)
            return HostPlantingEntityState.Unknown;
        if(proof.After is not { } after)return HostPlantingEntityState.BoundCandidate;
        if(!HarvestCropMutationMarkerCodec.IsValid(after.Crop)||
            !HarvestCropMutationMarkerCodec.IsValid(actual)||
            dirtState!=after.DirtState||paddyCache!=after.PaddyCache||
            actual!.FullyGrown!=after.Crop.FullyGrown||
            actual.DayOfCurrentPhase!=after.Crop.DayOfCurrentPhase||
            actual.CurrentPhase!=after.Crop.CurrentPhase||
            !actual.ModData.SequenceEqual(after.Crop.ModData)||
            !actual.ModData.Any(x=>x.Key=="StardewGenetics.Host/material"&&x.Value==expectedBinding))
            return HostPlantingEntityState.Unknown;
        return HostPlantingEntityState.AfterSnapshotMatches;
    }
}

/// <summary>仅供已持久化最终确认使用：正常游戏生长不是实体事务回滚快照。</summary>
internal static class HostCommittedCropGrowth
{
    private const string BindingKey="StardewGenetics.Host/material";

    internal static bool MatchesMaturity(TransactionCheckpoint checkpoint,string materialId,long? actualCycle)
    {
        // 成熟标记必须与最终 Core 中该植株的最后一次成熟回执一致。
        var latest=checkpoint.Receipts.Where(r=>r.Events.Any(e=>
            e.Type=="core.maturity"&&e.SubjectId==materialId))
            .OrderByDescending(r=>r.Revision).FirstOrDefault();
        if(latest==null)return actualCycle==null;
        if(actualCycle==null||actualCycle<0||!latest.Id.StartsWith("core.maturity:",StringComparison.Ordinal)||
            latest.Events.Count!=1)return false;
        try
        {
            using var payload=JsonDocument.Parse(latest.Events[0].Payload);
            return payload.RootElement.GetProperty("cycle").GetInt64()==actualCycle;
        }
        catch{return false;}
    }

    private static bool SameBinding(HarvestCropStateSnapshot before,HarvestCropStateSnapshot actual)
    {
        var binding=before.ModData.SingleOrDefault(x=>x.Key==BindingKey)?.Value;
        return !string.IsNullOrWhiteSpace(binding)&&actual.ModData.Any(x=>x.Key==BindingKey&&x.Value==binding);
    }

    internal static bool MatchesPlanting(HostPlantingMutationEvidence proof,HarvestCropStateSnapshot actual)
        =>proof.After is { } after&&HarvestCropMutationMarkerCodec.IsValid(after.Crop)&&
            HarvestCropMutationMarkerCodec.IsValid(actual)&&SameBinding(after.Crop,actual)&&
            actual.CurrentPhase>=after.Crop.CurrentPhase&&actual.FullyGrown==after.Crop.FullyGrown;

    internal static bool MatchesRegrowth(HarvestCropMutationMarker marker,HarvestCropStateSnapshot actual,long cycle)
        =>HarvestCropMutationMarkerCodec.IsValid(marker)&&HarvestCropMutationMarkerCodec.IsValid(actual)&&
            SameBinding(marker.Before,actual)&&marker.TargetFullyGrown&&actual.FullyGrown&&
            actual.CurrentPhase==marker.TargetCurrentPhase&&
            marker.TargetDayOfCurrentPhase>0&&actual.DayOfCurrentPhase<=marker.TargetDayOfCurrentPhase&&
            cycle>=marker.Cycle&&
            // 到期且仍是旧成熟周期可能只是未兑现的收获前态，不能确认。
            (cycle==marker.Cycle?actual.DayOfCurrentPhase>0:
                cycle-marker.Cycle==1&&actual.DayOfCurrentPhase==0);
}

/// <summary>由已提交移除事件及精确库存计划导出的只读最终状态证明。</summary>
internal sealed record HostPlantRemovalHistoryEvidence(string TransactionId,InventoryAddress CropAddress,
    string MaterialId,string PlantObjectId,PlantRemovalReason Reason)
{
    /// <summary>核对最终存档中已结束植株的物种、类型、数量与终态；不提供恢复写入能力。</summary>
    internal bool MatchesTerminalMaterial(SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(Reason is not (PlantRemovalReason.Death or PlantRemovalReason.Destruction))return false;
        var mapping=bindings.Find("stardew",PlantObjectId,MaterialRoles.Plant);
        var material=find(MaterialId);
        string terminal=Reason==PlantRemovalReason.Death?"core.dead":"core.destroyed";
        return mapping!=null&&mapping.CarrierDefinitionId==null&&material!=null&&
            material.Record.MaterialId==MaterialId&&material.Quantity==1&&material.State==terminal&&
            material.Record.Material.Kind==GeneticMaterialKind.Individual&&
            material.Record.Material.Identity.SpeciesId==mapping.SpeciesId;
    }
}

/// <summary>由完整销毁计划和明确原版掉落消失事件导出的库存终止证明。</summary>
internal sealed record HostGroundRemovalHistoryEvidence(InventoryAddress Address,string MaterialId,
    int Quantity,string ObjectId)
{
    internal bool MatchesTerminalMaterial(SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        var mapping=bindings.Find("stardew",ObjectId,MaterialRoles.Item);
        var material=find(MaterialId);
        return mapping!=null&&mapping.CarrierDefinitionId==null&&material!=null&&
            material.Record.MaterialId==MaterialId&&material.Quantity==Quantity&&
            material.State=="core.destroyed"&&material.Record.Material.Kind==GeneticMaterialKind.Individual&&
            material.Record.Material.Identity.SpeciesId==mapping.SpeciesId;
    }
}

/// <summary>事务历史的只读实体证据索引。</summary>
internal sealed record HostTransactionHistoryEvidence(int Index,string TransactionId,
    long ExpectedRevision,InventoryApplyState ApplyState,bool CoreCompleted,
    HostHarvestMutationEvidence? HarvestMutation,HostPlantingMutationEvidence? PlantingMutation,
    bool InventoryOnlyFounder=false,HostPlantRemovalHistoryEvidence? CommittedRemoval=null,
    HostGroundRemovalHistoryEvidence? GroundRemoval=null,bool InventoryOnlyBatch=false);

/// <summary>同一地块的事务边界候选；只使用相邻实体变更的证据。</summary>
internal sealed record HostCropHistoryObservation(int TransactionIndex,bool BeforeMatches,bool AfterMatches);

internal sealed record HostCropHistoryBoundaryEvidence(string Location,int X,int Y,
    IReadOnlyList<int> MatchingBoundaries);

internal static class HostCropHistoryAnalyzer
{
    /// <summary>独立计算历史证明覆盖的实际地块数量。</summary>
    internal static int CountExpectedPlots(IReadOnlyList<HostTransactionHistoryEvidence> history,
        bool allowCommittedFinalEntries=false)
    {
        var plots=new HashSet<(string Location,int X,int Y)>();
        for(int i=0;i<history.Count;i++)
        {
            var item=history[i];
            if(item==null||item.Index!=i)return 0;
            if(allowCommittedFinalEntries&&(IsCommittedFounder(item)||IsCommittedGroundRemoval(item)||IsCommittedBatch(item)))continue;
            if(!TryGetPlot(item,allowCommittedFinalEntries,out var plot))return 0;
            plots.Add(plot);
        }
        return plots.Count;
    }

    /// <summary>确认已提交的纯背包登记条目，不要求不存在的 Crop 证明。</summary>
    internal static bool IsCommittedFounder(HostTransactionHistoryEvidence item)
        =>item.InventoryOnlyFounder&&item.CoreCompleted&&item.ApplyState==InventoryApplyState.Applied&&
            !item.InventoryOnlyBatch&&item.PlantingMutation==null&&item.HarvestMutation==null&&item.CommittedRemoval==null&&item.GroundRemoval==null;

    internal static bool IsCommittedBatch(HostTransactionHistoryEvidence item)
        =>item.InventoryOnlyBatch&&item.CoreCompleted&&item.ApplyState==InventoryApplyState.Applied&&
            !item.InventoryOnlyFounder&&item.PlantingMutation==null&&item.HarvestMutation==null&&
            item.CommittedRemoval==null&&item.GroundRemoval==null;

    internal static bool IsCommittedGroundRemoval(HostTransactionHistoryEvidence item)
        =>item.GroundRemoval!=null&&item.CoreCompleted&&item.ApplyState==InventoryApplyState.Applied&&
            !item.InventoryOnlyFounder&&!item.InventoryOnlyBatch&&item.PlantingMutation==null&&item.HarvestMutation==null&&
            item.CommittedRemoval==null;

    private static bool TryGetPlot(HostTransactionHistoryEvidence item,bool allowCommittedFinalEntries,
        out (string Location,int X,int Y) plot)
    {
        plot=default;
        if(item.CommittedRemoval is { } removal)
        {
            if(!allowCommittedFinalEntries||!item.CoreCompleted||item.ApplyState!=InventoryApplyState.Applied||
                item.PlantingMutation!=null||item.HarvestMutation!=null||
                removal.TransactionId!=item.TransactionId||
                !HostPlantSlotAddress.TryParse(removal.CropAddress,out var location,out int x,out int y))
                return false;
            plot=(location,x,y);
            return true;
        }
        if((item.PlantingMutation==null)==(item.HarvestMutation==null))return false;
        if(item.PlantingMutation is { } planting)
        {
            if(planting.TransactionId!=item.TransactionId||
                !HostPlantSlotAddress.TryParse(planting.CropAddress,out var location,out int x,out int y))
                return false;
            plot=(location,x,y);
            return true;
        }
        var harvest=item.HarvestMutation!;
        if(harvest.TransactionId!=item.TransactionId||string.IsNullOrWhiteSpace(harvest.LocationName))
            return false;
        plot=(harvest.LocationName,harvest.TileX,harvest.TileY);
        return true;
    }

    /// <summary>按实际地块聚合完整事务链；不允许遗漏或重复实体证明。</summary>
    internal static IReadOnlyList<HostCropHistoryBoundaryEvidence>? CollectBoundaries(
        IReadOnlyList<HostTransactionHistoryEvidence>? history,
        Func<HostTransactionHistoryEvidence,HostCropHistoryObservation?> inspect,
        bool allowCommittedFinalEntries=false)
    {
        ArgumentNullException.ThrowIfNull(inspect);
        if(history==null||!HostBoundarySet.ValidIntentCount(history.Count)||
            history.Any(x=>x==null||string.IsNullOrWhiteSpace(x.TransactionId))||
            history.Select(x=>x.TransactionId).Distinct(StringComparer.Ordinal).Count()!=history.Count)
            return null;
        var groups=new Dictionary<(string Location,int X,int Y),List<HostCropHistoryObservation>>();
        for(int i=0;i<history.Count;i++)
        {
            var item=history[i];
            if(item.Index!=i)return null;
            if(allowCommittedFinalEntries&&(IsCommittedFounder(item)||IsCommittedGroundRemoval(item)||IsCommittedBatch(item)))continue;
            if(!TryGetPlot(item,allowCommittedFinalEntries,out var key))return null;
            var observation=inspect(item);
            if(observation==null||observation.TransactionIndex!=i)return null;
            if(!groups.TryGetValue(key,out var observations))
                groups.Add(key,observations=new());
            observations.Add(observation);
        }
        var result=new List<HostCropHistoryBoundaryEvidence>();
        foreach(var group in groups)
        {
            var boundaries=MatchingBoundaries(group.Value,history.Count);
            if(boundaries==null)return null;
            result.Add(new(group.Key.Location,group.Key.X,group.Key.Y,boundaries));
        }
        return result.OrderBy(x=>x.Location,StringComparer.Ordinal)
            .ThenBy(x=>x.X).ThenBy(x=>x.Y).ToArray();
    }

    internal static IReadOnlyList<int>? MatchingBoundaries(
        IReadOnlyList<HostCropHistoryObservation>? observations,int intentCount)
    {
        if(!HostBoundarySet.ValidIntentCount(intentCount)||observations==null||observations.Count==0||
            observations.Any(x=>x==null||x.TransactionIndex<0||x.TransactionIndex>=intentCount)||
            observations.Select(x=>x.TransactionIndex).Distinct().Count()!=observations.Count)
            return null;
        var ordered=observations.OrderBy(x=>x.TransactionIndex).ToArray();
        var result=new List<(int Start,int End)>();
        int start=0;
        bool previousMatches=true;
        foreach(var next in ordered)
        {
            // 中间区间必须同时满足前一变更后态及下一变更前态。
            if(previousMatches&&next.BeforeMatches)result.Add((start,next.TransactionIndex));
            start=next.TransactionIndex+1;
            previousMatches=next.AfterMatches;
        }
        if(previousMatches)result.Add((start,intentCount));
        return HostBoundarySet.FromRanges(result);
    }
}

internal enum HostJointHistoryKind { Invalid, Unknown, Conflict, UniqueBoundary, Ambiguous }

internal sealed record HostJointHistoryAnalysis(HostJointHistoryKind Kind,
    IReadOnlyList<int> CommonBoundaries);

/// <summary>只读求交 Core、库存及全部受影响地块的历史边界，不授权恢复。</summary>
internal static class HostJointHistoryAnalyzer
{
    /// <summary>仅生成种植实体回滚候选；未绑定或缺少完整快照的植株不可删除。</summary>
    internal static bool TryPlanPlantingRollback(HostPlantingMutationEvidence? proof,
        HostPlantingEntityState observed,out bool removeCrop)
    {
        removeCrop=false;
        if(proof==null||!HostPlantSlotAddress.TryParse(proof.CropAddress,out _,out _,out _)||
            string.IsNullOrWhiteSpace(proof.TransactionId)||
            string.IsNullOrWhiteSpace(proof.PlantMaterialId))return false;
        if(observed==HostPlantingEntityState.Before)return true;
        if(observed!=HostPlantingEntityState.AfterSnapshotMatches||proof.After==null||
            !HarvestCropMutationMarkerCodec.IsValid(proof.After.Crop))return false;
        removeCrop=true;
        return true;
    }

    /// <summary>
    /// 根据单笔事务的精确槽位前后态生成只读补偿计划。
    /// 返回空集合表示库存槽已全部恢复到事务前态，仍需单独验证并恢复 Crop。
    /// </summary>
    internal static IReadOnlyList<InventorySlotChange>? PlanPartialInventoryRollback(
        GeneticInventoryPlan plan,GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists)
    {
        if(plan==null||snapshot==null||addressExists==null||
            !GeneticInventoryValidation.Valid(snapshot)||plan.AdapterId!=snapshot.AdapterId||
            plan.Changes==null||plan.Changes.Count==0)return null;
        var actual=snapshot.Slots.ToDictionary(x=>x.Address);
        var seen=new HashSet<InventoryAddress>();
        var rollback=new List<InventorySlotChange>();
        bool beforeObserved=false;
        foreach(var change in plan.Changes)
        {
            if(change==null||change.Address==null||change.Address.AdapterId!=plan.AdapterId||
                !seen.Add(change.Address)||!addressExists(change.Address)||change.Before==change.After||
                (change.Before!=null&&change.Before.Address!=change.Address)||
                (change.After!=null&&change.After.Address!=change.Address))return null;
            var slot=actual.GetValueOrDefault(change.Address);
            if(slot==change.Before){beforeObserved=true;continue;}
            if(slot!=change.After)return null;
            rollback.Add(new InventorySlotChange(change.Address,change.After,change.Before));
        }
        return beforeObserved?rollback.AsReadOnly():null;
    }

    /// <summary>仅定位可能部分应用的唯一事务；不授权补偿或清理日志。</summary>
    internal static int? FindPartialCandidate(int intentCount,int persistedBoundary,
        IReadOnlyList<int>? validatedCoreBoundaries,HostInventoryHistoryAnalysis? inventory,
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? crops,int expectedCropCount,
        HostTransactionHistoryEvidence? candidateEvidence,bool markersValidated)
    {
        bool Valid(IReadOnlyList<int>? values)=>HostBoundarySet.TryCreate(values,intentCount,out var set)&&set.Count>0;
        if(!HostBoundarySet.ValidIntentCount(intentCount)||persistedBoundary<0||persistedBoundary>=intentCount||
            !markersValidated||!Valid(validatedCoreBoundaries)||
            !validatedCoreBoundaries!.Contains(persistedBoundary)||
            inventory==null||
            !(inventory.Kind==HostInventoryHistoryKind.PartialCandidate&&
              inventory.CommonBoundaries.Count==0&&inventory.PartialTransactionIndices.Count==1||
              inventory.Kind==HostInventoryHistoryKind.UniqueBoundary&&
              inventory.CommonBoundaries.Count==1&&inventory.CommonBoundaries[0]==persistedBoundary&&
              inventory.PartialTransactionIndices.Count==0)||
            expectedCropCount<1||expectedCropCount>intentCount||crops==null||
            crops.Count!=expectedCropCount||candidateEvidence==null||
            crops.Any(x=>x==null||string.IsNullOrWhiteSpace(x.Location)||
                !Valid(x.MatchingBoundaries))||
            crops.Select(x=>(x.Location,x.X,x.Y)).Distinct().Count()!=crops.Count)return null;
        int index=inventory.Kind==HostInventoryHistoryKind.PartialCandidate
            ?inventory.PartialTransactionIndices[0]:persistedBoundary;
        if(index!=persistedBoundary||index>=intentCount||
            candidateEvidence.Index!=index||
            string.IsNullOrWhiteSpace(candidateEvidence.TransactionId)||
            candidateEvidence.CoreCompleted||
            candidateEvidence.ApplyState is not (InventoryApplyState.Unknown or InventoryApplyState.NotApplied)||
            (candidateEvidence.PlantingMutation==null)==(candidateEvidence.HarvestMutation==null))
            return null;
        string targetLocation;
        int targetX,targetY;
        if(candidateEvidence.PlantingMutation is { } planting)
        {
            if(planting.TransactionId!=candidateEvidence.TransactionId||
                !HostPlantSlotAddress.TryParse(planting.CropAddress,
                    out targetLocation,out targetX,out targetY))return null;
        }
        else
        {
            var harvest=candidateEvidence.HarvestMutation!;
            if(harvest.TransactionId!=candidateEvidence.TransactionId||
                string.IsNullOrWhiteSpace(harvest.LocationName))return null;
            targetLocation=harvest.LocationName;
            targetX=harvest.TileX;
            targetY=harvest.TileY;
        }
        var target=crops.Where(x=>x.Location==targetLocation&&x.X==targetX&&x.Y==targetY).ToArray();
        if(target.Length!=1||crops.Where(x=>!ReferenceEquals(x,target[0]))
            .Any(x=>!x.MatchingBoundaries.Contains(index))||
            (!target[0].MatchingBoundaries.Contains(index)&&
             !target[0].MatchingBoundaries.Contains(index+1)))return null;
        return index;
    }

    internal static HostJointHistoryAnalysis Analyze(int intentCount,int persistedBoundary,
        IReadOnlyList<int>? validatedCoreBoundaries,HostInventoryHistoryAnalysis? inventory,
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? crops,int expectedCropCount,bool markersValidated,
        bool allowNoCropPlots=false)
    {
        HostJointHistoryAnalysis Result(HostJointHistoryKind kind,IReadOnlyList<int>? boundaries=null)
            =>new(kind,boundaries??HostBoundarySet.Empty);
        if(!HostBoundarySet.ValidIntentCount(intentCount)||persistedBoundary<0||persistedBoundary>intentCount||
            expectedCropCount<(allowNoCropPlots?0:1)||expectedCropCount>intentCount||crops==null||
            crops.Count!=expectedCropCount||
            !HostBoundarySet.TryCreate(validatedCoreBoundaries,intentCount,out var core)||
            inventory==null||!HostBoundarySet.TryCreate(inventory.CommonBoundaries,intentCount,out var stock)||
            inventory.Kind==HostInventoryHistoryKind.Invalid)
            return Result(HostJointHistoryKind.Invalid);
        var plotSets=new List<HostBoundarySet>(crops.Count);
        foreach(var crop in crops)
        {
            if(crop==null||!HostBoundarySet.TryCreate(crop.MatchingBoundaries,intentCount,out var set))
                return Result(HostJointHistoryKind.Invalid);
            plotSets.Add(set);
        }
        if(!markersValidated||core.Count==0||plotSets.Any(x=>x.Count==0)||
            inventory.Kind==HostInventoryHistoryKind.Unknown)
            return Result(HostJointHistoryKind.Unknown);
        if(inventory.Kind is HostInventoryHistoryKind.Mixed or HostInventoryHistoryKind.PartialCandidate)
            return Result(HostJointHistoryKind.Conflict);
        var common=core.Intersect(stock).Intersect(HostBoundarySet.FromRanges(new[]{(persistedBoundary,intentCount)}));
        foreach(var set in plotSets)
        {
            if(common.Count==0)break;
            common=common.Intersect(set);
        }
        return Result(common.Count==0?HostJointHistoryKind.Conflict:
            common.Count==1?HostJointHistoryKind.UniqueBoundary:HostJointHistoryKind.Ambiguous,common);
    }
}

/// <summary>单宿主恢复日志；外部持久化与游戏存档的一致性仍须由调用方保证。</summary>
internal sealed class HostJointRecoveryJournal : IJointInventoryRecoveryStore,IHostPlantingJournal
{
    private sealed record CoreOnlyAdvance(long Revision,string Fingerprint);
    private sealed record HistoryCursor(int Count,long Bytes,string Fingerprint);
    private sealed record HistoryFrame(string PreviousFingerprint,Entry Entry);
    private sealed record ValidatedHistory(HistoryCursor Cursor,byte[] PrefixDigest,
        Entry[] Entries,HistoryCursor[] Cursors);
    private sealed record MatchedCheckpoint(string Saved,TransactionCheckpoint Checkpoint,
        Entry Completed,IReadOnlyList<Entry> PriorEntries,bool AllowUnrecordedAdvance);
    private sealed record Entry(string SaveId,JointInventoryIntent Intent,InventoryApplyState State,
        bool CoreCompleted=false,Entry? Previous=null,Entry[]? History=null,
        string? BeforeCheckpointFingerprint=null,HostHarvestMutationEvidence? HarvestMutation=null,HostPlantingMutationEvidence? PlantingMutation=null,
        string? InitialHarvestCheckpoint=null,CoreOnlyAdvance[]? CoreOnlyAdvances=null,
        HistoryCursor? ArchivedHistory=null,
        IReadOnlyList<HostOrdinaryHarvestOutputEvidence>? OrdinaryHarvestOutputs=null,
        HostOrdinaryHarvestSaveConfirmation? OrdinarySaveConfirmation=null,
        HostBreedingMoneyEvidence? BreedingMoney=null,
        HostEngineeringResourceEvidence? EngineeringResources=null)
    {
        // 只在当前加载视图中保存各前缀游标，用于原子截断；不写入主日志或历史帧。
        [System.Text.Json.Serialization.JsonIgnore]
        public HistoryCursor[]? ArchiveCursors {get;init;}
    }
    private const int InlineHistoryLimit=8;
    private string HistoryPath=>path+".history";
    private static bool IsHash(string? value)=>value is {Length:64}&&
        value.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
    private static Entry[] HistoryOf(Entry entry)=>entry.History??Array.Empty<Entry>();
    private static string CheckpointFingerprint(string checkpoint)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(checkpoint)));
    private string CachedCheckpointFingerprint(string checkpoint)
    {
        if(checkpointFingerprintCache.TryGetValue(checkpoint,out var cached))return cached;
        var computed=CheckpointFingerprint(checkpoint);
        if(checkpointFingerprintCache.Count>=64)checkpointFingerprintCache.Clear();
        checkpointFingerprintCache[checkpoint]=computed;
        return computed;
    }
    private bool TryDecodeCheckpoint(string? saved,out TransactionCheckpoint? checkpoint)
    {
        checkpoint=null;
        if(string.IsNullOrEmpty(saved))return false;
        if(checkpointCache.TryGetValue(saved,out checkpoint))return checkpoint!=null;
        bool ok=TransactionCheckpointCodec.TryDecode(saved,out checkpoint)&&checkpoint!=null;
        if(!ok)checkpoint=null;
        if(checkpointCache.Count>=16)checkpointCache.Clear();
        checkpointCache[saved]=checkpoint;
        return ok;
    }
    /// <summary>
    /// 登记本会话 Capture 直接构造的检查点对象：它未经过 JSON 往返，且与同一字符串一一对应；
    /// 只有操作域内的内容哈希比对可使用，恢复/确认路径仍读取保存文本。
    /// </summary>
    internal void RememberLiveCheckpoint(string saved,TransactionCheckpoint checkpoint)
    {
        if(string.IsNullOrEmpty(saved)||checkpoint==null)return;
        if(checkpointCache.Count>=16)checkpointCache.Clear();
        checkpointCache[saved]=checkpoint;
        liveCheckpoints.GetValue(checkpoint,_=>new object());
    }
    private string EncodedSnapshot(CoreSaveSnapshot snapshot)=>
        encodedSnapshotCache.GetValue(snapshot,_=>CoreSaveCodec.EncodeCached(snapshot));
    private readonly string path;
    private readonly string saveId;
    private IHostRecoveryFileSystem files;
    private HostRecoverySnapshotStore snapshots;
    private bool faulted;
    private ValidatedHistory? validatedHistory;
    private int operationScopeDepth;
    private Entry? operationScopeEntry;
    private readonly Dictionary<string,TransactionCheckpoint?> checkpointCache=new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string,CoreSaveSnapshot?> candidateCache=new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string,string?> unpackCache=new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string,string> checkpointFingerprintCache=new(ReferenceEqualityComparer.Instance);
    private readonly ConditionalWeakTable<TransactionCheckpoint,object> liveCheckpoints=new();
    private readonly ConditionalWeakTable<CoreSaveSnapshot,string> encodedSnapshotCache=new();
    private readonly ConditionalWeakTable<TransactionCheckpoint,Dictionary<long,TransactionReceipt>> receiptIndexCache=new();
    private readonly List<MatchedCheckpoint> matchedCheckpoints=new();
    internal HostJointRecoveryJournal(string path,string saveId,IHostRecoveryFileSystem? files=null)
    {
        this.path=path;
        this.saveId=saveId;
        this.files=files??new PhysicalHostRecoveryFileSystem();
        snapshots=new(path,this.files);
        if(string.IsNullOrWhiteSpace(saveId))throw new ArgumentException("Missing save ID.");
    }
    /// <summary>Only a reconciled, empty journal may start a new buffered session.</summary>
    internal void EnableSessionBuffering()
    {
        if(files is HostSessionRecoveryFileSystem)return;
        if(operationScopeDepth!=0||Load()!=null)
            throw new InvalidOperationException("Recovery must finish before session buffering.");
        files=new HostSessionRecoveryFileSystem(path,files);
        snapshots=new(path,files);
    }

    internal void FlushSessionEvidence()
    {
        if(files is HostSessionRecoveryFileSystem buffered)buffered.Publish();
    }

    /// <summary>
    /// 单次主线程联合事务的操作域：首次读盘完成全部既有完整性校验，之后本域内的
    /// 读取/状态转换共用同一份已核验 Entry，Persist 成功后在内存中同步更新。
    /// 磁盘写入、Flush 与故障语义不变；恢复/确认/检查路径不使用该域，仍逐次读盘核验。
    /// </summary>
    internal IDisposable BeginOperationScope()
    {
        if(operationScopeDepth==0)
        {
            ClearOperationCaches();
            operationScopeEntry=LoadFromDisk();
        }
        operationScopeDepth++;
        return new OperationScope(this);
    }

    private void EndOperationScope()
    {
        if(operationScopeDepth<=0)return;
        operationScopeDepth--;
        if(operationScopeDepth==0)
        {
            operationScopeEntry=null;
            ClearOperationCaches();
        }
    }

    /// <summary>候选/解包缓存只服务于一次同步联合事务操作域；域外确认与恢复路径必须重新读快照文件。</summary>
    private void ClearOperationCaches()
    {
        candidateCache.Clear();
        unpackCache.Clear();
        matchedCheckpoints.Clear();
    }

    private sealed class OperationScope:IDisposable
    {
        private HostJointRecoveryJournal? owner;
        internal OperationScope(HostJointRecoveryJournal owner)=>this.owner=owner;
        public void Dispose()
        {
            var current=owner;
            owner=null;
            current?.EndOperationScope();
        }
    }

    private Entry? Load()
    {
        if(faulted)throw new InvalidOperationException("Recovery journal faulted.");
        if(operationScopeDepth>0)return operationScopeEntry;
        return LoadFromDisk();
    }

    private Entry? LoadFromDisk()
    {
        if(faulted)throw new InvalidOperationException("Recovery journal faulted.");
        long started=PerformanceDiagnostics.Start();
        try
        {
            // 不猜测中断的替换是否成功；保留两个文件供恢复检查。
            if(files.Exists(path+".tmp"))throw new InvalidDataException("Interrupted journal replacement.");
            if(!files.Exists(path)){validatedHistory=null;return null;}
            var entry=JsonSerializer.Deserialize<Entry>(files.ReadAllText(path));
            if(entry==null||entry.SaveId!=saveId||entry.Intent==null||
                entry.Intent.Core==null||entry.Intent.Inventory==null||
                entry.Intent.Core.Id!=entry.Intent.Inventory.TransactionId||
                !Enum.IsDefined(typeof(InventoryApplyState),entry.State)||
                (entry.CoreCompleted&&entry.State!=InventoryApplyState.Applied))
                throw new InvalidDataException("Invalid recovery journal.");
            if(entry.Previous!=null)throw new InvalidDataException("Recursive prototype journal requires reconciliation.");
            if(entry.ArchivedHistory!=null)entry=ReadArchivedHistory(entry);
            else validatedHistory=null;
            var history=HistoryOf(entry);
            if(history.Length>=int.MaxValue-1||history.Any(x=>x==null||x.Previous!=null||x.History!=null||x.ArchivedHistory!=null||x.SaveId!=saveId||!x.CoreCompleted||x.State!=InventoryApplyState.Applied||x.Intent?.Core==null||x.Intent.Inventory==null||
                (x.HarvestMutation!=null&&!IsValidHarvestMutationEvidence(x.HarvestMutation,x.Intent))))
                throw new InvalidDataException("Invalid journal history.");
            if(entry.HarvestMutation!=null&&!IsValidHarvestMutationEvidence(entry.HarvestMutation,entry.Intent))
                throw new InvalidDataException("Invalid harvest mutation evidence.");
            var chain=history.Append(entry).ToArray();
            var transactionIds=new HashSet<string>(StringComparer.Ordinal);
            for(int index=0;index<chain.Length;index++)
            {
                var item=chain[index];
                if(item.PlantingMutation!=null&&(item.HarvestMutation!=null||
                    !ValidPlantingEvidence(item.PlantingMutation,item.Intent)))
                    throw new InvalidDataException("Invalid planting mutation evidence.");
                if(item.OrdinaryHarvestOutputs!=null&&
                    !ValidOrdinaryHarvestOutputs(item.OrdinaryHarvestOutputs,item.Intent,item.HarvestMutation))
                    throw new InvalidDataException("Invalid ordinary harvest output evidence.");
                if(item.OrdinarySaveConfirmation is { } confirmation&&
                    (!item.CoreCompleted||!IsHash(confirmation.CheckpointFingerprint)||
                     !Guid.TryParseExact(confirmation.Confirmation,"N",out _)))
                    throw new InvalidDataException("Invalid ordinary harvest save confirmation.");
                if(item.BreedingMoney!=null&&!ValidBreedingMoneyEvidence(item.BreedingMoney,item.Intent))
                    throw new InvalidDataException("Invalid breeding money evidence.");
                if(item.EngineeringResources!=null&&
                    !ValidEngineeringResourceEvidence(item.EngineeringResources,item.Intent))
                    throw new InvalidDataException("Invalid engineering resource evidence.");
                if(HostShopPurchaseEvidenceCodec.MentionsShopPurchase(item.Intent.Core.Events)&&
                    !HostShopPurchaseEvidenceCodec.TryReadFromIntent(item.Intent,out _))
                    throw new InvalidDataException("Invalid shop purchase evidence.");
                if(HostShopDeferredEvidenceCodec.MentionsShopDeferred(item.Intent.Core.Events)&&
                    !HostShopDeferredEvidenceCodec.TryReadFromIntent(item.Intent,out _))
                    throw new InvalidDataException("Invalid deferred shop gesture evidence.");
                if(HostWildForagePickupEvidenceCodec.MentionsForagePickup(item.Intent.Core.Events)&&
                    !HostWildForagePickupEvidenceCodec.TryReadFromIntent(item.Intent,out _))
                    throw new InvalidDataException("Invalid wild forage pickup evidence.");
                if(HostSpecialOrderRewardEvidenceCodec.MentionsQuestReward(item.Intent.Core.Events)&&
                    !HostSpecialOrderRewardEvidenceCodec.TryReadFromIntent(item.Intent,out _))
                    throw new InvalidDataException("Invalid special order reward evidence.");
                if(HostMailAttachmentEvidenceCodec.MentionsMailAttachment(item.Intent.Core.Events)&&
                    !HostMailAttachmentEvidenceCodec.TryReadFromIntent(item.Intent,out _))
                    throw new InvalidDataException("Invalid mail attachment evidence.");
                var core=item.Intent.Core;
                var inventory=item.Intent.Inventory;
                if(core==null||inventory==null||core.Id!=inventory.TransactionId||
                    core.ExpectedRevision<0||core.ExpectedRevision==long.MaxValue||
                    !transactionIds.Add(core.Id)||
                    !snapshots.ReferenceExists(core.CandidateJson)||!snapshots.ReferenceExists(item.InitialHarvestCheckpoint))
                    throw new InvalidDataException("Invalid journal transaction chain.");
                var advances=item.CoreOnlyAdvances??Array.Empty<CoreOnlyAdvance>();
                if(advances.Length>0&&(!item.CoreCompleted||
                    advances.Any(a=>a==null||a.Revision<=core.ExpectedRevision+1||
                        a.Fingerprint==null||a.Fingerprint.Length!=64)||
                    advances.Select(a=>a.Revision).Distinct().Count()!=advances.Length))
                    throw new InvalidDataException("Invalid Core-only checkpoint evidence.");
                if(index>0)
                {
                    var prior=chain[index-1];
                    long previousRevision=prior.Intent.Core.ExpectedRevision+1;
                    if(core.ExpectedRevision<previousRevision||
                        (core.ExpectedRevision>previousRevision&&
                         !(prior.CoreOnlyAdvances??Array.Empty<CoreOnlyAdvance>()).Any(a=>
                            a.Revision==core.ExpectedRevision&&a.Fingerprint==item.BeforeCheckpointFingerprint)))
                        throw new InvalidDataException("Unproven Core revision gap in journal.");
                }
            }
            if(PerformanceDiagnostics.Enabled)
            {
                PerformanceDiagnostics.Increment("host.journal.load");
                PerformanceDiagnostics.Stop("host.journal.load.ms",started);
            }
            return entry;
        }
        catch{faulted=true;throw;}
    }
    /// <summary>读取主日志授权的历史前缀，未被游标引用的尾部不构成恢复证据。</summary>
    private Entry ReadArchivedHistory(Entry entry)
    {
        var cursor=entry.ArchivedHistory!;
        if(entry.History!=null||cursor.Count<1||cursor.Count>=int.MaxValue-1||cursor.Count>cursor.Bytes||
            cursor.Bytes<=0||cursor.Bytes>int.MaxValue||!IsHash(cursor.Fingerprint)||!files.Exists(HistoryPath))
            throw new InvalidDataException("Invalid archived recovery history.");
        byte[] bytes=files.ReadHistoryPrefix(HistoryPath,cursor.Bytes);
        if(bytes.LongLength!=cursor.Bytes||bytes[^1]!=(byte)'\n')
            throw new InvalidDataException("Incomplete recovery history frame.");
        // 每次仍从磁盘核验授权前缀，不采用时间戳、长度或缓存命中代替完整性检查。
        // 相同前缀只需一次 SHA-256；增长时复用已验证帧，仅反序列化新尾部。
        var cached=validatedHistory;
        int count=0;
        long offset=0;
        string previous=string.Empty;
        if(cached!=null&&cached.Cursor.Count<=cursor.Count&&cached.Cursor.Bytes<=cursor.Bytes)
        {
            var prefixDigest=SHA256.HashData(bytes.AsSpan(0,(int)cached.Cursor.Bytes));
            if(prefixDigest.AsSpan().SequenceEqual(cached.PrefixDigest))
            {
                if(cached.Cursor==cursor)
                    return entry with {History=cached.Entries,ArchiveCursors=cached.Cursors};
                count=cached.Cursor.Count;
                offset=cached.Cursor.Bytes;
                previous=cached.Cursor.Fingerprint;
            }
        }
        string raw=new UTF8Encoding(false,true).GetString(bytes,(int)offset,bytes.Length-(int)offset);
        var lines=raw.Split('\n');
        if(lines.Length!=cursor.Count-count+1||lines[^1].Length!=0)
            throw new InvalidDataException("Recovery archive count mismatch.");
        var history=new Entry[cursor.Count];
        var cursors=new HistoryCursor[cursor.Count];
        if(count>0)
        {
            Array.Copy(cached!.Entries,history,count);
            Array.Copy(cached.Cursors,cursors,count);
        }
        for(int i=count;i<cursor.Count;i++)
        {
            string line=lines[i-count];
            var frame=JsonSerializer.Deserialize<HistoryFrame>(line);
            if(frame==null||frame.Entry==null||frame.PreviousFingerprint!=previous||
                frame.Entry.History!=null||frame.Entry.ArchivedHistory!=null||frame.Entry.Previous!=null)
                throw new InvalidDataException("Invalid recovery history frame.");
            previous=CheckpointFingerprint(line);
            offset+=Encoding.UTF8.GetByteCount(line)+1L;
            history[i]=FreezeHistoryEntry(frame.Entry);
            cursors[i]=new(i+1,offset,previous);
        }
        if(cursors[^1]!=cursor)throw new InvalidDataException("Recovery archive fingerprint mismatch.");
        validatedHistory=new(cursor,SHA256.HashData(bytes),history,cursors);
        return entry with {History=history,ArchiveCursors=cursors};
    }

    // 历史视图会传入只读确认回调。将反序列化的可变列表封装，
    // 防止回调通过强制转换修改缓存，从而影响后续磁盘证据核验。
    private static Entry FreezeHistoryEntry(Entry item)
    {
        var intent=item.Intent;
        if(intent?.Core==null||intent.Inventory==null)
            throw new InvalidDataException("Invalid recovery history intent.");
        var planting=item.PlantingMutation;
        if(planting?.After?.Crop is { } crop&&crop.ModData!=null)
            planting=planting with {After=planting.After with
                {Crop=crop with {ModData=Array.AsReadOnly(crop.ModData.ToArray())}}};
        return item with
        {
            Intent=intent with
            {
                Core=intent.Core.Events==null?intent.Core:
                    intent.Core with {Events=Array.AsReadOnly(intent.Core.Events.ToArray())},
                Inventory=intent.Inventory.Changes==null?intent.Inventory:
                    intent.Inventory with {Changes=Array.AsReadOnly(intent.Inventory.Changes.ToArray())}
            },
            PlantingMutation=planting,
            OrdinaryHarvestOutputs=item.OrdinaryHarvestOutputs==null?null:
                Array.AsReadOnly(item.OrdinaryHarvestOutputs.ToArray()),
            EngineeringResources=item.EngineeringResources==null?null:
                item.EngineeringResources with {PlainChanges=Array.AsReadOnly(
                    item.EngineeringResources.PlainChanges.ToArray())}
        };
    }

    // 归档游标已经认证完整历史；身份比对仅需当前事务及游标，不再序列化全部历史帧。
    private static string JournalIdentity(Entry entry)
        =>JsonSerializer.Serialize(entry.ArchivedHistory==null?entry:entry with {History=null});

    // 截断只移动主日志游标；在主日志原子提交之前绝不截断旧归档。
    private static Entry RetainedBoundary(Entry source,Entry[] chain,int retained)
    {
        int historyCount=retained-1;
        var cursor=historyCount>0&&source.ArchiveCursors!=null?source.ArchiveCursors[historyCount-1]:null;
        return chain[retained-1] with
        {
            History=historyCount==0?null:chain[..historyCount],
            ArchivedHistory=cursor,
            ArchiveCursors=null
        };
    }

    private Entry PackHistory(Entry entry)
    {
        var history=HistoryOf(entry);
        var packed=PackEntry(entry,history.LastOrDefault()?.Intent.Core.CandidateJson);
        var cursor=entry.ArchivedHistory;
        if(cursor==null&&history.Length<InlineHistoryLimit)
            return packed with {History=entry.History?.Select(item=>PackEntry(item)).ToArray(),ArchiveCursors=null};

        int count=cursor?.Count??0;
        long length=cursor?.Bytes??0;
        string previous=cursor?.Fingerprint??string.Empty;
        if(count>history.Length||history.Length==0)
            throw new InvalidDataException("Invalid append boundary.");
        if(count<history.Length)
        {
            var suffix=new StringBuilder();
            for(int i=count;i<history.Length;i++)
            {
                var item=PackEntry(history[i]) with {History=null,ArchivedHistory=null,ArchiveCursors=null};
                string line=JsonSerializer.Serialize(new HistoryFrame(previous,item));
                suffix.Append(line).Append('\n');
                previous=CheckpointFingerprint(line);
            }
            byte[] bytes=Encoding.UTF8.GetBytes(suffix.ToString());
            if(bytes.LongLength>int.MaxValue-length)
                throw new InvalidDataException("Recovery archive exceeds addressable byte length.");
            // 新历史帧先追加并 Flush；主日志替换失败时旧游标仍只指向已确认前缀。
            files.AppendHistoryAndFlush(HistoryPath,length,bytes);
            cursor=new(history.Length,checked(length+bytes.LongLength),previous);
        }
        return packed with {History=null,ArchivedHistory=cursor,ArchiveCursors=null};
    }

    private Entry PackEntry(Entry item,string? previous=null)
    {
        // 只编码新的长载荷；此前已编码的历史项不再重复写入快照。
        string candidate=snapshots.Pack(item.Intent.Core.CandidateJson,previous);
        string? before=item.InitialHarvestCheckpoint==null?null:snapshots.Pack(item.InitialHarvestCheckpoint);
        return item with
        {
            Intent=item.Intent with {Core=item.Intent.Core with {CandidateJson=candidate}},
            InitialHarvestCheckpoint=before
        };
    }

    /// <summary>
    /// 磁盘表示会把已归档历史压缩为游标；操作域内存视图必须继续携带完整 History 与对应
    /// ArchiveCursors，否则后续追加、取消或 Core-only 操作会丢失历史或重复归档。
    /// 仅重建内存副本，不回写磁盘；只有实际校验不一致时才回退到一次完整读盘。
    /// </summary>
    private Entry ScopeViewAfterPersist(Entry logical,Entry packed)
    {
        if(packed.ArchivedHistory==null)return packed;
        var history=HistoryOf(logical);
        if(history.Length==0||packed.ArchivedHistory.Count!=history.Length)return LoadFromDisk()??packed;
        var cursors=new HistoryCursor[history.Length];
        var existing=logical.ArchiveCursors;
        int reused=existing==null?0:Math.Min(existing.Length,history.Length);
        if(reused>0)Array.Copy(existing!,cursors,reused);
        long offset=reused>0?cursors[reused-1].Bytes:0;
        string previous=reused>0?cursors[reused-1].Fingerprint:string.Empty;
        for(int i=reused;i<history.Length;i++)
        {
            var item=PackEntry(history[i]) with {History=null,ArchivedHistory=null,ArchiveCursors=null};
            string line=JsonSerializer.Serialize(new HistoryFrame(previous,item));
            previous=CheckpointFingerprint(line);
            offset+=Encoding.UTF8.GetByteCount(line)+1L;
            cursors[i]=new(i+1,offset,previous);
        }
        if(cursors.Length==0||cursors[^1]!=packed.ArchivedHistory)return LoadFromDisk()??packed;
        return packed with {History=history,ArchiveCursors=cursors};
    }

    private bool TryDecodeCandidate(PreparedTransaction prepared,out CoreSaveSnapshot? candidate)
    {
        candidate=null;
        string key=prepared.CandidateJson;
        if(operationScopeDepth>0&&candidateCache.TryGetValue(key,out candidate))return candidate!=null;
        bool ok=snapshots.TryRead(key,out var raw)&&CoreSaveCodec.TryDecode(raw!,out candidate)&&
            candidate!=null;
        if(!ok)candidate=null;
        if(operationScopeDepth>0)
        {
            if(candidateCache.Count>=32)candidateCache.Clear();
            candidateCache[key]=candidate;
        }
        return ok;
    }

    private bool TryUnpackIntent(JointInventoryIntent stored,out JointInventoryIntent? intent)
    {
        intent=null;
        if(stored?.Core==null||string.IsNullOrWhiteSpace(stored.Core.CandidateJson))return false;
        string key=stored.Core.CandidateJson;
        string? candidate=null;
        if(operationScopeDepth<=0||!unpackCache.TryGetValue(key,out candidate))
        {
            if(!snapshots.TryRead(key,out candidate))candidate=null;
            if(operationScopeDepth>0)
            {
                if(unpackCache.Count>=32)unpackCache.Clear();
                unpackCache[key]=candidate;
            }
        }
        if(candidate==null)return false;
        intent=stored with {Core=stored.Core with {CandidateJson=candidate}};
        return true;
    }

    private void DeleteJournal(Entry entry)
    {
        // 先删除已确认的唯一主日志，再回收快照；中断最多遗留无引用文件，不能留下缺失引用。
        files.Delete(path);
        validatedHistory=null;
        if(operationScopeDepth>0)
        {
            operationScopeEntry=null;
            ClearOperationCaches();
        }
        CleanupOrphanSnapshots(HistoryOf(entry).Append(entry)
            .SelectMany(item=>new[]{item.Intent.Core.CandidateJson,item.InitialHarvestCheckpoint}));
    }

    private void CleanupOrphanSnapshots(IEnumerable<string?> references)
    {
        try
        {
            if(files.Exists(HistoryPath))files.Delete(HistoryPath);
            if(files.Exists(HistoryPath+".tmp"))files.Delete(HistoryPath+".tmp");
            snapshots.Cleanup(references);
        }
        catch(IOException){ /* 仅孤立快照；不可将已确认日志重新视为待恢复。 */ }
        catch(UnauthorizedAccessException){ }
    }

    private void Persist(Entry entry)
    {
        long started=PerformanceDiagnostics.Start();
        try
        {
            var packed=PackHistory(entry);
            var contents=JsonSerializer.Serialize(packed);
            files.WriteTemporaryAndFlush(path,contents);
            files.ReplaceTemporary(path);
            if(operationScopeDepth>0)operationScopeEntry=ScopeViewAfterPersist(entry,packed);
            if(PerformanceDiagnostics.Enabled)
            {
                PerformanceDiagnostics.Increment("host.journal.persist");
                PerformanceDiagnostics.Stop("host.journal.persist.ms",started);
            }
        }
        catch{faulted=true;throw;}
    }
    private bool IsValidHarvestMutationEvidence(
        HostHarvestMutationEvidence evidence,JointInventoryIntent intent)
    {
        if(evidence==null||intent?.Core==null||intent.Inventory==null||
            evidence.TransactionId!=intent.Core.Id||
            intent.Core.Id!=intent.Inventory.TransactionId||
            string.IsNullOrWhiteSpace(evidence.LocationName)||
            evidence.TileX<0||evidence.TileY<0||
            !HarvestCropMutationMarkerCodec.TryDecode(evidence.MarkerRaw,saveId,
                intent.Core.Id,ReadMarkerMaterialId(evidence.MarkerRaw),
                ReadMarkerCycle(evidence.MarkerRaw),out var marker)||marker==null)
            return false;
        var harvestEvent=intent.Core.Events?.SingleOrDefault(item=>
            item!=null&&item.Type=="core.harvest");
        if(harvestEvent==null||harvestEvent.SubjectId!=marker.MaterialId)
            return false;
        try
        {
            using var payload=JsonDocument.Parse(harvestEvent.Payload);
            return payload.RootElement.GetProperty("cycle").GetInt64()==marker.Cycle&&
                payload.RootElement.GetProperty("regrows").GetBoolean()==evidence.Regrows;
        }
        catch{return false;}
    }

    private static string ReadMarkerMaterialId(string raw)
    {
        try
        {
            using var document=JsonDocument.Parse(raw);
            return document.RootElement.GetProperty("MaterialId").GetString()??string.Empty;
        }
        catch{return string.Empty;}
    }

    private static long ReadMarkerCycle(string raw)
    {
        try
        {
            using var document=JsonDocument.Parse(raw);
            return document.RootElement.GetProperty("Cycle").GetInt64();
        }
        catch{return -1;}
    }

    private static bool ValidOrdinaryHarvestOutputs(
        IReadOnlyList<HostOrdinaryHarvestOutputEvidence> outputs,JointInventoryIntent intent,
        HostHarvestMutationEvidence? cropEvidence)
    {
        if(outputs.Count==0||intent?.Core==null||intent.Inventory?.Changes==null||
            intent.Core.Id!=intent.Inventory.TransactionId||
            intent.Inventory.AdapterId!="stardew.inventory"||
            intent.Core.Events?.Count(e=>e!=null&&e.Type=="core.harvest")!=1)
            return false;
        var addresses=new HashSet<InventoryAddress>();
        string? container=null;
        foreach(var output in outputs)
        {
            if(output==null||output.Address==null||
                !addresses.Add(output.Address)||string.IsNullOrWhiteSpace(output.QualifiedItemId)||
                output.Quantity<=0||!IsHash(output.Fingerprint)||
                intent.Inventory.Changes.Any(change=>change.Address==output.Address))return false;
            if(!IsCanonicalPlayerSlot(output.Address))
            {
                // 仅接受与已记录 Crop 及收获周期对应的原版普通副产物临时交付地址。
                if(cropEvidence==null||cropEvidence.TransactionId!=intent.Core.Id||
                    output.Quantity!=1||output.QualifiedItemId is not ("(O)178" or "(O)770")||
                    output.Address!=HostOrdinaryHarvestOutputEvidence.CreateGroundAddress(
                        cropEvidence.LocationName,ReadMarkerMaterialId(cropEvidence.MarkerRaw),
                        ReadMarkerCycle(cropEvidence.MarkerRaw),output.QualifiedItemId))return false;
            }
            container??=output.Address.ContainerId;
            if(container!=output.Address.ContainerId)return false;
        }
        return true;
    }

    private static bool HasOrdinaryOutputs(Entry entry)
        =>entry.OrdinaryHarvestOutputs!=null||HistoryOf(entry).Any(item=>item.OrdinaryHarvestOutputs!=null);

    internal bool HasOrdinaryHarvestOutputs
    {
        get {var entry=Load();return entry!=null&&HasOrdinaryOutputs(entry);}
    }

    /// <summary>在任何普通产物写入前持久化其空槽及精确实体目标；仅限当前 Applying 收获。</summary>
    internal bool RecordOrdinaryHarvestOutputs(string transactionId,
        IReadOnlyList<HostOrdinaryHarvestOutputEvidence> outputs,
        HostHarvestMutationEvidence cropEvidence)
    {
        var entry=Load();
        if(entry==null||outputs==null||entry.Intent.Core.Id!=transactionId||
            entry.State!=InventoryApplyState.Unknown||entry.CoreCompleted||
            entry.OrdinaryHarvestOutputs!=null||entry.HarvestMutation!=null)return false;
        var copy=Array.AsReadOnly(outputs.ToArray());
        if(!ValidOrdinaryHarvestOutputs(copy,entry.Intent,cropEvidence)||
            !IsValidHarvestMutationEvidence(cropEvidence,entry.Intent))return false;
        // 同一次原子日志替换保存普通产物与 Crop 前态，避免输出前态已有而 Crop 证明缺失。
        Persist(entry with {OrdinaryHarvestOutputs=copy,HarvestMutation=cropEvidence});
        return true;
    }

    /// <summary>仅确认全部未保存普通输出的精确空槽前态；不移动或删除任何实际物品。</summary>
    private bool MatchesOrdinaryRollbackBoundary(Entry entry,int boundary,
        Func<InventoryAddress,bool>? isEmpty,string? savedConfirmation,string savedCheckpoint)
    {
        if(!HasOrdinaryOutputs(entry))return true;
        if(isEmpty==null)return false;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        if(boundary<0||boundary>=chain.Length)return false;
        // 已持久化普通产物允许正常移动/消费，但必须有该前缀的真实保存证明。
        if(chain.Take(boundary).Any(item=>item.OrdinaryHarvestOutputs!=null))
        {
            var proof=chain[boundary-1].OrdinarySaveConfirmation;
            if(proof==null||proof.Confirmation!=savedConfirmation||
                proof.CheckpointFingerprint!=CheckpointFingerprint(savedCheckpoint))return false;
        }
        return chain.Skip(boundary).SelectMany(item=>
                item.OrdinaryHarvestOutputs??Array.Empty<HostOrdinaryHarvestOutputEvidence>())
            .Select(output=>output.Address).Distinct().All(isEmpty);
    }

    internal IReadOnlyList<HostOrdinaryHarvestOutputEvidence> ReadOrdinaryHarvestOutputs(string transactionId)
    {
        var entry=Load();
        var outputs=entry==null?null:HistoryOf(entry).Append(entry)
            .SingleOrDefault(item=>item.Intent.Core.Id==transactionId)?.OrdinaryHarvestOutputs;
        return outputs==null?Array.Empty<HostOrdinaryHarvestOutputEvidence>():
            Array.AsReadOnly(outputs.ToArray());
    }

    /// <summary>仅在正常 Saving 预检通过后暂存本次保存标记；不以普通物品长期停留原槽为条件。</summary>
    internal bool TryStageOrdinarySaveConfirmation(string checkpoint,string confirmation)
    {
        var entry=Load();
        if(entry==null||!HasOrdinaryOutputs(entry)||
            !Guid.TryParseExact(confirmation,"N",out _)||
            !MatchesCheckpoint(checkpoint,entry,HistoryOf(entry)))return false;
        Persist(entry with {OrdinarySaveConfirmation=new(CheckpointFingerprint(checkpoint),confirmation)});
        return true;
    }

    /// <summary>验证来自真实保存或加载主存档的标记；不以日志内的标记单独证明持久化。</summary>
    internal bool MatchesOrdinarySaveConfirmation(string checkpoint,string? confirmation)
    {
        var entry=Load();
        return entry!=null&&HasOrdinaryOutputs(entry)&&
            entry.OrdinarySaveConfirmation is { } proof&&
            proof.Confirmation==confirmation&&
            proof.CheckpointFingerprint==CheckpointFingerprint(checkpoint)&&
            MatchesCheckpoint(checkpoint,entry,HistoryOf(entry));
    }

    /// <summary>在写入游戏 Crop 标记或修改 Crop 前，先将完整前态快照持久化到联合恢复日志。</summary>
    internal bool RecordHarvestMutationEvidence(string transactionId,string markerRaw,
        string locationName,int tileX,int tileY,bool regrows)
    {
        var entry=Load();
        if(entry==null||entry.Intent.Core.Id!=transactionId||
            entry.State!=InventoryApplyState.Unknown||entry.CoreCompleted||
            entry.HarvestMutation!=null)return false;
        var evidence=new HostHarvestMutationEvidence(transactionId,markerRaw,
            locationName,tileX,tileY,regrows);
        if(!IsValidHarvestMutationEvidence(evidence,entry.Intent))return false;
        Persist(entry with {HarvestMutation=evidence});
        return true;
    }

    internal HostHarvestMutationEvidence? GetHarvestMutationEvidence(string transactionId)
    {
        var entry=Load();
        if(entry==null)return null;
        return HistoryOf(entry).Append(entry)
            .SingleOrDefault(item=>item.Intent.Core.Id==transactionId)?.HarvestMutation;
    }

    /// <summary>读取指定历史事务的野生采集恢复证据；非野生事务或无效载荷返回 false。</summary>
    internal bool TryReadWildForagePickupEvidence(int index,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HostWildForagePickupEvidence? evidence)
    {
        evidence=null;
        var entry=Load();
        if(entry==null)return false;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        if(index<0||index>=chain.Length)return false;
        return HostWildForagePickupEvidenceCodec.TryReadFromIntent(chain[index].Intent,out evidence)&&evidence!=null;
    }

    /// <summary>读取指定历史索引的特殊订单奖励恢复证据；无效载荷返回 false。</summary>
    internal bool TryReadSpecialOrderRewardEvidence(int index,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HostSpecialOrderRewardEvidence? evidence)
    {
        evidence=null;
        var entry=Load();
        if(entry==null)return false;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        if(index<0||index>=chain.Length)return false;
        return HostSpecialOrderRewardEvidenceCodec.TryReadFromIntent(chain[index].Intent,out evidence)&&evidence!=null;
    }

    /// <summary>读取指定历史索引的邮件附件恢复证据；无效载荷返回 false。</summary>
    internal bool TryReadMailAttachmentEvidence(int index,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HostMailAttachmentEvidence? evidence)
    {
        evidence=null;
        var entry=Load();
        if(entry==null)return false;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        if(index<0||index>=chain.Length)return false;
        return HostMailAttachmentEvidenceCodec.TryReadFromIntent(chain[index].Intent,out evidence)&&evidence!=null;
    }

    /// <summary>按事务顺序读取同一次日志快照中的实体证明及提交状态；不代表实体已持久化。</summary>
    internal IReadOnlyList<HostTransactionHistoryEvidence> ReadHistoryEvidence()
    {
        var entry=Load();
        return entry==null?Array.Empty<HostTransactionHistoryEvidence>():ReadHistoryEvidence(entry);
    }

    private static IReadOnlyList<HostTransactionHistoryEvidence> ReadHistoryEvidence(Entry entry)
        =>Array.AsReadOnly(HistoryOf(entry).Append(entry).Select((item,index)=>
            new HostTransactionHistoryEvidence(index,item.Intent.Core.Id,
                item.Intent.Core.ExpectedRevision,item.State,item.CoreCompleted,
                item.HarvestMutation,item.PlantingMutation,IsFounderInventoryOnly(item),
                ReadCommittedRemoval(item),ReadGroundRemoval(item),
                item.HarvestMutation==null&&item.PlantingMutation==null&&IsBatchInventoryOnly(item.Intent))).ToArray());

    // 仅白名单化生产始祖登记的实际事件与单背包槽/商店多槽计划；其他无 Crop 证明的条目仍未知。
    private static bool IsFounderInventoryOnly(Entry item)
    {
        if(item.HarvestMutation!=null||item.PlantingMutation!=null||
            item.Intent.Core.Events is not {Count:>0} events||
            events[0] is not {Type:"core.material.founder.registered"} founder||
            item.Intent.Inventory.AdapterId!="stardew.inventory"||
            item.Intent.Inventory.Changes is not {Count:>0} changes)
            return false;
        // UnifiedBinding 可同时包含玩家/箱内物品和田间植株，只走统一批次证据；
        // 不同时声明为 FounderInventoryOnly，避免与 InventoryOnlyBatch 同时为真而无法分类。
        if(IsUnifiedBindingInventoryOnly(item.Intent))return false;
        // 右键手势允许一个始祖事务产生多个基因型分组，且用地面掉落槽承载背包放不下的分组。
        if(HostShopDeferredEvidenceCodec.MentionsShopDeferred(events))
            return HostShopDeferredEvidenceCodec.TryReadFromIntent(item.Intent,out _);
        if(IsMissingFounderReconstruction(item.Intent))
            return item.BreedingMoney==null&&item.EngineeringResources==null&&item.OrdinaryHarvestOutputs==null;
        if(events.Count!=1||item.Intent.Core.Id.StartsWith("host.founder-reconstruction-transaction.",StringComparison.Ordinal))
            return false;
        // B8.2 自然采集物证据严格绑定完整单槽/多槽合并库存计划、品质/花色及实体移除证明。
        if(HostWildForagePickupEvidenceCodec.MentionsForagePickup(founder.Type,founder.Payload))
            return HostWildForagePickupEvidenceCodec.TryReadFromIntent(item.Intent,out _);
        // B8.1/R1-A 商店购买证据严格绑定完整单槽或多槽合并库存计划、金额/库存算术及可选花色。
        if(HostShopPurchaseEvidenceCodec.MentionsShopPurchase(founder.Type,founder.Payload))
            return HostShopPurchaseEvidenceCodec.TryReadFromIntent(item.Intent,out _);
        // B8.3 特殊订单对象奖励与确定性单物品邮件附件复用联合库存/恢复证明。
        if(HostSpecialOrderRewardEvidenceCodec.MentionsQuestReward(founder.Type,founder.Payload))
            return HostSpecialOrderRewardEvidenceCodec.TryReadFromIntent(item.Intent,out _);
        if(HostMailAttachmentEvidenceCodec.MentionsMailAttachment(founder.Type,founder.Payload))
            return HostMailAttachmentEvidenceCodec.TryReadFromIntent(item.Intent,out _);
        if(changes.Count!=1||changes[0] is not {Before:null,After:{ } after} change||
            change.OutputQuality!=null||change.OutputFlowerColor!=null||
            change.Address==null||change.Address.AdapterId!="stardew.inventory"||
            after.Address!=change.Address||after.MaterialId!=founder.SubjectId||after.Quantity<=0)
            return false;
        var address=change.Address;
        if(!IsCanonicalPlayerSlot(address))return false;
        try
        {
            using var payload=JsonDocument.Parse(founder.Payload);
            var data=payload.RootElement;
            return JsonSerializer.Deserialize<InventoryAddress>(data.GetProperty("Address").GetRawText())==address&&
                data.GetProperty("Quantity").GetInt32()==after.Quantity&&
                !string.IsNullOrWhiteSpace(data.GetProperty("SpeciesId").GetString())&&
                !string.IsNullOrWhiteSpace(data.GetProperty("PhysicalFingerprint").GetString());
        }
        catch{return false;}
    }

    /// <summary>多槽补登记仅承认带显式重建标记、全量一一匹配的单玩家背包及普通持久箱子始祖事件与计划。</summary>
    internal static bool IsMissingFounderReconstruction(JointInventoryIntent intent)
    {
        if(intent?.Core?.Events is not {Count:>0} events||
            intent.Inventory is not { } plan||string.IsNullOrWhiteSpace(plan.TransactionId)||
            plan.TransactionId!=intent.Core.Id||
            !plan.TransactionId.StartsWith("host.founder-reconstruction-transaction.",StringComparison.Ordinal)||
            plan.AdapterId!="stardew.inventory"||plan.Changes==null||plan.Changes.Count!=events.Count)
            return false;
        var addresses=new HashSet<InventoryAddress>();
        var ids=new HashSet<string>(StringComparer.Ordinal);
        string? playerContainer=null;
        for(int i=0;i<events.Count;i++)
        {
            var evt=events[i];
            var change=plan.Changes[i];
            if(evt is not {Type:"core.material.founder.registered"}||
                !HostFounderBootstrapPlanner.IsCanonicalFounderId(evt.SubjectId)||!ids.Add(evt.SubjectId)||
                change is not {Before:null,After:{ } after}||
                change.OutputQuality!=null||change.OutputFlowerColor!=null||
                change.Address==null||
                (!IsCanonicalPlayerSlot(change.Address)&&
                    !HostInventoryAddressEvidence.TryChestSlot(change.Address,out _,out _,out _,out _))||
                !addresses.Add(change.Address)||after.Address!=change.Address||
                after.MaterialId!=evt.SubjectId||after.Quantity<=0||
                HostWildForagePickupEvidenceCodec.MentionsForagePickup(evt.Type,evt.Payload)||
                HostShopPurchaseEvidenceCodec.MentionsShopPurchase(evt.Type,evt.Payload)||
                HostShopDeferredEvidenceCodec.MentionsShopDeferred(evt.Type,evt.Payload)||
                HostSpecialOrderRewardEvidenceCodec.MentionsQuestReward(evt.Type,evt.Payload)||
                HostMailAttachmentEvidenceCodec.MentionsMailAttachment(evt.Type,evt.Payload))
                return false;
            if(IsCanonicalPlayerSlot(change.Address))
            {
                playerContainer??=change.Address.ContainerId;
                if(playerContainer!=change.Address.ContainerId)return false;
            }
            try
            {
                using var payload=JsonDocument.Parse(evt.Payload);
                var data=payload.RootElement;
                if(data.GetProperty("MissingFounderReconstruction").ValueKind!=JsonValueKind.True||
                    JsonSerializer.Deserialize<InventoryAddress>(data.GetProperty("Address").GetRawText())!=change.Address||
                    data.GetProperty("Quantity").GetInt32()!=after.Quantity||
                    string.IsNullOrWhiteSpace(data.GetProperty("SpeciesId").GetString())||
                    string.IsNullOrWhiteSpace(data.GetProperty("PhysicalFingerprint").GetString()))
                    return false;
            }
            catch{return false;}
        }
        return true;
    }

    /// <summary>One exact, source-independent registration batch. No physical removals or new game outputs.</summary>
    internal static bool IsUnifiedBindingInventoryOnly(JointInventoryIntent intent)
    {
        if(intent?.Core?.Events is not {Count:>0} events||
            intent.Inventory is not { } plan||plan.AdapterId!="stardew.inventory"||
            intent.Core.Id!=plan.TransactionId||
            !plan.TransactionId.StartsWith(HostFounderCandidateSelection.UnifiedTransactionPrefix,StringComparison.Ordinal)||
            plan.Changes is not {Count:>0} changes||changes.Count!=events.Count)return false;
        var addresses=new HashSet<InventoryAddress>();
        var ids=new HashSet<string>(StringComparer.Ordinal);
        string? save=null,player=null;
        try
        {
            for(int i=0;i<changes.Count;i++)
            {
                var change=changes[i];
                var evt=events[i];
                if(change is not {Before:null,After:{ } after}||
                    change.Address==null||after.Address!=change.Address||after.Quantity<=0||
                    change.OutputQuality!=null||change.OutputFlowerColor!=null||
                    !addresses.Add(change.Address)||!ids.Add(after.MaterialId)||
                    evt.SubjectId!=after.MaterialId)return false;
                using var payload=JsonDocument.Parse(evt.Payload);
                var data=payload.RootElement;
                string? saveId=data.GetProperty("SaveId").GetString();
                string? objectId=data.GetProperty("QualifiedItemId").GetString();
                if(data.GetProperty("UnifiedBinding").ValueKind!=JsonValueKind.True||
                    string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(objectId)||
                    string.IsNullOrWhiteSpace(data.GetProperty("SpeciesId").GetString())||
                    string.IsNullOrWhiteSpace(data.GetProperty("PhysicalFingerprint").GetString())||
                    JsonSerializer.Deserialize<InventoryAddress>(data.GetProperty("Address").GetRawText())!=change.Address||
                    data.GetProperty("Quantity").GetInt32()!=after.Quantity)return false;
                save??=saveId;
                if(save!=saveId)return false;
                bool inherited=data.GetProperty("Inherited").GetBoolean();
                bool plant=data.GetProperty("BindingKind").GetString()=="plant";
                if(plant)
                {
                    if(inherited||after.Quantity!=1||
                        !HostPlantSlotAddress.TryParse(change.Address,out _,out _,out _)||
                        !HostFounderCandidateSelection.TryGetAdoptedPlantTransaction(after.MaterialId,out var tx)||
                        tx!=plan.TransactionId)return false;
                }
                else
                {
                    if(data.GetProperty("BindingKind").GetString()!="item"||
                        !objectId.StartsWith("(O)",StringComparison.Ordinal)||
                        !(IsCanonicalPlayerSlot(change.Address)||
                          HostInventoryAddressEvidence.TryChestSlot(change.Address,out _,out _,out _,out _)))return false;
                    if(IsCanonicalPlayerSlot(change.Address))
                    {
                        player??=change.Address.ContainerId;
                        if(player!=change.Address.ContainerId)return false;
                    }
                }
                if(inherited)
                {
                    if(evt.Type!="core.material.harvest.supplement.registered"||
                        !after.MaterialId.StartsWith("host.harvest-supplement-material.",StringComparison.Ordinal)||
                        string.IsNullOrWhiteSpace(data.GetProperty("ParentId").GetString())||
                        data.GetProperty("ParentId").GetString()==after.MaterialId||
                        data.GetProperty("Cycle").GetInt64()<0)return false;
                }
                else if(evt.Type!="core.material.founder.registered"||
                    (!plant&&!after.MaterialId.StartsWith("host.founder-material.",StringComparison.Ordinal))||
                    data.GetProperty("ParentId").ValueKind!=JsonValueKind.Null||
                    data.GetProperty("Cycle").ValueKind!=JsonValueKind.Null)return false;
            }
            return true;
        }
        catch{return false;}
    }

    internal static bool HasAdoptedPlantReceipt(ICoreTransactionStore store,string saveId,string materialId,
        InventoryAddress address,string speciesId,string seedId)
    {
        if(!HostFounderCandidateSelection.TryGetAdoptedPlantTransaction(materialId,out var tx)||
            store.Find(tx) is not { } receipt)return false;
        var matches=receipt.Events.Where(evt=>evt.SubjectId==materialId).ToArray();
        if(matches.Length!=1||matches[0].Type!="core.material.founder.registered")return false;
        try
        {
            using var payload=JsonDocument.Parse(matches[0].Payload);
            var data=payload.RootElement;
            return data.GetProperty("UnifiedBinding").ValueKind==JsonValueKind.True&&
                data.GetProperty("BindingKind").GetString()=="plant"&&
                data.GetProperty("SaveId").GetString()==saveId&&
                data.GetProperty("SpeciesId").GetString()==speciesId&&
                data.GetProperty("QualifiedItemId").GetString()==seedId&&
                data.GetProperty("Quantity").GetInt32()==1&&
                data.GetProperty("Inherited").ValueKind==JsonValueKind.False&&
                !string.IsNullOrWhiteSpace(data.GetProperty("PhysicalFingerprint").GetString())&&
                JsonSerializer.Deserialize<InventoryAddress>(data.GetProperty("Address").GetRawText())==address;
        }
        catch{return false;}
    }

    /// <summary>Supplemental harvest registration is inventory-only, never another Crop mutation.
    /// Accept only complete one-to-one player-slot evidence with the exact serialized plan.</summary>
    internal static bool IsHarvestSupplementInventoryOnly(JointInventoryIntent intent)
    {
        if(intent?.Core?.Events is not {Count:1} events||
            events[0] is not {Type:"core.material.harvest.supplement.registered"} evt||
            intent.Inventory is not { } plan||plan.AdapterId!="stardew.inventory"||
            intent.Core.Id!=plan.TransactionId||evt.SubjectId!=plan.TransactionId||
            !plan.TransactionId.StartsWith("host.harvest-supplement-transaction.",StringComparison.Ordinal)||
            plan.Changes is not {Count:>0} changes)return false;
        try
        {
            using var document=JsonDocument.Parse(evt.Payload);
            var data=document.RootElement;
            var recorded=JsonSerializer.Deserialize<GeneticInventoryPlan>(data.GetProperty("Plan").GetRawText());
            if(recorded==null||recorded.TransactionId!=plan.TransactionId||
                recorded.AdapterId!=plan.AdapterId||recorded.ExpectedRevision!=plan.ExpectedRevision||
                !recorded.Changes.SequenceEqual(changes))return false;
            var entries=data.GetProperty("Entries");
            if(entries.ValueKind!=JsonValueKind.Array||entries.GetArrayLength()!=changes.Count)return false;
            var addresses=new HashSet<InventoryAddress>();
            var ids=new HashSet<string>(StringComparer.Ordinal);
            string? player=null;
            string? save=null;
            for(int i=0;i<changes.Count;i++)
            {
                var change=changes[i];
                var entry=entries[i];
                if(change is not {Before:null,After:{ } after}||
                    change.Address==null||!IsCanonicalPlayerSlot(change.Address)||
                    after.Address!=change.Address||after.Quantity<=0||
                    change.OutputQuality!=null||change.OutputFlowerColor!=null||
                    !addresses.Add(change.Address)||!ids.Add(after.MaterialId)||
                    string.IsNullOrWhiteSpace(after.MaterialId)||
                    !after.MaterialId.StartsWith("host.harvest-supplement-material.",StringComparison.Ordinal)||
                    JsonSerializer.Deserialize<InventoryAddress>(entry.GetProperty("Address").GetRawText())!=change.Address||
                    entry.GetProperty("MaterialId").GetString()!=after.MaterialId||
                    entry.GetProperty("Quantity").GetInt32()!=after.Quantity||
                    string.IsNullOrWhiteSpace(entry.GetProperty("PhysicalFingerprint").GetString())||
                    string.IsNullOrWhiteSpace(entry.GetProperty("SpeciesId").GetString())||
                    string.IsNullOrWhiteSpace(entry.GetProperty("ParentId").GetString())||
                    entry.GetProperty("ParentId").GetString()==after.MaterialId||
                    entry.GetProperty("Cycle").GetInt64()<0||
                    entry.GetProperty("QualifiedItemId").GetString()?.StartsWith("(O)",StringComparison.Ordinal)!=true||
                    entry.GetProperty("Inherited").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                    return false;
                string? saveId=entry.GetProperty("SaveId").GetString();
                if(string.IsNullOrWhiteSpace(saveId))return false;
                player??=change.Address.ContainerId;
                save??=saveId;
                if(player!=change.Address.ContainerId||save!=saveId)return false;
            }
            return true;
        }
        catch{return false;}
    }

    /// <summary>只承认把无绑定实体重新指向已提交回执所证明的既有活跃材料的最小计划。</summary>
    internal static bool IsBindingRecoveryInventoryOnly(JointInventoryIntent intent)
    {
        if(intent?.Core?.Events is not {Count:>0} events||
            intent.Inventory is not { } plan||plan.AdapterId!="stardew.inventory"||
            intent.Core.Id!=plan.TransactionId||
            !plan.TransactionId.StartsWith("host.binding-recovery-transaction.",StringComparison.Ordinal)||
            plan.Changes is not {Count:>0} changes||changes.Count!=events.Count)return false;
        var addresses=new HashSet<InventoryAddress>();
        var ids=new HashSet<string>(StringComparer.Ordinal);
        try
        {
            for(int i=0;i<changes.Count;i++)
            {
                var change=changes[i];
                var evt=events[i];
                if(change is not {Before:null,After:{ } after}||change.Address==null||
                    after.Address!=change.Address||after.Quantity<=0||
                    change.OutputQuality!=null||change.OutputFlowerColor!=null||
                    !addresses.Add(change.Address)||!ids.Add(after.MaterialId)||
                    evt==null||evt.Type!="core.material.binding.recovered"||
                    evt.SubjectId!=after.MaterialId||string.IsNullOrWhiteSpace(evt.Payload))
                    return false;
                bool plant=HostPlantSlotAddress.TryParse(change.Address,out _,out _,out _);
                if(!plant&&!IsCanonicalPlayerSlot(change.Address)&&
                    !HostInventoryAddressEvidence.TryChestSlot(change.Address,out _,out _,out _,out _)&&
                    !HostInventoryAddressEvidence.TryChestSlot(change.Address,out _,out _,out _,out _,true))
                    return false;
                using var payload=JsonDocument.Parse(evt.Payload);
                var data=payload.RootElement;
                string? saveId=data.GetProperty("SaveId").GetString();
                string? speciesId=data.GetProperty("SpeciesId").GetString();
                string? fingerprint=data.GetProperty("PhysicalFingerprint").GetString();
                string? objectId=data.GetProperty("QualifiedItemId").GetString();
                string? receiptId=data.GetProperty("SourceReceiptId").GetString();
                if(data.GetProperty("BindingRecovered").ValueKind!=JsonValueKind.True||
                    string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(speciesId)||
                    string.IsNullOrWhiteSpace(fingerprint)||string.IsNullOrWhiteSpace(objectId)||
                    string.IsNullOrWhiteSpace(receiptId)||
                    data.GetProperty("BindingKind").GetString()!=(plant?"plant":"item")||
                    JsonSerializer.Deserialize<InventoryAddress>(data.GetProperty("Address").GetRawText())!=change.Address||
                    data.GetProperty("Quantity").GetInt32()!=after.Quantity||
                    (plant&&after.Quantity!=1))return false;
            }
            return true;
        }
        catch(JsonException){return false;}
        catch(InvalidOperationException){return false;}
        catch(KeyNotFoundException){return false;}
        catch(ArgumentException){return false;}
    }

    /// <summary>仅承认事件载荷与规范批次计划完全相同的受支持宿主库存事务。</summary>
    internal static bool IsBatchInventoryOnly(JointInventoryIntent intent)
    {
        if(IsUnifiedBindingInventoryOnly(intent)||IsBindingRecoveryInventoryOnly(intent)||
            IsHarvestSupplementInventoryOnly(intent))return true;
        if(HostGeneBankIntentValidation.IsGeneBankInventoryOnly(intent))return true;
        if(HostBreedingIntentValidation.IsBreedingInventoryOnly(intent))return true;
        if(HostEngineeringIntentValidation.IsEngineeringInventoryOnly(intent))return true;
        if(HostGameteIntentValidation.IsGameteEngineeringInventoryOnly(intent))return true;
        if(intent?.Core?.Events is not {Count:1} events||events[0] is not { } evt||
            intent.Inventory is not { } plan||
            plan.AdapterId!="stardew.inventory"||plan.TransactionId!=intent.Core.Id)return false;
        if(evt.Type is "core.batch.consume" or "core.material.destroyed")
            return IsPlayerConsumption(intent,evt,plan);
        if(evt.Type=="core.propagation.clonal")
            return IsClonalProduction(intent,evt,plan);
        if(evt.Type=="core.batch.merge_incoming")
            return IsIncomingMerge(evt,plan);
        if(evt.Type is not ("core.batch.split" or "core.batch.merge")||plan.Changes is not {Count:2})
            return false;
        var source=plan.Changes[0];var target=plan.Changes[1];
        if(source?.Before==null||target?.After==null||source.Address==null||target.Address==null)
            return false;
        bool sourceGround=HostGroundSlotAddress.TryParse(source.Address,out _,out _);
        if((!IsCanonicalBatchSlot(source.Address)&&!sourceGround)||!IsCanonicalBatchSlot(target.Address)||
            sourceGround&&!IsCanonicalPlayerSlot(target.Address,true)||
            (!IsCanonicalPlayerSlot(source.Address,true)&&!IsCanonicalPlayerSlot(target.Address,true))||
            (IsCanonicalPlayerSlot(source.Address,true)&&IsCanonicalPlayerSlot(target.Address,true)&&
                source.Address.ContainerId!=target.Address.ContainerId)||
            evt.SubjectId!=target.After.MaterialId)return false;
        try
        {
            using var payload=JsonDocument.Parse(evt.Payload);
            var data=payload.RootElement;
            var recorded=JsonSerializer.Deserialize<GeneticInventoryPlan>(data.GetProperty("plan").GetRawText());
            if(recorded==null||recorded.TransactionId!=plan.TransactionId||recorded.AdapterId!=plan.AdapterId||
                recorded.ExpectedRevision!=plan.ExpectedRevision||!recorded.Changes.SequenceEqual(plan.Changes))
                return false;
            var before=new GeneticInventorySnapshot(plan.AdapterId,plan.ExpectedRevision,
                plan.Changes.Select(c=>c.Before).OfType<GeneticInventorySlot>().ToArray());
            int maximum=data.GetProperty("maximumStack").GetInt32();
            if(maximum<=0||plan.Changes.Any(c=>c.After!=null&&c.After.Quantity>maximum))return false;
            GeneticInventoryPlan? canonical;
            if(evt.Type=="core.batch.split")
            {
                if(data.TryGetProperty("mergeQuantity",out var merged)&&merged.ValueKind!=JsonValueKind.Null)return false;
                canonical=BatchInventoryPlan.Split(plan.TransactionId,before,source.Address,target.Address,
                    evt.SubjectId,data.GetProperty("splitQuantity").GetInt32());
            }
            else
            {
                if(data.GetProperty("splitQuantity").ValueKind!=JsonValueKind.Null)return false;
                int quantity=data.TryGetProperty("mergeQuantity",out var actual)?actual.GetInt32():source.Before.Quantity;
                canonical=BatchInventoryPlan.Merge(plan.TransactionId,before,source.Address,target.Address,
                    evt.SubjectId,maximum,quantity);
            }
            return canonical!=null&&canonical.Changes.SequenceEqual(plan.Changes);
        }
        catch{return false;}
    }

    private static bool IsIncomingMerge(GeneticEventDraft evt,GeneticInventoryPlan plan)
    {
        if(plan.Changes is not {Count:1} changes||string.IsNullOrWhiteSpace(evt.Payload)||
            string.IsNullOrWhiteSpace(evt.SubjectId))return false;
        var change=changes[0];
        if(change?.Before==null||change.After==null||change.Address==null||
            change.Before.Address!=change.Address||change.After.Address!=change.Address||
            !IsCanonicalPlayerSlot(change.Address,true)||
            string.IsNullOrWhiteSpace(change.Before.MaterialId)||change.Before.Quantity<=0||
            string.IsNullOrWhiteSpace(change.After.MaterialId)||
            change.After.MaterialId!=evt.SubjectId||
            change.Before.MaterialId==change.After.MaterialId||
            change.OutputQuality!=null||change.OutputFlowerColor!=null)return false;
        try
        {
            using var document=JsonDocument.Parse(evt.Payload);
            var data=document.RootElement;
            var recorded=JsonSerializer.Deserialize<GeneticInventoryPlan>(data.GetProperty("plan").GetRawText());
            if(recorded==null||recorded.TransactionId!=plan.TransactionId||
                recorded.AdapterId!=plan.AdapterId||recorded.ExpectedRevision!=plan.ExpectedRevision||
                recorded.Changes==null||!recorded.Changes.SequenceEqual(plan.Changes))return false;
            string? incoming=data.TryGetProperty("incomingMaterialId",out var incomingElement)&&
                incomingElement.ValueKind==JsonValueKind.String?incomingElement.GetString():null;
            string? target=data.TryGetProperty("targetMaterialId",out var targetElement)&&
                targetElement.ValueKind==JsonValueKind.String?targetElement.GetString():null;
            string? mixed=data.TryGetProperty("mixedFamilyId",out var mixedElement)&&
                mixedElement.ValueKind==JsonValueKind.String?mixedElement.GetString():null;
            int quantity=data.TryGetProperty("quantity",out var quantityElement)&&
                quantityElement.ValueKind==JsonValueKind.Number?quantityElement.GetInt32():0;
            int maximum=data.TryGetProperty("maximumStack",out var maximumElement)&&
                maximumElement.ValueKind==JsonValueKind.Number?maximumElement.GetInt32():0;
            return !string.IsNullOrWhiteSpace(incoming)&&!string.IsNullOrWhiteSpace(target)&&
                !string.IsNullOrWhiteSpace(mixed)&&incoming!=target&&incoming!=change.After.MaterialId&&
                target==change.Before.MaterialId&&quantity>0&&maximum>0&&
                change.After.Quantity==change.Before.Quantity+quantity&&
                change.After.Quantity<=maximum;
        }
        catch{return false;}
    }

    private static bool IsPlayerConsumption(JointInventoryIntent intent,GeneticEventDraft evt,
        GeneticInventoryPlan plan)
    {
        if(plan.Changes is not {Count:1}||plan.Changes[0] is not {Before:{ } before} change||
            change.Address==null||!IsCanonicalBatchSlot(change.Address)||
            before.Address!=change.Address||before.MaterialId!=evt.SubjectId||
            before.Quantity<=0||change.OutputQuality!=null||change.OutputFlowerColor!=null)return false;
        try
        {
            using var payload=JsonDocument.Parse(evt.Payload);
            var data=payload.RootElement;
            var recorded=JsonSerializer.Deserialize<GeneticInventoryPlan>(data.GetProperty("plan").GetRawText());
            if(recorded==null||recorded.TransactionId!=intent.Core.Id||recorded.AdapterId!=plan.AdapterId||
                recorded.ExpectedRevision!=plan.ExpectedRevision||!recorded.Changes.SequenceEqual(plan.Changes))
                return false;
            string? reason=data.GetProperty("reason").GetString();
            if(evt.Type=="core.material.destroyed")
                return IsCanonicalPlayerSlot(change.Address,true)&&reason=="player-trash"&&change.After==null&&
                    data.GetProperty("adapterId").GetString()=="stardew"&&
                    !string.IsNullOrWhiteSpace(data.GetProperty("objectId").GetString());
            if(reason is not ("sale" or "food" or "gift" or "shipping" or "buyback-expired" or "processing" or "commission" or "quest"))return false;
            if(reason=="shipping"&&!HostInventoryAddressEvidence.TryChestSlot(change.Address,out _,out _,out _,out _,true)&&
                !(HostInventoryAddressEvidence.TryStockSlot(change.Address,out var kind,out _,out _)&&kind=="shipping"))
                return false;
            if(reason=="buyback-expired"&&!(HostInventoryAddressEvidence.TryStockSlot(change.Address,
                out var stockKind,out _,out _)&&stockKind=="shop-buyback"))return false;
            if(reason is ("sale" or "food" or "gift" or "processing" or "commission" or "quest")&&
                !IsCanonicalPlayerSlot(change.Address,true))return false;
            int quantity=data.GetProperty("quantity").GetInt32();
            if(reason is ("shipping" or "buyback-expired")&&quantity!=before.Quantity)return false;
            var baseline=new GeneticInventorySnapshot(plan.AdapterId,plan.ExpectedRevision,new[]{before});
            var expected=BatchInventoryPlan.Consume(plan.TransactionId,baseline,change.Address,quantity);
            return expected!=null&&expected.Changes.SequenceEqual(plan.Changes);
        }
        catch{return false;}
    }

    private static bool IsClonalProduction(JointInventoryIntent intent,GeneticEventDraft evt,
        GeneticInventoryPlan plan)
    {
        if(plan.Changes is not {Count:2}||string.IsNullOrWhiteSpace(evt.SubjectId))return false;
        var source=plan.Changes[0];var output=plan.Changes[1];
        if(source?.Before is not { } before||source.Address==null||output==null||output.Before!=null||
            output.After is not { } after||output.Address==null||
            before.Address!=source.Address||before.MaterialId==after.MaterialId||
            after.Address!=output.Address||after.MaterialId!=evt.SubjectId||
            !IsCanonicalBatchSlot(source.Address)||!IsCanonicalBatchSlot(output.Address))
            return false;
        if(source.After!=null&&
            (source.After.Address!=source.Address||source.After.MaterialId!=before.MaterialId||
             source.After.Quantity<=0||source.After.Quantity>=before.Quantity))return false;
        try
        {
            using var payload=JsonDocument.Parse(evt.Payload);
            var data=payload.RootElement;
            var recorded=JsonSerializer.Deserialize<GeneticInventoryPlan>(data.GetProperty("plan").GetRawText());
            int consumed=data.GetProperty("consumedQuantity").GetInt32();
            int produced=data.GetProperty("outputQuantity").GetInt32();
            int quality=data.GetProperty("quality").GetInt32();
            return recorded!=null&&recorded.TransactionId==plan.TransactionId&&
                recorded.AdapterId==plan.AdapterId&&recorded.ExpectedRevision==plan.ExpectedRevision&&
                recorded.Changes.SequenceEqual(plan.Changes)&&
                consumed==before.Quantity-(source.After?.Quantity??0)&&consumed>0&&
                produced==after.Quantity&&produced>0&&quality is 0 or 1 or 2 or 4&&
                output.OutputQuality==quality&&source.OutputQuality==null&&
                source.OutputFlowerColor==null&&output.OutputFlowerColor==null&&
                !string.IsNullOrWhiteSpace(data.GetProperty("ruleId").GetString())&&
                !string.IsNullOrWhiteSpace(data.GetProperty("adapterId").GetString());
        }
        catch{return false;}
    }

    // 全量物理转移不会改变 Core；只在最终/旧存档材料对账中承认已核实的持久箱子地址。
    // 规范批次计划允许已接入容器，历史实体补偿仍不授权任意跨容器重建。
    private static bool IsPersistentMovableSlot(InventoryAddress address,string player)
        =>(IsCanonicalPlayerSlot(address)&&address.ContainerId==player)||
            HostInventoryAddressEvidence.IsPersistentStorage(address)||
            HostGeneBankAddress.IsCanonical(address)||HostBreedingAddress.IsCanonical(address);

    private static bool IsCanonicalBatchSlot(InventoryAddress address)
        =>IsCanonicalPlayerSlot(address,true)||
            HostInventoryAddressEvidence.TryChestSlot(address,out _,out _,out _,out _)||
            HostInventoryAddressEvidence.TryChestSlot(address,out _,out _,out _,out _,true)||
            HostInventoryAddressEvidence.TryMachineSlot(address,out _,out _,out _)||
            HostInventoryAddressEvidence.TryStockSlot(address,out _,out _,out _)||
            HostGeneBankAddress.IsCanonical(address)||HostBreedingAddress.IsCanonical(address);

    private static bool IsTransientStock(InventoryAddress address)
        =>HostInventoryAddressEvidence.TryStockSlot(address,out var kind,out _,out _)&&
            kind is ("shipping" or "shop-buyback");

    private static bool IsAuthorizedBatchSlot(InventoryAddress address,string player)
        =>(IsCanonicalBatchSlot(address)||HostGroundSlotAddress.TryParse(address,out _,out _))&&
            (!IsCanonicalPlayerSlot(address,true)||address.ContainerId==player)&&
            (!HostInventoryAddressEvidence.TryStockSlot(address,out var kind,out var owner,out _)||
                kind!="shipping"||player=="player:"+owner);

    private static bool IsCanonicalPlayerSlot(InventoryAddress address,bool allowCursor=false)
        =>address.AdapterId=="stardew.inventory"&&address.ContainerId!=null&&
            address.ContainerId.StartsWith("player:",StringComparison.Ordinal)&&
            long.TryParse(address.ContainerId["player:".Length..],System.Globalization.NumberStyles.Integer,
                System.Globalization.CultureInfo.InvariantCulture,out long playerId)&&
            address.ContainerId=="player:"+playerId.ToString(System.Globalization.CultureInfo.InvariantCulture)&&
            (allowCursor&&address.SlotId=="cursor"||
             int.TryParse(address.SlotId,System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,out int slot)&&slot>=0&&
             address.SlotId==slot.ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static HostPlantRemovalHistoryEvidence? ReadCommittedRemoval(Entry item)
    {
        // 仅已提交的删除事务才能利用最终空地块；没有持久前态证明时不授权补偿。
        if(!item.CoreCompleted||item.State!=InventoryApplyState.Applied||
            item.HarvestMutation!=null||item.PlantingMutation!=null||
            item.Intent.Core.Events is not {Count:1} events||
            events[0] is not {Type:"core.plant.removal"} removal||
            item.Intent.Inventory.Changes is not {Count:1} changes||
            changes[0] is not {Before:{ } before,After:null} change||
            !HostPlantSlotAddress.TryParse(change.Address,out _,out _,out _)||
            item.Intent.Inventory.AdapterId!=change.Address.AdapterId||
            before.Address!=change.Address||before.MaterialId!=removal.SubjectId||before.Quantity!=1||
            change.OutputQuality!=null||change.OutputFlowerColor!=null)
            return null;
        try
        {
            using var payload=JsonDocument.Parse(removal.Payload);
            var data=payload.RootElement;
            var plan=JsonSerializer.Deserialize<GeneticInventoryPlan>(data.GetProperty("plan").GetRawText());
            var reason=(PlantRemovalReason)data.GetProperty("reason").GetInt32();
            var plantObjectId=data.GetProperty("plantObjectId").GetString();
            if(plan==null||plan.TransactionId!=item.Intent.Core.Id||
                plan.AdapterId!=item.Intent.Inventory.AdapterId||
                plan.ExpectedRevision!=item.Intent.Inventory.ExpectedRevision||
                plan.Changes==null||!plan.Changes.SequenceEqual(changes)||
                data.GetProperty("adapterId").GetString()!="stardew"||
                string.IsNullOrWhiteSpace(plantObjectId)||
                reason is not (PlantRemovalReason.Death or PlantRemovalReason.Destruction))
                return null;
            return new(item.Intent.Core.Id,change.Address,before.MaterialId,plantObjectId,reason);
        }
        catch{return null;}
    }

    private static HostGroundRemovalHistoryEvidence? ReadGroundRemoval(Entry item)
    {
        if(!item.CoreCompleted||item.State!=InventoryApplyState.Applied||
            item.HarvestMutation!=null||item.PlantingMutation!=null||
            item.Intent.Core.Events is not {Count:1} events||
            events[0] is not {Type:"core.material.destroyed"} removal||
            item.Intent.Inventory.Changes is not {Count:1} changes||
            changes[0] is not {Before:{ } before,After:null} change||
            !HostGroundSlotAddress.TryParse(change.Address,out _,out var materialId)||
            before.Address!=change.Address||before.MaterialId!=materialId||
            before.MaterialId!=removal.SubjectId||before.Quantity<=0||
            change.OutputQuality!=null||change.OutputFlowerColor!=null)return null;
        try
        {
            using var payload=JsonDocument.Parse(removal.Payload);
            var data=payload.RootElement;
            var plan=JsonSerializer.Deserialize<GeneticInventoryPlan>(data.GetProperty("plan").GetRawText());
            var objectId=data.GetProperty("objectId").GetString();
            if(plan==null||plan.TransactionId!=item.Intent.Core.Id||
                plan.AdapterId!="stardew.inventory"||plan.AdapterId!=item.Intent.Inventory.AdapterId||
                plan.ExpectedRevision!=item.Intent.Inventory.ExpectedRevision||
                plan.Changes==null||!plan.Changes.SequenceEqual(changes)||
                data.GetProperty("adapterId").GetString()!="stardew"||
                data.GetProperty("reason").GetString()!="ground-expired"||
                string.IsNullOrWhiteSpace(objectId))return null;
            return new(change.Address,materialId,before.Quantity,objectId);
        }
        catch{return null;}
    }

    /// <summary>
    /// 统一判定尾链条目是否只改变库存/作物实体，且已有完整的 Core 会编写入证据。
    /// 外部经济、任务、邮件和商店渠道不在此自动前滚范围内；它们继续走各自的恢复证据路径。
    /// </summary>
    private bool IsRecoverableInventoryOrCropOnly(Entry item)
    {
        if(item==null||!item.CoreCompleted||item.State!=InventoryApplyState.Applied||
            item.BreedingMoney!=null||item.EngineeringResources!=null||item.OrdinaryHarvestOutputs!=null||
            (item.CoreOnlyAdvances?.Length??0)!=0)return false;
        var events=item.Intent?.Core?.Events;
        var intent=item.Intent;
        if(intent==null||events==null||events.Any(evt=>evt==null||
            HostWildForagePickupEvidenceCodec.MentionsForagePickup(evt.Type,evt.Payload)||
            HostShopPurchaseEvidenceCodec.MentionsShopPurchase(evt.Type,evt.Payload)||
            HostShopDeferredEvidenceCodec.MentionsShopDeferred(evt.Type,evt.Payload)||
            HostSpecialOrderRewardEvidenceCodec.MentionsQuestReward(evt.Type,evt.Payload)||
            HostMailAttachmentEvidenceCodec.MentionsMailAttachment(evt.Type,evt.Payload)))return false;
        if(item.PlantingMutation!=null)return ValidPlantingEvidence(item.PlantingMutation,intent);
        if(item.HarvestMutation!=null)return IsValidHarvestMutationEvidence(item.HarvestMutation,intent);
        if(ReadCommittedRemoval(item)!=null||ReadGroundRemoval(item)!=null)return true;
        return IsFounderInventoryOnly(item)||IsBatchInventoryOnly(intent);
    }

    private bool ValidPlantingEvidence(HostPlantingMutationEvidence proof,JointInventoryIntent intent)
    {
        if(proof.TransactionId!=intent.Core.Id||string.IsNullOrWhiteSpace(proof.PlantMaterialId)||
            string.IsNullOrWhiteSpace(proof.PlantObjectId)||!HostPlantSlotAddress.TryParse(proof.CropAddress,out _,out _,out _)||
            intent.Inventory.Changes==null||intent.Inventory.Changes.Count!=2)return false;
        if(proof.After!=null&&(!HarvestCropMutationMarkerCodec.IsValid(proof.After.Crop)||
            !proof.After.Crop.ModData.Any(x=>x.Key=="StardewGenetics.Host/material"&&
                x.Value==MaterialBindingCodec.Encode(new(1,saveId,proof.PlantMaterialId)))||
            proof.After.Crop.ModData.Any(x=>x.Key==HarvestCropMutationMarkerCodec.RemovalKey)))return false;
        var changes=intent.Inventory.Changes.Where(x=>x.Address==proof.CropAddress).ToArray();
        if(changes.Length!=1||changes[0].Before!=null||changes[0].After?.MaterialId!=proof.PlantMaterialId||
            changes[0].After?.Quantity!=1||changes[0].After?.Address!=proof.CropAddress)return false;
        var events=intent.Core.Events?.Where(x=>x.Type=="core.planting").ToArray();
        if(events?.Length!=1||events[0].SubjectId!=proof.PlantMaterialId)return false;
        try
        {
            using var payload=JsonDocument.Parse(events[0].Payload);
            return payload.RootElement.GetProperty("plantObjectId").GetString()==proof.PlantObjectId;
        }
        catch{return false;}
    }

    internal static bool ValidBreedingMoneyEvidence(HostBreedingMoneyEvidence? evidence,JointInventoryIntent intent)
    {
        if(evidence==null||intent?.Core==null||string.IsNullOrWhiteSpace(evidence.TransactionId)||
            evidence.TransactionId!=intent.Core.Id||evidence.MoneyBefore<0||evidence.MoneyAfter<0||
            evidence.MoneyBefore==evidence.MoneyAfter||intent.Core.Events is not {Count:1} events||
            events[0] is not {Type:"core.breeding.nursery" or "core.breeding.start"} evt||
            string.IsNullOrWhiteSpace(evt.Payload))
            return false;
        try
        {
            using var doc=JsonDocument.Parse(evt.Payload);
            var root=doc.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||
                !root.TryGetProperty("MoneyBefore",out var before)||before.ValueKind!=JsonValueKind.Number||
                !before.TryGetInt32(out int beforeValue)||beforeValue!=evidence.MoneyBefore||
                !root.TryGetProperty("MoneyAfter",out var after)||after.ValueKind!=JsonValueKind.Number||
                !after.TryGetInt32(out int afterValue)||afterValue!=evidence.MoneyAfter)return false;
            if(root.TryGetProperty("GoldCost",out var cost)&&cost.ValueKind!=JsonValueKind.Null)
            {
                if(cost.ValueKind!=JsonValueKind.Number||!cost.TryGetInt32(out int costValue)||
                    costValue<0||costValue!=beforeValue-afterValue)return false;
            }
            return true;
        }
        catch(JsonException){return false;}
        catch(InvalidOperationException){return false;}
    }

    internal bool RecordBreedingMoneyEvidence(string transactionId,int moneyBefore,int moneyAfter)
    {
        var entry=Load();
        if(entry==null||entry.Intent.Core.Id!=transactionId||entry.State!=InventoryApplyState.Unknown||
            entry.CoreCompleted||entry.BreedingMoney!=null)return false;
        var evidence=new HostBreedingMoneyEvidence(transactionId,moneyBefore,moneyAfter);
        if(!ValidBreedingMoneyEvidence(evidence,entry.Intent))return false;
        Persist(entry with {BreedingMoney=evidence});
        return true;
    }

    internal static bool ValidEngineeringResourceEvidence(HostEngineeringResourceEvidence? evidence,
        JointInventoryIntent intent)
    {
        if(evidence==null||intent?.Core==null||string.IsNullOrWhiteSpace(evidence.TransactionId)||
            evidence.TransactionId!=intent.Core.Id||evidence.MoneyBefore<0||evidence.MoneyAfter<0||
            evidence.MoneyAfter>evidence.MoneyBefore||evidence.PlainChanges==null||
            intent.Core.Events is not {Count:1} events||events[0] is not { } evt||
            evt.Type is not ("core.engineering.extract" or "core.engineering.edit" or
                HostGameteEvents.Engineering)||
            string.IsNullOrWhiteSpace(evt.Payload))
            return false;
        try
        {
            if(evt.Type==HostGameteEvents.Engineering)
            {
                var gamete=JsonSerializer.Deserialize<HostGameteEventPayload>(evt.Payload);
                return gamete!=null&&gamete.MoneyBefore==evidence.MoneyBefore&&
                    gamete.MoneyAfter==evidence.MoneyAfter&&
                    gamete.MoneyBefore-gamete.MoneyAfter==gamete.GoldCost&&
                    gamete.GoldCost>=0&&gamete.PlainChanges!=null&&gamete.PlainChanges.Count==0&&
                    evidence.PlainChanges.Count==0;
            }
            var payload=JsonSerializer.Deserialize<HostEngineeringEventPayload>(evt.Payload);
            if(payload==null||payload.MoneyBefore!=evidence.MoneyBefore||
                payload.MoneyAfter!=evidence.MoneyAfter||
                payload.MoneyBefore-payload.MoneyAfter!=payload.GoldCost||
                payload.BlankChanges==null||payload.BlankChanges.Count!=evidence.PlainChanges.Count)
                return false;
            for(int i=0;i<evidence.PlainChanges.Count;i++)
            {
                var actual=evidence.PlainChanges[i];var expected=payload.BlankChanges[i];
                if(actual==null||expected==null||actual.Address!=expected.Address||
                    actual.ItemId!=expected.ItemId||actual.BeforeQuantity!=expected.BeforeQuantity||
                    actual.AfterQuantity!=expected.AfterQuantity||
                    actual.BeforeFingerprint!=expected.BeforeFingerprint||
                    actual.AfterFingerprint!=expected.AfterFingerprint)return false;
            }
            return true;
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(InvalidOperationException){return false;}
    }

    internal bool RecordEngineeringResourceEvidence(string transactionId,int moneyBefore,int moneyAfter,
        IReadOnlyList<HostEngineeringPlainChange> plainChanges)
    {
        var entry=Load();
        if(entry==null||entry.Intent.Core.Id!=transactionId||
            entry.State!=InventoryApplyState.Unknown||entry.CoreCompleted||
            entry.EngineeringResources!=null)return false;
        var evidence=new HostEngineeringResourceEvidence(transactionId,moneyBefore,moneyAfter,
            Array.AsReadOnly((plainChanges??Array.Empty<HostEngineeringPlainChange>()).ToArray()));
        if(!ValidEngineeringResourceEvidence(evidence,entry.Intent))return false;
        Persist(entry with {EngineeringResources=evidence});
        return true;
    }

    internal bool HasEngineeringResourceEvidence
    {
        get
        {
            var entry=Load();
            return entry!=null&&(entry.EngineeringResources!=null||
                HistoryOf(entry).Any(item=>item.EngineeringResources!=null));
        }
    }

    internal HostEngineeringResourceEvidence? CurrentEngineeringResourceEvidence=>Load()?.EngineeringResources;

    internal bool HasBreedingMoneyEvidence
    {
        get
        {
            var entry=Load();
            if(entry==null)return false;
            return HistoryOf(entry).Append(entry).Any(item=>item.BreedingMoney!=null);
        }
    }

    internal HostBreedingMoneyEvidence? CurrentBreedingMoneyEvidence=>Load()?.BreedingMoney;

    /// <summary>读取当前日志尾项的 B8.1 商店购买恢复证据；非商店事务或无效载荷返回 null。</summary>
    internal HostShopPurchaseEvidence? CurrentShopPurchaseEvidence
    {
        get
        {
            var entry=Load();
            return entry!=null&&HostShopPurchaseEvidenceCodec.TryReadFromIntent(entry.Intent,out var evidence)
                ?evidence:null;
        }
    }

    /// <summary>日志链中是否包含任一商店购买证据（含历史项）。</summary>
    internal bool HasShopPurchaseEvidence
    {
        get
        {
            var entry=Load();
            if(entry==null)return false;
            return HistoryOf(entry).Append(entry).Any(item=>
                HostShopPurchaseEvidenceCodec.TryReadFromIntent(item.Intent,out _));
        }
    }

    /// <summary>
    /// 以已加载检查点边界读取边界之后（未持久化尾部）全部商店购买证据及其联合应用状态；
    /// 用于 R1-C 门禁区分正常旧存档边界（非 Unknown）与真正不确定/部分补偿失败（Unknown）。
    /// </summary>
    internal bool TryGetUnpersistedShopPurchaseStates(string saved,out int persistedBoundary,
        out IReadOnlyList<(HostShopPurchaseEvidence Evidence,InventoryApplyState State)> entries)
    {
        persistedBoundary=-1;
        entries=Array.Empty<(HostShopPurchaseEvidence,InventoryApplyState)>();
        var entry=Load();
        if(entry==null||!TryGetCheckpointBoundary(saved,entry,out int persisted,out _))return false;
        persistedBoundary=persisted;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        var list=new List<(HostShopPurchaseEvidence,InventoryApplyState)>();
        for(int i=persisted;i<chain.Length;i++)
            if(HostShopPurchaseEvidenceCodec.TryReadFromIntent(chain[i].Intent,out var current)&&current!=null)
                list.Add((current,chain[i].State));
        entries=Array.AsReadOnly(list.ToArray());
        return true;
    }

    /// <summary>
    /// 以已加载检查点边界定位第一条尚未持久化的商店购买证据；连续购买允许多条历史/尾部意图，
    /// 仅核对边界之后第一笔商店事务，不将尾项证据误用于更早存档边界。
    /// </summary>
    internal bool TryGetFirstUnpersistedShopPurchaseEvidence(string saved,out int persistedBoundary,
        out HostShopPurchaseEvidence? evidence)
    {
        evidence=null;
        if(!TryGetUnpersistedShopPurchaseStates(saved,out persistedBoundary,out var entries))return false;
        if(entries.Count>0)evidence=entries[0].Evidence;
        return true;
    }

    /// <summary>在调用原版种植前持久化空地块证据。</summary>
    internal bool RecordPlantingMutationEvidence(HostPlantingMutationEvidence proof)
    {
        var entry=Load();
        if(proof==null||entry==null||entry.State!=InventoryApplyState.Unknown||entry.CoreCompleted||
            entry.PlantingMutation!=null||entry.HarvestMutation!=null||proof.After!=null||
            !ValidPlantingEvidence(proof,entry.Intent))return false;
        Persist(entry with {PlantingMutation=proof});
        return true;
    }

    internal bool RecordPlantingAfterState(string transactionId,HostPlantingAfterState after)
    {
        var entry=Load();
        if(entry==null||entry.State!=InventoryApplyState.Unknown||entry.CoreCompleted||
            entry.PlantingMutation is not { } proof||proof.TransactionId!=transactionId||
            proof.After!=null||after==null)return false;
        var updated=proof with {After=after};
        if(!ValidPlantingEvidence(updated,entry.Intent))return false;
        Persist(entry with {PlantingMutation=updated});
        return true;
    }

    public JointInventoryIntent? Read()=>ReadEntry(Load());

    private JointInventoryIntent? ReadEntry(Entry? entry)
    {
        if(entry==null)return null;
        if(TryUnpackIntent(entry.Intent,out var intent))return intent;
        faulted=true;
        throw new InvalidDataException("Invalid recovery snapshot.");
    }
    internal int IntentCount
    {
        get
        {
            var entry=Load();
            return entry==null?0:HistoryOf(entry).Length+1;
        }
    }
    public bool TryBegin(JointInventoryIntent intent)=>TryBeginCore(intent,null);

    internal bool TryBegin(JointInventoryIntent intent,string beforeCheckpoint)
        =>TryBeginCore(intent,beforeCheckpoint);

    private bool TryBeginCore(JointInventoryIntent intent,string? beforeCheckpoint)
    {
        if(Load()!=null||intent.Core.Id!=intent.Inventory.TransactionId)return false;
        // 此时没有主日志（亦没有中断的主日志替换）；上次中断留下的快照均无有效引用。
        CleanupOrphanSnapshots(Array.Empty<string>());
        // 只有整条链首笔为收获时才需要额外保存前态；其余历史边界已有上一笔候选。
        // 保留精确检查点原文而不是从提交后已消耗植株反推前态。
        string? initialHarvestCheckpoint=null;
        if(beforeCheckpoint!=null&&intent.Core.Events?.Any(x=>x!=null&&x.Type=="core.harvest")==true&&
            TryDecodeInitialCheckpoint(beforeCheckpoint,intent,out _))
            initialHarvestCheckpoint=beforeCheckpoint;
        Persist(new(saveId,intent,InventoryApplyState.NotApplied,
            BeforeCheckpointFingerprint:beforeCheckpoint==null?null:CachedCheckpointFingerprint(beforeCheckpoint),
            InitialHarvestCheckpoint:initialHarvestCheckpoint));
        return true;
    }

    private bool TryDecodeInitialCheckpoint(string saved,JointInventoryIntent intent,out CoreSaveSnapshot? state)
    {
        state=null;
        if(!TryDecodeCheckpoint(saved,out var checkpoint)||checkpoint==null||
            checkpoint.State.SaveId!=saveId||checkpoint.State.Revision!=intent.Core.ExpectedRevision||
            checkpoint.Receipts.Any(receipt=>receipt.Id==intent.Core.Id))return false;
        state=checkpoint.State;
        return true;
    }
    /// <summary>只检查当前日志格式可表示的边界数量和归档字节长度，不设置玩法事务配额。</summary>
    internal bool CanAppendIntent()
    {
        var entry=Load();
        return entry==null||HasAppendCapacity(entry);
    }

    private static bool HasAppendCapacity(Entry entry)
    {
        var history=HistoryOf(entry);
        if(history.Length>=int.MaxValue-2)return false;
        var cursor=entry.ArchivedHistory;
        if(cursor==null&&history.Length+1<InlineHistoryLimit)return true;
        long bytes=cursor?.Bytes??0;
        // 估算下一帧的实际 UTF-8 长度；旧内联大载荷压缩后只会进一步减小。
        string fingerprint=cursor?.Fingerprint??string.Empty;
        foreach(var item in history.Skip(cursor?.Count??0).Append(entry))
        {
            var frame=new HistoryFrame(fingerprint,item with {History=null,ArchivedHistory=null,ArchiveCursors=null});
            bytes+=Encoding.UTF8.GetByteCount(JsonSerializer.Serialize(frame))+1L;
            if(bytes>int.MaxValue)return false;
            fingerprint=new string('0',64);
        }
        return true;
    }

    /// <summary>仅在同一会话已核验前笔完成时追加；保留全部恢复证据。</summary>
    internal bool TryAppend(JointInventoryIntent intent,string currentCheckpoint)
    {
        var previous=Load();
        if(previous==null||!TryDecodeCheckpoint(currentCheckpoint,out var checkpoint)||checkpoint==null||
            !MatchesCheckpoint(currentCheckpoint,checkpoint,previous,HistoryOf(previous))||
            intent.Core.Id!=intent.Inventory.TransactionId||
            intent.Core.ExpectedRevision!=checkpoint.State.Revision)return false;
        var history=HistoryOf(previous);
        if(!HasAppendCapacity(previous)||previous.Intent.Core.Id==intent.Core.Id||history.Any(x=>x.Intent.Core.Id==intent.Core.Id))return false;
        // Core-only 间隔可能改变收获前的成熟状态与遗传内容，不能使用上一笔联合候选代替实际前态。
        bool gap=checkpoint.State.Revision!=previous.Intent.Core.ExpectedRevision+1;
        string? harvestBefore=gap&&intent.Core.Events?.Any(x=>x!=null&&x.Type=="core.harvest")==true
            ?currentCheckpoint:null;
        previous=TrimAdvances(previous,checkpoint.State.Revision);
        Persist(new(saveId,intent,InventoryApplyState.NotApplied,
            History:history.Append(previous with {History=null,ArchivedHistory=null,ArchiveCursors=null}).ToArray(),
            BeforeCheckpointFingerprint:CachedCheckpointFingerprint(currentCheckpoint),InitialHarvestCheckpoint:harvestBefore,
            ArchivedHistory:previous.ArchivedHistory){ArchiveCursors=previous.ArchiveCursors});
        return true;
    }

    /// <summary>创建单笔协调器视图；已完成历史不作为当前未完成意图暴露。</summary>
    internal IJointInventoryRecoveryStore ForNext(string checkpoint)
        =>new NextIntent(this,checkpoint);

    private sealed class NextIntent : IJointInventoryRecoveryStore
    {
        private readonly HostJointRecoveryJournal owner;
        private readonly string checkpoint;
        private bool started;
        internal NextIntent(HostJointRecoveryJournal owner,string checkpoint)
        {this.owner=owner;this.checkpoint=checkpoint;}
        public JointInventoryIntent? Read()
        {
            var entry=owner.Load();
            return !started&&entry!=null&&owner.MatchesCheckpoint(checkpoint,entry,HistoryOf(entry))
                ?null:owner.ReadEntry(entry);
        }
        public bool TryBegin(JointInventoryIntent intent)
        {
            if(started)return false;
            started=owner.Read()==null?owner.TryBegin(intent,checkpoint):owner.TryAppend(intent,checkpoint);
            return started;
        }
        public void Complete(string transactionId)
        {
            if(!started)throw new InvalidOperationException("No active intent.");
            owner.Complete(transactionId);
        }
    }

    bool IHostPlantingJournal.MatchesIntent(GeneticInventoryPlan plan)
    {
        var intent=Load()?.Intent.Inventory;
        return intent!=null&&plan!=null&&intent.TransactionId==plan.TransactionId&&
            intent.AdapterId==plan.AdapterId&&intent.ExpectedRevision==plan.ExpectedRevision&&
            intent.Changes.SequenceEqual(plan.Changes);
    }

    InventoryApplyState IHostPlantingJournal.GetApplyStateForNext(string transactionId,string checkpoint)
        =>GetApplyStateForNext(transactionId,checkpoint);
    void IHostPlantingJournal.MarkApplying(string transactionId)=>MarkApplying(transactionId);
    void IHostPlantingJournal.MarkApplied(string transactionId)=>MarkApplied(transactionId);
    bool IHostPlantingJournal.TryCancelUnapplied(string transactionId,string checkpoint,
        GeneticInventorySnapshot baseline)=>TryCancelUnapplied(transactionId,checkpoint,baseline);

    /// <summary>
    /// 仅当同一会话检查点仍为事务前状态、实体库存精确等于原基线且 Core/实体尚未提交时，
    /// 撤销尚未完成的待处理意图并恢复到上一已完成日志边界；真实不确定状态保持 fail-closed。
    /// </summary>
    internal bool TryCancelUnapplied(string transactionId,string checkpoint,GeneticInventorySnapshot baseline)
    {
        if(string.IsNullOrWhiteSpace(transactionId)||string.IsNullOrEmpty(checkpoint)||
            baseline==null||!GeneticInventoryValidation.Valid(baseline))return false;
        var entry=Load();
        if(entry==null||entry.Intent?.Core==null||entry.Intent.Inventory==null||
            entry.Intent.Core.Id!=transactionId||entry.Intent.Inventory.TransactionId!=transactionId||
            entry.CoreCompleted||entry.State is not (InventoryApplyState.NotApplied or InventoryApplyState.Unknown)||
            entry.BeforeCheckpointFingerprint is not {Length:64} beforeFingerprint||
            !string.Equals(beforeFingerprint,CachedCheckpointFingerprint(checkpoint),StringComparison.Ordinal)||
            entry.HarvestMutation!=null||entry.PlantingMutation!=null||
            entry.OrdinaryHarvestOutputs!=null||entry.InitialHarvestCheckpoint!=null||
            entry.EngineeringResources!=null)return false;
        if(entry.State==InventoryApplyState.Unknown)
        {
            if(!HostBreedingIntentValidation.IsBreedingInventoryOnly(entry.Intent))return false;
        }
        else if(!IsBatchInventoryOnly(entry.Intent))
            return false;
        static bool AddressExists(InventoryAddress address,GeneticInventorySnapshot snapshot)
            =>snapshot.Slots.Any(slot=>slot.Address==address)||
                IsCanonicalPlayerSlot(address,true)||
                HostBreedingAddress.IsCanonical(address)||
                HostGeneBankAddress.IsCanonical(address)||
                HostPlantSlotAddress.TryParse(address,out _,out _,out _)||
                HostGroundSlotAddress.TryParse(address,out _,out _)||
                HostInventoryAddressEvidence.TryChestSlot(address,out _,out _,out _,out _)||
                HostInventoryAddressEvidence.TryChestSlot(address,out _,out _,out _,out _,true)||
                HostInventoryAddressEvidence.TryMachineSlot(address,out _,out _,out _)||
                HostInventoryAddressEvidence.TryStockSlot(address,out _,out _,out _);
        if(InspectCurrentIntentInventory(baseline,address=>AddressExists(address,baseline))!=
            HostInventoryEvidence.Before)return false;
        var history=HistoryOf(entry);
        if(history.Length>0)
        {
            var previous=history[^1];
            var previousHistory=history.Length==1?Array.Empty<Entry>():history[..^1];
            if(!previous.CoreCompleted||previous.State!=InventoryApplyState.Applied||
                !MatchesCheckpoint(checkpoint,previous,previousHistory))return false;
        }
        try
        {
            if(history.Length==0)DeleteJournal(entry);
            else
            {
                var chain=history.Append(entry).ToArray();
                Persist(RetainedBoundary(entry,chain,history.Length));
            }
            return true;
        }
        catch
        {
            faulted=true;
            throw;
        }
    }

    internal InventoryApplyState GetApplyStateForNext(string transactionId,string checkpoint)
    {
        var entry=Load();
        if(entry==null)return InventoryApplyState.NotApplied;
        if(entry.Intent.Core.Id==transactionId)return entry.State;
        var history=HistoryOf(entry);
        if(history.Any(x=>x.Intent.Core.Id==transactionId))return InventoryApplyState.Unknown;
        return MatchesCheckpoint(checkpoint,entry,history)?InventoryApplyState.NotApplied:InventoryApplyState.Unknown;
    }

    internal InventoryApplyState GetApplyState(string transactionId)
    {
        var entry=Load();
        return entry==null?InventoryApplyState.NotApplied:
            entry.Intent.Core.Id==transactionId?entry.State:InventoryApplyState.Unknown;
    }
    internal void MarkApplying(string transactionId)=>Transition(transactionId,InventoryApplyState.NotApplied,InventoryApplyState.Unknown);
    internal void MarkApplied(string transactionId)=>Transition(transactionId,InventoryApplyState.Unknown,InventoryApplyState.Applied);
    private void Transition(string id,InventoryApplyState before,InventoryApplyState after)
    {
        var entry=Load();
        if(entry==null||entry.Intent.Core.Id!=id||entry.State!=before)
            throw new InvalidOperationException("Invalid recovery transition.");
        Persist(entry with {State=after});
    }
    /// <summary>记录核心协调器完成，不代表游戏存档已保存。</summary>
    public void Complete(string transactionId)
    {
        var entry=Load();
        if(entry==null||entry.Intent.Core.Id!=transactionId||entry.State!=InventoryApplyState.Applied)
            throw new InvalidOperationException("Cannot complete recovery journal.");
        if(!entry.CoreCompleted)Persist(entry with {CoreCompleted=true});
        // Core completion alone never authorizes deletion.
    }
    /// <summary>核验指定已完成事务及其前序链是否精确对应已读取的游戏检查点。</summary>
    private bool MatchesCheckpoint(string saved,Entry completed,
        IReadOnlyList<Entry> priorEntries,bool allowUnrecordedAdvance=false)
        =>TryDecodeCheckpoint(saved,out var checkpoint)&&checkpoint!=null&&
            MatchesCheckpoint(saved,checkpoint,completed,priorEntries,allowUnrecordedAdvance);

    private bool MatchesCheckpoint(string saved,TransactionCheckpoint checkpoint,Entry completed,
        IReadOnlyList<Entry> priorEntries,bool allowUnrecordedAdvance=false)
    {
        if(operationScopeDepth>0)
        {
            for(int index=0;index<matchedCheckpoints.Count;index++)
            {
                var cached=matchedCheckpoints[index];
                if(ReferenceEquals(cached.Saved,saved)&&
                    ReferenceEquals(cached.Checkpoint,checkpoint)&&
                    ReferenceEquals(cached.Completed,completed)&&
                    ReferenceEquals(cached.PriorEntries,priorEntries)&&
                    cached.AllowUnrecordedAdvance==allowUnrecordedAdvance)
                {
                    PerformanceDiagnostics.Increment("host.checkpoint.match_cache_hit");
                    return true;
                }
            }
        }
        if(!completed.CoreCompleted||completed.State!=InventoryApplyState.Applied)return false;
        var prepared=completed.Intent.Core;
        long committedRevision=prepared.ExpectedRevision+1;
        if(prepared.ExpectedRevision<0||prepared.ExpectedRevision==long.MaxValue||
            checkpoint.State.SaveId!=saveId||checkpoint.State.Revision<committedRevision)
            return false;
        if(checkpoint.State.Revision==committedRevision)
        {
            // 会话内 Capture(out checkpoint) 已编码过同一快照；内容寻址哈希与读回原文比较等价，
            // 免去一次快照读取/解码。外部保存文本与域外确认不走此分支。
            bool live=operationScopeDepth>0&&liveCheckpoints.TryGetValue(checkpoint,out _)&&
                snapshots.MatchesEncoded(prepared.CandidateJson,EncodedSnapshot(checkpoint.State));
            if(live)PerformanceDiagnostics.Increment("host.checkpoint.live_match");
            if(!live&&(!TryDecodeCandidate(prepared,out var candidate)||candidate==null||
                candidate.SaveId!=saveId||candidate.Revision!=committedRevision||
                EncodedSnapshot(candidate)!=EncodedSnapshot(checkpoint.State)))return false;
        }
        else
        {
            if(!TryDecodeCandidate(prepared,out var candidate)||candidate==null||
                candidate.SaveId!=saveId||candidate.Revision!=committedRevision)return false;
            if(!allowUnrecordedAdvance&&
                !(completed.CoreOnlyAdvances??Array.Empty<CoreOnlyAdvance>()).Any(a=>
                    a.Revision==checkpoint.State.Revision&&a.Fingerprint==CachedCheckpointFingerprint(saved)))
                return false;
        }

        var receipts=receiptIndexCache.GetValue(checkpoint,static value=>
            value.Receipts.ToDictionary(receipt=>receipt.Revision));
        var jointRevisions=new HashSet<long>();
        foreach(var item in priorEntries.Append(completed))
        {
            var intent=item.Intent.Core;
            long revision=intent.ExpectedRevision+1;
            if(item.SaveId!=saveId||!item.CoreCompleted||item.State!=InventoryApplyState.Applied||
                !jointRevisions.Add(revision)||!receipts.TryGetValue(revision,out var receipt)||
                receipt.Id!=intent.Id||receipt.Fingerprint!=intent.Fingerprint||intent.Events==null||
                receipt.Events.Count!=intent.Events.Count||
                !receipt.Events.Zip(intent.Events,(actual,expected)=>expected!=null&&
                    actual.Type==expected.Type&&actual.SubjectId==expected.SubjectId&&
                    actual.Payload==expected.Payload).All(match=>match))
                return false;
        }

        // 每个跨过的修订必须有回执；仅允许当前已知不改变物理库存的成熟、授粉、受精事务。
        long firstExpected=(priorEntries.Count==0?completed:priorEntries[0]).Intent.Core.ExpectedRevision,last=firstExpected;
        // 检查点允许无序回执；解码已保证修订唯一，按修订查找即可验证连续性，无需排序。
        while(last<checkpoint.State.Revision)
        {
            if(!receipts.TryGetValue(last+1,out var receipt)||
                (!jointRevisions.Contains(receipt.Revision)&&!IsCoreOnlyReceipt(receipt)))return false;
            last=receipt.Revision;
        }
        if(last!=checkpoint.State.Revision)return false;
        if(operationScopeDepth>0)
        {
            if(matchedCheckpoints.Count>=16)matchedCheckpoints.RemoveAt(0);
            matchedCheckpoints.Add(new(saved,checkpoint,completed,priorEntries,
                allowUnrecordedAdvance));
        }
        return true;
    }

    private static bool IsCoreOnlyReceipt(TransactionReceipt receipt)
    {
        var events=receipt.Events;
        if(HostGeneBankIntentValidation.IsProtectionReceipt(receipt,out _))return true;
        if(events.Count==1)
            return (receipt.Id.StartsWith("core.maturity:",StringComparison.Ordinal)&&events[0].Type=="core.maturity")||
                (receipt.Id.StartsWith("core.pollination:",StringComparison.Ordinal)&&
                 !receipt.Id.EndsWith(":fertilize",StringComparison.Ordinal)&&events[0].Type=="core.pollination");
        return events.Count==2&&receipt.Id.StartsWith("core.pollination:",StringComparison.Ordinal)&&
            receipt.Id.EndsWith(":fertilize",StringComparison.Ordinal)&&
            events[0].Type=="core.pollination.fertilized"&&events[1].Type=="core.pollination.maternal"&&
            events[0].SubjectId==events[1].SubjectId;
    }

    /// <summary>在可信主机会话保存或下一笔联合事务前，登记精确 Core-only 后继检查点。</summary>
    internal bool TryRecordCoreOnlyAdvance(string currentCheckpoint)
    {
        var entry=Load();
        if(entry==null||!TryDecodeCheckpoint(currentCheckpoint,out var checkpoint)||checkpoint==null)return false;
        var history=HistoryOf(entry);
        if(MatchesCheckpoint(currentCheckpoint,checkpoint,entry,history))return true;
        if(!MatchesCheckpoint(currentCheckpoint,checkpoint,entry,history,allowUnrecordedAdvance:true))
            return false;
        var advances=entry.CoreOnlyAdvances??Array.Empty<CoreOnlyAdvance>();
        long revision=checkpoint.State.Revision;
        if(advances.Any(a=>a.Revision>=revision))return false;
        Persist(entry with {CoreOnlyAdvances=advances.Append(
            new CoreOnlyAdvance(revision,CachedCheckpointFingerprint(currentCheckpoint))).ToArray()});
        return true;
    }

    private static Entry TrimAdvances(Entry entry,long revision)
    {
        var advances=(entry.CoreOnlyAdvances??Array.Empty<CoreOnlyAdvance>()).Where(a=>a.Revision<=revision).ToArray();
        return entry with {CoreOnlyAdvances=advances.Length==0?null:advances};
    }

    /// <summary>读档已证明较早的完整检查点时，去除当前末项未保存的后继指纹。</summary>
    internal void TrimUnpersistedCoreOnlyAdvances(string saved)
    {
        var entry=Load();
        if(entry==null||!MatchesCheckpoint(saved,entry,HistoryOf(entry))||
            !TryDecodeCheckpoint(saved,out var checkpoint)||checkpoint==null)return;
        if(entry.CoreOnlyAdvances?.Any(a=>a.Revision>checkpoint.State.Revision)==true)
            Persist(TrimAdvances(entry,checkpoint.State.Revision));
    }

    /// <summary>核验已读取的检查点是否精确对应当前日志；不证明实体库存已经持久化。</summary>
    internal bool MatchesCheckpoint(string saved)
    {
        var entry=Load();
        return entry!=null&&MatchesCheckpoint(saved,entry,HistoryOf(entry));
    }

    /// <summary>
    /// 定位已加载游戏检查点在事务链中的边界。返回值表示该检查点之前已经持久化的事务数量。
    /// 0 表示整条日志链均未进入游戏存档；链长度表示最新事务已经进入存档。
    /// </summary>
    internal bool TryGetCheckpointBoundary(string saved,out int persistedIntentCount)
        =>TryGetCheckpointBoundary(saved,Load(),out persistedIntentCount);

    /// <summary>
    /// 定位检查点边界，并同时返回当前日志及历史中是否存在普通收获产物证据；
    /// 供保存路径复用同一已读取日志，避免仅判断是否需要普通产物确认时重复读取和校验。
    /// </summary>
    internal bool TryGetCheckpointBoundary(string saved,out int persistedIntentCount,
        out bool hasOrdinaryHarvestOutputs)
    {
        var entry=Load();
        hasOrdinaryHarvestOutputs=entry!=null&&HasOrdinaryOutputs(entry);
        return TryGetCheckpointBoundary(saved,entry,out persistedIntentCount);
    }

    private bool TryGetCheckpointBoundary(string saved,Entry? entry,out int persistedIntentCount)
        =>TryGetCheckpointBoundary(saved,entry,out persistedIntentCount,out _);

    private bool TryGetCheckpointBoundary(string saved,Entry? entry,out int persistedIntentCount,
        out TransactionCheckpoint? decodedCheckpoint)
    {
        persistedIntentCount=0;
        decodedCheckpoint=null;
        if(entry==null||!TryDecodeCheckpoint(saved,out var checkpoint)||
            checkpoint==null||checkpoint.State.SaveId!=saveId)return false;
        decodedCheckpoint=checkpoint;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        if(!HostBoundarySet.ValidIntentCount(chain.Length))return false;
        var fingerprint=CachedCheckpointFingerprint(saved);

        for(int boundary=0;boundary<chain.Length;boundary++)
        {
            if(!string.Equals(chain[boundary].BeforeCheckpointFingerprint,
                fingerprint,StringComparison.Ordinal))continue;
            if(boundary==0)
            {
                var first=chain[0].Intent.Core;
                if(checkpoint.State.Revision!=first.ExpectedRevision||
                    checkpoint.Receipts.Any(receipt=>receipt.Id==first.Id))
                    return false;
            }
            else if(!MatchesCheckpoint(saved,checkpoint,chain[boundary-1],
                chain.Take(boundary-1).ToArray()))
                return false;
            persistedIntentCount=boundary;
            return true;
        }

        // 保存可能落在前一联合事务与下一笔之间的较早 Core-only 检查点，而非紧邻下一笔的前态。
        for(int boundary=1;boundary<=chain.Length;boundary++)
        {
            var completed=chain[boundary-1];
            if(checkpoint.State.Revision!=completed.Intent.Core.ExpectedRevision+1&&
                !(completed.CoreOnlyAdvances??Array.Empty<CoreOnlyAdvance>()).Any(a=>
                    a.Revision==checkpoint.State.Revision&&a.Fingerprint==fingerprint))continue;
            if(!MatchesCheckpoint(saved,checkpoint,completed,chain.Take(boundary-1).ToArray()))return false;
            persistedIntentCount=boundary;
            return true;
        }
        return false;
    }

    /// <summary>验证真实联合库存是否精确对应事务链中指定检查点边界的投影。</summary>
    internal bool TryReadHistoricalCoreBoundary(string saved,int boundary,out CoreSaveSnapshot? state)
        =>TryReadHistoricalCoreBoundary(saved,boundary,out state,out _);

    private bool TryReadHistoricalCoreBoundary(string saved,int boundary,out CoreSaveSnapshot? state,
        out bool persistedBoundary)
        =>TryReadHistoricalCoreBoundary(saved,boundary,Load(),out state,out persistedBoundary);

    private bool TryReadHistoricalCoreBoundary(string saved,int boundary,Entry? entry,
        out CoreSaveSnapshot? state,out bool persistedBoundary)
    {
        state=null;
        persistedBoundary=false;
        if(entry==null||!TryGetCheckpointBoundary(saved,entry,out var persisted,out var checkpoint)||
            checkpoint==null)return false;
        return TryReadHistoricalCoreBoundary(HistoryOf(entry).Append(entry).ToArray(),checkpoint,persisted,
            boundary,out state,out persistedBoundary);
    }

    // 同一次已核验检查点内，候选仍必须逐笔满足存档身份、修订及前序完成条件。
    private bool TryReadBoundaryCandidate(Entry item,bool requireCompleted,out CoreSaveSnapshot? candidate)
    {
        candidate=null;
        return (!requireCompleted||item.CoreCompleted&&item.State==InventoryApplyState.Applied)&&
            TryDecodeCandidate(item.Intent.Core,out candidate)&&candidate!=null&&
            candidate.SaveId==saveId&&candidate.Revision==item.Intent.Core.ExpectedRevision+1;
    }

    private bool TryReadHistoricalCoreBoundary(Entry[] chain,TransactionCheckpoint checkpoint,
        int persisted,int boundary,out CoreSaveSnapshot? state,out bool persistedBoundary)
    {
        state=null;
        persistedBoundary=false;
        if(boundary<persisted||boundary>chain.Length)return false;
        if(boundary==persisted){state=checkpoint.State;persistedBoundary=true;return true;}
        CoreSaveSnapshot? validatedCandidate=null;
        for(int i=persisted;i<boundary;i++)
            if(!TryReadBoundaryCandidate(chain[i],requireCompleted:i<boundary-1,out validatedCandidate))
                return false;
        state=validatedCandidate;
        return state!=null;
    }

    /// <summary>独立恢复指定历史边界，仅返回材料查询；候选验证不代表已持久化。</summary>
    internal bool TryOpenHistoricalLifecycle(StardewGenetics.Core.Runtime.GeneticsCore core,
        string saved,int boundary,out Func<string,StardewGenetics.Core.History.TrackedMaterial?>? find,
        out bool persistedBoundary)
    {
        find=null;
        persistedBoundary=false;
        ArgumentNullException.ThrowIfNull(core);
        if(!TryReadHistoricalCoreBoundary(saved,boundary,out var snapshot,out var persisted)||
            snapshot==null||!core.TryRestoreSave(saveId,snapshot,out var restored)||restored==null)
            return false;
        find=restored.Lifecycle.Find;
        persistedBoundary=persisted;
        return true;
    }

    /// <summary>从同一日志视图绑定实体证明与正确的历史生命周期查询。</summary>
    internal bool TryOpenHistoricalEntity(StardewGenetics.Core.Runtime.GeneticsCore core,
        string saved,int index,string transactionId,out HostTransactionHistoryEvidence? evidence,
        out JointInventoryIntent? intent,
        out Func<string,StardewGenetics.Core.History.TrackedMaterial?>? find)
    {
        evidence=null;
        intent=null;
        find=null;
        ArgumentNullException.ThrowIfNull(core);
        var entry=Load();
        if(entry==null)return false;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        if(index<0||index>=chain.Length)return false;
        var item=chain[index];
        if(item.Intent.Core.Id!=transactionId||
            (item.PlantingMutation==null)==(item.HarvestMutation==null))return false;
        int boundary=item.PlantingMutation!=null?index+1:index;
        // 已持久化前缀只开放实体查询，不使旧边界重新成为可提交或补偿的候选。
        long requiredRevision=item.Intent.Core.ExpectedRevision+(item.PlantingMutation!=null?1:0);
        CoreSaveSnapshot? snapshot;
        if(!TryGetCheckpointBoundary(saved,entry,out int persisted,out var checkpoint)||checkpoint==null)
            return false;
        if(item.HarvestMutation!=null&&item.InitialHarvestCheckpoint is { } storedBefore)
        {
            if(!snapshots.TryRead(storedBefore,out var harvestBefore)||harvestBefore==null||
                item.BeforeCheckpointFingerprint!=CheckpointFingerprint(harvestBefore)||
                !TryDecodeInitialCheckpoint(harvestBefore,item.Intent,out snapshot))return false;
        }
        else if(!TryReadHistoricalCoreBoundary(chain,checkpoint,persisted,boundary,out snapshot,out _)||
            snapshot==null||snapshot.Revision!=requiredRevision)
        {
            if(boundary==0||boundary>persisted||
                !TryDecodeCandidate(chain[boundary-1].Intent.Core,out snapshot)||
                snapshot==null||snapshot.SaveId!=saveId||snapshot.Revision!=requiredRevision)
                return false;
        }
        if(snapshot==null||!core.TryRestoreSave(saveId,snapshot,out var restored)||restored==null)
            return false;
        if(!TryUnpackIntent(item.Intent,out intent))return false;
        evidence=new(index,item.Intent.Core.Id,item.Intent.Core.ExpectedRevision,item.State,
            item.CoreCompleted,item.HarvestMutation,item.PlantingMutation);
        find=restored.Lifecycle.Find;
        return true;
    }

    internal bool MatchesInventoryAtBoundary(GeneticInventorySnapshot snapshot,
        int persistedIntentCount,Func<InventoryAddress,bool> addressExists)
    {
        ArgumentNullException.ThrowIfNull(addressExists);
        var entry=Load();
        if(entry==null||!GeneticInventoryValidation.Valid(snapshot))return false;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        if(persistedIntentCount<0||persistedIntentCount>=chain.Length||
            !HostBoundarySet.ValidIntentCount(chain.Length))return false;

        var expectedAtBoundary=new Dictionary<InventoryAddress,GeneticInventorySlot?>();
        var currentProjection=new Dictionary<InventoryAddress,GeneticInventorySlot?>();
        for(int index=0;index<chain.Length;index++)
        {
            var intent=chain[index].Intent;
            var plan=intent.Inventory;
            if(intent.Core.Id!=plan.TransactionId||
                plan.AdapterId!=snapshot.AdapterId||plan.Changes==null||
                plan.Changes.Count==0)return false;
            var seenInIntent=new HashSet<InventoryAddress>();
            foreach(var change in plan.Changes)
            {
                if(change==null||change.Address==null||
                    change.Address.AdapterId!=plan.AdapterId||
                    !addressExists(change.Address)||
                    !seenInIntent.Add(change.Address)||
                    change.Before==change.After||
                    (change.Before!=null&&change.Before.Address!=change.Address)||
                    (change.After!=null&&change.After.Address!=change.Address))
                    return false;

                if(!currentProjection.TryGetValue(change.Address,out var current))
                {
                    current=change.Before;
                    currentProjection.Add(change.Address,current);
                    expectedAtBoundary.Add(change.Address,current);
                }
                else if(current!=change.Before)
                    return false;

                currentProjection[change.Address]=change.After;
                if(index<persistedIntentCount)
                    expectedAtBoundary[change.Address]=change.After;
            }
        }

        var actualSlots=snapshot.Slots.ToDictionary(slot=>slot.Address);
        return expectedAtBoundary.All(pair=>
            actualSlots.GetValueOrDefault(pair.Key)==pair.Value);
    }

    /// <summary>
    /// 在游戏检查点与实体库存共同证明后，丢弃该检查点之后的整段未持久化事务尾链。
    /// 已持久化前缀保留为可继续确认的日志链；返回保留的事务数量。
    /// </summary>
    internal bool TryConfirmRollbackToBoundary(string savedCheckpoint,
        GeneticInventorySnapshot inventory,Func<InventoryAddress,bool> addressExists,
        out int retainedIntentCount)
    {
        retainedIntentCount=0;
        var entry=Load();
        if(entry==null||HasOrdinaryOutputs(entry)||!TryGetCheckpointBoundary(savedCheckpoint,out var boundary))
            return false;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        if(boundary>=chain.Length||
            !MatchesInventoryAtBoundary(inventory,boundary,addressExists))
            return false;

        return ConfirmRollbackBoundary(entry,boundary,out retainedIntentCount);
    }

    // 所有已证明的库存边界共用现有日志提交路径。
    private bool ConfirmRollbackBoundary(Entry entry,int boundary,out int retainedIntentCount)
    {
        retainedIntentCount=0;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        if(boundary<0||boundary>=chain.Length)return false;
        try
        {
            if(boundary==0)
                DeleteJournal(entry);
            else
                Persist(RetainedBoundary(entry,chain,boundary));
            retainedIntentCount=boundary;
            return true;
        }
        catch
        {
            faulted=true;
            throw;
        }
    }

    /// <summary>只读核对旧存档中的批次材料，不要求重现未保存的游标或背包地址。</summary>
    private bool MatchesSavedBatchBoundary(Entry entry,int boundary,CoreSaveState saved,
        GeneticInventorySnapshot view,string player,Func<InventoryAddress,bool> addressExists,
        Func<HostWildForagePickupEvidence,bool>? verifyWildForagePresent=null,
        Func<HostSpecialOrderRewardEvidence,bool>? verifyQuestRewardBefore=null,
        Func<HostMailAttachmentEvidence,bool>? verifyMailBefore=null)
    {
        if(view.AdapterId!="stardew.inventory"||
            !IsCanonicalPlayerSlot(new(view.AdapterId,player,"0"))||
            !GeneticInventoryValidation.MatchesLifecycle(view,saved.Lifecycle)||
            view.Slots.Any(slot=>slot.Address.ContainerId==player&&slot.Address.SlotId=="cursor"||
                IsTransientStock(slot.Address)))
            return false;
        var tail=HistoryOf(entry).Append(entry).Skip(boundary).ToArray();
        if(tail.Length==0||!tail.Any(item=>IsBatchInventoryOnly(item.Intent)||IsFounderInventoryOnly(item)))return false;
        var expected=new Dictionary<string,int?>(StringComparer.Ordinal);
        var projected=new Dictionary<string,int?>(StringComparer.Ordinal);
        for(int i=0;i<tail.Length;i++)
        {
            var item=tail[i];
            if(item.PlantingMutation!=null||item.HarvestMutation!=null||
                (!IsBatchInventoryOnly(item.Intent)&&!IsFounderInventoryOnly(item))||
                !TryReadBoundaryCandidate(item,i<tail.Length-1,out _))return false;
            // 未持久化尾链中的野生采集实体必须仍以原状态存在于旧存档世界，否则无法证明安全回滚。
            if(HostWildForagePickupEvidenceCodec.TryReadFromIntent(item.Intent,out var forage)&&forage!=null&&
                (verifyWildForagePresent==null||!verifyWildForagePresent(forage)))return false;
            if(HostSpecialOrderRewardEvidenceCodec.TryReadFromIntent(item.Intent,out var questReward)&&
                questReward!=null&&(verifyQuestRewardBefore==null||!verifyQuestRewardBefore(questReward)))
                return false;
            if(HostMailAttachmentEvidenceCodec.TryReadFromIntent(item.Intent,out var mailAttachment)&&
                mailAttachment!=null&&(verifyMailBefore==null||!verifyMailBefore(mailAttachment)))
                return false;
            var changes=item.Intent.Inventory.Changes;
            bool unified=IsUnifiedBindingInventoryOnly(item.Intent);
            if(changes.Any(change=>!IsAuthorizedBatchSlot(change.Address,player)&&
                !(unified&&HostPlantSlotAddress.TryParse(change.Address,out _,out _,out _))))return false;
            var before=changes.Select(change=>change.Before).OfType<GeneticInventorySlot>()
                .ToDictionary(slot=>slot.MaterialId,StringComparer.Ordinal);
            foreach(var slot in before.Values)
            {
                if(projected.TryGetValue(slot.MaterialId,out int? quantity))
                {
                    if(quantity!=slot.Quantity)return false;
                }
                else expected.Add(slot.MaterialId,slot.Quantity);
                projected[slot.MaterialId]=null;
            }
            foreach(var slot in changes.Select(change=>change.After).OfType<GeneticInventorySlot>())
            {
                if(!before.ContainsKey(slot.MaterialId))
                {
                    if(projected.ContainsKey(slot.MaterialId))return false;
                    expected.Add(slot.MaterialId,null);
                }
                projected[slot.MaterialId]=slot.Quantity;
            }
        }
        var actual=view.Slots.ToDictionary(slot=>slot.MaterialId,StringComparer.Ordinal);
        foreach(var pair in expected)
        {
            var material=saved.Lifecycle.Find(pair.Key);
            var trackedCarrier=material==null?saved.Lifecycle.FindCarrier(pair.Key):null;
            int? trackedQuantity=material?.Quantity??trackedCarrier?.Quantity;
            string? trackedState=material?.State??trackedCarrier?.State;
            var slot=actual.GetValueOrDefault(pair.Key);
            if(pair.Value==null)
            {
                if(trackedQuantity!=null||material!=null||trackedCarrier!=null||slot!=null)return false;
            }
            else if(trackedQuantity!=pair.Value||
                (HostGeneBankAddress.IsCanonical(slot?.Address)?
                    trackedState!="core.stored":trackedState!="core.active")||
                slot==null||slot.Quantity!=pair.Value||
                !IsPersistentMovableSlot(slot.Address,player)||!addressExists(slot.Address))return false;
        }
        return true;
    }

    /// <summary>在真实加载检查点、材料数量与无实体标记共同证明后确认未保存的库存批次后缀。</summary>
    internal bool TryConfirmSavedBatchBoundary(StardewGenetics.Core.Runtime.GeneticsCore core,
        Func<string> readCheckpoint,Func<GeneticInventorySnapshot?> captureInventory,
        Func<InventoryAddress,bool> addressExists,string player,Func<bool> noPhysicalMarkers,
        out int retainedIntentCount)=>TryConfirmSavedBatchBoundary(core,readCheckpoint,captureInventory,
            addressExists,player,noPhysicalMarkers,null,out retainedIntentCount);

    /// <summary>带野生采集实体回滚证明的批次后缀确认；含野生采集证据时缺少证明即拒绝。</summary>
    internal bool TryConfirmSavedBatchBoundary(StardewGenetics.Core.Runtime.GeneticsCore core,
        Func<string> readCheckpoint,Func<GeneticInventorySnapshot?> captureInventory,
        Func<InventoryAddress,bool> addressExists,string player,Func<bool> noPhysicalMarkers,
        Func<HostWildForagePickupEvidence,bool>? verifyWildForagePresent,out int retainedIntentCount)
        =>TryConfirmSavedBatchBoundary(core,readCheckpoint,captureInventory,addressExists,player,noPhysicalMarkers,
            verifyWildForagePresent,null,null,out retainedIntentCount);

    /// <summary>特殊渠道回滚证据重载：同时校验野生实体与特殊订单/邮件附件前态证明。</summary>
    internal bool TryConfirmSavedBatchBoundary(StardewGenetics.Core.Runtime.GeneticsCore core,
        Func<string> readCheckpoint,Func<GeneticInventorySnapshot?> captureInventory,
        Func<InventoryAddress,bool> addressExists,string player,Func<bool> noPhysicalMarkers,
        Func<HostWildForagePickupEvidence,bool>? verifyWildForagePresent,
        Func<HostSpecialOrderRewardEvidence,bool>? verifyQuestRewardBefore,
        Func<HostMailAttachmentEvidence,bool>? verifyMailBefore,out int retainedIntentCount)
    {
        retainedIntentCount=0;
        var entry=Load();
        if(entry==null||HasOrdinaryOutputs(entry)||!noPhysicalMarkers())return false;
        string saved=readCheckpoint();
        if(!TryGetCheckpointBoundary(saved,entry,out int boundary,out var checkpoint)||checkpoint==null||
            !core.TryRestoreSave(saveId,checkpoint.State,out var state)||state==null)return false;
        string identity=JournalIdentity(entry);
        bool Verify()=>noPhysicalMarkers()&&readCheckpoint()==saved&&
            captureInventory() is { } view&&MatchesSavedBatchBoundary(entry,boundary,state,view,player,
                addressExists,verifyWildForagePresent,verifyQuestRewardBefore,verifyMailBefore);
        if(!Verify()||!Verify()||!noPhysicalMarkers()||readCheckpoint()!=saved)return false;
        var current=Load();
        if(current==null||JournalIdentity(current)!=identity)return false;
        return ConfirmRollbackBoundary(current,boundary,out retainedIntentCount);
    }

    /// <summary>只读识别各槽位匹配的历史边界，不授权恢复操作。</summary>
    /// <summary>从同一日志视图采集持久化边界、可恢复 Core 候选及库存历史证据。</summary>
    /// <summary>联合只读诊断；采集期间日志发生变化则拒绝结果。</summary>
    /// <summary>仅允许确认已持久化边界；候选前滚不得通过此授权。</summary>
    internal sealed record JointRollbackAuthorization(string SaveId,string CheckpointFingerprint,
        string JournalFingerprint,int Boundary);

    internal bool TryAuthorizeJointRollback(StardewGenetics.Core.Runtime.GeneticsCore core,
        string saved,GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,IReadOnlyList<HostCropHistoryBoundaryEvidence>?> collectCrops,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,bool> validateMarkers,
        out JointRollbackAuthorization? authorization,
        Func<InventoryAddress,bool>? ordinarySlotEmpty=null,string? savedConfirmation=null)
    {
        authorization=null;
        var entry=Load();
        if(entry==null||!TryGetCheckpointBoundary(saved,entry,out int persisted)||
            persisted>=HistoryOf(entry).Length+1||
            !MatchesOrdinaryRollbackBoundary(entry,persisted,ordinarySlotEmpty,savedConfirmation,saved))
            return false;
        string fingerprint=CheckpointFingerprint(JournalIdentity(entry));
        var analysis=AnalyzeJointHistory(core,saved,snapshot,addressExists,collectCrops,validateMarkers);
        var finalEntry=Load();
        if(analysis.Kind!=HostJointHistoryKind.UniqueBoundary||
            analysis.CommonBoundaries.Count!=1||analysis.CommonBoundaries[0]!=persisted||
            finalEntry==null||CheckpointFingerprint(JournalIdentity(finalEntry))!=fingerprint||
            !MatchesOrdinaryRollbackBoundary(finalEntry,persisted,ordinarySlotEmpty,savedConfirmation,saved))
            return false;
        var confirmed=Load();
        if(confirmed==null||CheckpointFingerprint(JournalIdentity(confirmed))!=fingerprint)return false;
        authorization=new(saveId,CheckpointFingerprint(saved),fingerprint,persisted);
        return true;
    }

    /// <summary>重新采集全部证据，不信任旧授权或旧库存快照。</summary>
    internal bool RevalidateJointRollback(JointRollbackAuthorization authorization,
        StardewGenetics.Core.Runtime.GeneticsCore core,string saved,
        GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,IReadOnlyList<HostCropHistoryBoundaryEvidence>?> collectCrops,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,bool> validateMarkers,
        Func<InventoryAddress,bool>? ordinarySlotEmpty=null,string? savedConfirmation=null)
        =>authorization!=null&&TryAuthorizeJointRollback(core,saved,snapshot,addressExists,
            collectCrops,validateMarkers,out var current,ordinarySlotEmpty,savedConfirmation)&&current==authorization;

    /// <summary>仅截断已证明未应用的日志后缀；不修改 Core、库存或 Crop。</summary>
    internal bool TryExecuteJointRollback(JointRollbackAuthorization authorization,
        StardewGenetics.Core.Runtime.GeneticsCore core,Func<string> readCheckpoint,
        Func<GeneticInventorySnapshot> captureInventory,Func<InventoryAddress,bool> addressExists,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,IReadOnlyList<HostCropHistoryBoundaryEvidence>?> collectCrops,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,bool> validateMarkers,
        Func<bool> noPhysicalMarkers,out int retainedIntentCount,
        Func<InventoryAddress,bool>? ordinarySlotEmpty=null,string? savedConfirmation=null)
    {
        retainedIntentCount=0;
        ArgumentNullException.ThrowIfNull(readCheckpoint);
        ArgumentNullException.ThrowIfNull(captureInventory);
        ArgumentNullException.ThrowIfNull(noPhysicalMarkers);
        if(authorization==null||!noPhysicalMarkers())return false;
        string saved=readCheckpoint();
        var inventory=captureInventory();
        if(!RevalidateJointRollback(authorization,core,saved,inventory,addressExists,
            collectCrops,validateMarkers,ordinarySlotEmpty,savedConfirmation))return false;
        // 截断后不得遗留失去日志证明的实体标记。
        if(!noPhysicalMarkers()||readCheckpoint()!=saved)return false;
        var latest=captureInventory();
        if(!MatchesInventoryAtBoundary(latest,authorization.Boundary,addressExists))return false;
        var entry=Load();
        if(entry==null||authorization.SaveId!=saveId||
            authorization.CheckpointFingerprint!=CheckpointFingerprint(saved)||
            authorization.JournalFingerprint!=CheckpointFingerprint(JournalIdentity(entry))||
            !TryGetCheckpointBoundary(saved,entry,out int boundary)||
            boundary!=authorization.Boundary)return false;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        if(boundary>=chain.Length||
            !MatchesOrdinaryRollbackBoundary(entry,boundary,ordinarySlotEmpty,savedConfirmation,saved))return false;
        var final=Load();
        if(final==null||JournalIdentity(final)!=JournalIdentity(entry))return false;
        try
        {
            if(boundary==0)DeleteJournal(entry);
            else Persist(RetainedBoundary(entry,chain,boundary));
            retainedIntentCount=boundary;
            return true;
        }
        catch
        {
            faulted=true;
            throw;
        }
    }

    /// <summary>将部分库存候选绑定到当前日志及检查点；不授权游戏实体写入。</summary>
    internal sealed record PartialRollbackCandidate(string SaveId,string CheckpointFingerprint,
        string JournalFingerprint,int Boundary,string TransactionId);

    internal bool TryIdentifyPartialRollback(StardewGenetics.Core.Runtime.GeneticsCore core,
        string saved,GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,IReadOnlyList<HostCropHistoryBoundaryEvidence>?> collectCrops,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,bool> validateMarkers,
        out PartialRollbackCandidate? candidate)
    {
        candidate=null;
        var entry=Load();
        if(entry==null||HasOrdinaryOutputs(entry))return false;
        string fingerprint=CheckpointFingerprint(JournalIdentity(entry));
        var history=ReadHistoryEvidence(entry);
        if(history.Count==0||!validateMarkers(history)||
            !TryCollectJointHistory(core,saved,snapshot,addressExists,entry,
                out int persisted,out var boundaries,out var inventory))return false;
        var crops=collectCrops(history);
        int? index=HostJointHistoryAnalyzer.FindPartialCandidate(history.Count,persisted,
            boundaries,inventory,crops,HostCropHistoryAnalyzer.CountExpectedPlots(history),
            inventory.Kind==HostInventoryHistoryKind.PartialCandidate&&
                inventory.PartialTransactionIndices.Count==1&&
                inventory.PartialTransactionIndices[0]>=0&&
                inventory.PartialTransactionIndices[0]<history.Count
                    ?history[inventory.PartialTransactionIndices[0]]
                    :inventory.Kind==HostInventoryHistoryKind.UniqueBoundary&&
                     inventory.CommonBoundaries.Count==1&&
                     inventory.CommonBoundaries[0]==persisted&&persisted>=0&&persisted<history.Count
                        ?history[persisted]:null,
            validateMarkers(history));
        var latest=Load();
        if(index==null||latest==null||
            CheckpointFingerprint(JournalIdentity(latest))!=fingerprint)return false;
        // 库存边界相同的较早 Core-only 存档不能授权回滚较新前态的游戏实体。
        var candidateEntry=HistoryOf(entry).Append(entry).ElementAt(index.Value);
        if(candidateEntry.BeforeCheckpointFingerprint!=CheckpointFingerprint(saved))return false;
        candidate=new(saveId,CheckpointFingerprint(saved),fingerprint,index.Value,
            history[index.Value].TransactionId);
        return true;
    }

    /// <summary>补偿过程中仅检查日志身份是否保持不变；不能替代实体证据复核。</summary>
    internal bool MatchesPartialRollbackIdentity(PartialRollbackCandidate candidate,string saved)
    {
        var entry=Load();
        if(candidate==null||entry==null||HasOrdinaryOutputs(entry)||candidate.SaveId!=saveId||
            candidate.CheckpointFingerprint!=CheckpointFingerprint(saved)||
            candidate.JournalFingerprint!=CheckpointFingerprint(JournalIdentity(entry))||
            !TryGetCheckpointBoundary(saved,entry,out int boundary)||boundary!=candidate.Boundary)
            return false;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        return boundary>=0&&boundary<chain.Length&&
            chain[boundary].Intent.Core.Id==candidate.TransactionId;
    }

    /// <summary>读取候选事务自身的作物证据，拒绝其他事务或已失效日志。</summary>
    internal HostTransactionHistoryEvidence? ReadCandidateCropEvidence(
        PartialRollbackCandidate candidate,string saved)
    {
        if(!MatchesPartialRollbackIdentity(candidate,saved))return null;
        var history=ReadHistoryEvidence();
        if(candidate.Boundary<0||candidate.Boundary>=history.Count)return null;
        var evidence=history[candidate.Boundary];
        if(evidence.TransactionId!=candidate.TransactionId||
            !MatchesPartialRollbackIdentity(candidate,saved))return null;
        return evidence;
    }

    /// <summary>从已识别候选对应的日志事务生成库存补偿计划，不执行实体写入。</summary>
    internal IReadOnlyList<InventorySlotChange>? PlanCandidateInventoryRollback(
        PartialRollbackCandidate candidate,string saved,GeneticInventorySnapshot snapshot,
        Func<InventoryAddress,bool> addressExists)
    {
        ArgumentNullException.ThrowIfNull(addressExists);
        if(!MatchesPartialRollbackIdentity(candidate,saved))return null;
        var entry=Load();
        if(entry==null||CheckpointFingerprint(JournalIdentity(entry))!=candidate.JournalFingerprint)
            return null;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        var changes=HostJointHistoryAnalyzer.PlanPartialInventoryRollback(
            chain[candidate.Boundary].Intent.Inventory,snapshot,addressExists);
        return MatchesPartialRollbackIdentity(candidate,saved)?changes:null;
    }

    internal sealed record CandidateCompensationPlan(PartialRollbackCandidate Candidate,
        IReadOnlyList<InventorySlotChange> InventoryChanges,HostTransactionHistoryEvidence CropEvidence);

    /// <summary>统一绑定库存补偿与作物证据；任一证据失效时拒绝整个计划。</summary>
    internal CandidateCompensationPlan? PlanCandidateCompensation(
        PartialRollbackCandidate candidate,string saved,GeneticInventorySnapshot snapshot,
        Func<InventoryAddress,bool> addressExists)
    {
        var evidence=ReadCandidateCropEvidence(candidate,saved);
        if(evidence==null)return null;
        var changes=PlanCandidateInventoryRollback(candidate,saved,snapshot,addressExists);
        if(changes==null||!MatchesPartialRollbackIdentity(candidate,saved))return null;
        return new(candidate,Array.AsReadOnly(changes.ToArray()),evidence);
    }

    /// <summary>从当前候选计划构造补偿动作；构造期间不允许执行实体写入。</summary>
    internal bool TryExecuteCandidateCompensation(PartialRollbackCandidate candidate,
        Func<string> readCheckpoint,GeneticInventorySnapshot snapshot,
        Func<InventoryAddress,bool> addressExists,
        Func<InventorySlotChange,HostJointCompensationBatch.Step?> inventoryStep,
        Func<HostTransactionHistoryEvidence,HostJointCompensationBatch.Step?> cropStep,
        Func<bool> authorizePhysical,Func<bool> verifyRestored,Action quarantine)
    {
        ArgumentNullException.ThrowIfNull(readCheckpoint);
        ArgumentNullException.ThrowIfNull(inventoryStep);
        ArgumentNullException.ThrowIfNull(cropStep);
        var plan=PlanCandidateCompensation(candidate,readCheckpoint(),snapshot,addressExists);
        if(plan==null)return false;
        var steps=new List<HostJointCompensationBatch.Step>();
        foreach(var change in plan.InventoryChanges)
        {
            var step=inventoryStep(change);
            if(step==null)return false;
            steps.Add(step);
        }
        var crop=cropStep(plan.CropEvidence);
        if(crop==null)return false;
        steps.Add(crop);
        return TryExecutePartialCompensation(plan.Candidate,readCheckpoint,steps,
            authorizePhysical,verifyRestored,quarantine);
    }

    /// <summary>执行已识别的部分补偿原型；每次写入复核日志身份及独立实体授权，不清理日志。</summary>
    internal bool TryExecutePartialCompensation(PartialRollbackCandidate candidate,
        Func<string> readCheckpoint,IReadOnlyList<HostJointCompensationBatch.Step> steps,
        Func<bool> authorizePhysical,Func<bool> verifyRestored,Action quarantine)
    {
        ArgumentNullException.ThrowIfNull(readCheckpoint);
        ArgumentNullException.ThrowIfNull(authorizePhysical);
        ArgumentNullException.ThrowIfNull(verifyRestored);
        bool Authorized()=>MatchesPartialRollbackIdentity(candidate,readCheckpoint())&&
            authorizePhysical()&&MatchesPartialRollbackIdentity(candidate,readCheckpoint());
        return HostJointCompensationBatch.Apply(steps,Authorized,
            ()=>verifyRestored()&&Authorized(),quarantine);
    }

    /// <summary>仅最终存档确认允许已授权持久物品换位；田间槽位仍按地址核验。</summary>
    private bool MatchesCommittedInventory(Entry entry,string saved,
        StardewGenetics.Core.Runtime.GeneticsCore core,GeneticInventorySnapshot snapshot,
        Func<InventoryAddress,bool> addressExists,string playerContainerId,
        HostGroundSaveOmissions? omissions=null)
    {
        if(!MatchesCheckpoint(saved,entry,HistoryOf(entry))||snapshot.AdapterId!="stardew.inventory"||
            !IsCanonicalPlayerSlot(new(snapshot.AdapterId,playerContainerId,"0"))||
            !GeneticInventoryValidation.Valid(snapshot)||
            !TryDecodeCheckpoint(saved,out var checkpoint)||checkpoint==null||
            !core.TryRestoreSave(saveId,checkpoint.State,out var committed)||committed==null||
            !GeneticInventoryValidation.MatchesLifecycle(snapshot,committed.Lifecycle))return false;

        var finalByMaterial=new Dictionary<string,GeneticInventorySlot?>(StringComparer.Ordinal);
        var cropProjection=new Dictionary<InventoryAddress,GeneticInventorySlot?>();
        bool inventoryTouched=false;
        foreach(var item in HistoryOf(entry).Append(entry))
        {
            var plan=item.Intent.Inventory;
            bool unified=IsUnifiedBindingInventoryOnly(item.Intent);
            bool deferredShop=HostShopDeferredEvidenceCodec.TryReadFromIntent(item.Intent,out _);
            var groundRemoval=ReadGroundRemoval(item);
            if(plan.AdapterId!=snapshot.AdapterId||plan.Changes==null||plan.Changes.Count==0)return false;
            var addresses=new HashSet<InventoryAddress>();
            var beforeMaterials=new HashSet<string>(StringComparer.Ordinal);
            var afterMaterials=new HashSet<string>(StringComparer.Ordinal);
            foreach(var change in plan.Changes)
            {
                if(change==null||change.Address==null||change.Address.AdapterId!=plan.AdapterId||
                    !addresses.Add(change.Address)||change.Before==change.After)return false;
                if(change.Before is { } before)
                {
                    if(before.Address!=change.Address||string.IsNullOrWhiteSpace(before.MaterialId)||
                        before.Quantity<=0||!beforeMaterials.Add(before.MaterialId))return false;
                    // 背包同一材料可换位，但不能以换位掩盖前一笔之后的数量变化或身份消失。
                    if(finalByMaterial.TryGetValue(before.MaterialId,out var previous)&&
                        (previous==null||previous.Quantity!=before.Quantity||
                         (HostPlantSlotAddress.TryParse(previous.Address,out _,out _,out _)||
                          HostPlantSlotAddress.TryParse(before.Address,out _,out _,out _))&&
                            previous.Address!=before.Address))return false;
                }
                if(change.After is { } after&&
                    (after.Address!=change.Address||string.IsNullOrWhiteSpace(after.MaterialId)||
                     after.Quantity<=0||!afterMaterials.Add(after.MaterialId)))return false;
                if(HostPlantSlotAddress.TryParse(change.Address,out _,out _,out _))
                {
                    if(cropProjection.TryGetValue(change.Address,out var previousCrop)&&
                        previousCrop!=change.Before)return false;
                    cropProjection[change.Address]=change.After;
                    if(unified)inventoryTouched=true;
                }
                else if(change.Before==null&&change.After is { } groundOutput&&
                    item.CoreCompleted&&item.State==InventoryApplyState.Applied&&
                    item.HarvestMutation is { } harvest&&
                    IsValidHarvestMutationEvidence(harvest,item.Intent)&&
                    HostGroundSlotAddress.TryParse(change.Address,out var groundLocation,out var groundId)&&
                    groundLocation==harvest.LocationName&&groundId==groundOutput.MaterialId&&
                    groundOutput.Quantity==1)
                {
                    // 已提交的地面收获仍使用同一材料对账：拾取后核对主机背包，
                    // 省略时核对同一保存证明，明确销毁时核对后续终止回执。
                    // 这不是跨存档重建或未提交事务回滚授权。
                    inventoryTouched=true;
                }
                else if(change.Before==null&&change.After is { } hutOutput&&
                    item.CoreCompleted&&item.State==InventoryApplyState.Applied&&
                    item.HarvestMutation is { } hutHarvest&&
                    IsValidHarvestMutationEvidence(hutHarvest,item.Intent)&&
                    HostInventoryAddressEvidence.TryStockSlot(change.Address,out var hutKind,out _,out _)&&
                    hutKind=="junimo-hut"&&hutOutput.Quantity>0)
                {
                    // 祝尼魔屋输出箱是持久库存，最终材料对账仍逐项核对实际槽位。
                    inventoryTouched=true;
                }
                else if(groundRemoval!=null&&change.Address==groundRemoval.Address)
                {
                    // 仅完整已提交的原版销毁回执可以证明临时地面槽已结束。
                    // 不将地面槽视作持久化容器，不放宽未提交事务或地面新建产物的恢复授权。
                    if(!addressExists(groundRemoval.Address)||
                        snapshot.Slots.Any(slot=>slot.Address==groundRemoval.Address||
                            slot.MaterialId==groundRemoval.MaterialId)||
                        !groundRemoval.MatchesTerminalMaterial(core.Bindings,committed.Lifecycle.Find))
                        return false;
                    inventoryTouched=true;
                }
                else
                {
                    bool movable=IsBatchInventoryOnly(item.Intent)||deferredShop;
                    if(movable?!IsAuthorizedBatchSlot(change.Address,playerContainerId):
                        !IsCanonicalPlayerSlot(change.Address)||change.Address.ContainerId!=playerContainerId)
                        return false;
                    inventoryTouched=true;
                }
            }
            // 同一事务先处理全部移除，再处理输出；允许事务内部合法的材料换位。
            foreach(var change in plan.Changes)
                if(change.Before is { } before)finalByMaterial[before.MaterialId]=null;
            foreach(var change in plan.Changes)
                if(change.After is { } after)
                {
                    if(finalByMaterial.ContainsKey(after.MaterialId)&&!beforeMaterials.Contains(after.MaterialId))
                        return false;
                    finalByMaterial[after.MaterialId]=after;
                }
        }
        if(!inventoryTouched)return false;
        var actualByAddress=snapshot.Slots.ToDictionary(slot=>slot.Address);
        var actualByMaterial=snapshot.Slots.ToDictionary(slot=>slot.MaterialId,StringComparer.Ordinal);
        var omittedByMaterial=omissions?.Slots.ToDictionary(slot=>slot.MaterialId,StringComparer.Ordinal);
        foreach(var crop in cropProjection)
            if(!addressExists(crop.Key)||actualByAddress.GetValueOrDefault(crop.Key)!=crop.Value)return false;
        foreach(var pair in finalByMaterial)
        {
            var material=committed.Lifecycle.Find(pair.Key);
            var trackedCarrier=material==null?committed.Lifecycle.FindCarrier(pair.Key):null;
            var actual=actualByMaterial.GetValueOrDefault(pair.Key);
            if(material==null&&trackedCarrier?.Carrier==null)return false;
            if(pair.Value is not { } expected)
            {
                string? terminalState=material?.State??trackedCarrier?.State;
                if(actual!=null||terminalState is not ("core.consumed" or "core.dead" or "core.destroyed"))
                    return false;
                continue;
            }
            // 已证明本次保存会省略的普通地面物品不是持久库存。
            // 只允许最终材料对账采用这份证据，不为历史回滚伪造物理槽位。
            int trackedQuantity=material!=null?material.Quantity:trackedCarrier!.Quantity;
            string trackedState=material!=null?material.State:trackedCarrier!.State;
            if(omittedByMaterial!=null&&omittedByMaterial.TryGetValue(pair.Key,out var omitted))
            {
                if(HostPlantSlotAddress.TryParse(expected.Address,out _,out _,out _)||
                    omitted.Quantity!=expected.Quantity||trackedQuantity!=expected.Quantity||
                    trackedState!="core.active"||
                    (actual!=null&&(actual!=omitted||!addressExists(actual.Address))))return false;
                continue;
            }
            if(actual==null||actual.Quantity!=expected.Quantity||trackedQuantity!=expected.Quantity||
                trackedState is not ("core.active" or "core.stored")||!addressExists(actual.Address))return false;
            if(HostPlantSlotAddress.TryParse(expected.Address,out _,out _,out _)||
                HostInventoryAddressEvidence.TryStockSlot(expected.Address,out var expectedKind,out _,out _)&&
                    expectedKind=="junimo-hut")
            {
                if(actual.Address!=expected.Address)return false;
            }
            else if(!IsPersistentMovableSlot(actual.Address,playerContainerId))
                return false;
        }
        return true;
    }

    /// <summary>
    /// 提交确认必须由 Core 候选、库存历史、回执/检查点边界与自然实体状态共同证明；
    /// 含野生采集条目时缺少实体证明回调或任一条目未证明一律拒绝。
    /// </summary>
    private bool ValidateCommittedWildForage(StardewGenetics.Core.Runtime.GeneticsCore core,
        string saved,Entry entry,IReadOnlyList<HostTransactionHistoryEvidence> history,
        Func<HostWildForagePickupEvidence,CoreSaveState,bool>? verifyWildForageRemoved)
    {
        var chain=HistoryOf(entry).Append(entry).ToArray();
        var wild=new List<(HostTransactionHistoryEvidence Item,HostWildForagePickupEvidence Evidence)>();
        foreach(var item in history)
        {
            if(item==null||item.Index<0||item.Index>=chain.Length)return false;
            var intent=chain[item.Index].Intent;
            if(!HostWildForagePickupEvidenceCodec.MentionsForagePickup(intent.Core?.Events))
                continue;
            if(!HostWildForagePickupEvidenceCodec.TryReadFromIntent(intent,out var forage)||forage==null)
                return false;
            if(verifyWildForageRemoved==null||!HostCropHistoryAnalyzer.IsCommittedFounder(item)||
                forage.TransactionId!=item.TransactionId)return false;
            wild.Add((item,forage));
        }
        if(wild.Count==0)return true;
        if(!TryDecodeCheckpoint(saved,out var checkpoint)||checkpoint==null||
            !core.TryRestoreSave(saveId,checkpoint.State,out var committed)||committed==null)return false;
        foreach(var (_,forage) in wild)
            if(!verifyWildForageRemoved!(forage,committed))return false;
        return true;
    }

    private bool ValidateCommittedSpecialChannels(StardewGenetics.Core.Runtime.GeneticsCore core,
        string saved,Entry entry,IReadOnlyList<HostTransactionHistoryEvidence> history,
        Func<HostSpecialOrderRewardEvidence,CoreSaveState,bool>? verifyQuestRewardClaimed,
        Func<HostMailAttachmentEvidence,CoreSaveState,bool>? verifyMailClaimed)
    {
        var chain=HistoryOf(entry).Append(entry).ToArray();
        var quest=new List<(HostTransactionHistoryEvidence Item,HostSpecialOrderRewardEvidence Evidence)>();
        var mail=new List<(HostTransactionHistoryEvidence Item,HostMailAttachmentEvidence Evidence)>();
        foreach(var item in history)
        {
            if(item==null||item.Index<0||item.Index>=chain.Length)return false;
            var intent=chain[item.Index].Intent;
            if(HostSpecialOrderRewardEvidenceCodec.MentionsQuestReward(intent.Core?.Events))
            {
                if(!HostSpecialOrderRewardEvidenceCodec.TryReadFromIntent(intent,out var evidence)||evidence==null)
                    return false;
                if(!HostCropHistoryAnalyzer.IsCommittedFounder(item)||evidence.TransactionId!=item.TransactionId)
                    return false;
                quest.Add((item,evidence));
            }
            if(HostMailAttachmentEvidenceCodec.MentionsMailAttachment(intent.Core?.Events))
            {
                if(!HostMailAttachmentEvidenceCodec.TryReadFromIntent(intent,out var evidence)||evidence==null)
                    return false;
                if(!HostCropHistoryAnalyzer.IsCommittedFounder(item)||evidence.TransactionId!=item.TransactionId)
                    return false;
                mail.Add((item,evidence));
            }
        }
        if(quest.Count==0&&mail.Count==0)return true;
        if(!TryDecodeCheckpoint(saved,out var checkpoint)||checkpoint==null||
            !core.TryRestoreSave(saveId,checkpoint.State,out var committed)||committed==null)return false;
        foreach(var (_,evidence) in quest)
            if(verifyQuestRewardClaimed==null||!verifyQuestRewardClaimed(evidence,committed))return false;
        foreach(var (_,evidence) in mail)
            if(verifyMailClaimed==null||!verifyMailClaimed(evidence,committed))return false;
        return true;
    }

    internal HostJointHistoryAnalysis AnalyzeJointHistory(
        StardewGenetics.Core.Runtime.GeneticsCore core,string saved,
        GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,IReadOnlyList<HostCropHistoryBoundaryEvidence>?> collectCrops,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,bool> validateMarkers,
        bool allowCommittedFinalEntries=false,string? committedPlayerContainerId=null,
        HostGroundSaveOmissions? omissions=null,
        Func<HostWildForagePickupEvidence,CoreSaveState,bool>? verifyWildForageRemoved=null,
        Func<HostSpecialOrderRewardEvidence,CoreSaveState,bool>? verifyQuestRewardClaimed=null,
        Func<HostMailAttachmentEvidence,CoreSaveState,bool>? verifyMailClaimed=null)
    {
        ArgumentNullException.ThrowIfNull(collectCrops);
        ArgumentNullException.ThrowIfNull(validateMarkers);
        HostJointHistoryAnalysis Reject()=>new(HostJointHistoryKind.Unknown,Array.Empty<int>());
        var entry=Load();
        if(entry==null)return Reject();
        string fingerprint=JournalIdentity(entry);
        var history=ReadHistoryEvidence(entry);
        if(history.Count==0||!validateMarkers(history))return Reject();
        bool exact=TryCollectJointHistory(core,saved,snapshot,addressExists,entry,
            out int persisted,out var candidates,out var inventory);
        // 仅完整最终检查点可采用材料身份对账，不产生任何可回滚或前滚的历史边界。
        if(omissions!=null&&!allowCommittedFinalEntries)return Reject();
        if(omissions!=null)exact=false;
        if(allowCommittedFinalEntries&&committedPlayerContainerId!=null&&
            (!exact||inventory?.CommonBoundaries.Contains(history.Count)!=true)&&
            MatchesCommittedInventory(entry,saved,core,snapshot,addressExists,committedPlayerContainerId,omissions))
        {
            persisted=history.Count;
            candidates=new[]{persisted};
            inventory=new(HostInventoryHistoryKind.UniqueBoundary,new[]{persisted},Array.Empty<int>());
            exact=true;
        }
        if(!exact)return Reject();
        if(!ValidateCommittedWildForage(core,saved,entry,history,verifyWildForageRemoved))return Reject();
        if(!ValidateCommittedSpecialChannels(core,saved,entry,history,verifyQuestRewardClaimed,verifyMailClaimed))return Reject();
        var crops=collectCrops(history);
        if(crops==null||!validateMarkers(history))return Reject();
        // 标记验证可能触发外部观察，必须在所有回调结束后复核日志身份。
        var finalEntry=Load();
        if(finalEntry==null||JournalIdentity(finalEntry)!=fingerprint)return Reject();
        // 只有最终持久化确认才允许纯背包登记及已提交移除证据，不扩大候选回滚授权。
        bool allowFinalEntries=allowCommittedFinalEntries&&persisted==history.Count;
        return HostJointHistoryAnalyzer.Analyze(history.Count,persisted,candidates,
            inventory,crops,HostCropHistoryAnalyzer.CountExpectedPlots(history,allowFinalEntries),true,
            allowNoCropPlots:allowFinalEntries&&history.All(item=>
                HostCropHistoryAnalyzer.IsCommittedFounder(item)||HostCropHistoryAnalyzer.IsCommittedGroundRemoval(item)||
                HostCropHistoryAnalyzer.IsCommittedBatch(item)));
    }

    internal bool TryCollectJointHistory(StardewGenetics.Core.Runtime.GeneticsCore core,
        string saved,GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists,
        out int persistedBoundary,out IReadOnlyList<int> coreBoundaries,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HostInventoryHistoryAnalysis? inventory)
        =>TryCollectJointHistory(core,saved,snapshot,addressExists,Load(),
            out persistedBoundary,out coreBoundaries,out inventory);

    private bool TryCollectJointHistory(StardewGenetics.Core.Runtime.GeneticsCore core,
        string saved,GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists,Entry? entry,
        out int persistedBoundary,out IReadOnlyList<int> coreBoundaries,
        [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HostInventoryHistoryAnalysis? inventory)
    {
        persistedBoundary=0;
        coreBoundaries=Array.Empty<int>();
        inventory=null;
        ArgumentNullException.ThrowIfNull(core);
        ArgumentNullException.ThrowIfNull(addressExists);
        if(entry==null||!TryGetCheckpointBoundary(saved,entry,out int persisted))return false;
        string identity=JournalIdentity(entry);
        var evidence=InspectInventoryHistory(snapshot,addressExists,entry);
        if(evidence==null)return false;

        // 地址观察是外部回调：结束后重新读取并核验同一日志、同一已保存边界。
        var latest=Load();
        if(latest==null||JournalIdentity(latest)!=identity||
            !TryGetCheckpointBoundary(saved,latest,out int confirmed,out var checkpoint)||
            confirmed!=persisted||checkpoint==null||
            !core.TryRestoreSave(saveId,checkpoint.State,out var restored)||restored==null)return false;

        // 以前为每个 boundary 从 persisted 重读全部候选，形成二次解压/校验。
        // 顺序检查完整后缀，每个候选只解码和恢复一次；失败不得返回部分候选授权。
        var chain=HistoryOf(latest).Append(latest).ToArray();
        for(int i=persisted;i<chain.Length;i++)
        {
            if(!TryReadBoundaryCandidate(chain[i],requireCompleted:i<chain.Length-1,out var state)||
                state==null||!core.TryRestoreSave(saveId,state,out restored)||restored==null)
                return false;
        }
        inventory=HostInventoryHistoryAnalyzer.Analyze(evidence,chain.Length);
        coreBoundaries=HostBoundarySet.FromRanges(new[]{(persisted,chain.Length)});
        persistedBoundary=persisted;
        return true;
    }

    internal IReadOnlyList<HostInventoryHistoryEvidence>? InspectInventoryHistory(
        GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists)
    {
        ArgumentNullException.ThrowIfNull(addressExists);
        return InspectInventoryHistory(snapshot,addressExists,Load());
    }

    private IReadOnlyList<HostInventoryHistoryEvidence>? InspectInventoryHistory(
        GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists,Entry? entry)
    {
        if(entry==null||!GeneticInventoryValidation.Valid(snapshot))return null;
        var chain=HistoryOf(entry).Append(entry).ToArray();
        var histories=new Dictionary<InventoryAddress,List<(int Boundary,GeneticInventorySlot? Slot)>>();
        for(int index=0;index<chain.Length;index++)
        {
            var plan=chain[index].Intent.Inventory;
            if(plan.AdapterId!=snapshot.AdapterId||plan.Changes==null||plan.Changes.Count==0)
                return null;
            var seen=new HashSet<InventoryAddress>();
            foreach(var change in plan.Changes)
            {
                if(change==null||change.Address==null||change.Address.AdapterId!=plan.AdapterId||
                    !addressExists(change.Address)||!seen.Add(change.Address)||
                    change.Before==change.After||
                    (change.Before!=null&&change.Before.Address!=change.Address)||
                    (change.After!=null&&change.After.Address!=change.Address))
                    return null;
                if(!histories.TryGetValue(change.Address,out var history))
                {
                    history=new(){(0,change.Before)};
                    histories.Add(change.Address,history);
                }
                if(history[^1].Slot!=change.Before)return null;
                history.Add((index+1,change.After));
            }
        }
        var actual=snapshot.Slots.ToDictionary(slot=>slot.Address);
        var result=new List<HostInventoryHistoryEvidence>();
        foreach(var pair in histories)
        {
            var matches=new List<(int Start,int End)>();
            var history=pair.Value;
            for(int index=0;index<history.Count;index++)
            {
                if(history[index].Slot!=actual.GetValueOrDefault(pair.Key))continue;
                int end=index+1<history.Count?history[index+1].Boundary-1:chain.Length;
                matches.Add((history[index].Boundary,end));
            }
            result.Add(new(pair.Key,HostBoundarySet.FromRanges(matches)));
        }
        return Array.AsReadOnly(result.ToArray());
    }

    /// <summary>比较已验证遗传库存视图与日志中的受影响槽位；不作为持久化证明。</summary>
    internal HostInventoryEvidence InspectInventory(GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool>? addressExists=null)
    {
        var entry=Load();
        if(entry==null||!GeneticInventoryValidation.Valid(snapshot))return HostInventoryEvidence.Invalid;
        var slots=snapshot.Slots.ToDictionary(s=>s.Address);
        var projection=new Dictionary<InventoryAddress,(GeneticInventorySlot? Before,GeneticInventorySlot? After)>();
        foreach(var item in HistoryOf(entry).Append(entry))
        {
            var plan=item.Intent.Inventory;
            if(plan.AdapterId!=snapshot.AdapterId||plan.Changes==null||plan.Changes.Count==0)
                return HostInventoryEvidence.Invalid;
            var addresses=new HashSet<InventoryAddress>();
            foreach(var change in plan.Changes)
            {
                if(change==null||change.Address==null||change.Address.AdapterId!=plan.AdapterId||
                    addressExists!=null&&!addressExists(change.Address)||
                    !addresses.Add(change.Address)||change.Before==change.After||
                    (change.Before!=null&&change.Before.Address!=change.Address)||
                    (change.After!=null&&change.After.Address!=change.Address))
                    return HostInventoryEvidence.Invalid;
                if(projection.TryGetValue(change.Address,out var previous))
                {
                    if(previous.After!=change.Before)return HostInventoryEvidence.Invalid;
                    projection[change.Address]=(previous.Before,change.After);
                }
                else projection.Add(change.Address,(change.Before,change.After));
            }
        }
        bool before=true,after=true;
        foreach(var pair in projection)
        {
            var actual=slots.GetValueOrDefault(pair.Key);
            before &= actual==pair.Value.Before;
            after &= actual==pair.Value.After;
        }
        return before&&after?HostInventoryEvidence.MixedOrDifferent:
            before?HostInventoryEvidence.Before:after?HostInventoryEvidence.After:HostInventoryEvidence.MixedOrDifferent;
    }

    /// <summary>验证当前待处理事务之前的精确检查点；旧日志缺少基线指纹时拒绝确认。</summary>
    internal bool MatchesBeforeCheckpoint(string saved)
    {
        var entry=Load();
        return entry?.BeforeCheckpointFingerprint is {Length:64} fingerprint&&
            string.Equals(fingerprint,CheckpointFingerprint(saved),StringComparison.Ordinal);
    }

    /// <summary>只比较当前待处理事务涉及的槽位；地址必须由宿主确认仍存在。</summary>
    internal HostInventoryEvidence InspectCurrentIntentInventory(
        GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists)
    {
        ArgumentNullException.ThrowIfNull(addressExists);
        var entry=Load();
        if(entry==null||!GeneticInventoryValidation.Valid(snapshot)||
            snapshot.AdapterId!=entry.Intent.Inventory.AdapterId||
            entry.Intent.Inventory.Changes==null||entry.Intent.Inventory.Changes.Count==0)
            return HostInventoryEvidence.Invalid;
        var slots=snapshot.Slots.ToDictionary(slot=>slot.Address);
        bool before=true,after=true;
        var addresses=new HashSet<InventoryAddress>();
        foreach(var change in entry.Intent.Inventory.Changes)
        {
            if(change==null||change.Address==null||!addresses.Add(change.Address)||
                change.Address.AdapterId!=snapshot.AdapterId||!addressExists(change.Address)||
                change.Before==change.After||
                (change.Before!=null&&change.Before.Address!=change.Address)||
                (change.After!=null&&change.After.Address!=change.Address))
                return HostInventoryEvidence.Invalid;
            var actual=slots.GetValueOrDefault(change.Address);
            before &= actual==change.Before;
            after &= actual==change.After;
        }
        return before?HostInventoryEvidence.Before:after?HostInventoryEvidence.After:HostInventoryEvidence.MixedOrDifferent;
    }

    /// <summary>
    /// 逐槽检查当前待处理意图，保留部分应用时每个槽位的精确前态/后态证据。
    /// 返回 null 表示日志、快照或物理地址证据无效；MixedOrDifferent 表示该槽不匹配任一预期状态。
    /// 本方法只分类证据，不授权自动修改物品或 Crop。
    /// </summary>
    internal IReadOnlyList<HostInventoryChangeEvidence>? InspectCurrentIntentChanges(
        GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists)
    {
        ArgumentNullException.ThrowIfNull(addressExists);
        var entry=Load();
        if(entry==null||!GeneticInventoryValidation.Valid(snapshot)||
            snapshot.AdapterId!=entry.Intent.Inventory.AdapterId||
            entry.Intent.Inventory.Changes==null||entry.Intent.Inventory.Changes.Count==0)
            return null;

        var slots=snapshot.Slots.ToDictionary(slot=>slot.Address);
        var addresses=new HashSet<InventoryAddress>();
        var evidence=new List<HostInventoryChangeEvidence>(entry.Intent.Inventory.Changes.Count);
        foreach(var change in entry.Intent.Inventory.Changes)
        {
            if(change==null||change.Address==null||!addresses.Add(change.Address)||
                change.Address.AdapterId!=snapshot.AdapterId||!addressExists(change.Address)||
                change.Before==change.After||
                (change.Before!=null&&change.Before.Address!=change.Address)||
                (change.After!=null&&change.After.Address!=change.Address))
                return null;

            var actual=slots.GetValueOrDefault(change.Address);
            var state=actual==change.Before?HostInventoryEvidence.Before:
                actual==change.After?HostInventoryEvidence.After:
                HostInventoryEvidence.MixedOrDifferent;
            evidence.Add(new(change.Address,state));
        }
        return Array.AsReadOnly(evidence.ToArray());
    }

    /// <summary>仅在加载存档的最终 Core、库存及全部历史地块边界一致且无遗留标记时确认日志。</summary>
    internal bool TryConfirmJointCommit(StardewGenetics.Core.Runtime.GeneticsCore core,
        string savedCheckpoint,GeneticInventorySnapshot snapshot,Func<InventoryAddress,bool> addressExists,
        Func<IReadOnlyList<HostTransactionHistoryEvidence>,IReadOnlyList<HostCropHistoryBoundaryEvidence>?> collectCrops,
        Func<bool> noPhysicalMarkers,string? committedPlayerContainerId=null,bool clearJournal=true,
        Func<bool>? verifyOrdinaryOutputs=null,HostGroundSaveOmissions? omissions=null,
        bool loadedOmissions=false,
        Func<HostWildForagePickupEvidence,CoreSaveState,bool>? verifyWildForageRemoved=null,
        Func<HostSpecialOrderRewardEvidence,CoreSaveState,bool>? verifyQuestRewardClaimed=null,
        Func<HostMailAttachmentEvidence,CoreSaveState,bool>? verifyMailClaimed=null)
    {
        ArgumentNullException.ThrowIfNull(noPhysicalMarkers);
        if(snapshot.Slots.Any(slot=>slot.Address.SlotId=="cursor"&&IsCanonicalPlayerSlot(slot.Address,true)||
            IsTransientStock(slot.Address)))return false;
        // 没有同一检查点的完整省略证明时，仍禁止将活体 Debris 视为持久库存。
        if(omissions==null)
        {
            if(HostGroundSlotAddress.ContainsTransientSlots(snapshot))return false;
        }
        else
        {
            if(!omissions.MatchesInventory(snapshot,loadedOmissions)||
                !TryDecodeCheckpoint(savedCheckpoint,out var decoded)||decoded==null||
                !core.TryRestoreSave(saveId,decoded.State,out var state)||state==null)return false;
            try{HostGroundSaveOmissions.Decode(omissions.Encode(),savedCheckpoint,state);}
            catch{return false;}
        }
        // TryConfirmJournal 在全部取证回调结束后重新核验同一日志和完整回执链，
        // 不允许使用清理前的旧证据删除已被替换的日志。
        return TryConfirmJournalCore(savedCheckpoint,chain=>
        {
            bool ordinary=chain.Any(item=>item.OrdinaryHarvestOutputs!=null);
            if(ordinary&&(verifyOrdinaryOutputs==null||!verifyOrdinaryOutputs()))return false;
            var analysis=AnalyzeJointHistory(core,savedCheckpoint,snapshot,addressExists,
                collectCrops,_=>noPhysicalMarkers(),allowCommittedFinalEntries:true,
                committedPlayerContainerId:committedPlayerContainerId,omissions:omissions,
                verifyWildForageRemoved:verifyWildForageRemoved,
                verifyQuestRewardClaimed:verifyQuestRewardClaimed,
                verifyMailClaimed:verifyMailClaimed);
            return analysis.Kind==HostJointHistoryKind.UniqueBoundary&&
                analysis.CommonBoundaries.Count==1&&
                analysis.CommonBoundaries[0]==chain.Length&&
                (!ordinary||verifyOrdinaryOutputs!());
        },clearJournal,allowOrdinaryOutputs:verifyOrdinaryOutputs!=null);
    }

    /// <summary>仅在加载的游戏存档同时证明核心检查点和完整库存计划均已提交后清除日志。</summary>
    internal bool TryConfirmCommit(string savedCheckpoint,GeneticInventorySnapshot inventory,
        Func<InventoryAddress,bool> addressExists)
    {
        ArgumentNullException.ThrowIfNull(addressExists);
        if(HostGroundSlotAddress.ContainsTransientSlots(inventory))return false;
        return TryConfirmJournalCore(savedCheckpoint,_=>
            InspectInventory(inventory,addressExists)==HostInventoryEvidence.After,clearJournal:true);
    }

    /// <summary>仅在加载的游戏存档证明待处理事务的检查点与库存均未应用时撤销日志尾项。</summary>
    internal bool TryConfirmRollback(string savedCheckpoint,GeneticInventorySnapshot inventory,
        Func<InventoryAddress,bool> addressExists)=>TryConfirmRollback(savedCheckpoint,inventory,addressExists,
            null,null);

    /// <summary>
    /// 带野生采集实体状态证明的日志回滚确认：历史已提交野生事务必须已移除原实体，
    /// 当前待回滚野生事务必须仍保留原实体；含野生证据时缺少证明即 fail-closed。
    /// </summary>
    internal bool TryConfirmRollback(string savedCheckpoint,GeneticInventorySnapshot inventory,
        Func<InventoryAddress,bool> addressExists,
        Func<HostWildForagePickupEvidence,bool>? verifyWildForageCommittedRemoved,
        Func<HostWildForagePickupEvidence,bool>? verifyWildForagePendingPresent,
        Func<HostSpecialOrderRewardEvidence,bool>? verifyQuestRewardBefore=null,
        Func<HostMailAttachmentEvidence,bool>? verifyMailBefore=null)
    {
        var entry=Load();
        if(entry==null||HasOrdinaryOutputs(entry)||!MatchesBeforeCheckpoint(savedCheckpoint)||
            InspectCurrentIntentInventory(inventory,addressExists)!=HostInventoryEvidence.Before)
            return false;
        var history=HistoryOf(entry);
        foreach(var prior in history)
            if(HostWildForagePickupEvidenceCodec.TryReadFromIntent(prior.Intent,out var committed)&&
                committed!=null&&(verifyWildForageCommittedRemoved==null||
                    !verifyWildForageCommittedRemoved(committed)))return false;
        if(HostWildForagePickupEvidenceCodec.TryReadFromIntent(entry.Intent,out var pending)&&pending!=null&&
            (verifyWildForagePendingPresent==null||!verifyWildForagePendingPresent(pending)))return false;
        if(HostSpecialOrderRewardEvidenceCodec.TryReadFromIntent(entry.Intent,out var pendingQuest)&&
            pendingQuest!=null&&(verifyQuestRewardBefore==null||!verifyQuestRewardBefore(pendingQuest)))
            return false;
        if(HostMailAttachmentEvidenceCodec.TryReadFromIntent(entry.Intent,out var pendingMail)&&
            pendingMail!=null&&(verifyMailBefore==null||!verifyMailBefore(pendingMail)))
            return false;
        try
        {
            if(history.Length==0)DeleteJournal(entry);
            else
            {
                var previous=history[^1];
                var previousHistory=history.Length==1
                    ?Array.Empty<Entry>()
                    :history[..^1];
                // 指纹字段与日志保存在同一文件，不能单独作为前序提交证明。
                // 必须重新证明加载的游戏检查点确实等于前序 Core 候选及其完整回执链，
                // 并证明物理库存等于该前缀的投影，之后才允许截断当前未提交尾项。
                if(!previous.CoreCompleted||previous.State!=InventoryApplyState.Applied||
                    !MatchesCheckpoint(savedCheckpoint,previous,previousHistory)||
                    !MatchesInventoryAtBoundary(inventory,history.Length,addressExists))
                    return false;
                Persist(RetainedBoundary(entry,history,history.Length));
            }
            return true;
        }
        catch{faulted=true;throw;}
    }

    /// <summary>
    /// 旧 QuickSave 保存了绑定实体却漏存 Core 检查点时，在精确旧边界之后统一重放所有
    /// 已提交且仅涉及库存/作物实体的尾链（含拆分、合并、种植、收获、移除、消耗与绑定恢复）。
    /// 外部经济/任务/邮件/商店渠道仍由各自证据路径处理。候选会话独立于游戏；最终实体证明通过才交付，且不清理日志。
    /// </summary>
    internal bool TryRestoreCommittedInventoryTail(StardewGenetics.Core.Runtime.GeneticsCore core,
        string? savedCheckpoint,Func<HostSaveSession,bool> verifyLoadedEntities,out HostSaveSession? recovered)
    {
        recovered=null;
        ArgumentNullException.ThrowIfNull(verifyLoadedEntities);
        var entry=Load();
        if(entry==null)return false;
        var identity=JournalIdentity(entry);
        var chain=HistoryOf(entry).Append(entry).ToArray();
        var candidate=HostSaveSession.Open(core,saveId,savedCheckpoint);
        try
        {
            string checkpoint=savedCheckpoint??candidate.Capture();
            if(!TryGetCheckpointBoundary(checkpoint,entry,out int boundary)||boundary>=chain.Length)
                return false;
            CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
                core.TryRestoreSave(saveId,snapshot,out var restored)?restored:null;
            var transactions=new CoreTransactions(candidate.Store,Restore);
            for(int i=boundary;i<chain.Length;i++)
            {
                var item=chain[i];
                if(!IsRecoverableInventoryOrCropOnly(item)||
                    item.BeforeCheckpointFingerprint!=CheckpointFingerprint(checkpoint)||
                    !TryUnpackIntent(item.Intent,out var intent)||intent==null)
                    return false;
                if(transactions.Commit(intent.Core).Status!=TransactionStatus.Committed)return false;
                checkpoint=candidate.Capture();
            }
            if(!MatchesCheckpoint(checkpoint,entry,HistoryOf(entry))||
                !verifyLoadedEntities(candidate)||candidate.Capture()!=checkpoint)return false;
            var latest=Load();
            if(latest==null||JournalIdentity(latest)!=identity||!MatchesCheckpoint(checkpoint))return false;
            recovered=candidate;
            return true;
        }
        finally
        {
            if(recovered==null)candidate.Dispose();
        }
    }

    /// <summary>
    /// Reverse completeness matters: a clean scan alone does not prove all active/stored
    /// records are represented. No missing or duplicate material/carrier is accepted.
    /// </summary>
    internal static bool MatchesCompleteSavedInventory(CoreSaveSnapshot checkpoint,
        CoreSaveState restored,GeneticInventorySnapshot inventory)
    {
        if(checkpoint.SaveId!=restored.SaveId||
            !GeneticInventoryValidation.MatchesLifecycle(inventory,restored.Lifecycle))return false;
        var expected=checkpoint.Lifecycle.Materials
            .Where(m=>m.State is "core.active" or "core.stored")
            .Select(m=>(Id:m.Record.MaterialId,Quantity:m.Quantity))
            .Concat((checkpoint.Lifecycle.Carriers??Array.Empty<TrackedCarrier>())
                .Where(c=>c.State is "core.active" or "core.stored")
                .Select(c=>(Id:c.Carrier.MaterialId,Quantity:c.Quantity))).ToArray();
        var actual=inventory.Slots.ToDictionary(slot=>slot.MaterialId,slot=>slot.Quantity,StringComparer.Ordinal);
        return expected.Length==actual.Count&&expected.All(x=>
            x.Id!=null&&actual.TryGetValue(x.Id,out int quantity)&&quantity==x.Quantity);
    }

    /// <summary>
    /// A valid selected save can be an older or different history from the last journal.
    /// Only complete, nonconflicting evidence and an independently verified physical
    /// checkpoint authorize archiving; no game/Core entity is replayed or rewritten.
    /// </summary>
    internal bool TryArchiveDetachedCheckpoint(string saved,Func<bool> verifyLoadedEntities)
    {
        if(Inspect(saved)!=HostRecoveryStatus.Uncertain||
            !TryDecodeCheckpoint(saved,out var checkpoint)||checkpoint==null)return false;
        var entry=Load();
        if(entry==null||!entry.CoreCompleted||entry.State!=InventoryApplyState.Applied)return false;
        var receipts=checkpoint.Receipts.ToDictionary(r=>r.Id,StringComparer.Ordinal);
        var byRevision=checkpoint.Receipts.ToDictionary(r=>r.Revision);
        var chain=HistoryOf(entry).Append(entry).ToArray();
        // 所选存档严格早于整条未确认事务链：它不可能包含这些事务，且稍后仍会经
        // verifyLoadedEntities 独立核验完整库存/检查点/标记。只有此时可把已完成的
        // 后续分支日志归档，让玩家回到该有效存档，而不是整个遗传会话被永久隔离。
        bool strictlyOlder=checkpoint.State.Revision<chain.Min(item=>item.Intent.Core.ExpectedRevision);
        bool detached=false;
        foreach(var item in chain)
        {
            var intent=item.Intent.Core;
            long revision=intent.ExpectedRevision+1;
            if(!item.CoreCompleted||item.State!=InventoryApplyState.Applied||
                !TryDecodeCandidate(intent,out var candidate)||candidate==null||
                candidate.SaveId!=saveId||candidate.Revision!=revision||
                (item.InitialHarvestCheckpoint!=null&&!snapshots.TryRead(item.InitialHarvestCheckpoint,out _)))
                return false;
            if(receipts.TryGetValue(intent.Id,out var receipt))
            {
                if(receipt.Revision!=revision||receipt.Fingerprint!=intent.Fingerprint||
                    intent.Events==null||receipt.Events.Count!=intent.Events.Count||
                    !receipt.Events.Zip(intent.Events,(actual,expected)=>expected!=null&&
                        actual.Type==expected.Type&&actual.SubjectId==expected.SubjectId&&
                        actual.Payload==expected.Payload).All(match=>match))return false;
            }
            // 只有同一修订上的不同回执才证明所选存档属于另一条历史。
            else if(byRevision.TryGetValue(revision,out var other)&&other.Id!=intent.Id)
                detached=true;
            else if(strictlyOlder)detached=true;
            else return false;
        }
        // Fully included receipts followed by otherwise unrecognized Core history are
        // also superseded by an independently complete selected save.
        if(!detached&&checkpoint.State.Revision<=entry.Intent.Core.ExpectedRevision+1)return false;
        if(!verifyLoadedEntities())return false;
        // Keep a complete, independently readable archive, with the original file's
        // dependency suffixes. Publish the archive main last; delete the live journal
        // only after verifying the exact loaded entities again.
        string archive=path+".detached-"+Guid.NewGuid().ToString("N");
        try
        {
            string original=files.ReadAllText(path);
            var dependencies=files.EnumerateSnapshotFiles(path).ToList();
            if(files.Exists(HistoryPath))dependencies.Add(HistoryPath);
            foreach(string source in dependencies)
            {
                string destination=archive+source[path.Length..];
                string contents=files.ReadAllText(source);
                files.WriteTemporaryAndFlush(destination,contents);
                files.ReplaceTemporary(destination);
                if(files.ReadAllText(destination)!=contents)return false;
            }
            files.WriteTemporaryAndFlush(archive,original);
            files.ReplaceTemporary(archive);
            if(files.ReadAllText(archive)!=original||files.ReadAllText(path)!=original||
                !verifyLoadedEntities())return false;
            DeleteJournal(entry);
            return true;
        }
        catch(IOException){return false;}
        catch(UnauthorizedAccessException){return false;}
    }

    /// <summary>跨会话只读分类；除无日志外均须人工或独立库存证据协调。</summary>
    internal HostRecoveryStatus Inspect(string? saved)
    {
        try
        {
            var entry=Load();
            if(entry==null)return HostRecoveryStatus.Clear;
            if(saved==null)return HostRecoveryStatus.Uncertain;
            if(!TryDecodeCheckpoint(saved,out var checkpoint)||checkpoint==null||
                checkpoint.State.SaveId!=saveId)return HostRecoveryStatus.InvalidEvidence;
            if(MatchesCheckpoint(saved))return HostRecoveryStatus.CheckpointMatches;
            if(TryGetCheckpointBoundary(saved,out var persistedCount)&&
                persistedCount<HistoryOf(entry).Length+1)
                return HostRecoveryStatus.CheckpointBeforeIntent;
            if(MatchesBeforeCheckpoint(saved)||
                (HistoryOf(entry).Length==0&&entry.BeforeCheckpointFingerprint==null&&
                 checkpoint.State.Revision==entry.Intent.Core.ExpectedRevision&&
                 !checkpoint.Receipts.Any(r=>r.Id==entry.Intent.Core.Id)))
                return HostRecoveryStatus.CheckpointBeforeIntent;
            return HostRecoveryStatus.Uncertain;
        }
        catch(Exception){return HostRecoveryStatus.InvalidEvidence;}
    }

    /// <summary>合并检查点与库存证据；匹配仅代表候选恢复方向，不授权修改数据。</summary>
    internal static HostRecoveryDecision Decide(HostRecoveryStatus checkpoint,HostInventoryEvidence inventory)
        =>(checkpoint,inventory) switch
        {
            (HostRecoveryStatus.Clear,_)=>HostRecoveryDecision.OpenSession,
            (HostRecoveryStatus.CheckpointMatches,HostInventoryEvidence.After)=>HostRecoveryDecision.AwaitCommitProof,
            (HostRecoveryStatus.CheckpointBeforeIntent,HostInventoryEvidence.Before)=>HostRecoveryDecision.AwaitRollbackProof,
            _=>HostRecoveryDecision.Quarantine
        };

    /// <summary>核验同一完整事务链；保存前只读预检，实际持久化确认后才允许清除。</summary>
    internal bool TryConfirmJournal(string savedCheckpoint,Func<IReadOnlyList<JointInventoryIntent>,bool> verifyDurableJournal,
        bool clearJournal=true)
    {
        ArgumentNullException.ThrowIfNull(verifyDurableJournal);
        return TryConfirmJournalCore(savedCheckpoint,chain=>
        {
            var intents=new List<JointInventoryIntent>(chain.Length);
            foreach(var item in chain)
            {
                if(!TryUnpackIntent(item.Intent,out var intent)||intent==null||
                    (item.InitialHarvestCheckpoint!=null&&!snapshots.TryRead(item.InitialHarvestCheckpoint,out _)))return false;
                intents.Add(intent);
            }
            return verifyDurableJournal(intents.AsReadOnly());
        },clearJournal);
    }

    private bool TryConfirmJournalCore(string savedCheckpoint,Func<Entry[],bool> verify,bool clearJournal,
        bool allowOrdinaryOutputs=false)
    {
        var entry=Load();
        if(entry==null||(!allowOrdinaryOutputs&&HasOrdinaryOutputs(entry))||
            !MatchesCheckpoint(savedCheckpoint,entry,HistoryOf(entry)))return false;
        var serialized=JournalIdentity(entry);
        var chain=HistoryOf(entry).Append(entry).ToArray();
        // 生产最终确认仅需要事务数、回执和实体证据，不必把所有候选快照同时加载至内存。
        if(!verify(chain))return false;

        // The verifier may perform multiple disk/game reads. Re-read the journal before
        // deleting it so a changed/replaced transaction chain cannot be removed using
        // proof that was collected for an earlier snapshot.
        var latest=Load();
        if(latest==null||!string.Equals(serialized,JournalIdentity(latest),StringComparison.Ordinal)||
            !MatchesCheckpoint(savedCheckpoint,latest,HistoryOf(latest)))return false;
        if(!clearJournal)return true;
        // 不允许在核验回调期间替换或损坏独立快照后使用旧证据删除日志。
        foreach(var item in HistoryOf(latest).Append(latest))
        {
            if(!TryDecodeCandidate(item.Intent.Core,out var candidate)||candidate==null||
                candidate.SaveId!=saveId||candidate.Revision!=item.Intent.Core.ExpectedRevision+1)return false;
            if(item.InitialHarvestCheckpoint is { } storedBefore&&
                (!snapshots.TryRead(storedBefore,out var raw)||raw==null||
                 item.BeforeCheckpointFingerprint!=CheckpointFingerprint(raw)||
                 !TryDecodeInitialCheckpoint(raw,item.Intent,out _)))return false;
        }
        try{DeleteJournal(latest);return true;}
        catch{faulted=true;throw;}
    }

    /// <summary>仅在可信的持久化检查确认同一事务后清除日志；不使用内存快照代替磁盘确认。</summary>
    internal bool TryConfirmCheckpoint(string transactionId,Func<JointInventoryIntent,bool> verifyDurableCheckpoint)
    {
        var entry=Load();
        if(entry==null||HasOrdinaryOutputs(entry)||entry.Intent.Core.Id!=transactionId||!entry.CoreCompleted||
            entry.State!=InventoryApplyState.Applied||HistoryOf(entry).Length!=0||
            !TryUnpackIntent(entry.Intent,out var intent)||intent==null||!verifyDurableCheckpoint(intent))return false;
        var latest=Load();
        if(latest==null||JournalIdentity(latest)!=JournalIdentity(entry)||
            !TryUnpackIntent(latest.Intent,out _)||
            (latest.InitialHarvestCheckpoint!=null&&!snapshots.TryRead(latest.InitialHarvestCheckpoint,out _)))return false;
        try{DeleteJournal(latest);return true;}
        catch{faulted=true;throw;}
    }
}
