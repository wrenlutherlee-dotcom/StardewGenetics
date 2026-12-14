using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;

namespace StardewGenetics.Core.Integration;

public enum PlantBindingStatus { Resolved, Unbound, UnmappedSpecies, InvalidBinding, Inactive, MissingEntity }
public sealed record PlantBindingResult(PlantBindingStatus Status,MaterialBindingResult? Binding=null);

/// <summary>植株必须具有明确物种映射及活跃的单个个体绑定。</summary>
public static class PlantBinding
{
    public static PlantBindingResult Resolve(string? raw,string saveId,string adapterId,string objectId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(raw==null)return new(PlantBindingStatus.Unbound);
        var mapping=bindings.Find(adapterId,objectId,MaterialRoles.Plant);
        if(mapping==null||mapping.CarrierDefinitionId!=null)return new(PlantBindingStatus.UnmappedSpecies);
        var result=MaterialBindingCodec.Resolve(raw,saveId,1,find,mapping.SpeciesId,GeneticMaterialKind.Individual);
        if(result.Status!=MaterialBindingStatus.Resolved)return new(PlantBindingStatus.InvalidBinding,result);
        return result.Material!.State=="core.active"?new(PlantBindingStatus.Resolved,result):
            new(PlantBindingStatus.Inactive,result);
    }
}
