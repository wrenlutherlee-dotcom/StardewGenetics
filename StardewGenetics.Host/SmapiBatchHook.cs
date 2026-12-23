using HarmonyLib;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Objects;

namespace StardewGenetics.Host;

/// <summary>只授权主机原版背包的显式批次操作；其他原版合堆/右键拆分不得绕过材料事务。</summary>
internal static class SmapiBatchHook
{
    private static Func<Farmer,int,int,int,bool,bool>? batch;
    private static Func<Farmer,int,bool>? canMove;
    private static Action? blockUncertainMove;
    private static Func<Farmer,int,Item,int,string,bool>? consume;
    private static Func<Farmer,bool>? drop;
    private static Func<Farmer,ItemGrabMenu,int,bool,int,bool,bool>? chestMove;
    private static Func<Farmer,Item,int,bool,bool>? shippingMove;
    private static Action<Farmer>? organizeInventory;
    [ThreadStatic] private static bool checkingCompatibility;
    internal static bool IsManaged(Item? item)=>item?.modData.ContainsKey(SmapiMaterialBinding.Key)==true||
        item?.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)==true;
    internal static bool IsCarrier(Item? item)=>item?.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)==true;

    internal static void Install(Harmony harmony,Func<Farmer,int,int,int,bool,bool> execute,
        Func<Farmer,int,bool> authorizeMove,Action onUncertainMove,
        Func<Farmer,int,Item,int,string,bool> executeConsumption,Func<Farmer,bool> executeDrop,
        Func<Farmer,ItemGrabMenu,int,bool,int,bool,bool> executeChestMove,
        Func<Farmer,Item,int,bool,bool> executeShippingMove,Action<Farmer> organize)
    {
        batch=execute??throw new ArgumentNullException(nameof(execute));
        organizeInventory=organize??throw new ArgumentNullException(nameof(organize));
        canMove=authorizeMove??throw new ArgumentNullException(nameof(authorizeMove));
        blockUncertainMove=onUncertainMove??throw new ArgumentNullException(nameof(onUncertainMove));
        consume=executeConsumption??throw new ArgumentNullException(nameof(executeConsumption));
        drop=executeDrop??throw new ArgumentNullException(nameof(executeDrop));
        chestMove=executeChestMove??throw new ArgumentNullException(nameof(executeChestMove));
        shippingMove=executeShippingMove??throw new ArgumentNullException(nameof(executeShippingMove));
        void Patch(Type type,string method,Type[] args,string prefix)
        {
            var target=SmapiHarmonyTargets.Declared(type,method,args);
            harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiBatchHook),prefix));
        }
        Patch(typeof(Item),nameof(Item.canStackWith),new[]{typeof(ISalable)},nameof(CanStackPrefix));
        Patch(typeof(Item),nameof(Item.addToStack),new[]{typeof(Item)},nameof(AddStackPrefix));
        Patch(typeof(InventoryPage),nameof(InventoryPage.receiveLeftClick),new[]{typeof(int),typeof(int),typeof(bool)},nameof(LeftPrefix));
        Patch(typeof(InventoryPage),nameof(InventoryPage.receiveRightClick),new[]{typeof(int),typeof(int),typeof(bool)},nameof(RightPrefix));
        Patch(typeof(InventoryPage),nameof(InventoryPage.receiveKeyPress),new[]{typeof(Keys)},nameof(KeyPrefix));
        Patch(typeof(InventoryPage),nameof(InventoryPage.emergencyShutDown),Type.EmptyTypes,nameof(EmergencyPrefix));
        Patch(typeof(ItemGrabMenu),nameof(ItemGrabMenu.receiveLeftClick),
            new[]{typeof(int),typeof(int),typeof(bool)},nameof(ChestLeftPrefix));
        Patch(typeof(ItemGrabMenu),nameof(ItemGrabMenu.receiveRightClick),
            new[]{typeof(int),typeof(int),typeof(bool)},nameof(ChestRightPrefix));
        Patch(typeof(InventoryMenu),nameof(InventoryMenu.leftClick),
            new[]{typeof(int),typeof(int),typeof(Item),typeof(bool)},nameof(OtherLeftPrefix));
        Patch(typeof(InventoryMenu),nameof(InventoryMenu.rightClick),
            new[]{typeof(int),typeof(int),typeof(Item),typeof(bool),typeof(bool)},nameof(OtherRightPrefix));
        Patch(typeof(ItemGrabMenu),nameof(ItemGrabMenu.organizeItemsInList),
            new[]{typeof(IList<Item>)},nameof(OrganizePrefix));
    }

    // 仅主机原版背包整理在排序前自动合并兼容的受管遗传材料；非遗传列表与排序保持原版。
    private static bool OrganizePrefix(IList<Item> items)
    {
        var player=Game1.player;
        if(player!=null&&ReferenceEquals(items,player.Items))organizeInventory?.Invoke(player);
        return true;
    }

    // 仅联合事务预检时询问原版兼容性；普通自动整理、拾取、机器及第三方合堆仍拒绝。
    internal static bool VanillaCompatible(Item target,Item source)=>
        WithVanillaCompatibility(()=>target.canStackWith(source));

    /// <summary>仅在只读预检/资格查询期间停用 Host 的受管堆叠阻断，使原版字段/容量判断可执行；不授权普通堆叠操作。</summary>
    internal static T WithVanillaCompatibility<T>(Func<T> action)
    {
        ArgumentNullException.ThrowIfNull(action);
        bool previous=checkingCompatibility;
        try{checkingCompatibility=true;return action();}
        finally{checkingCompatibility=previous;}
    }
    private static bool CanStackPrefix(Item __instance,ISalable other,ref bool __result)
    {
        if(checkingCompatibility)return true;
        var otherItem=other as Item;
        if(IsManaged(__instance)||IsManaged(otherItem)||
            SmapiHarvestSupplementHook.IsPending(__instance)||SmapiHarvestSupplementHook.IsPending(otherItem)||
            !SmapiMarketPricingHook.CanMergeShippingPayloads(__instance,otherItem))
        {
            __result=false;return false;
        }
        return true;
    }
    private static bool AddStackPrefix(Item __instance,Item otherStack,ref int __result)
    {
        if(IsManaged(__instance)||IsManaged(otherStack)||
            SmapiHarvestSupplementHook.IsPending(__instance)||SmapiHarvestSupplementHook.IsPending(otherStack)||
            !SmapiMarketPricingHook.CanMergeShippingPayloads(__instance,otherStack))
        {
            __result=otherStack?.Stack??0;return false;
        }
        return true;
    }
    private static bool OtherLeftPrefix(InventoryMenu __instance,int x,int y,Item? toPlace,ref Item? __result)
    {
        if(SmapiConsumptionHook.TryHandleShopSale(__instance,x,y,toPlace,false,ref __result))return false;
        if(!IsManaged(toPlace)&&!IsManaged(__instance.getItemAt(x,y)))return true;
        __result=toPlace;return false;
    }

    private static bool OtherRightPrefix(InventoryMenu __instance,int x,int y,Item? toAddTo,
        bool onlyCheckToolAttachments,ref Item? __result)
    {
        if(!onlyCheckToolAttachments&&
            SmapiConsumptionHook.TryHandleShopSale(__instance,x,y,toAddTo,true,ref __result))return false;
        if(!IsManaged(toAddTo)&&!IsManaged(__instance.getItemAt(x,y)))return true;
        __result=toAddTo;return false;
    }
    private static bool ChestLeftPrefix(ItemGrabMenu __instance,int x,int y,bool playSound)
        =>HandleChest(__instance,x,y,playSound,false);
    private static bool ChestRightPrefix(ItemGrabMenu __instance,int x,int y,bool playSound)
        =>HandleChest(__instance,x,y,playSound,true);

    private static bool HandleChest(ItemGrabMenu menu,int x,int y,bool playSound,bool right)
    {
        var player=Game1.player;
        if(player==null)return true;
        if(IsManaged(menu.heldItem))return false;
        if(menu.shippingBin&&menu.lastShippedHolder?.containsPoint(x,y)==true&&
            Game1.getFarm().lastItemShipped is Item last&&IsManaged(last))
        {
            // B6.3-E：主出货箱不开放已装载载体（双向拒绝）；普通材料撤回保持原语义。
            if(IsCarrier(last))return false;
            if(!right&&menu.heldItem==null&&shippingMove?.Invoke(player,last,last.Stack,true)==true&&playSound)
                Game1.playSound("coin");
            return false;
        }
        var fromPlayer=menu.inventory.getItemAt(x,y);
        var fromChest=menu.ItemsToGrabMenu?.getItemAt(x,y);
        if(!IsManaged(fromPlayer)&&!IsManaged(fromChest))return true;
        if(!Context.IsMainPlayer||menu.heldItem!=null||IsManaged(fromPlayer)&&IsManaged(fromChest))return false;
        bool shift=Game1.oldKBState.IsKeyDown(Keys.LeftShift);
        if(menu.shippingBin)
        {
            // 出货箱（含迷你出货箱）不开放已装载载体；普通遗传材料路径保持既有行为。
            if(IsCarrier(fromPlayer)||IsCarrier(fromChest))return false;
            if(IsManaged(fromPlayer)&&fromPlayer!=null&&menu.inventory.highlightMethod(fromPlayer))
                shippingMove?.Invoke(player,fromPlayer,right?(shift?fromPlayer.Stack/2+fromPlayer.Stack%2:1):fromPlayer.Stack,false);
            return false;
        }
        if(menu.context is not Chest chest)return false;
        if(IsCarrier(fromPlayer)||IsCarrier(fromChest))
        {
            // 已装载载体仅允许普通箱/大箱子（playerChest、非冰箱、非共享、非迷你出货箱）。
            if(!chest.playerChest.Value||chest.fridge.Value||chest.GlobalInventoryId!=null||
                chest.SpecialChestType is not (Chest.SpecialChestTypes.None or Chest.SpecialChestTypes.BigChest))
                return false;
        }
        bool withdraw=IsManaged(fromChest);
        var item=withdraw?fromChest:fromPlayer;
        if(item==null)return false;
        int quantity=right?(shift?item.Stack/2+item.Stack%2:1):item.Stack;
        var source=withdraw?menu.ItemsToGrabMenu:menu.inventory;
        if(source==null)return false;
        int index=source.getInventoryPositionOfClick(x,y);
        if(chestMove?.Invoke(player,menu,index,withdraw,quantity,shift&&!right)==true&&playSound)
            Game1.playSound("stoneStep");
        return false;
    }

    private static bool EmergencyPrefix()
    {
        var player=Game1.player;
        return player==null||!IsManaged(player.CursorSlotItem)||TryReturnCursor(player);
    }
    private static bool KeyPrefix(Keys key)
    {
        if(key!=Keys.Delete)return true;
        var player=Game1.player;
        if(player==null||!IsManaged(player.CursorSlotItem))return true;
        TrashCursor(player);
        return false;
    }

    // 原版垃圾桶回收金钱与音效只在遗传销毁成功后执行；源 Item 已从游标移除。
    private static bool TrashCursor(Farmer player)
    {
        if(!Context.IsMainPlayer||player.CursorSlotItem is not Item item||
            !IsManaged(item)||!item.canBeTrashed()||
            consume?.Invoke(player,SmapiItemContainer.CursorIndex,item,item.Stack,"trash")!=true)return false;
        try{Utility.trashItem(item);return true;}
        catch{blockUncertainMove?.Invoke();return false;}
    }

    private static bool LeftPrefix(InventoryPage __instance,int x,int y,bool playSound)
        =>Handle(__instance,x,y,playSound,false);
    private static bool RightPrefix(InventoryPage __instance,int x,int y,bool playSound)
        =>Handle(__instance,x,y,playSound,true);

    private static bool Handle(InventoryPage page,int x,int y,bool playSound,bool right)
    {
        var player=Game1.player;
        if(player==null)return true;
        int index=page.inventory.getInventoryPositionOfClick(x,y);
        bool valid=index>=0&&index<player.Items.Count;
        var slot=valid?player.Items[index]:null;
        var cursor=player.CursorSlotItem;
        if(HostStackDiagnostics.Enabled)
        {
            string slotDiag=HostStackDiagnostics.DescribeItem(slot);
            string cursorDiag=HostStackDiagnostics.DescribeItem(cursor);
            HostStackDiagnostics.Trace("handle-entry:"+index+":"+slotDiag.GetHashCode()+"_"+cursorDiag.GetHashCode(),
                $"Handle entry right={right} x={x} y={y} index={index} valid={valid} "+
                $"managedSlot={IsManaged(slot)} managedCursor={IsManaged(cursor)} "+
                $"slot=[{slotDiag}] cursor=[{cursorDiag}]");
        }
        if(!IsManaged(slot)&&!IsManaged(cursor))return true;
        HostStackDiagnostics.Trace("handle:"+index+":"+(IsManaged(slot)?"s":"-")+(IsManaged(cursor)?"c":"-")+":"+right,
            $"Handle right={right} index={index} valid={valid} slot=[{HostStackDiagnostics.DescribeItem(slot)}] "+
            $"cursor=[{HostStackDiagnostics.DescribeItem(cursor)}]");
        if(!Context.IsMainPlayer)return false;
        if(!valid)
        {
            HostStackDiagnostics.Trace("handle-invalid:"+index,"Handle rejected: inventory click index invalid/outside slots.");
            if(!right&&IsManaged(cursor)&&cursor!=null&&cursor.canBeTrashed())
            {
                if(page.trashCan.containsPoint(x,y))TrashCursor(player);
                else if(!page.isWithinBounds(x,y)&&drop?.Invoke(player)==true&&playSound)
                    Game1.playSound("throwDownITem");
            }
            return false;
        }
        bool ok=false;
        if(right)
        {
            if(IsManaged(slot)&&slot!=null)
            {
                int quantity=Game1.oldKBState.IsKeyDown(Keys.LeftShift)?slot.Stack/2+slot.Stack%2:1;
                if(cursor==null)
                    ok=quantity==slot.Stack?TryMoveCursor(player,index):
                        batch?.Invoke(player,index,SmapiItemContainer.CursorIndex,quantity,true)==true;
                else if(IsManaged(cursor))
                {
                    quantity=Math.Min(quantity,cursor.maximumStackSize()-cursor.Stack);
                    if(quantity>0)ok=batch?.Invoke(player,index,SmapiItemContainer.CursorIndex,quantity,false)==true;
                }
            }
            if(!ok)HostStackDiagnostics.Trace("right-rejected:"+index,
                "Right-click managed batch/split returned false (see Host transfer rejection log).");
        }
        else if(IsManaged(cursor)&&IsManaged(slot)&&cursor!=null&&slot!=null)
        {
            bool compatible=VanillaCompatible(slot,cursor);
            int quantity=Math.Min(cursor.Stack,slot.maximumStackSize()-slot.Stack);
            HostStackDiagnostics.Trace("merge-branch:"+(compatible?"compat":"incompat")+":"+quantity+":"+
                    HostStackDiagnostics.DescribeItem(slot).GetHashCode()+"_"+HostStackDiagnostics.DescribeItem(cursor).GetHashCode(),
                $"Merge branch nativeCanStackWith={compatible} quantity={quantity} "+
                $"slotMaxStack={slot.maximumStackSize()} cursorMaxStack={cursor.maximumStackSize()} "+
                $"slotStableFp={SmapiItemFingerprint.Compute(slot,true)} "+
                $"cursorStableFp={SmapiItemFingerprint.Compute(cursor,true)}");
            if(!compatible)
            {
                // 兼容由原生 Item.canStackWith 判定；以下诊断记录稳定指纹/实际玩法属性/绑定解析，
                // 以便实机区分原版字段差异与材料/家系差异。
                HostStackDiagnostics.Trace("merge-incompat-detail:"+HostStackDiagnostics.DescribeItem(slot)+
                    HostStackDiagnostics.DescribeItem(cursor),
                    "Native canStackWith rejected pair: "+HostStackDiagnostics.DescribePair(slot,cursor,null,null,null,null));
                ok=TryMoveCursor(player,index);
            }
            else if(quantity>0)
            {
                ok=batch?.Invoke(player,SmapiItemContainer.CursorIndex,index,quantity,false)==true;
                if(!ok)HostStackDiagnostics.Trace("merge-batch-rejected:"+index,
                    "Host merge batch returned false (see Host transfer rejection log).");
            }
            else
            {
                HostStackDiagnostics.Trace("merge-zero-quantity:"+index,
                    $"Merge quantity is zero: cursor.Stack={cursor.Stack} slot.Stack={slot.Stack} slotMax={slot.maximumStackSize()}.");
            }
        }
        else
        {
            ok=TryMoveCursor(player,index);
            if(!ok)HostStackDiagnostics.Trace("cursor-move-rejected:"+index,
                "Cursor move/swap rejected (see CanMoveManagedCursor / joint inventory scan logs).");
        }
        if(playSound&&ok)Game1.playSound("stoneStep");
        return false;
    }

    // 整批换位仅改变位置，保留原 Item 实例和身份。逆序补偿共用既有精确状态写入。
    private static bool TryMoveCursor(Farmer player,int index)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            index<0||index>=player.Items.Count||canMove?.Invoke(player,index)!=true)return false;
        var slot=player.Items[index];var cursor=player.CursorSlotItem;
        if(ReferenceEquals(slot,cursor)||slot!=null&&cursor!=null&&ReferenceEquals(slot.modData,cursor.modData))
            return false;
        bool Available()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&index>=0&&index<player.Items.Count;
        (Item? Slot,Item? Cursor) Read()=> (player.Items[index],player.CursorSlotItem);
        var before=(Slot:slot,Cursor:cursor);
        var first=(Slot:(Item?)null,Cursor:cursor);
        var second=(Slot:(Item?)null,Cursor:slot);
        var after=(Slot:cursor,Cursor:slot);
        var mutations=new List<HostSlotMutation>();
        if(before!=first)mutations.Add(HostSlotMutationBatch.CreateStateMutation(Available,Read,
            state=>player.Items[index]=state.Slot,before,first));
        if(first!=second)mutations.Add(HostSlotMutationBatch.CreateStateMutation(Available,Read,
            state=>player.CursorSlotItem=state.Cursor,first,second));
        if(second!=after)mutations.Add(HostSlotMutationBatch.CreateStateMutation(Available,Read,
            state=>player.Items[index]=state.Slot,second,after));
        var status=HostSlotMutationBatch.Apply(mutations);
        if(status==PlayerSlotWriteStatus.RecoveryRequired)blockUncertainMove?.Invoke();
        if(status!=PlayerSlotWriteStatus.Applied)return false;
        if(index==player.CurrentToolIndex)
        {
            try
            {
                slot?.actionWhenStopBeingHeld(player);
                cursor?.actionWhenBeingHeld(player);
            }
            catch{blockUncertainMove?.Invoke();return false;}
        }
        return true;
    }

    internal static bool TryReturnCursor(Farmer player)
    {
        if(!IsManaged(player.CursorSlotItem))return true;
        for(int i=0;i<player.Items.Count;i++)
            if(player.Items[i]==null)return TryMoveCursor(player,i);
        return false;
    }
}
