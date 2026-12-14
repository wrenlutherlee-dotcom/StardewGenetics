using StardewValley;
using StardewValley.Objects;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Engineering;
using System.Globalization;

namespace StardewGenetics.Host;

/// <summary>发现当前可见的原版容器；不保证全世界覆盖。</summary>
internal static class SmapiContainerDiscovery
{
    internal static InventoryContainers Discover(SpeciesBindings bindings,CarrierService carriers)
    {
        var registry=new InventoryContainers(SmapiInventoryScanner.AdapterId,carriers);
        void Add(IInventoryContainer container)
        {
            if(!registry.Register(container))throw new InvalidOperationException("Duplicate container: "+container.Id);
        }
        foreach(var player in Game1.getOnlineFarmers())
            Add(SmapiItemContainer.Player(player,bindings));
        foreach(var location in Game1.locations)
        {
            foreach(var pair in location.Objects.Pairs)
            {
                var obj=pair.Value;
                var id="location:"+location.NameOrUniqueName.Length.ToString(CultureInfo.InvariantCulture)+":"+
                    location.NameOrUniqueName+":"+pair.Key.X.ToString(CultureInfo.InvariantCulture)+":"+
                    pair.Key.Y.ToString(CultureInfo.InvariantCulture);
                // 特殊共享箱子可能使用不同库存语义，暂不纳入普通箱子扫描。
                if(obj is Chest chest)
                {
                    if(chest.SpecialChestType==Chest.SpecialChestTypes.None)
                        Add(new SmapiItemContainer(id+":chest",()=>chest.Items,bindings));
                }
                else if(obj.heldObject.Value!=null)
                    Add(new SmapiItemContainer(id+":held",()=>new Item?[]{obj.heldObject.Value},bindings));
            }
        }
        return registry;
    }
}
