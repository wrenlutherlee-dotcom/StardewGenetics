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

/// <summary>
/// Alpha R6 育种委托运行时：复用 Host 权威材料身份/事务、Base 内容配置与科研进度契约，
/// 在真实原版日常任务生成、特别订单候选刷新、NPC 交付与特别订单更新入口接入；
/// 不创建独立公告栏、任务引擎、订单仓库或经验体系。
/// </summary>
internal sealed class CommissionRuntime
{
    internal const string QuestModDataKey="StardewGenetics.Base/commission.instance.v1";
    internal const string QuestProgressKey="StardewGenetics.Base/commission.remaining.v1";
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
    private long tickCounter;
    private long nextReconcileTick;
    private readonly Dictionary<string,long> retryAfter=new(StringComparer.Ordinal);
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
        lastFeedbackTick.Clear();
        settledExperiences.Clear();
    }

    internal void OnContentInvalidated()
    {
        retryAfter.Clear();
        lastFeedbackTick.Clear();
        reconcilePending=true;
        nextReconcileTick=tickCounter;
    }

    internal void OnHostSaveSessionChanged(HostSaveSessionState state)
    {
        if(state==HostSaveSessionState.Available)
        {
            reconcilePending=saveLoaded;
            nextReconcileTick=tickCounter;
        }
        retryAfter.Clear();
    }

    internal void OnSaveLoaded()
    {
        saveLoaded=true;
        reconcilePending=true;
        nextReconcileTick=tickCounter;
        retryAfter.Clear();
        lastFeedbackTick.Clear();
        settledExperiences.Clear();
    }

    internal void OnReturnedToTitle()
    {
        saveLoaded=false;
        reconcilePending=false;
        retryAfter.Clear();
        lastFeedbackTick.Clear();
        settledExperiences.Clear();
    }

    internal void OnDayStarted()
    {
        reconcilePending=true;
        nextReconcileTick=tickCounter;
        retryAfter.Clear();
    }

    internal void OnUpdateTicked()
    {
        tickCounter++;
        if(!saveLoaded||!reconcilePending||tickCounter<nextReconcileTick)return;
        if(!CanOperate())return;
        reconcilePending=false;
        nextReconcileTick=tickCounter+60;
        ReconcileSpecialOrders();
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
        return status!=null&&AlphaRuntimePolicy.IsSinglePlayerStatus(status,Context.IsMultiplayer,
            Context.ScreenId!=0,requireSaveAvailable:true);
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
            monitor.Log($"Base breeding commission offered on the daily board: template={template.Id}, npc={template.NpcId}, item={template.ItemId}, quantity={quantity}.",
                LogLevel.Trace);
            return quest;
        }
        catch(Exception ex)
        {
            monitor.Log($"Base daily breeding commission generation failed safely: {ex.GetType().Name}",LogLevel.Trace);
            return vanilla;
        }
    }

    /// <summary>原版特别订单候选刷新前缀：按原版双槽位/确定性刷新语义注入配置概率的育种订单候选。</summary>
    internal bool HandleUpdateAvailableSpecialOrders(string orderType,bool forceRefresh)
    {
        try
        {
            if(!string.Equals(orderType,"",StringComparison.Ordinal)||!CanOfferContent())return false;
            var snapshot=content.GetRuntimeCatalog();
            double chance=snapshot.Settings.SpecialOrderChancePercent;
            if(chance<=0)return false;
            var eligible=EligibleTemplates(snapshot,CommissionType.SpecialOrder);
            if(eligible.Count==0)return false;
            var team=Game1.player.team;
            foreach(var available in team.availableSpecialOrders)
            {
                if(available==null)continue;
                if((available.questDuration.Value==QuestDuration.TwoDays||
                    available.questDuration.Value==QuestDuration.ThreeDays)&&
                    !team.acceptedSpecialOrderTypes.Contains(available.orderType.Value))
                    available.SetDuration(available.questDuration.Value);
            }
            if(!forceRefresh)
            {
                foreach(var available in team.availableSpecialOrders)
                    if(available!=null&&string.Equals(available.orderType.Value,orderType,StringComparison.Ordinal))
                        return true;
            }
            SpecialOrder.RemoveAllSpecialOrders(orderType);
            var list=new List<string>();
            var list2=new List<string>();
            foreach(var pair in DataLoader.SpecialOrders(Game1.content))
            {
                if(pair.Value==null||!string.Equals(pair.Value.OrderType,orderType,StringComparison.Ordinal))
                    continue;
                if(pair.Value.CustomFields?.ContainsKey(BaseCommissionContent.SpecialOrderMetadataField)==true)
                    continue;
                if(!SpecialOrder.CanStartOrderNow(pair.Key,pair.Value))continue;
                list.Add(pair.Key);
                list2.Add(pair.Key);
            }
            if(orderType=="")list.RemoveAll(id=>team.completedSpecialOrders.Contains(id));
            var random=Utility.CreateRandom(Game1.uniqueIDForThisGame,
                (double)Game1.stats.DaysPlayed*1.3);
            int slots=0;
            var breedRandom=Utility.CreateRandom(Game1.uniqueIDForThisGame,
                (double)Game1.stats.DaysPlayed*1.3,7719.0);
            if(breedRandom.NextDouble()*100.0<chance)
            {
                var template=PickWeighted(eligible,breedRandom);
                if(template!=null)
                {
                    int generationSeed=breedRandom.Next();
                    var order=SpecialOrder.GetSpecialOrder(template.SpecialOrderKey,generationSeed);
                    if(order!=null&&TryReadSpecialOrderMetadata(order,out _))
                    {
                        team.availableSpecialOrders.Add(order);
                        slots++;
                        monitor.Log($"Base breeding special order offered: template={template.Id}, key={template.SpecialOrderKey}, seed={generationSeed}.",
                            LogLevel.Trace);
                    }
                }
            }
            for(int index=slots;index<2;index++)
            {
                if(list.Count==0)
                {
                    if(list2.Count==0)break;
                    list=new List<string>(list2);
                }
                string id=random.ChooseFrom(list);
                var order=SpecialOrder.GetSpecialOrder(id,random.Next());
                if(order!=null)team.availableSpecialOrders.Add(order);
                list.Remove(id);
                list2.Remove(id);
            }
            return true;
        }
        catch(Exception ex)
        {
            monitor.Log($"Base special order breeding candidate refresh failed safely: {ex.GetType().Name}",LogLevel.Trace);
            return false;
        }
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

    private string FormatDeadline(CommissionType type,int daysLeft)
    {
        if(type==CommissionType.Normal)return Text.Text("commission.deadline.normal");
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
        result=result.Replace("{deadline}",FormatDeadline(type,daysLeft),StringComparison.OrdinalIgnoreCase);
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

    /// <summary>NPC.tryToReceiveActiveObject 前置：处理指向该 NPC 的育种委托交付；无关物品返回 false 保持原版。</summary>
    internal bool HandleNpcItemOffer(NPC? npc,Farmer? who,bool probe,ref bool result)
    {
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
            if(!CanOperate())
            {
                // Host 事务门禁暂不可用时，至少阻止原版 ItemDeliveryQuest 对同物品 ID 材料直接扣料。
                if(!targets.Any(target=>string.Equals(target.Metadata.ItemId,active.QualifiedItemId,
                    StringComparison.Ordinal)))return false;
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
                    result=true;
                    if(probe)return true;
                    return ExecuteDelivery(npc,who,slotIndex,active,target,lookup!,ref result);
                }
                if(evaluation==CommissionItemEvaluation.RelatedInvalid&&relatedInvalid==null)
                    relatedInvalid=new(evaluation,target.Metadata,lookup,reason);
            }
            if(relatedInvalid!=null)
            {
                result=true;
                if(!probe)ShowFeedback(relatedInvalid.ReasonKey??"commission.feedback.invalid",true);
                return true;
            }
            return false;
        }
        catch(Exception ex)
        {
            monitor.Log($"Base breeding commission NPC delivery failed safely: {ex.GetType().Name}",LogLevel.Trace);
            result=false;
            return false;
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
                CompleteNormalQuest(npc,quest,target.Metadata);
                ShowFeedback("commission.feedback.completed",false);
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

    private void CompleteNormalQuest(NPC npc,Quest quest,CommissionInstanceMetadata metadata)
    {
        try
        {
            if(!quest.completed.Value)quest.questComplete();
        }
        catch(Exception ex)
        {
            monitor.Log($"Base breeding commission vanilla completion failed safely: {ex.GetType().Name}",LogLevel.Trace);
        }
        if(!quest.completed.Value)
        {
            monitor.Log("Base breeding commission completion was not confirmed by the vanilla quest state; friendship and experience rewards were withheld.",LogLevel.Warn);
            return;
        }
        try
        {
            if(metadata.FriendshipReward>0)Game1.player.changeFriendship(metadata.FriendshipReward,npc);
        }
        catch(Exception ex)
        {
            monitor.Log($"Base breeding commission friendship reward failed safely: {ex.GetType().Name}",LogLevel.Trace);
        }
        SettleExperience(metadata);
    }

    private void SettleExperience(CommissionInstanceMetadata metadata)
    {
        if(!settledExperiences.Add(metadata.InstanceId))return;
        try
        {
            string factKey="commission.v1:"+metadata.InstanceId;
            bool handled=codex.SettleCommissionReward(factKey,metadata.ExperienceReward);
            if(!handled)
            {
                settledExperiences.Remove(metadata.InstanceId);
                monitor.Log($"Base breeding commission XP settlement was not applied for '{metadata.TemplateId}'; reward remains at-most-once.",
                    LogLevel.Warn);
            }
        }
        catch(Exception ex)
        {
            settledExperiences.Remove(metadata.InstanceId);
            monitor.Log($"Base breeding commission XP settlement failed safely: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    // ---------------------------------------------------------------------
    // 特别订单进度、托管消耗与失败返还
    // ---------------------------------------------------------------------

    /// <summary>DonateObjective.IsValidItem 前置：育种特别订单仅按真实材料身份与表型条件计入进度。</summary>
    internal bool HandleDonateValidity(DonateObjective? objective,Item? item,out bool valid)
    {
        valid=false;
        try
        {
            if(objective==null||item==null||!CanOperate()||Game1.player?.team?.specialOrders==null)return false;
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
            valid=EvaluateItem(metadata,item,out _,out _)==CommissionItemEvaluation.Valid;
            return true;
        }
        catch(Exception ex)
        {
            monitor.Log($"Base breeding commission item validity check failed safely: {ex.GetType().Name}",LogLevel.Trace);
            valid=false;
            return false;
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
            bool hasEscrow=HasEscrow(order);
            if(!hasEscrow)
            {
                // 托管已清空且经验已在本次会话处理：仅剩原版奖励领取/移除流程，无需阻断 Update。
                if(settledExperiences.Contains(metadata.InstanceId))return true;
                if(!CanOperate())return false;
                SettleExperience(metadata);
                return true;
            }
            // 委托订单已完成但当前不能安全访问 Host 事务时，必须暂停原版 Update，
            // 避免尚未消耗 donatedItems 托管材料就发放奖励并移除订单造成材料丢失。
            if(!CanOperate())
            {
                LogCompletionBlocked(order);
                return false;
            }
            string throttleKey=order.questKey.Value+"|"+order.generationSeed.Value.ToString(CultureInfo.InvariantCulture);
            var response=commissions!.ConsumeCompletedSpecialOrderEscrow(BaseOfficialContent.OwnerId,
                new HostCommissionEscrowRequest(order.questKey.Value,order.generationSeed.Value));
            if(response.Status!=HostOperationStatus.Completed)
            {
                if(retryAfter.TryGetValue(throttleKey,out long next)&&Game1.ticks<next)return false;
                retryAfter[throttleKey]=Game1.ticks+30;
                string code=response.Status==HostOperationStatus.RecoveryRequired
                    ?"commission.feedback.recovery":
                    response.ErrorCode=="host.commission.inventory_full"
                        ?"commission.feedback.inventory-full":"commission.feedback.delivery-failed";
                ShowFeedback(code,true);
                monitor.Log($"Base breeding special order escrow settlement delayed ({response.Status}/{response.ErrorCode}): {order.questKey.Value}.",
                    LogLevel.Warn);
                return false;
            }
            retryAfter.Remove(throttleKey);
            if(response.ConsumedStacks>0)
                monitor.Log($"Base breeding special order escrow consumed {response.ConsumedStacks} stack(s), {response.ConsumedQuantity} item(s).",
                    LogLevel.Trace);
            SettleExperience(metadata);
            return true;
        }
        catch(Exception ex)
        {
            monitor.Log($"Base breeding special order completion settlement failed safely: {ex.GetType().Name}",LogLevel.Trace);
            return !commissionOrder;
        }
    }

    private static bool HasEscrow(SpecialOrder order)
    {
        try{return order.donatedItems!=null&&order.donatedItems.Any(item=>item!=null);}
        catch(Exception){return false;}
    }

    private void LogCompletionBlocked(SpecialOrder order)
    {
        try
        {
            string throttleKey="blocked|"+order.questKey.Value+"|"+
                order.generationSeed.Value.ToString(CultureInfo.InvariantCulture);
            if(retryAfter.TryGetValue(throttleKey,out long next)&&Game1.ticks<next)return;
            retryAfter[throttleKey]=Game1.ticks+60;
            ShowFeedback("commission.feedback.completion-waiting",true);
            monitor.Log($"Base breeding special order completion is waiting for the single-player host transaction gate: {order.questKey.Value}.",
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
