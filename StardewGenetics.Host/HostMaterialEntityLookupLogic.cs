using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>游戏实体只读遗传材料解析的纯逻辑；不依赖游戏类型，不修改实体或核心状态。</summary>
internal static class HostMaterialEntityLookupLogic
{
    internal const string AdapterId="stardew";

    private static readonly string[] ItemRoles =
    {
        HostBreeding.SeedlingRole,MaterialRoles.Seed,MaterialRoles.Harvest,MaterialRoles.Vegetative,
        MaterialRoles.Spore,MaterialRoles.Gamete,MaterialRoles.Item
    };

    /// <summary>
    /// 只读解析物理物品对应物种：按显式映射角色依次查询（实验植株优先识别为 seedling，其次种子/收获物/物品），
    /// 仅用于库存扫描与物种映射校验，不根据名称、显示名或物品类型推断。
    /// </summary>
    internal static string? ResolvePhysicalItemSpecies(SpeciesBindings? bindings,string? qualifiedItemId)
    {
        if(bindings==null||string.IsNullOrWhiteSpace(qualifiedItemId))return null;
        string? resolved=null;
        foreach(var role in ItemRoles)
        {
            var mapping=bindings.Find(AdapterId,qualifiedItemId,role);
            if(mapping==null||mapping.CarrierDefinitionId!=null||string.IsNullOrWhiteSpace(mapping.SpeciesId))
                continue;
            if(resolved==null)resolved=mapping.SpeciesId;
            else if(!string.Equals(resolved,mapping.SpeciesId,StringComparison.Ordinal))return null;
        }
        return resolved;
    }

    internal static HostMaterialEntityLookup ResolveItem(string? rawBinding,string itemId,int quantity,string saveId,
        SpeciesBindings? bindings,Func<string,TrackedMaterial?>? find)
    {
        if(find==null||bindings==null||string.IsNullOrWhiteSpace(itemId)||string.IsNullOrWhiteSpace(saveId))
            return new(HostMaterialLookupStatus.Unavailable,EntityKind:HostMaterialEntityKind.Item);
        if(rawBinding==null)
            return new(HostMaterialLookupStatus.Unbound,ObjectId:itemId,EntityKind:HostMaterialEntityKind.Item);
        if(!MaterialBindingCodec.TryDecode(rawBinding,out var binding)||binding==null)
            return new(HostMaterialLookupStatus.InvalidBinding,ObjectId:itemId,EntityKind:HostMaterialEntityKind.Item);
        if(!string.Equals(binding.SaveId,saveId,StringComparison.Ordinal))
            return new(HostMaterialLookupStatus.ForeignSave,ObjectId:itemId,EntityKind:HostMaterialEntityKind.Item);
        TrackedMaterial? material;
        try{material=find(binding.MaterialId);}
        catch{return new(HostMaterialLookupStatus.Unavailable,ObjectId:itemId,EntityKind:HostMaterialEntityKind.Item);}
        if(material==null||!string.Equals(material.Record.MaterialId,binding.MaterialId,StringComparison.Ordinal))
            return new(HostMaterialLookupStatus.MissingMaterial,ObjectId:itemId,EntityKind:HostMaterialEntityKind.Item);
        if(material.State is not ("core.active" or "core.stored"))
            return new(HostMaterialLookupStatus.InactiveMaterial,ObjectId:itemId,EntityKind:HostMaterialEntityKind.Item);
        if(quantity<=0||material.Quantity!=quantity)
            return new(HostMaterialLookupStatus.QuantityMismatch,ObjectId:itemId,EntityKind:HostMaterialEntityKind.Item);
        var speciesId=material.Record.Material.Identity.SpeciesId;
        if(string.IsNullOrWhiteSpace(speciesId)||material.Record.MaterialId==null)
            return new(HostMaterialLookupStatus.InvalidBinding,ObjectId:itemId,EntityKind:HostMaterialEntityKind.Item);
        var role=ResolveItemRole(bindings,itemId,speciesId,material.Record.Material.Kind);
        if(role==null)
            return new(HostMaterialLookupStatus.MappingMismatch,ObjectId:itemId,EntityKind:HostMaterialEntityKind.Item);
        return new(HostMaterialLookupStatus.Available,material.Record.MaterialId,speciesId,itemId,role,
            HostMaterialEntityKind.Item,material);
    }

    internal static HostMaterialEntityLookup ResolvePlant(string? rawBinding,string seedId,string saveId,
        SpeciesBindings? bindings,Func<string,TrackedMaterial?>? find)
    {
        if(find==null||bindings==null||string.IsNullOrWhiteSpace(seedId)||string.IsNullOrWhiteSpace(saveId))
            return new(HostMaterialLookupStatus.Unavailable,ObjectId:seedId,Role:MaterialRoles.Plant,
                EntityKind:HostMaterialEntityKind.Plant);
        if(rawBinding==null)
            return new(HostMaterialLookupStatus.Unbound,ObjectId:seedId,Role:MaterialRoles.Plant,
                EntityKind:HostMaterialEntityKind.Plant);
        PlantBindingResult binding;
        try{binding=PlantBinding.Resolve(rawBinding,saveId,AdapterId,seedId,bindings,find);}
        catch{return new(HostMaterialLookupStatus.Unavailable,ObjectId:seedId,Role:MaterialRoles.Plant,
            EntityKind:HostMaterialEntityKind.Plant);}
        if(binding.Status==PlantBindingStatus.Resolved&&binding.Binding?.Material!=null)
        {
            var material=binding.Binding.Material;
            return new(HostMaterialLookupStatus.Available,material.Record.MaterialId,
                material.Record.Material.Identity.SpeciesId,seedId,MaterialRoles.Plant,
                HostMaterialEntityKind.Plant,material);
        }
        var inner=binding.Binding?.Status;
        var status=binding.Status switch
        {
            PlantBindingStatus.Unbound=>HostMaterialLookupStatus.Unbound,
            PlantBindingStatus.UnmappedSpecies=>HostMaterialLookupStatus.MappingMismatch,
            PlantBindingStatus.Inactive=>HostMaterialLookupStatus.InactiveMaterial,
            PlantBindingStatus.MissingEntity=>HostMaterialLookupStatus.Unavailable,
            _=>inner switch
            {
                MaterialBindingStatus.Unbound=>HostMaterialLookupStatus.Unbound,
                MaterialBindingStatus.Invalid=>HostMaterialLookupStatus.InvalidBinding,
                MaterialBindingStatus.ForeignSave=>HostMaterialLookupStatus.ForeignSave,
                MaterialBindingStatus.Missing=>HostMaterialLookupStatus.MissingMaterial,
                MaterialBindingStatus.Inactive=>HostMaterialLookupStatus.InactiveMaterial,
                MaterialBindingStatus.QuantityMismatch=>HostMaterialLookupStatus.QuantityMismatch,
                MaterialBindingStatus.SpeciesMismatch=>HostMaterialLookupStatus.MappingMismatch,
                MaterialBindingStatus.KindMismatch=>HostMaterialLookupStatus.MappingMismatch,
                _=>HostMaterialLookupStatus.InvalidBinding
            }
        };
        var materialId=binding.Binding?.Material?.Record.MaterialId;
        var speciesId=binding.Binding?.Material?.Record.Material.Identity.SpeciesId;
        return new HostMaterialEntityLookup(status,materialId,speciesId,seedId,MaterialRoles.Plant,
            HostMaterialEntityKind.Plant);
    }

    internal static string? ResolveItemRole(SpeciesBindings bindings,string itemId,string speciesId,
        GeneticMaterialKind kind)
    {
        foreach(var role in ItemRoles)
        {
            var mapping=bindings.Find(AdapterId,itemId,role);
            if(mapping==null||mapping.CarrierDefinitionId!=null||
                !string.Equals(mapping.SpeciesId,speciesId,StringComparison.Ordinal))
                continue;
            var expected=MaterialRoles.ExpectedKind(role);
            if(expected.HasValue&&expected.Value!=kind)continue;
            return role;
        }
        return null;
    }
}
