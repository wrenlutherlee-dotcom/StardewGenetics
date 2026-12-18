using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Materials;

namespace StardewGenetics.Core.History;

public sealed partial class LifecycleService
{
    private bool Available(string id,GeneticTime time,out TrackedMaterial? material)
    {
        material=null;
        return ValidTime(time)&&materials.TryGetValue(id,out material)&&
            (material.State=="core.active"||material.State=="core.stored")&&
            time.ClockId==material.UpdatedAt.ClockId&&time.Tick>=material.UpdatedAt.Tick;
    }
    private bool BatchEvents(params string[] ids)=>sequence<=long.MaxValue-ids.Length&&
        ids.Distinct(StringComparer.Ordinal).Count()==ids.Length&&ids.All(ValidEvent);
    private bool NewBatch(string id)=>!string.IsNullOrWhiteSpace(id)&&!materials.ContainsKey(id)&&!carriers.ContainsKey(id);
    private void RecordBatch(string id,TrackedMaterial old,int amount,string next,GeneticTime time,string eventId,string operation,string? detail)
    {
        materials[id]=old with {Quantity=amount,State=next,UpdatedAt=time};
        Append(id,eventId,time,operation,old.State,next,amount,detail,old.Level!=HistoryLevel.Off);
    }
    /// <summary>拆分保留遗传信息，创建独立批次身份。</summary>
    public GeneticRecord? SplitBatch(string sourceId,string newId,int quantity,GeneticTime time,string sourceEvent,string newEvent)
    {
        if(!Available(sourceId,time,out var source)||source==null||source.BiologicalStatus!=BiologicalStatus.Unknown||quantity<=0||quantity>=source.Quantity||
            !NewBatch(newId)||!BatchEvents(sourceEvent,newEvent))return null;
        var child=OperationRegistry.Snapshot(source.Record with {MaterialId=newId});
        RecordBatch(sourceId,source,source.Quantity-quantity,source.State,time,sourceEvent,"core.batch.split",newId);
        materials.Add(newId,new(child,source.State,quantity,source.Level,time,time));
        Append(newId,newEvent,time,"core.batch.split_created",null,source.State,quantity,sourceId,source.Level!=HistoryLevel.Off);
        RecordOrigin(newId,BatchOriginKind.Split,new BatchContribution(sourceId,quantity));
        return OperationRegistry.Snapshot(child);
    }
    /// <summary>合并两个完整批次。旧批次保留为已消耗历史记录。</summary>
    public GeneticRecord? MergeBatches(string firstId,string secondId,string newId,MaterialMergeService merge,
        MergePolicy policy,GeneticTime time,string firstEvent,string secondEvent,string newEvent,string? mixedFamilyId=null)
    {
        if(!Available(firstId,time,out var first)||first==null)return null;
        return MergeBatches(firstId,secondId,newId,first.Quantity,merge,policy,time,
            firstEvent,secondEvent,newEvent,mixedFamilyId);
    }

    /// <summary>将来源批次的指定数量合入完整接收批次；未转入的来源保留原身份及遗传记录。</summary>
    public GeneticRecord? MergeBatches(string firstId,string secondId,string newId,int quantity,MaterialMergeService merge,
        MergePolicy policy,GeneticTime time,string firstEvent,string secondEvent,string newEvent,string? mixedFamilyId=null)
    {
        if(firstId==secondId||!Available(firstId,time,out var first)||first==null||
            !Available(secondId,time,out var second)||second==null||first.State!=second.State||
            first.BiologicalStatus!=BiologicalStatus.Unknown||second.BiologicalStatus!=BiologicalStatus.Unknown||
            !NewBatch(newId)||!BatchEvents(firstEvent,secondEvent,newEvent)||
            quantity<=0||quantity>first.Quantity||quantity>int.MaxValue-second.Quantity)return null;
        var plan=merge.Prepare(first.Record,second.Record,policy,mixedFamilyId);
        if(!plan.Allowed||plan.Material==null||validation.Validate(plan.Material).Count!=0)return null;
        var child=OperationRegistry.Snapshot(plan.Material with {MaterialId=newId});
        var level=(HistoryLevel)Math.Max((int)first.Level,(int)second.Level);
        bool all=quantity==first.Quantity;
        RecordBatch(firstId,first,all?first.Quantity:first.Quantity-quantity,all?"core.consumed":first.State,time,firstEvent,
            all?"core.batch.merged":"core.batch.merge_transferred",newId);
        RecordBatch(secondId,second,second.Quantity,"core.consumed",time,secondEvent,"core.batch.merged",newId);
        materials.Add(newId,new(child,first.State,quantity+second.Quantity,level,time,time));
        Append(newId,newEvent,time,"core.batch.merge_created",null,first.State,quantity+second.Quantity,
            System.Text.Json.JsonSerializer.Serialize(new[]{firstId,secondId}),level!=HistoryLevel.Off);
        RecordOrigin(newId,BatchOriginKind.Merge,new BatchContribution(firstId,quantity),new BatchContribution(secondId,second.Quantity));
        return OperationRegistry.Snapshot(child);
    }
    /// <summary>部分消耗保留剩余数量；全部消耗保留终止批次历史数量。</summary>
    public bool ConsumeBatch(string id,int quantity,GeneticTime time,string eventId)
    {
        if(!Available(id,time,out var source)||source==null||quantity<=0||quantity>source.Quantity||!BatchEvents(eventId))return false;
        bool all=quantity==source.Quantity;
        RecordBatch(id,source,all?source.Quantity:source.Quantity-quantity,all?"core.consumed":source.State,
            time,eventId,"core.batch.consume",quantity.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return true;
    }
}
