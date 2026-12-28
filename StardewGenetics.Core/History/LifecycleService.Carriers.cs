using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Inheritance;

namespace StardewGenetics.Core.History;

/// <summary>生命周期中受管的已装载承载物批次；共享状态机、事件序列、历史与恢复，不建平行系统。</summary>
public sealed record TrackedCarrier(
    InheritanceCarrier Carrier,
    string State,
    int Quantity,
    HistoryLevel Level,
    GeneticTime CreatedAt,
    GeneticTime UpdatedAt);

public sealed partial class LifecycleService
{
    private readonly Dictionary<string, TrackedCarrier> carriers = new(StringComparer.Ordinal);

    public TrackedCarrier? FindCarrier(string carrierId) =>
        carrierId != null && carriers.TryGetValue(carrierId, out var carrier) ? carrier : null;

    /// <summary>导出当前受管已装载承载物批次的只读快照；空白承载物无受管身份不在其中</summary>
    public IReadOnlyList<TrackedCarrier> ExportCarriers() =>
        Array.AsReadOnly(carriers.Values.OrderBy(c => c.Carrier.MaterialId, StringComparer.Ordinal).ToArray());

    private bool TryPrepareCarrier(InheritanceCarrier? carrier, string materialId, int quantity,
        GeneticTime time, string eventId, HistoryLevel level, string operationId,
        out InheritanceCarrier? snapshot)
    {
        snapshot = null;
        if (inheritance == null || carrier == null || string.IsNullOrWhiteSpace(materialId) ||
            materials.ContainsKey(materialId) || carriers.ContainsKey(materialId) || quantity <= 0 ||
            !ValidTime(time) || !ValidEvent(eventId) || !Enum.IsDefined(typeof(HistoryLevel), level) ||
            string.IsNullOrWhiteSpace(operationId))
            return false;
        if (carrier.MaterialId != null && carrier.MaterialId != materialId) return false;
        var candidate = carrier with { MaterialId = materialId };
        if (InheritanceCarrierValidation.Validate(candidate, inheritance).Count != 0) return false;
        snapshot = candidate;
        return true;
    }

    internal bool CanTrackCarrier(InheritanceCarrier? carrier, string materialId, int quantity,
        GeneticTime time, string eventId, HistoryLevel level = HistoryLevel.Basic,
        string operationId = InheritanceOperations.CarrierCreated) =>
        TryPrepareCarrier(carrier, materialId, quantity, time, eventId, level, operationId, out _);

    /// <summary>登记已装载承载物批次；空白承载物无受管身份、不在此登记。</summary>
    public InheritanceCarrier? TrackCarrier(InheritanceCarrier? carrier, string materialId, int quantity,
        GeneticTime time, string eventId, HistoryLevel level = HistoryLevel.Basic,
        string operationId = InheritanceOperations.CarrierCreated, string? detail = null)
    {
        if (!TryPrepareCarrier(carrier, materialId, quantity, time, eventId, level, operationId, out var snapshot) ||
            snapshot == null) return null;
        carriers.Add(materialId, new(snapshot, "core.active", quantity, level, time, time));
        Append(materialId, eventId, time, operationId, null, "core.active", quantity, detail,
            level != HistoryLevel.Off);
        return snapshot;
    }

    /// <summary>变更已装载承载物生命周期状态，复用同一状态定义、转换与事件序列。</summary>
    public bool ChangeCarrierState(string carrierId, string next, GeneticTime time, string eventId,
        string operationId, string? detail = null)
    {
        if (!carriers.TryGetValue(carrierId, out var current) || !ValidTime(time) || !ValidEvent(eventId) ||
            string.IsNullOrWhiteSpace(operationId) || time.ClockId != current.UpdatedAt.ClockId ||
            time.Tick < current.UpdatedAt.Tick || !transitions.Contains((current.State, next))) return false;
        carriers[carrierId] = current with { State = next, UpdatedAt = time };
        bool keep = current.Level >= HistoryLevel.Standard || current.Level == HistoryLevel.Basic &&
            (states[next].Terminal || next == "core.sold" || next == "core.lost");
        Append(carrierId, eventId, time, operationId, current.State, next, current.Quantity, detail, keep);
        return true;
    }

    /// <summary>按已确认的物理绑定数量修正已装载承载物批次；保留载荷、身份与来源并记录修复历史。</summary>
    public bool ReconcileCarrierQuantity(string carrierId,int quantity,GeneticTime time,string eventId,
        string operationId,string? detail=null)
    {
        if(!carriers.TryGetValue(carrierId,out var current)||
            current.State is not ("core.active" or "core.stored")||
            quantity<=0||quantity==current.Quantity||!ValidTime(time)||!ValidEvent(eventId)||
            string.IsNullOrWhiteSpace(operationId)||time.ClockId!=current.UpdatedAt.ClockId||
            time.Tick<current.UpdatedAt.Tick)return false;
        carriers[carrierId]=current with {Quantity=quantity,UpdatedAt=time};
        Append(carrierId,eventId,time,operationId,current.State,current.State,quantity,detail,current.Level!=HistoryLevel.Off);
        return true;
    }

    private bool AvailableCarrier(string id, GeneticTime time, out TrackedCarrier? carrier)
    {
        carrier = null;
        return ValidTime(time) && carriers.TryGetValue(id, out carrier) &&
            (carrier.State == "core.active" || carrier.State == "core.stored") &&
            time.ClockId == carrier.UpdatedAt.ClockId && time.Tick >= carrier.UpdatedAt.Tick;
    }

    internal bool CanConsumeCarriers(string id, int quantity, GeneticTime time) =>
        AvailableCarrier(id, time, out var source) && source != null && quantity > 0 && quantity <= source.Quantity;

    private void RecordCarrier(string id, TrackedCarrier old, int amount, string next, GeneticTime time,
        string eventId, string operation, string? detail)
    {
        carriers[id] = old with { Quantity = amount, State = next, UpdatedAt = time };
        Append(id, eventId, time, operation, old.State, next, amount, detail, old.Level != HistoryLevel.Off);
    }

    /// <summary>拆分保留完整载荷/来源/溯源，创建独立批次身份；数量守恒且不复制载体。</summary>
    public InheritanceCarrier? SplitCarrier(string sourceId, string newId, int quantity, GeneticTime time,
        string sourceEvent, string newEvent)
    {
        if (!AvailableCarrier(sourceId, time, out var source) || source == null || quantity <= 0 ||
            quantity >= source.Quantity || string.IsNullOrWhiteSpace(newId) ||
            materials.ContainsKey(newId) || carriers.ContainsKey(newId) ||
            !BatchEvents(sourceEvent, newEvent)) return null;
        var child = source.Carrier with { MaterialId = newId };
        RecordCarrier(sourceId, source, source.Quantity - quantity, source.State, time, sourceEvent,
            InheritanceOperations.CarrierSplit, newId);
        carriers.Add(newId, new(child, source.State, quantity, source.Level, time, time));
        Append(newId, newEvent, time, InheritanceOperations.CarrierSplitCreated, null, source.State,
            quantity, sourceId, source.Level != HistoryLevel.Off);
        RecordOrigin(newId, BatchOriginKind.Split, new BatchContribution(sourceId, quantity));
        return child;
    }

    /// <summary>合并两个完整等价承载物批次；任意定义/载荷/来源/日期/溯源差异拒绝，数量守恒。</summary>
    public InheritanceCarrier? MergeCarriers(string firstId, string secondId, string newId, GeneticTime time,
        string firstEvent, string secondEvent, string newEvent)
    {
        if (!AvailableCarrier(firstId, time, out var first) || first == null) return null;
        return MergeCarriers(firstId, secondId, newId, first.Quantity, time, firstEvent, secondEvent, newEvent);
    }

    /// <summary>
    /// 将来源承载物批次的指定数量合入完整接收批次；与材料批次部分合并语义一致，
    /// 未转入的来源保留原批次身份与数量，载荷不一致/状态不同/非法数量拒绝。
    /// </summary>
    public InheritanceCarrier? MergeCarriers(string firstId, string secondId, string newId, int quantity,
        GeneticTime time, string firstEvent, string secondEvent, string newEvent)
    {
        if (!AvailableCarrier(firstId, time, out var first) || first == null ||
            !AvailableCarrier(secondId, time, out var second) || second == null ||
            firstId == secondId || first.State != second.State || string.IsNullOrWhiteSpace(newId) ||
            materials.ContainsKey(newId) || carriers.ContainsKey(newId) ||
            !BatchEvents(firstEvent, secondEvent, newEvent) ||
            !InheritanceCarrierRules.Equivalent(first.Carrier, second.Carrier) ||
            quantity <= 0 || quantity > first.Quantity ||
            quantity > int.MaxValue - second.Quantity) return null;
        var child = first.Carrier with { MaterialId = newId };
        int total = quantity + second.Quantity;
        var level = (HistoryLevel)Math.Max((int)first.Level, (int)second.Level);
        bool all = quantity == first.Quantity;
        RecordCarrier(firstId, first, all ? first.Quantity : first.Quantity - quantity,
            all ? "core.consumed" : first.State, time, firstEvent,
            InheritanceOperations.CarrierMerged, newId);
        RecordCarrier(secondId, second, second.Quantity, "core.consumed", time, secondEvent,
            InheritanceOperations.CarrierMerged, newId);
        carriers.Add(newId, new(child, first.State, total, level, time, time));
        Append(newId, newEvent, time, InheritanceOperations.CarrierMergeCreated, null, first.State,
            total, System.Text.Json.JsonSerializer.Serialize(new[] { firstId, secondId }),
            level != HistoryLevel.Off);
        RecordOrigin(newId, BatchOriginKind.Merge, new BatchContribution(firstId, quantity),
            new BatchContribution(secondId, second.Quantity));
        return child;
    }

    /// <summary>消耗指定数量载体（一次性使用）；全部消耗后进入终止状态，部分消耗保留剩余。</summary>
    public bool ConsumeCarriers(string id, int quantity, GeneticTime time, string eventId)
    {
        if (!AvailableCarrier(id, time, out var source) || source == null || quantity <= 0 ||
            quantity > source.Quantity || !BatchEvents(eventId)) return false;
        bool all = quantity == source.Quantity;
        RecordCarrier(id, source, all ? source.Quantity : source.Quantity - quantity,
            all ? "core.consumed" : source.State, time, eventId, InheritanceOperations.CarrierConsumed,
            quantity.ToString(System.Globalization.CultureInfo.InvariantCulture));
        return true;
    }
}
