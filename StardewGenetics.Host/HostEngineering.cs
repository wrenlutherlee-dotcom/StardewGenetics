using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>Host/核心无关的稳定物品 ModData 键；与旧材料绑定及新遗传承载物绑定保持一致</summary>
internal static class HostEngineeringKeys
{
    internal const string MaterialBinding="StardewGenetics.Host/material";
    internal const string CarrierBinding="StardewGenetics.Host/inheritanceCarrier";
}

/// <summary>B6.2 即时工程稳定错误代码；所有预览/执行失败均不产生部分资源或身份变化</summary>
internal static class HostEngineeringErrors
{
    internal const string InvalidRequest="host.engineering.invalid_request";
    internal const string InvalidState="host.engineering.invalid_state";
    internal const string InventoryInvalid="host.engineering.inventory_invalid";
    internal const string SourceChanged="host.engineering.source_changed";
    internal const string TargetChanged="host.engineering.target_changed";
    internal const string RoleInvalid="host.engineering.role_invalid";
    internal const string CarrierChanged="host.engineering.carrier_changed";
    internal const string CarrierInsufficient="host.engineering.carrier_insufficient";
    internal const string BlankCarrierInsufficient="host.engineering.blank_carrier_insufficient";
    internal const string InvalidStackBinding="host.engineering.invalid_stack_binding";
    internal const string ContainerUnsupported="host.engineering.container_unsupported";
    internal const string ContainerForbidden="host.engineering.container_forbidden";
    internal const string ContainerUnavailable="host.engineering.container_unavailable";
    internal const string TargetInvalid="host.engineering.target_invalid";
    internal const string NoOutputSpace="host.engineering.no_output_space";
    internal const string GoldInsufficient="host.engineering.gold_insufficient";
    internal const string Locked="host.engineering.locked";
    internal const string FeePolicyUnavailable="host.engineering.policy_unavailable";
    internal const string PlanChanged="host.engineering.plan_changed";
    internal const string RequestConflict="host.request.conflict";
    internal const string StaleRevision="host.engineering.stale_revision";
    internal const string TransactionRejected="host.engineering.transaction_rejected";
    internal const string PreviewStale="host.engineering.preview_stale";
    internal const string Internal="host.engineering.internal";
}

/// <summary>工程容器与槽位的规范地址解析；不接受其他玩家、共享、冰箱、特殊或自动化容器</summary>
internal static class HostEngineeringAddress
{
    internal const string AdapterId="stardew.inventory";
    internal const string PlayerPublic="player";
    internal const string GeneBankPublic="gene-bank";
    internal const string GeneBankInternal="gene-bank";

    internal static bool TryNormalizeRequestContainer(string? value,string playerContainerId,out string publicId)
    {
        publicId=string.Empty;
        if(string.IsNullOrWhiteSpace(value))return false;
        if(value==PlayerPublic||value==playerContainerId)
        {
            publicId=PlayerPublic;
            return true;
        }
        if(value==GeneBankPublic)
        {
            publicId=GeneBankPublic;
            return true;
        }
        if(value.StartsWith("chest:",StringComparison.Ordinal)&&
            TryParseChestContainer(value,out string location,out int x,out int y))
        {
            publicId=HostInventoryAddressEvidence.ChestSlot(location,x,y,0).ContainerId;
            return true;
        }
        return false;
    }

    internal static bool TryParseChestContainer(string? value,out string location,out int x,out int y)
    {
        location=string.Empty;x=y=0;
        if(string.IsNullOrWhiteSpace(value)||!value.StartsWith("chest:",StringComparison.Ordinal))return false;
        var parts=value.Split(':');
        if(parts.Length!=3)return false;
        var tile=parts[2].Split(',');
        if(tile.Length!=2||
            !int.TryParse(tile[0],NumberStyles.None,CultureInfo.InvariantCulture,out x)||
            !int.TryParse(tile[1],NumberStyles.None,CultureInfo.InvariantCulture,out y))return false;
        try
        {
            location=Uri.UnescapeDataString(parts[1]);
            if(string.IsNullOrWhiteSpace(location))return false;
            string canonical=HostInventoryAddressEvidence.ChestSlot(location,x,y,0).ContainerId;
            return canonical==value;
        }
        catch{return false;}
    }

    internal static string SlotText(int index)=>index.ToString(CultureInfo.InvariantCulture);

    internal static bool TryParseSlotIndex(string? slot,out int index)
    {
        index=-1;
        return !string.IsNullOrWhiteSpace(slot)&&
            int.TryParse(slot,NumberStyles.None,CultureInfo.InvariantCulture,out index)&&
            index>=0&&SlotText(index)==slot;
    }

    internal static InventoryAddress Physical(string internalContainerId,int index)=>
        new(AdapterId,internalContainerId,SlotText(index));

    internal static InventoryAddress GeneBank(string recordId)=>HostGeneBankAddress.Create(recordId);
}

internal enum HostEngineeringContainerKind { Player, GeneBank, Chest }

internal sealed record HostEngineeringContainerMeta(
    string PublicId,
    string InternalContainerId,
    HostEngineeringContainerKind Kind,
    int Capacity,
    string? Location=null,
    int X=-1,
    int Y=-1);

internal enum HostEngineeringTrackedKind { Material, Carrier }

internal sealed record HostEngineeringSlotData(
    InventoryAddress Address,
    bool Exists,
    bool Empty,
    string? ItemId=null,
    int Quantity=0,
    int MaximumStack=0,
    int Quality=0,
    HostGeneBankColor? Color=null,
    IReadOnlyList<KeyValuePair<string,string>>? ModData=null,
    string? Fingerprint=null,
    string? BindingRaw=null,
    string? CarrierBindingRaw=null,
    string? TrackedId=null,
    HostEngineeringTrackedKind? TrackedKind=null,
    string? SpeciesId=null,
    GeneticMaterialKind? MaterialKind=null,
    string? CarrierDefinitionId=null,
    bool IsBlankCarrier=false,
    bool Invalid=false)
{
    internal IReadOnlyList<KeyValuePair<string,string>> Data=>ModData??Array.Empty<KeyValuePair<string,string>>();

    internal ObservedInventorySlot? Observation()
    {
        if(Empty||Invalid||TrackedKind==null||string.IsNullOrWhiteSpace(TrackedId))return null;
        if(TrackedKind==HostEngineeringTrackedKind.Material)
            return new ObservedInventorySlot(Address,BindingRaw,Quantity,SpeciesId,MaterialKind,Fingerprint,
                RequireSpeciesMapping:true);
        return new ObservedInventorySlot(Address,null,Quantity,PhysicalFingerprint:Fingerprint,
            RequireSpeciesMapping:false)
        {
            InheritanceCarrierBinding=CarrierBindingRaw,
            CarrierResourceId=ItemId
        };
    }

    internal HostGeneBankTemplate? Template()
    {
        if(Empty||Invalid||string.IsNullOrWhiteSpace(ItemId))return null;
        return new HostGeneBankTemplate(ItemId!,Quality,Color,
            Data.Where(p=>p.Key!=HostEngineeringKeys.MaterialBinding&&p.Key!=HostEngineeringKeys.CarrierBinding));
    }
}

internal sealed record HostEngineeringInventoryView(
    long Revision,
    IReadOnlyList<HostEngineeringContainerMeta> Containers,
    IReadOnlyList<HostEngineeringSlotData> Slots)
{
    internal HostEngineeringContainerMeta? FindContainer(string? publicId)=>
        Containers.FirstOrDefault(c=>c.PublicId==publicId);

    internal HostEngineeringSlotData? FindSlot(InventoryAddress address)=>
        Slots.FirstOrDefault(s=>s.Address==address);

    internal HostEngineeringSlotData? FindSlot(string publicId,string slot)
    {
        var container=FindContainer(publicId);
        if(container==null)return null;
        if(container.Kind==HostEngineeringContainerKind.GeneBank)
            return FindSlot(HostEngineeringAddress.GeneBank(slot));
        if(!HostEngineeringAddress.TryParseSlotIndex(slot,out int index)||index>=container.Capacity)
            return null;
        return FindSlot(HostEngineeringAddress.Physical(container.InternalContainerId,index));
    }

    internal IReadOnlyList<HostEngineeringSlotData> ContainerSlots(string publicId)
    {
        var container=FindContainer(publicId);
        if(container==null)return Array.Empty<HostEngineeringSlotData>();
        return Slots.Where(s=>s.Address.ContainerId==container.InternalContainerId)
            .OrderBy(s=>s.Address.SlotId,StringComparer.Ordinal).ToArray();
    }

    internal GeneticInventorySnapshot Snapshot()
    {
        var slots=new List<GeneticInventorySlot>();
        foreach(var slot in Slots)
        {
            if(slot==null||slot.Empty||slot.Invalid||slot.TrackedKind==null||
                string.IsNullOrWhiteSpace(slot.TrackedId))continue;
            slots.Add(new GeneticInventorySlot(slot.Address,slot.TrackedId!,slot.Quantity));
        }
        var ordered=slots.OrderBy(s=>s.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(s=>s.Address.SlotId,StringComparer.Ordinal).ToArray();
        return new GeneticInventorySnapshot(HostEngineeringAddress.AdapterId,Revision,ordered);
    }

    internal IReadOnlyList<ObservedInventorySlot> Observations()
    {
        var list=new List<ObservedInventorySlot>();
        foreach(var slot in Slots)
            if(slot?.Observation() is { } observation)list.Add(observation);
        return list.AsReadOnly();
    }

    internal string ComputeHash()
    {
        var normalized=new
        {
            Containers=Containers.OrderBy(c=>c.PublicId,StringComparer.Ordinal).Select(c=>new
            {
                c.PublicId,c.InternalContainerId,c.Kind,c.Capacity,c.Location,c.X,c.Y
            }).ToArray(),
            Slots=Slots.OrderBy(s=>s.Address.ContainerId,StringComparer.Ordinal)
                .ThenBy(s=>s.Address.SlotId,StringComparer.Ordinal).Select(s=>new
                {
                    s.Address.ContainerId,s.Address.SlotId,s.Exists,s.Empty,s.ItemId,s.Quantity,
                    s.MaximumStack,s.Quality,
                    Color=s.Color==null?null:new[]{s.Color.Red,s.Color.Green,s.Color.Blue,s.Color.Alpha},
                    ModData=s.Data.OrderBy(p=>p.Key,StringComparer.Ordinal)
                        .Select(p=>new[]{p.Key,p.Value}).ToArray(),
                    s.Fingerprint,s.BindingRaw,s.CarrierBindingRaw,s.TrackedId,s.TrackedKind,
                    s.SpeciesId,s.MaterialKind,s.CarrierDefinitionId,s.IsBlankCarrier,s.Invalid
                }).ToArray()
        };
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(normalized)));
    }
}

internal sealed record HostEngineeringEnvironment(
    long PlayerId,
    long GameDay,
    int TimeOfDay,
    string? Season,
    string? EquipmentId=null);

internal sealed record HostEngineeringPlainChange(
    InventoryAddress Address,
    string ItemId,
    int BeforeQuantity,
    int AfterQuantity,
    string? BeforeFingerprint,
    string? AfterFingerprint);

internal enum HostEngineeringPhysicalWriteKind { Remove, ReduceQuantity, CreateResult }

internal sealed record HostEngineeringPhysicalWrite(
    InventoryAddress Address,
    string PublicContainer,
    int SlotIndex,
    HostEngineeringPhysicalWriteKind Kind,
    string? ExpectedItemId,
    int ExpectedQuantity,
    string? ExpectedFingerprint,
    string? ExpectedBindingRaw,
    string? ExpectedCarrierBindingRaw,
    int AfterQuantity,
    string? AfterItemId,
    HostGeneBankTemplate? AfterTemplate,
    bool AfterCarrier,
    string? AfterTrackedId,
    string? AfterCarrierResourceId);

internal sealed record HostEngineeringResultDetails(
    string Kind,
    string SpeciesId,
    int? Ploidy,
    string? DefinitionId,
    string? ResourceId,
    string? LocusId,
    string? AlleleId,
    IReadOnlyList<HostEngineeringChangePreview> Changes);

/// <summary>工程联合事务事件载荷；用于恢复日志/回执白名单校验与持久幂等重放结果读取</summary>
internal sealed record HostEngineeringEventPayload(
    string Kind,
    string RulesRevision,
    string RequestId,
    string RequestFingerprint,
    string SourceId,
    string ResultId,
    string ResultKind,
    string ResultItemId,
    string? ResultSpeciesId,
    string? ResultDefinitionId,
    string TraceId,
    int BlankConsumed,
    IReadOnlyList<HostEngineeringCarrierConsumptionPayload> CarrierConsumptions,
    IReadOnlyList<HostEngineeringPlainChange> BlankChanges,
    int GoldBaseCost,
    int ModificationSurcharge,
    int GoldCost,
    int MoneyBefore,
    int MoneyAfter,
    GeneticInventoryPlan Plan,
    GeneticTime Time,
    string PlanToken="");

internal sealed record HostEngineeringCarrierConsumptionPayload(string CarrierMaterialId,int Quantity);

internal sealed class HostEngineeringPlan
{
    internal bool Prepared {get;init;}
    internal bool Blocked {get;init;}
    internal bool Unlocked {get;init;}=true;
    internal IReadOnlyList<string> FailedUnlocks {get;init;}=Array.Empty<string>();
    internal string? ErrorCode {get;init;}
    internal string? CoreErrorCode {get;init;}
    internal HostEngineeringOperation? Operation {get;init;}
    internal long CoreRevision {get;init;}
    internal GeneticInventorySnapshot? Baseline {get;init;}
    internal GeneticInventorySnapshot? Projected {get;init;}
    internal GeneticInventoryPlan? Inventory {get;init;}
    internal PreparedTransaction? Core {get;init;}
    internal Func<CoreSaveState,bool>? ApplyCore {get;init;}
    internal IReadOnlyList<GeneticEventDraft> Events {get;init;}=Array.Empty<GeneticEventDraft>();
    internal string TransactionId {get;init;}=string.Empty;
    internal string TransactionFingerprint {get;init;}=string.Empty;
    internal string RequestFingerprint {get;init;}=string.Empty;
    internal string PlanToken {get;init;}=string.Empty;
    internal string? ResultId {get;init;}
    internal string? ResultKind {get;init;}
    internal string? ResultItemId {get;init;}
    internal string? ResultSpeciesId {get;init;}
    internal string? TraceId {get;init;}
    internal string? EventPayloadJson {get;init;}=string.Empty;
    internal HostEngineeringResultDetails? ResultDetails {get;init;}
    internal HostEngineeringSlotRef? Target {get;init;}
    internal HostEngineeringFeeQuote? Fee {get;init;}
    internal int SourceMaterialCost {get;init;}
    internal int BlankCarrierCost {get;init;}
    internal int LoadedCarrierCost {get;init;}
    internal int MoneyBefore {get;init;}
    internal int MoneyAfter {get;init;}
    internal GeneticTime? Time {get;init;}
    internal IReadOnlyList<HostEngineeringPlainChange> PlainChanges {get;init;}=Array.Empty<HostEngineeringPlainChange>();
    internal IReadOnlyList<HostEngineeringPhysicalWrite> PhysicalWrites {get;init;}=Array.Empty<HostEngineeringPhysicalWrite>();
    internal IReadOnlyList<HostEngineeringCarrierConsumptionPayload> CarrierConsumptions {get;init;}=Array.Empty<HostEngineeringCarrierConsumptionPayload>();
    internal HostGeneBankState? BeforeBank {get;init;}
    internal HostGeneBankState? AfterBank {get;init;}
    internal int BankRevision {get;init;}
    internal bool BankChanged {get;init;}
    internal int AfterBankRevision {get;init;}
    internal HostEngineeringInventoryView? BeforeView {get;init;}
    internal HostEngineeringInventoryView? AfterView {get;init;}
    internal HostEngineeringRequest? Request {get;init;}
    internal HostGeneBankState? Bank=>BeforeBank;
}



/// <summary>预览遗传结果字段可见性过滤；隐藏字段返回 null，避免调用方误判未生成身份</summary>
internal static class HostEngineeringPreviewProjection
{
    internal static HostEngineeringResultPreview? FilterResult(HostEngineeringResultDetails? details,
        HostEngineeringInfoVisibility visibility)
    {
        if(details==null)return null;
        return visibility switch
        {
            HostEngineeringInfoVisibility.SpeciesOnly=>new HostEngineeringResultPreview(
                details.Kind,details.SpeciesId),
            HostEngineeringInfoVisibility.NoAlleleDetails=>new HostEngineeringResultPreview(
                details.Kind,details.SpeciesId,details.Ploidy,details.DefinitionId,details.ResourceId),
            _=>new HostEngineeringResultPreview(details.Kind,details.SpeciesId,details.Ploidy,
                details.DefinitionId,details.ResourceId,details.Changes,details.LocusId,details.AlleleId)
        };
    }
}

/// <summary>执行前校验调用方引用的预览费用/计划凭证；任何不一致拒绝旧计划并要求重新预览</summary>
internal static class HostEngineeringExpectations
{
    internal static string? Check(HostEngineeringPlan plan,HostEngineeringRequest? request)
    {
        if(plan==null||!plan.Prepared||plan.Fee==null||request==null)return null;
        if(request.ExpectedGoldCost.HasValue&&request.ExpectedGoldCost.Value!=plan.Fee.FinalCost)
            return HostEngineeringErrors.PlanChanged;
        if(!string.IsNullOrWhiteSpace(request.ExpectedPlanToken)&&
            !string.Equals(request.ExpectedPlanToken,plan.PlanToken,StringComparison.Ordinal))
            return HostEngineeringErrors.PlanChanged;
        return null;
    }
}
