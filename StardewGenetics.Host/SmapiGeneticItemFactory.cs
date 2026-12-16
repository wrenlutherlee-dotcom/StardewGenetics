using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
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
        var mapping=bindings.Find("stardew",source.QualifiedItemId,"item");
        if(mapping==null||mapping.CarrierDefinitionId!=null)return null;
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
                SmapiItemFingerprint.Compute(item),null,find,mapping.SpeciesId,GeneticMaterialKind.Individual))
            return null;
        return source.Stack==originalQuantity&&SmapiItemFingerprint.Compute(source)==original&&
            SmapiItemFingerprint.Compute(item,true)==stable?item:null;
    }

    internal static Item? Create(string qualifiedItemId,string saveId,GeneticInventorySlot output,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,FlowerColor? color=null,
        int quality=0)
    {
        if(!Context.IsMainPlayer||output.Quantity<=0||quality<0||
            string.IsNullOrWhiteSpace(qualifiedItemId))return null;
        var mapping=bindings.Find("stardew",qualifiedItemId,"item");
        var material=find(output.MaterialId);
        if(mapping==null||mapping.CarrierDefinitionId!=null||material==null||
            material.Record.Material.Identity.SpeciesId!=mapping.SpeciesId||
            material.Record.Material.Kind!=GeneticMaterialKind.Individual)return null;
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
            SmapiItemFingerprint.Compute(item),null,find,mapping.SpeciesId,GeneticMaterialKind.Individual))
            return null;
        return item;
    }
}
