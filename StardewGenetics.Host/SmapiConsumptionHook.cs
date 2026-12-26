using HarmonyLib;
using Microsoft.Xna.Framework.Input;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Locations;
using StardewValley.Buildings;
using StardewValley.Util;
using StardewValley.GameData.Shops;
using StardewValley.Inventories;
using StardewValley.Quests;
using Microsoft.Xna.Framework;
using Object=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>对明确的原版消费入口兑现同一主机联合事务；不从库存缺失推断消费。</summary>
internal static class SmapiConsumptionHook
{
    private static Func<Farmer,int,Item,int,string,bool>? consume;
    private static Action? block;
    private static Action<string>? report;
    private static Func<SmapiPhysicalItemSlot,SmapiPhysicalItemSlot,int,HostSlotMutation?,bool>? transfer;
    private static Func<SmapiPhysicalItemSlot,Item,int,string,Item?,HostSlotMutation?,bool>? retire;
    private static Func<Farmer,Item,int,bool,bool>? shippingMove;
    private static Func<bool>? settle;
    private static Func<ShopMenu,ISalable,ISalable,ItemStockInformation,int,HostShopSeedTakeoverResult?>? shopSeedPurchase;
    private static Func<Item,bool>? returnedDonationWithdrawal;
    private static readonly Dictionary<ShopMenu,SmapiContainerDiscovery.Stock> buybacks=new(ReferenceEqualityComparer.Instance);
    [ThreadStatic] private static GiftScope? gift;
    [ThreadStatic] private static SaleScope? sale;
    [ThreadStatic] private static QuestDeliveryScope? questDelivery;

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
        internal bool Rejected;
    }
    private sealed class SaleScope
    {
        internal SaleScope(ShopMenu shop,SaleScope? previous){Shop=shop;Previous=previous;}
        internal ShopMenu Shop {get;}
        internal SaleScope? Previous {get;}
        internal bool Committed;
    }
    private sealed class QuestDeliveryScope
    {
        internal QuestDeliveryScope(Farmer player,Item item,int quantity,QuestDeliveryScope? previous)
        {Player=player;Item=item;Quantity=quantity;Previous=previous;}
        internal Farmer Player {get;}
        internal Item Item {get;}
        internal int Quantity {get;}
        internal QuestDeliveryScope? Previous {get;}
        internal bool ReductionSkipped;
    }
    private sealed class GiftRejectedException : Exception {}

    internal static void Install(Harmony harmony,Func<Farmer,int,Item,int,string,bool> execute,Action onUncertain,
        Func<SmapiPhysicalItemSlot,SmapiPhysicalItemSlot,int,HostSlotMutation?,bool> executeTransfer,
        Func<SmapiPhysicalItemSlot,Item,int,string,Item?,HostSlotMutation?,bool> executeRetirement,
        Func<Farmer,Item,int,bool,bool> executeShipping,Func<bool> settleBeforeNight,
        Func<ShopMenu,ISalable,ISalable,ItemStockInformation,int,HostShopSeedTakeoverResult?>? executeShopSeedPurchase=null,
        Func<Item,bool>? validateReturnedDonationWithdrawal=null,Action<string>? reportFailure=null)
    {
        consume=execute??throw new ArgumentNullException(nameof(execute));
        block=onUncertain??throw new ArgumentNullException(nameof(onUncertain));
        report=reportFailure;
        transfer=executeTransfer;retire=executeRetirement;shippingMove=executeShipping;settle=settleBeforeNight;
        shopSeedPurchase=executeShopSeedPurchase;
        returnedDonationWithdrawal=validateReturnedDonationWithdrawal;
        void Patch(Type type,string name,Type[] args,string prefix,string? finalizer=null)
        {
            var target=SmapiHarmonyTargets.Declared(type,name,args);
            harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiConsumptionHook),prefix),
                finalizer:finalizer==null?null:new HarmonyMethod(typeof(SmapiConsumptionHook),finalizer));
        }
        // 建筑快捷出货不经过 InventoryMenu，夜间处理开始前完成精确结算。
        Patch(typeof(Farm),nameof(Farm.shipItem),new[]{typeof(Item),typeof(Farmer)},nameof(FarmShippingPrefix));
        Patch(typeof(ShippingBin),"shipItem",new[]{typeof(Item),typeof(Farmer)},nameof(BuildingShippingPrefix));
        Patch(typeof(ShippingBin),nameof(ShippingBin.leftClicked),Type.EmptyTypes,nameof(ShippingShortcutPrefix));
        Patch(typeof(Game1),nameof(Game1.newDayAfterFade),new[]{typeof(Action)},nameof(NightPrefix));
        Patch(typeof(SynchronizedShopStock),nameof(SynchronizedShopStock.UpdateLocalStockWithSyncedQuanitities),
            new[]{typeof(string),typeof(Dictionary<ISalable,ItemStockInformation> )},nameof(ResaleStockPrefix));
        Patch(typeof(ShopMenu),"tryToPurchaseItem",
            new[]{typeof(ISalable),typeof(ISalable),typeof(int),typeof(int),typeof(int)},nameof(PurchasePrefix));
        // 1.6.15 的 ShopMenu 不重写 cleanupBeforeExit；必须显式补丁基类声明，
        // 并在前缀中按实例类型与运行时状态限定为当前受跟踪的营业菜单。
        var cleanup=SmapiHarmonyTargets.Declared(typeof(IClickableMenu),"cleanupBeforeExit",Type.EmptyTypes);
        harmony.Patch(cleanup,prefix:new HarmonyMethod(typeof(SmapiConsumptionHook),nameof(CleanupBeforeExitPrefix)));
        Patch(typeof(ShopMenu),nameof(ShopMenu.emergencyShutDown),Type.EmptyTypes,nameof(CloseShopPrefix));
        Patch(typeof(ShopLocation),nameof(ShopLocation.DayUpdate),new[]{typeof(int)},
            nameof(ShopDayPrefix),nameof(ShopDayFinalizer));
        Patch(typeof(Farmer),nameof(Farmer.eatHeldObject),Type.EmptyTypes,nameof(EatPrefix));
        // 玩家间礼物使用原版网络克隆提案，必须等主机权威网络入口接管后才能允许绑定物品。
        Patch(typeof(Farmer),nameof(Farmer.checkAction),new[]{typeof(Farmer),typeof(GameLocation)},nameof(PlayerGiftPrefix));
        Patch(typeof(NPC),nameof(NPC.tryToReceiveActiveObject),new[]{typeof(Farmer),typeof(bool)},
            nameof(GiftAttemptPrefix),nameof(GiftAttemptFinalizer));
        Patch(typeof(NPC),nameof(NPC.receiveGift),
            new[]{typeof(Object),typeof(Farmer),typeof(bool),typeof(float),typeof(bool)},nameof(GiftPrefix));
        Patch(typeof(Farmer),nameof(Farmer.reduceActiveItemByOne),Type.EmptyTypes,nameof(ReducePrefix));
        var delivery=SmapiHarmonyTargets.Declared(typeof(ItemDeliveryQuest),nameof(ItemDeliveryQuest.OnItemOfferedToNpc),
            new[]{typeof(NPC),typeof(Item),typeof(bool)});
        harmony.Patch(delivery,
            prefix:new HarmonyMethod(typeof(SmapiConsumptionHook),nameof(QuestDeliveryPrefix)),
            finalizer:new HarmonyMethod(typeof(SmapiConsumptionHook),nameof(QuestDeliveryFinalizer)));
        Patch(typeof(Inventory),nameof(Inventory.Reduce),new[]{typeof(Item),typeof(int),typeof(bool)},
            nameof(QuestDeliveryReducePrefix));
        Patch(typeof(ShopMenu),nameof(ShopMenu.receiveLeftClick),new[]{typeof(int),typeof(int),typeof(bool)},
            nameof(SalePrefix),nameof(SaleFinalizer));
        Patch(typeof(ShopMenu),nameof(ShopMenu.receiveRightClick),new[]{typeof(int),typeof(int),typeof(bool)},
            nameof(SalePrefix),nameof(SaleFinalizer));
    }

    private static bool FarmShippingPrefix(Farm __instance,Item i,Farmer who)
    {
        if(!SmapiBatchHook.IsManaged(i))return true;
        if(ReferenceEquals(__instance,Game1.getFarm()))shippingMove?.Invoke(who,i,i.Stack,false);
        return false;
    }

    private static bool BuildingShippingPrefix(Item i,Farmer who,Farm ___farm)
    {
        if(!SmapiBatchHook.IsManaged(i))return true;
        if(ReferenceEquals(___farm,Game1.getFarm()))shippingMove?.Invoke(who,i,i.Stack,false);
        return false;
    }

    private static bool ShippingShortcutPrefix(ShippingBin __instance,Farm ___farm,ref bool __result)
    {
        var player=Game1.player;
        if(player?.ActiveObject is not Object item||!SmapiBatchHook.IsManaged(item))return true;
        __result=ReferenceEquals(___farm,Game1.getFarm())&&ReferenceEquals(player.currentLocation,___farm)&&
            Vector2.Distance(player.Tile,new Vector2(__instance.tileX.Value+0.5f,__instance.tileY.Value))<=2f&&
            shippingMove?.Invoke(player,item,item.Stack,false)==true;
        return false;
    }

    private static bool NightPrefix()
    {
        if(!Context.IsMainPlayer)return true;
        if(settle?.Invoke()==true)return true;
        block?.Invoke();
        throw new InvalidOperationException("Genetic shipping settlement not verified; reload the last valid save.");
    }

    private static bool PlayerGiftPrefix(Farmer who,ref bool __result)
    {
        if(!SmapiBatchHook.IsManaged(who.ActiveObject))return true;
        __result=false;
        return false;
    }

    private static bool Host(Farmer player)=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player);
    private static bool ExactSource(Farmer player,int index,Item item)
        =>Host(player)&&index>=0&&index<player.Items.Count&&ReferenceEquals(player.Items[index],item);
    // 原版效果对象不是可重新投入库存的遗传材料；保留品质、颜色和其余数据。
    internal static Item? Payload(Item item,int quantity)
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

    // 普通物品交付任务由 Host 精确提交消耗，再让原版仅完成对话、好感与任务状态。
    private static bool QuestDeliveryPrefix(ItemDeliveryQuest __instance,NPC npc,Item item,bool probe,
        ref bool __result,out QuestDeliveryScope? __state)
    {
        __state=null;
        if(item==null||npc==null||!HostQuestDeliveryRules.ShouldRoute(SmapiBatchHook.IsManaged(item),
            probe,__instance.completed.Value,npc.IsVillager,npc.Name,__instance.target.Value,
            item.QualifiedItemId,__instance.ItemId.Value,item.Stack,__instance.number.Value))return true;
        var player=Game1.player;
        int index=player?.CurrentToolIndex??-1;
        string quest=__instance.id.Value;
        if(player==null||!Host(player)||index<0||index>=player.Items.Count||
            !ReferenceEquals(player.Items[index],item))
        {
            report?.Invoke($"Managed quest delivery could not be routed to Host; item was not consumed. Quest={quest}.");
            __result=true;
            return false;
        }
        bool committed=false;
        int beforeStack=item.Stack;
        try
        {
            committed=consume?.Invoke(player,index,item,__instance.number.Value,"quest")==true;
        }
        catch(Exception ex)
        {
            block?.Invoke();
            report?.Invoke($"Managed quest delivery failed; host writes suspended: {ex}");
            __result=true;
            return false;
        }
        if(!committed)
        {
            bool unchanged=index>=0&&index<player.Items.Count&&
                ReferenceEquals(player.Items[index],item)&&item.Stack==beforeStack;
            report?.Invoke("Managed quest delivery was not committed; "+
                (unchanged?"item was not consumed.":"source changed; host writes remain gated.")+
                $" Quest={quest}.");
            __result=true;
            return false;
        }
        var scope=new QuestDeliveryScope(player,item,__instance.number.Value,questDelivery);
        questDelivery=scope;
        __state=scope;
        if(gift!=null&&ReferenceEquals(gift.Player,player)&&ReferenceEquals(gift.Item,item))
            gift.Committed=true;
        return true;
    }

    private static Exception? QuestDeliveryFinalizer(Exception? __exception,QuestDeliveryScope? __state)
    {
        if(__state==null)return __exception;
        questDelivery=__state.Previous;
        if(__exception!=null||!__state.ReductionSkipped)
        {
            block?.Invoke();
            report?.Invoke("Managed quest delivery was not paired with vanilla deduction confirmation; host writes suspended.");
        }
        return __exception;
    }

    // Host 已扣除同一来源，不让原版对已落账的槽位再次扣料。
    private static bool QuestDeliveryReducePrefix(Inventory __instance,Item item,int count,ref int __result)
    {
        var scope=questDelivery;
        if(scope==null||!ReferenceEquals(__instance,scope.Player.Items)||
            !ReferenceEquals(item,scope.Item)||count!=scope.Quantity)return true;
        __result=count;
        if(scope.ReductionSkipped)
        {
            block?.Invoke();
            report?.Invoke("Managed quest delivery attempted a second vanilla deduction; host writes suspended.");
            return false;
        }
        scope.ReductionSkipped=true;
        if(gift!=null&&ReferenceEquals(gift.Player,scope.Player)&&ReferenceEquals(gift.Item,scope.Item))
            gift.ReductionSkipped=true;
        return false;
    }

    private static bool GiftPrefix(NPC __instance,ref Object o,Farmer giver)
    {
        var scope=gift;
        if(scope==null||!ReferenceEquals(scope.Npc,__instance)||!ReferenceEquals(scope.Player,giver))
            return !SmapiBatchHook.IsManaged(o);
        // 只有原版已通过拒绝、礼物次数等检查并真实调用 receiveGift 时才提交。
        if(scope.Committed||!ReferenceEquals(scope.Item,o)||!ExactSource(giver,scope.Index,o)||
            !__instance.CanReceiveGifts()||Payload(o,1) is not Object payload)
        {
            if(!scope.Committed)scope.Rejected=true;
            throw new GiftRejectedException();
        }
        if(consume?.Invoke(giver,scope.Index,o,1,"gift")!=true)
        {
            scope.Rejected=true;
            throw new GiftRejectedException();
        }
        scope.Committed=true;
        o=payload;
        return true;
    }

    private static bool ReducePrefix(Farmer __instance)
    {
        var scope=gift;
        // 未授权农场工人不能通过通用扣料入口改变已绑定材料。
        // 原版非遗传物品与既有主机 A2 行为保持不变。
        if(scope==null||!ReferenceEquals(scope.Player,__instance))
            return !SmapiBatchHook.IsManaged(__instance.ActiveObject)||Host(__instance);
        if(scope.Committed&&!scope.ReductionSkipped)
        {
            scope.ReductionSkipped=true;
            if(scope.Quantity==1)__instance.showNotCarrying();
            return false;
        }
        // 礼物的 Host 前置已干净拒绝且未改变来源；原版仍会调用本方法，只跳过这次扣料，不永久写冻结。
        if(!scope.Committed&&scope.Rejected)
        {
            scope.ReductionSkipped=true;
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

    internal static IEnumerable<SmapiContainerDiscovery.Stock> BuybackStocks()=>buybacks.Values.ToArray();

    internal static void ClearBuybackStocks()=>buybacks.Clear();

    private static SmapiContainerDiscovery.Stock Buyback(ShopMenu menu)
    {
        if(!buybacks.TryGetValue(menu,out var stock))
        {
            var list=new List<Item>();
            stock=new("shop-buyback",Guid.NewGuid().ToString("N"),list,
                ()=>Context.IsMainPlayer&&buybacks.TryGetValue(menu,out var current)&&ReferenceEquals(current.Items,list));
            buybacks.Add(menu,stock);
        }
        return stock;
    }

    /// <summary>原版临时回购库存仅在营业菜单会话内存在；关闭才明确终止剩余材料。</summary>
    internal static bool RetireClosedBuybacks(bool all=false)
    {
        if(!Context.IsMainPlayer)return false;
        foreach(var pair in buybacks.ToArray())
        {
            if(!all&&ReferenceEquals(Game1.activeClickableMenu,pair.Key))continue;
            if(!RetireBuyback(pair.Key))return false;
        }
        return true;
    }

    private static bool RetireBuyback(ShopMenu menu)
    {
        if(!buybacks.TryGetValue(menu,out var stock))return true;
        for(int i=0;i<stock.Items.Count;i++)
            if(stock.Items[i] is Item item&&SmapiBatchHook.IsManaged(item)&&
                (stock.Slot(i) is not { } slot||
                    retire?.Invoke(slot,item,item.Stack,"buyback-expired",null,null)!=true))return false;
        if(stock.Items.Any(SmapiBatchHook.IsManaged))return false;
        buybacks.Remove(menu);
        return true;
    }

    /// <summary>仅处理当前主机受跟踪的 ShopMenu 退出清理；其他菜单共享基类方法时保持原版行为。</summary>
    private static bool CleanupBeforeExitPrefix(IClickableMenu __instance)
    {
        if(__instance is not ShopMenu shop)return true;
        if(!SmapiShopSeedGestureHook.TryFinalizeBeforeClose(shop))return false;
        return CloseShopPrefix(shop);
    }

    private static bool CloseShopPrefix(ShopMenu __instance)
    {
        if(!Context.IsMainPlayer||!buybacks.ContainsKey(__instance))return true;
        if(RetireBuyback(__instance))return true;
        block?.Invoke();
        return false;
    }

    /// <summary>买卖金钱与实际槽位变更共用逆序补偿；原版收益统计随余额核对。</summary>
    private static HostSlotMutation? MoneyMutation(Farmer player,int delta,bool buyback)
    {
        if(delta==int.MinValue||!Host(player))return null;
        int before=player.Money;
        long next=(long)before+delta;
        uint earned=player.totalMoneyEarned,individual=player.stats.IndividualMoneyEarned;
        bool separate=player.useSeparateWallets;
        long earnings=(long)earned+(delta>0||buyback?delta:0);
        long personal=(long)individual+(separate&&(delta>0||buyback)?delta:0);
        if(next<0||next>int.MaxValue||earnings<0||earnings>uint.MaxValue||personal<0||personal>uint.MaxValue)return null;
        bool attempted=false;
        bool Matches(int money,uint total,uint solo)=>Host(player)&&player.Money==money&&
            player.totalMoneyEarned==total&&player.stats.IndividualMoneyEarned==solo;
        return new HostSlotMutation(()=>
        {
            if(!Matches(before,earned,individual))return false;
            attempted=true;
            if(buyback)
            {
                player.totalMoneyEarned=(uint)earnings;
                if(separate)player.stats.IndividualMoneyEarned=(uint)personal;
            }
            ShopMenu.chargePlayer(player,0,-delta);
            return Matches((int)next,(uint)earnings,(uint)personal);
        },()=>
        {
            if(!attempted||Matches(before,earned,individual))return true;
            if(!Host(player)||(player.Money!=before&&player.Money!=(int)next)||
                (player.totalMoneyEarned!=earned&&player.totalMoneyEarned!=(uint)earnings)||
                (player.stats.IndividualMoneyEarned!=individual&&player.stats.IndividualMoneyEarned!=(uint)personal))
                return false;
            player.Money=before;
            player.totalMoneyEarned=earned;
            if(separate)player.stats.IndividualMoneyEarned=individual;
            return Matches(before,earned,individual);
        });
    }

    // 唯一遗传库存由实际 Item 数量决定，而不是原版按商品索引复用的全局 stock key。
    private static void ResaleStockPrefix(Dictionary<ISalable,ItemStockInformation> local_stock)
    {
        foreach(var pair in local_stock.ToArray())
        {
            var info=pair.Value;
            if(info.ItemToSyncStack is not Item actual||!SmapiBatchHook.IsManaged(actual))continue;
            info.LimitedStockMode=LimitedStockMode.None;
            info.Stock=actual.Stack;
            local_stock[pair.Key]=info;
        }
    }

    // 回购代理及次日库存的物理 ItemToSyncStack 均指向唯一权威材料，不交付 getOne 的绑定副本。
    private static bool PurchasePrefix(ShopMenu __instance,ISalable item,ISalable held_item,
        int stockToBuy,ref bool __result)
    {
        var shop=__instance;
        if(!shop.itemPriceAndStock.TryGetValue(item,out var info))return !SmapiBatchHook.IsManaged(item as Item);
        // Alpha R6：失败特别订单退回原版 Lost & Found 的遗传材料仍保留完整 modData 绑定；
        // 原版取出流程使用 getOne() 复制物品并同步移除原归还记录，不改变 Core 活跃材料数量，允许按原版零价取出。
        if(string.Equals(shop.ShopId,"ReturnedDonations",StringComparison.Ordinal)&&
            info.ItemToSyncStack==null&&info.Price==0&&info.Stock==1&&item is Item returned&&
            SmapiBatchHook.IsManaged(returned)&&Game1.player!=null&&Host(Game1.player)&&
            Game1.player.team?.returnedDonations!=null&&
            Game1.player.team.returnedDonations.Any(entry=>ReferenceEquals(entry,returned))&&
            returnedDonationWithdrawal?.Invoke(returned)==true)
            return true;
        // 右键游标累积由手势钩子接管；本次原版调用仍负责逐次扣款、库存及 heldItem 数量。
        if(SmapiShopSeedGestureHook.ShouldAllowVanillaPurchase(shop,item,held_item))return true;
        var actual=info.ItemToSyncStack as Item;
        if(!SmapiBatchHook.IsManaged(actual)&&!SmapiBatchHook.IsManaged(item as Item))
        {
            // B8.1 标准金币未绑定种子与既有受管回购/转售严格互斥：只看非受管分支。
            var handled=shopSeedPurchase?.Invoke(shop,item,held_item,info,stockToBuy);
            if(handled==null)return true;
            __result=handled.Exhausted;
            return false;
        }
        __result=false;
        var player=Game1.player;
        if(player==null)return false;
        int rowIndex=shop.forSale.IndexOf(item);
        if(!Host(player)||!ReferenceEquals(Game1.activeClickableMenu,shop)||rowIndex<0||
            (shop.canPurchaseCheck!=null&&!shop.canPurchaseCheck(rowIndex))||
            actual==null||!SmapiBatchHook.IsManaged(actual)||held_item!=null||
            shop.heldItem!=null||shop.readOnly||shop.currency!=0||shop.onPurchase!=null||
            info.TradeItem!=null||info.ActionsOnPurchase?.Count>0||info.Stock!=actual.Stack||
            info.Price<0||stockToBuy<=0||stockToBuy>actual.Stack)return false;
        bool buyback=shop.buyBackItems.Contains(item);
        SmapiContainerDiscovery.Stock? stock=null;
        if(buyback&&buybacks.TryGetValue(shop,out var temporary)&&temporary.Items.Any(value=>ReferenceEquals(value,actual)))
            stock=temporary;
        else if(Game1.currentLocation is ShopLocation location)
        {
            var candidate=SmapiContainerDiscovery.ShopStock(location,buyback);
            if(candidate.Items.Any(value=>ReferenceEquals(value,actual)))stock=candidate;
        }
        if(stock==null)return false;
        int index=Enumerable.Range(0,stock.Items.Count).FirstOrDefault(i=>ReferenceEquals(stock.Items[i],actual),-1);
        var source=stock.Slot(index);
        var target=SmapiContainerDiscovery.EmptyPlayer(player);
        long total=(long)info.Price*stockToBuy;
        if(source==null||target==null||total>int.MaxValue||MoneyMutation(player,-(int)total,buyback) is not { } money)
            return false;
        try
        {
            int remaining=info.Stock-stockToBuy;
            // 库存信息是可变类：新建副本再写入，失败回滚才能恢复原库存数量。
            var next=new ItemStockInformation(info.Price,remaining,tradeItem:info.TradeItem,
                tradeItemCount:info.TradeItemCount,stockMode:info.LimitedStockMode,syncedKey:info.SyncedKey,
                itemToSyncStack:info.ItemToSyncStack,stackDrawType:info.StackDrawType,
                actionsOnPurchase:info.ActionsOnPurchase);
            var stockEffect=HostSlotMutationBatch.CreateStateMutation(
                ()=>Host(player)&&shop.itemPriceAndStock.ContainsKey(item),
                ()=>shop.itemPriceAndStock[item],value=>shop.itemPriceAndStock[item]=value,info,next);
            if(transfer?.Invoke(source,target,stockToBuy,HostSlotMutationBatch.Compose(money,stockEffect))!=true)
                return false;
            if(remaining==0)
            {
                if(stock.Items[index]!=null)throw new InvalidOperationException("Purchased stock still occupied.");
                stock.Items.RemoveAt(index);
                shop.buyBackItems.Remove(item);
                shop.buyBackItemsToResellTomorrow.Remove(item);
                __result=true; // 原版调用者清理商品行。
            }
            Game1.playSound("purchase");
        }
        catch{block?.Invoke();}
        return false;
    }

    // 原版 ShopLocation 合并只比较 Name/Quality，会破坏遗传身份。
    // 在存在遗传材料时复现相同队列顺序和容量，仅允许普通库存互相合并。
    private static void ShopDayPrefix(ShopLocation __instance,out List<Item>? __state)
    {
        __state=null;
        if(!Context.IsMainPlayer)return;
        var today=__instance.itemsFromPlayerToSell;
        var tomorrow=__instance.itemsToStartSellingTomorrow;
        if(!today.Any(SmapiBatchHook.IsManaged)&&!tomorrow.Any(SmapiBatchHook.IsManaged))return;
        var originalToday=today.ToArray();var originalTomorrow=tomorrow.ToArray();
        var quantities=originalToday.Concat(originalTomorrow).Where(item=>item!=null)
            .Distinct<Item>(ReferenceEqualityComparer.Instance).ToDictionary(item=>item,item=>item.Stack,
                (IEqualityComparer<Item>)ReferenceEqualityComparer.Instance);
        try
        {
            for(int i=tomorrow.Count-1;i>=0;i--)
            {
                if(today.Count>=ShopLocation.maxItemsToSellFromPlayer)break;
                var item=tomorrow[i];
                if(item==null){tomorrow.RemoveAt(i);continue;}
                var match=SmapiBatchHook.IsManaged(item)?null:today.FirstOrDefault(other=>other!=null&&
                    !SmapiBatchHook.IsManaged(other)&&other.Name==item.Name&&other.Quality==item.Quality);
                if(match!=null)match.Stack=checked(match.Stack+item.Stack);
                tomorrow.RemoveAt(i);
                if(match==null)today.Add(item);
            }
            __state=tomorrow.ToList();
            tomorrow.Clear(); // 原版队列循环已兑现，仍执行原版 base.DayUpdate。
        }
        catch
        {
            __state=null;
            try
            {
                today.Clear();tomorrow.Clear();
                foreach(var pair in quantities)pair.Key.Stack=pair.Value;
                foreach(var item in originalToday)today.Add(item);
                foreach(var item in originalTomorrow)tomorrow.Add(item);
            }
            catch{block?.Invoke();}
            throw;
        }
    }

    private static Exception? ShopDayFinalizer(ShopLocation __instance,List<Item>? __state,Exception? __exception)
    {
        if(__state==null)return __exception;
        try
        {
            if(__instance.itemsToStartSellingTomorrow.Count!=0)
                throw new InvalidOperationException("Shop stock changed during daily update.");
            foreach(var item in __state)__instance.itemsToStartSellingTomorrow.Add(item);
        }
        catch(Exception ex){block?.Invoke();return __exception??ex;}
        return __exception;
    }

    internal static bool TryHandleShopSale(InventoryMenu menu,int x,int y,Item? held,bool right,ref Item? result)
    {
        var scope=sale;
        if(scope==null||!ReferenceEquals(scope.Shop.inventory,menu)||
            menu.getItemAt(x,y) is not Item item||!SmapiBatchHook.IsManaged(item))return false;
        result=held;
        var shop=scope.Shop;var player=Game1.player;
        int index=menu.getInventoryPositionOfClick(x,y);
        if(held!=null||scope.Committed||!ExactSource(player,index,item)||
            !ReferenceEquals(menu.actualInventory,player.Items)||shop.heldItem!=null||shop.readOnly||
            shop.safetyTimer>0||shop.onSell!=null||shop.currency!=0||!shop.highlightItemToSell(item))return true;
        int quantity=right?(Game1.oldKBState.IsKeyDown(Keys.LeftShift)?item.Stack/2+item.Stack%2:1):item.Stack;
        bool buyback=shop.CanBuyback();
        // 左键原版出售进入次日转售；右键仅按原版约 4% 概率进入。
        var location=item is Object obj&&obj.Edibility!=-300&&(!right||Game1.random.NextDouble()<0.04)
            ?Game1.currentLocation as ShopLocation:null;
        try
        {
            var field=AccessTools.Field(typeof(ShopMenu),"sellPercentage");
            if(field?.GetValue(shop) is not float multiplier||!float.IsFinite(multiplier)||multiplier<0)return true;
            int unit=HostMarketPricing.CalculateShopUnitPrice(item.sellToStorePrice(-1L),multiplier);
            long total=(long)unit*quantity;
            if(unit<0||total>int.MaxValue||MoneyMutation(player,(int)total,false) is not { } money)return true;
            var source=SmapiPhysicalItemSlot.Player(player,index,()=>Host(player)&&ReferenceEquals(Game1.activeClickableMenu,shop));
            if(!buyback&&location==null)
            {
                if(retire?.Invoke(source,item,quantity,"sale",null,money)!=true)return true;
            }
            else
            {
                var stock=location!=null?SmapiContainerDiscovery.ShopStock(location,true):Buyback(shop);
                var destination=stock.Empty();
                // 仅菜单展示代理不带绑定；真实回购库存由 ItemToSyncStack 唯一定位。
                var row=buyback?Payload(item,1):null;
                if(destination==null||buyback&&row==null)return true;
                HostSlotMutation effect=money;
                if(row!=null)
                {
                    Item? backing=null;bool attempted=false;
                    var registration=new HostSlotMutation(()=>
                    {
                        if(!Host(player)||shop.itemPriceAndStock.ContainsKey(row)||
                            destination.Read() is not Item actual||!SmapiBatchHook.IsManaged(actual)||
                            actual.Stack!=quantity)return false;
                        backing=actual;attempted=true;
                        shop.itemPriceAndStock.Add(row,new ItemStockInformation(unit,quantity,
                            stockMode:LimitedStockMode.None,itemToSyncStack:actual));
                        shop.buyBackItems.Add(row);
                        shop.forSale.Add(row);
                        return shop.itemPriceAndStock.TryGetValue(row,out var added)&&
                            ReferenceEquals(added.ItemToSyncStack,backing)&&shop.buyBackItems.Contains(row);
                    },()=>
                    {
                        if(!attempted)return true;
                        if(shop.itemPriceAndStock.TryGetValue(row,out var current)&&
                            !ReferenceEquals(current.ItemToSyncStack,backing))return false;
                        shop.itemPriceAndStock.Remove(row);
                        shop.buyBackItems.Remove(row);
                        shop.forSale.Remove(row);
                        return !shop.itemPriceAndStock.ContainsKey(row)&&!shop.buyBackItems.Contains(row);
                    });
                    effect=HostSlotMutationBatch.Compose(money,registration);
                }
                if(transfer?.Invoke(source,destination,quantity,effect)!=true)return true;
                if(buyback)shop.applyTab();
            }
            scope.Committed=true;
            Game1.playSound("sell");
            Game1.playSound("purchase");
        }
        catch{block?.Invoke();}
        return true;
    }
}
