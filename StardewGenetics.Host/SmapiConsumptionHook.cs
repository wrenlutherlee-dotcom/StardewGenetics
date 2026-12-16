using HarmonyLib;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Locations;
using StardewValley.Buildings;
using Object=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>对明确的原版消费入口兑现同一主机联合事务；不从库存缺失推断消费。</summary>
internal static class SmapiConsumptionHook
{
    private static Func<Farmer,int,Item,int,string,bool>? consume;
    private static Action? block;
    [ThreadStatic] private static GiftScope? gift;
    [ThreadStatic] private static SaleScope? sale;

    private sealed class GiftScope
    {
        internal GiftScope(NPC npc,Farmer player,Item item,int index,GiftScope? previous)
        {Npc=npc;Player=player;Item=item;Index=index;Quantity=item.Stack;Previous=previous;}
        internal NPC Npc {get;}
        internal Farmer Player {get;}
        internal Item Item {get;}
        internal int Index {get;}
        internal int Quantity {get;}
        internal GiftScope? Previous {get;}
        internal bool Committed;
        internal bool ReductionSkipped;
    }
    private sealed class SaleScope
    {
        internal SaleScope(ShopMenu shop,SaleScope? previous){Shop=shop;Previous=previous;}
        internal ShopMenu Shop {get;}
        internal SaleScope? Previous {get;}
        internal bool Committed;
    }
    private sealed class GiftRejectedException : Exception {}

    internal static void Install(Harmony harmony,Func<Farmer,int,Item,int,string,bool> execute,Action onUncertain)
    {
        consume=execute??throw new ArgumentNullException(nameof(execute));
        block=onUncertain??throw new ArgumentNullException(nameof(onUncertain));
        void Patch(Type type,string name,Type[] args,string prefix,string? finalizer=null)
        {
            var target=AccessTools.Method(type,name,args)??throw new InvalidOperationException(
                $"Vanilla consumption method unavailable: {type.Name}.{name}");
            harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiConsumptionHook),prefix),
                finalizer:finalizer==null?null:new HarmonyMethod(typeof(SmapiConsumptionHook),finalizer));
        }
        // 出货箱尚无结算事务，原版建筑的快捷出货不经过 InventoryMenu。
        Patch(typeof(Farm),nameof(Farm.shipItem),new[]{typeof(Item),typeof(Farmer)},nameof(ShippingItemPrefix));
        Patch(typeof(ShippingBin),"shipItem",new[]{typeof(Item),typeof(Farmer)},nameof(ShippingItemPrefix));
        Patch(typeof(ShippingBin),nameof(ShippingBin.leftClicked),Type.EmptyTypes,nameof(ShippingShortcutPrefix));
        Patch(typeof(Farmer),nameof(Farmer.eatHeldObject),Type.EmptyTypes,nameof(EatPrefix));
        Patch(typeof(NPC),nameof(NPC.tryToReceiveActiveObject),new[]{typeof(Farmer),typeof(bool)},
            nameof(GiftAttemptPrefix),nameof(GiftAttemptFinalizer));
        Patch(typeof(NPC),nameof(NPC.receiveGift),
            new[]{typeof(Object),typeof(Farmer),typeof(bool),typeof(float),typeof(bool)},nameof(GiftPrefix));
        Patch(typeof(Farmer),nameof(Farmer.reduceActiveItemByOne),Type.EmptyTypes,nameof(ReducePrefix));
        Patch(typeof(ShopMenu),nameof(ShopMenu.receiveLeftClick),new[]{typeof(int),typeof(int),typeof(bool)},
            nameof(SalePrefix),nameof(SaleFinalizer));
        Patch(typeof(ShopMenu),nameof(ShopMenu.receiveRightClick),new[]{typeof(int),typeof(int),typeof(bool)},
            nameof(SalePrefix),nameof(SaleFinalizer));
    }

    private static bool ShippingItemPrefix(Item i)=>!SmapiBatchHook.IsManaged(i);

    private static bool ShippingShortcutPrefix(ref bool __result)
    {
        if(!SmapiBatchHook.IsManaged(Game1.player?.ActiveObject))return true;
        __result=false;
        return false;
    }

    private static bool Host(Farmer player)=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player);
    private static bool ExactSource(Farmer player,int index,Item item)
        =>Host(player)&&index>=0&&index<player.Items.Count&&ReferenceEquals(player.Items[index],item);
    // 原版效果对象不是可重新投入库存的遗传材料；保留品质、颜色和其余数据。
    private static Item? Payload(Item item,int quantity)
    {
        if(!SmapiGeneticItemFactory.SupportsBatchItem(item)||quantity<=0||quantity>item.Stack)return null;
        int oldQuantity=item.Stack;
        string original=SmapiItemFingerprint.Compute(item);
        string stable=SmapiItemFingerprint.Compute(item,true);
        var copy=item.getOne();
        if(copy==null||ReferenceEquals(copy,item)||copy.GetType()!=item.GetType()||
            ReferenceEquals(copy.modData,item.modData)||SmapiItemFingerprint.Compute(copy,true)!=stable)
            return null;
        copy.Stack=quantity;
        copy.modData.Remove(SmapiMaterialBinding.Key);
        return copy.Stack==quantity&&SmapiItemFingerprint.Compute(copy,true)==stable&&
            item.Stack==oldQuantity&&SmapiItemFingerprint.Compute(item)==original?copy:null;
    }

    private static bool EatPrefix(Farmer __instance)
    {
        if(__instance.ActiveObject is not Object item||!SmapiBatchHook.IsManaged(item))return true;
        int index=__instance.CurrentToolIndex;
        if(!ExactSource(__instance,index,item)||Game1.fadeToBlack||__instance.isEating)return false;
        bool drink=Game1.objectData.TryGetValue(item.ItemId,out var data)&&data.IsDrink;
        if((!drink&&item.Edibility==-300)||item.QualifiedItemId=="(O)434")return false;
        if(__instance.hasBuff(drink?"7":"6"))
        {
            Game1.addHUDMessage(new HUDMessage(Game1.content.LoadString(drink
                ?"Strings\\StringsFromCSFiles:Game1.cs.2898":"Strings\\StringsFromCSFiles:Game1.cs.2899")));
            return false;
        }
        try
        {
            if(Payload(item,1) is not Object food||
                consume?.Invoke(__instance,index,item,1,"food")!=true)return false;
            // 原版 eatHeldObject 在开始动画后扣一件；这里已完成精确扣料，避免重复消费。
            __instance.eatObject(food);
            if(!__instance.isEating)block?.Invoke();
            else __instance.CanMove=false;
        }
        catch{block?.Invoke();}
        return false;
    }

    private static bool GiftAttemptPrefix(NPC __instance,Farmer who,bool probe,ref bool __result,
        out GiftScope? __state)
    {
        __state=null;
        if(probe||who.ActiveObject is not Object item||!SmapiBatchHook.IsManaged(item))return true;
        int index=who.CurrentToolIndex;
        if(!ExactSource(who,index,item)||gift!=null){__result=false;return false;}
        __state=new GiftScope(__instance,who,item,index,gift);
        gift=__state;
        return true;
    }

    private static bool GiftPrefix(NPC __instance,ref Object o,Farmer giver)
    {
        var scope=gift;
        if(scope==null||!ReferenceEquals(scope.Npc,__instance)||!ReferenceEquals(scope.Player,giver))
            return true;
        // 只有原版已通过拒绝、礼物次数等检查并真实调用 receiveGift 时才提交。
        if(scope.Committed||!ReferenceEquals(scope.Item,o)||!ExactSource(giver,scope.Index,o)||
            !__instance.CanReceiveGifts()||Payload(o,1) is not Object payload||
            consume?.Invoke(giver,scope.Index,o,1,"gift")!=true)
            throw new GiftRejectedException();
        scope.Committed=true;
        o=payload;
        return true;
    }

    private static bool ReducePrefix(Farmer __instance)
    {
        var scope=gift;
        if(scope==null||!ReferenceEquals(scope.Player,__instance))return true;
        if(scope.Committed&&!scope.ReductionSkipped)
        {
            scope.ReductionSkipped=true;
            if(scope.Quantity==1)__instance.showNotCarrying();
            return false;
        }
        // 特殊订单/任务交付不是普通送礼入口；拒绝不明确的扣料。
        block?.Invoke();
        throw new GiftRejectedException();
    }

    private static Exception? GiftAttemptFinalizer(Exception? __exception,GiftScope? __state,ref bool __result)
    {
        if(__state==null)return __exception;
        gift=__state.Previous;
        if(__state.Committed)
        {
            if(__exception!=null||!__state.ReductionSkipped)block?.Invoke();
        }
        else if(!ExactSource(__state.Player,__state.Index,__state.Item)||__state.Item.Stack!=__state.Quantity)
            block?.Invoke();
        if(__exception is GiftRejectedException)
        {
            __result=false;
            return null;
        }
        return __exception;
    }

    private static void SalePrefix(ShopMenu __instance,out SaleScope __state)
    {
        __state=new SaleScope(__instance,sale);
        sale=__state;
    }
    private static Exception? SaleFinalizer(Exception? __exception,SaleScope? __state)
    {
        if(__state!=null)
        {
            sale=__state.Previous;
            if(__exception!=null&&__state.Committed)block?.Invoke();
        }
        return __exception;
    }

    // 普通商店允许回购，且可能保留次日转售库存。两者属于转移而非终止；
    // 在这些物品拥有权威库存适配之前，不能清除遗传绑定或重新抽取基因型。
    internal static bool TryHandleShopSale(InventoryMenu menu,int x,int y,Item? held,bool right,ref Item? result)
    {
        var scope=sale;
        if(scope==null||!ReferenceEquals(scope.Shop.inventory,menu)||
            menu.getItemAt(x,y) is not Item item||!SmapiBatchHook.IsManaged(item))return false;
        result=held;
        var shop=scope.Shop;
        var player=Game1.player;
        int index=menu.getInventoryPositionOfClick(x,y);
        if(held!=null||scope.Committed||!ExactSource(player,index,item)||
            !ReferenceEquals(menu.actualInventory,player.Items)||shop.heldItem!=null||shop.readOnly||
            shop.safetyTimer>0||shop.onSell!=null||shop.currency!=0||shop.CanBuyback()||
            !shop.highlightItemToSell(item)||
            (item is Object obj&&obj.Edibility!=-300&&Game1.currentLocation is ShopLocation))return true;
        int quantity=right?(Game1.oldKBState.IsKeyDown(Keys.LeftShift)?item.Stack/2+item.Stack%2:1):item.Stack;
        try
        {
            var payload=Payload(item,quantity);
            if(payload==null||consume?.Invoke(player,index,item,quantity,"sale")!=true)return true;
            scope.Committed=true;
            result=payload;
        }
        catch{block?.Invoke();}
        return true;
    }
}
