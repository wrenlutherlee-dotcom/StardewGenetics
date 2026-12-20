using System.Globalization;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TokenizableStrings;
using Object=StardewValley.Object;

namespace StardewGenetics.Base;

/// <summary>
/// Alpha R5 NPC 性状偏好运行时：复用 Host 只读材料/表型查询与 Base 评价/内容/知识能力，
/// 在成功送礼调用栈内提供只读评估；只有原版 receiveGift 正常完成后才记录发现并显示轻量 HUD。
/// </summary>
internal sealed class NpcPreferenceRuntime
{
    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly NpcPreferenceContentProvider content;
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostEntityInspection? inspection;
    private IGeneticsQuery? query;
    private GeneticsCatalog? catalog;

    internal NpcPreferenceRuntime(IModHelper helper,IMonitor monitor,
        Func<Dictionary<string,NpcPreferenceContentPack>?> loadAsset)
    {
        this.helper=helper??throw new ArgumentNullException(nameof(helper));
        this.monitor=monitor??throw new ArgumentNullException(nameof(monitor));
        content=new NpcPreferenceContentProvider(loadAsset??throw new ArgumentNullException(nameof(loadAsset)),
            ()=>catalog,message=>monitor.Log(message,LogLevel.Warn));
    }

    internal Func<CodexSaveState?>? CodexStateProvider {get;set;}
    internal Func<IReadOnlyList<NpcPreferenceDiscoveryEntry>,NpcPreferenceDiscoveryCommitResult>? DiscoveryRecorder {get;set;}
    internal Func<string,string?>? DisplayNameResolver {get;set;}
    internal NpcPreferenceContentProvider Content=>content;

    private GeneticsBrowserText Text=>new(key=>helper.Translation.Get(key));

    internal void AttachHost(IGeneticsHostApi api,IGeneticsHostEntityInspection inspectionApi)
    {
        hostApi=api;
        inspection=inspectionApi;
        query=api.GetQuery();
        catalog=query?.GetCatalog();
    }

    internal void DetachHost()
    {
        hostApi=null;
        inspection=null;
        query=null;
        catalog=null;
    }

    internal void InvalidateContent()=>content.Invalidate();

    internal ResearchDifficulty CurrentDifficulty=>CodexStateProvider?.Invoke()?.Difficulty??ResearchDifficulty.Normal;

    internal bool CanEvaluateGift()
    {
        if(hostApi==null||inspection==null||query==null||catalog==null||!catalog.RulesFrozen||
            !Context.IsWorldReady||!Context.IsMainPlayer||Context.ScreenId!=0||Game1.player==null)
            return false;
        try
        {
            var status=hostApi.GetStatus();
            return !AlphaRuntimePolicy.IsMultiplayerUnsupported(status,Context.IsMultiplayer,Context.ScreenId!=0)&&
                status.IsInitialized&&status.IsSaveSessionAvailable&&
                status.Role==HostMultiplayerRole.SinglePlayer;
        }
        catch(Exception)
        {
            return false;
        }
    }

    /// <summary>在原版 receiveGift 之前评估遗传偏好；不写状态、不修改物品；无特殊匹配返回 null。</summary>
    internal NpcGiftPreferencePlan? TryPrepareGift(NPC? npc,Farmer? giver,Item? item,int vanillaTaste)
    {
        try
        {
            if(npc==null||giver==null||item==null||!CanEvaluateGift()||
                !ReferenceEquals(giver,Game1.player)||!npc.CanReceiveGifts())return null;
            if(item is not Object giftable||!giftable.canBeGivenAsGift())return null;
            if(!item.modData.ContainsKey(TastingContract.MaterialBindingKey))return null;
            var lookup=inspection!.InspectEntity(BaseOfficialContent.OwnerId,item);
            if(lookup==null||lookup.Status!=HostMaterialLookupStatus.Available||!lookup.Resolved||
                lookup.Material?.Record?.Material==null||lookup.Material.State!="core.active"||
                lookup.Material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                lookup.Role is not (MaterialRoles.Seed or MaterialRoles.Harvest)||
                !string.Equals(lookup.Material.Record.MaterialId,lookup.MaterialId,StringComparison.Ordinal))
                return null;
            var table=content.GetTable();
            var profile=table?.Find(npc.Name);
            if(table==null||profile==null)return null;
            var phenotype=EvaluationPhenotypeAdapter.FromHostLookup(lookup,query,catalog);
            if(phenotype.Status!=EvaluationInputStatus.Trusted)return null;
            var evaluation=NpcPreferenceEngine.Evaluate(profile,phenotype,table.Thresholds,vanillaTaste);
            if(!evaluation.HasSpecialResult)return null;
            return new NpcGiftPreferencePlan(profile,evaluation,
                NpcPreferenceEngine.CreateDiscoveries(evaluation));
        }
        catch(Exception ex)
        {
            Log($"Base NPC preference gift evaluation failed safely: {ex.GetType().Name}",LogLevel.Trace);
            return null;
        }
    }

    /// <summary>仅在原版 receiveGift 正常完成后调用：记录有证据支持的发现并排队轻量 HUD 反馈。</summary>
    internal void CommitGift(NpcGiftPreferencePlan? plan)
    {
        if(plan==null)return;
        try
        {
            IReadOnlyList<NpcPreferenceDiscoveryEntry> added=Array.Empty<NpcPreferenceDiscoveryEntry>();
            if(plan.Discoveries.Count>0&&DiscoveryRecorder!=null)
            {
                var result=DiscoveryRecorder(plan.Discoveries);
                if(result!=null&&result.Status==CodexMutationResult.Applied)added=result.Added;
            }
            string message=NpcPreferenceFeedbackFormatter.Format(plan,added,CurrentDifficulty,Text);
            if(string.IsNullOrWhiteSpace(message))return;
            var hud=new HUDMessage(message,6000f,fadeIn:true){noIcon=true};
            Game1.addHUDMessage(hud);
        }
        catch(Exception ex)
        {
            Log($"Base NPC preference feedback failed safely: {ex.GetType().Name}",LogLevel.Trace);
        }
    }

    internal NpcPreferencePageViewModel CreatePageViewModel()=>
        new(()=>BuildPageSource(),Text);

    private NpcPreferencePageSource BuildPageSource()
    {
        var table=content.GetTable();
        var state=CodexStateProvider?.Invoke();
        return new NpcPreferencePageSource
        {
            Difficulty=state?.Difficulty??ResearchDifficulty.Normal,
            Profiles=table?.Entries??Array.Empty<NpcPreferenceProfile>(),
            DiscoveredKeys=NpcPreferencePresentation.DiscoveryKeys(state),
            DisplayNameResolver=ResolveNpcDisplayName
        };
    }

    internal string? ResolveNpcDisplayName(string npcId)
    {
        if(string.IsNullOrWhiteSpace(npcId))return null;
        var configured=DisplayNameResolver?.Invoke(npcId);
        if(!string.IsNullOrWhiteSpace(configured))return configured;
        try
        {
            if(NPC.TryGetData(npcId,out var data)&&!string.IsNullOrWhiteSpace(data?.DisplayName))
            {
                string resolved=TokenParser.ParseText(data.DisplayName);
                if(!string.IsNullOrWhiteSpace(resolved))return resolved;
                return data.DisplayName;
            }
        }
        catch(Exception)
        {
        }
        return null;
    }

    private void Log(string message,LogLevel level)
    {
        try{monitor.Log(message,level);}catch(Exception){}
    }
}
