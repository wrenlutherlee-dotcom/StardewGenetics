using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Inheritance;

namespace StardewGenetics.Core.History;

public enum HistoryLevel { Off, Basic, Standard, Detailed, Protected }
public sealed record GeneticTime(string ClockId,long Tick);
public sealed record LifecycleState(string Id,bool Terminal);
public sealed record MaterialHistoryEntry(long Sequence,string EventId,string MaterialId,GeneticTime Time,
    string OperationId,string? PreviousState,string State,int Quantity,string? Detail);
public enum BiologicalStatus { Unknown, Alive, Dead }
public sealed record TrackedMaterial(GeneticRecord Record,string State,int Quantity,HistoryLevel Level,
    GeneticTime CreatedAt,GeneticTime UpdatedAt)
{
    public BiologicalStatus BiologicalStatus {get;init;}
}

/// <summary>材料状态独立于家系。时间由宿主提供，事件序号由服务分配。</summary>
public sealed partial class LifecycleService
{
    private readonly MaterialValidation validation;
    private readonly DefinitionRegistry definitions;
    private readonly InheritanceDefinitionRegistry? inheritance;
    private readonly Dictionary<string,LifecycleState> states=new(StringComparer.Ordinal);
    private readonly HashSet<(string From,string To)> transitions=new();
    private readonly Dictionary<string,TrackedMaterial> materials=new(StringComparer.Ordinal);
    private readonly HashSet<string> eventIds=new(StringComparer.Ordinal);
    private readonly List<MaterialHistoryEntry> history=new();
    private long sequence;
    private static readonly IReadOnlyList<LifecycleState> coreStates=Array.AsReadOnly(new[]{
        new LifecycleState("core.active",false),new LifecycleState("core.stored",false),
        new LifecycleState("core.transferred",false),new LifecycleState("core.sold",false),
        new LifecycleState("core.lost",false),new LifecycleState("core.unknown",false),
        new LifecycleState("core.consumed",true),new LifecycleState("core.destroyed",true),
        new LifecycleState("core.dead",true)
    });
    private static readonly IReadOnlyList<LifecycleTransition> coreTransitions=Array.AsReadOnly(
        coreStates.Where(s=>!s.Terminal).SelectMany(from=>coreStates.Select(to=>new LifecycleTransition(from.Id,to.Id))).ToArray());
    /// <summary>内置生命周期状态定义只读快照。</summary>
    public static IReadOnlyList<LifecycleState> CoreStates=>coreStates;
    /// <summary>内置生命周期转换定义只读快照。</summary>
    public static IReadOnlyList<LifecycleTransition> CoreTransitions=>coreTransitions;
    public LifecycleService(DefinitionRegistry definitions):this(definitions,null){}
    public LifecycleService(DefinitionRegistry definitions,InheritanceDefinitionRegistry? inheritance)
    {
        this.definitions=definitions;
        this.inheritance=inheritance;
        validation=new(definitions);
        foreach(var state in coreStates)RegisterState(state);
        foreach(var transition in coreTransitions)RegisterTransition(transition.From,transition.To);
    }
    internal bool HasEvent(string eventId)=>eventIds.Contains(eventId);
    internal bool CanAppendEvents(params string[] eventIds)=>BatchEvents(eventIds);
    internal bool CanConsumeBatch(string id,int quantity,GeneticTime time)=>
        Available(id,time,out var source)&&source!=null&&quantity>0&&quantity<=source.Quantity;
    internal bool CanTrackMaterial(GeneticRecord? record,string materialId,int quantity,GeneticTime time,
        string eventId,HistoryLevel level=HistoryLevel.Basic)=>
        record!=null&&validation.Validate(record).Count==0&&record.MaterialId==null&&
        !string.IsNullOrWhiteSpace(materialId)&&!materials.ContainsKey(materialId)&&!carriers.ContainsKey(materialId)&&
        quantity>0&&ValidTime(time)&&ValidEvent(eventId)&&Enum.IsDefined(typeof(HistoryLevel),level);
    public bool RegisterState(LifecycleState state)=>state!=null && !string.IsNullOrWhiteSpace(state.Id) && states.TryAdd(state.Id,state);
    public bool RegisterTransition(string from,string to)=>states.TryGetValue(from,out var f) && !f.Terminal &&
        states.ContainsKey(to) && transitions.Add((from,to));
    /// <summary>导出当前服务注册的生命周期状态只读快照。</summary>
    public IReadOnlyList<LifecycleState> ExportStates()=>Array.AsReadOnly(
        states.Values.OrderBy(s=>s.Id,StringComparer.Ordinal).ToArray());
    /// <summary>导出当前服务注册的生命周期转换只读快照。</summary>
    public IReadOnlyList<LifecycleTransition> ExportTransitions()=>Array.AsReadOnly(
        transitions.OrderBy(t=>t.From,StringComparer.Ordinal).ThenBy(t=>t.To,StringComparer.Ordinal)
            .Select(t=>new LifecycleTransition(t.From,t.To)).ToArray());
    private static bool ValidTime(GeneticTime time)=>time!=null && !string.IsNullOrWhiteSpace(time.ClockId) && time.Tick>=0;
    private bool ValidEvent(string id)=>!string.IsNullOrWhiteSpace(id) && !eventIds.Contains(id) && sequence<long.MaxValue;

    public GeneticRecord Track(GeneticRecord record,string materialId,int quantity,GeneticTime time,string eventId,
        HistoryLevel level=HistoryLevel.Basic)
    {
        if(validation.Validate(record).Count!=0 || record.MaterialId!=null || string.IsNullOrWhiteSpace(materialId) ||
            materials.ContainsKey(materialId) || carriers.ContainsKey(materialId) || quantity<=0 || !ValidTime(time) ||
            !ValidEvent(eventId) || !Enum.IsDefined(typeof(HistoryLevel),level)) throw new ArgumentException("Invalid material registration.");
        var tracked=OperationRegistry.Snapshot(record with {MaterialId=materialId});
        materials.Add(materialId,new(tracked,"core.active",quantity,level,time,time));
        Append(materialId,eventId,time,"core.lifecycle.created",null,"core.active",quantity,null,level!=HistoryLevel.Off);
        return OperationRegistry.Snapshot(tracked);
    }

    public bool ChangeState(string materialId,string next,GeneticTime time,string eventId,string operationId,string? detail=null)
    {
        if(!materials.TryGetValue(materialId,out var current) || !ValidTime(time) || !ValidEvent(eventId) ||
            string.IsNullOrWhiteSpace(operationId) || time.ClockId!=current.UpdatedAt.ClockId ||
            time.Tick<current.UpdatedAt.Tick || !transitions.Contains((current.State,next))) return false;
        materials[materialId]=current with {State=next,UpdatedAt=time};
        bool keep=current.Level>=HistoryLevel.Standard || current.Level==HistoryLevel.Basic &&
            (states[next].Terminal || next=="core.sold" || next=="core.lost");
        Append(materialId,eventId,time,operationId,current.State,next,current.Quantity,detail,keep);
        return true;
    }

    /// <summary>按已确认的物理绑定数量修正材料批次；保留遗传记录、家系与生命周期状态并记录修复历史。</summary>
    public bool ReconcileQuantity(string materialId,int quantity,GeneticTime time,string eventId,
        string operationId,string? detail=null)
    {
        if(!materials.TryGetValue(materialId,out var current)||current.State is not ("core.active" or "core.stored")||
            quantity<=0||quantity==current.Quantity||current.BiologicalStatus!=BiologicalStatus.Unknown||
            !ValidTime(time)||!ValidEvent(eventId)||string.IsNullOrWhiteSpace(operationId)||
            time.ClockId!=current.UpdatedAt.ClockId||time.Tick<current.UpdatedAt.Tick)return false;
        materials[materialId]=current with {Quantity=quantity,UpdatedAt=time};
        Append(materialId,eventId,time,operationId,current.State,current.State,quantity,detail,current.Level!=HistoryLevel.Off);
        return true;
    }

    /// <summary>登记宿主确认的单个生物死亡，保留材料身份、数量及持有状态。</summary>
    public bool RecordDeath(string materialId,GeneticTime time,string eventId,string reason)
    {
        if(!materials.TryGetValue(materialId,out var current)||current.State!="core.active"||
            current.Quantity!=1||current.Record.Material.Kind!=GeneticMaterialKind.Individual||
            current.BiologicalStatus==BiologicalStatus.Dead||!ValidTime(time)||!ValidEvent(eventId)||
            string.IsNullOrWhiteSpace(reason)||time.ClockId!=current.UpdatedAt.ClockId||
            time.Tick<current.UpdatedAt.Tick)return false;
        materials[materialId]=current with {BiologicalStatus=BiologicalStatus.Dead,UpdatedAt=time};
        Append(materialId,eventId,time,"core.biological.death",current.State,current.State,current.Quantity,reason,current.Level!=HistoryLevel.Off);
        return true;
    }

    private void Append(string materialId,string eventId,GeneticTime time,string operation,string? previous,
        string state,int quantity,string? detail,bool keep)
    {
        eventIds.Add(eventId);
        long order=++sequence;
        if(keep) history.Add(new(order,eventId,materialId,time,operation,previous,state,quantity,detail));
    }
    public TrackedMaterial? Find(string materialId)=>materials.GetValueOrDefault(materialId);
    public IReadOnlyList<MaterialHistoryEntry> History(string materialId)=>
        Array.AsReadOnly(history.Where(e=>e.MaterialId==materialId).ToArray());
}
