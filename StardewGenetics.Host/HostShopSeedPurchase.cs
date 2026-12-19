using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>商店种子购买分支分类：不适用于接管时保留既有路径，Takeover 表示属于接管范围。</summary>
internal enum HostShopSeedBranchDecision { NotApplicable, Takeover }

/// <summary>商店种子购买规划状态。</summary>
internal enum HostShopSeedPurchaseStatus { NotApplicable, Rejected, Prepared }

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
    internal bool HostMainPlayer {get;init;}
    internal bool MenuActive {get;init;}
    internal bool StandardShopMenu {get;init;}=true;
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
    internal GeneticInventorySnapshot? Baseline {get;init;}
    internal GeneticInventoryPlan? InventoryPlan {get;init;}
    internal PhysicalInventoryGuard? Guard {get;init;}
    internal PreparedTransaction? Prepared {get;init;}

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
        var plan=intent.Inventory;
        if(plan.AdapterId!=HostShopSeedBatch.InventoryAdapterId||plan.TransactionId!=intent.Core.Id||
            plan.Changes is not {Count:1} changes||changes[0] is not { } change||
            change.Address!=evidence.Address||change.Before!=null||change.After is not { } after||
            after.Address!=change.Address||after.MaterialId!=evidence.MaterialId||
            after.Quantity!=evidence.Quantity||change.OutputQuality!=null)return false;
        bool hasR=evidence.FlowerColorR.HasValue,hasG=evidence.FlowerColorG.HasValue,hasB=evidence.FlowerColorB.HasValue;
        if(hasR!=hasG||hasR!=hasB)return false;
        if(hasR)
        {
            int r=evidence.FlowerColorR!.Value,g=evidence.FlowerColorG!.Value,b=evidence.FlowerColorB!.Value;
            if(r is < 0 or > 255||g is < 0 or > 255||b is < 0 or > 255)return false;
            if(change.OutputFlowerColor is not { } color||color.Red!=r||color.Green!=g||color.Blue!=b)
                return false;
        }
        else if(change.OutputFlowerColor!=null)return false;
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
        return true;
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

/// <summary>加载恢复时的商店证据只读核对；金币与同步库存必须与事务前/后证据精确一致。</summary>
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
            facts.HasTradeItem||facts.HasActionsOnPurchase)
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

    /// <summary>
    /// 完整校验权限/会话门禁、商品映射、数量/库存/余额/资格/容量/目标槽/花色与来源解析，
    /// 使用 B8.0-R 身份探测和 CoreTransactions.Prepare 冻结候选；不执行任何持久化或物理写入。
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
        if(request.TargetSlot<0||request.TargetSlot>=request.InventorySlotCount||!request.TargetSlotEmpty)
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
        var address=new InventoryAddress(HostShopSeedBatch.InventoryAdapterId,request.PlayerContainerId,
            request.TargetSlot.ToString(CultureInfo.InvariantCulture));
        if(baseline.Slots.Any(slot=>slot.Address==address))
            return HostShopSeedPurchasePlan.Rejected("shop-target-slot-occupied");
        string batchKey=HostShopSeedBatch.ComputeBatchKey(request.SaveId,request.AbsoluteDay,request.ShopId,speciesId);
        string physicalFingerprint=HostStableIdentity.Fingerprint("stardew.shop-offer.v1",batchKey,
            request.QualifiedItemId,actualQuantity.ToString(CultureInfo.InvariantCulture));
        var sourceRequest=HostShopSeedBatch.BuildSourceRequest(speciesId,request.ShopId);
        var initialization=HostFounderBootstrapPlanner.Plan(secret,request.SaveId,core.EffectiveRuleFingerprint!,
            address,speciesId,physicalFingerprint,actualQuantity,null,sourceRequest,species,resolveSource,
            current.Lifecycle.Find,current.Lifecycle.FindCarrier,store.Find);
        if(initialization.Status!=HostFounderPlanStatus.Prepared)
            return HostShopSeedPurchasePlan.Rejected(initialization.ErrorCode??"shop-founder-plan-rejected");
        string materialId=initialization.MaterialId!;
        string transactionId=initialization.TransactionId!;
        string transactionFingerprint=initialization.Fingerprint!;
        string? population=initialization.Population;
        if(current.Lifecycle.Find(materialId)!=null||current.Lifecycle.FindCarrier(materialId)!=null||
            store.Find(transactionId)!=null)
            return HostShopSeedPurchasePlan.Rejected("shop-founder-identity-conflict");
        Func<GeneticRecord,bool>? founderPredicate=null;
        if(request.ObservedFlowerColor is { } observedColor)
        {
            var selector=new FlowerFounderSelection(core.Validation,core.Phenotypes,core.Effects);
            var selectionRandom=HostShopSeedBatch.CreateRandom(secret,request.SaveId,batchKey);
            var selected=selector.Select(core.InitialMaterials,speciesId,observedColor,selectionRandom,population);
            if(selected==null)return HostShopSeedPurchasePlan.Rejected("shop-flower-color-unmatched");
            founderPredicate=candidate=>
                candidate.Material.Identity.SpeciesId==selected.Material.Identity.SpeciesId&&
                candidate.Material.Genes.Count==selected.Material.Genes.Count&&
                candidate.Material.Genes.All(pair=>
                    selected.Material.Genes.TryGetValue(pair.Key,out var alleles)&&
                    pair.Value.SequenceEqual(alleles));
        }
        int? red=request.ObservedFlowerColor?.Red,green=request.ObservedFlowerColor?.Green,
            blue=request.ObservedFlowerColor?.Blue;
        var evidence=new HostShopPurchaseEvidence
        {
            TransactionId=transactionId,ShopId=request.ShopId,SpeciesId=speciesId,MaterialId=materialId,Address=address,
            QualifiedItemId=request.QualifiedItemId,PhysicalFingerprint=physicalFingerprint,
            Sets=sets,ItemStack=request.ItemStackPerSet,Quantity=actualQuantity,UnitPrice=request.UnitPrice,
            TotalCost=totalCost,MoneyBefore=request.Money,MoneyAfter=request.Money-totalCost,
            FiniteStock=finite,StockBefore=stockBefore,StockAfter=stockAfter,
            SyncedStockKey=syncedKey,SyncedStockBefore=syncedBefore,SyncedStockAfter=syncedAfter,
            FlowerColorR=red,FlowerColorG=green,FlowerColorB=blue,BatchKey=batchKey,
            AlgorithmVersion=HostShopSeedBatch.AlgorithmVersion
        };
        var inventoryPlan=new GeneticInventoryPlan(transactionId,baseline.AdapterId,baseline.Revision,
            Array.AsReadOnly(new[]{new InventorySlotChange(address,null,
                new GeneticInventorySlot(address,materialId,actualQuantity))
            {
                OutputFlowerColor=request.ObservedFlowerColor
            }}));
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
                    return founder.Material.Kind==GeneticMaterialKind.Individual&&
                        founder.Material.Identity.SpeciesId==speciesId;
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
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
            TargetAddress=address,OutputFlowerColor=request.ObservedFlowerColor,SourceRequest=sourceRequest,
            Evidence=evidence,Baseline=baseline,InventoryPlan=inventoryPlan,Guard=guard,Prepared=prepared
        };
    }
}
