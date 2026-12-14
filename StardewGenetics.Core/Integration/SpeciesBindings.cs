using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.Integration;

public sealed record SpeciesBinding(string AdapterId,string ObjectId,string Role,string SpeciesId)
{
    public string? CarrierDefinitionId {get;init;}
}

/// <summary>游戏身份映射，不创建物品或改变游戏数据。由宿主验证实际对象是否存在。</summary>
public sealed class SpeciesBindings
{
    private readonly DefinitionRegistry definitions;
    private readonly Dictionary<(string,string,string),SpeciesBinding> bindings=new();
    private readonly CarrierService? carriers;
    public bool IsFrozen {get;private set;}
    public SpeciesBindings(DefinitionRegistry definitions,CarrierService? carriers=null)
    {this.definitions=definitions;this.carriers=carriers;}
    public bool Register(SpeciesBinding binding)=>
        !IsFrozen && binding!=null && !string.IsNullOrWhiteSpace(binding.AdapterId) &&
        !string.IsNullOrWhiteSpace(binding.ObjectId) && !string.IsNullOrWhiteSpace(binding.Role) &&
        (binding.CarrierDefinitionId==null
            ? !string.IsNullOrWhiteSpace(binding.SpeciesId) && definitions.TryGetSpecies(binding.SpeciesId,out _)
            : binding.SpeciesId=="" && carriers?.IsValid(new GeneticCarrier("mapping-validation",binding.CarrierDefinitionId))==true) &&
        bindings.TryAdd((binding.AdapterId,binding.ObjectId,binding.Role),binding);
    public SpeciesBinding? Find(string adapterId,string objectId,string role)=>
        bindings.GetValueOrDefault((adapterId,objectId,role));
    public IReadOnlyList<SpeciesBinding> Export()=>Array.AsReadOnly(bindings.Values
        .OrderBy(b=>b.AdapterId,StringComparer.Ordinal).ThenBy(b=>b.ObjectId,StringComparer.Ordinal)
        .ThenBy(b=>b.Role,StringComparer.Ordinal).ToArray());
    public void Freeze()=>IsFrozen=true;
}
