using HarmonyLib;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Host;

/// <summary>右键在商店游标上累积的原版种子购买；钱款与库存仍由原版逐次收取，入包时一次提交遗传绑定。</summary>
internal sealed class PendingShopSeedGesture
{
    internal PendingShopSeedGesture(ShopMenu shop,Item heldItem,ISalable offer,
        ItemStockInformation stock,int itemStackPerSet,int maxStackSize)
    {
        Shop=shop;HeldItem=heldItem;OfferItem=offer;StockInfo=stock;
        QualifiedItemId=offer.QualifiedItemId;
        Category=offer is StardewValley.Object obj?obj.Category:0;
        ItemStackPerSet=itemStackPerSet;MaxStackSize=maxStackSize;
        UnitPrice=stock.Price;
    }
    internal ShopMenu Shop {get;}
    internal Item HeldItem {get;}
    internal ISalable OfferItem {get;}
    internal ItemStockInformation StockInfo {get;}
    internal string QualifiedItemId {get;}
    internal int Category {get;}
    internal int ItemStackPerSet {get;}
    internal int MaxStackSize {get;}
    internal int UnitPrice {get;}
    internal long TotalCost {get;set;}
}

internal static class SmapiShopSeedGestureHook
{
    private sealed class RightClickCall
    {
        internal RightClickCall(ShopMenu shop,PendingShopSeedGesture? pending,ISalable? offer,
            ItemStockInformation? stock)
        {Shop=shop;Pending=pending;Offer=offer;Stock=stock;}
        internal ShopMenu Shop {get;}
        internal PendingShopSeedGesture? Pending {get;}
        internal ISalable? Offer {get;}
        internal ItemStockInformation? Stock {get;}
        internal int MoneyBefore {get;set;}
        internal int OfferStack {get;set;}
        internal int OfferMaxStack {get;set;}
        internal bool AllowVanilla {get;set;}
    }

    private static readonly Dictionary<ShopMenu,PendingShopSeedGesture> pending=
        new(ReferenceEqualityComparer.Instance);
    [ThreadStatic] private static RightClickCall? rightClick;
    private static Func<ShopMenu,ISalable,bool>? isTakeoverOffer;
    private static Func<PendingShopSeedGesture,bool>? finalizeGesture;
    private static Action<string>? log;

    internal static void Install(Harmony harmony,Func<ShopMenu,ISalable,bool> isOffer,
        Func<PendingShopSeedGesture,bool> finalize,Action<string>? logMessage=null)
    {
        isTakeoverOffer=isOffer??throw new ArgumentNullException(nameof(isOffer));
        finalizeGesture=finalize??throw new ArgumentNullException(nameof(finalize));
        log=logMessage;
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ShopMenu),nameof(ShopMenu.receiveRightClick),
                new[]{typeof(int),typeof(int),typeof(bool)}),
            prefix:new HarmonyMethod(typeof(SmapiShopSeedGestureHook),nameof(RightClickPrefix)),
            postfix:new HarmonyMethod(typeof(SmapiShopSeedGestureHook),nameof(RightClickPostfix)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ShopMenu),nameof(ShopMenu.receiveLeftClick),
                new[]{typeof(int),typeof(int),typeof(bool)}),
            prefix:new HarmonyMethod(typeof(SmapiShopSeedGestureHook),nameof(LeftClickPrefix)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ShopMenu),nameof(ShopMenu.receiveKeyPress),
                new[]{typeof(Keys)}),
            prefix:new HarmonyMethod(typeof(SmapiShopSeedGestureHook),nameof(KeyPressPrefix)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(ShopMenu),nameof(ShopMenu.emergencyShutDown)),
            prefix:new HarmonyMethod(typeof(SmapiShopSeedGestureHook),nameof(EmergencyPrefix)));
    }

    /// <summary>该右键调用只允许原版处理；不是商店手势时返回 false，保持其他接管路径不变。</summary>
    internal static bool ShouldAllowVanillaPurchase(ShopMenu shop,ISalable item,ISalable heldItem)
    {
        var call=rightClick;
        if(call==null||!ReferenceEquals(call.Shop,shop)||!call.AllowVanilla||item is not Item offer||
            SmapiBatchHook.IsManaged(offer))return false;
        if(call.Pending!=null)
            return pending.TryGetValue(shop,out var current)&&ReferenceEquals(current,call.Pending)&&
                ReferenceEquals(heldItem,current.HeldItem);
        return heldItem==null&&ReferenceEquals(item,call.Offer);
    }

    internal static bool TryFinalizeBeforeClose(ShopMenu shop)
    {
        if(!pending.TryGetValue(shop,out var state))return true;
        if(!ReferenceEquals(shop.heldItem,state.HeldItem)){pending.Remove(shop);return true;}
        return Finalize(shop,state);
    }

    internal static void Reset()
    {
        pending.Clear();
        rightClick=null;
    }

    internal static bool TryFinalizeForSave()
    {
        foreach(var pair in pending.ToArray())
        {
            if(!ReferenceEquals(pair.Key.heldItem,pair.Value.HeldItem)||!Finalize(pair.Key,pair.Value))
                return false;
        }
        return true;
    }

    private static bool Finalize(ShopMenu shop,PendingShopSeedGesture state)
    {
        bool success=false;
        try{success=finalizeGesture?.Invoke(state)==true;}
        catch(Exception ex)
        {
            // 调用方会记录错误并保留游标；不能让一次可重试的拒绝丢掉已由原版收取的商品。
            ModEntryLog(ex);
        }
        if(!success)return false;
        pending.Remove(shop);
        if(ReferenceEquals(shop.heldItem,state.HeldItem))shop.heldItem=null;
        return true;
    }

    private static void ModEntryLog(Exception ex)
    {
        string message=$"Shop seed gesture hook failed: {ex.GetType().Name}: {ex.Message}";
        if(log!=null)log(message);
        else System.Diagnostics.Trace.WriteLine(message);
    }

    private static bool RightClickPrefix(ShopMenu __instance,int x,int y,
        out RightClickCall? __state)
    {
        __state=null;
        rightClick=null;
        if(!Context.IsWorldReady||!Context.IsMainPlayer||Game1.player==null)return true;
        if(pending.TryGetValue(__instance,out var state))
        {
            if(!ReferenceEquals(__instance.heldItem,state.HeldItem))
            {
                pending.Remove(__instance);
                return true;
            }
            if(__instance.inventory.isWithinBounds(x,y))
            {
                Finalize(__instance,state);
                return false;
            }
            var existing=new RightClickCall(__instance,state,null,state.StockInfo)
            {
                MoneyBefore=Game1.player.Money,AllowVanilla=true
            };
            rightClick=existing;
            __state=existing;
            return true;
        }
        if(__instance.heldItem!=null||Game1.options.SnappyMenus||
            !TryGetSaleItem(__instance,x,y,out _,out var offer)||offer is not Item sale||
            sale is StardewValley.Objects.ColoredObject||!__instance.itemPriceAndStock.TryGetValue(offer,out var stock))
            return true;
        bool takeover=false;
        try{takeover=isTakeoverOffer?.Invoke(__instance,offer)==true;}
        catch(Exception ex){ModEntryLog(ex);}
        if(!takeover)return true;
        var call=new RightClickCall(__instance,null,offer,stock)
        {
            MoneyBefore=Game1.player.Money,OfferStack=offer.Stack,
            OfferMaxStack=offer.maximumStackSize(),AllowVanilla=true
        };
        rightClick=call;
        __state=call;
        return true;
    }

    private static void RightClickPostfix(ShopMenu __instance,RightClickCall? __state)
    {
        var call=__state??rightClick;
        rightClick=null;
        if(call==null||!call.AllowVanilla||__instance==null||Game1.player==null)return;
        long spent=(long)call.MoneyBefore-Game1.player.Money;
        if(spent<0)return;
        if(call.Pending!=null)
        {
            if(pending.TryGetValue(__instance,out var state)&&ReferenceEquals(state,call.Pending)&&
                ReferenceEquals(__instance.heldItem,state.HeldItem))
                state.TotalCost=Math.Max(0,state.TotalCost)+spent;
            return;
        }
        if(pending.ContainsKey(__instance)||__instance.heldItem is not Item held||
            call.Offer==null||call.Stock==null||SmapiBatchHook.IsManaged(held)||held.Stack<=0||
            held.QualifiedItemId!=call.Offer.QualifiedItemId)
            return;
        var created=new PendingShopSeedGesture(__instance,held,call.Offer,call.Stock,
            Math.Max(1,call.OfferStack),Math.Max(1,call.OfferMaxStack)){TotalCost=spent};
        pending[__instance]=created;
    }

    private static bool LeftClickPrefix(ShopMenu __instance,int x,int y)
    {
        if(!pending.TryGetValue(__instance,out var state))return true;
        if(!ReferenceEquals(__instance.heldItem,state.HeldItem))
        {
            pending.Remove(__instance);
            return true;
        }
        if(__instance.inventory.isWithinBounds(x,y))
        {
            Finalize(__instance,state);
            return false;
        }
        if(TryGetSaleItem(__instance,x,y,out _,out _))
        {
            Game1.playSound("cancel");
            return false;
        }
        if(__instance.upperRightCloseButton?.containsPoint(x,y)==true)
            return Finalize(__instance,state);
        return true;
    }

    private static bool KeyPressPrefix(ShopMenu __instance,Keys key)
    {
        if(!pending.TryGetValue(__instance,out var state)||
            !Game1.options.doesInputListContain(Game1.options.menuButton,key))return true;
        if(!ReferenceEquals(__instance.heldItem,state.HeldItem))
        {
            pending.Remove(__instance);
            return true;
        }
        if(Finalize(__instance,state))return false;
        // 结算失败时退回原版收集/掉落未绑定游标物品，避免 Esc 被永久吞掉。
        pending.Remove(__instance);
        return true;
    }

    private static bool EmergencyPrefix(ShopMenu __instance)
    {
        if(!pending.TryGetValue(__instance,out var state))return true;
        if(!ReferenceEquals(__instance.heldItem,state.HeldItem))
        {
            pending.Remove(__instance);
            return true;
        }
        return Finalize(__instance,state);
    }

    private static bool TryGetSaleItem(ShopMenu shop,int x,int y,out int index,out ISalable? item)
    {
        index=-1;item=null;
        for(int i=0;i<shop.forSaleButtons.Count;i++)
        {
            if(!shop.forSaleButtons[i].containsPoint(x,y))continue;
            int candidate=shop.currentItemIndex+i;
            if(candidate<0||candidate>=shop.forSale.Count)return false;
            index=candidate;item=shop.forSale[candidate];return true;
        }
        return false;
    }
}
