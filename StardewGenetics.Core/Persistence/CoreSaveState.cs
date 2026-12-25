using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Core.Persistence;

public sealed record CoreSaveSnapshot(int Version,string SaveId,long Revision,
    LineageSnapshot Lineage,LifecycleSnapshot Lifecycle)
{
    public IReadOnlyList<CalculationEntry<OperationResult>>? OperationJournal {get;init;}
    public IReadOnlyList<CalculationEntry<ReproductionOutcome>>? ReproductionJournal {get;init;}
    public PollinationSnapshot? Pollination {get;init;}
    public IReadOnlyList<FulfillmentReceipt> Fulfillments {get;init;}=Array.Empty<FulfillmentReceipt>();
    public ExtensionDataSnapshot Extensions {get;init;}=new(1,Array.Empty<ExtensionData>());
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public EngineeringSnapshot? Engineering {get;init;}
}

/// <summary>统一恢复边界：候选服务全部通过验证后才返回，宿主负责替换及原子写入。</summary>
public sealed class CoreSaveState
{
    private readonly Func<PollinationService>? pollinationFactory;
    private readonly Func<JournaledOperations>? operationsFactory;
    private readonly Func<JournaledReproduction>? reproductionFactory;
    private PollinationService? pollination;
    private JournaledOperations? operations;
    private JournaledReproduction? reproduction;
    public string SaveId {get;}
    public LineageService Lineage {get;}
    public LifecycleService Lifecycle {get;}
    // 恢复/导出的只读验证通常只使用 Lifecycle；可选服务按首次访问再构造，避免为每次验证
    // 重建授粉/计算日志管线。属性仍保持原先的可空返回值与首次访问后的实例语义。
    public JournaledOperations? Operations=>operations??=operationsFactory?.Invoke();
    public JournaledReproduction? Reproduction=>reproduction??=reproductionFactory?.Invoke();
    public PollinationService? Pollination=>pollination??=pollinationFactory?.Invoke();
    public ExtensionDataStore Extensions {get;}=new();
    public CalculationFulfillment Fulfillments {get;}=new();
    public EngineeringTraceStore EngineeringTraces {get;}=new();
    private CoreSaveState(string saveId,LineageService lineage,LifecycleService lifecycle,
        Func<PollinationService>? pollinationFactory,Func<JournaledOperations>? operationsFactory,
        Func<JournaledReproduction>? reproductionFactory)
    {
        SaveId=saveId;Lineage=lineage;Lifecycle=lifecycle;
        this.pollinationFactory=pollinationFactory;
        this.operationsFactory=operationsFactory;
        this.reproductionFactory=reproductionFactory;
    }

    public static CoreSaveState Create(DefinitionRegistry definitions,string saveId,
        Action<LifecycleService>? configureLifecycle=null,Func<PollinationService>? createPollination=null,
        Func<JournaledOperations>? createOperations=null,Func<JournaledReproduction>? createReproduction=null)=>
        Create(definitions,saveId,configureLifecycle,createPollination,createOperations,createReproduction,null);

    public static CoreSaveState Create(DefinitionRegistry definitions,string saveId,
        Action<LifecycleService>? configureLifecycle,Func<PollinationService>? createPollination,
        Func<JournaledOperations>? createOperations,Func<JournaledReproduction>? createReproduction,
        InheritanceDefinitionRegistry? inheritance)
    {
        if(string.IsNullOrWhiteSpace(saveId)) throw new ArgumentException("Invalid save ID.");
        var lifecycle=new LifecycleService(definitions,inheritance);
        configureLifecycle?.Invoke(lifecycle);
        return new(saveId,new LineageService(definitions),lifecycle,
            createPollination,createOperations,createReproduction);
    }

    public CoreSaveSnapshot Export(long revision)
    {
        if(revision<0) throw new ArgumentOutOfRangeException(nameof(revision));
        var snapshot=new CoreSaveSnapshot(1,SaveId,revision,Lineage.Export(),Lifecycle.Export()) {Extensions=Extensions.Export(),Pollination=Pollination?.Export(),OperationJournal=Operations?.Export(),ReproductionJournal=Reproduction?.Export(),Fulfillments=Fulfillments.Export(),Engineering=EngineeringTraces.Count==0?null:EngineeringTraces.ExportSnapshot()};
        if(!ReferencesValid(snapshot,Lineage)) throw new InvalidOperationException("Unresolved lineage references.");
        return snapshot;
    }

    public static bool TryRestore(DefinitionRegistry definitions,string expectedSaveId,CoreSaveSnapshot snapshot,
        [NotNullWhen(true)] out CoreSaveState? state,Action<LifecycleService>? configureLifecycle=null,
        Func<PollinationService>? createPollination=null,Func<JournaledOperations>? createOperations=null,
        Func<JournaledReproduction>? createReproduction=null)=>
        TryRestore(definitions,expectedSaveId,snapshot,out state,configureLifecycle,createPollination,
            createOperations,createReproduction,null);

    public static bool TryRestore(DefinitionRegistry definitions,string expectedSaveId,CoreSaveSnapshot snapshot,
        [NotNullWhen(true)] out CoreSaveState? state,Action<LifecycleService>? configureLifecycle,
        Func<PollinationService>? createPollination,Func<JournaledOperations>? createOperations,
        Func<JournaledReproduction>? createReproduction,InheritanceDefinitionRegistry? inheritance)
    {
        state=null;
        bool perf=PerformanceDiagnostics.Enabled;
        long started=perf?PerformanceDiagnostics.Start():0;
        try{return TryRestoreCore(definitions,expectedSaveId,snapshot,out state,configureLifecycle,
            createPollination,createOperations,createReproduction,inheritance);}
        finally
        {
            if(perf)
            {
                PerformanceDiagnostics.Increment("core.restore");
                PerformanceDiagnostics.Stop("core.restore.ms",started);
            }
        }
    }

    private static bool TryRestoreCore(DefinitionRegistry definitions,string expectedSaveId,CoreSaveSnapshot snapshot,
        [NotNullWhen(true)] out CoreSaveState? state,Action<LifecycleService>? configureLifecycle,
        Func<PollinationService>? createPollination,Func<JournaledOperations>? createOperations,
        Func<JournaledReproduction>? createReproduction,InheritanceDefinitionRegistry? inheritance)
    {
        state=null;
        if(snapshot==null || snapshot.Version!=1 || snapshot.Revision<0 ||
            string.IsNullOrWhiteSpace(expectedSaveId) || snapshot.SaveId!=expectedSaveId) return false;
        var candidate=Create(definitions,expectedSaveId,configureLifecycle,createPollination,createOperations,createReproduction,inheritance);
        if(!candidate.Lineage.Restore(snapshot.Lineage) || !candidate.Lifecycle.Restore(snapshot.Lifecycle) ||
            !candidate.EngineeringTraces.Restore(snapshot.Engineering) ||
            !candidate.Extensions.Restore(snapshot.Extensions) || !ReferencesValid(snapshot,candidate.Lineage)) return false;
        if(snapshot.Pollination!=null && (candidate.Pollination==null ||
            !candidate.Pollination.Restore(snapshot.Pollination))) return false;
        if(!JournalSaveValidation.Valid(snapshot,definitions)) return false;
        if(snapshot.OperationJournal!=null && (candidate.Operations==null || !candidate.Operations.Restore(snapshot.OperationJournal))) return false;
        if(snapshot.ReproductionJournal!=null && (candidate.Reproduction==null || !candidate.Reproduction.Restore(snapshot.ReproductionJournal))) return false;
        if(!candidate.Fulfillments.Restore(snapshot))return false;
        state=candidate;
        return true;
    }

    private static bool ReferencesValid(CoreSaveSnapshot snapshot,LineageService lineage)
    {
        bool Valid(GeneticRecord record)
        {
            var reference=record.Lineage;
            if(reference==null) return true;
            if(reference.NodeId==null) return reference.Status!=LineageStatus.Known && reference.Generation==null;
            return lineage.TryGet(reference.NodeId,out var node) && node!=null &&
                node.FamilyId==reference.FamilyId && node.SpeciesId==record.Material.Identity.SpeciesId &&
                node.Generation==reference.Generation && node.Status==reference.Status;
        }
        var materialIds=snapshot.Lifecycle.Materials.Where(m=>m?.Record?.MaterialId!=null)
            .Select(m=>m.Record.MaterialId!).ToHashSet(StringComparer.Ordinal);
        var carrierIds=(snapshot.Lifecycle.Carriers??Array.Empty<TrackedCarrier>())
            .Where(c=>c?.Carrier?.MaterialId!=null).Select(c=>c.Carrier.MaterialId!).ToHashSet(StringComparer.Ordinal);
        bool TraceReferencesValid(EngineeringTrace trace)
        {
            if(trace.SourceMaterialId==null || !materialIds.Contains(trace.SourceMaterialId)) return false;
            if(trace.Kind==EngineeringTraceKind.Extraction)
            {
                if(trace.ResultMaterialId==null || !carrierIds.Contains(trace.ResultMaterialId)) return false;
            }
            else if(trace.ResultMaterialId==null || !materialIds.Contains(trace.ResultMaterialId)) return false;
            if(trace.ConsumedCarriers.Any(c=>!carrierIds.Contains(c.CarrierMaterialId))) return false;
            if(trace.Changes.Any(c=>!carrierIds.Contains(c.CarrierMaterialId))) return false;
            if(trace.LineageNodeId!=null && !lineage.TryGet(trace.LineageNodeId,out _)) return false;
            return true;
        }
        return snapshot.Lifecycle.Materials.All(m=>Valid(m.Record)) &&
            snapshot.Lifecycle.GeneticChanges.All(e=>Valid(e.Before)&&Valid(e.After)) &&
            (snapshot.Lifecycle.Carriers??Array.Empty<TrackedCarrier>()).All(c=>c?.Carrier!=null &&
                c.Carrier.Payload!=null && materialIds.Contains(c.Carrier.Payload.SourceMaterialId)) &&
            (snapshot.Engineering==null || snapshot.Engineering.Traces.All(TraceReferencesValid)) &&
            JournalSaveValidation.Records(snapshot).All(Valid) &&
            (snapshot.Pollination==null || snapshot.Pollination.Pending!=null &&
                snapshot.Pollination.Pending.All(t=>t!=null && t.Pollen!=null && Valid(t.Pollen)));
    }
}

public static class CoreSaveCodec
{
    private static readonly ConditionalWeakTable<CoreSaveSnapshot,string> encodedCache=new();

    /// <summary>同一不可变快照对象的热路径编码复用；不同对象仍重新按当前字段编码。</summary>
    internal static string EncodeCached(CoreSaveSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        return encodedCache.GetValue(snapshot,_=>Encode(snapshot));
    }

    public static string Encode(CoreSaveSnapshot snapshot)
    {
        if(!PerformanceDiagnostics.Enabled)return JsonSerializer.Serialize(snapshot);
        long started=PerformanceDiagnostics.Start();
        try{return JsonSerializer.Serialize(snapshot);}
        finally
        {
            PerformanceDiagnostics.Increment("core.encode");
            PerformanceDiagnostics.Stop("core.encode.ms",started);
        }
    }
    /// <summary>不经过 JSON 往返的浅层结构校验，供检查点验证复用既有解码语义。</summary>
    internal static bool Valid(CoreSaveSnapshot? value)=>
        value!=null && value.Version==1 && !string.IsNullOrWhiteSpace(value.SaveId) &&
        value.Revision>=0 && value.Lineage!=null && value.Lifecycle!=null;
    public static bool TryDecode(string json,out CoreSaveSnapshot? snapshot)
    {
        snapshot=null;
        bool perf=PerformanceDiagnostics.Enabled;
        long started=perf?PerformanceDiagnostics.Start():0;
        try
        {
            return TryDecodeCore(json,out snapshot);
        }
        finally
        {
            if(perf)
            {
                PerformanceDiagnostics.Increment("core.decode");
                PerformanceDiagnostics.Stop("core.decode.ms",started);
            }
        }
    }

    private static bool TryDecodeCore(string json,out CoreSaveSnapshot? snapshot)
    {
        snapshot=null;
        if(string.IsNullOrWhiteSpace(json)) return false;
        try
        {
            var value=JsonSerializer.Deserialize<CoreSaveSnapshot>(json);
            if(!Valid(value)) return false;
            snapshot=value;
            return true;
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
    }
}
