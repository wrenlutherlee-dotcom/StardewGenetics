using System.Text.Json;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Core.Integration;

/// <summary>读取指定成熟周期的持久化受精结果，不执行新的遗传计算。</summary>
public static class PollinationOffspringReceipt
{
    /// <summary>验证无供粉或无配子的终止授粉回执；此类周期不需要受精。</summary>
    public static bool IsTerminalWithoutTransfer(ICoreTransactionStore store,string materialId,long cycle)
    {
        if(store==null||string.IsNullOrWhiteSpace(materialId)||cycle<0)return false;
        var id=PollinationCycleIdentity.Create(materialId,cycle);
        var receipt=store.Find(id);
        if(receipt==null||receipt.Id!=id||receipt.Fingerprint!=id||
            receipt.Revision>store.Read().Revision||store.Find(id+":fertilize")!=null||
            receipt.Events.Count(e=>e.Type=="core.pollination")!=1)return false;
        var entry=receipt.Events.Single(e=>e.Type=="core.pollination");
        if(entry.SubjectId!=materialId)return false;
        try
        {
            using var json=JsonDocument.Parse(entry.Payload);
            var root=json.RootElement;
            return root.ValueKind==JsonValueKind.Object&&
                root.TryGetProperty("cycle",out var savedCycle)&&savedCycle.ValueKind==JsonValueKind.Number&&
                savedCycle.TryGetInt64(out var value)&&value==cycle&&
                root.TryGetProperty("status",out var status)&&status.ValueKind==JsonValueKind.Number&&
                status.TryGetInt32(out var code)&&
                (code==(int)PollinationStatus.NoDonor||code==(int)PollinationStatus.NoGamete||
                    code==(int)PollinationStatus.Failed)&&
                root.TryGetProperty("transferId",out var transfer)&&transfer.ValueKind==JsonValueKind.Null;
        }
        catch(JsonException){return false;}
    }

    /// <summary>仅接受匹配植株、事务身份及唯一受精事件的结果。</summary>
    public static bool TryRead(ICoreTransactionStore store,string materialId,long cycle,
        out ReproductionOutcome? outcome)
    {
        outcome=null;
        if(store==null||string.IsNullOrWhiteSpace(materialId)||cycle<0)return false;
        var transferId=PollinationCycleIdentity.Create(materialId,cycle);
        var id=transferId+":fertilize";
        var transfer=store.Find(transferId);
        var receipt=store.Find(id);
        if(transfer==null||receipt==null||receipt.Id!=id||receipt.Fingerprint!=id||
            transfer.Revision>=receipt.Revision||receipt.Revision>store.Read().Revision||
            receipt.Events.Count(e=>e.Type=="core.pollination.fertilized")!=1)return false;
        var entry=receipt.Events.Single(e=>e.Type=="core.pollination.fertilized");
        if(entry.Type!="core.pollination.fertilized"||entry.SubjectId!=materialId)return false;
        try
        {
            var result=JsonSerializer.Deserialize<ReproductionOutcome>(entry.Payload);
            if(result==null||!Enum.IsDefined(typeof(ReproductionStatus),result.Status)||
                (result.Status==ReproductionStatus.Formed&&result.Offspring==null))return false;
            outcome=result;
            return true;
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
    }
}
