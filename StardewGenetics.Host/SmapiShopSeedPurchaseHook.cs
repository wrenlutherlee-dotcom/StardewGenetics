using System.Globalization;
using HarmonyLib;
using Netcode;
using StardewModdingAPI;
using StardewValley;
using StardewValley.GameData.Shops;
using StardewValley.Menus;
using StardewValley.Network;
using StardewValley.Objects;
using StardewValley.Util;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using Object=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>B8.1 商店金币种子购买接管：标准金币商店能力判定、直接入背包、联合事务与恢复证据。</summary>
internal static class SmapiShopSeedPurchaseHook
{
    private static readonly System.Reflection.FieldInfo? StorageShopField=
        AccessTools.Field(typeof(ShopMenu),"_isStorageShop");
    private static readonly HashSet<string> KnownStorageShops=new(StringComparer.Ordinal)
    {
        "ReturnedDonations","FishTank","Dresser"
    };

    /// <summary>只读判断某个商品是否属于金币种子接管范围；不产生计划、事务或写入。</summary>
    internal static HostShopSeedBranchDecision ClassifyOffer(ShopMenu shop,ISalable item,
        ItemStockInformation info,GeneticsCore? core)
    {
        if(core?.Bindings==null||shop==null||item==null||info==null)
            return HostShopSeedBranchDecision.NotApplicable;
        return HostShopSeedPurchasePlanner.ClassifyBranch(core.Bindings,
            BuildOfferFacts(shop,item,info,Game1.player));
    }

    /// <summary>
    /// Harmony 购买前缀入口：返回 null 表示不属于接管范围、保留既有原版/受管回购路径；
    /// 非 null 表示已接管并根据结果阻止原版再次执行购买。
    /// </summary>
    internal static HostShopSeedTakeoverResult? TryPurchase(ShopMenu shop,ISalable item,ISalable heldItem,
        ItemStockInformation info,int stockToBuy,GeneticsCore? core,HostSaveSession? save,
        HostJointTransactionExecutor? transactions,byte[]? secret,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource,bool blocked,
        Action<string>? log)
    {
        if(shop==null||item==null||info==null||core==null||core.Bindings==null)return null;
        var player=Game1.player;
        try
        {
            var facts=BuildOfferFacts(shop,item,info,player);
            if(HostShopSeedPurchasePlanner.ClassifyBranch(core.Bindings,facts)!=HostShopSeedBranchDecision.Takeover)
                return null;
        }
        catch(Exception ex)
        {
            // 分类异常不发生写入；种子类别保守阻止原版绕过，非种子保留既有路径。
            log?.Invoke($"Shop seed purchase classification failed: {ex}");
            return item is Object seed&&seed.Category==-74
                ?new HostShopSeedTakeoverResult(false,false,"shop-classification-failed"):null;
        }
        try
        {
            bool boundOffer=item is Item offerItem&&SmapiBatchHook.IsManaged(offerItem);
            if(player==null||blocked||save==null||transactions==null||secret==null||secret.Length<32||
                !Context.IsWorldReady||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
                !ReferenceEquals(Game1.activeClickableMenu,shop)||!save.CanBeginTransaction)
            {
                // 未绑定遗传身份的普通商店种子商品在宿主不可用时放行原版购买，避免阻塞普通玩法；
                // 已绑定/受管商品继续 fail-closed。
                if(!boundOffer&&Context.IsMainPlayer)return null;
                return Failure("shop-host-unavailable",null,false,log);
            }
            int rowIndex=shop.forSale.IndexOf(item);
            bool canPurchase=rowIndex>=0&&(shop.canPurchaseCheck==null||shop.canPurchaseCheck(rowIndex));
            if(item is not Object obj||item is not Item saleItem)
                return Failure("shop-invalid-request",shop,false,log);
            var rawSnapshot=save.Store.Read();
            string saveId=rawSnapshot.SaveId;
            if(string.IsNullOrWhiteSpace(saveId)||!core.TryRestoreSave(saveId,rawSnapshot,out var coreState)||
                coreState==null)return Failure("shop-save-unavailable",shop,false,log);
            var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,core.Bindings,coreState.Lifecycle.Find,
                out var observations,null,coreState.Lifecycle.FindCarrier,core.InheritanceDefinitions);
            if(scan.Snapshot==null||scan.Issues.Count!=0)
                return Failure("shop-inventory-scan-failed",shop,false,log);
            int targetSlot=-1;
            for(int i=0;i<player.Items.Count;i++)
                if(player.Items[i]==null){targetSlot=i;break;}
            string playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
            var offerTemplate=CreateOfferTemplate(saleItem);
            var inventorySlots=BuildInventorySlots(player,playerContainer,scan.Snapshot,offerTemplate,
                maxStack:item.GetSalableInstance().maximumStackSize());
            if(inventorySlots==null)return Failure("shop-inventory-scan-failed",shop,false,log);
            bool finite=!item.IsInfiniteStock()&&info.Stock!=int.MaxValue;
            string? syncedKey=null;
            bool syncedAvailable=true;
            int? syncedBefore=null;
            if(finite)
            {
                syncedKey=HostShopSeedBatch.ComputeSyncedStockKey(shop.ShopId,
                    info.LimitedStockMode==LimitedStockMode.Global,player.UniqueMultiplayerID,info.SyncedKey);
                if(HostShopSeedStock.TryCreateReader(out var reader)&&reader!=null)
                    syncedBefore=reader(syncedKey);
                else syncedAvailable=false;
            }
            long tick;
            try{tick=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);}
            catch(OverflowException){return Failure("shop-invalid-request",shop,false,log);}
            var time=new GeneticTime("stardew:"+saveId,tick);
            int maxStack=item.GetSalableInstance().maximumStackSize();
            var request=new HostShopSeedPurchaseRequest
            {
                SaveId=saveId,AbsoluteDay=Game1.stats.DaysPlayed,Time=time,
                PlayerContainerId=playerContainer,PlayerUniqueId=player.UniqueMultiplayerID,
                TargetSlot=targetSlot,InventorySlotCount=player.Items.Count,TargetSlotEmpty=targetSlot>=0,
                HeldOrCursorOccupied=heldItem!=null||shop.heldItem!=null||player.CursorSlotItem!=null,
                HostReady=true,HostMainPlayer=true,CanPurchaseAllowed=canPurchase,ShopId=shop.ShopId,
                QualifiedItemId=item.QualifiedItemId,Category=obj.Category,
                ItemStackPerSet=item.Stack,RequestedSets=stockToBuy,MaxStackSize=maxStack,
                MenuStock=info.Stock,ItemInfiniteStock=item.IsInfiniteStock(),
                GlobalStockMode=info.LimitedStockMode==LimitedStockMode.Global,SyncedKey=info.SyncedKey,
                SyncedStockAvailable=syncedAvailable,SyncedStockBefore=syncedBefore,UnitPrice=info.Price,
                Money=player.Money,IsColoredItem=saleItem is ColoredObject,
                ObservedFlowerColor=saleItem is ColoredObject colored
                    ?new FlowerColor(colored.color.Value.R,colored.color.Value.G,colored.color.Value.B):null,
                InventorySlots=inventorySlots
            };
            bool CanBuyQuantity(int quantity)
            {
                if(quantity<=0||quantity>maxStack)return false;
                if(item.IsInfiniteStock())return true;
                try
                {
                    var instance=item.GetSalableInstance();
                    if(instance==null)return false;
                    return SmapiBatchHook.WithVanillaCompatibility(()=>
                    {
                        // 有空槽时按原版整组检查；满包时原版 couldInventoryAcceptThisItem 仅按单个槽是否能容纳整组
                        // 且会被 Host 受管堆叠阻断误判，改用单件资格检查，实际多槽/兼容容量由规划器严格核对。
                        bool hasEmptySlot=false;
                        for(int i=0;i<player.Items.Count;i++)
                            if(player.Items[i]==null){hasEmptySlot=true;break;}
                        instance.Stack=hasEmptySlot?quantity:1;
                        return instance.CanBuyItem(player);
                    });
                }
                catch(Exception){return false;}
            }
            var plan=HostShopSeedPurchasePlanner.Prepare(core,save.Store,scan.Snapshot,observations,secret,
                request,CanBuyQuantity,resolveSource);
            if(plan.Status!=HostShopSeedPurchaseStatus.Prepared)
            {
                // 原版在商品库存为 0 时直接静默清理售罄行；接管分支以同返回值清理，仍不扣款/不发货。
                if(plan.ErrorCode=="shop-stock-insufficient"&&info.Stock==0)
                {
                    shop.hoveredItem=null;
                    return new HostShopSeedTakeoverResult(false,true,"shop-stock-exhausted");
                }
                return Failure(plan.ErrorCode??"shop-core-prepare-failed",shop,false,log);
            }
            var sideEffect=HostShopSeedStock.CreateSideEffect(plan,shop,item,info,player);
            if(sideEffect==null)return Failure("shop-stock-support-unavailable",shop,false,log);
            Func<JointInventoryIntent,bool> validate=intent=>
                intent.Core.Id==plan.TransactionId&&HostShopPurchaseEvidenceCodec.MatchesIntent(plan.Evidence,intent);
            var status=transactions.Execute(player,plan.Prepared!,plan.Baseline!,plan.InventoryPlan!,plan.Guard!,
                _=>plan.QualifiedItemId,validate,
                context=>new SmapiJointPlayerInventory(player,context.SaveId,context.Bindings,context.Journal,
                    context.Baseline,context.Plan,context.Guard,context.Current,context.Candidate,
                    context.OutputItemId,context.Checkpoint,false,null,null,sideEffect:sideEffect,
                    carrierCurrent:context.CurrentCarrier,carrierCandidate:context.CandidateCarrier,
                    inheritance:context.Inheritance));
            if(status!=JointCommitStatus.Committed)
            {
                if(status==JointCommitStatus.RecoveryRequired)
                {
                    save.BlockTransactions();
                    log?.Invoke($"Shop seed purchase requires recovery: {shop.ShopId} / {plan.ErrorCode??"transaction"} / {plan.TransactionId}.");
                }
                PlayCancel(shop,false);
                return new HostShopSeedTakeoverResult(false,false,status==JointCommitStatus.RecoveryRequired
                    ?"shop-transaction-recovery-required":"shop-transaction-rejected");
            }
            bool exhausted=plan.Exhausted;
            if(exhausted)shop.hoveredItem=null;
            PlayPurchaseFeedback(shop);
            return new HostShopSeedTakeoverResult(true,exhausted,null);
        }
        catch(Exception ex)
        {
            save?.BlockTransactions();
            log?.Invoke($"Shop seed purchase failed; host writes suspended for recovery: {ex}");
            PlayCancel(shop,false);
            return new HostShopSeedTakeoverResult(false,false,"shop-transaction-failed");
        }
    }

    private static Item? CreateOfferTemplate(Item offer)
    {
        try
        {
            // 与原版一致：购买时使用商品自身的 GetSalableInstance() 副本参与原版堆叠判定。
            if(offer.GetSalableInstance() is not Item item||ReferenceEquals(item,offer))return null;
            item.Stack=1;
            return item.Stack==1?item:null;
        }
        catch(Exception){return null;}
    }

    private static IReadOnlyList<HostShopSeedInventorySlot>? BuildInventorySlots(Farmer player,
        string playerContainer,GeneticInventorySnapshot baseline,Item? offerTemplate,int maxStack)
    {
        if(player.Items.Count<=0)return null;
        var baselineByAddress=baseline.Slots
            .Where(slot=>slot.Address.AdapterId==HostShopSeedBatch.InventoryAdapterId&&
                slot.Address.ContainerId==playerContainer)
            .ToDictionary(slot=>slot.Address);
        var result=new List<HostShopSeedInventorySlot>(player.Items.Count);
        for(int index=0;index<player.Items.Count;index++)
        {
            var address=new InventoryAddress(HostShopSeedBatch.InventoryAdapterId,playerContainer,
                index.ToString(CultureInfo.InvariantCulture));
            var actual=player.Items[index];
            if(actual==null)
            {
                result.Add(new HostShopSeedInventorySlot
                {
                    Address=address,Empty=true,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
                    MaximumStackSize=maxStack
                });
                continue;
            }
            baselineByAddress.TryGetValue(address,out var baselineSlot);
            int slotMax=actual.maximumStackSize();
            if(slotMax<=0)slotMax=maxStack;
            bool compatible=false;
            if(baselineSlot!=null&&actual is Item actualItem&&actualItem.Stack==baselineSlot.Quantity&&
                SmapiBatchHook.IsManaged(actualItem)&&offerTemplate!=null)
            {
                compatible=HostStackContract.IsMergeCompatible(SmapiItemFingerprint.View(offerTemplate),
                    SmapiItemFingerprint.View(actualItem),
                    SmapiBatchHook.VanillaCompatible(actualItem,offerTemplate));
            }
            result.Add(new HostShopSeedInventorySlot
            {
                Address=address,Empty=false,MaterialId=baselineSlot?.MaterialId,
                Quantity=baselineSlot?.Quantity??0,RuntimeStackCompatible=compatible,
                MaximumStackSize=slotMax
            });
        }
        return result.AsReadOnly();
    }

    private static HostShopSeedOfferFacts BuildOfferFacts(ShopMenu shop,ISalable item,ItemStockInformation info,
        Farmer? player)
    {
        var obj=item as Object;
        bool specialAction=item is Item special&&(special.isLostItem||special.QualifiedItemId=="(O)434");
        bool plain=obj!=null&&item is Item&&!specialAction&&obj.Quality==0&&obj.modData.Length==0&&
            !obj.bigCraftable.Value&&
            (obj.GetType()==typeof(Object)||obj.GetType()==typeof(ColoredObject));
        bool storage=StorageShopField?.GetValue(shop) is true||KnownStorageShops.Contains(shop.ShopId??"");
        bool buyback=shop.buyBackItems.Contains(item)||shop.buyBackItemsToResellTomorrow.ContainsKey(item);
        bool hostMain=Context.IsWorldReady&&Context.IsMainPlayer&&player!=null&&
            ReferenceEquals(player,Game1.player);
        bool active=hostMain&&ReferenceEquals(Game1.activeClickableMenu,shop);
        return new HostShopSeedOfferFacts
        {
            ShopId=shop.ShopId,QualifiedItemId=item.QualifiedItemId,Category=obj?.Category??0,
            BigCraftable=obj?.bigCraftable.Value??true,PlainSupportedType=plain,IsRecipe=item.IsRecipe,
            HasSyncBacking=info.ItemToSyncStack!=null,IsBuyback=buyback,Currency=shop.currency,
            ReadOnly=shop.readOnly,HasOnPurchase=shop.onPurchase!=null,StorageShop=storage,
            HasTradeItem=info.TradeItem!=null,HasActionsOnPurchase=info.ActionsOnPurchase?.Count>0,
            HasSpecialPurchaseAction=specialAction,
            HostMainPlayer=hostMain,MenuActive=active,StandardShopMenu=shop.GetType()==typeof(ShopMenu)
        };
    }

    private static HostShopSeedTakeoverResult Failure(string errorCode,ShopMenu? shop,bool shake,Action<string>? log)
    {
        if(errorCode.StartsWith("founder-source",StringComparison.Ordinal)||
            errorCode.StartsWith("founder-population",StringComparison.Ordinal)||
            errorCode.StartsWith("shop-core",StringComparison.Ordinal)||
            errorCode.StartsWith("shop-evidence",StringComparison.Ordinal)||
            errorCode.StartsWith("shop-joint",StringComparison.Ordinal)||
            errorCode.StartsWith("shop-stock-support",StringComparison.Ordinal)||
            errorCode.StartsWith("shop-save",StringComparison.Ordinal)||
            errorCode.StartsWith("shop-invalid",StringComparison.Ordinal)||
            errorCode.StartsWith("shop-host",StringComparison.Ordinal)||
            errorCode.StartsWith("shop-inventory-scan",StringComparison.Ordinal)||
            errorCode.StartsWith("shop-flower",StringComparison.Ordinal)||
            errorCode.StartsWith("shop-transaction",StringComparison.Ordinal))
            log?.Invoke($"Shop seed purchase rejected before charge: {errorCode}.");
        PlayCancel(shop,shake||errorCode=="shop-balance-insufficient");
        return new HostShopSeedTakeoverResult(false,false,errorCode);
    }

    private static void PlayCancel(ShopMenu? shop,bool shake)
    {
        if(shake&&Game1.dayTimeMoneyBox!=null)Game1.dayTimeMoneyBox.moneyShakeTimer=1000;
        Game1.playSound("cancel");
    }

    private static void PlayPurchaseFeedback(ShopMenu shop)
    {
        if(Game1.mouseClickPolling>300)
        {
            if(shop.purchaseRepeatSound!=null)Game1.playSound(shop.purchaseRepeatSound);
        }
        else if(shop.purchaseSound!=null)Game1.playSound(shop.purchaseSound);
    }
}

/// <summary>
/// 原版 SynchronizedShopStock 私有库存字典的精确读取/恢复适配；仅主机主线程使用。
/// 正向扣减严格调用原版 ShopMenu.HandleSynchedItemPurchase→OnItemPurchased（保留 ContainsKey、
/// 有限/无限分支、同步键公式、缺失键写入及 NetFields 通知）；反射仅用于只读前/后态核对和失败时
/// 精确恢复键存在性/值（缺失键移除），不另建第二套库存同步语义。
/// </summary>
internal static class HostShopSeedStock
{
    private static readonly System.Reflection.FieldInfo? StockDictionaryField=
        AccessTools.Field(typeof(SynchronizedShopStock),"stockDictionary");

    internal static bool TryCreateReader(out Func<string,int?>? reader)
    {
        reader=null;
        var stock=Game1.player?.team?.synchronizedShopStock;
        if(stock==null||StockDictionaryField?.GetValue(stock) is not NetStringDictionary<int,NetInt> dictionary)
            return false;
        reader=key=>dictionary.TryGetValue(key,out int value)?value:null;
        return true;
    }

    private static bool TryRead(SynchronizedShopStock? stock,string key,out int? value)
    {
        value=null;
        if(stock==null||StockDictionaryField?.GetValue(stock) is not NetStringDictionary<int,NetInt> dictionary)
            return false;
        value=dictionary.TryGetValue(key,out int actual)?actual:null;
        return true;
    }

    private static bool TryRestore(SynchronizedShopStock? stock,string key,int? expected)
    {
        if(stock==null||StockDictionaryField?.GetValue(stock) is not NetStringDictionary<int,NetInt> dictionary)
            return false;
        if(expected.HasValue)dictionary[key]=expected.Value;
        else dictionary.Remove(key);
        return TryRead(stock,key,out var actual)&&actual==expected;
    }

    /// <summary>构造金币与同步/本地商店库存的可逆组合动作；金币和库存均精确核对后才允许联合应用。</summary>
    internal static HostSlotMutation? CreateSideEffect(HostShopSeedPurchasePlan plan,ShopMenu shop,ISalable item,
        ItemStockInformation info,Farmer player)
    {
        if(plan==null||plan.Status!=HostShopSeedPurchaseStatus.Prepared||plan.Evidence is not { } evidence||
            shop==null||item==null||info==null||player==null)return null;
        SynchronizedShopStock? sync=null;
        NetStringDictionary<int,NetInt>? dictionary=null;
        if(plan.FiniteStock)
        {
            sync=player.team?.synchronizedShopStock;
            if(sync==null||StockDictionaryField?.GetValue(sync) is not NetStringDictionary<int,NetInt> stockDictionary)
                return null;
            dictionary=stockDictionary;
        }
        bool Host()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
            ReferenceEquals(Game1.activeClickableMenu,shop);
        HostSlotMutation? money=null;
        if(plan.MoneyBefore!=plan.MoneyAfter)
        {
            bool moneyAttempted=false;
            money=new HostSlotMutation(
                ()=>{
                    if(!Host()||player.Money!=plan.MoneyBefore)return false;
                    moneyAttempted=true;
                    player.Money=plan.MoneyAfter;
                    return player.Money==plan.MoneyAfter;
                },
                ()=>{
                    if(!moneyAttempted)return true;
                    if(!Host())return false;
                    if(player.Money==plan.MoneyBefore)return true;
                    if(player.Money!=plan.MoneyAfter)return false;
                    player.Money=plan.MoneyBefore;
                    return player.Money==plan.MoneyBefore;
                });
        }
        HostSlotMutation? stock=null;
        if(plan.FiniteStock)
        {
            string key=plan.SyncedStockKey??string.Empty;
            int? beforeState=plan.SyncedStockBefore;
            int afterState=plan.SyncedStockAfter??plan.StockAfter;
            bool stockAttempted=false;
            bool MatchesDictionary(int? expected)=>ReferenceEquals(player.team?.synchronizedShopStock,sync)&&
                StockDictionaryField?.GetValue(sync) is NetStringDictionary<int,NetInt> current&&
                ReferenceEquals(current,dictionary)&&TryRead(sync,key,out var actual)&&actual==expected;
            stock=new HostSlotMutation(
                ()=>{
                    if(!Host()||string.IsNullOrEmpty(key)||!shop.itemPriceAndStock.TryGetValue(item,out var current)||
                        !ReferenceEquals(current,info)||info.Stock!=plan.StockBefore||
                        !MatchesDictionary(beforeState))return false;
                    stockAttempted=true;
                    shop.HandleSynchedItemPurchase(item,player,plan.Sets);
                    return Host()&&shop.itemPriceAndStock.TryGetValue(item,out var now)&&ReferenceEquals(now,info)&&
                        info.Stock==plan.StockAfter&&MatchesDictionary(afterState);
                },
                ()=>{
                    if(!stockAttempted)return true;
                    if(!Host()||string.IsNullOrEmpty(key)||!shop.itemPriceAndStock.TryGetValue(item,out var current)||
                        !ReferenceEquals(current,info))return false;
                    if(info.Stock!=plan.StockBefore&&info.Stock!=plan.StockAfter)return false;
                    if(!MatchesDictionary(beforeState)&&!MatchesDictionary(afterState))return false;
                    // 同步字典先精确恢复键存在性/值，再恢复菜单库存字段；二者都只在前/后态可证时补偿。
                    if(!TryRestore(sync!,key,beforeState))return false;
                    info.Stock=plan.StockBefore;
                    return info.Stock==plan.StockBefore&&MatchesDictionary(beforeState);
                });
        }
        bool Verify()
        {
            if(!Host()||player.Money!=plan.MoneyAfter)return false;
            if(plan.FiniteStock)
            {
                if(!shop.itemPriceAndStock.TryGetValue(item,out var current)||!ReferenceEquals(current,info)||
                    info.Stock!=plan.StockAfter)return false;
                if(!ReferenceEquals(player.team?.synchronizedShopStock,sync)||
                    StockDictionaryField?.GetValue(sync) is not NetStringDictionary<int,NetInt> currentDictionary||
                    !ReferenceEquals(currentDictionary,dictionary)||
                    !TryRead(sync,plan.SyncedStockKey!,out var actual)||actual!=plan.SyncedStockAfter)
                    return false;
            }
            return true;
        }
        var mutations=new List<HostSlotMutation>();
        if(stock!=null)mutations.Add(stock);
        if(money!=null)mutations.Add(money);
        mutations.Add(new HostSlotMutation(Verify,()=>true));
        return HostSlotMutationBatch.Compose(mutations.ToArray());
    }
}
