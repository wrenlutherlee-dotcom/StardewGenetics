using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>商店种子购买分支分类：不适用于接管时保留既有路径，Takeover 表示属于接管范围。</summary>
internal enum HostShopSeedBranchDecision { NotApplicable, Takeover }

/// <summary>商店种子购买规划状态。</summary>
internal enum HostShopSeedPurchaseStatus { NotApplicable, Rejected, Prepared }

/// <summary>加载恢复分类；由 HostJointRecoveryJournal.Inspect 产生，供商店购买加载门禁纯逻辑复用。</summary>
internal enum HostRecoveryStatus { Clear, CheckpointMatches, CheckpointBeforeIntent, Uncertain, InvalidEvidence }

/// <summary>宿主商店种子购买接管结果；Exhausted 表示库存耗尽，由原版调用方清理商品行。</summary>
internal sealed record HostShopSeedTakeoverResult(bool Success,bool Exhausted,string? ErrorCode);

/// <summary>与游戏对象解耦的商店商品与购买分支事实；用于在任何写入前判定是否属于 B8.1 接管范围。</summary>
internal sealed record HostShopSeedOfferFacts
{
    internal string? ShopId {get;init;}
    internal string QualifiedItemId {get;init;}="";
    internal int Category {get;init;}
    internal bool BigCraftable {get;init;}
    internal bool PlainSupportedType {get;init;}
    internal bool IsRecipe {get;init;}
    internal bool HasSyncBacking {get;init;}
    internal bool IsBuyback {get;init;}
    internal int Currency {get;init;}
    internal bool ReadOnly {get;init;}
    internal bool HasOnPurchase {get;init;}
    internal bool StorageShop {get;init;}
    internal bool HasTradeItem {get;init;}
    internal bool HasActionsOnPurchase {get;init;}
    internal bool HasSpecialPurchaseAction {get;init;}
    internal bool HostMainPlayer {get;init;}
    internal bool MenuActive {get;init;}
    internal bool StandardShopMenu {get;init;}=true;
}

/// <summary>玩家背包槽位只读事实；用于多槽/兼容堆叠规划，不携带游戏对象或写入能力。</summary>
internal sealed record HostShopSeedInventorySlot
{
    internal InventoryAddress Address {get;init;}=new("","","");
    internal bool Empty {get;init;}
    internal string? MaterialId {get;init;}
    internal int Quantity {get;init;}
    internal bool RuntimeStackCompatible {get;init;}
    internal int MaximumStackSize {get;init;}=999;
}

/// <summary>商店种子购买预览/执行输入；仅包含稳定计划数据，不读取运行时哈希、时钟或 Game1.random。</summary>
internal sealed record HostShopSeedPurchaseRequest
{
    internal string SaveId {get;init;}="";
    internal long AbsoluteDay {get;init;}
    internal GeneticTime Time {get;init;}=new("",0);
    internal string PlayerContainerId {get;init;}="";
    internal long PlayerUniqueId {get;init;}
    internal int TargetSlot {get;init;}=-1;
    internal int InventorySlotCount {get;init;}
    internal bool TargetSlotEmpty {get;init;}
    internal bool HeldOrCursorOccupied {get;init;}
    internal bool HostReady {get;init;}
    internal bool HostMainPlayer {get;init;}=true;
    internal bool CanPurchaseAllowed {get;init;}=true;
    internal string ShopId {get;init;}="";
    internal string QualifiedItemId {get;init;}="";
    internal int Category {get;init;}=-74;
    internal int ItemStackPerSet {get;init;}=1;
    internal int RequestedSets {get;init;}=1;
    internal int MaxStackSize {get;init;}=999;
    internal int MenuStock {get;init;}
    internal bool ItemInfiniteStock {get;init;}
    internal bool GlobalStockMode {get;init;}=true;
    internal string? SyncedKey {get;init;}
    internal bool SyncedStockAvailable {get;init;}
    internal int? SyncedStockBefore {get;init;}
    internal int UnitPrice {get;init;}
    internal int Money {get;init;}
    internal bool IsColoredItem {get;init;}
    internal FlowerColor? ObservedFlowerColor {get;init;}
    internal IReadOnlyList<HostShopSeedInventorySlot>? InventorySlots {get;init;}
}

/// <summary>多槽/堆叠合并分配的恢复证据；与冻结库存计划逐槽对应，旧单空槽证据保持 Allocations=null。</summary>
internal sealed record HostShopPurchaseAllocationEvidence
{
    public InventoryAddress Address {get;init;}=new("","","");
    public bool Merge {get;init;}
    public string? BaselineMaterialId {get;init;}
    public int BaselineQuantity {get;init;}
    public string OutputMaterialId {get;init;}="";
    public int OutputQuantity {get;init;}
    public int TransferredQuantity {get;init;}
}

/// <summary>商店购买恢复证据；随既有 Core 交易回执事件载荷持久化，不新增存档或恢复日志字段。</summary>
internal sealed record HostShopPurchaseEvidence
{
    public string TransactionId {get;init;}="";
    public string ShopId {get;init;}="";
    public string SpeciesId {get;init;}="";
    public string MaterialId {get;init;}="";
    public InventoryAddress Address {get;init;}=new("","","");
    public string QualifiedItemId {get;init;}="";
    public string PhysicalFingerprint {get;init;}="";
    public int Sets {get;init;}
    public int ItemStack {get;init;}
    public int Quantity {get;init;}
    public int UnitPrice {get;init;}
    public int TotalCost {get;init;}
    public int MoneyBefore {get;init;}
    public int MoneyAfter {get;init;}
    public bool FiniteStock {get;init;}
    public int StockBefore {get;init;}
    public int StockAfter {get;init;}
    public string? SyncedStockKey {get;init;}
    public int? SyncedStockBefore {get;init;}
    public int? SyncedStockAfter {get;init;}
    public int? FlowerColorR {get;init;}
    public int? FlowerColorG {get;init;}
    public int? FlowerColorB {get;init;}
    public string BatchKey {get;init;}="";
    public string AlgorithmVersion {get;init;}="";
    public HostShopPurchaseAllocationEvidence[]? Allocations {get;init;}
}

/// <summary>既有始祖登记事件的商店购买载荷包络；顶层保留既有关键字段。</summary>
internal sealed record HostShopFounderEventEnvelope(
    string SpeciesId,
    InventoryAddress Address,
    int Quantity,
    string PhysicalFingerprint,
    HostShopPurchaseEvidence? ShopPurchase);

/// <summary>已通过生产规划器与 Core 候选校验的商店种子购买计划；不包含任何已执行的物理写入。</summary>
internal sealed class HostShopSeedPurchasePlan
{
    internal HostShopSeedPurchaseStatus Status {get;init;}
    internal string? ErrorCode {get;init;}
    internal string SaveId {get;init;}="";
    internal string ShopId {get;init;}="";
    internal string? SourceId {get;init;}
    internal string SpeciesId {get;init;}="";
    internal string QualifiedItemId {get;init;}="";
    internal string? Population {get;init;}
    internal string BatchKey {get;init;}="";
    internal string PhysicalFingerprint {get;init;}="";
    internal string? MaterialId {get;init;}
    internal string? TransactionId {get;init;}
    internal string? TransactionFingerprint {get;init;}
    internal string? SyncedStockKey {get;init;}
    internal int Sets {get;init;}
    internal int ItemStackPerSet {get;init;}
    internal int ActualQuantity {get;init;}
    internal int UnitPrice {get;init;}
    internal int TotalCost {get;init;}
    internal int MoneyBefore {get;init;}
    internal int MoneyAfter {get;init;}
    internal bool FiniteStock {get;init;}
    internal int StockBefore {get;init;}
    internal int StockAfter {get;init;}
    internal int? SyncedStockBefore {get;init;}
    internal int? SyncedStockAfter {get;init;}
    internal long AbsoluteDay {get;init;}
    internal GeneticTime Time {get;init;}=new("",0);
    internal InventoryAddress? TargetAddress {get;init;}
    internal FlowerColor? OutputFlowerColor {get;init;}
    internal HostFounderSourceRequest? SourceRequest {get;init;}
    internal HostShopPurchaseEvidence? Evidence {get;init;}
    internal IReadOnlyList<HostShopPurchaseAllocationEvidence> Allocations {get;init;}=
        Array.Empty<HostShopPurchaseAllocationEvidence>();
    internal GeneticInventorySnapshot? Baseline {get;init;}
    internal GeneticInventoryPlan? InventoryPlan {get;init;}
    internal PhysicalInventoryGuard? Guard {get;init;}
    internal PreparedTransaction? Prepared {get;init;}
    internal bool Exhausted=>FiniteStock&&StockAfter==0;

    internal static HostShopSeedPurchasePlan NotApplicable()=>new(){Status=HostShopSeedPurchaseStatus.NotApplicable};

    internal static HostShopSeedPurchasePlan Rejected(string errorCode)=>new(){
        Status=HostShopSeedPurchaseStatus.Rejected,ErrorCode=errorCode};
}

/// <summary>商店种子批次键与确定性随机源；严格使用存档、绝对游戏日、商店、物种与算法版本。</summary>
internal static class HostShopSeedBatch
{
    internal const string AlgorithmVersion="stardew.shop-founder.v1";
    internal const string SourceType="stardew.shop";
    internal const string InventoryAdapterId="stardew.inventory";

    /// <summary>计算稳定规范批次键：固定顺序 JSON 数组 + SHA-256；不含槽位、材料、事务身份、时钟或运行时哈希。</summary>
    internal static string ComputeBatchKey(string saveId,long absoluteDay,string shopId,string speciesId)
    {
        if(string.IsNullOrWhiteSpace(saveId)||absoluteDay<0||string.IsNullOrWhiteSpace(shopId)||
            string.IsNullOrWhiteSpace(speciesId))
            throw new ArgumentException("Invalid shop batch key input.");
        return HostStableIdentity.Fingerprint("stardew.shop-batch.v1",AlgorithmVersion,saveId,
            absoluteDay.ToString(CultureInfo.InvariantCulture),shopId,speciesId);
    }

    /// <summary>每次调用重新创建批次随机源；同批次同配置得到同一序列，不复用或持久化随机状态。</summary>
    internal static Random CreateRandom(byte[] secret,string saveId,string batchKey)
    {
        if(secret==null||secret.Length<32)throw new ArgumentException("Invalid host secret.",nameof(secret));
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(batchKey))
            throw new ArgumentException("Invalid shop batch random input.");
        return new CalculationRandom(secret).Create(saveId,"shop-founder",batchKey,AlgorithmVersion);
    }

    /// <summary>按一次商店手势的事务身份创建逐件商店变异随机源；失败重试与恢复不重抽。</summary>
    internal static Random CreateVariantRandom(byte[] secret,string saveId,string transactionId)
    {
        if(secret==null||secret.Length<32)throw new ArgumentException("Invalid host secret.",nameof(secret));
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(transactionId))
            throw new ArgumentException("Invalid shop variant random input.");
        return new CalculationRandom(secret).Create(saveId,"shop-variants",transactionId,AlgorithmVersion);
    }

    /// <summary>仅当原始 ShopId 满足既有 X03 标识契约时才作为精确来源标识；不做裁剪/大小写折叠，否则仅通用/默认。</summary>
    internal static string? NormalizeSourceId(string? shopId)=>
        HostFounderSourceIdentifier.IsValid(shopId)?shopId:null;

    /// <summary>构造 stardew.shop 来源上下文；非法 ShopId 以 null 来源标识送入，不会碰撞或伪造精确映射。</summary>
    internal static HostFounderSourceRequest BuildSourceRequest(string speciesId,string shopId)=>
        new(speciesId,SourceType,NormalizeSourceId(shopId));

    /// <summary>按原版 SynchronizedShopStock.GetQualifiedSyncedKey 公式计算同步库存键。</summary>
    internal static string ComputeSyncedStockKey(string shopId,bool globalStockMode,long playerUniqueId,
        string? syncedKey)
    {
        if(string.IsNullOrWhiteSpace(shopId))throw new ArgumentException("Missing shop id.",nameof(shopId));
        return globalStockMode
            ?shopId+"/Global/"+(syncedKey??string.Empty)
            :shopId+"/"+playerUniqueId.ToString(CultureInfo.InvariantCulture)+"/"+(syncedKey??string.Empty);
    }
}

/// <summary>商店购买恢复证据编解码及严格校验；复用既有始祖登记事件载荷，不新增持久化字段。</summary>
internal static class HostShopPurchaseEvidenceCodec
{
    internal const string EventType="core.material.founder.registered";
    internal const string ShopProperty="ShopPurchase";

    internal static string SerializeEvent(HostShopPurchaseEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        return JsonSerializer.Serialize(new HostShopFounderEventEnvelope(evidence.SpeciesId,evidence.Address,
            evidence.Quantity,evidence.PhysicalFingerprint,evidence));
    }

    /// <summary>检测事件是否声明了商店购买证据；无法解析的 JSON 按可疑载荷处理以保持 fail-closed。</summary>
    internal static bool MentionsShopPurchase(string? eventType,string? payload)
    {
        if(eventType!=EventType||payload==null)return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            return document.RootElement.ValueKind==JsonValueKind.Object&&
                document.RootElement.TryGetProperty(ShopProperty,out _);
        }
        catch(JsonException){return true;}
    }

    internal static bool MentionsShopPurchase(IReadOnlyList<GeneticEventDraft>? events)=>
        events!=null&&events.Any(evt=>evt!=null&&MentionsShopPurchase(evt.Type,evt.Payload));

    internal static bool TryParsePayload(string? payload,out HostShopPurchaseEvidence? evidence)
    {
        evidence=null;
        if(string.IsNullOrWhiteSpace(payload))return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            if(document.RootElement.ValueKind!=JsonValueKind.Object||
                !document.RootElement.TryGetProperty(ShopProperty,out var shop)||
                shop.ValueKind!=JsonValueKind.Object)return false;
            var envelope=JsonSerializer.Deserialize<HostShopFounderEventEnvelope>(payload);
            var parsed=envelope?.ShopPurchase;
            if(envelope==null||parsed==null||envelope.SpeciesId!=parsed.SpeciesId||
                envelope.Address!=parsed.Address||envelope.Quantity!=parsed.Quantity||
                envelope.PhysicalFingerprint!=parsed.PhysicalFingerprint)return false;
            evidence=parsed;
            return true;
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(InvalidOperationException){return false;}
    }

    /// <summary>从已冻结联合意图中读取并完整校验商店证据；非商店购买返回 false。</summary>
    internal static bool TryReadFromIntent(JointInventoryIntent? intent,out HostShopPurchaseEvidence? evidence)
    {
        evidence=null;
        if(intent?.Core?.Events is not {Count:1} events||events[0] is not { } evt||
            evt.Type!=EventType||!TryParsePayload(evt.Payload,out var parsed)||parsed==null)
            return false;
        if(!MatchesIntent(parsed,intent))return false;
        evidence=parsed;
        return true;
    }

    /// <summary>校验证据与冻结 Core 事件、库存计划、金额/库存算术及花色完全一致。</summary>
    internal static bool MatchesIntent(HostShopPurchaseEvidence? evidence,JointInventoryIntent? intent)
    {
        if(evidence==null||intent?.Core==null||intent.Inventory==null||
            intent.Core.Id!=intent.Inventory.TransactionId)return false;
        if(evidence.TransactionId!=intent.Core.Id||
            intent.Core.Events is not {Count:1} events||events[0] is not { } evt||
            evt.Type!=EventType||string.IsNullOrWhiteSpace(evt.Payload)||evt.SubjectId!=evidence.MaterialId)
            return false;
        if(!TryParsePayload(evt.Payload,out var parsed)||parsed==null||
            !string.Equals(JsonSerializer.Serialize(parsed),JsonSerializer.Serialize(evidence),StringComparison.Ordinal))
            return false;
        if(string.IsNullOrWhiteSpace(evidence.ShopId)||string.IsNullOrWhiteSpace(evidence.SpeciesId)||
            string.IsNullOrWhiteSpace(evidence.MaterialId)||string.IsNullOrWhiteSpace(evidence.QualifiedItemId)||
            string.IsNullOrWhiteSpace(evidence.PhysicalFingerprint)||!IsHex64(evidence.BatchKey)||
            evidence.AlgorithmVersion!=HostShopSeedBatch.AlgorithmVersion||!IsCanonicalPlayerSlot(evidence.Address))
            return false;
        bool hasR=evidence.FlowerColorR.HasValue,hasG=evidence.FlowerColorG.HasValue,hasB=evidence.FlowerColorB.HasValue;
        if(hasR!=hasG||hasR!=hasB)return false;
        int colorR=0,colorG=0,colorB=0;
        if(hasR)
        {
            colorR=evidence.FlowerColorR!.Value;colorG=evidence.FlowerColorG!.Value;colorB=evidence.FlowerColorB!.Value;
            if(colorR is < 0 or > 255||colorG is < 0 or > 255||colorB is < 0 or > 255)return false;
        }
        if(evidence.Sets<=0||evidence.ItemStack<=0||evidence.Quantity<=0||evidence.UnitPrice<0||
            evidence.MoneyBefore<0||evidence.MoneyAfter<0||evidence.StockBefore<0||evidence.StockAfter<0)
            return false;
        long quantity=(long)evidence.Sets*evidence.ItemStack;
        long total=(long)evidence.UnitPrice*evidence.Sets;
        if(quantity!=evidence.Quantity||quantity>int.MaxValue||total!=evidence.TotalCost||total>int.MaxValue||
            evidence.MoneyBefore-evidence.MoneyAfter!=evidence.TotalCost)return false;
        if(evidence.FiniteStock)
        {
            if(evidence.StockBefore<=0||evidence.Sets>evidence.StockBefore||
                evidence.StockAfter!=evidence.StockBefore-evidence.Sets||
                string.IsNullOrEmpty(evidence.SyncedStockKey)||!evidence.SyncedStockAfter.HasValue||
                evidence.SyncedStockAfter.Value!=evidence.StockAfter||
                evidence.SyncedStockBefore is < 0)return false;
        }
        else
        {
            if(evidence.StockBefore!=evidence.StockAfter||evidence.SyncedStockKey!=null||
                evidence.SyncedStockBefore.HasValue||evidence.SyncedStockAfter.HasValue)return false;
        }
        var plan=intent.Inventory;
        if(plan.AdapterId!=HostShopSeedBatch.InventoryAdapterId||plan.TransactionId!=intent.Core.Id||
            plan.Changes is not {Count:>0} changes)return false;
        if(evidence.Allocations!=null)
            return MatchesAllocations(evidence,changes,hasR,colorR,colorG,colorB);
        if(changes.Count!=1||changes[0] is not { } change||
            change.Address!=evidence.Address||change.Before!=null||change.After is not { } after||
            after.Address!=change.Address||after.MaterialId!=evidence.MaterialId||
            after.Quantity!=evidence.Quantity||change.OutputQuality!=null)return false;
        if(hasR)
        {
            if(change.OutputFlowerColor is not { } color||color.Red!=colorR||color.Green!=colorG||color.Blue!=colorB)
                return false;
        }
        else if(change.OutputFlowerColor!=null)return false;
        return true;
    }

    private static bool MatchesAllocations(HostShopPurchaseEvidence evidence,
        IReadOnlyList<InventorySlotChange> changes,bool hasColor,int colorR,int colorG,int colorB)
    {
        var allocations=evidence.Allocations;
        if(allocations==null||allocations.Length==0||allocations.Length!=changes.Count||
            evidence.Address!=allocations[0].Address)return false;
        var addresses=new HashSet<InventoryAddress>();
        var baselineMaterials=new HashSet<string>(StringComparer.Ordinal);
        var outputMaterials=new HashSet<string>(StringComparer.Ordinal);
        long transferredTotal=0;
        int newSlots=0;
        for(int i=0;i<allocations.Length;i++)
        {
            var allocation=allocations[i];
            var change=changes[i];
            if(allocation==null||change==null||allocation.Address==null||!IsCanonicalPlayerSlot(allocation.Address)||
                !addresses.Add(allocation.Address)||change.Address!=allocation.Address||
                allocation.TransferredQuantity<=0||allocation.OutputQuantity<=0||
                string.IsNullOrWhiteSpace(allocation.OutputMaterialId)||
                !outputMaterials.Add(allocation.OutputMaterialId)||change.OutputQuality!=null)
                return false;
            transferredTotal+=allocation.TransferredQuantity;
            if(transferredTotal>int.MaxValue)return false;
            if(allocation.Merge)
            {
                // 合并分配必须位于新增空槽之前；新增空槽至多一个并且只能位于分配尾部。
                if(newSlots!=0||string.IsNullOrWhiteSpace(allocation.BaselineMaterialId)||
                    allocation.BaselineQuantity<=0||!baselineMaterials.Add(allocation.BaselineMaterialId)||
                    allocation.BaselineMaterialId==allocation.OutputMaterialId||
                    allocation.BaselineMaterialId==evidence.MaterialId||allocation.OutputMaterialId==evidence.MaterialId||
                    allocation.TransferredQuantity>int.MaxValue-allocation.BaselineQuantity||
                    allocation.OutputQuantity!=allocation.BaselineQuantity+allocation.TransferredQuantity||
                    change.OutputFlowerColor!=null||change.Before is not { } before||change.After is not { } after||
                    before.Address!=change.Address||before.MaterialId!=allocation.BaselineMaterialId||
                    before.Quantity!=allocation.BaselineQuantity||after.Address!=change.Address||
                    after.MaterialId!=allocation.OutputMaterialId||after.Quantity!=allocation.OutputQuantity)
                    return false;
            }
            else
            {
                newSlots++;
                if(newSlots>1||i!=allocations.Length-1||
                    allocation.BaselineMaterialId!=null||allocation.BaselineQuantity!=0||
                    allocation.OutputMaterialId!=evidence.MaterialId||
                    allocation.OutputQuantity!=allocation.TransferredQuantity||change.Before!=null||
                    change.After is not { } after||after.Address!=change.Address||
                    after.MaterialId!=evidence.MaterialId||after.Quantity!=allocation.OutputQuantity)
                    return false;
                if(hasColor)
                {
                    if(change.OutputFlowerColor is not { } color||color.Red!=colorR||color.Green!=colorG||
                        color.Blue!=colorB)return false;
                }
                else if(change.OutputFlowerColor!=null)return false;
            }
        }
        if(baselineMaterials.Overlaps(outputMaterials))return false;
        return transferredTotal==evidence.Quantity;
    }

    private static bool IsCanonicalPlayerSlot(InventoryAddress? address)
    {
        if(address==null||address.AdapterId!=HostShopSeedBatch.InventoryAdapterId||
            string.IsNullOrEmpty(address.ContainerId)||
            !address.ContainerId.StartsWith("player:",StringComparison.Ordinal))return false;
        if(!long.TryParse(address.ContainerId["player:".Length..],NumberStyles.Integer,
            CultureInfo.InvariantCulture,out _))return false;
        return int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int slot)&&
            slot>=0&&slot.ToString(CultureInfo.InvariantCulture)==address.SlotId;
    }

    private static bool IsHex64(string? value)=>value is {Length:64}&&
        value.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
}

/// <summary>
/// 商店购买证据的只读自洽核对工具（前后态算术/测试/取证）；加载门禁本身不把历史
/// MoneyBefore/After 或同步库存前后值当作未来余额/库存约束，见 AllowsLoadRecovery。
/// </summary>
internal static class HostShopPurchaseRecovery
{
    /// <summary>
    /// after 为 true 核对扣款后余额与同步库存后态，否则核对前态；有限库存必须提供同步库存读取委托，
    /// 读取缺失或键不存在返回 null，任何读取不可用都不等于证据匹配。
    /// </summary>
    internal static bool Matches(HostShopPurchaseEvidence? evidence,bool after,int playerMoney,
        Func<string,int?>? readSyncedStock)
    {
        if(evidence==null||playerMoney<0)return false;
        int expectedMoney=after?evidence.MoneyAfter:evidence.MoneyBefore;
        if(playerMoney!=expectedMoney)return false;
        if(!evidence.FiniteStock)return true;
        if(readSyncedStock==null||string.IsNullOrEmpty(evidence.SyncedStockKey))return false;
        int? expectedStock=after?evidence.SyncedStockAfter:evidence.SyncedStockBefore;
        return readSyncedStock(evidence.SyncedStockKey)==expectedStock;
    }

    /// <summary>
    /// R1-C 加载恢复门禁：Clear/CheckpointMatches 为正常已确认保存，不约束未来金币或同步库存；
    /// CheckpointBeforeIntent 仅当已知保存边界且边界之后全部未持久化商店日志状态已证明非 Unknown
    /// （NotApplied 或 Applied）时允许按游戏保存边界对账；历史 MoneyBefore/After 与同步库存前后值不当作
    /// 未来余额/库存约束；Uncertain/证据未知/任何 Unknown 保持 fail-closed，不猜测交易或自动补扣。
    /// </summary>
    internal static bool AllowsLoadRecovery(HostRecoveryStatus recovery,
        IReadOnlyList<InventoryApplyState>? unpersistedShopStates,bool boundaryKnown)
    {
        if(recovery is HostRecoveryStatus.Clear or HostRecoveryStatus.CheckpointMatches)return true;
        if(recovery!=HostRecoveryStatus.CheckpointBeforeIntent||!boundaryKnown||
            unpersistedShopStates==null)return false;
        return unpersistedShopStates.All(state=>
            state is InventoryApplyState.NotApplied or InventoryApplyState.Applied);
    }
}

/// <summary>商店种子购买生产规划器；预览与执行共用同一无写入规划，任何失败均发生在任何扣款/写入前。</summary>
internal static class HostShopSeedPurchasePlanner
{
    /// <summary>测试/调用方判定是否属于 B8.1 接管范围；不适用分支必须保留既有路径。</summary>
    internal static HostShopSeedBranchDecision ClassifyBranch(SpeciesBindings? bindings,
        HostShopSeedOfferFacts? facts)
    {
        if(bindings==null||facts==null)return HostShopSeedBranchDecision.NotApplicable;
        if(string.IsNullOrEmpty(facts.QualifiedItemId)||!facts.PlainSupportedType||
            facts.BigCraftable||facts.IsRecipe||!facts.StandardShopMenu)
            return HostShopSeedBranchDecision.NotApplicable;
        // 特殊货币、回调、交易物、回购/转售、强制同步底层或其他复杂商店均不接管。
        if(!facts.HostMainPlayer||!facts.MenuActive||facts.ReadOnly||facts.Currency!=0||
            facts.HasOnPurchase||facts.StorageShop||facts.IsBuyback||facts.HasSyncBacking||
            facts.HasTradeItem||facts.HasActionsOnPurchase||facts.HasSpecialPurchaseAction)
            return HostShopSeedBranchDecision.NotApplicable;
        var itemMap=bindings.Find("stardew",facts.QualifiedItemId,MaterialRoles.Item);
        var seedMap=bindings.Find("stardew",facts.QualifiedItemId,MaterialRoles.Seed);
        if(itemMap==null&&seedMap==null)return HostShopSeedBranchDecision.NotApplicable;
        bool looksSeed=facts.Category==-74;
        if(!looksSeed&&seedMap==null)return HostShopSeedBranchDecision.NotApplicable;
        return HostShopSeedBranchDecision.Takeover;
    }

    /// <summary>预览入口：完整规划并返回结果，但绝不提交 Core、库存、金币或商店状态。</summary>
    internal static HostShopSeedPurchasePlan Preview(GeneticsCore core,ICoreTransactionStore store,
        GeneticInventorySnapshot baseline,IReadOnlyList<ObservedInventorySlot> observations,byte[] secret,
        HostShopSeedPurchaseRequest request,
        Func<int,bool>? canBuyQuantity=null,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource=null)=>
        Prepare(core,store,baseline,observations,secret,request,canBuyQuantity,resolveSource);

    private sealed record AllocationSkeleton(InventoryAddress Address,bool Merge,string? BaselineMaterialId,
        int BaselineQuantity,int TransferredQuantity);

    private sealed record MergeOperation(InventoryAddress Address,string TargetMaterialId,int TargetQuantity,
        int TransferredQuantity,string OutputMaterialId,string MixedFamilyId,string SourceEvent,string TargetEvent,
        string OutputEvent);

    /// <summary>
    /// 完整校验权限/会话门禁、商品映射、数量/库存/余额/资格/容量/多槽兼容堆叠/花色与来源解析，
    /// 使用 B8.0-R 身份探测和 CoreTransactions.Prepare 冻结候选；不执行任何持久化或物理写入。
    /// 兼容堆叠复用 A2 HostStackContract/VanillaCompatible 与 Core MaterialMergeService 完整规则，
    /// 每次购买保留独立事务与新始祖身份，合并输出/消耗均在同一 Core 候选与联合库存计划内完成。
    /// </summary>
    internal static HostShopSeedPurchasePlan Prepare(GeneticsCore core,ICoreTransactionStore store,
        GeneticInventorySnapshot baseline,IReadOnlyList<ObservedInventorySlot> observations,byte[] secret,
        HostShopSeedPurchaseRequest request,
        Func<int,bool>? canBuyQuantity=null,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource=null)
    {
        if(core==null||store==null||baseline==null||observations==null||secret==null||secret.Length<32||
            request==null)return HostShopSeedPurchasePlan.Rejected("shop-invalid-request");
        if(!core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint)||
            !request.HostReady)return HostShopSeedPurchasePlan.Rejected("shop-host-unavailable");
        if(!request.HostMainPlayer)return HostShopSeedPurchasePlan.Rejected("shop-host-unavailable");
        if(!request.CanPurchaseAllowed)return HostShopSeedPurchasePlan.Rejected("shop-purchase-not-allowed");
        if(request.HeldOrCursorOccupied)return HostShopSeedPurchasePlan.Rejected("shop-cursor-occupied");
        if(string.IsNullOrWhiteSpace(request.SaveId)||request.AbsoluteDay<0||
            string.IsNullOrWhiteSpace(request.PlayerContainerId)||
            request.PlayerContainerId!="player:"+request.PlayerUniqueId.ToString(CultureInfo.InvariantCulture)||
            request.Time==null||request.Time.ClockId!="stardew:"+request.SaveId||request.Time.Tick<0)
            return HostShopSeedPurchasePlan.Rejected("shop-invalid-request");
        if(string.IsNullOrWhiteSpace(request.ShopId)||string.IsNullOrWhiteSpace(request.QualifiedItemId))
            return HostShopSeedPurchasePlan.Rejected("shop-source-unavailable");
        bool multiSlot=request.InventorySlots!=null;
        if(!multiSlot&&(request.TargetSlot<0||request.TargetSlot>=request.InventorySlotCount||!request.TargetSlotEmpty))
            return HostShopSeedPurchasePlan.Rejected(request.TargetSlot<0||request.TargetSlot>=request.InventorySlotCount
                ?"shop-inventory-full":"shop-target-slot-occupied");
        var itemMap=core.Bindings.Find("stardew",request.QualifiedItemId,MaterialRoles.Item);
        var seedMap=core.Bindings.Find("stardew",request.QualifiedItemId,MaterialRoles.Seed);
        string speciesId=seedMap?.SpeciesId??string.Empty;
        if(!HostFounderCandidateSelection.IsEligibleSeed(request.Category==-74,itemMap,seedMap,speciesId))
            return HostShopSeedPurchasePlan.Rejected("shop-seed-mapping-invalid");
        if(!core.Definitions.TryGetSpecies(speciesId,out var species)||species==null)
            return HostShopSeedPurchasePlan.Rejected("shop-species-unknown");
        if(request.ItemStackPerSet<=0||request.MaxStackSize<=0||request.RequestedSets<=0)
            return HostShopSeedPurchasePlan.Rejected("shop-quantity-invalid");
        int sets=request.RequestedSets;
        if(sets>request.MaxStackSize)sets=Math.Max(1,request.MaxStackSize);
        long quantityLong=(long)sets*request.ItemStackPerSet;
        if(quantityLong<=0||quantityLong>request.MaxStackSize||quantityLong>int.MaxValue)
            return HostShopSeedPurchasePlan.Rejected("shop-quantity-overflow");
        int actualQuantity=(int)quantityLong;
        if(request.MenuStock<0)return HostShopSeedPurchasePlan.Rejected("shop-stock-invalid");
        if(request.MenuStock==0)return HostShopSeedPurchasePlan.Rejected("shop-stock-insufficient");
        bool finite=!request.ItemInfiniteStock&&request.MenuStock!=int.MaxValue;
        if(finite&&sets>request.MenuStock)return HostShopSeedPurchasePlan.Rejected("shop-stock-insufficient");
        if(request.UnitPrice<0)return HostShopSeedPurchasePlan.Rejected("shop-price-invalid");
        long totalLong=(long)request.UnitPrice*sets;
        if(totalLong>int.MaxValue)return HostShopSeedPurchasePlan.Rejected("shop-price-overflow");
        int totalCost=(int)totalLong;
        if(request.Money<0||totalCost>request.Money)
            return HostShopSeedPurchasePlan.Rejected("shop-balance-insufficient");
        if(canBuyQuantity==null||!canBuyQuantity(actualQuantity))
            return HostShopSeedPurchasePlan.Rejected("shop-purchase-eligibility-failed");
        int stockBefore=request.MenuStock;
        int stockAfter=finite?request.MenuStock-sets:request.MenuStock;
        string? syncedKey=null;
        int? syncedBefore=null,syncedAfter=null;
        if(finite)
        {
            if(!request.SyncedStockAvailable)
                return HostShopSeedPurchasePlan.Rejected("shop-stock-support-unavailable");
            syncedKey=HostShopSeedBatch.ComputeSyncedStockKey(request.ShopId,request.GlobalStockMode,
                request.PlayerUniqueId,request.SyncedKey);
            syncedBefore=request.SyncedStockBefore;
            syncedAfter=stockAfter;
        }
        if(request.IsColoredItem!=(request.ObservedFlowerColor!=null))
            return HostShopSeedPurchasePlan.Rejected("shop-color-invalid");
        var snapshot=store.Read();
        if(snapshot==null||snapshot.SaveId!=request.SaveId)return HostShopSeedPurchasePlan.Rejected("shop-save-unavailable");
        CoreSaveState? Restore(CoreSaveSnapshot value)=>core.TryRestoreSave(request.SaveId,value,out var restored)?restored:null;
        var current=Restore(snapshot);
        if(current==null)return HostShopSeedPurchasePlan.Rejected("shop-save-unavailable");
        if(!GeneticInventoryValidation.Valid(baseline)||
            baseline.AdapterId!=HostShopSeedBatch.InventoryAdapterId)
            return HostShopSeedPurchasePlan.Rejected("shop-inventory-plan-rejected");
        List<HostShopSeedInventorySlot>? orderedSlots=null;
        if(multiSlot&&!TryOrderInventorySlots(request,baseline,out orderedSlots))
            return HostShopSeedPurchasePlan.Rejected("shop-inventory-plan-rejected");
        string batchKey=HostShopSeedBatch.ComputeBatchKey(request.SaveId,request.AbsoluteDay,request.ShopId,speciesId);
        string physicalFingerprint=HostStableIdentity.Fingerprint("stardew.shop-offer.v1",batchKey,
            request.QualifiedItemId,actualQuantity.ToString(CultureInfo.InvariantCulture));
        var sourceRequest=HostShopSeedBatch.BuildSourceRequest(speciesId,request.ShopId);
        HostFounderSourceResolution? cachedResolution=null;
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? cachedResolver=null;
        if(resolveSource!=null)
        {
            HostFounderSourceResolution Cached(HostFounderSourceRequest source)
            {
                cachedResolution??=resolveSource(source);
                return cachedResolution;
            }
            cachedResolver=Cached;
        }
        if(!HostFounderCandidateSelection.TryResolveInitializationPopulation(species,null,sourceRequest,
            cachedResolver,out string? population,out string? resolutionError))
            return HostShopSeedPurchasePlan.Rejected(resolutionError!);
        var selectionRandom=HostShopSeedBatch.CreateRandom(secret,request.SaveId,batchKey);
        GeneticRecord? selected;
        if(request.ObservedFlowerColor is { } observedColor)
        {
            var selector=new FlowerFounderSelection(core.Validation,core.Phenotypes,core.Effects);
            selected=selector.Select(core.InitialMaterials,speciesId,observedColor,selectionRandom,population);
            if(selected==null)return HostShopSeedPurchasePlan.Rejected("shop-flower-color-unmatched");
        }
        else
        {
            selected=core.InitialMaterials.Select(speciesId,selectionRandom,null,population);
            if(selected==null)return HostShopSeedPurchasePlan.Rejected("shop-core-prepare-failed");
        }
        Func<GeneticRecord,bool> founderPredicate=candidate=>
            candidate.Material.Identity.SpeciesId==selected.Material.Identity.SpeciesId&&
            candidate.Material.Genes.Count==selected.Material.Genes.Count&&
            candidate.Material.Genes.All(pair=>
                selected.Material.Genes.TryGetValue(pair.Key,out var alleles)&&
                pair.Value.SequenceEqual(alleles));

        var skeletons=new List<AllocationSkeleton>();
        if(!multiSlot)
        {
            var legacyAddress=new InventoryAddress(HostShopSeedBatch.InventoryAdapterId,request.PlayerContainerId,
                request.TargetSlot.ToString(CultureInfo.InvariantCulture));
            if(baseline.Slots.Any(slot=>slot.Address==legacyAddress))
                return HostShopSeedPurchasePlan.Rejected("shop-target-slot-occupied");
            skeletons.Add(new(legacyAddress,false,null,0,actualQuantity));
        }
        else
        {
            int remaining=actualQuantity;
            foreach(var slot in orderedSlots!)
            {
                if(remaining<=0)break;
                if(slot.Empty||slot.MaterialId==null||!slot.RuntimeStackCompatible)continue;
                int capacity=slot.MaximumStackSize-slot.Quantity;
                if(capacity<=0)continue;
                var baselineSlot=baseline.Slots.SingleOrDefault(candidate=>candidate.Address==slot.Address);
                var tracked=current.Lifecycle.Find(slot.MaterialId);
                if(baselineSlot==null||tracked==null||tracked.State!="core.active"||
                    tracked.Quantity!=slot.Quantity||tracked.BiologicalStatus!=BiologicalStatus.Unknown||
                    tracked.UpdatedAt.ClockId!=request.Time.ClockId||tracked.UpdatedAt.Tick>request.Time.Tick||
                    tracked.Record.MaterialId!=slot.MaterialId||
                    tracked.Record.Material.Kind!=GeneticMaterialKind.Individual)continue;
                var mergeCheck=core.Merge.Prepare(selected,tracked.Record,MergePolicy.SameGenotype,"shop-merge-check");
                if(!mergeCheck.Allowed||mergeCheck.Material==null)continue;
                int take=Math.Min(remaining,capacity);
                if(take<=0)continue;
                skeletons.Add(new(slot.Address,true,slot.MaterialId,slot.Quantity,take));
                remaining-=take;
            }
            if(remaining>0)
            {
                foreach(var slot in orderedSlots!)
                {
                    if(!slot.Empty||slot.MaximumStackSize<remaining)continue;
                    skeletons.Add(new(slot.Address,false,null,0,remaining));
                    remaining=0;
                    break;
                }
            }
            if(remaining>0||skeletons.Count==0)
                return HostShopSeedPurchasePlan.Rejected("shop-inventory-full");
        }

        var firstAddress=skeletons[0].Address;
        var initialization=HostFounderBootstrapPlanner.Plan(secret,request.SaveId,core.EffectiveRuleFingerprint!,
            firstAddress,speciesId,physicalFingerprint,actualQuantity,null,sourceRequest,species,cachedResolver,
            current.Lifecycle.Find,current.Lifecycle.FindCarrier,store.Find);
        if(initialization.Status!=HostFounderPlanStatus.Prepared)
            return HostShopSeedPurchasePlan.Rejected(initialization.ErrorCode??"shop-founder-plan-rejected");
        if(!string.Equals(initialization.Population,population,StringComparison.Ordinal))
            return HostShopSeedPurchasePlan.Rejected("shop-founder-plan-rejected");
        string materialId=initialization.MaterialId!;
        string transactionId=initialization.TransactionId!;
        string transactionFingerprint=initialization.Fingerprint!;
        if(current.Lifecycle.Find(materialId)!=null||current.Lifecycle.FindCarrier(materialId)!=null||
            store.Find(transactionId)!=null)
            return HostShopSeedPurchasePlan.Rejected("shop-founder-identity-conflict");

        var allocations=new List<HostShopPurchaseAllocationEvidence>(skeletons.Count);
        var mergeOperations=new List<MergeOperation>();
        int leftoverQuantity=0;
        for(int i=0;i<skeletons.Count;i++)
        {
            var skeleton=skeletons[i];
            if(skeleton.Merge)
            {
                string sequence=i.ToString(CultureInfo.InvariantCulture);
                string outputId=HostStableIdentity.Derive(secret,"shop-merge-material",transactionId,
                    skeleton.Address.ContainerId,skeleton.Address.SlotId,skeleton.BaselineMaterialId!,sequence);
                if(outputId==materialId||outputId==skeleton.BaselineMaterialId||
                    current.Lifecycle.Find(outputId)!=null||current.Lifecycle.FindCarrier(outputId)!=null||
                    allocations.Any(item=>item.OutputMaterialId==outputId))
                    return HostShopSeedPurchasePlan.Rejected("shop-founder-identity-conflict");
                int outputQuantity=checked(skeleton.BaselineQuantity+skeleton.TransferredQuantity);
                string mixedFamilyId=HostStableIdentity.Derive(secret,"shop-merge-family",outputId);
                string sourceEvent=HostStableIdentity.Derive(secret,"shop-merge-event",outputId,"source");
                string targetEvent=HostStableIdentity.Derive(secret,"shop-merge-event",outputId,"target");
                string outputEvent=HostStableIdentity.Derive(secret,"shop-merge-event",outputId,"output");
                mergeOperations.Add(new(skeleton.Address,skeleton.BaselineMaterialId!,skeleton.BaselineQuantity,
                    skeleton.TransferredQuantity,outputId,mixedFamilyId,sourceEvent,targetEvent,outputEvent));
                allocations.Add(new HostShopPurchaseAllocationEvidence
                {
                    Address=skeleton.Address,Merge=true,BaselineMaterialId=skeleton.BaselineMaterialId,
                    BaselineQuantity=skeleton.BaselineQuantity,OutputMaterialId=outputId,
                    OutputQuantity=outputQuantity,TransferredQuantity=skeleton.TransferredQuantity
                });
            }
            else
            {
                leftoverQuantity=checked(leftoverQuantity+skeleton.TransferredQuantity);
                allocations.Add(new HostShopPurchaseAllocationEvidence
                {
                    Address=skeleton.Address,Merge=false,BaselineMaterialId=null,BaselineQuantity=0,
                    OutputMaterialId=materialId,OutputQuantity=skeleton.TransferredQuantity,
                    TransferredQuantity=skeleton.TransferredQuantity
                });
            }
        }
        if(allocations.Sum(item=>(long)item.TransferredQuantity)!=actualQuantity)
            return HostShopSeedPurchasePlan.Rejected("shop-inventory-plan-rejected");

        int? red=request.ObservedFlowerColor?.Red,green=request.ObservedFlowerColor?.Green,
            blue=request.ObservedFlowerColor?.Blue;
        var evidence=new HostShopPurchaseEvidence
        {
            TransactionId=transactionId,ShopId=request.ShopId,SpeciesId=speciesId,MaterialId=materialId,
            Address=allocations[0].Address,QualifiedItemId=request.QualifiedItemId,
            PhysicalFingerprint=physicalFingerprint,Sets=sets,ItemStack=request.ItemStackPerSet,
            Quantity=actualQuantity,UnitPrice=request.UnitPrice,TotalCost=totalCost,
            MoneyBefore=request.Money,MoneyAfter=request.Money-totalCost,FiniteStock=finite,
            StockBefore=stockBefore,StockAfter=stockAfter,SyncedStockKey=syncedKey,
            SyncedStockBefore=syncedBefore,SyncedStockAfter=syncedAfter,FlowerColorR=red,
            FlowerColorG=green,FlowerColorB=blue,BatchKey=batchKey,
            AlgorithmVersion=HostShopSeedBatch.AlgorithmVersion,
            Allocations=multiSlot?allocations.ToArray():null
        };
        var changes=new List<InventorySlotChange>(allocations.Count);
        foreach(var allocation in allocations)
        {
            if(allocation.Merge)
            {
                changes.Add(new InventorySlotChange(allocation.Address,
                    new GeneticInventorySlot(allocation.Address,allocation.BaselineMaterialId!,allocation.BaselineQuantity),
                    new GeneticInventorySlot(allocation.Address,allocation.OutputMaterialId,allocation.OutputQuantity)));
            }
            else
            {
                changes.Add(new InventorySlotChange(allocation.Address,null,
                    new GeneticInventorySlot(allocation.Address,allocation.OutputMaterialId,allocation.OutputQuantity))
                {
                    OutputFlowerColor=request.ObservedFlowerColor
                });
            }
        }
        var inventoryPlan=new GeneticInventoryPlan(transactionId,baseline.AdapterId,baseline.Revision,
            Array.AsReadOnly(changes.ToArray()));
        if(!GeneticInventoryValidation.TryProject(baseline,inventoryPlan,out _))
            return HostShopSeedPurchasePlan.Rejected("shop-inventory-plan-rejected");
        var guard=PhysicalInventoryGuard.ForPlan(baseline,inventoryPlan,observations);
        if(guard==null)return HostShopSeedPurchasePlan.Rejected("shop-inventory-plan-rejected");
        string nodeId=HostStableIdentity.Derive(secret,"founder-node",materialId);
        string familyId=HostStableIdentity.Derive(secret,"founder-family",materialId);
        string eventId=HostStableIdentity.Derive(secret,"founder-event",materialId);
        string payload=HostShopPurchaseEvidenceCodec.SerializeEvent(evidence);
        var creationRandom=HostShopSeedBatch.CreateRandom(secret,request.SaveId,batchKey);
        var preparedResult=new CoreTransactions(store,Restore).Prepare(transactionId,transactionFingerprint,
            snapshot.Revision,state=>
            {
                try
                {
                    var founder=core.InitialMaterials.CreateTrackedFounder(state,speciesId,materialId,
                        actualQuantity,request.Time,eventId,nodeId,familyId,creationRandom,population,
                        HistoryLevel.Basic,founderPredicate);
                    if(founder.Material.Kind!=GeneticMaterialKind.Individual||
                        founder.Material.Identity.SpeciesId!=speciesId)return false;
                    foreach(var operation in mergeOperations)
                    {
                        var merged=state.Lifecycle.MergeBatches(materialId,operation.TargetMaterialId,
                            operation.OutputMaterialId,operation.TransferredQuantity,core.Merge,
                            MergePolicy.SameGenotype,request.Time,operation.SourceEvent,operation.TargetEvent,
                            operation.OutputEvent,operation.MixedFamilyId);
                        if(merged==null)return false;
                    }
                    var purchase=state.Lifecycle.Find(materialId);
                    if(leftoverQuantity>0)
                        return purchase!=null&&purchase.State=="core.active"&&
                            purchase.Quantity==leftoverQuantity;
                    return purchase!=null&&purchase.State=="core.consumed";
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
                catch(OverflowException){return false;}
            },out var prepared,new[]{new GeneticEventDraft(HostShopPurchaseEvidenceCodec.EventType,materialId,payload)});
        if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null)
            return HostShopSeedPurchasePlan.Rejected(preparedResult.Status is TransactionStatus.Reused or TransactionStatus.Conflict
                ?"shop-transaction-conflict":"shop-core-prepare-failed");
        var intent=new JointInventoryIntent(prepared,inventoryPlan);
        if(!HostShopPurchaseEvidenceCodec.MatchesIntent(evidence,intent))
            return HostShopSeedPurchasePlan.Rejected("shop-evidence-invalid");
        if(!InventoryTransactionValidation.TryValidate(snapshot,prepared,baseline,inventoryPlan,Restore,out _))
            return HostShopSeedPurchasePlan.Rejected("shop-joint-validation-rejected");
        return new HostShopSeedPurchasePlan
        {
            Status=HostShopSeedPurchaseStatus.Prepared,SaveId=request.SaveId,ShopId=request.ShopId,
            SourceId=sourceRequest.SourceId,SpeciesId=speciesId,QualifiedItemId=request.QualifiedItemId,
            Population=population,BatchKey=batchKey,PhysicalFingerprint=physicalFingerprint,
            MaterialId=materialId,TransactionId=transactionId,TransactionFingerprint=transactionFingerprint,
            SyncedStockKey=syncedKey,Sets=sets,ItemStackPerSet=request.ItemStackPerSet,
            ActualQuantity=actualQuantity,UnitPrice=request.UnitPrice,TotalCost=totalCost,
            MoneyBefore=request.Money,MoneyAfter=request.Money-totalCost,FiniteStock=finite,
            StockBefore=stockBefore,StockAfter=stockAfter,SyncedStockBefore=syncedBefore,
            SyncedStockAfter=syncedAfter,AbsoluteDay=request.AbsoluteDay,Time=request.Time,
            TargetAddress=firstAddress,OutputFlowerColor=request.ObservedFlowerColor,SourceRequest=sourceRequest,
            Evidence=evidence,Allocations=Array.AsReadOnly(allocations.ToArray()),Baseline=baseline,
            InventoryPlan=inventoryPlan,Guard=guard,Prepared=prepared
        };
    }

    private static bool TryOrderInventorySlots(HostShopSeedPurchaseRequest request,
        GeneticInventorySnapshot baseline,out List<HostShopSeedInventorySlot>? ordered)
    {
        ordered=null;
        if(request.InventorySlots==null||request.InventorySlotCount<=0||
            request.InventorySlots.Count!=request.InventorySlotCount)return false;
        var byIndex=new HostShopSeedInventorySlot?[request.InventorySlotCount];
        foreach(var slot in request.InventorySlots)
        {
            if(slot==null||slot.Address==null||slot.Address.AdapterId!=HostShopSeedBatch.InventoryAdapterId||
                slot.Address.ContainerId!=request.PlayerContainerId||
                !int.TryParse(slot.Address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int index)||
                index<0||index>=request.InventorySlotCount||
                slot.Address.SlotId!=index.ToString(CultureInfo.InvariantCulture)||byIndex[index]!=null||
                slot.MaximumStackSize<=0)return false;
            var baselineSlot=baseline.Slots.SingleOrDefault(candidate=>candidate.Address==slot.Address);
            if(slot.Empty)
            {
                if(slot.MaterialId!=null||slot.Quantity!=0||slot.RuntimeStackCompatible||baselineSlot!=null)
                    return false;
            }
            else if(slot.MaterialId!=null)
            {
                if(slot.Quantity<=0||slot.Quantity>slot.MaximumStackSize||baselineSlot==null||
                    baselineSlot.MaterialId!=slot.MaterialId||baselineSlot.Quantity!=slot.Quantity)return false;
            }
            else if(slot.Quantity!=0||slot.RuntimeStackCompatible||baselineSlot!=null)
                return false;
            byIndex[index]=slot;
        }
        ordered=new List<HostShopSeedInventorySlot>(request.InventorySlotCount);
        for(int index=0;index<request.InventorySlotCount;index++)
        {
            if(byIndex[index]==null)return false;
            ordered.Add(byIndex[index]!);
        }
        return true;
    }
}
