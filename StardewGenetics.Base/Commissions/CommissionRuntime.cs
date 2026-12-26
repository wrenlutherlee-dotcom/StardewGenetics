using System.Globalization;
using System.Text.Json;
using Microsoft.Xna.Framework;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Extensions;
using StardewValley.GameData.Characters;
using StardewValley.GameData.SpecialOrders;
using StardewValley.Quests;
using StardewValley.SpecialOrders;
using StardewValley.SpecialOrders.Objectives;

namespace StardewGenetics.Base;

/// <summary>交付候选评估结果：合法、与目标委托相关但不合格，或与本委托无关。</summary>
internal enum CommissionItemEvaluation
{
    Unrelated=0,
    RelatedInvalid=1,
    Valid=2
}

/// <summary>一次候选交付评估；携带 Host 只读材料解析结果用于后续权威请求的预期身份。</summary>
internal sealed record CommissionItemMatch(
    CommissionItemEvaluation Evaluation,
    CommissionInstanceMetadata? Metadata,
    HostMaterialEntityLookup? Lookup,
    string? ReasonKey);

/// <summary>待交付目标：原版普通任务或特别订单实例。</summary>
internal sealed record CommissionDeliveryTarget(
    CommissionInstanceMetadata Metadata,
    ItemDeliveryQuest? NormalQuest,
    SpecialOrder? SpecialOrder,
    int Remaining,
    int Total);

/// <summary>特别订单候选刷新观察：记录原版刷新前同类型候选，用于后置仅在实际刷新后注入委托候选。</summary>
internal sealed record CommissionRefreshObservation(bool ForceRefresh,SpecialOrder[] BeforeOrders);

/// <summary>
/// Alpha R6 育种委托运行时：复用 Host 权威材料身份/事务、Base 内容配置与科研进度契约，
/// 在真实原版日常任务生成、特别订单候选刷新、NPC 交付与特别订单更新入口接入；
/// 不创建独立公告栏、任务引擎、订单仓库或经验体系。
/// </summary>
internal sealed class CommissionRuntime
{
    internal const string QuestModDataKey="StardewGenetics.Base/commission.instance.v1";
    internal const string QuestProgressKey="StardewGenetics.Base/commission.remaining.v1";
    internal const string QuestFriendshipKey="StardewGenetics.Base/commission.friendship.v1";
    internal const string SpecialOrderPreSelectedKey="StardewGenetics.Base/commission";

    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly CodexRuntime codex;
    private readonly CommissionContentProvider content;
    private readonly BaseFinalContentProvider finalContent;
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostCommissions? commissions;
    private IGeneticsHostEntityInspection? inspection;
    private IGeneticsQuery? query;
    private GeneticsCatalog? catalog;
    private bool saveLoaded;
    private bool hooksInstalled;
    private bool reconcilePending;
    private bool dailyCommissionRestorePending;
    private long tickCounter;
    private long nextReconcileTick;
    private long nextLocalReconcileTick;
    private readonly Dictionary<string,long> retryAfter=new(StringComparer.Ordinal);
    private readonly Dictionary<string,long> completionNoticeAfter=new(StringComparer.Ordinal);
    private readonly Dictionary<string,long> lastFeedbackTick=new(StringComparer.Ordinal);
    private readonly HashSet<string> settledExperiences=new(StringComparer.Ordinal);

    internal CommissionRuntime(IModHelper helper,IMonitor monitor,CodexRuntime codex,
        CommissionContentProvider content,BaseFinalContentProvider finalContent)
    {
        this.helper=helper??throw new ArgumentNullException(nameof(helper));
        this.monitor=monitor??throw new ArgumentNullException(nameof(monitor));
        this.codex=codex??throw new ArgumentNullException(nameof(codex));
        this.content=content??throw new ArgumentNullException(nameof(content));
        this.finalContent=finalContent??throw new ArgumentNullException(nameof(finalContent));
    }

    internal CommissionContentProvider Content=>content;

    private GeneticsBrowserText Text=>new(key=>helper.Translation.Get(key));

    private static bool Chinese=>LocalizedContentManager.CurrentLanguageCode==LocalizedContentManager.LanguageCode.zh;

    internal void SetHooksInstalled(bool installed)=>hooksInstalled=installed;

    internal void AttachHost(IGeneticsHostApi api,IGeneticsHostCommissions commissionApi,
        IGeneticsHostEntityInspection inspectionApi)
    {
        hostApi=api;
        commissions=commissionApi;
        inspection=inspectionApi;
        query=api.GetQuery();
        catalog=query?.GetCatalog();
    }

    internal void DetachHost()
    {
        hostApi=null;
        commissions=null;
        inspection=null;
        query=null;
        catalog=null;
        retryAfter.Clear();
        completionNoticeAfter.Clear();
        lastFeedbackTick.Clear();
        settledExperiences.Clear();
    }

    internal void OnContentInvalidated()
    {
        retryAfter.Clear();
        completionNoticeAfter.Clear();
        lastFeedbackTick.Clear();
        reconcilePending=true;
        nextReconcileTick=tickCounter;
        nextLocalReconcileTick=tickCounter;
    }

    internal void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if(state==HostSaveSessionState.Available)
        {
            reconcilePending=saveLoaded;
            nextReconcileTick=tickCounter;
            nextLocalReconcileTick=tickCounter;
        }
        retryAfter.Clear();
        completionNoticeAfter.Clear();
    }

    internal void OnSaveLoaded()
    {
        saveLoaded=true;
        reconcilePending=true;
        dailyCommissionRestorePending=true;
        nextReconcileTick=tickCounter;
        nextLocalReconcileTick=tickCounter;
        retryAfter.Clear();
        completionNoticeAfter.Clear();
        lastFeedbackTick.Clear();
        settledExperiences.Clear();
    }

    internal void OnReturnedToTitle()
    {
        saveLoaded=false;
        reconcilePending=false;
        dailyCommissionRestorePending=false;
        retryAfter.Clear();
        completionNoticeAfter.Clear();
        lastFeedbackTick.Clear();
        settledExperiences.Clear();
    }

    internal void OnDayStarted()
    {
        reconcilePending=true;
        nextReconcileTick=tickCounter;
        nextLocalReconcileTick=tickCounter;
        retryAfter.Clear();
        completionNoticeAfter.Clear();
    }

    internal void OnUpdateTicked()
    {
        tickCounter++;
        if(!saveLoaded)return;
        TryRestoreDailyCommissionAfterLoad();
        if(reconcilePending&&tickCounter>=nextReconcileTick&&CanOperate())
        {
            reconcilePending=false;
            nextReconcileTick=tickCounter+60;
            ReconcileSpecialOrders();
        }
        if(tickCounter>=nextLocalReconcileTick&&Context.IsWorldReady&&Context.IsMainPlayer&&
            Context.ScreenId==0&&CanRunLocalRewards())
        {
            nextLocalReconcileTick=tickCounter+60;
            ReconcileNormalQuests();
        }
    }

    /// <summary>
    /// 原版读档枚举器会在 Context.IsWorldReady 仍为 false 时调用 RefreshQuestOfTheDay，
    /// 此时日常委托后置无法替换原版任务；待存档真正可操作且 Host 就绪后按同一日期确定性 RNG
    /// 重新刷新一次，让育种委托在保存/重载后仍与原日初结果一致。未命中时保持原版结果。
    /// </summary>
    private void TryRestoreDailyCommissionAfterLoad()
    {
        if(!dailyCommissionRestorePending)return;
        if(!Context.IsWorldReady||!Context.IsMainPlayer||Context.ScreenId!=0||Game1.player==null)return;
        if(!hooksInstalled||hostApi==null||inspection==null||query==null||catalog==null||!catalog.RulesFrozen)return;
        var status=SafeStatus();
        if(status==null||!status.IsInitialized)return;
        if(!AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,Context.ScreenId!=0,
            requireSaveAvailable:false))
        {
            dailyCommissionRestorePending=false;
            return;
        }
        dailyCommissionRestorePending=false;
        try
        {
            var current=Game1.questOfTheDay;
            if(current!=null&&TryReadNormalMetadata(current,out _))return;
            Game1.RefreshQuestOfTheDay();
            var restored=Game1.questOfTheDay;
            if(restored!=null&&TryReadNormalMetadata(restored,out var metadata)&&metadata!=null)
            {
                monitor.Log($"Base breeding commission restored after save load: template={metadata.TemplateId}, npc={metadata.NpcId}, item={metadata.ItemId}, quantity={metadata.RequiredQuantity}.",
                    LogLevel.Trace);
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base daily breeding commission restore after save load failed safely: {ex.GetType().Name}",
                LogLevel.Trace);
        }
    }

    /// <summary>
    /// 原版 Billboard 接受每日任务时固定写入 daysLeft=2；育种委托接受完成后改回模板快照的期限
    /// （种子默认 2 天，收获物默认 7 天，官方模板按作物生长周期配置）。只在本次日任务刚接受时生效。
    /// </summary>
    internal void ApplyAcceptedNormalCommissionDeadline(Quest? quest)
    {
        try
        {
            if(quest==null||!quest.accepted.Value||
                quest.dayQuestAccepted.Value!=Game1.Date.TotalDays)return;
            if(!TryReadNormalMetadata(quest,out var metadata)||metadata==null)return;
            int deadlineDays=CommissionDeadlines.ForMetadata(metadata);
            if(deadlineDays<CommissionDeadlines.MinimumDays||
                deadlineDays>CommissionDeadlines.MaximumDays)return;
            if(quest.daysLeft.Value==deadlineDays)return;
            quest.daysLeft.Value=deadlineDays;
            monitor.Log($"Base breeding commission deadline applied after accepting: template={metadata.TemplateId}, days={deadlineDays}.",
                LogLevel.Trace);
        }
        catch(Exception ex)
        {
            monitor.Log($"Base breeding commission deadline application failed safely: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    private HostApiStatus? SafeStatus()
    {
        try{return hostApi?.GetStatus();}
        catch(Exception){return null;}
    }

    private bool CanOperate()
    {
        if(!saveLoaded||!hooksInstalled||hostApi==null||commissions==null||inspection==null||
            query==null||catalog==null||!catalog.RulesFrozen)return false;
        if(!Context.IsWorldReady||!Context.IsMainPlayer||Context.ScreenId!=0||Game1.player==null)
            return false;
        var status=SafeStatus();
        return status!=null&&AlphaRuntimePolicy.CanWriteLocalSinglePlayer(status,Context.IsMultiplayer,
            Context.ScreenId!=0,saveLoaded,Context.IsWorldReady,Context.IsMainPlayer,Game1.player!=null);
    }

    /// <summary>
    /// 仅执行 Base 本地奖励结算与任务完成收尾的上下文检查：不要求 Host 事务写入门禁开启，
    /// 用于已完成特别订单在托管清空后恢复原版奖励领取，以及普通任务已扣料但完成尚未确认的本地重试。
    /// </summary>
    private bool CanRunLocalRewards()
    {
        if(!saveLoaded||!hooksInstalled||hostApi==null||inspection==null||query==null||
            catalog==null||!catalog.RulesFrozen)return false;
        if(!Context.IsWorldReady||!Context.IsMainPlayer||Game1.player==null)return false;
        var status=SafeStatus();
        return status!=null&&AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,
            secondaryScreen:false,requireSaveAvailable:false)&&status.Role==HostMultiplayerRole.SinglePlayer;
    }

    private bool CanOfferContent()
    {
        if(!hooksInstalled||hostApi==null||inspection==null||query==null||catalog==null||!catalog.RulesFrozen)
            return false;
        if(!Context.IsWorldReady||!Context.IsMainPlayer||Context.ScreenId!=0||Game1.player==null)
            return false;
        var status=SafeStatus();
        return status!=null&&AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,
            Context.ScreenId!=0,requireSaveAvailable:false)&&status.Role==HostMultiplayerRole.SinglePlayer;
    }

    // ---------------------------------------------------------------------
    // 内容选择与生成
    // ---------------------------------------------------------------------

    private string CurrentSeasonKey()
    {
        try
        {
            string season=Game1.currentSeason ?? string.Empty;
            if(!string.IsNullOrWhiteSpace(season))return season.Trim().ToLowerInvariant();
        }
        catch(Exception){}
        return Game1.season.ToString().ToLowerInvariant();
    }

    private bool RequirementsMatch(CommissionTemplate template)
    {
        if((long)Game1.stats.DaysPlayed<template.MinDaysPlayed)return false;
        foreach(var mail in template.RequiredMail)
        {
            bool received=false;
            try{received=Game1.MasterPlayer?.hasOrWillReceiveMail(mail)==true;}
            catch(Exception){received=false;}
            if(!received)return false;
        }
        if(template.Seasons.Count>0)
        {
            string season=CurrentSeasonKey();
            if(!template.Seasons.Contains(season,StringComparer.Ordinal))return false;
        }
        return true;
    }

    private static bool SafeNpcData(string npcId,out StardewValley.GameData.Characters.CharacterData? data)
    {
        data=null;
        if(string.IsNullOrWhiteSpace(npcId))return false;
        try
        {
            if(!NPC.TryGetData(npcId,out data)||data==null)return false;
            if(!string.IsNullOrWhiteSpace(data.CanSocialize)&&!GameStateQuery.CheckConditions(data.CanSocialize))
                return false;
            return true;
        }
        catch(Exception)
        {
            data=null;
            return false;
        }
    }

    private bool NpcEligibleForNormalQuest(string npcId)
    {
        if(!SafeNpcData(npcId,out var data)||data==null)return false;
        try
        {
            bool deliveryAllowed=string.IsNullOrWhiteSpace(data.ItemDeliveryQuests)
                ?string.Equals(data.HomeRegion,"Town",StringComparison.OrdinalIgnoreCase)
                :GameStateQuery.CheckConditions(data.ItemDeliveryQuests);
            if(!deliveryAllowed)return false;
            if(data.Age==NpcAge.Child)return false;
            if(!Game1.player.friendshipData.ContainsKey(npcId))return false;
            if(string.Equals(Game1.player.spouse,npcId,StringComparison.Ordinal))return false;
            var npc=Game1.getCharacterFromName(npcId);
            return npc!=null&&!npc.IsInvisible;
        }
        catch(Exception){return false;}
    }

    private bool NpcEligibleForSpecialOrder(string npcId)=>SafeNpcData(npcId,out _);

    private List<CommissionTemplate> EligibleTemplates(CommissionCatalogSnapshot snapshot,CommissionType type)
    {
        var result=new List<CommissionTemplate>();
        foreach(var template in snapshot.Templates)
        {
            if(template.Type!=type||string.IsNullOrWhiteSpace(template.ItemId))continue;
            if(!RequirementsMatch(template))continue;
            bool npcOk=type==CommissionType.Normal
                ?NpcEligibleForNormalQuest(template.NpcId)
                :NpcEligibleForSpecialOrder(template.NpcId)&&!ActiveOrderUsesTemplate(template);
            if(!npcOk)continue;
            result.Add(template);
        }
        return result;
    }

    private bool ActiveOrderUsesTemplate(CommissionTemplate template)
    {
        try
        {
            var team=Game1.player?.team;
            if(team?.specialOrders==null)return false;
            string key=template.SpecialOrderKey;
            foreach(var order in team.specialOrders)
                if(order!=null&&string.Equals(order.questKey.Value,key,StringComparison.Ordinal))return true;
        }
        catch(Exception){}
        return false;
    }

    private static CommissionTemplate? PickWeighted(IReadOnlyList<CommissionTemplate> templates,Random random)
    {
        if(templates.Count==0)return null;
        long total=0;
        foreach(var template in templates)total+=Math.Max(1,template.Weight);
        if(total<=0)return null;
        double roll=random.NextDouble()*(double)total;
        long cursor=0;
        foreach(var template in templates)
        {
            cursor+=Math.Max(1,template.Weight);
            if(roll<cursor)return template;
        }
        return templates[^1];
    }

    /// <summary>原版日常任务生成后置候选：仅在原版当天本来会发布任务时，以配置概率替换为育种委托。</summary>
    internal Quest? OfferDailyCommission(Quest? vanilla)
    {
        try
        {
            if(!CanOfferContent()||vanilla==null)return vanilla;
            if(vanilla is ItemDeliveryQuest delivery&&delivery.modData.ContainsKey(QuestModDataKey))return vanilla;
            var snapshot=content.GetRuntimeCatalog();
            double chance=snapshot.Settings.NormalQuestChancePercent;
            if(chance<=0)return vanilla;
            var random=Utility.CreateDaySaveRandom(6151.0);
            if(random.NextDouble()*100.0>=chance)return vanilla;
            var eligible=EligibleTemplates(snapshot,CommissionType.Normal);
            if(eligible.Count==0)return vanilla;
            var template=PickWeighted(eligible,random);
            if(template==null)return vanilla;
            var quest=CreateDailyCommissionQuest(template,random);
            monitor.Log($"Base breeding commission offered on the daily board: template={template.Id}, npc={template.NpcId}, item={template.ItemId}, quantity={quest.number.Value}.",
                LogLevel.Trace);
            return quest;
        }
        catch(Exception ex)
        {
            monitor.Log($"Base daily breeding commission generation failed safely: {ex.GetType().Name}",LogLevel.Trace);
            return vanilla;
        }
    }

    /// <summary>
    /// 原版 RefreshQuestOfTheDay 在节日或节日前夕直接把当日委托设为 null 且不调用 getQuestOfTheDay；
    /// 其公共后置按同一日期确定性 RNG 单独尝试普通育种委托，成功后写入原版网络任务字段。
    /// </summary>
    internal void OfferFestivalDailyCommission()
    {
        try
        {
            if(!CanOfferContent()||!IsFestivalBlockedDay()||Game1.questOfTheDay!=null)return;
            var snapshot=content.GetRuntimeCatalog();
            double chance=snapshot.Settings.NormalQuestChancePercent;
            if(chance<=0)return;
            var random=Utility.CreateDaySaveRandom(6151.0);
            if(random.NextDouble()*100.0>=chance)return;
            var eligible=EligibleTemplates(snapshot,CommissionType.Normal);
            if(eligible.Count==0)return;
            var template=PickWeighted(eligible,random);
            if(template==null)return;
            var quest=CreateDailyCommissionQuest(template,random);
            quest.dailyQuest.Value=true;
            quest.reloadObjective();
            quest.reloadDescription();
            Game1.netWorldState.Value.SetQuestOfTheDay(quest);
            monitor.Log($"Base breeding commission offered on the festival daily board: template={template.Id}, npc={template.NpcId}, item={template.ItemId}, quantity={quest.number.Value}.",
                LogLevel.Trace);
        }
        catch(Exception ex)
        {
            monitor.Log($"Base festival daily breeding commission generation failed safely: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    private static bool IsFestivalBlockedDay()
    {
        try
        {
            return Utility.isFestivalDay()||Utility.isFestivalDay(Game1.dayOfMonth+1,Game1.season);
        }
        catch(Exception)
        {
            return false;
        }
    }

    private ItemDeliveryQuest CreateDailyCommissionQuest(CommissionTemplate template,Random random)
    {
        int quantity=template.QuantityMin+(template.QuantityMax>template.QuantityMin
            ?random.Next(template.QuantityMax-template.QuantityMin+1):0);
        string instanceId="normal:"+Game1.uniqueIDForThisGame.ToString(CultureInfo.InvariantCulture)+":"+
            Game1.stats.DaysPlayed.ToString(CultureInfo.InvariantCulture)+":"+template.Id;
        var metadata=CommissionMetadataCodec.Create(template,instanceId,quantity);
        var quest=new ItemDeliveryQuest(template.NpcId,template.ItemId);
        quest.number.Value=quantity;
        quest.moneyReward.Value=template.GoldReward;
        quest.rewardDescription.Value=null;
        quest.canBeCancelled.Value=true;
        quest._questTitle=FormatMetadataText(metadata,metadata.Title,metadata.RequiredQuantity,
            metadata.RequiredQuantity,2,CommissionType.Normal);
        quest._questDescription=FormatMetadataText(metadata,metadata.Description,metadata.RequiredQuantity,
            metadata.RequiredQuantity,2,CommissionType.Normal);
        quest._currentObjective=FormatMetadataText(metadata,metadata.Objective,metadata.RequiredQuantity,
            metadata.RequiredQuantity,2,CommissionType.Normal);
        quest.parts.Clear();
        quest.dialogueparts.Clear();
        quest.modData[QuestModDataKey]=CommissionMetadataCodec.Encode(metadata);
        quest.modData[QuestProgressKey]=quantity.ToString(CultureInfo.InvariantCulture);
        return quest;
    }

    /// <summary>
    /// 特别订单候选刷新前置观察：不拦截、不替换原版方法，只记录同类型候选引用，
    /// 供后置在原版实际完成候选刷新后按概率注入 1 个育种委托候选。
    /// </summary>
    internal CommissionRefreshObservation? ObserveSpecialOrderRefresh(bool forceRefresh)
    {
        try
        {
            if(!CanOfferContent())return null;
            var team=Game1.player?.team;
            if(team?.availableSpecialOrders==null)return null;
            var before=team.availableSpecialOrders
                .Where(order=>order!=null&&string.Equals(order.orderType.Value,"",StringComparison.Ordinal))
                .ToArray();
            return new CommissionRefreshObservation(forceRefresh,before);
        }
        catch(Exception ex)
        {
            monitor.Log($"Base special order refresh observation failed safely: {ex.GetType().Name}",LogLevel.Trace);
            return null;
        }
    }

    /// <summary>
    /// 特别订单候选刷新后置注入：原版方法完整保留资格、刷新、随机选择、重复限制与第三方候选；
    /// 仅在观察证明原版确实刷新时以独立确定性 RNG 按配置概率注入至多 1 个委托候选，
    /// 候选已满 2 个时替换最后一个同类型候选，绝不增加槽位；未触发时完全不改动原版结果。
    /// </summary>
    internal void InjectSpecialOrderCandidate(CommissionRefreshObservation observation)
    {
        if(observation==null||!CanOfferContent())return;
        var team=Game1.player?.team;
        if(team?.availableSpecialOrders==null)return;
        var after=team.availableSpecialOrders
            .Where(order=>order!=null&&string.Equals(order.orderType.Value,"",StringComparison.Ordinal))
            .ToArray();
        bool oldStillPresent=observation.BeforeOrders.Any(old=>
            team.availableSpecialOrders.Any(current=>ReferenceEquals(current,old)));
        bool refreshed=observation.BeforeOrders.Length>0
            ?!oldStillPresent&&(observation.ForceRefresh||after.Length>0)
            :observation.ForceRefresh||after.Length>0;
        if(!refreshed)return;
        var snapshot=content.GetRuntimeCatalog();
        double chance=snapshot.Settings.SpecialOrderChancePercent;
        if(chance<=0)return;
        var eligible=EligibleTemplates(snapshot,CommissionType.SpecialOrder);
        if(eligible.Count==0)return;
        var breedRandom=Utility.CreateRandom(Game1.uniqueIDForThisGame,
            (double)Game1.stats.DaysPlayed*1.3,7719.0);
        if(breedRandom.NextDouble()*100.0>=chance)return;
        var template=PickWeighted(eligible,breedRandom);
        if(template==null)return;
        int generationSeed=breedRandom.Next();
        if(team.availableSpecialOrders.Any(order=>order!=null&&
            string.Equals(order.orderType.Value,"",StringComparison.Ordinal)&&
            string.Equals(order.questKey.Value,template.SpecialOrderKey,StringComparison.Ordinal)))return;
        var order=SpecialOrder.GetSpecialOrder(template.SpecialOrderKey,generationSeed);
        if(order==null||!TryReadSpecialOrderMetadata(order,out _))return;
        var current=team.availableSpecialOrders
            .Where(candidate=>candidate!=null&&string.Equals(candidate.orderType.Value,"",StringComparison.Ordinal))
            .ToArray();
        if(current.Length>=2)
        {
            int removeIndex=-1;
            for(int index=team.availableSpecialOrders.Count-1;index>=0;index--)
            {
                var existing=team.availableSpecialOrders[index];
                if(existing!=null&&string.Equals(existing.orderType.Value,"",StringComparison.Ordinal))
                {
                    removeIndex=index;
                    break;
                }
            }
            if(removeIndex<0)return;
            team.availableSpecialOrders.RemoveAt(removeIndex);
        }
        team.availableSpecialOrders.Add(order);
        monitor.Log($"Base breeding special order offered: template={template.Id}, key={template.SpecialOrderKey}, seed={generationSeed}.",
            LogLevel.Trace);
    }

    /// <summary>原版 GetSpecialOrder 后置：为育种订单实例写入不可变元数据快照（保存在原版 preSelectedItems）。</summary>
    internal void OnSpecialOrderCreated(SpecialOrder? order)
    {
        try
        {
            if(order==null)return;
            var data=order.GetData();
            if(data?.CustomFields==null||!data.CustomFields.TryGetValue(
                BaseCommissionContent.SpecialOrderMetadataField,out var raw))return;
            if(!CommissionMetadataCodec.TryDecodeAssetSnapshot(raw,out var snapshot)||snapshot==null)return;
            string? itemId=ResolveItemId(snapshot.SpeciesId,snapshot.Role);
            if(string.IsNullOrWhiteSpace(itemId))return;
            int quantity=order.objectives?.FirstOrDefault(objective=>objective is DonateObjective)?.GetMaxCount()??0;
            if(quantity<=0)return;
            string key=order.questKey.Value??string.Empty;
            int seed=order.generationSeed.Value;
            string instanceId="order:"+key+":"+seed.ToString(CultureInfo.InvariantCulture)+":"+snapshot.TemplateId;
            var metadata=new CommissionInstanceMetadata
            {
                Version=BaseCommissionContent.MetadataVersion,
                InstanceId=instanceId,
                TemplateId=snapshot.TemplateId,
                Type="SpecialOrder",
                NpcId=snapshot.NpcId,
                SpeciesId=snapshot.SpeciesId,
                ItemId=itemId,
                Role=snapshot.Role,
                RequiredQuantity=quantity,
                Conditions=(snapshot.Conditions??new()).Where(condition=>condition!=null)
                    .Select(condition=>new CommissionConditionMetadata
                    {
                        EffectId=condition.EffectId??string.Empty,Min=condition.Min,Max=condition.Max
                    }).ToList(),
                GoldReward=snapshot.GoldReward,
                ExperienceReward=snapshot.ExperienceReward,
                FriendshipReward=snapshot.FriendshipReward,
                Title=new CommissionTextConfig{En=snapshot.Title?.En,Zh=snapshot.Title?.Zh},
                Description=new CommissionTextConfig{En=snapshot.Description?.En,Zh=snapshot.Description?.Zh},
                Objective=new CommissionTextConfig{En=snapshot.Objective?.En,Zh=snapshot.Objective?.Zh}
            };
            if(!metadata.Valid())return;
            order.preSelectedItems[SpecialOrderPreSelectedKey]=CommissionMetadataCodec.Encode(metadata);
        }
        catch(Exception ex)
        {
            monitor.Log($"Base special order commission metadata attachment failed safely: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    private string? ResolveItemId(string speciesId,string role)
    {
        if(catalog==null||string.IsNullOrWhiteSpace(speciesId)||string.IsNullOrWhiteSpace(role))return null;
        var ids=catalog.Bindings.Where(binding=>binding!=null&&
                string.Equals(binding.AdapterId,"stardew",StringComparison.Ordinal)&&
                binding.CarrierDefinitionId==null&&
                string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal)&&
                string.Equals(binding.Role,role,StringComparison.Ordinal)&&
                !string.IsNullOrWhiteSpace(binding.ObjectId)&&
                !(role==MaterialRoles.Seed&&binding.ObjectId.StartsWith("(O)"+BaseOfficialContent.SeedlingItemPrefix,StringComparison.Ordinal)))
            .Select(binding=>binding.ObjectId).Distinct(StringComparer.Ordinal).ToArray();
        return ids.Length==1?ids[0]:null;
    }

    private bool TryReadSpecialOrderMetadata(SpecialOrder? order,out CommissionInstanceMetadata? metadata)
    {
        metadata=null;
        if(order==null)return false;
        try
        {
            if(!order.preSelectedItems.TryGetValue(SpecialOrderPreSelectedKey,out var raw)||raw==null)
                return false;
            if(!CommissionMetadataCodec.TryDecode(raw,out metadata)||metadata==null)return false;
            if(metadata.ParsedType!=CommissionType.SpecialOrder)return false;
            return true;
        }
        catch(Exception){return false;}
    }

    private bool TryReadNormalMetadata(Quest? quest,out CommissionInstanceMetadata? metadata)
    {
        metadata=null;
        if(quest==null)return false;
        try
        {
            if(!quest.modData.TryGetValue(QuestModDataKey,out var raw))return false;
            if(!CommissionMetadataCodec.TryDecode(raw,out metadata)||metadata==null)return false;
            return metadata.ParsedType==CommissionType.Normal;
        }
        catch(Exception){return false;}
    }

    private int ReadNormalRemaining(Quest quest,CommissionInstanceMetadata metadata)
    {
        try
        {
            if(quest.modData.TryGetValue(QuestProgressKey,out var raw)&&
                int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out int remaining))
                return Math.Clamp(remaining,0,metadata.RequiredQuantity);
        }
        catch(Exception){}
        return metadata.RequiredQuantity;
    }

    // ---------------------------------------------------------------------
    // 显示文本（不显示内部效果 ID）
    // ---------------------------------------------------------------------

    private string ResolveItemDisplayName(string? itemId)
    {
        if(string.IsNullOrWhiteSpace(itemId))return Text.Text("commission.material.fallback");
        try
        {
            var data=ItemRegistry.GetData(itemId);
            if(data!=null&&!data.IsErrorItem&&!string.IsNullOrWhiteSpace(data.DisplayName))
                return data.DisplayName;
        }
        catch(Exception){}
        return Text.Text("commission.material.fallback");
    }

    private string ResolveSpeciesDisplayName(CommissionInstanceMetadata metadata)
    {
        string name=Text.DisplaySpeciesName(metadata.SpeciesId);
        string unknown=Text.Text("species.unknown");
        if(!string.IsNullOrWhiteSpace(name)&&!string.Equals(name,unknown,StringComparison.Ordinal)&&
            !string.Equals(name,"species.unknown",StringComparison.Ordinal))return name;
        return ResolveItemDisplayName(metadata.ItemId);
    }

    private string ResolveNpcDisplayName(string npcId)
    {
        if(string.IsNullOrWhiteSpace(npcId))return Text.Text("commission.npc.fallback");
        try
        {
            string name=NPC.GetDisplayName(npcId);
            if(!string.IsNullOrWhiteSpace(name)&&!string.Equals(name,npcId,StringComparison.Ordinal))return name;
        }
        catch(Exception){}
        return Text.SafeText("commission.npc.fallback",npcId);
    }

    private string TraitLabel(string effectId)
    {
        string shortId=GeneticsBrowserText.ShortId(effectId);
        if(!string.IsNullOrWhiteSpace(shortId))
        {
            try
            {
                if(helper.Translation.ContainsKey("trait.effect."+shortId))
                    return Text.Text("trait.effect."+shortId);
            }
            catch(Exception){}
        }
        return Text.Text("commission.condition.trait-fallback");
    }

    private string FormatConditions(IReadOnlyList<CommissionConditionMetadata>? conditions)
    {
        if(conditions==null||conditions.Count==0)return Text.Text("commission.condition.none");
        var parts=new List<string>();
        foreach(var condition in conditions)
        {
            if(condition==null||string.IsNullOrWhiteSpace(condition.EffectId))continue;
            string label=TraitLabel(condition.EffectId);
            string min=condition.Min.HasValue?condition.Min.Value.ToString("0.##",CultureInfo.InvariantCulture):"";
            string max=condition.Max.HasValue?condition.Max.Value.ToString("0.##",CultureInfo.InvariantCulture):"";
            if(condition.Min.HasValue&&condition.Max.HasValue)
                parts.Add(Text.Format("commission.condition.between",label,min,max));
            else if(condition.Min.HasValue)
                parts.Add(Text.Format("commission.condition.at-least",label,min));
            else if(condition.Max.HasValue)
                parts.Add(Text.Format("commission.condition.at-most",label,max));
        }
        return parts.Count==0?Text.Text("commission.condition.none"):
            string.Join(Text.Text("commission.condition.separator"),parts);
    }

    private string FormatRewards(CommissionInstanceMetadata metadata)
    {
        if(metadata.FriendshipReward>0)
            return Text.Format("commission.rewards.friendship",metadata.GoldReward,
                metadata.ExperienceReward,metadata.FriendshipReward);
        return Text.Format("commission.rewards",metadata.GoldReward,metadata.ExperienceReward);
    }

    private string FormatDeadline(CommissionType type,int daysLeft,CommissionInstanceMetadata metadata)
    {
        if(type==CommissionType.Normal)
            return Text.Format("commission.deadline.normal",
                Math.Max(CommissionDeadlines.MinimumDays,CommissionDeadlines.ForMetadata(metadata)));
        if(daysLeft>1)return Text.Format("commission.deadline.days",daysLeft);
        return Text.Text("commission.deadline.final-day");
    }

    private string FormatMetadataText(CommissionInstanceMetadata metadata,CommissionTextConfig text,
        int remaining,int total,int daysLeft,CommissionType type)
    {
        string template=text.Select(Chinese);
        if(string.IsNullOrWhiteSpace(template))template=text.Select(!Chinese);
        string result=template;
        result=result.Replace("{npc}",ResolveNpcDisplayName(metadata.NpcId),StringComparison.OrdinalIgnoreCase);
        result=result.Replace("{species}",ResolveSpeciesDisplayName(metadata),StringComparison.OrdinalIgnoreCase);
        result=result.Replace("{item}",ResolveItemDisplayName(metadata.ItemId),StringComparison.OrdinalIgnoreCase);
        result=result.Replace("{role}",Text.RoleName(metadata.Role),StringComparison.OrdinalIgnoreCase);
        result=result.Replace("{quantity}",metadata.RequiredQuantity.ToString(CultureInfo.InvariantCulture),StringComparison.OrdinalIgnoreCase);
        result=result.Replace("{total}",total.ToString(CultureInfo.InvariantCulture),StringComparison.OrdinalIgnoreCase);
        result=result.Replace("{remaining}",Math.Max(0,remaining).ToString(CultureInfo.InvariantCulture),StringComparison.OrdinalIgnoreCase);
        result=result.Replace("{conditions}",FormatConditions(metadata.Conditions),StringComparison.OrdinalIgnoreCase);
        result=result.Replace("{deadline}",FormatDeadline(type,daysLeft,metadata),StringComparison.OrdinalIgnoreCase);
        result=result.Replace("{rewards}",FormatRewards(metadata),StringComparison.OrdinalIgnoreCase);
        return result;
    }

    internal string? FormatQuestTitle(Quest? quest)
    {
        if(!TryReadNormalMetadata(quest,out var metadata)||metadata==null)return null;
        return FormatMetadataText(metadata,metadata.Title,ReadNormalRemaining(quest!,metadata),
            metadata.RequiredQuantity,Math.Max(0,quest!.daysLeft.Value),CommissionType.Normal);
    }

    internal string? FormatQuestDescription(Quest? quest)
    {
        if(!TryReadNormalMetadata(quest,out var metadata)||metadata==null)return null;
        return FormatMetadataText(metadata,metadata.Description,ReadNormalRemaining(quest!,metadata),
            metadata.RequiredQuantity,Math.Max(0,quest!.daysLeft.Value),CommissionType.Normal);
    }

    internal string? FormatQuestObjective(Quest? quest)
    {
        if(!TryReadNormalMetadata(quest,out var metadata)||metadata==null)return null;
        return FormatMetadataText(metadata,metadata.Objective,ReadNormalRemaining(quest!,metadata),
            metadata.RequiredQuantity,Math.Max(0,quest!.daysLeft.Value),CommissionType.Normal);
    }

    internal string? FormatSpecialOrderName(SpecialOrder? order)
    {
        if(!TryReadSpecialOrderMetadata(order,out var metadata)||metadata==null)return null;
        int total=ObjectiveTotal(order!);
        int remaining=ObjectiveRemaining(order!);
        return FormatMetadataText(metadata,metadata.Title,remaining,total,Math.Max(0,order!.GetDaysLeft()),
            CommissionType.SpecialOrder);
    }

    internal string? FormatSpecialOrderDescription(SpecialOrder? order)
    {
        if(!TryReadSpecialOrderMetadata(order,out var metadata)||metadata==null)return null;
        int total=ObjectiveTotal(order!);
        int remaining=ObjectiveRemaining(order!);
        return FormatMetadataText(metadata,metadata.Description,remaining,total,Math.Max(0,order!.GetDaysLeft()),
            CommissionType.SpecialOrder);
    }

    internal List<string>? FormatSpecialOrderObjectives(SpecialOrder? order)
    {
        if(!TryReadSpecialOrderMetadata(order,out var metadata)||metadata==null)return null;
        int total=ObjectiveTotal(order!);
        int remaining=ObjectiveRemaining(order!);
        return new List<string>
        {
            FormatMetadataText(metadata,metadata.Objective,remaining,total,Math.Max(0,order!.GetDaysLeft()),
                CommissionType.SpecialOrder)
        };
    }

    private static DonateObjective? PrimaryObjective(SpecialOrder order)=>
        order.objectives?.OfType<DonateObjective>().FirstOrDefault();

    private static int ObjectiveTotal(SpecialOrder order)
    {
        var objective=PrimaryObjective(order);
        return objective?.GetMaxCount()??order.objectives?.FirstOrDefault()?.GetMaxCount()??0;
    }

    private static int ObjectiveRemaining(SpecialOrder order)
    {
        var objective=PrimaryObjective(order)??order.objectives?.FirstOrDefault();
        return objective==null?0:Math.Max(0,objective.GetMaxCount()-objective.GetCount());
    }

    // ---------------------------------------------------------------------
    // 交付匹配与 NPC 交互
    // ---------------------------------------------------------------------

    private CommissionItemEvaluation EvaluateItem(CommissionInstanceMetadata metadata,Item? item,
        out HostMaterialEntityLookup? lookup,out string? reasonKey)
    {
        lookup=null;
        reasonKey=null;
        if(item==null||metadata==null||inspection==null||query==null||catalog==null)
        {
            reasonKey="commission.reason.invalid-material";
            return CommissionItemEvaluation.RelatedInvalid;
        }
        bool managed=item.modData.ContainsKey(TastingContract.MaterialBindingKey);
        bool itemIdMatches=string.Equals(item.QualifiedItemId,metadata.ItemId,StringComparison.Ordinal);
        bool boundToTarget=catalog.Bindings.Any(binding=>binding!=null&&
            string.Equals(binding.AdapterId,"stardew",StringComparison.Ordinal)&&
            binding.CarrierDefinitionId==null&&
            string.Equals(binding.ObjectId,item.QualifiedItemId,StringComparison.Ordinal)&&
            string.Equals(binding.SpeciesId,metadata.SpeciesId,StringComparison.Ordinal)&&
            string.Equals(binding.Role,metadata.Role,StringComparison.Ordinal));
        if(!managed&&!itemIdMatches)return CommissionItemEvaluation.Unrelated;
        if(managed)
        {
            try{lookup=inspection.InspectEntity(BaseOfficialContent.OwnerId,item);}
            catch(Exception){lookup=null;}
        }
        bool resolvedTarget=lookup!=null&&lookup.Resolved&&
            string.Equals(lookup.SpeciesId,metadata.SpeciesId,StringComparison.Ordinal)&&
            string.Equals(lookup.Role,metadata.Role,StringComparison.Ordinal);
        if(!itemIdMatches&&!boundToTarget&&!resolvedTarget)return CommissionItemEvaluation.Unrelated;
        if(!managed||lookup==null||!lookup.Resolved||lookup.Material==null)
        {
            reasonKey="commission.reason.invalid-material";
            return CommissionItemEvaluation.RelatedInvalid;
        }
        if(!resolvedTarget||!itemIdMatches)
        {
            reasonKey="commission.reason.wrong-material";
            return CommissionItemEvaluation.RelatedInvalid;
        }
        var phenotype=EvaluationPhenotypeAdapter.FromHostLookup(lookup,query,catalog);
        if(phenotype.Status!=EvaluationInputStatus.Trusted)
        {
            reasonKey="commission.reason.invalid-material";
            return CommissionItemEvaluation.RelatedInvalid;
        }
        foreach(var condition in metadata.Conditions)
        {
            if(!phenotype.Effects.TryGetValue(condition.EffectId,out var effect)||effect==null||
                effect.Presence!=PhenotypePresence.PresentNumeric||!effect.NumericValue.HasValue)
            {
                reasonKey="commission.reason.genetic-requirements";
                return CommissionItemEvaluation.RelatedInvalid;
            }
            decimal value=effect.NumericValue.Value;
            if(condition.Min.HasValue&&value<condition.Min.Value||
                condition.Max.HasValue&&value>condition.Max.Value)
            {
                reasonKey="commission.reason.genetic-requirements";
                return CommissionItemEvaluation.RelatedInvalid;
            }
        }
        return CommissionItemEvaluation.Valid;
    }

    private List<CommissionDeliveryTarget> CollectActiveTargets(NPC npc)
    {
        var targets=new List<CommissionDeliveryTarget>();
        var player=Game1.player;
        if(player?.team?.specialOrders!=null)
        {
            foreach(var order in player.team.specialOrders)
            {
                if(order==null||order.questState.Value!=SpecialOrderStatus.InProgress)continue;
                if(!TryReadSpecialOrderMetadata(order,out var metadata)||metadata==null)continue;
                if(!string.Equals(metadata.NpcId,npc.Name,StringComparison.Ordinal))continue;
                var objective=PrimaryObjective(order);
                if(objective==null)continue;
                int total=objective.GetMaxCount();
                int remaining=Math.Max(0,total-objective.GetCount());
                if(remaining<=0)continue;
                targets.Add(new(metadata,null,order,remaining,total));
            }
        }
        if(player?.questLog!=null)
        {
            foreach(var quest in player.questLog)
            {
                if(quest==null||quest.completed.Value||!quest.accepted.Value)continue;
                if(quest is not ItemDeliveryQuest delivery)continue;
                if(!TryReadNormalMetadata(quest,out var metadata)||metadata==null)continue;
                if(!string.Equals(metadata.NpcId,npc.Name,StringComparison.Ordinal))continue;
                // 可取消/过期普通委托同样只在仍处于任务日志中时交付。
                int remaining=ReadNormalRemaining(quest,metadata);
                if(remaining<=0)continue;
                targets.Add(new(metadata,delivery,null,remaining,metadata.RequiredQuantity));
            }
        }
        return targets;
    }

    /// <summary>NPC.tryToReceiveActiveObject 前置：处理指向该 NPC 的育种委托交付；无关物品返回 false 保持原版，已接管交付异常时不再放行原版。</summary>
    internal bool HandleNpcItemOffer(NPC? npc,Farmer? who,bool probe,ref bool result)
    {
        bool claimed=false;
        try
        {
            if(npc==null||who==null||!ReferenceEquals(who,Game1.player))return false;
            var active=who.ActiveObject;
            if(active==null||active.Stack<=0)return false;
            int slotIndex=who.CurrentToolIndex;
            if(slotIndex<0||slotIndex>=who.Items.Count||!ReferenceEquals(who.Items[slotIndex],active))
                return false;
            var targets=CollectActiveTargets(npc);
            if(targets.Count==0)return false;

            // 确认同物品 ID 的委托交付后即接管；资格校验或会话检查异常也不能绕回原版扣料。
            claimed=targets.Any(target=>string.Equals(target.Metadata.ItemId,active.QualifiedItemId,
                StringComparison.Ordinal));
            if(!CanOperate())
            {
                // Host 事务门禁暂不可用时，至少阻止原版 ItemDeliveryQuest 对同物品 ID 材料直接扣料。
                if(!claimed)return false;
                result=true;
                if(!probe)ShowFeedback("commission.feedback.delivery-unavailable",true);
                return true;
            }
            CommissionItemMatch? relatedInvalid=null;
            foreach(var target in targets)
            {
                var evaluation=EvaluateItem(target.Metadata,active,out var lookup,out var reason);
                if(evaluation==CommissionItemEvaluation.Valid)
                {
                    // 同一物品同时对多个委托合格时按特别订单优先顺序处理，仅交付并消耗一次。
                    claimed=true;
                    result=true;
                    if(probe)return true;
                    ExecuteDelivery(npc,who,slotIndex,active,target,lookup!,ref result);
                    return true;
                }
                if(evaluation==CommissionItemEvaluation.RelatedInvalid)
                {
                    claimed=true;
                    relatedInvalid??=new(evaluation,target.Metadata,lookup,reason);
                }
            }
            if(relatedInvalid!=null)
            {
                result=true;
                if(!probe)ShowFeedback(relatedInvalid.ReasonKey??"commission.feedback.invalid",true);
                return true;
            }
            if(!claimed)return false;
            result=true;
            return true;
        }
        catch(Exception ex)
        {
            // 已接管时可能已经扣除材料；禁止原版再次交付或赠礼。
            // 这里只阻止重复处理，不伪造委托完成、补扣材料或重试交付。
            result=claimed;
            try
            {
                monitor.Log($"Base breeding commission NPC delivery failed: {ex.GetType().Name}; vanilla fallback {(claimed?"suppressed":"allowed")}.",
                    claimed?LogLevel.Warn:LogLevel.Trace);
            }
            catch(Exception){}
            return claimed;
        }
    }

    private bool ExecuteDelivery(NPC npc,Farmer who,int slotIndex,Item item,CommissionDeliveryTarget target,
        HostMaterialEntityLookup lookup,ref bool result)
    {
        result=true;
        int deliver=Math.Min(item.Stack,target.Remaining);
        if(deliver<=0)return true;
        string requestId=Guid.NewGuid().ToString("N");
        if(target.NormalQuest is { } quest)
        {
            var response=commissions!.ConsumeCommissionMaterial(BaseOfficialContent.OwnerId,
                new HostCommissionConsumeRequest(requestId,slotIndex,deliver,lookup.MaterialId!,item.Stack));
            if(response.Status!=HostOperationStatus.Completed||response.ConsumedQuantity!=deliver)
            {
                ShowFeedback(FeedbackKeyForHostFailure(response.ErrorCode,response.Status),true);
                return true;
            }
            int remaining=Math.Max(0,target.Remaining-response.ConsumedQuantity);
            quest.modData[QuestProgressKey]=remaining.ToString(CultureInfo.InvariantCulture);
            try{quest.number.Value=Math.Max(1,remaining);}catch(Exception){}
            if(remaining<=0)
            {
                // 已达成交付数量：禁止在完成确认前手动取消，完成失败时由周期对账自动重试。
                quest.canBeCancelled.Value=false;
                if(FinalizeNormalQuest(npc,quest,target.Metadata))
                    ShowFeedback("commission.feedback.completed",false);
                else
                    ShowFeedback("commission.feedback.quest-completion-pending",true);
            }
            else
                ShowFeedback("commission.feedback.delivered",false,response.ConsumedQuantity,
                    ResolveItemDisplayName(target.Metadata.ItemId),remaining,target.Total);
            ClearEmptyHeldItem(who,slotIndex,item);
            return true;
        }
        if(target.SpecialOrder is { } order)
        {
            var response=commissions!.DepositCommissionToSpecialOrder(BaseOfficialContent.OwnerId,
                new HostCommissionDepositRequest(requestId,slotIndex,deliver,lookup.MaterialId!,item.Stack,
                    order.questKey.Value,order.generationSeed.Value));
            if(response.Status!=HostOperationStatus.Completed||response.DepositedQuantity!=deliver)
            {
                ShowFeedback(FeedbackKeyForHostFailure(response.ErrorCode,response.Status),true);
                return true;
            }
            ReconcileOrderProgress(order);
            if(order.questState.Value==SpecialOrderStatus.InProgress)
            {
                int remaining=ObjectiveRemaining(order);
                ShowFeedback("commission.feedback.delivered",false,response.DepositedQuantity,
                    ResolveItemDisplayName(target.Metadata.ItemId),remaining,ObjectiveTotal(order));
            }
            else if(order.questState.Value==SpecialOrderStatus.Complete)
                ShowFeedback("commission.feedback.special-completed",false);
            ClearEmptyHeldItem(who,slotIndex,item);
            return true;
        }
        return false;
    }

    private static void ClearEmptyHeldItem(Farmer who,int slotIndex,Item item)
    {
        try
        {
            if(slotIndex>=0&&slotIndex<who.Items.Count&&who.Items[slotIndex]==null)
                who.showNotCarrying();
        }
        catch(Exception){}
    }

    private string FeedbackKeyForHostFailure(string? errorCode,HostOperationStatus status)
    {
        if(status==HostOperationStatus.RecoveryRequired||errorCode=="host.commission.recovery_required")
            return "commission.feedback.recovery";
        if(errorCode=="host.commission.inventory_full")
            return "commission.feedback.inventory-full";
        if(errorCode is "host.commission.source_changed" or "host.commission.material_changed" or
            "host.commission.material_mismatch" or "host.commission.unbound_material" or
            "host.commission.mapping_invalid")
            return "commission.feedback.material-changed";
        return "commission.feedback.delivery-failed";
    }

    private void ShowFeedback(string key,bool error,params object?[] args)
    {
        try
        {
            string message=args.Length>0?Text.Format(key,args):Text.SafeText(key,key);
            if(string.IsNullOrWhiteSpace(message))return;
            long now=tickCounter;
            if(lastFeedbackTick.TryGetValue(key,out long last)&&now-last<15)return;
            lastFeedbackTick[key]=now;
            Game1.addHUDMessage(new HUDMessage(message,error?5000f:4000f,fadeIn:true){noIcon=true});
        }
        catch(Exception){}
    }

    /// <summary>
    /// 普通任务收尾：仅当原版任务状态确认 completed 后才应用一次好感与幂等经验；
    /// 若原版完成调用失败，则保留剩余进度 0 与待完成状态，由周期对账自动重试，避免任务永久卡死。
    /// </summary>
    private bool FinalizeNormalQuest(NPC? npc,Quest quest,CommissionInstanceMetadata metadata)
    {
        if(quest==null)return false;
        if(!quest.completed.Value)
        {
            try{quest.questComplete();}
            catch(Exception ex)
            {
                monitor.Log($"Base breeding commission vanilla completion failed safely: {ex.GetType().Name}",LogLevel.Trace);
            }
        }
        if(!quest.completed.Value)
        {
            string noticeKey="quest-completion|"+metadata.InstanceId;
            if(!completionNoticeAfter.TryGetValue(noticeKey,out long next)||Game1.ticks>=next)
            {
                completionNoticeAfter[noticeKey]=Game1.ticks+300;
                monitor.Log("Base breeding commission completion was not confirmed by the vanilla quest state; completion and rewards remain pending for automatic retry.",LogLevel.Warn);
            }
            return false;
        }
        bool friendshipApplied=quest.modData.TryGetValue(QuestFriendshipKey,out var appliedFor)&&
            string.Equals(appliedFor,metadata.InstanceId,StringComparison.Ordinal);
        if(!friendshipApplied)
        {
            if(metadata.FriendshipReward<=0)
            {
                try{quest.modData[QuestFriendshipKey]=metadata.InstanceId;}catch(Exception){}
            }
            else
            {
                NPC? target=npc??Game1.getCharacterFromName(metadata.NpcId);
                if(target!=null)
                {
                    try
                    {
                        Game1.player.changeFriendship(metadata.FriendshipReward,target);
                        quest.modData[QuestFriendshipKey]=metadata.InstanceId;
                    }
                    catch(Exception ex)
                    {
                        monitor.Log($"Base breeding commission friendship reward failed safely: {ex.GetType().Name}",LogLevel.Trace);
                    }
                }
            }
        }
        if(!TrySettleExperience(metadata))
            monitor.Log($"Base breeding commission XP settlement is deferred for '{metadata.TemplateId}'; task completion is retained and will retry locally.",LogLevel.Trace);
        return true;
    }

    private void ReconcileNormalQuests()
    {
        var player=Game1.player;
        if(player?.questLog==null)return;
        foreach(var quest in player.questLog.ToArray())
        {
            if(quest==null||!TryReadNormalMetadata(quest,out var metadata)||metadata==null)continue;
            int remaining=ReadNormalRemaining(quest,metadata);
            if(!quest.completed.Value&&remaining>0)continue;
            if(!quest.completed.Value&&remaining<=0)quest.canBeCancelled.Value=false;
            FinalizeNormalQuest(null,quest,metadata);
        }
    }

    /// <summary>
    /// 幂等协调委托经验：先检查既有科研奖励记录（仅用于避免重复调用，不用于推断任务完成），
    /// 再在 Base 本地奖励上下文可用时经既有 ProgressionSettlementCoordinator 结算一次。
    /// 返回 false 仅表示本地结算上下文尚未就绪、需要稍后重试；终态失败记录警告并按至多一次继续任务流程。
    /// </summary>
    private bool TrySettleExperience(CommissionInstanceMetadata metadata)
    {
        string id=metadata.InstanceId;
        if(settledExperiences.Contains(id))return true;
        string factKey="commission.v1:"+id;
        try
        {
            if(codex.CommissionRewardRecorded(factKey))
            {
                settledExperiences.Add(id);
                return true;
            }
            if(!codex.CanSettleCommissionReward())return false;
            if(!settledExperiences.Add(id))return true;
            bool handled=codex.SettleCommissionReward(factKey,metadata.ExperienceReward);
            if(!handled)
                monitor.Log($"Base breeding commission XP settlement was not applied for '{metadata.TemplateId}'; task completion continues and the reward remains at-most-once.",
                    LogLevel.Warn);
            return true;
        }
        catch(Exception ex)
        {
            settledExperiences.Remove(id);
            monitor.Log($"Base breeding commission XP settlement failed safely: {ex.GetType().Name}",LogLevel.Trace);
            return false;
        }
    }

    // ---------------------------------------------------------------------
    // 特别订单进度、托管消耗与失败返还
    // ---------------------------------------------------------------------

    /// <summary>DonateObjective.IsValidItem 前置：育种特别订单仅按真实材料身份与表型条件计入进度；已识别的订单在不可检查或异常时拒绝材料，不回退原版。</summary>
    internal bool HandleDonateValidity(DonateObjective? objective,Item? item,out bool valid)
    {
        valid=false;
        bool commissionOrder=false;
        try
        {
            if(objective==null||Game1.player?.team?.specialOrders==null)return false;
            SpecialOrder? order=null;
            foreach(var candidate in Game1.player.team.specialOrders)
            {
                if(candidate?.objectives==null)continue;
                if(candidate.objectives.Any(value=>ReferenceEquals(value,objective)))
                {
                    order=candidate;
                    break;
                }
            }
            if(order==null||!TryReadSpecialOrderMetadata(order,out var metadata)||metadata==null)return false;
            // 先确认所属订单，再检查会话和物品资格；已识别的遗传订单不允许原版放行。
            commissionOrder=true;
            if(item==null||!CanOperate())return true;
            valid=EvaluateItem(metadata,item,out _,out _)==CommissionItemEvaluation.Valid;
            return true;
        }
        catch(Exception ex)
        {
            valid=false;
            try
            {
                monitor.Log($"Base breeding commission item validity check failed: {ex.GetType().Name}; vanilla fallback {(commissionOrder?"suppressed":"allowed")}.",
                    commissionOrder?LogLevel.Warn:LogLevel.Trace);
            }
            catch(Exception){}
            return commissionOrder;
        }
    }

    private void ReconcileOrderProgress(SpecialOrder order)
    {
        try
        {
            if(order.questState.Value!=SpecialOrderStatus.InProgress)return;
            order.UpdateDonationCounts();
            var objective=PrimaryObjective(order);
            if(objective!=null&&objective.GetCount()>=objective.GetMaxCount())
            {
                order.ConfirmCompleteDonations();
                if(order.questState.Value==SpecialOrderStatus.InProgress)order.CheckCompletion();
            }
        }
        catch(Exception ex)
        {
            monitor.Log($"Base breeding commission special order progress reconciliation failed safely: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    private void ReconcileSpecialOrders()
    {
        var player=Game1.player;
        if(player?.team?.specialOrders==null||!CanOperate())return;
        foreach(var order in player.team.specialOrders.ToArray())
        {
            if(order==null||!TryReadSpecialOrderMetadata(order,out var metadata)||metadata==null)continue;
            if(order.questState.Value==SpecialOrderStatus.InProgress)ReconcileOrderProgress(order);
            if(order.questState.Value==SpecialOrderStatus.Complete)ProcessCompletedOrder(order);
        }
    }

    /// <summary>
    /// SpecialOrder.Update 前置：育种订单完成后先经 Host 精确消耗原版 donatedItems 托管的遗传材料，
    /// 再以稳定事实键幂等结算遗传学经验，最后交还原版 Update 发放金币/好感度与清理订单。
    /// </summary>
    internal bool ProcessCompletedOrder(SpecialOrder? order)
    {
        bool commissionOrder=false;
        try
        {
            if(order==null)return true;
            if(!TryReadSpecialOrderMetadata(order,out var metadata)||metadata==null)return true;
            commissionOrder=true;
            if(order.questState.Value!=SpecialOrderStatus.Complete)return true;
            // 只有成功读取 donatedItems 并证明无材料时，才允许进入奖励结算。
            if(!TryReadEscrow(order,out bool hasEscrow))
            {
                AnnounceCompletionWaiting(order,"escrow-state","commission.feedback.completion-waiting");
                return false;
            }
            if(!hasEscrow)
            {
                // 订单已经完成且 Host 托管已清空：先用持久科研记录判断经验是否已登记；
                // 该判断只用于避免重复结算，不用于推断任务完成或材料消耗（二者由订单状态与托管实况独立证明）。
                if(settledExperiences.Contains(metadata.InstanceId))return true;
                if(!CanRunLocalRewards())return false;
                if(TrySettleExperience(metadata))return true;
                AnnounceCompletionWaiting(order,"local-wait","commission.feedback.completion-waiting");
                return false;
            }
            // 委托订单已完成但当前不能安全访问 Host 事务时，必须暂停原版 Update，
            // 避免尚未消耗 donatedItems 托管材料就发放奖励并移除订单造成材料丢失。
            if(!CanOperate())
            {
                AnnounceCompletionWaiting(order,"blocked","commission.feedback.completion-waiting");
                return false;
            }
            string orderKey=order.questKey.Value+"|"+order.generationSeed.Value.ToString(CultureInfo.InvariantCulture);
            string retryKey="escrow|"+orderKey;
            if(retryAfter.TryGetValue(retryKey,out long next)&&Game1.ticks<next)return false;
            var response=commissions!.ConsumeCompletedSpecialOrderEscrow(BaseOfficialContent.OwnerId,
                new HostCommissionEscrowRequest(order.questKey.Value,order.generationSeed.Value));
            if(response.Status!=HostOperationStatus.Completed)
            {
                retryAfter[retryKey]=Game1.ticks+15;
                AnnounceCompletionWaiting(order,"escrow",CompletionFeedbackKey(response));
                return false;
            }
            // Host 返回完成后仍以实际托管列表确认全部清空；读取异常或残留材料时继续等待。
            if(!TryReadEscrow(order,out bool remainingEscrow)||remainingEscrow)
            {
                retryAfter[retryKey]=Game1.ticks+15;
                AnnounceCompletionWaiting(order,"escrow-state","commission.feedback.completion-waiting");
                return false;
            }
            retryAfter.Remove(retryKey);
            if(response.ConsumedStacks>0)
                monitor.Log($"Base breeding special order escrow consumed {response.ConsumedStacks} stack(s), {response.ConsumedQuantity} item(s).",
                    LogLevel.Trace);
            if(!TrySettleExperience(metadata))
            {
                AnnounceCompletionWaiting(order,"local-wait","commission.feedback.completion-waiting");
                return false;
            }
            return true;
        }
        catch(Exception ex)
        {
            // 防止异常日志本身再抛出，导致 Harmony 外层回退原版 Update。
            try
            {
                monitor.Log($"Base breeding special order completion settlement failed: {ex.GetType().Name}; vanilla fallback {(!commissionOrder?"allowed":"suppressed")}.",
                    commissionOrder?LogLevel.Warn:LogLevel.Trace);
            }
            catch(Exception){}
            return !commissionOrder;
        }
    }

    /// <summary>读取托管实况；返回 false 表示未知状态，而非空托管。</summary>
    private static bool TryReadEscrow(SpecialOrder order,out bool hasEscrow)
    {
        hasEscrow=false;
        try
        {
            var items=order.donatedItems;
            if(items==null)return false;
            hasEscrow=items.Any(item=>item!=null);
            return true;
        }
        catch(Exception){return false;}
    }

    private static string CompletionFeedbackKey(HostCommissionEscrowResult response)
    {
        if(response.Status==HostOperationStatus.RecoveryRequired||
            response.ErrorCode=="host.commission.recovery_required")
            return "commission.feedback.recovery";
        if(response.ErrorCode=="host.commission.inventory_full")
            return "commission.feedback.escrow-inventory-full";
        if(response.ErrorCode is "host.commission.escrow_invalid" or "host.commission.order_unavailable")
            return "commission.feedback.escrow-invalid";
        return "commission.feedback.delivery-failed";
    }

    private void AnnounceCompletionWaiting(SpecialOrder order,string phase,string code)
    {
        try
        {
            string noticeKey=phase+"|"+order.questKey.Value+"|"+
                order.generationSeed.Value.ToString(CultureInfo.InvariantCulture);
            if(completionNoticeAfter.TryGetValue(noticeKey,out long next)&&Game1.ticks<next)return;
            completionNoticeAfter[noticeKey]=Game1.ticks+300;
            if(Context.ScreenId==0)ShowFeedback(code,true);
            monitor.Log($"Base breeding special order completion is waiting ({phase}/{code}): {order.questKey.Value}.",
                LogLevel.Warn);
        }
        catch(Exception){}
    }

    internal static void ReleaseDonateMutex(SpecialOrder? order)
    {
        try
        {
            if(order?.donateMutex==null)return;
            order.donateMutex.Update(Game1.getOnlineFarmers());
            if(order.donateMutex.IsLockHeld()&&Game1.activeClickableMenu==null)
                order.donateMutex.ReleaseLock();
        }
        catch(Exception){}
    }
}
