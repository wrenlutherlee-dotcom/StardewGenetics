using System.Globalization;
using Microsoft.Xna.Framework;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using SObject=StardewValley.Object;

namespace StardewGenetics.Host;

/// <summary>
/// B8.2 原版自然生成采集物拾取接管：主玩家本地交互入口、原版品质/采集数量与职业语义、
/// 联合库存与自然实体移除、逆序补偿及恢复证明。未映射/非自然/玩家种植采集类作物保持原版。
/// </summary>
internal static class SmapiWildForagePickupHook
{
    private static Func<GameLocation,int,int,Farmer,bool?>? callback;

    /// <summary>
    /// Alpha.2 当前版本范围冻结：普通野外采集及地图自然刷新来源暂不开放遗传初始化。
    /// 保留分类、规划、证据与恢复观察代码用于旧存档和历史恢复日志兼容，仅关闭运行时接管入口。
    /// </summary>
    internal static bool WildForageGeneticsTakeoverEnabled=>false;

    internal static void Install(Harmony harmony,Func<GameLocation,int,int,Farmer,bool?> handle)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(handle);
        var target=SmapiHarmonyTargets.Declared(typeof(GameLocation),nameof(GameLocation.checkAction),
            new[]{typeof(xTile.Dimensions.Location),typeof(xTile.Dimensions.Rectangle),typeof(Farmer)});
        callback=handle;
        harmony.Patch(target,prefix:new HarmonyMethod(typeof(SmapiWildForagePickupHook),nameof(Prefix)));
    }

    /// <summary>在玩家主动交互入口处仅拦截符合接管条件的自然采集物；返回 null 表示保留原版方法。</summary>
    private static bool Prefix(GameLocation __instance,xTile.Dimensions.Location tileLocation,
        xTile.Dimensions.Rectangle viewport,Farmer who,ref bool __result)
    {
        var handler=callback;
        if(handler==null)return true;
        bool? outcome;
        try{outcome=handler(__instance,tileLocation.X,tileLocation.Y,who);}
        catch{return true;}
        if(outcome==null)return true;
        __result=outcome.Value;
        return false;
    }

    /// <summary>尝试接管一次自然采集物拾取；null 表示不属于接管范围并保留原版。</summary>
    internal static bool? TryPickup(GameLocation? location,int tileX,int tileY,Farmer? who,
        GeneticsCore? core,HostSaveSession? save,HostJointTransactionExecutor? transactions,byte[]? secret,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource,bool blocked,
        Action<string>? log)
    {
        if(!WildForageGeneticsTakeoverEnabled)return null;
        if(location==null||who==null||core?.Bindings==null||tileX<0||tileY<0)return null;
        var tile=new Vector2(tileX,tileY);
        if(!location.objects.TryGetValue(tile,out var spawned)||spawned==null)return null;
        bool takeover=false;
        try
        {
            var facts=BuildFacts(location,spawned,who,tile);
            if(HostWildForagePickupClassifier.ClassifyBranch(core.Bindings,facts)!=HostWildForageBranchDecision.Takeover)
                return null;
            if(!facts.HasGeneticBinding)
            {
                // 未绑定遗传身份的普通映射采集物：宿主不可用时放行原版，避免阻塞普通拾取；
                // 已绑定材料仍走 fail-closed 接管路径以保护遗传身份。
                bool hostAvailable=!blocked&&save!=null&&transactions!=null&&
                    secret!=null&&secret.Length>=32&&save.CanBeginTransaction&&
                    Context.IsWorldReady&&Context.IsMainPlayer;
                if(!hostAvailable)return null;
            }
            takeover=true;
            return HandleTakeover(location,spawned,tile,who,core,save,transactions,secret,resolveSource,blocked,log);
        }
        catch(Exception ex)
        {
            if(takeover)
            {
                save?.BlockTransactions();
                log?.Invoke($"Wild forage pickup failed; host writes suspended for recovery: {ex}");
                return false;
            }
            log?.Invoke($"Wild forage classification unavailable; vanilla path retained: {ex}");
            return null;
        }
    }

    private static HostWildForageFacts BuildFacts(GameLocation location,SObject spawned,Farmer who,Vector2 tile)
    {
        bool errorItem;
        try{errorItem=ItemRegistry.GetDataOrErrorItem(spawned.QualifiedItemId).IsErrorItem;}
        catch{errorItem=true;}
        bool plain=spawned.GetType()==typeof(SObject)||spawned.GetType()==typeof(ColoredObject);
        bool mainPlayer=Context.IsWorldReady&&Context.IsMainPlayer&&Game1.player!=null&&
            ReferenceEquals(who,Game1.player)&&ReferenceEquals(Game1.currentLocation,location)&&
            ReferenceEquals(who.currentLocation,location)&&Game1.activeClickableMenu==null;
        bool specialReceipt=HostWildForagePickupClassifier.HasSpecialReceiptBehavior(
            spawned.QualifiedItemId,spawned.specialItem,spawned.IsRecipe,spawned.SetFlagOnPickup!=null,
            spawned.Category==-2||spawned.Type=="Minerals"||spawned.Type=="Arch");
        return new HostWildForageFacts
        {
            QualifiedItemId=spawned.QualifiedItemId??string.Empty,
            ObjectType=spawned.Type,
            IsSpawnedObject=spawned.IsSpawnedObject,
            IsErrorItem=errorItem,
            IsBigCraftable=spawned.bigCraftable.Value,
            PlainSupportedType=plain,
            IsQuestItem=spawned.questItem.Value,
            SpecialVariable=spawned.SpecialVariable,
            Stack=spawned.Stack,
            HasGeneticBinding=SmapiBatchHook.IsManaged(spawned),
            HasSpecialReceiptBehavior=specialReceipt,
            HostMainPlayer=mainPlayer,
            PersistentLocation=IsPersistentLocation(location),
            RidingHorse=who.isRidingHorse(),
            FestivalEventActive=Game1.eventUp||location.currentEvent!=null,
            OtherInteractionPossible=HasOtherInteraction(location,who,tile)
        };
    }

    private static bool HasOtherInteraction(GameLocation location,Farmer who,Vector2 tile)
    {
        if(who.IsSitting())return true;
        if(who.Tile==tile)return true;
        if(location.NameOrUniqueName=="SkullCave"||location.Name=="LewisBasement"||
            location.Name=="AbandonedJojaMart")return true;
        var rect=new Rectangle((int)tile.X*64,(int)tile.Y*64,64,64);
        foreach(var building in location.buildings)
            if(building!=null&&(building.occupiesTile(tile)||building.occupiesTile(tile,true)))return true;
        foreach(var farmer in location.farmers)
            if(farmer!=null&&!ReferenceEquals(farmer,who)&&farmer.GetBoundingBox().Intersects(rect))return true;
        foreach(var character in location.characters)
            if(character!=null&&!character.IsMonster&&character.GetBoundingBox().Intersects(rect))return true;
        foreach(var clump in location.resourceClumps)
            if(clump!=null&&clump.getBoundingBox().Intersects(rect))return true;
        // 原版对象分支成功时先于以下交互返回；容量不足时会继续落入这些分支。
        // 同格存在后置交互时保留原版完整路径，避免接管失败跳过原版行为。
        if(!string.IsNullOrEmpty(location.doesTileHaveProperty((int)tile.X,(int)tile.Y,"Action","Buildings")))
            return true;
        foreach(var furniture in location.furniture)
            if(furniture!=null&&furniture.furniture_type.Value!=12&&
                furniture.boundingBox.Value.Contains((int)tile.X*64,(int)tile.Y*64))return true;
        foreach(var seat in location.mapSeats)
            if(seat!=null&&seat.OccupiesTile((int)tile.X,(int)tile.Y)&&!seat.IsBlocked(location))return true;
        if(location.terrainFeatures.TryGetValue(tile,out var feature)&&feature!=null&&
            (feature is Tree||feature is HoeDirt dirt&&dirt.crop!=null))return true;
        if(location.largeTerrainFeatures!=null)
            foreach(var large in location.largeTerrainFeatures)
                if(large is Bush or Tent&&large.getBoundingBox().Intersects(rect))return true;
        return false;
    }

    private static bool? HandleTakeover(GameLocation location,SObject spawned,Vector2 tile,Farmer who,
        GeneticsCore core,HostSaveSession? save,HostJointTransactionExecutor? transactions,byte[]? secret,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource,bool blocked,
        Action<string>? log)
    {
        who.ignoreItemConsumptionThisFrame=false;
        if(blocked||save==null||transactions==null||secret==null||secret.Length<32||
            !Context.IsWorldReady||!Context.IsMainPlayer||Game1.player==null||
            !ReferenceEquals(who,Game1.player)||!ReferenceEquals(Game1.currentLocation,location)||
            !ReferenceEquals(who.currentLocation,location))
            return Fail("wild-host-unavailable",log,false);
        if(!save.CanBeginTransaction)return Fail("wild-host-unavailable",log,false);
        try
        {
            var rawSnapshot=save.Store.Read();
            string saveId=rawSnapshot.SaveId;
            if(string.IsNullOrWhiteSpace(saveId)||!core.TryRestoreSave(saveId,rawSnapshot,out var coreState)||
                coreState==null)
                return Fail("wild-save-unavailable",log,false);
            var scan=SmapiJointInventoryScanner.Scan(who,saveId,0,core.Bindings,
                coreState.Lifecycle.Find,out var observations,null,coreState.Lifecycle.FindCarrier,
                core.InheritanceDefinitions);
            if(scan.Snapshot==null||scan.Issues.Count!=0)
                return Fail("wild-inventory-scan-failed",log,false);

            // 严格保持原版品质与采集者职业随机调用顺序：先品质随机，再 20% 额外采集判定。
            var random=Utility.CreateDaySaveRandom(tile.X,tile.Y*777f);
            bool isForage=spawned.isForage();
            int quality=isForage
                ?location.GetHarvestSpawnedObjectQuality(who,true,spawned.TileLocation,random)
                :spawned.Quality;
            if(quality is not (0 or 1 or 2 or 4))return Fail("wild-quantity-invalid",log,false);
            bool gathererRoll=false;
            if(who.professions.Contains(13))gathererRoll=random.NextDouble()<0.2;
            bool interior=location.isFarmBuildingInterior();
            int desiredQuantity=1+(gathererRoll&&!spawned.questItem.Value&&!interior?1:0);
            var observedColor=spawned is ColoredObject colored
                ?new FlowerColor(colored.color.Value.R,colored.color.Value.G,colored.color.Value.B):null;
            var sourceView=SmapiItemFingerprint.View(spawned);
            Item? template;
            try
            {
                template=spawned.getOne();
                if(template==null||ReferenceEquals(template,spawned)||template is not SObject templateObject||
                    template.QualifiedItemId!=spawned.QualifiedItemId||template.Stack!=1||
                    template.modData.ContainsKey(SmapiMaterialBinding.Key)||
                    template.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key))
                    return Fail("wild-item-unsupported",log,false);
                templateObject.Quality=quality;
                if(templateObject.GetType()!=spawned.GetType())
                    return Fail("wild-item-unsupported",log,false);
            }
            catch(Exception)
            {
                return Fail("wild-item-unsupported",log,false);
            }
            int outputMaxStack=template.maximumStackSize();
            if(outputMaxStack<=1)return Fail("wild-item-unsupported",log,false);
            string playerContainer="player:"+who.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
            var outputView=sourceView with {Quality=quality};
            var inventorySlots=BuildInventorySlots(who,playerContainer,scan.Snapshot,template,outputView,outputMaxStack);
            if(inventorySlots==null)return Fail("wild-inventory-scan-failed",log,false);
            long tick;
            try{tick=checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);}
            catch(OverflowException){return Fail("wild-invalid-request",log,false);}
            var time=new GeneticTime("stardew:"+saveId,tick);
            var request=new HostWildForagePickupRequest
            {
                SaveId=saveId,AbsoluteDay=Game1.stats.DaysPlayed,Time=time,
                PlayerContainerId=playerContainer,PlayerUniqueId=who.UniqueMultiplayerID,
                InventorySlotCount=inventorySlots.Count,HostReady=true,HostMainPlayer=true,
                LocationUniqueName=location.NameOrUniqueName,TileX=(int)tile.X,TileY=(int)tile.Y,
                QualifiedItemId=spawned.QualifiedItemId,ItemView=sourceView,Quality=quality,
                DesiredQuantity=desiredQuantity,ObservedFlowerColor=observedColor,
                InventorySlots=inventorySlots
            };
            var plan=HostWildForagePickupPlanner.Prepare(core,save.Store,scan.Snapshot,observations,
                secret,request,resolveSource);
            if(plan.Status!=HostWildForagePickupStatus.Prepared||plan.Evidence==null)
                return Fail(plan.ErrorCode??"wild-core-prepare-failed",log,
                    plan.ErrorCode=="wild-inventory-full",who);
            var removal=CreateRemovalMutation(plan,location,spawned,saveId);
            if(removal==null)return Fail("wild-entity-unavailable",log,false);
            Func<JointInventoryIntent,bool> validate=intent=>
                intent.Core.Id==plan.TransactionId&&
                HostWildForagePickupEvidenceCodec.MatchesIntent(plan.Evidence,intent);
            var status=transactions.Execute(who,plan.Prepared!,plan.Baseline!,plan.InventoryPlan!,plan.Guard!,
                _=>plan.QualifiedItemId,validate,
                context=>new SmapiJointPlayerInventory(who,context.SaveId,context.Bindings,context.Journal,
                    context.Baseline,context.Plan,context.Guard,context.Current,context.Candidate,
                    context.OutputItemId,context.Checkpoint,false,null,null,sideEffect:removal,
                    carrierCurrent:context.CurrentCarrier,carrierCandidate:context.CandidateCarrier,
                    inheritance:context.Inheritance,
                    outputItemFactory:change=>CreateBoundOutput(template,quality,plan,change,
                        context.Candidate,context.SaveId)));
            if(status!=JointCommitStatus.Committed)
            {
                if(status==JointCommitStatus.RecoveryRequired)
                {
                    save.BlockTransactions();
                    log?.Invoke($"Wild forage pickup requires recovery: {plan.TransactionId}.");
                }
                try{Game1.playSound("cancel");}catch{}
                return false;
            }
            ApplyFeedback(location,spawned,template,who,plan,interior);
            return true;
        }
        catch(Exception ex)
        {
            save.BlockTransactions();
            log?.Invoke($"Wild forage pickup failed; host writes suspended for recovery: {ex}");
            try{Game1.playSound("cancel");}catch{}
            return false;
        }
    }

    private static IReadOnlyList<HostWildForageInventorySlot>? BuildInventorySlots(Farmer player,
        string playerContainer,GeneticInventorySnapshot baseline,Item template,HostStackView outputView,
        int outputMaxStack)
    {
        int count=Math.Min(player.Items.Count,player.maxItems.Value);
        if(count<=0)return null;
        var baselineByAddress=baseline.Slots
            .Where(slot=>slot.Address.AdapterId==HostWildForageIdentity.InventoryAdapterId&&
                slot.Address.ContainerId==playerContainer)
            .ToDictionary(slot=>slot.Address);
        var result=new List<HostWildForageInventorySlot>(count);
        for(int index=0;index<count;index++)
        {
            var address=new InventoryAddress(HostWildForageIdentity.InventoryAdapterId,playerContainer,
                index.ToString(CultureInfo.InvariantCulture));
            var actual=player.Items[index];
            baselineByAddress.TryGetValue(address,out var baselineSlot);
            if(actual==null)
            {
                if(baselineSlot!=null)return null;
                result.Add(new HostWildForageInventorySlot
                {
                    Address=address,Empty=true,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
                    MaximumStackSize=outputMaxStack
                });
                continue;
            }
            if(actual is not Item actualItem)return null;
            int slotMax=actualItem.maximumStackSize();
            if(slotMax<=0)slotMax=outputMaxStack;
            if(baselineSlot!=null)
            {
                if(!SmapiBatchHook.IsManaged(actualItem)||actualItem.Stack!=baselineSlot.Quantity)return null;
                bool compatible=HostStackContract.IsMergeCompatible(outputView,
                    SmapiItemFingerprint.View(actualItem),
                    SmapiBatchHook.VanillaCompatible(actualItem,template));
                result.Add(new HostWildForageInventorySlot
                {
                    Address=address,Empty=false,MaterialId=baselineSlot.MaterialId,
                    Quantity=baselineSlot.Quantity,RuntimeStackCompatible=compatible,
                    MaximumStackSize=slotMax
                });
            }
            else
            {
                if(SmapiBatchHook.IsManaged(actualItem))return null;
                result.Add(new HostWildForageInventorySlot
                {
                    Address=address,Empty=false,MaterialId=null,Quantity=0,
                    RuntimeStackCompatible=false,MaximumStackSize=slotMax
                });
            }
        }
        return result.AsReadOnly();
    }

    /// <summary>为新建空槽产出从同一采集物模板克隆并绑定新始祖身份的独立物品。</summary>
    private static Item? CreateBoundOutput(Item template,int quality,HostWildForagePickupPlan plan,
        InventorySlotChange change,Func<string,TrackedMaterial?> candidate,string saveId)
    {
        if(template==null||plan.Evidence is not { } evidence||change==null||change.Before!=null||
            change.After is not { } after||after.MaterialId!=plan.MaterialId||after.Quantity<=0||
            change.OutputQuality!=quality||change.OutputFlowerColor!=plan.ObservedFlowerColor||
            !Context.IsMainPlayer||Game1.player==null)
            return null;
        try
        {
            if(template.getOne() is not SObject item||ReferenceEquals(item,template)||
                item.GetType()!=template.GetType()||item.QualifiedItemId!=plan.QualifiedItemId||
                item.modData.ContainsKey(SmapiMaterialBinding.Key)||
                item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key))
                return null;
            item.Stack=after.Quantity;
            item.Quality=quality;
            item.IsSpawnedObject=false;
            item.TileLocation=Vector2.Zero;
            if(item.Stack!=after.Quantity||item.Stack>item.maximumStackSize())return null;
            string stable=SmapiItemFingerprint.Compute(item,true);
            if(stable!=evidence.OutputItemFingerprint)return null;
            if(!SmapiMaterialBinding.TryBind(item,saveId,after.MaterialId,after.Quantity,
                SmapiItemFingerprint.Compute(item),null,candidate,plan.SpeciesId,
                GeneticMaterialKind.Individual))return null;
            return SmapiMaterialBinding.Resolve(item,saveId,candidate,plan.SpeciesId,
                GeneticMaterialKind.Individual).Status==MaterialBindingStatus.Resolved?item:null;
        }
        catch{return null;}
    }

    private static HostSlotMutation? CreateRemovalMutation(HostWildForagePickupPlan plan,
        GameLocation location,SObject spawned,string saveId)
    {
        if(plan.Evidence is not { } evidence)return null;
        var tile=new Vector2(evidence.TileX,evidence.TileY);
        var player=Game1.player;
        if(player==null)return null;
        bool attempted=false;
        bool SessionMatches()=>Context.IsMainPlayer&&Game1.player!=null&&
            ReferenceEquals(Game1.player,player)&&Constants.SaveFolderName==saveId&&
            ReferenceEquals(Game1.currentLocation,location)&&
            ReferenceEquals(player.currentLocation,location);
        bool LocationAvailable()=>ReferenceEquals(GetUniquePersistentLocation(evidence.LocationName),location)&&
            string.Equals(location.NameOrUniqueName,evidence.LocationName,StringComparison.Ordinal);
        bool SourceMatches()=>!SmapiBatchHook.IsManaged(spawned)&&spawned.IsSpawnedObject&&
            spawned.Stack==1&&spawned.SpecialVariable==0&&!spawned.questItem.Value&&
            spawned.QualifiedItemId==evidence.QualifiedItemId&&
            SmapiItemFingerprint.Compute(spawned,true)==evidence.SourceItemFingerprint;
        bool CanApply()=>LocationAvailable()&&SessionMatches()&&spawned.TileLocation==tile&&
            location.objects.TryGetValue(tile,out var current)&&ReferenceEquals(current,spawned)&&SourceMatches();
        return new HostSlotMutation(
            ()=>{
                if(!CanApply())return false;
                attempted=true;
                location.objects.Remove(tile);
                return !location.objects.ContainsKey(tile);
            },
            ()=>{
                if(!attempted)return true;
                if(!LocationAvailable()||!SessionMatches())return false;
                if(location.objects.TryGetValue(tile,out var current))
                    return ReferenceEquals(current,spawned)&&SourceMatches();
                if(!SourceMatches())return false;
                spawned.Location=location;
                spawned.TileLocation=tile;
                location.objects.Add(tile,spawned);
                return location.objects.TryGetValue(tile,out var restored)&&ReferenceEquals(restored,spawned);
            });
    }

    private static void ApplyFeedback(GameLocation location,SObject spawned,Item template,Farmer who,
        HostWildForagePickupPlan plan,bool interior)
    {
        // 事务已提交后才按原版顺序发放全部反馈；各反馈段隔离异常，避免单一表现/任务回调失败
        // 吞掉已提交采集应得的经验或 ItemsForaged 统计，也绝不回滚已提交事务。
        try
        {
            if(spawned.Quality!=plan.Quality)spawned.Quality=plan.Quality;
            if(who.IsLocalPlayer)
            {
                location.localSound("pickUpItem");
                DelayedAction.playSoundAfterDelay("coin",300);
            }
            who.animateOnce(279+who.FacingDirection);
            if(!interior&&spawned.isForage())location.OnHarvestedForage(who,spawned);
            else if(interior)who.gainExperience(0,5);
        }
        catch{}
        int extraUnits=plan.GathererExtraGranted?1:0;
        int baseUnits=Math.Max(0,plan.ActualQuantity-extraUnits);
        try
        {
            ApplyItemReceiptUnits(template,who,plan,0,baseUnits);
        }
        catch{}
        try
        {
            Game1.stats.ItemsForaged++;
        }
        catch{}
        if(extraUnits>0)
        {
            try
            {
                ApplyItemReceiptUnits(template,who,plan,baseUnits,extraUnits);
            }
            catch{}
            try
            {
                if(!interior)who.gainExperience(2,7);
            }
            catch{}
        }
        else if(plan.DesiredQuantity>plan.ActualQuantity&&who.IsLocalPlayer&&
            who.isInventoryFull()&&Game1.hudMessages.Count==0)
        {
            ShowInventoryFullMessage();
        }
    }

    /// <summary>
    /// 事务提交后按原版逐件 addItemToInventory 的接收语义补发 OnItemReceived/HUD/任务侧效应；
    /// 基础件先于 ItemsForaged，采集者额外件在其后，与两次原版添加调用逐件对应。
    /// 仅对已排除特殊领取行为的普通采集物执行。
    /// </summary>
    private static void ApplyItemReceiptUnits(Item template,Farmer who,HostWildForagePickupPlan plan,
        int startUnit,int unitCount)
    {
        if(template==null||who==null||plan.Allocations==null||unitCount<=0)return;
        int cumulative=0;
        foreach(var allocation in plan.Allocations)
        {
            if(allocation==null||allocation.Address==null||allocation.TransferredQuantity<=0)continue;
            int from=cumulative;
            int to=checked(cumulative+allocation.TransferredQuantity);
            cumulative=to;
            if(to<=startUnit)continue;
            if(from>=startUnit+unitCount)break;
            if(!int.TryParse(allocation.Address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,
                    out int slot)||slot<0||slot>=who.Items.Count)continue;
            var actual=who.Items[slot];
            if(actual==null||actual.QualifiedItemId!=plan.QualifiedItemId)continue;
            for(int unit=from;unit<to;unit++)
            {
                if(unit<startUnit||unit>=startUnit+unitCount)continue;
                bool firstOfNewSlot=!allocation.Merge&&unit==from;
                if(firstOfNewSlot)
                {
                    // 原版基础件直接进入空槽：OnItemReceived(槽位物品)，随后显示一次 HUD。
                    who.OnItemReceived(actual,1,null,true);
                    who.ShowItemReceivedHudMessageIfNeeded(actual,1);
                    continue;
                }
                // 合并与采集者额外件按原版使用独立 incoming 副本及当前实际堆叠。
                var incoming=template.getOne();
                if(incoming==null||ReferenceEquals(incoming,template))continue;
                incoming.Stack=1;
                if(incoming is SObject incomingObject)incomingObject.Quality=plan.Quality;
                who.OnItemReceived(incoming,1,actual,true);
                who.ShowItemReceivedHudMessageIfNeeded(incoming,1);
            }
        }
    }

    private static void ShowInventoryFullMessage()
    {
        try{Game1.showRedMessage(Game1.content.LoadString("Strings\\StringsFromCSFiles:Crop.cs.588"));}
        catch{}
    }

    private static bool? Fail(string errorCode,Action<string>? log,bool inventoryFull,Farmer? who=null)
    {
        if(inventoryFull)
        {
            // 原版 couldInventoryAcceptThisItem 仅在本地玩家、背包确实已满且当前无 HUD 消息时提示。
            if(who==null||who.IsLocalPlayer&&who.isInventoryFull()&&Game1.hudMessages.Count==0)
                ShowInventoryFullMessage();
        }
        else
        {
            try{Game1.playSound("cancel");}catch{}
        }
        if(errorCode.StartsWith("founder-",StringComparison.Ordinal)||
            errorCode.StartsWith("wild-",StringComparison.Ordinal))
            log?.Invoke($"Wild forage pickup rejected: {errorCode}.");
        return false;
    }

    /// <summary>自然采集物仅支持位于永久世界地点且名称唯一的地图；矿洞等临时关卡保留原版。</summary>
    internal static bool IsPersistentLocation(GameLocation location)=>location!=null&&
        ReferenceEquals(GetUniquePersistentLocation(location.NameOrUniqueName),location);

    internal static GameLocation? GetUniquePersistentLocation(string? locationName)
    {
        if(string.IsNullOrWhiteSpace(locationName))return null;
        GameLocation? persistent=null;
        int count=0;
        foreach(var location in Game1.locations)
        {
            if(location==null||location.NameOrUniqueName!=locationName)continue;
            persistent=location;
            count++;
        }
        if(count!=1||persistent==null)return null;
        var loaded=HostPlantSite.LoadedLocations()
            .Where(location=>location.NameOrUniqueName==locationName).ToArray();
        return loaded.Length==1&&ReferenceEquals(loaded[0],persistent)?persistent:null;
    }

    private static bool TryEntityFingerprint(SObject obj,HostWildForagePickupEvidence evidence,
        out string? fingerprint)
    {
        fingerprint=null;
        if(obj==null||(obj.GetType()!=typeof(SObject)&&obj.GetType()!=typeof(ColoredObject))||
            !obj.IsSpawnedObject||obj.Stack!=1||obj.SpecialVariable!=0||obj.questItem.Value||
            SmapiBatchHook.IsManaged(obj))return false;
        try
        {
            string stable=SmapiItemFingerprint.Compute(obj,true);
            fingerprint=HostWildForageIdentity.ComputeEntityFingerprint(stable,
                evidence.LocationName,evidence.TileX,evidence.TileY);
            return true;
        }
        catch(ArgumentException){return false;}
    }

    /// <summary>只读观察自然实体当前状态；地点不可用/主机会话不可用时返回 Unknown。</summary>
    internal static HostWildForageEntityState InspectOriginalForageState(
        HostWildForagePickupEvidence? evidence)
    {
        if(evidence==null||!Context.IsMainPlayer||Game1.player==null)
            return HostWildForageEntityState.Unknown;
        var location=GetUniquePersistentLocation(evidence.LocationName);
        if(location==null)return HostWildForageEntityState.Unknown;
        var tile=new Vector2(evidence.TileX,evidence.TileY);
        bool has=location.objects.TryGetValue(tile,out var value)&&value is SObject;
        string? actual=has&&value is SObject obj&&TryEntityFingerprint(obj,evidence,out var fingerprint)
            ?fingerprint:null;
        return HostWildForageEntityStateInspector.Classify(true,has,actual,evidence.EntityFingerprint);
    }

    /// <summary>加载/回滚证明：原自然实体必须仍以原始状态存在。</summary>
    internal static bool HasOriginalForagePresent(HostWildForagePickupEvidence? evidence)
        =>HostWildForageEntityStateInspector.MatchesBefore(InspectOriginalForageState(evidence));

    /// <summary>严格移除证明：用于未持久化/回滚路径，不接受同指纹未来刷新猜测。</summary>
    internal static bool HasOriginalForageRemoved(HostWildForagePickupEvidence? evidence)
        =>HostWildForageEntityStateInspector.MatchesRemoved(InspectOriginalForageState(evidence));
}
