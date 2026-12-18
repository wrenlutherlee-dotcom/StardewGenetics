using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>供恢复日志只读核验的工程联合事务白名单：事件载荷与库存计划必须精确对应，不授权提交或补偿</summary>
internal static class HostEngineeringIntentValidation
{
    private static bool Text(string? value)=>!string.IsNullOrWhiteSpace(value);

    private static bool ValidPhysicalSlot(InventoryAddress? address)
    {
        if(address==null||address.AdapterId!=HostEngineeringAddress.AdapterId)return false;
        if(HostInventoryAddressEvidence.TryChestSlot(address,out _,out _,out _,out _))return true;
        if(address.ContainerId==null||!address.ContainerId.StartsWith("player:",StringComparison.Ordinal))
            return false;
        string id=address.ContainerId["player:".Length..];
        return long.TryParse(id,NumberStyles.Integer,CultureInfo.InvariantCulture,out long parsed)&&
            parsed>=0&&parsed.ToString(CultureInfo.InvariantCulture)==id&&
            HostEngineeringAddress.TryParseSlotIndex(address.SlotId,out _);
    }

    private static bool ValidSlot(InventoryAddress? address)=>
        ValidPhysicalSlot(address)||HostGeneBankAddress.IsCanonical(address);

    internal static bool IsEngineeringInventoryOnly(JointInventoryIntent? intent)
    {
        if(intent?.Core?.Events is not {Count:1} events||events[0] is not { } evt||
            intent.Inventory is not { } plan||plan.Changes==null||plan.Changes.Count==0||
            evt.Type is not ("core.engineering.extract" or "core.engineering.edit")||
            plan.AdapterId!=HostEngineeringAddress.AdapterId||plan.TransactionId!=intent.Core.Id||
            !Text(evt.Payload)||!Text(evt.SubjectId))return false;
        try
        {
            var payload=JsonSerializer.Deserialize<HostEngineeringEventPayload>(evt.Payload);
            if(payload==null||payload.Plan==null||payload.ResultId!=evt.SubjectId||
                !Text(payload.RequestId)||!Text(payload.RequestFingerprint)||!Text(payload.RulesRevision)||
                !Text(payload.SourceId)||!Text(payload.ResultId)||!Text(payload.ResultItemId)||
                payload.SourceId==payload.ResultId||
                !Enum.IsDefined(typeof(HostEngineeringTrackedKind),0)||
                payload.GoldBaseCost<0||payload.ModificationSurcharge<0||payload.GoldCost<0||
                payload.MoneyBefore<0||payload.MoneyAfter<0||payload.MoneyAfter>payload.MoneyBefore||
                payload.MoneyBefore-payload.MoneyAfter!=payload.GoldCost||
                payload.Plan.TransactionId!=plan.TransactionId||payload.Plan.AdapterId!=plan.AdapterId||
                payload.Plan.ExpectedRevision!=plan.ExpectedRevision||
                !payload.Plan.Changes.SequenceEqual(plan.Changes)||
                !Text(payload.ResultKind)||!Text(payload.ResultSpeciesId)||
                !Text(payload.TraceId)||!payload.PlanToken.StartsWith("sg-engineering-plan-v1:",StringComparison.Ordinal))
                return false;
            bool extract=evt.Type=="core.engineering.extract";
            if(extract!=(payload.Kind=="extract"))return false;
            if(extract)
            {
                if(payload.ResultKind!="InheritanceCarrier"||!Text(payload.ResultDefinitionId)||
                    payload.BlankConsumed!=1||payload.CarrierConsumptions.Count!=0||
                    payload.BlankChanges==null||payload.BlankChanges.Count!=1)
                    return false;
                var blank=payload.BlankChanges[0];
                if(blank==null||!ValidPhysicalSlot(blank.Address)||!Text(blank.ItemId)||
                    blank.BeforeQuantity<1||blank.AfterQuantity!=blank.BeforeQuantity-1)return false;
            }
            else
            {
                if(payload.ResultKind!="GeneticMaterial"||payload.BlankConsumed!=0||
                    payload.CarrierConsumptions.Count==0||payload.BlankChanges==null||
                    payload.BlankChanges.Count!=0)return false;
            }
            if(payload.CarrierConsumptions==null)return false;
            var carrierIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var consumption in payload.CarrierConsumptions)
                if(consumption==null||!Text(consumption.CarrierMaterialId)||consumption.Quantity<=0||
                    consumption.CarrierMaterialId==payload.SourceId||
                    consumption.CarrierMaterialId==payload.ResultId||
                    !carrierIds.Add(consumption.CarrierMaterialId))return false;

            var addresses=new HashSet<InventoryAddress>();
            foreach(var change in plan.Changes)
            {
                if(change==null||change.Address==null||!ValidSlot(change.Address)||
                    !addresses.Add(change.Address)||change.Before==change.After||
                    (change.Before!=null&&(change.Before.Address!=change.Address||
                        change.Before.Quantity<=0||!Text(change.Before.MaterialId)))||
                    (change.After!=null&&(change.After.Address!=change.Address||
                        change.After.Quantity<=0||!Text(change.After.MaterialId)))||
                    change.OutputQuality!=null||change.OutputFlowerColor!=null)return false;
            }

            // 结果槽必须唯一，数量 1，不能与来源或承运载体相同身份。
            var resultChanges=plan.Changes.Where(c=>c.After?.MaterialId==payload.ResultId).ToArray();
            if(resultChanges.Length!=1)return false;
            var resultChange=resultChanges[0];
            if(resultChange.After!.Quantity!=1||
                resultChange.Before!=null&&resultChange.Before.MaterialId==payload.ResultId)return false;
            if(resultChange.Before!=null&&resultChange.Before.MaterialId!=payload.SourceId&&
                !carrierIds.Contains(resultChange.Before.MaterialId))return false;

            var expectedAddresses=new HashSet<InventoryAddress>{resultChange.Address};
            bool sourceFound=false;
            foreach(var change in plan.Changes)
            {
                if(change.Before?.MaterialId==payload.SourceId)
                {
                    if(sourceFound||change.After!=null&&
                        (change.After.MaterialId!=payload.SourceId&&change.After.MaterialId!=payload.ResultId))
                        return false;
                    if(change.After?.MaterialId==payload.SourceId)
                    {
                        if(change.After.Quantity!=change.Before.Quantity-1)return false;
                    }
                    else if(change.Before.Quantity!=1)return false;
                    sourceFound=true;
                    continue;
                }
                if(change.Before!=null&&carrierIds.Contains(change.Before.MaterialId))
                {
                    int consumed=payload.CarrierConsumptions.Single(c=>
                        c.CarrierMaterialId==change.Before.MaterialId).Quantity;
                    if(change.After?.MaterialId==change.Before.MaterialId)
                    {
                        if(change.After.Quantity!=change.Before.Quantity-consumed)return false;
                    }
                    else if(change.After==null)
                    {
                        if(change.Before.Quantity!=consumed)return false;
                    }
                    else if(change.After.MaterialId==payload.ResultId)
                    {
                        if(change.Before.Quantity!=consumed)return false;
                    }
                    else return false;
                    continue;
                }
                if(change==resultChange&&change.Before==null)continue;
                if(change.After?.MaterialId==payload.ResultId)continue;
                return false;
            }
            if(!sourceFound)return false;
            // 结果与来源/载体槽位必须落在合法物理/种质库地址；普通空白载体改变只允许物理槽。
            return plan.Changes.All(change=>change.Address!=null&&ValidSlot(change.Address));
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(InvalidOperationException){return false;}
    }
}
