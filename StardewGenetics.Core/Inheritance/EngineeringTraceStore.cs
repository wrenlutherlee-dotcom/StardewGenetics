using StardewGenetics.Core.History;

namespace StardewGenetics.Core.Inheritance;

public enum EngineeringTraceKind { Extraction, Edit }

/// <summary>一次工程编辑中实际发生的单副本替换；必须对应真实供体载体。</summary>
public sealed record InheritanceEditChange(
    string LocusId,
    int CopyPosition,
    string BeforeAlleleId,
    string AfterAlleleId,
    string CarrierMaterialId);

/// <summary>载体批次消耗；同一批次数量须覆盖实际替换次数，不能重复使用同一单位。</summary>
public sealed record InheritanceCarrierConsumption(string CarrierMaterialId, int Quantity);

/// <summary>Core 拥有的工程溯源记录；费用、操作者与游戏时钟由 Host 任务保存。</summary>
public sealed record EngineeringTrace(
    string Id,
    EngineeringTraceKind Kind,
    GeneticTime Time,
    string? SourceMaterialId,
    string? ResultMaterialId,
    IReadOnlyList<InheritanceCarrierConsumption> ConsumedCarriers,
    IReadOnlyList<InheritanceEditChange> Changes,
    string RuleRevision,
    string? LineageNodeId);

public sealed record EngineeringSnapshot(int Version, IReadOnlyList<EngineeringTrace> Traces);

/// <summary>工程溯源追加式存储；不替代生命周期/家系/事务恢复。</summary>
public sealed class EngineeringTraceStore
{
    private readonly List<EngineeringTrace> traces = new();
    private readonly Dictionary<string, EngineeringTrace> byId = new(StringComparer.Ordinal);

    public int Count => traces.Count;

    public bool Record(EngineeringTrace? trace)
    {
        if (!ValidTrace(trace, out var snapshot) || byId.ContainsKey(snapshot!.Id)) return false;
        byId.Add(snapshot.Id, snapshot);
        traces.Add(snapshot);
        return true;
    }

    internal bool CanRecord(EngineeringTrace? trace) =>
        ValidTrace(trace, out var snapshot) && snapshot != null && !byId.ContainsKey(snapshot.Id);

    public EngineeringTrace? Find(string id) =>
        id != null && byId.TryGetValue(id, out var trace) ? Snapshot(trace) : null;

    public IReadOnlyList<EngineeringTrace> ForResult(string materialId) =>
        Array.AsReadOnly(traces.Where(t => t.ResultMaterialId == materialId).Select(Snapshot).ToArray());

    public IReadOnlyList<EngineeringTrace> ForSource(string materialId) =>
        Array.AsReadOnly(traces.Where(t => t.SourceMaterialId == materialId).Select(Snapshot).ToArray());

    public EngineeringSnapshot ExportSnapshot() =>
        new(1, Array.AsReadOnly(traces.Select(Snapshot).ToArray()));

    public bool Restore(EngineeringSnapshot? snapshot)
    {
        if (snapshot == null) return true;
        if (traces.Count != 0 || snapshot.Version != 1 || snapshot.Traces == null) return false;
        var candidates = new List<EngineeringTrace>();
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var trace in snapshot.Traces)
            if (!ValidTrace(trace, out var copy) || !ids.Add(copy!.Id)) return false;
            else candidates.Add(copy);
        foreach (var trace in candidates)
        {
            byId.Add(trace.Id, trace);
            traces.Add(trace);
        }
        return true;
    }

    private static bool ValidTrace(EngineeringTrace? trace, out EngineeringTrace? snapshot)
    {
        snapshot = null;
        if (trace == null || string.IsNullOrWhiteSpace(trace.Id) || !Enum.IsDefined(typeof(EngineeringTraceKind), trace.Kind) ||
            trace.Time == null || string.IsNullOrWhiteSpace(trace.Time.ClockId) || trace.Time.Tick < 0 ||
            string.IsNullOrWhiteSpace(trace.SourceMaterialId) || string.IsNullOrWhiteSpace(trace.ResultMaterialId) ||
            string.IsNullOrWhiteSpace(trace.RuleRevision) || trace.ConsumedCarriers == null || trace.Changes == null ||
            trace.ConsumedCarriers.Any(c => c == null || string.IsNullOrWhiteSpace(c.CarrierMaterialId) || c.Quantity <= 0))
            return false;
        if (trace.ConsumedCarriers.Select(c => c.CarrierMaterialId).Distinct(StringComparer.Ordinal).Count() !=
            trace.ConsumedCarriers.Count) return false;
        if (trace.Changes.Any(c => c == null || string.IsNullOrWhiteSpace(c.LocusId) ||
            c.CopyPosition < 0 || string.IsNullOrWhiteSpace(c.BeforeAlleleId) ||
            string.IsNullOrWhiteSpace(c.AfterAlleleId) || string.IsNullOrWhiteSpace(c.CarrierMaterialId)))
            return false;
        if (trace.Kind == EngineeringTraceKind.Extraction)
        {
            if (trace.ConsumedCarriers.Count != 0 || trace.Changes.Count != 0 || trace.LineageNodeId != null)
                return false;
        }
        else
        {
            if (trace.ConsumedCarriers.Count == 0 || trace.Changes.Count == 0 ||
                string.IsNullOrWhiteSpace(trace.LineageNodeId)) return false;
        }
        snapshot = trace with
        {
            ConsumedCarriers = Array.AsReadOnly(trace.ConsumedCarriers.Select(c => c with { }).ToArray()),
            Changes = Array.AsReadOnly(trace.Changes.Select(c => c with { }).ToArray())
        };
        return true;
    }

    private static EngineeringTrace Snapshot(EngineeringTrace trace) => trace with
    {
        ConsumedCarriers = Array.AsReadOnly(trace.ConsumedCarriers.ToArray()),
        Changes = Array.AsReadOnly(trace.Changes.ToArray())
    };
}
