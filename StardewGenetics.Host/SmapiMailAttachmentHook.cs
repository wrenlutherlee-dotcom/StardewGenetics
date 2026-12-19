using System.Globalization;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.ItemTypeDefinitions;
using StardewValley.Menus;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using SObject=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>
/// B8.3 确定性单物品邮件附件接管：仅接管无随机分支、无动作/其它指令且仅含单一
/// <c>%item id</c> 附件的已映射种子邮件；邮件领取状态与始祖/库存写入在同一联合事务内完成。
/// 其余邮件及非遗传物品保持原版打开与领取语义。
/// </summary>
internal static class SmapiMailAttachmentHook
{
    private static Func<GameLocation,bool>? callback;
    private static string? lastRejection;

    /// <summary>切换存档或退出标题时清理仅在本次会话有效的日志去重状态。</summary>
    internal static void ResetState()=>lastRejection=null;

    internal static void Install(Harmony harmony,Func<GameLocation,bool> handle)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(handle);
        var target=AccessTools.Method(typeof(GameLocation),nameof(GameLocation.mailbox));
        if(target==null)throw new InvalidOperationException("Vanilla GameLocation.mailbox unavailable.");
        callback=handle;
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiMailAttachmentHook),nameof(Prefix)));
    }

    private static bool Prefix(GameLocation __instance)
    {
        var handler=callback;
        if(handler==null)return true;
        try{return handler(__instance);}
        catch{return true;}
    }

    /// <summary>尝试接管一次邮箱打开；true 表示继续原版 mailbox，false 表示已接管或安全暂缓。</summary>
    internal static bool ProcessMailbox(GameLocation? location,GeneticsCore? core,HostSaveSession? save,
        HostJointTransactionExecutor? transactions,byte[]? secret,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource,bool blocked,
        Action<string>? log)
    {
        if(location==null||core?.Bindings==null)return true;
        var player=Game1.player;
        if(!Context.IsWorldReady||!Context.IsMainPlayer||player==null||Game1.activeClickableMenu!=null||
            !ReferenceEquals(Game1.currentLocation,location)||!ReferenceEquals(player.currentLocation,location))
            return true;
        var mailbox=player.mailbox;
        if(mailbox.Count<=0)return true;
        string mailId=mailbox[0];
        if(string.IsNullOrWhiteSpace(mailId)||mailId.Contains("passedOut",StringComparison.Ordinal)||
            mailId.Contains("Cooking",StringComparison.Ordinal))return true;
        Dictionary<string,string> mailData;
        try{mailData=DataLoader.Mail(Game1.content);}
        catch{return true;}
        if(!mailData.TryGetValue(mailId,out string? rawText)||string.IsNullOrWhiteSpace(rawText))return true;
        if(!HostMailAttachmentTextParser.TryParseSingleItemAttachment(rawText,out string itemKey,out int amount,
            out string strippedText,out bool randomChoiceCall))return true;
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

        // 以下进入接管范围：任何失败都必须保持邮箱未消费并阻止原版回退；非遗传/未映射邮件未创建物品、未消耗随机数。
        try
        {
            var originalMailbox=mailbox.ToArray();
            bool headMatches=originalMailbox.Length>0&&
                string.Equals(originalMailbox[0],mailId,StringComparison.Ordinal);
            bool unique=originalMailbox.Count(entry=>string.Equals(entry,mailId,StringComparison.Ordinal))==1;
            if(!HostMailAttachmentIdentity.CanClaim(headMatches,unique,player.mailReceived.Contains(mailId)))
                return Fail("mail-state-unsupported",log,false);
            if(blocked||save==null||transactions==null||secret==null||secret.Length<32||
                !save.CanBeginTransaction||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
                return Fail("mail-host-unavailable",log,false);
            var offerView=SmapiRewardOfferTemplate.CreatePlainObjectView(parsedData);
            int maxStack=offerView.MaximumStackSize;
            if(maxStack<=1||amount>maxStack)return Fail("mail-quantity-invalid",log,false);
            var rawSnapshot=save.Store.Read();
            string saveId=rawSnapshot.SaveId;
            if(string.IsNullOrWhiteSpace(saveId)||!core.TryRestoreSave(saveId,rawSnapshot,out var coreState)||
                coreState==null)
                return Fail("mail-save-unavailable",log,false);
            var scan=SmapiJointInventoryScanner.Scan(player,saveId,0,core.Bindings,coreState.Lifecycle.Find,
                out var observations,null,coreState.Lifecycle.FindCarrier,core.InheritanceDefinitions);
            if(scan.Snapshot==null||scan.Issues.Count!=0)
                return Fail("mail-inventory-scan-failed",log,false);
            string playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
            var inventorySlots=BuildInventorySlots(player,playerContainer,scan.Snapshot,offerView,maxStack);
            if(inventorySlots==null)return Fail("mail-inventory-scan-failed",log,false);
            long tick;
            try{tick=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);}
            catch(OverflowException){return Fail("mail-invalid-request",log,false);}
            var request=new HostMailAttachmentRequest
            {
                SaveId=saveId,AbsoluteDay=Game1.stats.DaysPlayed,
                Time=new GeneticTime("stardew:"+saveId,tick),PlayerContainerId=playerContainer,
                PlayerUniqueId=player.UniqueMultiplayerID,InventorySlotCount=inventorySlots.Count,
                HostReady=true,HostMainPlayer=true,MailId=mailId,QualifiedItemId=parsedData.QualifiedItemId,
                Category=parsedData.Category,Quantity=amount,ItemView=offerView,
                InventorySlots=inventorySlots
            };
            var plan=HostMailAttachmentPlanner.Prepare(core,save.Store,scan.Snapshot,observations,secret,
                request,resolveSource);
            if(plan.Status!=HostMailAttachmentStatus.Prepared||plan.Evidence==null)
                return Fail(plan.ErrorCode??"mail-core-prepare-failed",log,
                    plan.ErrorCode=="mail-inventory-full",player);

            // 仅在规划确认可执行后才构造一次运行时模板（唯一一次 ItemRegistry.Create 随机消耗）；
            // 容量不足/规划拒绝/来源失败不构造对象、不消耗随机数，新槽物理写入复用该模板。
            SObject template;
            try
            {
                if(ItemRegistry.Create(itemKey,1) is not SObject created||ReferenceEquals(created,null))
                    return Fail("mail-item-unsupported",log,false);
                if(!SmapiRewardOfferTemplate.MatchesRuntimeTemplate(created,parsedData,offerView,1))
                    return Fail("mail-item-unsupported",log,false);
                template=created;
            }
            catch{return Fail("mail-item-unsupported",log,false);}
            var mailReceived=player.mailReceived;
            bool SessionMatches()=>Context.IsMainPlayer&&Game1.player!=null&&
                ReferenceEquals(Game1.player,player)&&ReferenceEquals(Game1.currentLocation,location)&&
                ReferenceEquals(player.currentLocation,location)&&Constants.SaveFolderName==saveId;
            bool MatchesSequence(IReadOnlyList<string> expected)=>
                mailbox.Count==expected.Count&&expected.Select((value,index)=>
                    string.Equals(mailbox[index],value,StringComparison.Ordinal)).All(match=>match);
            bool CanApply()=>SessionMatches()&&MatchesSequence(originalMailbox)&&
                !mailReceived.Contains(mailId)&&mailbox.Count>0&&
                string.Equals(mailbox[0],mailId,StringComparison.Ordinal);
            bool attempt=false;
            var claimState=new HostSlotMutation(
                ()=>{
                    if(!CanApply())return false;
                    attempt=true;
                    mailbox.RemoveAt(0);
                    if(mailbox.Contains(mailId))return false;
                    mailReceived.Add(mailId);
                    return SessionMatches()&&mailbox.Count==originalMailbox.Length-1&&
                        !mailbox.Contains(mailId)&&mailReceived.Contains(mailId);
                },
                ()=>{
                    if(!attempt)return true;
                    if(!SessionMatches())return false;
                    if(mailReceived.Contains(mailId))mailReceived.Remove(mailId);
                    if(mailReceived.Contains(mailId))return false;
                    if(MatchesSequence(originalMailbox))return true;
                    if(mailbox.Count!=originalMailbox.Length-1)return false;
                    for(int i=1;i<originalMailbox.Length;i++)
                        if(!string.Equals(mailbox[i-1],originalMailbox[i],StringComparison.Ordinal))return false;
                    if(mailbox.Contains(mailId))return false;
                    mailbox.Insert(0,mailId);
                    return MatchesSequence(originalMailbox)&&!mailReceived.Contains(mailId);
                });
            Func<JointInventoryIntent,bool> validate=intent=>
                intent.Core.Id==plan.TransactionId&&
                HostMailAttachmentEvidenceCodec.MatchesIntent(plan.Evidence,intent);
            var status=transactions.Execute(player,plan.Prepared!,plan.Baseline!,plan.InventoryPlan!,plan.Guard!,
                _=>plan.QualifiedItemId,validate,
                context=>{
                    bool templateUsed=false;
                    return new SmapiJointPlayerInventory(player,context.SaveId,context.Bindings,context.Journal,
                        context.Baseline,context.Plan,context.Guard,context.Current,context.Candidate,
                        context.OutputItemId,context.Checkpoint,false,null,null,sideEffect:claimState,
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
                    log?.Invoke($"Mail attachment requires recovery: {mailId} / {plan.TransactionId}.");
                }
                return Fail(status==JointCommitStatus.RecoveryRequired
                    ?"mail-transaction-recovery-required":"mail-transaction-rejected",log,false);
            }
            lastRejection=null;
            if(randomChoiceCall)
            {
                try{Game1.random.Next(2);}
                catch{}
            }
            try
            {
                SmapiRewardReceiptFeedback.Apply(player,template,plan.QualifiedItemId,plan.Quantity,
                    plan.Allocations.Select(allocation=>(
                        (InventoryAddress)allocation.Address,allocation.TransferredQuantity,allocation.Merge)));
            }
            catch{}
            Game1.activeClickableMenu=new LetterViewerMenu(strippedText,mailId);
            return false;
        }
        catch(Exception ex)
        {
            save?.BlockTransactions();
            log?.Invoke($"Mail attachment failed; host writes suspended for recovery: {ex}");
            return false;
        }
    }

    private static void LogRejected(string errorCode,Action<string>? log)
    {
        if(errorCode=="mail-inventory-full")return;
        if(lastRejection==errorCode)return;
        lastRejection=errorCode;
        log?.Invoke($"Mail attachment rejected before claim: {errorCode}.");
    }

    private static bool Fail(string errorCode,Action<string>? log,bool inventoryFull,Farmer? player=null)
    {
        LogRejected(errorCode,log);
        try{Game1.playSound("cancel");}
        catch{}
        if(inventoryFull&&player!=null&&player.IsLocalPlayer&&player.isInventoryFull())
        {
            try{Game1.showRedMessage(Game1.content.LoadString("Strings\\StringsFromCSFiles:Crop.cs.588"));}
            catch{}
        }
        return false;
    }

    private static IReadOnlyList<HostMailAttachmentInventorySlot>? BuildInventorySlots(Farmer player,
        string playerContainer,GeneticInventorySnapshot baseline,HostStackView offerView,int maxStack)
    {
        int count=Math.Min(player.Items.Count,player.maxItems.Value);
        if(count<=0)return null;
        var baselineByAddress=baseline.Slots
            .Where(slot=>slot.Address.AdapterId==HostMailAttachmentIdentity.InventoryAdapterId&&
                slot.Address.ContainerId==playerContainer)
            .ToDictionary(slot=>slot.Address);
        var result=new List<HostMailAttachmentInventorySlot>(count);
        for(int index=0;index<count;index++)
        {
            var address=new InventoryAddress(HostMailAttachmentIdentity.InventoryAdapterId,playerContainer,
                index.ToString(CultureInfo.InvariantCulture));
            var actual=player.Items[index];
            baselineByAddress.TryGetValue(address,out var baselineSlot);
            if(actual==null)
            {
                if(baselineSlot!=null)return null;
                result.Add(new HostMailAttachmentInventorySlot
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
                result.Add(new HostMailAttachmentInventorySlot
                {
                    Address=address,Empty=false,MaterialId=baselineSlot.MaterialId,
                    Quantity=baselineSlot.Quantity,RuntimeStackCompatible=compatible,MaximumStackSize=slotMax
                });
            }
            else
            {
                if(SmapiBatchHook.IsManaged(actualItem))return null;
                result.Add(new HostMailAttachmentInventorySlot
                {
                    Address=address,Empty=false,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
                    MaximumStackSize=slotMax
                });
            }
        }
        return result.AsReadOnly();
    }

    /// <summary>
    /// 恢复最终确认：已读邮件保留领取标记，或邮箱中不再存在该邮件，或更晚游戏日已可重新投递；
    /// 同日未读且标记缺失保持阻断，历史领取状态不强制约束未来新投递。
    /// </summary>
    internal static bool VerifyCommittedClaim(HostMailAttachmentEvidence? evidence,CoreSaveState? committed,
        string? saveId)
    {
        if(evidence==null||committed==null||string.IsNullOrWhiteSpace(saveId)||
            !Context.IsWorldReady||!Context.IsMainPlayer||Game1.player==null)return false;
        long transactionDay=-1;
        if(!HostMailAttachmentEvidenceCodec.TryGetTransactionDay(committed,saveId,evidence.MaterialId,
            out transactionDay))return false;
        return HostMailAttachmentIdentity.MatchesCommittedClaim(
            Game1.player.mailReceived.Contains(evidence.MailId),
            Game1.player.mailbox.Contains(evidence.MailId),transactionDay,Game1.stats.DaysPlayed);
    }

    /// <summary>
    /// 回滚/未持久化尾项证明：必须证明原邮件仍以唯一未读首条保留在邮箱；
    /// 邮件消失、已读、重复或被替换均保持阻断。
    /// </summary>
    internal static bool VerifyBeforeClaim(HostMailAttachmentEvidence? evidence)
    {
        if(evidence==null||!Context.IsWorldReady||!Context.IsMainPlayer||Game1.player==null)return false;
        var mailbox=Game1.player.mailbox;
        bool headUnique=mailbox.Count>0&&
            string.Equals(mailbox[0],evidence.MailId,StringComparison.Ordinal)&&
            mailbox.Count(entry=>string.Equals(entry,evidence.MailId,StringComparison.Ordinal))==1;
        return HostMailAttachmentIdentity.MatchesBeforeClaim(
            Game1.player.mailReceived.Contains(evidence.MailId),headUnique);
    }
}
