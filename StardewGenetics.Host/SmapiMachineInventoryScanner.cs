using Microsoft.Xna.Framework;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>只读观察原版机器 heldObject 输出槽；未绑定机器产物也作为实体观察返回。</summary>
internal static class SmapiMachineInventoryScanner
{
    internal static IReadOnlyList<ObservedInventorySlot> ReadLoadedLocations(
        IEnumerable<GameLocation> locations,SpeciesBindings bindings)
    {
        ArgumentNullException.ThrowIfNull(locations);
        ArgumentNullException.ThrowIfNull(bindings);
        var observed=new List<ObservedInventorySlot>();
        foreach(var location in locations)
        {
            if(location==null)continue;
            foreach(var pair in location.Objects.Pairs)
            {
                if(pair.Value is not StardewValley.Object machine||machine is StardewValley.Objects.Chest)
                    continue;
                if(machine.heldObject?.Value is not Item held)continue;
                if(pair.Key.X<0||pair.Key.Y<0||pair.Key.X!=(int)pair.Key.X||pair.Key.Y!=(int)pair.Key.Y)
                    continue;
                var address=HostInventoryAddressEvidence.MachineSlot(location.NameOrUniqueName,
                    (int)pair.Key.X,(int)pair.Key.Y);
                observed.Add(SmapiItemContainer.ObserveItem(address,held,bindings));
            }
        }
        return observed.AsReadOnly();
    }

    internal static bool MatchesAddress(InventoryAddress? address,bool observed,Farmer? player)
    {
        if(!StardewModdingAPI.Context.IsMainPlayer||player==null||
            !ReferenceEquals(player,Game1.player)||
            !HostInventoryAddressEvidence.TryMachineSlot(address,out var name,out int x,out int y))
            return false;
        var location=HostPlantSite.FindUniqueLoaded(name);
        if(location==null||!location.Objects.TryGetValue(new Vector2(x,y),out var value)||
            value is not StardewValley.Object machine||
            machine is StardewValley.Objects.Chest)return false;
        var item=machine.heldObject?.Value as Item;
        bool bound=item!=null&&SmapiBatchHook.IsManaged(item);
        return HostInventoryAddressEvidence.IsConsistent(true,item!=null,bound,observed);
    }

    internal static SmapiPhysicalItemSlot? OutputSlot(StardewValley.Object machine,
        Func<bool>? allowed=null)
    {
        if(machine==null||machine.Location is not GameLocation location||
            machine.TileLocation.X<0||machine.TileLocation.Y<0||
            machine.TileLocation.X!=(int)machine.TileLocation.X||
            machine.TileLocation.Y!=(int)machine.TileLocation.Y)return null;
        int x=(int)machine.TileLocation.X,y=(int)machine.TileLocation.Y;
        var address=HostInventoryAddressEvidence.MachineSlot(location.NameOrUniqueName,x,y);
        bool Available()=>StardewModdingAPI.Context.IsMainPlayer&&
            HostPlantSite.IsLoaded(location)&&
            ReferenceEquals(location,machine.Location)&&
            location.Objects.TryGetValue(new Vector2(x,y),out var current)&&
            ReferenceEquals(current,machine)&&(allowed==null||allowed());
        Item? Read()=>machine.heldObject?.Value;
        void Write(Item? value)
        {
            if(!Available())throw new InvalidOperationException("Machine output slot unavailable.");
            if(value==null)
            {
                if(machine.heldObject.Value!=null)throw new InvalidOperationException("Machine output changed.");
                return;
            }
            if(value is not StardewValley.Object output)
                throw new InvalidOperationException("Machine output must be a vanilla object.");
            machine.heldObject.Value=output;
        }
        return new(address,Available,Read,Write);
    }
}
