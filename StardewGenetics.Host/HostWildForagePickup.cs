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

/// <summary>自然采集物分支分类：仅普通未绑定自然生成地面物进入接管，其余保持原版路径。</summary>
internal enum HostWildForageBranchDecision { NotApplicable, Takeover }

/// <summary>自然采集物分支规划状态。</summary>
internal enum HostWildForagePickupStatus { Rejected, Prepared }

/// <summary>与游戏对象解耦的自然生成采集物事实；身份不包含对象引用或坐标。</summary>
internal sealed record HostWildForageFacts
{
    internal string QualifiedItemId {get;init;}="";
    internal string? ObjectType {get;init;}
    internal bool IsSpawnedObject {get;init;}
    internal bool IsErrorItem {get;init;}
    internal bool IsBigCraftable {get;init;}
    internal bool PlainSupportedType {get;init;}
    internal bool IsQuestItem {get;init;}
    internal int SpecialVariable {get;init;}
    internal int Stack {get;init;}=1;
    internal bool HasGeneticBinding {get;init;}
    internal bool HasSpecialReceiptBehavior {get;init;}
    internal bool HostMainPlayer {get;init;}
    internal bool PersistentLocation {get;init;}=true;
    internal bool RidingHorse {get;init;}
    internal bool FestivalEventActive {get;init;}
    internal bool OtherInteractionPossible {get;init;}
}

/// <summary>B8.2 自然采集分支判定与物种映射资格；复用现有 item/harvest 映射，不建立第二套来源系统。</summary>
internal static class HostWildForagePickupClassifier
{
    /// <summary>原版 Crop.specialVariable_farmedForageCrop：玩家种植野生种子成熟后生成的地面物标记。</summary>
    internal const int FarmedForageCropSpecialVariable=724519;
    private static readonly HashSet<string> SpecialReceiptItemIds=new(StringComparer.Ordinal)
    {
        "(O)GoldCoin","(O)73","(O)858","(O)930","(O)875","(O)876","(O)897","(BC)256",
        "(O)535","(O)428","(O)102","(O)390","(O)384","(O)380","(O)386","(O)378",
        "(O)74","(O)72","(BC)248","(O)434"
    };

    /// <summary>
    /// 仅普通 Object/ColoredObject 的未绑定自然生成地面物（非玩家种植标记、非任务/交互物、单件堆叠）
    /// 且具备唯一一致的 stardew 物品映射时才属于接管范围；其余（含玩家种植采集类作物）保持原版行为。
    /// </summary>
    internal static HostWildForageBranchDecision ClassifyBranch(SpeciesBindings? bindings,
        HostWildForageFacts? facts)
    {
        if(bindings==null||facts==null||!IsPlainNaturalSpawn(facts))return HostWildForageBranchDecision.NotApplicable;
        if(!TryResolveWildForageSpecies(bindings,facts.QualifiedItemId,out _))
            return HostWildForageBranchDecision.NotApplicable;
        return HostWildForageBranchDecision.Takeover;
    }

    internal static bool IsPlainNaturalSpawn(HostWildForageFacts? facts)
        =>facts!=null&&!string.IsNullOrWhiteSpace(facts.QualifiedItemId)&&facts.PlainSupportedType&&
            !facts.IsErrorItem&&!facts.IsBigCraftable&&facts.IsSpawnedObject&&!facts.IsQuestItem&&
            !string.IsNullOrWhiteSpace(facts.ObjectType)&&facts.ObjectType!="Crafting"&&
            facts.ObjectType!="interactive"&&facts.SpecialVariable==0&&facts.Stack==1&&
            !facts.HasGeneticBinding&&!facts.HasSpecialReceiptBehavior&&facts.HostMainPlayer&&
            facts.PersistentLocation&&!facts.RidingHorse&&!facts.FestivalEventActive&&
            !facts.OtherInteractionPossible;

    /// <summary>
    /// 原版 OnItemReceived 对特定特殊物品/配方/拾取旗标/矿物古物会执行移出背包、货币化或特殊奖励等
    /// 不可逆副作用；这些物品不进入野生采集接管范围，保持原版领取路径。
    /// </summary>
    internal static bool HasSpecialReceiptBehavior(string? qualifiedItemId,bool specialItem,
        bool isRecipe,bool hasPickupFlag,bool mineralOrArch)
        =>specialItem||isRecipe||hasPickupFlag||mineralOrArch||
            (qualifiedItemId!=null&&SpecialReceiptItemIds.Contains(qualifiedItemId));

    /// <summary>
    /// 解析自然采集物对应的遗传物种：必须具备非载体 item 映射，且同一物品的全部 stardew 映射
    /// 必须指向同一物种且不是载体映射；冲突或缺失映射保持原版行为。
    /// </summary>
    internal static bool TryResolveWildForageSpecies(SpeciesBindings? bindings,string? qualifiedItemId,
        out string? speciesId)
    {
        speciesId=null;
        if(bindings==null||string.IsNullOrWhiteSpace(qualifiedItemId))return false;
        var item=bindings.Find("stardew",qualifiedItemId,MaterialRoles.Item);
        if(item==null||item.AdapterId!="stardew"||item.Role!=MaterialRoles.Item||
            item.CarrierDefinitionId!=null||string.IsNullOrWhiteSpace(item.SpeciesId))return false;
        foreach(var binding in bindings.Export())
        {
            if(binding==null||binding.AdapterId!="stardew"||
                !string.Equals(binding.ObjectId,qualifiedItemId,StringComparison.Ordinal))continue;
            if(binding.CarrierDefinitionId!=null||string.IsNullOrWhiteSpace(binding.SpeciesId)||
                !string.Equals(binding.SpeciesId,item.SpeciesId,StringComparison.Ordinal))return false;
        }
        speciesId=item.SpeciesId;
        return true;
    }
}

/// <summary>玩家背包槽位只读事实；用于兼容堆叠与原版容量分配，不携带游戏对象或写入能力。</summary>
internal sealed record HostWildForageInventorySlot
{
    internal InventoryAddress Address {get;init;}=new("","","");
    internal bool Empty {get;init;}
    internal string? MaterialId {get;init;}
    internal int Quantity {get;init;}
    internal bool RuntimeStackCompatible {get;init;}
    internal int MaximumStackSize {get;init;}=999;
}

/// <summary>自然采集物拾取规划输入；仅包含稳定计划数据，不读取运行时哈希、时钟、坐标身份或 Game1.random。</summary>
internal sealed record HostWildForagePickupRequest
{
    internal string SaveId {get;init;}="";
    internal long AbsoluteDay {get;init;}
    internal GeneticTime Time {get;init;}=new("",0);
    internal string PlayerContainerId {get;init;}="";
    internal long PlayerUniqueId {get;init;}
    internal int InventorySlotCount {get;init;}
    internal bool HostReady {get;init;}
    internal bool HostMainPlayer {get;init;}=true;
    internal string LocationUniqueName {get;init;}="";
    internal int TileX {get;init;}
    internal int TileY {get;init;}
    internal string QualifiedItemId {get;init;}="";
    internal HostStackView? ItemView {get;init;}
    internal int Quality {get;init;}
    internal int DesiredQuantity {get;init;}=1;
    internal FlowerColor? ObservedFlowerColor {get;init;}
    internal IReadOnlyList<HostWildForageInventorySlot>? InventorySlots {get;init;}
}

/// <summary>多槽/堆叠合并分配恢复证据；与冻结库存计划逐槽对应。</summary>
internal sealed record HostWildForageAllocationEvidence
{
    public InventoryAddress Address {get;init;}=new("","","");
    public bool Merge {get;init;}
    public string? BaselineMaterialId {get;init;}
    public int BaselineQuantity {get;init;}
    public string OutputMaterialId {get;init;}="";
    public int OutputQuantity {get;init;}
    public int TransferredQuantity {get;init;}
}

/// <summary>
/// 自然采集物拾取恢复证据；随既有始祖登记事件载荷持久化，不新增存档或恢复日志字段。
/// 自然生成物没有持久唯一 ID，因此材料身份来自既有背包地址/物品指纹/数量/代次契约，
/// 而位置/地块与物品快照仅作为联合事务的实体移除与恢复证明，不作为材料身份。
/// </summary>
internal sealed record HostWildForagePickupEvidence
{
    public string TransactionId {get;init;}="";
    public string LocationName {get;init;}="";
    public int TileX {get;init;}
    public int TileY {get;init;}
    public string SpeciesId {get;init;}="";
    public string MaterialId {get;init;}="";
    public string QualifiedItemId {get;init;}="";
    public string PhysicalFingerprint {get;init;}="";
    public string SourceItemFingerprint {get;init;}="";
    public string OutputItemFingerprint {get;init;}="";
    public string EntityFingerprint {get;init;}="";
    public int Quality {get;init;}
    public int Quantity {get;init;}
    public int? ObservedFlowerColorR {get;init;}
    public int? ObservedFlowerColorG {get;init;}
    public int? ObservedFlowerColorB {get;init;}
    public string AlgorithmVersion {get;init;}="";
    public InventoryAddress Address {get;init;}=new("","","");
    public HostWildForageAllocationEvidence[]? Allocations {get;init;}
}

/// <summary>既有始祖登记事件的野生采集载荷包络；顶层保留既有关键字段。</summary>
internal sealed record HostWildForageFounderEventEnvelope(
    string SpeciesId,
    InventoryAddress Address,
    int Quantity,
    string PhysicalFingerprint,
    HostWildForagePickupEvidence? ForagePickup);

/// <summary>确定性野生批次键、来源上下文与随机源；不包含对象引用、槽位或材料身份。</summary>
internal static class HostWildForageIdentity
{
    internal const string AlgorithmVersion="stardew.wild-founder.v1";
    internal const string SourceType="stardew.wild";
    internal const string InventoryAdapterId="stardew.inventory";
    internal const string BindingKey="StardewGenetics.Host/material";
    internal const string CarrierBindingKey="StardewGenetics.Host/inheritanceCarrier";

    internal static string? NormalizeSourceId(string? locationUniqueName)=>
        HostFounderSourceIdentifier.IsValid(locationUniqueName)?locationUniqueName:null;

    internal static HostFounderSourceRequest BuildSourceRequest(string speciesId,string locationUniqueName)=>
        new(speciesId,SourceType,NormalizeSourceId(locationUniqueName));

    internal static string ComputeBatchKey(string saveId,long absoluteDay,string speciesId,
        string qualifiedItemId,int quality,string outputItemFingerprint,string sourceItemFingerprint,
        string locationUniqueName,int tileX,int tileY)
    {
        if(string.IsNullOrWhiteSpace(saveId)||absoluteDay<0||string.IsNullOrWhiteSpace(speciesId)||
            string.IsNullOrWhiteSpace(qualifiedItemId)||quality is not (0 or 1 or 2 or 4)||
            !IsHex64(outputItemFingerprint)||!IsHex64(sourceItemFingerprint)||
            string.IsNullOrWhiteSpace(locationUniqueName)||tileX<0||tileY<0)
            throw new ArgumentException("Invalid wild forage batch key input.");
        string? sourceId=NormalizeSourceId(locationUniqueName);
        // 自然实体抽样域 = 玩法日 + 来源物种/物品/品质 + 地点/瓦片/源物品稳定指纹；
        // 仅用于确定性随机输入，不进入材料持久身份或存档。
        return HostStableIdentity.Fingerprint("stardew.wild-batch.v1",AlgorithmVersion,saveId,
            absoluteDay.ToString(CultureInfo.InvariantCulture),speciesId,qualifiedItemId,
            quality.ToString(CultureInfo.InvariantCulture),outputItemFingerprint,sourceItemFingerprint,
            SourceType,sourceId==null?"generic":"id:"+sourceId,locationUniqueName,
            tileX.ToString(CultureInfo.InvariantCulture),tileY.ToString(CultureInfo.InvariantCulture));
    }

    internal static string ComputePhysicalFingerprint(string speciesId,string qualifiedItemId,int quality,
        int quantity,string outputItemFingerprint,string locationUniqueName)
    {
        if(string.IsNullOrWhiteSpace(speciesId)||string.IsNullOrWhiteSpace(qualifiedItemId)||
            quality is not (0 or 1 or 2 or 4)||quantity is < 1 or > 2||
            !IsHex64(outputItemFingerprint)||string.IsNullOrWhiteSpace(locationUniqueName))
            throw new ArgumentException("Invalid wild forage physical fingerprint input.");
        string? sourceId=NormalizeSourceId(locationUniqueName);
        return HostStableIdentity.Fingerprint("stardew.wild-pickup.v1",AlgorithmVersion,speciesId,
            qualifiedItemId,quality.ToString(CultureInfo.InvariantCulture),
            quantity.ToString(CultureInfo.InvariantCulture),outputItemFingerprint,SourceType,
            sourceId==null?"generic":"id:"+sourceId);
    }

    internal static string ComputeEntityFingerprint(string sourceItemFingerprint,string locationName,
        int tileX,int tileY)
    {
        if(!IsHex64(sourceItemFingerprint)||string.IsNullOrWhiteSpace(locationName)||tileX<0||tileY<0)
            throw new ArgumentException("Invalid wild forage entity fingerprint input.");
        return HostStableIdentity.Fingerprint("stardew.wild-entity.v1",AlgorithmVersion,
            sourceItemFingerprint,locationName,tileX.ToString(CultureInfo.InvariantCulture),
            tileY.ToString(CultureInfo.InvariantCulture));
    }

    internal static Random CreateRandom(byte[] secret,string saveId,string batchKey)
    {
        if(secret==null||secret.Length<32)throw new ArgumentException("Invalid host secret.",nameof(secret));
        if(string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(batchKey))
            throw new ArgumentException("Invalid wild forage random input.");
        return new CalculationRandom(secret).Create(saveId,"wild-founder",batchKey,AlgorithmVersion);
    }

    internal static bool IsHex64(string? value)=>value is {Length:64}&&
        value.All(c=>c is >= '0' and <= '9' or >= 'A' and <= 'F');
}

/// <summary>自然采集物实体观测状态分类；仅用于事务恢复证明，不充当材料持久身份。</summary>
internal enum HostWildForageEntityState { Unknown, PresentOriginal, Absent, DifferentEntity }

internal static class HostWildForageEntityStateInspector
{
    /// <summary>按位置唯一可用性、地块物品存在性与完整实体指纹分类原始自然实体状态。</summary>
    internal static HostWildForageEntityState Classify(bool locationAvailableUnique,bool hasObjectAtTile,
        string? actualObjectFingerprint,string expectedEntityFingerprint)
    {
        if(!locationAvailableUnique||!HostWildForageIdentity.IsHex64(expectedEntityFingerprint))
            return HostWildForageEntityState.Unknown;
        if(!hasObjectAtTile)return HostWildForageEntityState.Absent;
        if(!HostWildForageIdentity.IsHex64(actualObjectFingerprint))
            return HostWildForageEntityState.DifferentEntity;
        return string.Equals(actualObjectFingerprint,expectedEntityFingerprint,StringComparison.Ordinal)
            ?HostWildForageEntityState.PresentOriginal:HostWildForageEntityState.DifferentEntity;
    }

    /// <summary>回滚/未应用证明要求原自然实体仍精确保留在原地。</summary>
    internal static bool MatchesBefore(HostWildForageEntityState state)=>
        state==HostWildForageEntityState.PresentOriginal;

    /// <summary>提交后证明只要求原实体已不存在；同格出现全新不同实体不视为原实体残留。</summary>
    internal static bool MatchesRemoved(HostWildForageEntityState state)=>
        state is HostWildForageEntityState.Absent or HostWildForageEntityState.DifferentEntity;

    /// <summary>
    /// 提交确认专用实体证明：Absent/DifferentEntity 只有在 Core 候选、库存、回执与日志边界
    /// 已由联合分析完整证明后才有意义；同指纹实体仅当当前游戏日严格晚于事务创建日时视为
    /// 未来自然刷新允许，同一日内的同指纹残留/替换继续保守阻断。
    /// </summary>
    internal static bool MatchesCommitted(HostWildForageEntityState state,long transactionDay,
        long currentDay)
    {
        if(transactionDay<0||currentDay<0)return false;
        if(MatchesRemoved(state))return true;
        return state==HostWildForageEntityState.PresentOriginal&&currentDay>transactionDay;
    }
}

/// <summary>自然采集拾取规划结果；不包含任何已执行的物理写入。</summary>
internal sealed class HostWildForagePickupPlan
{
    internal HostWildForagePickupStatus Status {get;init;}
    internal string? ErrorCode {get;init;}
    internal string SaveId {get;init;}="";
    internal string LocationUniqueName {get;init;}="";
    internal int TileX {get;init;}
    internal int TileY {get;init;}
    internal string? SourceId {get;init;}
    internal string SpeciesId {get;init;}="";
    internal string QualifiedItemId {get;init;}="";
    internal string? Population {get;init;}
    internal string BatchKey {get;init;}="";
    internal string PhysicalFingerprint {get;init;}="";
    internal string? MaterialId {get;init;}
    internal string? TransactionId {get;init;}
    internal string? TransactionFingerprint {get;init;}
    internal int Quality {get;init;}
    internal int DesiredQuantity {get;init;}
    internal int ActualQuantity {get;init;}
    internal long AbsoluteDay {get;init;}
    internal GeneticTime Time {get;init;}=new("",0);
    internal InventoryAddress? FirstAddress {get;init;}
    internal FlowerColor? ObservedFlowerColor {get;init;}
    internal HostFounderSourceRequest? SourceRequest {get;init;}
    internal HostWildForagePickupEvidence? Evidence {get;init;}
    internal IReadOnlyList<HostWildForageAllocationEvidence> Allocations {get;init;}=
        Array.Empty<HostWildForageAllocationEvidence>();
    internal GeneticInventorySnapshot? Baseline {get;init;}
    internal GeneticInventoryPlan? InventoryPlan {get;init;}
    internal PhysicalInventoryGuard? Guard {get;init;}
    internal PreparedTransaction? Prepared {get;init;}
    internal bool GathererExtraGranted=>ActualQuantity>1;

    internal static HostWildForagePickupPlan Rejected(string errorCode)=>new(){
        Status=HostWildForagePickupStatus.Rejected,ErrorCode=errorCode};
}

/// <summary>
/// 自然采集拾取恢复证据编解码与严格校验；复用既有始祖登记事件载荷，不新增持久化字段。
/// 证据必须与事件顶层字段、库存计划逐槽分配、品质/颜色/数量算术及实体指纹完全一致。
/// </summary>
internal static class HostWildForagePickupEvidenceCodec
{
    internal const string EventType="core.material.founder.registered";
    internal const string ForageProperty="ForagePickup";
    internal const string ShopProperty="ShopPurchase";

    internal static string SerializeEvent(HostWildForagePickupEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        return JsonSerializer.Serialize(new HostWildForageFounderEventEnvelope(evidence.SpeciesId,
            evidence.Address,evidence.Quantity,evidence.PhysicalFingerprint,evidence));
    }

    /// <summary>检测事件是否声明了野生采集证据；无法解析的 JSON 按可疑载荷处理以保持 fail-closed。</summary>
    internal static bool MentionsForagePickup(string? eventType,string? payload)
    {
        if(eventType!=EventType||payload==null)return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            return document.RootElement.ValueKind==JsonValueKind.Object&&
                document.RootElement.TryGetProperty(ForageProperty,out _);
        }
        catch(JsonException){return true;}
    }

    internal static bool MentionsForagePickup(IReadOnlyList<GeneticEventDraft>? events)=>
        events!=null&&events.Any(evt=>evt!=null&&MentionsForagePickup(evt.Type,evt.Payload));

    /// <summary>从已提交 Core 状态中原材料的创建时间取得事务发生日（tick/10000）；缺失或时钟不符返回 false。</summary>
    internal static bool TryGetTransactionDay(CoreSaveState? state,string saveId,string materialId,
        out long transactionDay)
    {
        transactionDay=-1;
        if(state==null||string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(materialId))
            return false;
        var material=state.Lifecycle.Find(materialId);
        if(material==null||material.CreatedAt==null||material.CreatedAt.Tick<0||
            material.CreatedAt.ClockId!="stardew:"+saveId)return false;
        transactionDay=material.CreatedAt.Tick/10000;
        return transactionDay>=0;
    }

    internal static bool TryParsePayload(string? payload,out HostWildForagePickupEvidence? evidence)
    {
        evidence=null;
        if(string.IsNullOrWhiteSpace(payload))return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            if(document.RootElement.ValueKind!=JsonValueKind.Object||
                document.RootElement.TryGetProperty(ShopProperty,out _)||
                !document.RootElement.TryGetProperty(ForageProperty,out var forage)||
                forage.ValueKind!=JsonValueKind.Object)return false;
            var envelope=JsonSerializer.Deserialize<HostWildForageFounderEventEnvelope>(payload);
            var parsed=envelope?.ForagePickup;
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

    /// <summary>从已冻结联合意图中读取并完整校验野生采集证据；非野生采集返回 false。</summary>
    internal static bool TryReadFromIntent(JointInventoryIntent? intent,
        out HostWildForagePickupEvidence? evidence)
    {
        evidence=null;
        if(intent?.Core?.Events is not {Count:1} events||events[0] is not { } evt||
            evt.Type!=EventType||!TryParsePayload(evt.Payload,out var parsed)||parsed==null)
            return false;
        if(!MatchesIntent(parsed,intent))return false;
        evidence=parsed;
        return true;
    }

    /// <summary>校验证据与冻结 Core 事件、库存计划、分配算术、品质/花色及实体指纹完全一致。</summary>
    internal static bool MatchesIntent(HostWildForagePickupEvidence? evidence,JointInventoryIntent? intent)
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
        if(string.IsNullOrWhiteSpace(evidence.LocationName)||string.IsNullOrWhiteSpace(evidence.SpeciesId)||
            string.IsNullOrWhiteSpace(evidence.MaterialId)||string.IsNullOrWhiteSpace(evidence.QualifiedItemId)||
            string.IsNullOrWhiteSpace(evidence.PhysicalFingerprint)||evidence.TileX<0||evidence.TileY<0||
            evidence.AlgorithmVersion!=HostWildForageIdentity.AlgorithmVersion||
            !HostWildForageIdentity.IsHex64(evidence.SourceItemFingerprint)||
            !HostWildForageIdentity.IsHex64(evidence.OutputItemFingerprint)||
            !HostWildForageIdentity.IsHex64(evidence.EntityFingerprint)||
            !HostWildForageIdentity.IsHex64(evidence.PhysicalFingerprint)||
            !IsCanonicalPlayerSlot(evidence.Address))
            return false;
        if(evidence.Quality is not (0 or 1 or 2 or 4)||evidence.Quantity is < 1 or > 2)return false;
        try
        {
            if(evidence.EntityFingerprint!=HostWildForageIdentity.ComputeEntityFingerprint(
                    evidence.SourceItemFingerprint,evidence.LocationName,evidence.TileX,evidence.TileY))
                return false;
            if(evidence.PhysicalFingerprint!=HostWildForageIdentity.ComputePhysicalFingerprint(
                    evidence.SpeciesId,evidence.QualifiedItemId,evidence.Quality,evidence.Quantity,
                    evidence.OutputItemFingerprint,evidence.LocationName))return false;
        }
        catch(ArgumentException){return false;}
        bool hasR=evidence.ObservedFlowerColorR.HasValue,hasG=evidence.ObservedFlowerColorG.HasValue,
            hasB=evidence.ObservedFlowerColorB.HasValue;
        if(hasR!=hasG||hasR!=hasB)return false;
        int colorR=0,colorG=0,colorB=0;
        if(hasR)
        {
            colorR=evidence.ObservedFlowerColorR!.Value;colorG=evidence.ObservedFlowerColorG!.Value;
            colorB=evidence.ObservedFlowerColorB!.Value;
            if(colorR is < 0 or > 255||colorG is < 0 or > 255||colorB is < 0 or > 255)return false;
        }
        var plan=intent.Inventory;
        if(plan.AdapterId!=HostWildForageIdentity.InventoryAdapterId||plan.TransactionId!=intent.Core.Id||
            plan.Changes is not {Count:>0} changes)return false;
        if(evidence.Allocations==null)return false;
        return MatchesAllocations(evidence,changes,hasR,colorR,colorG,colorB);
    }

    private static bool MatchesAllocations(HostWildForagePickupEvidence evidence,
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
            if(allocation==null||change==null||allocation.Address==null||
                !IsCanonicalPlayerSlot(allocation.Address)||!addresses.Add(allocation.Address)||
                change.Address!=allocation.Address||allocation.TransferredQuantity<=0||
                allocation.OutputQuantity<=0||string.IsNullOrWhiteSpace(allocation.OutputMaterialId)||
                !outputMaterials.Add(allocation.OutputMaterialId))
                return false;
            transferredTotal+=allocation.TransferredQuantity;
            if(transferredTotal>int.MaxValue)return false;
            if(allocation.Merge)
            {
                if(newSlots!=0||string.IsNullOrWhiteSpace(allocation.BaselineMaterialId)||
                    allocation.BaselineQuantity<=0||!baselineMaterials.Add(allocation.BaselineMaterialId)||
                    allocation.BaselineMaterialId==allocation.OutputMaterialId||
                    allocation.BaselineMaterialId==evidence.MaterialId||allocation.OutputMaterialId==evidence.MaterialId||
                    allocation.TransferredQuantity>int.MaxValue-allocation.BaselineQuantity||
                    allocation.OutputQuantity!=allocation.BaselineQuantity+allocation.TransferredQuantity||
                    change.OutputFlowerColor!=null||change.OutputQuality!=null||
                    change.Before is not { } before||change.After is not { } after||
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
                    after.MaterialId!=evidence.MaterialId||after.Quantity!=allocation.OutputQuantity||
                    change.OutputQuality!=evidence.Quality)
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
        if(address==null||address.AdapterId!=HostWildForageIdentity.InventoryAdapterId||
            string.IsNullOrEmpty(address.ContainerId)||
            !address.ContainerId.StartsWith("player:",StringComparison.Ordinal))return false;
        if(!long.TryParse(address.ContainerId["player:".Length..],NumberStyles.Integer,
            CultureInfo.InvariantCulture,out _))return false;
        return int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int slot)&&
            slot>=0&&slot.ToString(CultureInfo.InvariantCulture)==address.SlotId;
    }
}

/// <summary>
/// 野生种质获得生产规划器；预览与执行共用同一零写入流程。
/// 复用 B8.0-R 身份代次探测、X03 来源解析、A2/B8.1-R1 堆叠与 Core 合并契约及联合库存校验；
/// 不额外生成始祖材料，不修改 Core、背包或世界实体。
/// </summary>
internal static class HostWildForagePickupPlanner
{
    private sealed record AllocationSkeleton(InventoryAddress Address,bool Merge,string? BaselineMaterialId,
        int BaselineQuantity,int TransferredQuantity);

    private sealed record MergeOperation(InventoryAddress Address,string TargetMaterialId,int TargetQuantity,
        int TransferredQuantity,string OutputMaterialId,string MixedFamilyId,string SourceEvent,string TargetEvent,
        string OutputEvent);

    /// <summary>
    /// 在任何写入前校验请求、映射、条件、来源上下文、品质/花色、容量与兼容堆叠，
    /// 使用批次键确定性随机选种并冻结 Core 候选与联合库存计划。
    /// </summary>
    internal static HostWildForagePickupPlan Prepare(GeneticsCore core,ICoreTransactionStore store,
        GeneticInventorySnapshot baseline,IReadOnlyList<ObservedInventorySlot> observations,byte[] secret,
        HostWildForagePickupRequest request,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource=null)
    {
        if(core==null||store==null||baseline==null||observations==null||secret==null||secret.Length<32||
            request==null)return HostWildForagePickupPlan.Rejected("wild-invalid-request");
        if(!core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint)||
            !request.HostReady||!request.HostMainPlayer)
            return HostWildForagePickupPlan.Rejected("wild-host-unavailable");
        if(string.IsNullOrWhiteSpace(request.SaveId)||request.AbsoluteDay<0||
            string.IsNullOrWhiteSpace(request.PlayerContainerId)||
            request.PlayerContainerId!="player:"+request.PlayerUniqueId.ToString(CultureInfo.InvariantCulture)||
            request.Time==null||request.Time.ClockId!="stardew:"+request.SaveId||request.Time.Tick<0)
            return HostWildForagePickupPlan.Rejected("wild-invalid-request");
        if(string.IsNullOrWhiteSpace(request.LocationUniqueName)||request.TileX<0||request.TileY<0||
            string.IsNullOrWhiteSpace(request.QualifiedItemId))
            return HostWildForagePickupPlan.Rejected("wild-invalid-request");
        if(request.Quality is not (0 or 1 or 2 or 4)||request.DesiredQuantity is < 1 or > 2)
            return HostWildForagePickupPlan.Rejected("wild-quantity-invalid");
        var view=request.ItemView;
        if(view==null||!view.Supported||
            !string.Equals(view.QualifiedItemId,request.QualifiedItemId,StringComparison.Ordinal)||
            view.MaximumStackSize<=1||string.IsNullOrWhiteSpace(view.RuntimeType)||
            view.ModData==null||view.ModData.Any(pair=>pair.Key==HostWildForageIdentity.BindingKey||
                pair.Key==HostWildForageIdentity.CarrierBindingKey))
            return HostWildForagePickupPlan.Rejected("wild-item-unsupported");
        if(view.Color.HasValue!=(request.ObservedFlowerColor!=null))
            return HostWildForagePickupPlan.Rejected("wild-color-invalid");
        if(request.ObservedFlowerColor is { } requestedColor&&view.Color is { } packedColor&&
            ((byte)(packedColor&0xFF)!=requestedColor.Red||
             (byte)((packedColor>>8)&0xFF)!=requestedColor.Green||
             (byte)((packedColor>>16)&0xFF)!=requestedColor.Blue))
            return HostWildForagePickupPlan.Rejected("wild-color-invalid");
        if(!HostWildForagePickupClassifier.TryResolveWildForageSpecies(core.Bindings,request.QualifiedItemId,
            out string? speciesId)||speciesId==null)
            return HostWildForagePickupPlan.Rejected("wild-item-mapping-invalid");
        if(!core.Definitions.TryGetSpecies(speciesId,out var species)||species==null)
            return HostWildForagePickupPlan.Rejected("wild-species-unknown");
        var snapshot=store.Read();
        if(snapshot==null||snapshot.SaveId!=request.SaveId)
            return HostWildForagePickupPlan.Rejected("wild-save-unavailable");
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            core.TryRestoreSave(request.SaveId,value,out var restored)?restored:null;
        var current=Restore(snapshot);
        if(current==null)return HostWildForagePickupPlan.Rejected("wild-save-unavailable");
        if(!GeneticInventoryValidation.Valid(baseline)||
            baseline.AdapterId!=HostWildForageIdentity.InventoryAdapterId)
            return HostWildForagePickupPlan.Rejected("wild-inventory-plan-rejected");
        if(!TryOrderInventorySlots(request,baseline,out var orderedSlots)||orderedSlots==null)
            return HostWildForagePickupPlan.Rejected("wild-inventory-plan-rejected");

        var outputView=view with {Quality=request.Quality};
        string sourceItemFingerprint=HostStackContract.ComputeFingerprint(view,true);
        string outputItemFingerprint=HostStackContract.ComputeFingerprint(outputView,true);
        if(string.IsNullOrWhiteSpace(sourceItemFingerprint)||string.IsNullOrWhiteSpace(outputItemFingerprint))
            return HostWildForagePickupPlan.Rejected("wild-item-unsupported");
        string entityFingerprint=HostWildForageIdentity.ComputeEntityFingerprint(sourceItemFingerprint,
            request.LocationUniqueName,request.TileX,request.TileY);
        string batchKey=HostWildForageIdentity.ComputeBatchKey(request.SaveId,request.AbsoluteDay,
            speciesId,request.QualifiedItemId,request.Quality,outputItemFingerprint,
            sourceItemFingerprint,request.LocationUniqueName,request.TileX,request.TileY);
        var sourceRequest=HostWildForageIdentity.BuildSourceRequest(speciesId,request.LocationUniqueName);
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
            return HostWildForagePickupPlan.Rejected(resolutionError!);

        var selectionRandom=HostWildForageIdentity.CreateRandom(secret,request.SaveId,batchKey);
        GeneticRecord? selected;
        if(request.ObservedFlowerColor is { } observedColor)
        {
            var selector=new FlowerFounderSelection(core.Validation,core.Phenotypes,core.Effects);
            selected=selector.Select(core.InitialMaterials,speciesId,observedColor,selectionRandom,population);
            if(selected==null)return HostWildForagePickupPlan.Rejected("wild-flower-color-unmatched");
        }
        else
        {
            selected=core.InitialMaterials.Select(speciesId,selectionRandom,null,population);
            if(selected==null)return HostWildForagePickupPlan.Rejected("wild-core-prepare-failed");
        }
        Func<GeneticRecord,bool> founderPredicate=candidate=>
            candidate.Material.Identity.SpeciesId==selected.Material.Identity.SpeciesId&&
            candidate.Material.Genes.Count==selected.Material.Genes.Count&&
            candidate.Material.Genes.All(pair=>
                selected.Material.Genes.TryGetValue(pair.Key,out var alleles)&&
                pair.Value.SequenceEqual(alleles));

        var skeletons=new List<AllocationSkeleton>();
        int remaining=request.DesiredQuantity;
        foreach(var slot in orderedSlots)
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
            var mergeCheck=core.Merge.Prepare(selected,tracked.Record,MergePolicy.SameGenotype,"wild-merge-check");
            if(!mergeCheck.Allowed||mergeCheck.Material==null)continue;
            int take=Math.Min(remaining,capacity);
            if(take<=0)continue;
            skeletons.Add(new(slot.Address,true,slot.MaterialId,slot.Quantity,take));
            remaining-=take;
        }
        if(remaining>0)
        {
            foreach(var slot in orderedSlots)
            {
                if(!slot.Empty||slot.MaximumStackSize<remaining)continue;
                skeletons.Add(new(slot.Address,false,null,0,remaining));
                remaining=0;
                break;
            }
        }
        int actualQuantity=skeletons.Sum(item=>item.TransferredQuantity);
        if(actualQuantity<=0||skeletons.Count==0)
            return HostWildForagePickupPlan.Rejected("wild-inventory-full");
        if(actualQuantity>request.DesiredQuantity||actualQuantity>2)
            return HostWildForagePickupPlan.Rejected("wild-inventory-plan-rejected");

        var firstAddress=skeletons[0].Address;
        string physicalFingerprint=HostWildForageIdentity.ComputePhysicalFingerprint(speciesId,
            request.QualifiedItemId,request.Quality,actualQuantity,outputItemFingerprint,
            request.LocationUniqueName);
        var initialization=HostFounderBootstrapPlanner.Plan(secret,request.SaveId,
            core.EffectiveRuleFingerprint!,firstAddress,speciesId,physicalFingerprint,actualQuantity,
            null,sourceRequest,species,cachedResolver,current.Lifecycle.Find,
            current.Lifecycle.FindCarrier,store.Find);
        if(initialization.Status!=HostFounderPlanStatus.Prepared)
            return HostWildForagePickupPlan.Rejected(initialization.ErrorCode??"wild-founder-plan-rejected");
        if(!string.Equals(initialization.Population,population,StringComparison.Ordinal))
            return HostWildForagePickupPlan.Rejected("wild-founder-plan-rejected");
        string materialId=initialization.MaterialId!;
        string transactionId=initialization.TransactionId!;
        string transactionFingerprint=initialization.Fingerprint!;
        if(current.Lifecycle.Find(materialId)!=null||current.Lifecycle.FindCarrier(materialId)!=null||
            store.Find(transactionId)!=null)
            return HostWildForagePickupPlan.Rejected("wild-founder-identity-conflict");

        var allocations=new List<HostWildForageAllocationEvidence>(skeletons.Count);
        var mergeOperations=new List<MergeOperation>();
        int leftoverQuantity=0;
        for(int i=0;i<skeletons.Count;i++)
        {
            var skeleton=skeletons[i];
            if(skeleton.Merge)
            {
                string sequence=i.ToString(CultureInfo.InvariantCulture);
                string outputId=HostStableIdentity.Derive(secret,"wild-merge-material",transactionId,
                    skeleton.Address.ContainerId,skeleton.Address.SlotId,skeleton.BaselineMaterialId!,sequence);
                if(outputId==materialId||outputId==skeleton.BaselineMaterialId||
                    current.Lifecycle.Find(outputId)!=null||current.Lifecycle.FindCarrier(outputId)!=null||
                    allocations.Any(item=>item.OutputMaterialId==outputId))
                    return HostWildForagePickupPlan.Rejected("wild-founder-identity-conflict");
                int outputQuantity=checked(skeleton.BaselineQuantity+skeleton.TransferredQuantity);
                string mixedFamilyId=HostStableIdentity.Derive(secret,"wild-merge-family",outputId);
                string sourceEvent=HostStableIdentity.Derive(secret,"wild-merge-event",outputId,"source");
                string targetEvent=HostStableIdentity.Derive(secret,"wild-merge-event",outputId,"target");
                string outputEvent=HostStableIdentity.Derive(secret,"wild-merge-event",outputId,"output");
                mergeOperations.Add(new(skeleton.Address,skeleton.BaselineMaterialId!,skeleton.BaselineQuantity,
                    skeleton.TransferredQuantity,outputId,mixedFamilyId,sourceEvent,targetEvent,outputEvent));
                allocations.Add(new HostWildForageAllocationEvidence
                {
                    Address=skeleton.Address,Merge=true,BaselineMaterialId=skeleton.BaselineMaterialId,
                    BaselineQuantity=skeleton.BaselineQuantity,OutputMaterialId=outputId,
                    OutputQuantity=outputQuantity,TransferredQuantity=skeleton.TransferredQuantity
                });
            }
            else
            {
                leftoverQuantity=checked(leftoverQuantity+skeleton.TransferredQuantity);
                allocations.Add(new HostWildForageAllocationEvidence
                {
                    Address=skeleton.Address,Merge=false,BaselineMaterialId=null,BaselineQuantity=0,
                    OutputMaterialId=materialId,OutputQuantity=skeleton.TransferredQuantity,
                    TransferredQuantity=skeleton.TransferredQuantity
                });
            }
        }
        if(allocations.Sum(item=>(long)item.TransferredQuantity)!=actualQuantity)
            return HostWildForagePickupPlan.Rejected("wild-inventory-plan-rejected");

        int? red=request.ObservedFlowerColor?.Red,green=request.ObservedFlowerColor?.Green,
            blue=request.ObservedFlowerColor?.Blue;
        var evidence=new HostWildForagePickupEvidence
        {
            TransactionId=transactionId,LocationName=request.LocationUniqueName,TileX=request.TileX,
            TileY=request.TileY,SpeciesId=speciesId,MaterialId=materialId,
            QualifiedItemId=request.QualifiedItemId,PhysicalFingerprint=physicalFingerprint,
            SourceItemFingerprint=sourceItemFingerprint,OutputItemFingerprint=outputItemFingerprint,
            EntityFingerprint=entityFingerprint,Quality=request.Quality,Quantity=actualQuantity,
            ObservedFlowerColorR=red,ObservedFlowerColorG=green,ObservedFlowerColorB=blue,
            AlgorithmVersion=HostWildForageIdentity.AlgorithmVersion,Address=allocations[0].Address,
            Allocations=allocations.ToArray()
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
                    OutputQuality=request.Quality,
                    OutputFlowerColor=request.ObservedFlowerColor
                });
            }
        }
        var inventoryPlan=new GeneticInventoryPlan(transactionId,baseline.AdapterId,baseline.Revision,
            Array.AsReadOnly(changes.ToArray()));
        if(!GeneticInventoryValidation.TryProject(baseline,inventoryPlan,out _))
            return HostWildForagePickupPlan.Rejected("wild-inventory-plan-rejected");
        var guard=PhysicalInventoryGuard.ForPlan(baseline,inventoryPlan,observations);
        if(guard==null)return HostWildForagePickupPlan.Rejected("wild-inventory-plan-rejected");
        string nodeId=HostStableIdentity.Derive(secret,"founder-node",materialId);
        string familyId=HostStableIdentity.Derive(secret,"founder-family",materialId);
        string eventId=HostStableIdentity.Derive(secret,"founder-event",materialId);
        string payload=HostWildForagePickupEvidenceCodec.SerializeEvent(evidence);
        var creationRandom=HostWildForageIdentity.CreateRandom(secret,request.SaveId,batchKey);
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
                    var found=state.Lifecycle.Find(materialId);
                    if(leftoverQuantity>0)
                        return found!=null&&found.State=="core.active"&&found.Quantity==leftoverQuantity;
                    return found!=null&&found.State=="core.consumed";
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
                catch(OverflowException){return false;}
            },out var prepared,new[]{new GeneticEventDraft(
                HostWildForagePickupEvidenceCodec.EventType,materialId,payload)});
        if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null)
            return HostWildForagePickupPlan.Rejected(preparedResult.Status is TransactionStatus.Reused or TransactionStatus.Conflict
                ?"wild-transaction-conflict":"wild-core-prepare-failed");
        var intent=new JointInventoryIntent(prepared,inventoryPlan);
        if(!HostWildForagePickupEvidenceCodec.MatchesIntent(evidence,intent))
            return HostWildForagePickupPlan.Rejected("wild-evidence-invalid");
        if(!InventoryTransactionValidation.TryValidate(snapshot,prepared,baseline,inventoryPlan,Restore,out _))
            return HostWildForagePickupPlan.Rejected("wild-joint-validation-rejected");
        return new HostWildForagePickupPlan
        {
            Status=HostWildForagePickupStatus.Prepared,SaveId=request.SaveId,
            LocationUniqueName=request.LocationUniqueName,TileX=request.TileX,TileY=request.TileY,
            SourceId=sourceRequest.SourceId,SpeciesId=speciesId,QualifiedItemId=request.QualifiedItemId,
            Population=population,BatchKey=batchKey,PhysicalFingerprint=physicalFingerprint,
            MaterialId=materialId,TransactionId=transactionId,TransactionFingerprint=transactionFingerprint,
            Quality=request.Quality,DesiredQuantity=request.DesiredQuantity,ActualQuantity=actualQuantity,
            AbsoluteDay=request.AbsoluteDay,Time=request.Time,FirstAddress=firstAddress,
            ObservedFlowerColor=request.ObservedFlowerColor,SourceRequest=sourceRequest,Evidence=evidence,
            Allocations=Array.AsReadOnly(allocations.ToArray()),Baseline=baseline,
            InventoryPlan=inventoryPlan,Guard=guard,Prepared=prepared
        };
    }

    private static bool TryOrderInventorySlots(HostWildForagePickupRequest request,
        GeneticInventorySnapshot baseline,out List<HostWildForageInventorySlot>? ordered)
    {
        ordered=null;
        if(request.InventorySlots==null||request.InventorySlotCount<=0||
            request.InventorySlots.Count!=request.InventorySlotCount)return false;
        var byIndex=new HostWildForageInventorySlot?[request.InventorySlotCount];
        foreach(var slot in request.InventorySlots)
        {
            if(slot==null||slot.Address==null||slot.Address.AdapterId!=HostWildForageIdentity.InventoryAdapterId||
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
        ordered=new List<HostWildForageInventorySlot>(request.InventorySlotCount);
        for(int index=0;index<request.InventorySlotCount;index++)
        {
            if(byIndex[index]==null)return false;
            ordered.Add(byIndex[index]!);
        }
        return true;
    }
}
