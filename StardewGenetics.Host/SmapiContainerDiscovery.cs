using StardewValley;
using StardewValley.Objects;
using StardewValley.Menus;
using StardewValley.Locations;
using StardewValley.Buildings;
using StardewGenetics.Core.Transactions;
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
            Location.NameOrUniqueName,(int)Tile.X,(int)Tile.Y,index,
            Chest.SpecialChestType==Chest.SpecialChestTypes.MiniShippingBin);
        internal IList<Item>? ReadItems(Farmer player)
        {
            if(Chest.SpecialChestType==Chest.SpecialChestTypes.MiniShippingBin&&player.team.useSeparateWallets.Value)
                return Chest.separateWalletItems.TryGetValue(player.UniqueMultiplayerID,out var items)?items:null;
            return Chest.Items;
        }
    }

    internal sealed record Stock(string Kind,string Owner,IList<Item> Items,Func<bool> Available)
    {
        internal InventoryAddress Address(int index)=>HostInventoryAddressEvidence.StockSlot(Kind,Owner,index);
        internal SmapiPhysicalItemSlot? Slot(int index,bool append=false)=>
            index<0?null:SmapiPhysicalItemSlot.List(Address(index),Items,index,append,Available);
        internal SmapiPhysicalItemSlot? Empty()=>Slot(EmptyIndex(Items,int.MaxValue),true);
    }

    private static bool Supported(Chest chest)=>chest.playerChest.Value&&!chest.fridge.Value&&
        chest.GlobalInventoryId==null&&chest.SpecialChestType is
            (Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest or Chest.SpecialChestTypes.MiniShippingBin);

    private static IReadOnlyList<GameLocation> PersistentLocations()
    {
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        Utility.ForEachLocation(location=>{seen.Add(location);return true;},
            includeInteriors:true,includeGenerated:false);
        return seen.ToArray();
    }

    private static IEnumerable<MapChest> PersistentChests(IReadOnlyList<GameLocation>? locations=null)
    {
        foreach(var location in locations??PersistentLocations())
            foreach(var pair in location.Objects.Pairs)
                if(pair.Value is Chest chest&&Supported(chest)&&pair.Key.X>=0&&pair.Key.Y>=0&&
                    pair.Key.X==(int)pair.Key.X&&pair.Key.Y==(int)pair.Key.Y)
                    yield return new(location,pair.Key,chest);
    }

    internal static Stock ShopStock(ShopLocation location,bool tomorrow)
    {
        IList<Item> list=tomorrow?location.itemsToStartSellingTomorrow:location.itemsFromPlayerToSell;
        return new(tomorrow?"shop-tomorrow":"shop-today",location.NameOrUniqueName,list,
            ()=>Context.IsMainPlayer&&PersistentLocations().Any(map=>ReferenceEquals(map,location)));
    }

    internal static Stock MainShipping(Farmer player)
    {
        var farm=Game1.getFarm();var list=farm.getShippingBin(player);
        return new("shipping",player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),list,
            ()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
                ReferenceEquals(Game1.getFarm(),farm)&&ReferenceEquals(farm.getShippingBin(player),list));
    }

    internal sealed record JunimoHutTarget(GameLocation Location,JunimoHut Hut,
        Chest Chest,IList<Item> Items,int Capacity,Func<bool> Available);

    private static string? JunimoOwner(JunimoHut hut)
    {
        if(hut==null||hut.id.Value==Guid.Empty)return null;
        return hut.id.Value.ToString("N");
    }

    internal static JunimoHutTarget? FindJunimoHutTarget(string owner)
    {
        if(!Context.IsMainPlayer||string.IsNullOrWhiteSpace(owner))return null;
        var seen=new HashSet<JunimoHut>(ReferenceEqualityComparer.Instance);
        var results=new List<JunimoHutTarget>();
        foreach(var location in PersistentLocations())
            foreach(var building in location.buildings)
            {
                if(building is not JunimoHut hut||JunimoOwner(hut)!=owner||!seen.Add(hut))continue;
                var chest=hut.GetOutputChest();
                if(chest==null)continue;
                var items=chest.Items;
                int capacity=Math.Max(1,chest.GetActualCapacity());
                var ownerHut=hut;var ownerLocation=location;var ownerChest=chest;var ownerItems=items;
                results.Add(new(location,hut,chest,items,capacity,()=>
                    Context.IsMainPlayer&&PersistentLocations().Any(map=>ReferenceEquals(map,ownerLocation))&&
                    ownerLocation.buildings.Any(candidate=>ReferenceEquals(candidate,ownerHut))&&
                    ReferenceEquals(ownerHut.GetOutputChest(),ownerChest)&&
                    ReferenceEquals(ownerChest.Items,ownerItems)));
            }
        return results.Count==1?results[0]:null;
    }

    internal static bool JunimoHutSlotEmpty(string owner,int slot)
    {
        var target=FindJunimoHutTarget(owner);
        return target!=null&&target.Available()&&slot>=0&&slot<target.Capacity&&
            (slot>=target.Items.Count||target.Items[slot]==null);
    }

    internal static IReadOnlyList<int>? JunimoHutEmptySlots(string owner,int count)
    {
        if(count<=0)return Array.Empty<int>();
        var target=FindJunimoHutTarget(owner);
        if(target==null||!target.Available())return null;
        var result=new List<int>(count);
        int limit=Math.Min(target.Items.Count,target.Capacity);
        for(int i=0;i<limit&&result.Count<count;i++)
            if(target.Items[i]==null)result.Add(i);
        for(int i=target.Items.Count;i<target.Capacity&&result.Count<count;i++)
            result.Add(i);
        return result.Count==count?result.AsReadOnly():null;
    }

    internal static HostExactEmptySlotWrite<Item>? ReserveJunimoHutOutput(string owner,int slot,Item item,
        Func<bool>? canApply=null)
    {
        var target=FindJunimoHutTarget(owner);
        if(target==null||item==null||slot<0||slot>=target.Capacity||
            slot<target.Items.Count&&target.Items[slot]!=null||
            item.Stack<=0||item.Stack>item.maximumStackSize())return null;
        bool append=slot>=target.Items.Count;
        int expectedCount=slot;
        bool appendAttempted=false;
        bool Available()=>target.Available()&&
            (append
                ?(appendAttempted?target.Items.Count==expectedCount+1:target.Items.Count<=expectedCount)
                :target.Items.Count>slot);
        Item? Read()=>slot<target.Items.Count?target.Items[slot]:null;
        void Write(Item? value)
        {
            if(!target.Available())throw new InvalidOperationException("Junimo hut output slot unavailable.");
            if(append)
            {
                if(value!=null&&target.Items.Count==expectedCount)
                {
                    appendAttempted=true;
                    target.Items.Add(value);
                }
                else if(value==null&&target.Items.Count==expectedCount+1)target.Items.RemoveAt(slot);
                else if(value!=null&&target.Items.Count==expectedCount+1)target.Items[slot]=value;
                else throw new InvalidOperationException("Invalid Junimo hut append.");
                return;
            }
            target.Items[slot]=value!;
        }
        var reservation=new HostExactEmptySlotWrite<Item>(item,Available,Read,Write,
            actual=>ReferenceEquals(actual,item)&&actual.Stack==item.Stack&&
                SmapiItemFingerprint.Compute(actual)==SmapiItemFingerprint.Compute(item),
            ()=>canApply==null||canApply());
        return reservation.IsReady()?reservation:null;
    }

    private static IEnumerable<Stock> Stocks(Farmer player,IReadOnlyList<GameLocation>? locations=null)
    {
        var persistent=locations??PersistentLocations();
        foreach(var shop in persistent.OfType<ShopLocation>())
        {
            yield return ShopStock(shop,false);
            yield return ShopStock(shop,true);
        }
        yield return MainShipping(player);
        foreach(var buyback in SmapiConsumptionHook.BuybackStocks())yield return buyback;
        foreach(var location in persistent)
            foreach(var building in location.buildings)
                if(building is JunimoHut hut&&JunimoOwner(hut) is { } owner)
                {
                    var chest=hut.GetOutputChest();
                    if(chest!=null)
                        yield return new("junimo-hut",owner,chest.Items,()=>
                            Context.IsMainPlayer&&ReferenceEquals(
                                FindJunimoHutTarget(owner)?.Chest,chest));
                }
    }

    /// <summary>观察受支持的原版物料库存，不将商店展示/回购代理当作第二份实体。</summary>
    internal static IReadOnlyList<ObservedInventorySlot> ReadStorage(Farmer player,SpeciesBindings bindings)
    {
        var result=new List<ObservedInventorySlot>();
        void Observe(IList<Item> list,Func<int,InventoryAddress> address)
        {
            for(int i=0;i<list.Count;i++)
                if(list[i] is Item item&&SmapiBatchHook.IsManaged(item))
                    result.Add(SmapiItemContainer.ObserveItem(address(i),item,bindings));
        }
        // 一次库存读取只枚举一遍地点；箱子、商店和祝尼魔屋共用同一份地点快照。
        var locations=PersistentLocations();
        foreach(var chest in PersistentChests(locations))
            if(chest.ReadItems(player) is { } items)Observe(items,chest.Address);
        foreach(var stock in Stocks(player,locations))Observe(stock.Items,stock.Address);
        return result.AsReadOnly();
    }

    /// <summary>
    /// 读档补登记使用普通持久箱子的真实槽位，而非只依赖背包或当前打开的菜单。
    /// 默认仅观察既有绑定；统一登记可显式读取未绑定普通物品，写入仍经联合事务。迷你出货箱、共享/特殊库存不参与补登记。
    /// </summary>
    internal static IEnumerable<SmapiPhysicalItemSlot> PlainFounderChestSlots(Farmer player,bool includeUnbound=false)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))yield break;
        foreach(var chest in PersistentChests())
        {
            if(chest.Chest.SpecialChestType is not (Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest)||
                chest.ReadItems(player) is not { } items)continue;
            bool Available()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
                Supported(chest.Chest)&&chest.Location.Objects.TryGetValue(chest.Tile,out var existing)&&
                ReferenceEquals(existing,chest.Chest)&&ReferenceEquals(chest.ReadItems(player),items)&&
                chest.Chest.SpecialChestType is (Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest);
            for(int index=0;index<items.Count;index++)
                if(items[index] is Item item&&(includeUnbound||item.modData.ContainsKey(SmapiMaterialBinding.Key))&&
                    SmapiPhysicalItemSlot.List(chest.Address(index),items,index,false,Available) is { } slot)
                    yield return slot;
        }
    }

    /// <summary>恢复确认必须重新定位实际物品，不能只相信地址字符串。</summary>
    internal static bool MatchesAddress(Farmer player,InventoryAddress address,bool observed)
    {
        IList<Item>? items=null;int index;
        bool mini=HostInventoryAddressEvidence.TryChestSlot(address,out var location,out int x,out int y,out index,true);
        if(mini||HostInventoryAddressEvidence.TryChestSlot(address,out location,out x,out y,out index))
        {
            var matches=PersistentChests().Where(chest=>chest.Location.NameOrUniqueName==location&&
                chest.Tile.X==x&&chest.Tile.Y==y&&
                (chest.Chest.SpecialChestType==Chest.SpecialChestTypes.MiniShippingBin)==mini).ToArray();
            if(matches.Length==1)items=matches[0].ReadItems(player);
        }
        else if(HostInventoryAddressEvidence.TryStockSlot(address,out var kind,out var owner,out index))
        {
            var matches=Stocks(player).Where(stock=>stock.Kind==kind&&stock.Owner==owner).ToArray();
            if(matches.Length==1&&matches[0].Available())items=matches[0].Items;
        }
        if(items==null||index>=items.Count)return false;
        var item=items[index];
        return HostInventoryAddressEvidence.IsConsistent(true,item!=null,SmapiBatchHook.IsManaged(item),observed);
    }

    private static int EmptyIndex(IList<Item> items,int capacity)
    {
        for(int i=0;i<Math.Min(items.Count,capacity);i++)if(items[i]==null)return i;
        return items.Count<capacity?items.Count:-1;
    }

    private static IEnumerable<int> Targets(IList<Item> items,int capacity,Item source,bool preferMerge)
    {
        if(preferMerge)
            for(int i=0;i<Math.Min(items.Count,capacity);i++)
                if(items[i] is Item other&&SmapiBatchHook.IsManaged(other)&&
                    other.Stack<other.maximumStackSize()&&other.GetType()==source.GetType()&&
                    SmapiBatchHook.VanillaCompatible(other,source)&&
                    SmapiItemFingerprint.Compute(other,true)==SmapiItemFingerprint.Compute(source,true))
                    yield return i;
        int empty=EmptyIndex(items,capacity);
        if(empty>=0)yield return empty;
    }

    internal static SmapiPhysicalItemSlot? EmptyPlayer(Farmer player)
    {
        int index=EmptyIndex(player.Items,player.Items.Count);
        return index<0?null:SmapiPhysicalItemSlot.Player(player,index,()=>ReferenceEquals(player,Game1.player));
    }

    /// <summary>原版箱子菜单显式转移，右键数量及合并由同一批次执行器处理。</summary>
    internal static bool MoveChest(Farmer player,ItemGrabMenu menu,int sourceIndex,bool fromChest,int quantity,
        bool preferMerge,Func<SmapiPhysicalItemSlot,SmapiPhysicalItemSlot,int,HostSlotMutation?,bool> execute)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||menu.heldItem!=null||
            menu.context is not Chest sourceChest||!Supported(sourceChest)||
            !ReferenceEquals(menu.sourceItem,sourceChest)||menu.shippingBin||
            !ReferenceEquals(menu.inventory.actualInventory,player.Items))return false;
        var matches=PersistentChests().Where(chest=>ReferenceEquals(chest.Chest,sourceChest)&&
            ReferenceEquals(chest.Location,player.currentLocation)).ToArray();
        if(matches.Length!=1)return false;
        var chest=matches[0];var chestItems=chest.ReadItems(player);
        if(chestItems==null||!ReferenceEquals(menu.ItemsToGrabMenu?.actualInventory,chestItems))return false;
        bool Available()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
            ReferenceEquals(Game1.activeClickableMenu,menu)&&ReferenceEquals(player.currentLocation,chest.Location)&&
            chest.Location.Objects.TryGetValue(chest.Tile,out var current)&&ReferenceEquals(current,sourceChest)&&
            Supported(sourceChest)&&sourceChest.GetMutex().IsLockHeld()&&
            ReferenceEquals(chest.ReadItems(player),chestItems)&&menu.heldItem==null&&
            ReferenceEquals(menu.inventory.actualInventory,player.Items)&&
            ReferenceEquals(menu.ItemsToGrabMenu?.actualInventory,chestItems);
        if(!Available())return false;
        IList<Item> source=fromChest?chestItems:player.Items;
        if(sourceIndex<0||sourceIndex>=source.Count||source[sourceIndex] is not Item item||
            !SmapiBatchHook.IsManaged(item)||quantity<=0||quantity>item.Stack||
            !(fromChest?menu.ItemsToGrabMenu:menu.inventory).highlightMethod(item))return false;
        // B6.3-E：已装载载体不开放迷你出货箱；普通箱/大箱子沿用既有访问与互斥锁校验。
        if(SmapiBatchHook.IsCarrier(item)&&sourceChest.SpecialChestType==Chest.SpecialChestTypes.MiniShippingBin)
            return false;
        // 出货箱材料须保持可按实际数量撤回，不自动与既有材料合并。
        bool mini=sourceChest.SpecialChestType==Chest.SpecialChestTypes.MiniShippingBin;
        if(mini&&!fromChest&&!item.canBeShipped())return false;
        IList<Item> target=fromChest?player.Items:chestItems;
        int capacity=fromChest?player.Items.Count:sourceChest.GetActualCapacity();
        int remaining=quantity;
        foreach(int targetIndex in Targets(target,capacity,item,fromChest||(preferMerge&&!mini)).ToArray())
        {
            if(remaining<=0)return true;
            if(!Available()||sourceIndex>=source.Count||!ReferenceEquals(source[sourceIndex],item))
                return remaining<quantity;
            int amount=targetIndex<target.Count&&target[targetIndex] is Item existing?
                Math.Min(remaining,existing.maximumStackSize()-existing.Stack):remaining;
            if(amount<=0)continue;
            var playerSlot=SmapiPhysicalItemSlot.Player(player,fromChest?targetIndex:sourceIndex,Available);
            var chestSlot=SmapiPhysicalItemSlot.List(chest.Address(fromChest?sourceIndex:targetIndex),chestItems,
                fromChest?sourceIndex:targetIndex,!fromChest,Available);
            if(chestSlot!=null&&execute(fromChest?chestSlot:playerSlot,fromChest?playerSlot:chestSlot,amount,null))
                remaining-=amount;
        }
        return remaining<quantity;
    }

    /// <summary>主出货箱中尚未结算的物品仍是原材料，允许原版撤回最后一件。</summary>
    internal static bool MoveShipping(Farmer player,Item item,int quantity,bool withdraw,
        Func<SmapiPhysicalItemSlot,SmapiPhysicalItemSlot,int,HostSlotMutation?,bool> execute)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||!SmapiBatchHook.IsManaged(item)||
            !item.canBeShipped()||quantity<=0||quantity>item.Stack)return false;
        // B6.3-E：出货箱（主/迷你）不开放已装载载体，保留普通遗传材料既有出货/撤回语义。
        if(SmapiBatchHook.IsCarrier(item))return false;
        var farm=Game1.getFarm();var stock=MainShipping(player);
        if(withdraw)
        {
            if(!ReferenceEquals(farm.lastItemShipped,item)||quantity!=item.Stack)return false;
            int index=Enumerable.Range(0,stock.Items.Count).FirstOrDefault(i=>ReferenceEquals(stock.Items[i],item),-1);
            var source=stock.Slot(index);
            var target=EmptyPlayer(player);
            if(source==null||target==null||!execute(source,target,quantity,null))return false;
            farm.lastItemShipped=null;
            return true;
        }
        int sourceIndex=Enumerable.Range(0,player.Items.Count).FirstOrDefault(i=>ReferenceEquals(player.Items[i],item),-1);
        if(sourceIndex<0)return false;
        var targetSlot=stock.Empty();
        var sourceSlot=SmapiPhysicalItemSlot.Player(player,sourceIndex,()=>ReferenceEquals(player,Game1.player));
        if(targetSlot==null||!execute(sourceSlot,targetSlot,quantity,null))return false;
        farm.lastItemShipped=targetSlot.Read();
        if(farm.lastItemShipped is StardewValley.Object shipped)farm.showShipment(shipped,false);
        if(player.ActiveObject==null){player.showNotCarrying();player.Halt();}
        return true;
    }

    /// <summary>列出原版夜间将实际结算的主机出货材料，调用方逐槽完成联合终止。</summary>
    internal static IEnumerable<SmapiPhysicalItemSlot> ShippingSlots(Farmer player)
    {
        var stock=MainShipping(player);
        for(int i=0;i<stock.Items.Count;i++)
            if(SmapiBatchHook.IsManaged(stock.Items[i])&&stock.Slot(i) is { } slot)yield return slot;
        foreach(var chest in PersistentChests())
            if(chest.Chest.SpecialChestType==Chest.SpecialChestTypes.MiniShippingBin&&chest.ReadItems(player) is { } items)
                for(int i=0;i<items.Count;i++)
                    if(SmapiBatchHook.IsManaged(items[i])&&SmapiPhysicalItemSlot.List(chest.Address(i),items,i,false,
                        ()=>Context.IsMainPlayer&&chest.Location.Objects.TryGetValue(chest.Tile,out var current)&&
                            ReferenceEquals(current,chest.Chest)&&ReferenceEquals(chest.ReadItems(player),items)) is { } slot)
                        yield return slot;
    }

}
