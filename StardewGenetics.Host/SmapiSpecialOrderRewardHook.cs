using System.Globalization;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.ItemTypeDefinitions;
using StardewValley.SpecialOrders;
using StardewValley.SpecialOrders.Rewards;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using SObject=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>
/// B8.3 特殊订单单项对象奖励接管：在领取状态变化前完成始祖/库存联合事务，
/// 仅在提交后执行原版统计、成就与任务清理；失败或容量不足保持未领取状态供安全重试。
/// </summary>
internal static class SmapiSpecialOrderRewardHook
{
    private static Func<SpecialOrder,bool>? callback;
    private static readonly Dictionary<string,int> retryAfter=new(StringComparer.Ordinal);
    private static string? lastRejection;

    /// <summary>切换存档或退出标题时清理仅在本次会话有效的重试节流与日志去重状态。</summary>
    internal static void ResetState()
    {
        retryAfter.Clear();
        lastRejection=null;
    }

    internal static void Install(Harmony harmony,Func<SpecialOrder,bool> handle)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(handle);
        var target=AccessTools.Method(typeof(SpecialOrder),nameof(SpecialOrder.Update));
        if(target==null)throw new InvalidOperationException("Vanilla SpecialOrder.Update unavailable.");
        callback=handle;
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiSpecialOrderRewardHook),nameof(Prefix)));
    }

    private static bool Prefix(SpecialOrder __instance)
    {
        var handler=callback;
        if(handler==null)return true;
        try{return handler(__instance);}
        catch{return false;}
    }

    /// <summary>尝试接管本次特殊订单奖励领取；true 表示继续原版 Update，false 表示已接管或安全暂缓。</summary>
    internal static bool ProcessUpdate(SpecialOrder? order,GeneticsCore? core,HostSaveSession? save,
        HostJointTransactionExecutor? transactions,byte[]? secret,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource,bool blocked,
        Action<string>? log)
    {
        if(order==null||core?.Bindings==null)return true;
        var player=Game1.player;
        if(!Context.IsWorldReady||!Context.IsMainPlayer||player==null)return true;
        if(order.questState.Value!=SpecialOrderStatus.Complete||
            !order.unclaimedRewards.ContainsKey(player.UniqueMultiplayerID)||
            order.rewards==null||order.rewards.Count!=1||order.rewards[0] is not ObjectReward reward||
            reward.GetType()!=typeof(ObjectReward))
            return true;
        string orderKey=order.questKey.Value??string.Empty;
        int generationSeed=order.generationSeed.Value;
        string itemKey=reward.itemKey?.Value??string.Empty;
        int amount=reward.amount?.Value??0;
        if(string.IsNullOrWhiteSpace(orderKey)||string.IsNullOrWhiteSpace(itemKey)||amount<=0)return true;
        string throttleKey=string.Join("|",Constants.SaveFolderName,player.UniqueMultiplayerID.ToString(
            CultureInfo.InvariantCulture),orderKey,generationSeed.ToString(CultureInfo.InvariantCulture));

        ParsedItemData parsedData;
        try{parsedData=ItemRegistry.GetDataOrErrorItem(itemKey);}
        catch{return true;}
        if(parsedData==null||parsedData.IsErrorItem||parsedData.ItemType==null||
            parsedData.ItemType.Identifier!="(O)"||parsedData.Category!=-74||
            string.IsNullOrWhiteSpace(parsedData.QualifiedItemId))
            return true;
        var itemMap=core.Bindings.Find("stardew",parsedData.QualifiedItemId,MaterialRoles.Item);
        var seedMap=core.Bindings.Find("stardew",parsedData.QualifiedItemId,MaterialRoles.Seed);
        string speciesId=seedMap?.SpeciesId??string.Empty;
        if(!HostFounderCandidateSelection.IsEligibleSeed(true,itemMap,seedMap,speciesId)||
            !core.Definitions.TryGetSpecies(speciesId,out _))
            return true;

        // 仅对已确认映射的普通种子订单暂停 Update，避免原版绕过事务发奖或提前移除参与者/订单。
        if(retryAfter.TryGetValue(throttleKey,out int nextTick)&&Game1.ticks<nextTick)
        {
            UpdateBlockedOrderLifecycle(order);
            return false;
        }
        if(blocked||save==null||transactions==null||secret==null||secret.Length<32||
            !save.CanBeginTransaction||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
        {
            retryAfter[throttleKey]=Game1.ticks+30;
            UpdateBlockedOrderLifecycle(order);
            return false;
        }
        var offerView=SmapiRewardOfferTemplate.CreatePlainObjectView(parsedData);
        int maxStack=offerView.MaximumStackSize;
        if(maxStack<=1||amount>maxStack)
        {
            retryAfter[throttleKey]=Game1.ticks+30;
            LogRejected(throttleKey,"quest-quantity-invalid",log);
            UpdateBlockedOrderLifecycle(order);
            return false;
        }
        try
        {
            var rawSnapshot=save.Store.Read();
            string saveId=rawSnapshot.SaveId;
            if(string.IsNullOrWhiteSpace(saveId)||!core.TryRestoreSave(saveId,rawSnapshot,out var coreState)||
                coreState==null)
            {
                retryAfter[throttleKey]=Game1.ticks+30;
                UpdateBlockedOrderLifecycle(order);
                return false;
            }
            var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,core.Bindings,coreState.Lifecycle.Find,
                out var observations,null,coreState.Lifecycle.FindCarrier,core.InheritanceDefinitions);
            if(scan.Snapshot==null||scan.Issues.Count!=0)
            {
                retryAfter[throttleKey]=Game1.ticks+30;
                LogRejected(throttleKey,"quest-inventory-scan-failed",log);
                UpdateBlockedOrderLifecycle(order);
                return false;
            }
            string playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
            var inventorySlots=BuildInventorySlots(player,playerContainer,scan.Snapshot,offerView,maxStack);
            if(inventorySlots==null)
            {
                retryAfter[throttleKey]=Game1.ticks+30;
                LogRejected(throttleKey,"quest-inventory-scan-failed",log);
                UpdateBlockedOrderLifecycle(order);
                return false;
            }
            long tick;
            try{tick=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);}
            catch(OverflowException)
            {
                retryAfter[throttleKey]=Game1.ticks+30;
                UpdateBlockedOrderLifecycle(order);
                return false;
            }
            var request=new HostSpecialOrderRewardRequest
            {
                SaveId=saveId,AbsoluteDay=Game1.stats.DaysPlayed,
                Time=new GeneticTime("stardew:"+saveId,tick),PlayerContainerId=playerContainer,
                PlayerUniqueId=player.UniqueMultiplayerID,InventorySlotCount=inventorySlots.Count,
                HostReady=true,HostMainPlayer=true,OrderKey=orderKey,GenerationSeed=generationSeed,
                RewardIndex=0,QualifiedItemId=parsedData.QualifiedItemId,
                Category=parsedData.Category,Quantity=amount,ItemView=offerView,
                InventorySlots=inventorySlots
            };
            var plan=HostSpecialOrderRewardPlanner.Prepare(core,save.Store,scan.Snapshot,observations,
                secret,request,resolveSource);
            if(plan.Status!=HostSpecialOrderRewardStatus.Prepared||plan.Evidence==null)
            {
                retryAfter[throttleKey]=Game1.ticks+30;
                LogRejected(throttleKey,plan.ErrorCode??"quest-core-prepare-failed",log);
                UpdateBlockedOrderLifecycle(order);
                return false;
            }

            // 仅在规划确认可执行后才构造一次运行时模板（唯一一次 new Object 随机消耗）；
            // 新槽物理写入复用同一模板，规划失败/容量不足/节流重试不构造对象、不消耗随机数。
            SObject template;
            try{template=new SObject(itemKey,amount);}
            catch
            {
                retryAfter.Remove(throttleKey);
                return true;
            }
            if(!SmapiRewardOfferTemplate.MatchesRuntimeTemplate(template,parsedData,offerView,amount))
            {
                retryAfter.Remove(throttleKey);
                return true;
            }
            long playerId=player.UniqueMultiplayerID;
            bool removalAttempted=false;
            var removal=new HostSlotMutation(
                ()=>{
                    if(!Context.IsMainPlayer||!ReferenceEquals(Game1.player,player))return false;
                    if(order.questState.Value!=SpecialOrderStatus.Complete||
                        !order.unclaimedRewards.ContainsKey(playerId))return false;
                    removalAttempted=true;
                    return order.unclaimedRewards.Remove(playerId)&&
                        !order.unclaimedRewards.ContainsKey(playerId);
                },
                ()=>{
                    if(!removalAttempted)return true;
                    if(!Context.IsMainPlayer||!ReferenceEquals(Game1.player,player))return false;
                    if(!order.unclaimedRewards.ContainsKey(playerId))
                        order.unclaimedRewards.TryAdd(playerId,true);
                    return order.unclaimedRewards.ContainsKey(playerId);
                });
            Func<JointInventoryIntent,bool> validate=intent=>
                intent.Core.Id==plan.TransactionId&&
                HostSpecialOrderRewardEvidenceCodec.MatchesIntent(plan.Evidence,intent);
            var status=transactions.Execute(player,plan.Prepared!,plan.Baseline!,plan.InventoryPlan!,plan.Guard!,
                _=>plan.QualifiedItemId,validate,
                context=>{
                    bool templateUsed=false;
                    return new SmapiJointPlayerInventory(player,context.SaveId,context.Bindings,context.Journal,
                        context.Baseline,context.Plan,context.Guard,context.Current,context.Candidate,
                        context.OutputItemId,context.Checkpoint,false,null,null,sideEffect:removal,
                        carrierCurrent:context.CurrentCarrier,carrierCandidate:context.CandidateCarrier,
                        inheritance:context.Inheritance,
                        outputItemFactory:change=>{
                            if(templateUsed||change.After==null)return null;
                            templateUsed=true;
                            return SmapiGeneticItemFactory.BindValidatedPlainTemplate(template,context.SaveId,
                                change.After,context.Bindings,context.Candidate);
                        });
                });
            if(status!=JointCommitStatus.Committed)
            {
                if(status==JointCommitStatus.RecoveryRequired)
                {
                    save.BlockTransactions();
                    log?.Invoke($"Special order reward requires recovery: {orderKey} / {plan.TransactionId}.");
                }
                retryAfter[throttleKey]=Game1.ticks+30;
                if(status!=JointCommitStatus.RecoveryRequired)
                    LogRejected(throttleKey,"quest-transaction-rejected",log);
                UpdateBlockedOrderLifecycle(order);
                return false;
            }
            retryAfter.Remove(throttleKey);
            lastRejection=null;
            try
            {
                SmapiRewardReceiptFeedback.Apply(player,template,plan.QualifiedItemId,plan.Quantity,
                    plan.Allocations.Select(allocation=>(
                        (InventoryAddress)allocation.Address,allocation.TransferredQuantity,allocation.Merge)));
            }
            catch{}
            ApplyVanillaCompletionFeedback(order,orderKey,log);
            return true;
        }
        catch(Exception ex)
        {
            save?.BlockTransactions();
            retryAfter[throttleKey]=Game1.ticks+30;
            UpdateBlockedOrderLifecycle(order);
            log?.Invoke($"Special order reward failed; host writes suspended for recovery: {ex}");
            return false;
        }
    }

    /// <summary>
    /// 返回 false 暂停整个 SpecialOrder.Update 时，保留不涉及奖励领取且可独立执行的捐赠互斥锁更新/释放，
    /// 避免订单完成后的互斥锁因奖励暂缓而长期保留；参与者清理与订单移除必须保持暂停以防待领取奖励丢失。
    /// </summary>
    private static void UpdateBlockedOrderLifecycle(SpecialOrder order)
    {
        try
        {
            order.donateMutex.Update(Game1.getOnlineFarmers());
            if(order.donateMutex.IsLockHeld()&&Game1.activeClickableMenu==null)
                order.donateMutex.ReleaseLock();
        }
        catch{}
    }

    private static void ApplyVanillaCompletionFeedback(SpecialOrder order,string orderKey,Action<string>? log)
    {
        try{Game1.stats.QuestsCompleted++;}
        catch(Exception ex){log?.Invoke($"Special order quest completion stat failed: {ex}");}
        try{Game1.playSound("questcomplete");}
        catch{}
        try{if(Game1.dayTimeMoneyBox!=null)Game1.dayTimeMoneyBox.questsDirty=true;}
        catch{}
        try
        {
            if(string.IsNullOrEmpty(order.orderType.Value)&&
                !orderKey.Contains("QiChallenge",StringComparison.Ordinal)&&
                !orderKey.Contains("DesertFestival",StringComparison.Ordinal))
                Game1.player.stats.Increment("specialOrderPrizeTickets");
        }
        catch(Exception ex){log?.Invoke($"Special order prize ticket stat failed: {ex}");}
    }

    private static void LogRejected(string key,string errorCode,Action<string>? log)
    {
        if(errorCode=="quest-inventory-full")return;
        string signature=key+"|"+errorCode;
        if(lastRejection==signature)return;
        lastRejection=signature;
        log?.Invoke($"Special order reward rejected before claim: {errorCode}.");
    }

    private static IReadOnlyList<HostSpecialOrderRewardInventorySlot>? BuildInventorySlots(Farmer player,
        string playerContainer,GeneticInventorySnapshot baseline,HostStackView offerView,int maxStack)
    {
        int count=Math.Min(player.Items.Count,player.maxItems.Value);
        if(count<=0)return null;
        var baselineByAddress=baseline.Slots
            .Where(slot=>slot.Address.AdapterId==HostSpecialOrderRewardIdentity.InventoryAdapterId&&
                slot.Address.ContainerId==playerContainer)
            .ToDictionary(slot=>slot.Address);
        var result=new List<HostSpecialOrderRewardInventorySlot>(count);
        for(int index=0;index<count;index++)
        {
            var address=new InventoryAddress(HostSpecialOrderRewardIdentity.InventoryAdapterId,playerContainer,
                index.ToString(CultureInfo.InvariantCulture));
            var actual=player.Items[index];
            baselineByAddress.TryGetValue(address,out var baselineSlot);
            if(actual==null)
            {
                if(baselineSlot!=null)return null;
                result.Add(new HostSpecialOrderRewardInventorySlot
                {
                    Address=address,Empty=true,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
                    MaximumStackSize=maxStack
                });
                continue;
            }
            if(actual is not Item actualItem)return null;
            int slotMax=actualItem.maximumStackSize();
            if(slotMax<=0)slotMax=maxStack;
            if(baselineSlot!=null)
            {
                if(!SmapiBatchHook.IsManaged(actualItem)||actualItem.Stack!=baselineSlot.Quantity)return null;
                var actualView=SmapiItemFingerprint.View(actualItem);
                bool compatible=HostStackContract.IsMergeCompatible(offerView,actualView,
                    HostStackContract.VanillaStackFieldsCompatible(offerView,actualView));
                result.Add(new HostSpecialOrderRewardInventorySlot
                {
                    Address=address,Empty=false,MaterialId=baselineSlot.MaterialId,
                    Quantity=baselineSlot.Quantity,RuntimeStackCompatible=compatible,MaximumStackSize=slotMax
                });
            }
            else
            {
                if(SmapiBatchHook.IsManaged(actualItem))return null;
                result.Add(new HostSpecialOrderRewardInventorySlot
                {
                    Address=address,Empty=false,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
                    MaximumStackSize=slotMax
                });
            }
        }
        return result.AsReadOnly();
    }

    /// <summary>恢复最终确认：匹配的订单实例必须已清除本玩家领取标记；已移除订单视为已领取。</summary>
    internal static bool VerifyCommittedClaim(HostSpecialOrderRewardEvidence? evidence,CoreSaveState? committed)
    {
        if(evidence==null||committed==null||!Context.IsWorldReady||!Context.IsMainPlayer||
            Game1.player?.team?.specialOrders==null)return false;
        long playerId=Game1.player.UniqueMultiplayerID;
        foreach(var order in Game1.player.team.specialOrders)
        {
            if(order==null||!string.Equals(order.questKey.Value,evidence.OrderKey,StringComparison.Ordinal)||
                order.generationSeed.Value!=evidence.GenerationSeed)continue;
            return HostSpecialOrderRewardIdentity.MatchesCommittedClaim(true,
                order.questState.Value==SpecialOrderStatus.Complete,
                order.unclaimedRewards.ContainsKey(playerId));
        }
        return HostSpecialOrderRewardIdentity.MatchesCommittedClaim(false,false,false);
    }

    /// <summary>
    /// 回滚/未持久化尾项证明：必须证明原订单实例仍存在、仍完成且仍保留本玩家领取标记；
    /// 订单不存在、被其他实例替换、未完成或标记缺失均保持阻断。
    /// </summary>
    internal static bool VerifyBeforeClaim(HostSpecialOrderRewardEvidence? evidence)
    {
        if(evidence==null||!Context.IsWorldReady||!Context.IsMainPlayer||
            Game1.player?.team?.specialOrders==null)return false;
        long playerId=Game1.player.UniqueMultiplayerID;
        foreach(var order in Game1.player.team.specialOrders)
        {
            if(order==null||!string.Equals(order.questKey.Value,evidence.OrderKey,StringComparison.Ordinal)||
                order.generationSeed.Value!=evidence.GenerationSeed)continue;
            return HostSpecialOrderRewardIdentity.MatchesBeforeClaim(true,
                order.questState.Value==SpecialOrderStatus.Complete,
                order.unclaimedRewards.ContainsKey(playerId));
        }
        return HostSpecialOrderRewardIdentity.MatchesBeforeClaim(false,false,false);
    }
}
