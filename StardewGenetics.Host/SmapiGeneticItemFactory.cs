using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>构造尚未进入库存的遗传产物；不提交核心或库存事务。</summary>
internal static class SmapiGeneticItemFactory
{
    /// <summary>只复制受支持的原版物品；独立拆分产物保留品质、花色及非遗传 ModData。</summary>
    internal static bool SupportsBatchItem(Item item)
        =>item.GetType()==typeof(StardewValley.Object)||item.GetType()==typeof(ColoredObject);

    internal static Item? CreateSplit(Item source,string saveId,GeneticInventorySlot output,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(!Context.IsMainPlayer||!SupportsBatchItem(source)||output.Quantity<=0||
            output.Quantity>=source.Stack||!source.modData.ContainsKey(SmapiMaterialBinding.Key))return null;
        int originalQuantity=source.Stack;
        string original=SmapiItemFingerprint.Compute(source);
        string stable=SmapiItemFingerprint.Compute(source,true);
        string? species=HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,source.QualifiedItemId);
        var material=find(output.MaterialId);
        if(string.IsNullOrWhiteSpace(species)||material==null||
            material.Record.MaterialId!=output.MaterialId||material.State!="core.active"||
            material.Quantity!=output.Quantity||
            material.Record.Material.Kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete)||
            material.Record.Material.Identity.SpeciesId!=species||
            HostMaterialEntityLookupLogic.ResolveItemRole(bindings,source.QualifiedItemId,species,
                material.Record.Material.Kind)==null)return null;
        var kind=material.Record.Material.Kind;
        if(!source.modData.TryGetValue(SmapiMaterialBinding.Key,out var sourceRaw)||
            !MaterialBindingCodec.TryDecode(sourceRaw,out var sourceBinding)||sourceBinding==null)
            return null;
        var sourceMaterial=find(sourceBinding.MaterialId);
        if(sourceMaterial==null||sourceMaterial.State!="core.active"||
            sourceMaterial.Quantity!=source.Stack||
            sourceMaterial.Record.Material.Kind!=kind)return null;
        var item=source.getOne();
        if(item==null||ReferenceEquals(item,source)||item.GetType()!=source.GetType()||
            ReferenceEquals(item.modData,source.modData)||
            source.Stack!=originalQuantity||SmapiItemFingerprint.Compute(source)!=original||
            SmapiItemFingerprint.Compute(item,true)!=stable||output.Quantity>item.maximumStackSize())
            return null;
        item.Stack=output.Quantity;
        item.modData.Remove(SmapiMaterialBinding.Key);
        if(item.Stack!=output.Quantity||SmapiItemFingerprint.Compute(item,true)!=stable||
            !SmapiMaterialBinding.TryBind(item,saveId,output.MaterialId,output.Quantity,
                SmapiItemFingerprint.Compute(item),null,find,species,kind))
            return null;
        return source.Stack==originalQuantity&&SmapiItemFingerprint.Compute(source)==original&&
            SmapiItemFingerprint.Compute(item,true)==stable?item:null;
    }

    /// <summary>从权威种质库模板创建独立物品实例，保留品质、花色与非遗传 ModData 并绑定材料身份。</summary>
    internal static Item? CreateFromTemplate(HostGeneBankTemplate template,string saveId,
        GeneticInventorySlot output,SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        GeneticMaterialKind kind=GeneticMaterialKind.Individual)
    {
        if(!Context.IsMainPlayer||template==null||!template.Valid()||output==null||output.Quantity<=0||
            string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(output.MaterialId)||
            bindings==null||find==null)return null;
        string? species=HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,template.QualifiedItemId);
        var material=find(output.MaterialId);
        if(string.IsNullOrWhiteSpace(species)||material==null||
            material.State!="core.active"||material.Quantity!=output.Quantity||
            material.Record.MaterialId!=output.MaterialId||
            material.Record.Material.Kind!=kind||
            material.Record.Material.Identity.SpeciesId!=species||
            HostMaterialEntityLookupLogic.ResolveItemRole(bindings,template.QualifiedItemId,species,kind)==null)
            return null;
        Item? item=null;
        try{item=ItemRegistry.Create(template.QualifiedItemId,output.Quantity,template.Quality);}
        catch(Exception){return null;}
        if(item==null||item.QualifiedItemId!=template.QualifiedItemId||item.Stack!=output.Quantity||
            item.Stack>item.maximumStackSize())return null;
        if(item is StardewValley.Object obj&&obj.Quality!=template.Quality)return null;
        if(template.Color!=null)
        {
            if(item is not StardewValley.Object coloredSource)return null;
            var target=new Color(template.Color.Red,template.Color.Green,template.Color.Blue,
                template.Color.Alpha);
            var colored=new ColoredObject(coloredSource.ItemId,output.Quantity,target)
            {
                Quality=template.Quality
            };
            if(colored.QualifiedItemId!=template.QualifiedItemId||colored.Stack!=output.Quantity||
                colored.color.Value!=target)return null;
            item=colored;
        }
        else if(item is ColoredObject)return null;
        foreach(var pair in template.ModData)
        {
            if(pair.Key==SmapiMaterialBinding.Key)return null;
            item.modData[pair.Key]=pair.Value;
        }
        if(item.modData.ContainsKey(SmapiMaterialBinding.Key)||
            !SmapiMaterialBinding.TryBind(item,saveId,output.MaterialId,output.Quantity,
                SmapiItemFingerprint.Compute(item),null,find,species,kind))
            return null;
        return SmapiMaterialBinding.Resolve(item,saveId,find,species,kind)
            .Status==MaterialBindingStatus.Resolved?item:null;
    }

    /// <summary>B6.3 从权威种质库模板创建独立已装载载体物品，保留模板属性并写入载体绑定；不提交核心或事务。</summary>
    internal static Item? CreateCarrierFromTemplate(HostGeneBankTemplate template,string saveId,string carrierId,
        int quantity,Func<string,TrackedCarrier?>? findCarrier,InheritanceDefinitionRegistry? inheritance)
    {
        if(!Context.IsMainPlayer||template==null||!template.Valid()||quantity<=0||
            string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(carrierId)||
            findCarrier==null||inheritance==null)return null;
        var carrier=findCarrier(carrierId);
        if(carrier?.Carrier?.Payload==null||carrier.State!="core.active"||carrier.Quantity!=quantity||
            !string.Equals(carrier.Carrier.MaterialId,carrierId,StringComparison.Ordinal)||
            !string.Equals(carrier.Carrier.Payload.ResourceId,template.QualifiedItemId,StringComparison.Ordinal)||
            InheritanceCarrierValidation.Validate(carrier.Carrier,inheritance).Count!=0)return null;
        Item? item;
        try{item=ItemRegistry.Create(template.QualifiedItemId,quantity,template.Quality);}
        catch(Exception){return null;}
        if(item==null||item.QualifiedItemId!=template.QualifiedItemId||item.Stack!=quantity||
            item.Stack>item.maximumStackSize())return null;
        if(item is StardewValley.Object obj&&obj.Quality!=template.Quality)return null;
        if(template.Color!=null)
        {
            if(item is not StardewValley.Object coloredSource)return null;
            var target=new Color(template.Color.Red,template.Color.Green,template.Color.Blue,
                template.Color.Alpha);
            var colored=new ColoredObject(coloredSource.ItemId,quantity,target)
            {
                Quality=template.Quality
            };
            if(colored.QualifiedItemId!=template.QualifiedItemId||colored.Stack!=quantity||
                colored.color.Value!=target)return null;
            item=colored;
        }
        else if(item is ColoredObject)return null;
        foreach(var pair in template.ModData)
        {
            if(pair.Key==SmapiMaterialBinding.Key||pair.Key==SmapiInheritanceCarrierBinding.Key)return null;
            item.modData[pair.Key]=pair.Value;
        }
        if(item.modData.ContainsKey(SmapiMaterialBinding.Key)||
            item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key))return null;
        string fingerprint=SmapiItemFingerprint.Compute(item);
        if(!SmapiInheritanceCarrierBinding.TryBind(item,saveId,carrierId,quantity,fingerprint,null,
            findCarrier,template.QualifiedItemId,inheritance))return null;
        return SmapiInheritanceCarrierBinding.Resolve(item,saveId,findCarrier,template.QualifiedItemId)
            .Status==InheritanceCarrierBindingStatus.Resolved?item:null;
    }

    /// <summary>B6.3 从现有载体物品复制独立拆分产物并绑定新载体批次身份；源载体不变，不提交事务。</summary>
    internal static Item? CreateCarrierSplit(Item source,string saveId,GeneticInventorySlot output,
        Func<string,TrackedCarrier?>? findCarrier,InheritanceDefinitionRegistry? inheritance)
    {
        if(!Context.IsMainPlayer||!SupportsBatchItem(source)||output==null||output.Quantity<=0||
            output.Quantity>=source.Stack||string.IsNullOrWhiteSpace(saveId)||
            string.IsNullOrWhiteSpace(output.MaterialId)||findCarrier==null||inheritance==null)
            return null;
        var carrier=findCarrier(output.MaterialId);
        if(carrier?.Carrier?.Payload==null||carrier.State!="core.active"||carrier.Quantity!=output.Quantity||
            !string.Equals(carrier.Carrier.MaterialId,output.MaterialId,StringComparison.Ordinal)||
            !string.Equals(carrier.Carrier.Payload.ResourceId,source.QualifiedItemId,StringComparison.Ordinal)||
            InheritanceCarrierValidation.Validate(carrier.Carrier,inheritance).Count!=0)return null;
        if(!source.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
            source.modData.ContainsKey(SmapiMaterialBinding.Key))return null;
        int originalQuantity=source.Stack;
        string original=SmapiItemFingerprint.Compute(source);
        string stable=SmapiItemFingerprint.Compute(source,true);
        var item=source.getOne();
        if(item==null||ReferenceEquals(item,source)||item.GetType()!=source.GetType()||
            ReferenceEquals(item.modData,source.modData)||source.Stack!=originalQuantity||
            SmapiItemFingerprint.Compute(source)!=original||
            SmapiItemFingerprint.Compute(item,true)!=stable||output.Quantity>item.maximumStackSize())
            return null;
        item.Stack=output.Quantity;
        item.modData.Remove(SmapiInheritanceCarrierBinding.Key);
        item.modData.Remove(SmapiMaterialBinding.Key);
        if(item.Stack!=output.Quantity||SmapiItemFingerprint.Compute(item,true)!=stable)return null;
        string fingerprint=SmapiItemFingerprint.Compute(item);
        if(!SmapiInheritanceCarrierBinding.TryBind(item,saveId,output.MaterialId,output.Quantity,fingerprint,
            null,findCarrier,carrier.Carrier.Payload.ResourceId,inheritance))return null;
        return source.Stack==originalQuantity&&SmapiItemFingerprint.Compute(source)==original&&
            SmapiItemFingerprint.Compute(item,true)==stable?item:null;
    }

    /// <summary>
    /// 将已通过运行时核对的普通种子模板直接绑定为新材料实体，供 B8.3 新槽写入复用，
    /// 避免提交阶段再次 ItemRegistry.Create 造成额外对象构造与全局随机消耗；失败不重试模板。
    /// </summary>
    internal static Item? BindValidatedPlainTemplate(Item? template,string saveId,GeneticInventorySlot? output,
        SpeciesBindings? bindings,Func<string,TrackedMaterial?>? find)
    {
        if(!Context.IsMainPlayer||template==null||output==null||output.Quantity<=0||
            string.IsNullOrWhiteSpace(saveId)||bindings==null||find==null)return null;
        if(template.GetType()!=typeof(StardewValley.Object)||template.HasBeenInInventory||
            template.modData.Length!=0||output.Quantity>template.maximumStackSize())return null;
        string? species=HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,template.QualifiedItemId);
        var material=find(output.MaterialId);
        if(string.IsNullOrWhiteSpace(species)||material==null||
            material.Record.Material.Identity.SpeciesId!=species||
            material.Record.Material.Kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete)||
            material.State!="core.active"||material.Quantity!=output.Quantity||
            material.Record.MaterialId!=output.MaterialId)return null;
        var kind=material.Record.Material.Kind;
        if(HostMaterialEntityLookupLogic.ResolveItemRole(bindings,template.QualifiedItemId,species,kind)==null)
            return null;
        template.Stack=output.Quantity;
        if(template.Stack!=output.Quantity)return null;
        if(!SmapiMaterialBinding.TryBind(template,saveId,output.MaterialId,output.Quantity,
            SmapiItemFingerprint.Compute(template),null,find,species,kind))
            return null;
        return SmapiMaterialBinding.Resolve(template,saveId,find,species,kind)
            .Status==MaterialBindingStatus.Resolved?template:null;
    }

    internal static Item? Create(string qualifiedItemId,string saveId,GeneticInventorySlot output,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,FlowerColor? color=null,
        int quality=0)
    {
        if(!Context.IsMainPlayer||output.Quantity<=0||quality<0||
            string.IsNullOrWhiteSpace(qualifiedItemId))return null;
        string? species=HostMaterialEntityLookupLogic.ResolvePhysicalItemSpecies(bindings,qualifiedItemId);
        var material=find(output.MaterialId);
        if(string.IsNullOrWhiteSpace(species)||material==null||
            material.Record.Material.Identity.SpeciesId!=species||
            material.Record.Material.Kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete))
            return null;
        var kind=material.Record.Material.Kind;
        if(HostMaterialEntityLookupLogic.ResolveItemRole(bindings,qualifiedItemId,species,kind)==null)
            return null;
        var item=ItemRegistry.Create(qualifiedItemId,output.Quantity,quality);
        if(item.QualifiedItemId!=qualifiedItemId||item.Stack!=output.Quantity||
            item.Stack>item.maximumStackSize())return null;
        if(color!=null)
        {
            if(item is not StardewValley.Object obj)return null;
            var target=new Color(color.Red,color.Green,color.Blue);
            var colored=new ColoredObject(obj.ItemId,output.Quantity,target)
            {
                Quality=quality
            };
            if(colored.QualifiedItemId!=qualifiedItemId||colored.Stack!=output.Quantity||
                colored.color.Value!=target)return null;
            item=colored;
        }
        if(!SmapiMaterialBinding.TryBind(item,saveId,output.MaterialId,output.Quantity,
            SmapiItemFingerprint.Compute(item),null,find,species,kind))
            return null;
        return item;
    }
}
