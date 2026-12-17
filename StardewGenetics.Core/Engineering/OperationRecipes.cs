using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Engineering;

public sealed record ResourceRequirement(string ResourceId,int Quantity,bool Consume=true);
public sealed record GeneticInputRequirement(GeneticMaterialKind Kind,bool Consume);
public sealed record OperationRecipe(string Id,string OperationId,
    IReadOnlyList<GeneticInputRequirement> Inputs,IReadOnlyList<ResourceRequirement> Resources,
    int OutputCount, IReadOnlyDictionary<string,string>? Parameters=null);
public sealed record RecipeOutcome(bool Success,OperationResult? Operation=null,
    IReadOnlyList<int>? ConsumedInputs=null,IReadOnlyList<ResourceRequirement>? ConsumedResources=null,
    string? Error=null);

/// <summary>验证资源并生成提交计划，不直接修改库存或容器。</summary>
public sealed class OperationRecipes
{
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public IReadOnlyList<OperationRecipe> Export()=>Array.AsReadOnly(recipes.Values.OrderBy(x=>x.Id,StringComparer.Ordinal).ToArray());
    private readonly OperationRegistry operations;
    private readonly Dictionary<string,OperationRecipe> recipes=new(StringComparer.Ordinal);
    public OperationRecipes(OperationRegistry operations)=>this.operations=operations;

    public bool Register(OperationRecipe recipe)
    {
        if(IsFrozen)return false;
        if(recipe==null || string.IsNullOrWhiteSpace(recipe.Id) || string.IsNullOrWhiteSpace(recipe.OperationId) ||
            recipe.Inputs==null || recipe.Inputs.Count==0 || recipe.Resources==null || recipe.OutputCount<1 ||
            recipe.Inputs.Any(i=>i==null || !Enum.IsDefined(typeof(GeneticMaterialKind),i.Kind)) ||
            recipe.Resources.Any(r=>r==null || string.IsNullOrWhiteSpace(r.ResourceId) || r.Quantity<=0) ||
            recipe.Resources.Select(r=>r.ResourceId).Distinct(StringComparer.Ordinal).Count()!=recipe.Resources.Count ||
            recipe.Parameters!=null && recipe.Parameters.Any(p=>string.IsNullOrWhiteSpace(p.Key) || p.Value==null))
            return false;
        var signature=operations.ExportSignatures().FirstOrDefault(s=>s.Id==recipe.OperationId);
        if(signature==null || signature.InputCount!=recipe.Inputs.Count ||
            recipe.Inputs.Any(i=>i.Kind!=signature.InputKind)) return false;
        return recipes.TryAdd(recipe.Id,recipe with {
            Inputs=Array.AsReadOnly(recipe.Inputs.ToArray()),
            Resources=Array.AsReadOnly(recipe.Resources.ToArray()),
            Parameters=recipe.Parameters==null?null:new System.Collections.ObjectModel.ReadOnlyDictionary<string,string>(recipe.Parameters.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal))
        });
    }

    public RecipeOutcome Prepare(string recipeId,IReadOnlyList<GeneticRecord> inputs,
        IReadOnlyDictionary<string,int> available)
    {
        RecipeOutcome Reject(string reason)=>new(false,Error:reason);
        if(!recipes.TryGetValue(recipeId,out var recipe)) return Reject("core.recipe.unknown");
        if(inputs==null || inputs.Count!=recipe.Inputs.Count ||
            inputs.Where((r,i)=>r==null || r.Material==null || r.Material.Kind!=recipe.Inputs[i].Kind).Any())
            return Reject("core.recipe.invalid_inputs");
        if(available==null || recipe.Resources.Any(r=>!available.TryGetValue(r.ResourceId,out int count) || count<r.Quantity))
            return Reject("core.recipe.insufficient_resources");
        var result=operations.Execute(new(recipe.OperationId,inputs,recipe.Parameters));
        if(!result.Success) return Reject(result.Error??"core.recipe.operation_failed");
        if(result.Products.Count!=recipe.OutputCount) return Reject("core.recipe.output_count");
        if(result.Products.Any(p=>p==null)) return Reject("core.recipe.invalid_output");
        return new(true,result,
            Array.AsReadOnly(Enumerable.Range(0,inputs.Count).Where(i=>recipe.Inputs[i].Consume).ToArray()),
            Array.AsReadOnly(recipe.Resources.Where(r=>r.Consume).ToArray()));
    }
}
