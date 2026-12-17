using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Core.Engineering;

public sealed record OperationRequest(string OperationId,IReadOnlyList<GeneticRecord> Inputs, IReadOnlyDictionary<string,string>? Parameters=null)
{
    internal Random? CalculationRandom {get;init;}
}
public sealed record OperationResult(bool Success,IReadOnlyList<GeneticRecord> Products,string? Error=null);
public sealed record OperationSignature(string Id,int InputCount,GeneticMaterialKind InputKind);
public sealed record OperationDefinition(string Id,int InputCount,GeneticMaterialKind InputKind,
    Func<OperationRequest,OperationResult> Execute);

/// <summary>遗传运算注册边界；物品消耗、授权和事务提交由调用方负责。</summary>
public sealed class OperationRegistry
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    private readonly MaterialValidation validation;
    private readonly Dictionary<string,OperationDefinition> operations=new(StringComparer.Ordinal);
    public OperationRegistry(DefinitionRegistry definitions) => validation=new(definitions);

    public bool Register(OperationDefinition operation) =>
        !IsFrozen && operation!=null && !string.IsNullOrWhiteSpace(operation.Id) && operation.InputCount>0 &&
        Enum.IsDefined(typeof(GeneticMaterialKind),operation.InputKind) && operation.Execute!=null &&
        operations.TryAdd(operation.Id,operation);

    /// <summary>查询已注册操作的稳定 ID，不暴露内部处理器。</summary>
    public IReadOnlyList<OperationSignature> ExportSignatures()=>Array.AsReadOnly(operations.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).Select(x=>new OperationSignature(x.Id,x.InputCount,x.InputKind)).ToArray());
    public IReadOnlyList<string> RegisteredIds()=>Array.AsReadOnly(operations.Keys.OrderBy(x=>x,StringComparer.Ordinal).ToArray());

    public OperationResult Execute(OperationRequest request)=>Execute(request,null);
    internal OperationResult Execute(OperationRequest request,Random? random)
    {
        OperationResult Reject(string reason)=>new(false,Array.Empty<GeneticRecord>(),reason);
        if(request==null || string.IsNullOrWhiteSpace(request.OperationId) ||
            !operations.TryGetValue(request.OperationId,out var operation))
            return Reject("core.operation.unknown");
        if(request.Inputs==null || request.Inputs.Count!=operation.InputCount ||
            request.Inputs.Any(r=>validation.Validate(r).Count!=0 || r.Material.Kind!=operation.InputKind))
            return Reject("core.operation.invalid_input");
        // 深复制输入集合，避免处理器直接改变调用者的遗传记录。
        var safe=request with { CalculationRandom=random, Inputs=Array.AsReadOnly(request.Inputs.Select(Snapshot).ToArray()), Parameters=request.Parameters==null?null:new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(request.Parameters.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal)) };
        var result=operation.Execute(safe);
        if(result==null || !result.Success) return Reject(result?.Error??"core.operation.failed");
        if(result.Products==null || result.Products.Count==0 || result.Products.Any(r=>validation.Validate(r).Count!=0))
            return Reject("core.operation.invalid_output");
        return new(true,Array.AsReadOnly(result.Products.Select(Snapshot).ToArray()));
    }

    internal static GeneticRecord Snapshot(GeneticRecord r)=>r with {
        Material=r.Material with {
            CopyIndices=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<int>>(
                r.Material.CopyIndices.OrderBy(p=>p.Key,StringComparer.Ordinal).ToDictionary(p=>p.Key,
                    p=>(IReadOnlyList<int>)Array.AsReadOnly(p.Value.ToArray()),StringComparer.Ordinal)),
            Chromosomes=new System.Collections.ObjectModel.ReadOnlyDictionary<int,int>(
                r.Material.Chromosomes.OrderBy(p=>p.Key).ToDictionary(p=>p.Key,p=>p.Value)),
            Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(
                r.Material.Genes.OrderBy(p=>p.Key,StringComparer.Ordinal).ToDictionary(p=>p.Key,
                    p=>(IReadOnlyList<string>)Array.AsReadOnly(p.Value.ToArray()),StringComparer.Ordinal))
        },
        Annotations=r.Annotations with {
            Permissions=Array.AsReadOnly(r.Annotations.Permissions.ToArray()),
            Abnormalities=Array.AsReadOnly(r.Annotations.Abnormalities.ToArray()),
            Modifications=Array.AsReadOnly(r.Annotations.Modifications.ToArray()),
            Origin=r.Annotations.Origin is {} o?o with { ParentRecordIds=Array.AsReadOnly(o.ParentRecordIds.ToArray()) }:null
        }
    };
}

public static class BasicOperations
{
    public const string Copy="core.engineering.copy";
    public const string Unrestrict="core.engineering.unrestrict";
    public const string Restrict="core.engineering.restrict";

    public static void Register(OperationRegistry registry,GametePermissions permissions)
    {
        registry.Register(new(Copy,1,GeneticMaterialKind.Gamete,r=>{
            var source=r.Inputs[0];
            var product=source with { MaterialId=null, Annotations=source.Annotations with {
                Modifications=Array.AsReadOnly(source.Annotations.Modifications.Append(new GeneticModification(Copy,source.MaterialId)).ToArray())
            }};
            return new(true,new[]{product});
        }));
        foreach(var id in new[]{Unrestrict,Restrict})
            registry.Register(new(id,1,GeneticMaterialKind.Gamete,r=>new(true,new[]{
                permissions.Set(r.Inputs[0],GametePermissions.IgnoreSpeciesRestriction,id==Unrestrict,id)
            })));
    }
}
