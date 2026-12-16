using StardewValley;
using StardewValley.Objects;
using StardewValley.Menus;
using StardewModdingAPI;
using StardewGenetics.Core.History;
using Microsoft.Xna.Framework;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Engineering;
using System.Globalization;

namespace StardewGenetics.Host;

/// <summary>发现当前可见的原版容器；不保证全世界覆盖。</summary>
internal static class SmapiContainerDiscovery
{
    private sealed record MapChest(GameLocation Location,Vector2 Tile,Chest Chest)
    {
        internal InventoryAddress Address(int index)=>HostInventoryAddressEvidence.ChestSlot(
            Location.NameOrUniqueName,(int)Tile.X,(int)Tile.Y,index);
        internal IList<Item> Items=>Chest.Items;
    }

    private static bool Supported(Chest chest)=>chest.playerChest.Value&&!chest.fridge.Value&&
        chest.GlobalInventoryId==null&&chest.SpecialChestType is
            (Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest);

    private static IEnumerable<MapChest> PersistentChests()
    {
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        // 原版工具还遍历不直接出现在 Game1.locations 的持久建筑内部，
        // 排除矿井等临时生成地图，避免离开棚屋后遗传库存从扫描中消失。
        Utility.ForEachLocation(location=>{seen.Add(location);return true;},
            includeInteriors:true,includeGenerated:false);
        foreach(var location in seen)
        {
            foreach(var pair in location.Objects.Pairs)
                if(pair.Value is Chest chest&&Supported(chest)&&pair.Key.X>=0&&pair.Key.Y>=0&&
                    pair.Key.X==(int)pair.Key.X&&pair.Key.Y==(int)pair.Key.Y)
                    yield return new(location,pair.Key,chest);
        }
    }

    /// <summary>只观察规范普通地图箱子，排除冰箱、共享库存和出货箱。</summary>
    internal static IReadOnlyList<ObservedInventorySlot> ReadPersistentChests(Farmer player,SpeciesBindings bindings)
    {
        var result=new List<ObservedInventorySlot>();
        foreach(var chest in PersistentChests())
            for(int i=0;i<chest.Items.Count;i++)
                if(chest.Items[i] is Item item&&SmapiBatchHook.IsManaged(item))
                    result.Add(SmapiItemContainer.ObserveItem(chest.Address(i),item,bindings));
        return result.AsReadOnly();
    }

    /// <summary>恢复确认必须重新定位实际箱子及物品，不能只相信地址字符串。</summary>
    internal static bool MatchesAddress(Farmer player,InventoryAddress address,bool observed)
    {
        if(!HostInventoryAddressEvidence.TryChestSlot(address,out var location,out int x,out int y,out int index))
            return false;
        var matches=PersistentChests().Where(chest=>chest.Location.NameOrUniqueName==location&&
            chest.Tile.X==x&&chest.Tile.Y==y).ToArray();
        if(matches.Length!=1||index>=matches[0].Items.Count)return false;
        var item=matches[0].Items[index];
        return HostInventoryAddressEvidence.IsConsistent(true,item!=null,SmapiBatchHook.IsManaged(item),observed);
    }

    /// <summary>在主机持有普通箱子原版互斥锁时，直接转移完整原 Item，保留身份和数量。</summary>
    internal static PlayerSlotWriteStatus MoveChest(Farmer player,ItemGrabMenu menu,int sourceIndex,
        bool fromChest,string saveId,SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            Constants.SaveFolderName!=saveId||menu.heldItem!=null||
            menu.context is not Chest sourceChest||!Supported(sourceChest)||
            !ReferenceEquals(menu.sourceItem,sourceChest)||menu.shippingBin||
            !ReferenceEquals(menu.inventory.actualInventory,player.Items))return PlayerSlotWriteStatus.Rejected;
        var matches=PersistentChests().Where(chest=>ReferenceEquals(chest.Chest,sourceChest)&&
            ReferenceEquals(chest.Location,player.currentLocation)).ToArray();
        if(matches.Length!=1)return PlayerSlotWriteStatus.Rejected;
        var chest=matches[0];
        var chestItems=chest.Items;
        if(!ReferenceEquals(menu.ItemsToGrabMenu?.actualInventory,chestItems))return PlayerSlotWriteStatus.Rejected;
        bool Available()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
            Constants.SaveFolderName==saveId&&ReferenceEquals(Game1.activeClickableMenu,menu)&&
            ReferenceEquals(player.currentLocation,chest.Location)&&
            chest.Location.Objects.TryGetValue(chest.Tile,out var current)&&ReferenceEquals(current,sourceChest)&&
            Supported(sourceChest)&&sourceChest.GetMutex().IsLockHeld()&&
            ReferenceEquals(sourceChest.Items,chestItems)&&menu.heldItem==null&&
            ReferenceEquals(menu.inventory.actualInventory,player.Items)&&
            ReferenceEquals(menu.ItemsToGrabMenu?.actualInventory,chestItems);
        if(!Available())return PlayerSlotWriteStatus.Rejected;

        IList<Item> source=fromChest?chestItems:player.Items;
        IList<Item> target=fromChest?player.Items:chestItems;
        if(sourceIndex<0||sourceIndex>=source.Count||source[sourceIndex] is not Item item||
            !SmapiBatchHook.IsManaged(item)||!SmapiGeneticItemFactory.SupportsBatchItem(item)||
            !(fromChest?menu.ItemsToGrabMenu:menu.inventory).highlightMethod(item))
            return PlayerSlotWriteStatus.Rejected;
        int targetIndex=-1;
        for(int i=0;i<target.Count;i++)
            if(target[i]==null){targetIndex=i;break;}
        if(targetIndex<0&&!fromChest&&target.Count<sourceChest.GetActualCapacity())targetIndex=target.Count;
        if(targetIndex<0||(!fromChest&&targetIndex>=sourceChest.GetActualCapacity()))return PlayerSlotWriteStatus.Rejected;
        int sourceCount=source.Count;
        var playerId=SmapiItemContainer.Player(player).Id;
        InventoryAddress PlayerAddress(int index)=>new(SmapiInventoryScanner.AdapterId,playerId,
            index.ToString(CultureInfo.InvariantCulture));
        var sourceAddress=fromChest?chest.Address(sourceIndex):PlayerAddress(sourceIndex);
        var targetAddress=fromChest?PlayerAddress(targetIndex):chest.Address(targetIndex);
        var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,bindings,find,out _);
        if(scan.Snapshot==null)return PlayerSlotWriteStatus.Rejected;
        var original=scan.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==sourceAddress);
        if(original==null||original.Quantity!=item.Stack||
            scan.Snapshot.Slots.Any(slot=>slot.Address==targetAddress))return PlayerSlotWriteStatus.Rejected;
        var expected=scan.Snapshot.Slots.Where(slot=>slot.Address!=sourceAddress)
            .Append(original with {Address=targetAddress}).ToHashSet();
        var fingerprint=SmapiItemFingerprint.Compute(item);
        bool Matches(Item actual)=>ReferenceEquals(actual,item)&&actual.Stack==original.Quantity&&
            SmapiItemFingerprint.Compute(actual)==fingerprint&&
            SmapiMaterialBinding.Resolve(actual,saveId,find).Material?.Record.MaterialId==original.MaterialId;
        bool SourceAvailable()=>Available()&&source.Count==sourceCount;
        var destination=HostExactEmptySlotWrite<Item>.ReserveList(item,target,targetIndex,
            !fromChest,Available,Matches);
        if(destination==null)return PlayerSlotWriteStatus.Rejected;
        bool Verify()
        {
            var after=SmapiJointInventoryScanner.Scan(player,saveId,0,bindings,find,out _);
            return after.Snapshot!=null&&expected.SetEquals(after.Snapshot.Slots);
        }
        var status=HostExactSlotTransfer.Move(item,SourceAvailable,()=>source[sourceIndex],
            value=>source[sourceIndex]=value!,Matches,destination,Verify);
        if(status==PlayerSlotWriteStatus.Applied)
        {
            try
            {
                if(!fromChest&&sourceIndex==player.CurrentToolIndex)item.actionWhenStopBeingHeld(player);
                if(fromChest&&targetIndex==player.CurrentToolIndex)item.actionWhenBeingHeld(player);
                if(!Matches(item)||!Verify())return PlayerSlotWriteStatus.RecoveryRequired;
            }
            catch{return PlayerSlotWriteStatus.RecoveryRequired;}
        }
        return status;
    }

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
                    if(Supported(chest)&&pair.Key.X>=0&&pair.Key.Y>=0&&
                        pair.Key.X==(int)pair.Key.X&&pair.Key.Y==(int)pair.Key.Y)
                        Add(new SmapiItemContainer(HostInventoryAddressEvidence.ChestSlot(location.NameOrUniqueName,
                            (int)pair.Key.X,(int)pair.Key.Y,0).ContainerId,()=>chest.Items,bindings));
                }
                else if(obj.heldObject.Value!=null)
                    Add(new SmapiItemContainer(id+":held",()=>new Item?[]{obj.heldObject.Value},bindings));
            }
        }
        return registry;
    }
}
