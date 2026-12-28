using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

internal enum BreedingWorkbenchPage
{
    Nursery=0,
    Self=1,
    Cross=2,
    Prediction=3
}

/// <summary>背包物品的只读展示模型；资格由 Host 检查与映射判定提供。</summary>
internal sealed record BreedingInventoryItem(
    int SlotIndex,
    string ItemName,
    int Quantity,
    string DetailLabel,
    bool CanNursery,
    bool CanParent,
    string? MaterialId,
    string? SpeciesId,
    TrackedMaterial? Material,
    string? QualifiedItemId,
    bool Relevant=true,
    string? NurseryReasonKey=null,
    string? ParentReasonKey=null);

/// <summary>育种工作台刷新用的权威只读快照与本地上下文。</summary>
internal sealed record BreedingViewSource(
    HostBreedingReadStatus Status,
    string? ErrorCode,
    long CoreRevision,
    long BreedingRevision,
    long CurrentDay,
    bool CanWrite,
    bool IsGuestReadOnly,
    string? ReadOnlyReason,
    IReadOnlyList<HostBreedingBatchView> Batches,
    IReadOnlyList<BreedingInventoryItem> Inventory,
    CodexSaveState? CodexState,
    ResearchDifficulty Difficulty,
    long SaveGeneration,
    long CodexRevision)
{
    internal static BreedingViewSource Unavailable(string? code=null)=>
        new(HostBreedingReadStatus.Unavailable,code,0,0,0,false,false,null,
            Array.Empty<HostBreedingBatchView>(),Array.Empty<BreedingInventoryItem>(),null,
            ResearchDifficulty.Normal,0,0);
}

/// <summary>Base 到 Host 育种受限操作的调用边界；客机只读实现不提交权威写入。</summary>
internal interface IBreedingOperations
{
    HostBreedingOperationResult Submit(HostBreedingRequest request);
    void OpenGeneBank();
}

internal sealed class BreedingPageOption : ObservableObject
{
    private bool selected;
    private bool locked;
    private string lockCondition=string.Empty;
    private string lockSuffix=string.Empty;
    internal BreedingPageOption(BreedingWorkbenchPage page,string name)
    {
        Page=page;Name=name;
    }
    internal BreedingWorkbenchPage Page {get;}
    public string Name {get;}
    public bool Selected
    {
        get=>selected;
        internal set
        {
            if(selected==value)return;
            selected=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public bool Locked
    {
        get=>locked;
        internal set
        {
            if(locked==value)return;
            locked=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Unlocked));
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Opacity));
            OnPropertyChanged(nameof(Tooltip));
        }
    }
    public bool Unlocked=>!locked;
    public string LockCondition
    {
        get=>lockCondition;
        internal set
        {
            if(string.Equals(lockCondition,value??string.Empty,StringComparison.Ordinal))return;
            lockCondition=value??string.Empty;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Tooltip));
        }
    }
    internal string LockSuffix
    {
        get=>lockSuffix;
        set
        {
            if(string.Equals(lockSuffix,value??string.Empty,StringComparison.Ordinal))return;
            lockSuffix=value??string.Empty;
            OnPropertyChanged(nameof(DisplayName));
        }
    }
    public string Tooltip=>locked?LockCondition:string.Empty;
    public float Opacity=>locked?TechnologyUnlockResolver.LockedOptionOpacity:selected?1f:0.62f;
    public string DisplayName=>(selected?"* ":"  ")+Name+
        (locked&&!string.IsNullOrWhiteSpace(lockSuffix)?" ["+lockSuffix+"]":string.Empty);
}

internal sealed class BreedingPredictionModeOption : ObservableObject
{
    private bool selected;
    internal BreedingPredictionModeOption(bool self,string name)
    {
        Self=self;Name=name;
    }
    internal bool Self {get;}
    public string Name {get;}
    public bool Selected
    {
        get=>selected;
        internal set
        {
            if(selected==value)return;
            selected=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public float Opacity=>selected?1f:0.62f;
    public string DisplayName=>(selected?"* ":"  ")+Name;
}

internal sealed class BreedingTargetTraitOption : ObservableObject
{
    private bool selected;
    internal BreedingTargetTraitOption(string effectId,string name)
    {
        EffectId=effectId;Name=name;
    }
    internal string EffectId {get;}
    public string Name {get;}
    public bool Selected
    {
        get=>selected;
        internal set
        {
            if(selected==value)return;
            selected=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(DisplayName));
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public float Opacity=>selected?1f:0.62f;
    public string DisplayName=>(selected?"[x] ":"[ ] ")+Name;
}

internal sealed class BreedingInventoryEntry : ObservableObject
{
    private bool selectedFirst;
    private bool selectedSecond;
    internal BreedingInventoryEntry(BreedingInventoryItem item,string firstLabel,string secondLabel,
        bool showSecondAction,bool canSelectFirst,bool canSelectSecond,string statusLabel)
    {
        Item=item;
        FirstActionLabel=firstLabel;
        SecondActionLabel=secondLabel;
        ShowSecondAction=showSecondAction;
        CanSelectFirst=canSelectFirst;
        CanSelectSecond=canSelectSecond;
        StatusLabel=statusLabel;
    }
    internal BreedingInventoryItem Item {get;}
    public string FirstActionLabel {get;}
    public string SecondActionLabel {get;}
    public bool ShowSecondAction {get;}
    public bool CanSelectFirst {get;}
    public bool CanSelectSecond {get;}
    public string StatusLabel {get;}
    public bool HasStatusLabel=>!string.IsNullOrWhiteSpace(StatusLabel);
    public string DisplayLine=>string.Concat(Item.ItemName," x",Item.Quantity.ToString(CultureInfo.InvariantCulture));
    public string DetailLabel=>Item.DetailLabel;
    public bool CanNursery=>Item.CanNursery;
    public bool CanParent=>Item.CanParent;
    public bool SelectedFirst
    {
        get=>selectedFirst;
        internal set
        {
            if(selectedFirst==value)return;
            selectedFirst=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Marker));
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public bool SelectedSecond
    {
        get=>selectedSecond;
        internal set
        {
            if(selectedSecond==value)return;
            selectedSecond=value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(Marker));
            OnPropertyChanged(nameof(Opacity));
        }
    }
    public string Marker=>selectedFirst&&selectedSecond?">>":selectedFirst?">":"";
    public float Opacity=>(selectedFirst||selectedSecond)?1f:(CanSelectFirst||CanSelectSecond)?0.9f:0.55f;
}

internal sealed class BreedingBatchEntry : ObservableObject
{
    internal BreedingBatchEntry(HostBreedingBatchView batch,string statusLabel,string claimLabel,bool canClaim,
        string progressLabel,string summary,string attemptBreakdown,GeneticsBrowserText text)
    {
        Batch=batch;
        StatusLabel=statusLabel;
        ClaimLabel=claimLabel;
        CanClaim=canClaim;
        ProgressLabel=progressLabel;
        Summary=summary;
        AttemptBreakdown=attemptBreakdown;
        Text=text;
    }
    internal HostBreedingBatchView Batch {get;}
    internal GeneticsBrowserText Text {get;}
    public string BatchId=>Batch.BatchId;
    public string KindLabel=>Batch.Kind switch
    {
        "Nursery"=>Text.Text("workbench.batch.kind.nursery"),
        "Self"=>Text.Text("workbench.batch.kind.self"),
        _=>Text.Text("workbench.batch.kind.cross")
    };
    public string StatusLabel {get;}
    public string ClaimLabel {get;}
    public bool CanClaim {get;}
    public string ProgressLabel {get;}
    public string Summary {get;}
    public string AttemptBreakdown {get;}
    public bool HasAttemptBreakdown=>!string.IsNullOrWhiteSpace(AttemptBreakdown);
    public int RemainingOutputCount=>Math.Max(0,Batch.OutputCount-Batch.ClaimedOutputCount);
    public bool HasRemainingOutputs=>RemainingOutputCount>0;
    public bool CanAutoClaim=>CanClaim&&HasRemainingOutputs;
    public string DisplayLine=>string.Concat(KindLabel," · ",StatusLabel," · ",Summary);
    public float Opacity=>CanClaim?1f:0.8f;
}

internal sealed class BreedingProbabilityRowItem
{
    internal BreedingProbabilityRowItem(string label,string percentText,string countText,string barText)
    {
        Label=label;PercentText=percentText;CountText=countText;BarText=barText;
    }
    public string Label {get;}
    public string PercentText {get;}
    public string CountText {get;}
    public string BarText {get;}
    public string DisplayLine=>string.Concat(Label,"  ",BarText,"  ",PercentText);
}

/// <summary>
/// 育种工作台正式视图模型：四页操作导航、物品/亲本选择、数量与成本预览、
/// 兼容性反馈、批次状态/领取、目标性状选择及预测结果（按可见性与知识过滤）。
/// </summary>
/// <summary>预测量化用途行：仅包含概率分布、可见等级范围与不确定性说明。</summary>
internal sealed class BreedingUsePredictionRowItem
{
    internal BreedingUsePredictionRowItem(string useName,string distributionLine,string detailLine)
    {
        UseName=useName;
        DisplayLine=string.Concat(useName,": ",distributionLine);
        DetailLine=detailLine;
    }
    public string UseName {get;}
    public string DisplayLine {get;}
    public string DetailLine {get;}
    public bool HasDetailLine=>!string.IsNullOrWhiteSpace(DetailLine);
}

internal sealed class BreedingWorkbenchViewModel : ObservableObject
{
    private readonly Func<BreedingViewSource> sourceReader;
    private readonly Func<BreedingViewSource>? batchSourceReader;
    private readonly IGeneticsQuery? query;
    private readonly GeneticsCatalog? catalog;
    private BreedingContentPack config;
    private readonly Func<BreedingContentPack?>? liveConfigProvider;
    private readonly GeneticsBrowserText text;
    private readonly IBreedingOperations operations;
    private readonly Func<int,int>? batchCapacityResolver;
    private readonly Func<HostGameplayPreviewRequest,HostGameplayQuoteResult?>? policyQuoteProvider;
    private readonly bool deferMonteCarlo;
    private readonly Func<EvaluationRuleSet?>? evaluationRuleSetProvider;
    private readonly Func<GeneticRecord,string?>? varietyNameResolver;
    private readonly Func<int?>? skillLevelProvider;
    private readonly BreedingPredictionEngine? predictionEngine;
    private string? lastEvaluationRuleFingerprint;
    private readonly BreedingPredictionCache cache=new(32);
    private BreedingViewSource sourceCache=BreedingViewSource.Unavailable();
    private readonly List<BreedingPageOption> pages;
    private readonly List<BreedingPredictionModeOption> predictionModes;
    private readonly List<BreedingTargetTraitOption> targetTraits;
    private IReadOnlyList<BreedingInventoryEntry> inventory=Array.Empty<BreedingInventoryEntry>();
    private IReadOnlyList<BreedingBatchEntry> batches=Array.Empty<BreedingBatchEntry>();
    private BreedingWorkbenchPage page=BreedingWorkbenchPage.Nursery;
    private bool hasActivePage;
    private bool predictionSelf=true;
    private int? nurserySourceSlot;
    private string? nurserySourceMaterialId;
    private int nurseryQuantity=1;
    private int? parent1Slot;
    private string? parent1MaterialId;
    private int parent1Quantity=0;
    private int? parent2Slot;
    private string? parent2MaterialId;
    private int parent2Quantity=0;
    private int batchQuantity=1;
    private string statusMessage="";
    private string lastActionMessage="";
    private string? lastError;
    private bool lastActionFailed;
    private BreedingPredictionResult? prediction;
    private long lastSaveGeneration=-1;
    private long lastCodexRevision=-1;
    private ResearchDifficulty lastDifficulty=(ResearchDifficulty)(-1);
    private long lastCoreRevision=-1;
    private long lastBreedingRevision=-1;
    private long predictionVersion;
    private BreedingPredictionEngine.BreedingMonteCarloJob? pendingPrediction;
    private CancellationTokenSource? predictionCancellation;
    private string? pendingPredictionKey;
    private HostGameplayQuoteResult? nurseryQuote;
    private HostGameplayQuoteResult? batchQuote;
    private bool showPolicyDetails;
    private bool claimingAll;

    internal BreedingWorkbenchViewModel(Func<BreedingViewSource> sourceReader,IGeneticsQuery? query,
        GeneticsCatalog? catalog,BreedingContentPack config,GeneticsBrowserText text,
        IBreedingOperations operations,Func<string,string?>? translate=null,bool deferMonteCarlo=false,
        Func<int,int>? batchCapacityResolver=null,
        Func<HostGameplayPreviewRequest,HostGameplayQuoteResult?>? policyQuoteProvider=null,
        EvaluationService? evaluationService=null,
        Func<EvaluationRuleSet?>? evaluationRuleSetProvider=null,
        Func<string>? saveScopeProvider=null,
        Func<GeneticRecord,string?>? varietyNameResolver=null,
        Func<int?>? skillLevelProvider=null,
        Func<BreedingContentPack?>? liveConfigProvider=null,
        Func<BreedingViewSource>? batchSourceReader=null)
    {
        this.sourceReader=sourceReader??throw new ArgumentNullException(nameof(sourceReader));
        this.batchSourceReader=batchSourceReader;
        this.query=query;
        this.catalog=catalog;
        this.config=config??throw new ArgumentNullException(nameof(config));
        this.text=text??throw new ArgumentNullException(nameof(text));
        this.operations=operations??throw new ArgumentNullException(nameof(operations));
        this.deferMonteCarlo=deferMonteCarlo;
        this.batchCapacityResolver=batchCapacityResolver;
        this.policyQuoteProvider=policyQuoteProvider;
        this.evaluationRuleSetProvider=evaluationRuleSetProvider;
        this.varietyNameResolver=varietyNameResolver;
        this.skillLevelProvider=skillLevelProvider;
        this.liveConfigProvider=liveConfigProvider;
        if(query!=null&&catalog!=null)
            predictionEngine=new BreedingPredictionEngine(query,catalog,config,text,evaluationService,
                evaluationRuleSetProvider,EvaluationAuthority.LocalAuthoritative,saveScopeProvider);
        pages=new List<BreedingPageOption>
        {
            new(BreedingWorkbenchPage.Nursery,text.Text("workbench.page.nursery")),
            new(BreedingWorkbenchPage.Self,text.Text("workbench.page.self")),
            new(BreedingWorkbenchPage.Cross,text.Text("workbench.page.cross")),
            new(BreedingWorkbenchPage.Prediction,text.Text("workbench.page.prediction"))
        };
        predictionModes=new List<BreedingPredictionModeOption>
        {
            new(true,text.Text("workbench.mode.self")),
            new(false,text.Text("workbench.mode.cross"))
        };
        targetTraits=BuildTargetTraits();
        RefreshTechnologyLocks();
        targetTraits.ForEach(option=>NotifyTarget(option));
        Refresh();
    }

    private GeneticsBrowserText Text=>text;
    private BreedingViewSource Source()=>sourceCache;

    private List<BreedingTargetTraitOption> BuildTargetTraits()
    {
        var result=new List<BreedingTargetTraitOption>();
        if(catalog==null||query==null)return result;
        var effectIds=catalog.Traits.Select(rule=>rule.EffectId).Where(id=>!string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
        foreach(var effectId in effectIds)
            result.Add(new BreedingTargetTraitOption(effectId,text.EffectName(effectId)));
        return result;
    }

    private static void NotifyTarget(BreedingTargetTraitOption option)=>
        option.Selected=option.Selected;

    public string Title=>text.Text("workbench.title");
    public string Subtitle=>text.Text("workbench.subtitle");
    public string PageHeader=>text.Text("workbench.page.header");
    public string InventoryHeader=>text.Text("workbench.inventory.header");
    public string InventoryEmptyMessage=>text.Text("workbench.inventory.empty");
    public string BatchesHeader=>text.Text("workbench.batches.header");
    public string BatchesEmptyMessage=>text.Text("workbench.batches.empty");
    public string PageDescription=>text.Text("workbench.page."+PageKey(page)+".description");
    public string NurseryQuantityLabel=>text.Text("workbench.nursery.quantity");
    public string NurseryFeeLabel=>text.Text("workbench.nursery.fee");
    public string BatchQuantityLabel=>text.Text("workbench.batch.quantity");
    public string BatchDurationLabel=>text.Text("workbench.batch.duration");
    public string CancelPredictionLabel=>text.Text("workbench.action.cancel-prediction");
    public string TargetTraitsHeader=>text.Text("workbench.prediction.target-traits");
    public string CompatibilityHeader=>text.Text("workbench.compatibility.header");
    public string CompatibilityText=>BuildCompatibilityText();
    public string SelectionHeader=>text.Text("workbench.selection.header");
    public string SelectionText=>BuildSelectionText();
    public string OperationHeader=>text.Text("workbench.operation.header");
    public string StatusLabel=>statusMessage;
    public string LastActionLabel=>lastActionMessage;
    public string LastErrorLabel=>lastError??string.Empty;
    public bool HasStatusLabel=>!string.IsNullOrWhiteSpace(statusMessage)&&
        !string.Equals(statusMessage,lastError,StringComparison.Ordinal);
    public bool HasLastError=>!string.IsNullOrWhiteSpace(lastError);
    public bool HasLastActionLabel=>!string.IsNullOrWhiteSpace(lastActionMessage)&&
        !string.Equals(lastActionMessage,lastError,StringComparison.Ordinal)&&
        !string.Equals(lastActionMessage,statusMessage,StringComparison.Ordinal);
    public bool LastActionFailed=>lastActionFailed;
    public string StartOperationLabel=>page switch
    {
        BreedingWorkbenchPage.Nursery=>text.Text("workbench.action.nursery"),
        BreedingWorkbenchPage.Self=>text.Text("workbench.action.start-self"),
        BreedingWorkbenchPage.Cross=>text.Text("workbench.action.start-cross"),
        _=>text.Text("workbench.action.predict-default")
    };
    public string SecondaryOperationLabel=>text.Text("workbench.action.predict-high");
    public bool HasActivePage=>hasActivePage;
    public bool IsActivePageLocked=>!hasActivePage||!IsPageUnlocked(page);
    public bool ShowLockedNotice=>IsActivePageLocked;
    public string ActivePageLockCondition=>DescribePageRequirement(page);
    public string LockedNoticeText=>IsActivePageLocked
        ?text.Format("workbench.locked.notice",ActivePageLockCondition)
        :string.Empty;
    public bool ShowNurseryControls=>hasActivePage&&page==BreedingWorkbenchPage.Nursery&&IsPageUnlocked(page);
    public bool ShowBatchControls=>hasActivePage&&(page==BreedingWorkbenchPage.Self||page==BreedingWorkbenchPage.Cross)&&IsPageUnlocked(page);
    public bool ShowPredictionControls=>hasActivePage&&page==BreedingWorkbenchPage.Prediction&&IsPageUnlocked(page);
    public bool ShowHighPrecisionAction=>ShowPredictionControls;
    public bool ShowTargetSelection=>ShowPredictionControls&&PredictionAllowedByDifficulty;
    public string GeneBankEntryLabel=>text.Text("workbench.action.open-bank");
    public string PreviousPageLabel=>text.Text("workbench.page.previous");
    public string NextPageLabel=>text.Text("workbench.page.next");
    public string PageInfo=>text.Format("workbench.page.info",((int)page+1).ToString(CultureInfo.InvariantCulture),
        pages.Count.ToString(CultureInfo.InvariantCulture));
    public string NurseryQuantityText
    {
        get=>nurseryQuantity.ToString(CultureInfo.InvariantCulture);
        set
        {
            if(int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out int parsed))
                NurseryQuantity=parsed;
        }
    }
    public string BatchQuantityText
    {
        get=>batchQuantity.ToString(CultureInfo.InvariantCulture);
        set
        {
            if(int.TryParse(value,NumberStyles.Integer,CultureInfo.InvariantCulture,out int parsed))
                BatchQuantity=parsed;
        }
    }
    public string NurseryCostPreview=>BuildQuoteSummary(nurseryQuote,true);
    public string BatchCostPreview=>BuildQuoteSummary(batchQuote,false);
    private HostGameplayQuoteResult? CurrentPageQuote=>page==BreedingWorkbenchPage.Nursery?nurseryQuote:
        page is BreedingWorkbenchPage.Self or BreedingWorkbenchPage.Cross?batchQuote:null;
    public bool IsPolicyBlocked=>IsQuoteBlocked(CurrentPageQuote);
    public string PolicyBlockedLabel=>IsQuoteBlocked(CurrentPageQuote)?BlockedText(CurrentPageQuote):string.Empty;
    public bool ShowPolicyDetails=>showPolicyDetails;
    public string PolicyDetailsToggleLabel=>text.Text(showPolicyDetails
        ?"workbench.policy.details.hide":"workbench.policy.details.show");
    public string PolicyDetails=>showPolicyDetails?BuildQuoteDetails():string.Empty;
    public bool HasPolicyDetails=>showPolicyDetails&&!string.IsNullOrWhiteSpace(PolicyDetails);

    private static bool IsQuoteBlocked(HostGameplayQuoteResult? result)=>result!=null&&
        result.Status is HostGameplayQuoteStatus.Blocked or HostGameplayQuoteStatus.Unavailable or
            HostGameplayQuoteStatus.Unauthorized or HostGameplayQuoteStatus.Uninitialized or
            HostGameplayQuoteStatus.InvalidRequest;

    private string BlockedText(HostGameplayQuoteResult? result)=>
        result==null?GenericErrorText():ResolveError(result.ErrorCode??"policy_blocked");

    private static string FormatMultiplier(decimal value)=>
        value.ToString("0.############",CultureInfo.InvariantCulture);

    private string GenericErrorText()=>text.SafeText("workbench.error.failed","Operation failed.");

    private string? TryTranslate(string key)
    {
        string value=text.SafeText(key,string.Empty);
        return string.IsNullOrWhiteSpace(value)?null:value;
    }

    private static bool LooksLikeInternalCode(string? value)
    {
        if(string.IsNullOrWhiteSpace(value))return true;
        string trimmed=value.Trim();
        if(trimmed.StartsWith("(no translation:",StringComparison.Ordinal))return true;
        foreach(string prefix in new[]{"host.","core.","workbench.","gameplay.","skill.","breeding."})
            if(trimmed.StartsWith(prefix,StringComparison.Ordinal))return true;
        if(trimmed.Any(c=>c>127))return false;
        if(trimmed.Contains(' '))return false;
        if(trimmed.Contains('.')||trimmed.Contains('_'))return true;
        if(trimmed.All(c=>char.IsLower(c)||char.IsDigit(c)||c=='-'))return true;
        return trimmed.Length>1&&char.IsUpper(trimmed[0])&&trimmed.Skip(1).Any(char.IsUpper);
    }

    private string PolicyName(HostGameplayPolicyLine policy)
    {
        if(!LooksLikeInternalCode(policy.Name))return policy.Name.Trim();
        return text.SafeText("workbench.policy.unknown-name","Profession policy");
    }

    private string PolicyDescription(HostGameplayPolicyLine policy)=>
        LooksLikeInternalCode(policy.Description)?"":policy.Description!.Trim();

    private string PolicyReason(HostGameplayPolicyLine policy)
    {
        if(!LooksLikeInternalCode(policy.Note))return policy.Note!.Trim();
        return text.SafeText("workbench.policy.inactive.reason.unknown","condition not met");
    }

    private string InactivePolicyText(HostGameplayPolicyLine policy)
    {
        string name=PolicyName(policy);
        if(!LooksLikeInternalCode(policy.Note))
            return text.Format("workbench.policy.inactive.reason",name,policy.Note!.Trim());
        string template=text.SafeText("workbench.policy.inactive",name+": not active (condition not met)");
        try{return string.Format(CultureInfo.InvariantCulture,template,name);}
        catch(FormatException){return template;}
    }

    private string BuildQuoteSummary(HostGameplayQuoteResult? result,bool nursery)
    {
        if(result==null)return string.Empty;
        if(result.Status!=HostGameplayQuoteStatus.Available||result.Quote==null)return BlockedText(result);
        var quote=result.Quote;
        var parts=new List<string>
        {
            text.Format(nursery?"workbench.nursery.cost":"workbench.batch.cost",
                FormatMoney(quote.GoldBaseCost),FormatMoney(quote.GoldCost),
                FormatMultiplier(quote.GoldMultiplier))
        };
        if(quote.MaterialConsumption is int consumed&&quote.MaterialConsumptionBase is int consumedBase&&
            consumed!=consumedBase)
            parts.Add(text.Format("workbench.details.consumption",
                consumedBase.ToString(CultureInfo.InvariantCulture),
                consumed.ToString(CultureInfo.InvariantCulture),
                FormatMultiplier(quote.MaterialConsumptionMultiplier)));
        if(quote.OutputQuantity is int produced&&quote.OutputQuantityBase is int producedBase&&
            produced!=producedBase)
            parts.Add(text.Format("workbench.details.output",
                producedBase.ToString(CultureInfo.InvariantCulture),
                produced.ToString(CultureInfo.InvariantCulture),
                FormatMultiplier(quote.OutputQuantityMultiplier)));
        var active=quote.Policies.Where(policy=>policy.Active&&policy.Effective)
            .Select(policy=>text.Format("workbench.policy.badge.active",PolicyName(policy),
                FormatMultiplier(policy.Multiplier))).ToArray();
        if(active.Length>0)parts.Add(string.Join(", ",active));
        var inactive=quote.Policies.Where(policy=>!policy.Active)
            .Select(policy=>LooksLikeInternalCode(policy.Note)
                ?PolicyName(policy)
                :string.Concat(PolicyName(policy)," ",text.Format("workbench.policy.note-suffix",PolicyReason(policy))))
            .ToArray();
        if(inactive.Length>0)parts.Add(text.Format("workbench.policy.badge.inactive",string.Join(", ",inactive)));
        return string.Join(" · ",parts);
    }

    private string BuildQuoteDetails()
    {
        var result=page==BreedingWorkbenchPage.Nursery?nurseryQuote:batchQuote;
        if(result==null)return string.Empty;
        if(result.Status!=HostGameplayQuoteStatus.Available||result.Quote==null)return BlockedText(result);
        var quote=result.Quote;
        var lines=new List<string>
        {
            text.Format("workbench.details.gold",FormatMoney(quote.GoldBaseCost),FormatMoney(quote.GoldCost),
                FormatMultiplier(quote.GoldMultiplier))
        };
        if(quote.MaterialConsumption is int consumed&&quote.MaterialConsumptionBase is int consumedBase)
            lines.Add(text.Format("workbench.details.consumption",
                consumedBase.ToString(CultureInfo.InvariantCulture),consumed.ToString(CultureInfo.InvariantCulture),
                FormatMultiplier(quote.MaterialConsumptionMultiplier)));
        if(quote.OutputQuantity is int produced&&quote.OutputQuantityBase is int producedBase)
            lines.Add(text.Format("workbench.details.output",
                producedBase.ToString(CultureInfo.InvariantCulture),produced.ToString(CultureInfo.InvariantCulture),
                FormatMultiplier(quote.OutputQuantityMultiplier)));
        if(quote.Policies.Count==0)
            lines.Add(text.Text("workbench.policy.none"));
        foreach(var policy in quote.Policies)
        {
            string name=PolicyName(policy);
            string line=!policy.Active
                ?InactivePolicyText(policy)
                :policy.Effective
                    ?text.Format("workbench.policy.active",FormatMultiplier(policy.Multiplier),name)
                    :text.Format("workbench.policy.neutral",name);
            string description=PolicyDescription(policy);
            if(!string.IsNullOrWhiteSpace(description))line=string.Concat(line," - ",description);
            if(policy.Active&&policy.Effective&&!LooksLikeInternalCode(policy.Note))
                line=string.Concat(line," ",text.Format("workbench.policy.note-suffix",PolicyReason(policy)));
            lines.Add(line);
        }
        return string.Join("\n",lines);
    }

    private HostGameplayQuoteResult ResolveQuote(HostGameplayOperationKind operation,int quantity,
        int sourceSlot,int secondSlot,bool cross)
    {
        var source=Source();
        if(!source.CanWrite||source.Status!=HostBreedingReadStatus.Available)
            return new(HostGameplayQuoteStatus.Available,null,GameplayProfessionPolicies.BuildNeutralQuote(
                operation,quantity,config.NurseryFee,config.HybridizationFee));
        var request=new HostGameplayPreviewRequest(operation,sourceSlot,secondSlot,quantity,cross,
            config.TransplantGrowthReductionDays);
        HostGameplayQuoteResult? result=null;
        if(policyQuoteProvider!=null)
        {
            try{result=policyQuoteProvider(request);}
            catch(Exception){result=null;}
        }
        if(result!=null)return result;
        return new(HostGameplayQuoteStatus.Available,null,GameplayProfessionPolicies.BuildNeutralQuote(
            operation,quantity,config.NurseryFee,config.HybridizationFee));
    }

    private void RefreshQuotes()
    {
        var nursery=page==BreedingWorkbenchPage.Nursery?SelectedNursery():null;
        nurseryQuote=nursery==null?null:ResolveQuote(HostGameplayOperationKind.Nursery,nurseryQuantity,
            nursery.Item.SlotIndex,-1,false);
        HostGameplayQuoteResult? batch=null;
        if(page is BreedingWorkbenchPage.Self or BreedingWorkbenchPage.Cross)
        {
            var first=SelectedParent1();
            if(first!=null)
            {
                bool cross=page==BreedingWorkbenchPage.Cross;
                var second=SelectedParent2();
                if(!cross||second!=null)
                    batch=ResolveQuote(HostGameplayOperationKind.ArtificialHybridization,batchQuantity,
                        first.Item.SlotIndex,cross?second!.Item.SlotIndex:-1,cross);
            }
        }
        batchQuote=batch;
    }

    public void TogglePolicyDetails()
    {
        showPolicyDetails=!showPolicyDetails;
        OnPropertyChanged(nameof(ShowPolicyDetails));
        OnPropertyChanged(nameof(PolicyDetailsToggleLabel));
        OnPropertyChanged(nameof(PolicyDetails));
        OnPropertyChanged(nameof(HasPolicyDetails));
    }
    private int EffectiveMaxBatchAttempts
    {
        get
        {
            int baseMaximum=Math.Clamp(config.MaxBatchAttempts,1,100);
            int adjusted=batchCapacityResolver==null?baseMaximum:batchCapacityResolver(baseMaximum);
            return Math.Clamp(adjusted,baseMaximum,100);
        }
    }
    public string BatchDurationPreview=>text.Format("workbench.batch.duration.preview",
        config.BreedingDurationDays.ToString(CultureInfo.InvariantCulture));
    public string ReductionPreview=>text.Format("workbench.batch.reduction.preview",
        config.TransplantGrowthReductionDays.ToString(CultureInfo.InvariantCulture));
    public string MaxAttemptsPreview=>text.Format("workbench.batch.max",
        EffectiveMaxBatchAttempts.ToString(CultureInfo.InvariantCulture));
    public bool HasPrediction=>prediction!=null;
    public bool HasNoPrediction=>prediction==null;
    public string NoPredictionText=>text.Text("workbench.prediction.empty");
    public string PredictionHeader=>prediction==null?text.Text("workbench.prediction.header"):
        string.Concat(text.Text("workbench.prediction.header")," - ",prediction.StrategyLabel);
    public string PredictionStrategyLabel=>prediction?.StrategyLabel??string.Empty;
    public string PredictionReasonLabel=>prediction?.ReasonText??string.Empty;
    public string PredictionCompatibilityLabel=>prediction?.CompatibilityStatus??string.Empty;
    public string PredictionSampleLabel=>prediction==null?"":prediction.Mode==BreedingPredictionMode.Approximate
        ?text.Format("workbench.prediction.samples",prediction.ValidSamples.ToString(CultureInfo.InvariantCulture),
            prediction.RequestedSamples.ToString(CultureInfo.InvariantCulture))
        :prediction.Mode==BreedingPredictionMode.Exact
            ?text.Format("workbench.prediction.exact.info",prediction.TotalCombinations.ToString(CultureInfo.InvariantCulture),
                prediction.MaxCombinations.ToString(CultureInfo.InvariantCulture))
            :string.Empty;
    public string PredictionUncertaintyLabel=>prediction?.UncertaintyNote??string.Empty;
    public string PredictionDenominatorLabel=>prediction==null?"":string.Concat(
        prediction.DenominatorAttemptsLabel," / ",prediction.DenominatorOffspringLabel);
    public string PredictionViableRateLabel=>prediction==null?"":text.Format("workbench.prediction.viability",
        prediction.ViableRateText);
    public string PredictionFertilityRateLabel=>prediction==null?"":text.Format("workbench.prediction.fertility",
        prediction.FertilityRateText);
    public string PredictionTargetLabel=>prediction==null?"":prediction.TargetCombinationText;
    public string PredictionParentSummary=>prediction==null||prediction.ParentSummary.Count==0
        ?string.Empty
        :string.Join("\n",prediction.ParentSummary.Select(row=>row.Label+"："+row.Value));
    public bool HasPredictionOutcomes=>PredictionOutcomeRows.Count>0;
    public bool HasPredictionGenotypes=>PredictionGenotypeRows.Count>0;
    public bool HasPredictionPhenotypes=>PredictionPhenotypeRows.Count>0;
    public bool HasPredictionResistance=>PredictionResistanceRows.Count>0;
    public bool HasPredictionPloidies=>PredictionPloidyRows.Count>0;
    public bool HasPredictionChromosomes=>PredictionChromosomeRows.Count>0;
    public bool HasPredictionLinkages=>PredictionLinkageRows.Count>0;
    public bool HasPredictionTargets=>PredictionTargetRows.Count>0;
    public string PredictionUsesHeader=>text.Text("workbench.prediction.uses");
    public bool HasPredictionUses=>prediction!=null&&prediction.UsePredictions.Count>0;
    public bool ShowPredictionUsesNotice=>!string.IsNullOrWhiteSpace(PredictionUsesNotice);
    public string PredictionUsesNotice
    {
        get
        {
            if(prediction==null)return string.Empty;
            if(prediction.Mode==BreedingPredictionMode.Restricted)
                return text.Text("workbench.prediction.uses-restricted");
            if(prediction.UsePredictions.Count==0)
                return text.Text("workbench.prediction.uses-unavailable");
            bool approximate=prediction.UsePredictions.Any(item=>item.IsApproximate);
            bool truncated=prediction.UsePredictions.Any(item=>item.IsTruncated);
            bool partial=prediction.UsePredictions.Any(item=>item.UnknownMass>0||item.OtherMass>0);
            var parts=new List<string>{text.Text("workbench.prediction.uses-note")};
            if(approximate)parts.Add(text.Text("workbench.prediction.uses-approximate"));
            if(truncated)parts.Add(text.Text("workbench.prediction.uses-truncated"));
            if(partial)parts.Add(text.Text("workbench.prediction.uses-partial"));
            return string.Join(" ",parts);
        }
    }
    public IReadOnlyList<BreedingUsePredictionRowItem> PredictionUseRows=>BuildUsePredictionRows(prediction);
    public string PredictionOutcomeHeader=>text.Text("workbench.prediction.outcomes");
    public string PredictionGenotypeHeader=>text.Text("workbench.prediction.genotypes");
    public string PredictionPhenotypeHeader=>text.Text("workbench.prediction.phenotypes");
    public string PredictionResistanceHeader=>text.Text("workbench.prediction.resistance");
    public string PredictionPloidyHeader=>text.Text("workbench.prediction.ploidy");
    public string PredictionChromosomeHeader=>text.Text("workbench.prediction.chromosomes");
    public string PredictionLinkageHeader=>text.Text("workbench.prediction.linkage");
    public string PredictionTargetHeader=>text.Text("workbench.prediction.targets");
    public IReadOnlyList<BreedingProbabilityRowItem> PredictionOutcomeRows=>Rows(prediction?.OutcomeRows);
    public IReadOnlyList<BreedingProbabilityRowItem> PredictionGenotypeRows=>Rows(prediction?.GenotypeRows);
    public IReadOnlyList<BreedingProbabilityRowItem> PredictionPhenotypeRows=>Rows(prediction?.PhenotypeRows);
    public IReadOnlyList<BreedingProbabilityRowItem> PredictionResistanceRows=>Rows(prediction?.ResistanceRows);
    public IReadOnlyList<BreedingProbabilityRowItem> PredictionPloidyRows=>Rows(prediction?.PloidyRows);
    public IReadOnlyList<BreedingProbabilityRowItem> PredictionChromosomeRows=>Rows(prediction?.ChromosomeRows);
    public IReadOnlyList<BreedingProbabilityRowItem> PredictionLinkageRows=>Rows(prediction?.LinkageRows);
    public IReadOnlyList<BreedingProbabilityRowItem> PredictionTargetRows=>Rows(prediction?.TargetRows);
    public IReadOnlyList<BreedingPageOption> Pages=>pages;
    public IReadOnlyList<BreedingPredictionModeOption> PredictionModes=>predictionModes;
    public IReadOnlyList<BreedingTargetTraitOption> TargetTraits=>targetTraits;
    public IReadOnlyList<BreedingInventoryEntry> Entries=>inventory;
    public IReadOnlyList<BreedingBatchEntry> Batches=>batches;
    public bool HasEntries=>inventory.Count>0;
    public bool IsInventoryEmpty=>inventory.Count==0;
    public bool HasBatches=>batches.Count>0;
    public bool IsBatchesEmpty=>batches.Count==0;
    public string ClaimAllLabel=>text.Text("workbench.batch.claim-all");
    public bool CanClaimAll=>Source().CanWrite&&!claimingAll&&IsClaimTechnologyUnlocked()&&
        batches.Any(entry=>entry.CanAutoClaim);
    public float ClaimAllOpacity=>CanClaimAll?1f:0.45f;
    public string FirstParentActionLabel=>page switch
    {
        BreedingWorkbenchPage.Nursery=>text.Text("workbench.action.select-harvest"),
        _=>text.Text("workbench.action.select-parent1")
    };
    public string SecondParentActionLabel=>text.Text("workbench.action.select-parent2");
    public string UnavailableActionLabel=>text.Text("workbench.action.unavailable");
    public bool ShowWriteControls=>CanWrite;
    public bool CanWrite=>Source().CanWrite;
    public bool IsReadOnly=>!Source().CanWrite;
    public bool IsGuestReadOnly=>Source().IsGuestReadOnly;
    public string ReadOnlyReason=>Source().ReadOnlyReason??text.Text("workbench.readonly.default");
    public string ReadOnlyHeader=>text.Text("workbench.readonly.header");
    public string PagePreviousLabel=>text.Text("workbench.page.previous");
    public string PageNextLabel=>text.Text("workbench.page.next");

    private static string PageKey(BreedingWorkbenchPage page)=>page switch
    {
        BreedingWorkbenchPage.Nursery=>"nursery",
        BreedingWorkbenchPage.Self=>"self",
        BreedingWorkbenchPage.Cross=>"cross",
        _=>"prediction"
    };

    private int? CurrentSkillLevel()
    {
        try
        {
            int? level=skillLevelProvider?.Invoke();
            return level is int value&&value>=0&&value<=GeneticsSkillConfig.MaximumLevel?value:null;
        }
        catch(Exception){return null;}
    }

    private static TechnologyKey PageTechnologyKey(BreedingWorkbenchPage target)=>target switch
    {
        BreedingWorkbenchPage.Nursery=>TechnologyKey.BreedingWorkbench,
        _=>TechnologyKey.ArtificialHybridization
    };

    private bool IsPageUnlocked(BreedingWorkbenchPage target)=>TechnologyUnlockResolver.IsUnlocked(
        config.Progression,CurrentSkillLevel(),PageTechnologyKey(target));

    private string DescribePageRequirement(BreedingWorkbenchPage target)=>TechnologyUnlockResolver.DescribeRequirement(
        text,config.Progression,CurrentSkillLevel(),PageTechnologyKey(target));

    private bool IsClaimTechnologyUnlocked()=>TechnologyUnlockResolver.IsUnlocked(config.Progression,
        CurrentSkillLevel(),TechnologyKey.ArtificialHybridization);

    private bool RefreshTechnologyLocks()
    {
        bool changed=false;
        int? level=CurrentSkillLevel();
        foreach(var option in pages)
        {
            var key=PageTechnologyKey(option.Page);
            bool unlocked=TechnologyUnlockResolver.IsUnlocked(config.Progression,level,key);
            if(option.Locked!=!unlocked)
            {
                option.Locked=!unlocked;
                changed=true;
            }
            option.LockCondition=unlocked?string.Empty:
                TechnologyUnlockResolver.DescribeRequirement(text,config.Progression,level,key);
            option.LockSuffix=unlocked?string.Empty:text.Format("technology.lock.suffix",
                TechnologyUnlockResolver.EffectiveUnlockLevel(config.Progression,key)
                    .ToString(CultureInfo.InvariantCulture));
            option.Selected=hasActivePage&&option.Page==page;
        }
        bool wasActive=hasActivePage;
        if(hasActivePage&&IsPageUnlocked(page))
        {
            // 当前页面仍合法，保持选择。
        }
        else
        {
            var first=pages.FirstOrDefault(option=>IsPageUnlocked(option.Page));
            if(first==null)
            {
                if(wasActive)
                {
                    ClearPredictionResult();
                    ClearAllTechnologySelections();
                }
                hasActivePage=false;
            }
            else
            {
                bool pageChanged=!hasActivePage||first.Page!=page;
                page=first.Page;
                hasActivePage=true;
                if(pageChanged)
                {
                    ClearPredictionResult();
                    ClearAllTechnologySelections();
                    foreach(var mode in predictionModes)mode.Selected=mode.Self;
                    predictionSelf=true;
                }
            }
        }
        foreach(var option in pages)option.Selected=hasActivePage&&option.Page==page;
        return changed||wasActive!=hasActivePage;
    }

    private void ClearAllTechnologySelections()
    {
        nurserySourceSlot=null;
        nurserySourceMaterialId=null;
        nurseryQuantity=1;
        parent1Slot=null;
        parent1MaterialId=null;
        parent1Quantity=0;
        parent2Slot=null;
        parent2MaterialId=null;
        parent2Quantity=0;
        batchQuantity=1;
    }

    private void SetTechnologyLockedError(BreedingWorkbenchPage target)
    {
        string condition=DescribePageRequirement(target);
        SetError("workbench.error.technology_locked",
            text.Format("workbench.error.technology_locked_detail",condition));
    }

    private string FormatMoney(int amount)=>text.Format("workbench.money",amount.ToString(CultureInfo.InvariantCulture));

    private bool PredictionAllowedByDifficulty=>
        BreedingPredictionPolicy.Evaluate(Source().Difficulty).ExactAllowed;

    private static string FormatPercent(double probability)=>
        (Math.Clamp(probability,0,1)*100).ToString("0.##",CultureInfo.InvariantCulture)+"%";

    private IReadOnlyList<BreedingProbabilityRowItem> Rows(IReadOnlyList<BreedingPredictionRow>? rows)
    {
        if(rows==null||rows.Count==0)return Array.Empty<BreedingProbabilityRowItem>();
        Dictionary<string,string>? varietyNames=null;
        if(ReferenceEquals(rows,prediction?.GenotypeRows)&&prediction.ShowGenotype&&
            prediction.Candidates.Count>0&&varietyNameResolver!=null)
        {
            varietyNames=new Dictionary<string,string>(StringComparer.Ordinal);
            foreach(var candidate in prediction.Candidates)
            {
                if(candidate?.Record==null||string.IsNullOrWhiteSpace(candidate.Signature))continue;
                string? varietyName=null;
                try{varietyName=varietyNameResolver(candidate.Record);}
                catch(Exception){varietyName=null;}
                if(!string.IsNullOrWhiteSpace(varietyName))
                    varietyNames[candidate.Signature]=varietyName!;
            }
        }
        return rows.Select(row=>{
            int filled=Math.Clamp((int)Math.Round(row.Probability*20),0,20);
            string bar="["+new string('#',filled)+new string('-',20-filled)+"]";
            string count=row.Count>=0?text.Format("workbench.prediction.count",row.Count.ToString(
                CultureInfo.InvariantCulture)):"";
            string label=row.Label;
            if(varietyNames!=null&&varietyNames.TryGetValue(row.Key,out var varietyName))
                label=string.Concat(label," · ",text.Format("variety.status.matched",varietyName));
            return new BreedingProbabilityRowItem(label,row.PercentText,count,bar);
        }).ToArray();
    }

    internal BreedingPredictionResult? CurrentPrediction=>prediction;

    private string? SafeEvaluationRuleFingerprint()
    {
        try
        {
            var rules=evaluationRuleSetProvider?.Invoke();
            return rules==null||!rules.IsTrusted?null:rules.Fingerprint;
        }
        catch(Exception)
        {
            return null;
        }
    }

    private IReadOnlyList<BreedingUsePredictionRowItem> BuildUsePredictionRows(BreedingPredictionResult? result)
    {
        if(result==null||result.UsePredictions.Count==0)return Array.Empty<BreedingUsePredictionRowItem>();
        var rows=new List<BreedingUsePredictionRowItem>(result.UsePredictions.Count);
        foreach(var item in result.UsePredictions)
        {
            if(item==null)continue;
            var parts=new List<string>();
            foreach(var mass in item.Distribution)
            {
                string label=mass.State==UseEvaluationDisplayState.Evaluated
                    ?UseEvaluationPresenter.GradeLabel(mass.Grade,text)
                    :UseEvaluationPresenter.StatusLabel(mass.State,text);
                string percent=(Math.Clamp(mass.ProbabilityMass,0d,1d)*100).ToString("0.##",
                    CultureInfo.InvariantCulture)+"%";
                parts.Add(text.Format("workbench.prediction.use-entry",label,percent));
            }
            if(item.UnknownMass>0)
            {
                string percent=(Math.Clamp(item.UnknownMass,0d,1d)*100).ToString("0.##",
                    CultureInfo.InvariantCulture)+"%";
                parts.Add(text.Format("workbench.prediction.use-entry",
                    text.Text("workbench.prediction.use-unknown"),percent));
            }
            var detail=new List<string>();
            if(item.HasVisibleGrades&&item.MinGrade.HasValue&&item.MaxGrade.HasValue)
            {
                detail.Add(text.Format("workbench.prediction.use-range",
                    UseEvaluationPresenter.GradeLabel(item.MinGrade,text),
                    UseEvaluationPresenter.GradeLabel(item.MaxGrade,text)));
            }
            if(item.IsApproximate)detail.Add(text.Text("breeding.prediction.strategy.approximate"));
            if(item.IsTruncated)detail.Add(text.Text("workbench.prediction.uses-truncated"));
            else if(!item.IsComplete&&item.UnknownMass>0)detail.Add(text.Text("workbench.prediction.uses-partial"));
            rows.Add(new BreedingUsePredictionRowItem(item.UseName,string.Join(" · ",parts),
                string.Join(" · ",detail)));
        }
        return rows.AsReadOnly();
    }

    public void Refresh()
    {
        var live=liveConfigProvider?.Invoke();
        if(live!=null&&live.Valid())config=live;
        var source=sourceReader()??BreedingViewSource.Unavailable();
        sourceCache=source;
        RefreshTechnologyLocks();
        string? currentEvaluationFingerprint=SafeEvaluationRuleFingerprint();
        if(!string.Equals(lastEvaluationRuleFingerprint,currentEvaluationFingerprint,StringComparison.Ordinal))
        {
            // 规则从不可用恢复为可用同样属于指纹变化，必须清理旧缓存与旧预测结果。
            cache.Clear();
            ClearPredictionResult();
            lastEvaluationRuleFingerprint=currentEvaluationFingerprint;
        }
        bool structureChanged=source.SaveGeneration!=lastSaveGeneration||
            source.CodexRevision!=lastCodexRevision||source.Difficulty!=lastDifficulty||
            source.CoreRevision!=lastCoreRevision||source.BreedingRevision!=lastBreedingRevision;
        if(structureChanged)
        {
            if(source.SaveGeneration!=lastSaveGeneration||source.CodexRevision!=lastCodexRevision||
                source.Difficulty!=lastDifficulty)cache.Clear();
            if(lastSaveGeneration!=-1||lastCodexRevision!=-1||lastDifficulty!=(ResearchDifficulty)(-1))
                ClearPredictionResult();
        }
        lastSaveGeneration=source.SaveGeneration;
        lastCodexRevision=source.CodexRevision;
        lastDifficulty=source.Difficulty;
        lastCoreRevision=source.CoreRevision;
        lastBreedingRevision=source.BreedingRevision;
        SyncSelections();
        RebuildInventory();
        batches=(source.Batches??Array.Empty<HostBreedingBatchView>())
            .Where(batch=>batch!=null&&batch.Status is not (HostBreedingBatchStatus.Claimed or HostBreedingBatchStatus.Failed))
            .Select(BuildBatch).ToArray();
        RefreshQuotes();
        if(source.Status!=HostBreedingReadStatus.Available)
            statusMessage=text.Text("workbench.status."+(source.Status==HostBreedingReadStatus.Corrupt
                ?"corrupt":source.IsGuestReadOnly?"guest":"unavailable"));
        else if(string.IsNullOrEmpty(statusMessage))
            statusMessage=text.Text("workbench.status.ready");
        NotifyAll();
    }

    private BreedingViewSource ReadBatchSource(Func<BreedingViewSource> reader)
    {
        var source=reader()??BreedingViewSource.Unavailable();
        sourceCache=source;
        return source;
    }

    private static bool IsRelevantItem(BreedingInventoryItem? item)=>
        item!=null&&(item.Relevant||item.CanNursery||item.CanParent||item.Material!=null);

    private BreedingInventoryItem? FindSourceItem(int? slot,string? materialId,string? qualifiedItemId=null)
    {
        if(slot==null)return null;
        var source=Source();
        foreach(var item in source.Inventory??Array.Empty<BreedingInventoryItem>())
        {
            if(item==null||item.SlotIndex!=slot.Value)continue;
            if(materialId!=null&&!string.Equals(item.MaterialId,materialId,StringComparison.Ordinal))continue;
            if(qualifiedItemId!=null&&
                !string.Equals(item.QualifiedItemId,qualifiedItemId,StringComparison.Ordinal))continue;
            return item;
        }
        return null;
    }

    private bool UsesSecondParentSlot=>
        page==BreedingWorkbenchPage.Cross||(page==BreedingWorkbenchPage.Prediction&&!predictionSelf);

    private bool IsParentPage=>page is BreedingWorkbenchPage.Self or BreedingWorkbenchPage.Cross or
        BreedingWorkbenchPage.Prediction;

    private void ClearSelectionsForPage()
    {
        if(page==BreedingWorkbenchPage.Nursery)
        {
            parent1Slot=null;parent1MaterialId=null;parent1Quantity=0;
            parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;
        }
        else
        {
            nurserySourceSlot=null;nurserySourceMaterialId=null;nurseryQuantity=1;
            if(!UsesSecondParentSlot){parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;}
        }
    }

    private void SyncSelections()
    {
        int? beforeNursery=nurserySourceSlot;
        string? beforeNurseryId=nurserySourceMaterialId;
        int? beforeP1=parent1Slot;
        string? beforeP1Id=parent1MaterialId;
        int beforeP1Quantity=parent1Quantity;
        int? beforeP2=parent2Slot;
        string? beforeP2Id=parent2MaterialId;
        int beforeP2Quantity=parent2Quantity;

        if(page==BreedingWorkbenchPage.Nursery)
        {
            parent1Slot=null;parent1MaterialId=null;parent1Quantity=0;
            parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;
            var first=FindSourceItem(nurserySourceSlot,nurserySourceMaterialId);
            if(first==null||!first.CanNursery){nurserySourceSlot=null;nurserySourceMaterialId=null;nurseryQuantity=1;}
        }
        else
        {
            nurserySourceSlot=null;nurserySourceMaterialId=null;nurseryQuantity=1;
            var p1=FindSourceItem(parent1Slot,parent1MaterialId);
            if(p1==null||!p1.CanParent){parent1Slot=null;parent1MaterialId=null;parent1Quantity=0;}
            else parent1Quantity=p1.Quantity;
            if(!UsesSecondParentSlot)
            {
                parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;
            }
            else
            {
                var p2=FindSourceItem(parent2Slot,parent2MaterialId);
                if(p2==null||!p2.CanParent){parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;}
                else
                {
                    var currentP1=FindSourceItem(parent1Slot,parent1MaterialId);
                    bool sameSpecies=currentP1==null||string.IsNullOrWhiteSpace(currentP1.SpeciesId)||
                        string.IsNullOrWhiteSpace(p2.SpeciesId)||
                        string.Equals(currentP1.SpeciesId,p2.SpeciesId,StringComparison.Ordinal);
                    bool enoughIndividuals=p2.SlotIndex!=currentP1?.SlotIndex||p2.Quantity>=2;
                    bool firstSelected=currentP1!=null;
                    if(!firstSelected||!sameSpecies||!enoughIndividuals)
                    {
                        parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;
                    }
                    else parent2Quantity=p2.Quantity;
                }
            }
        }
        ClampQuantities();
        if(beforeNursery!=nurserySourceSlot||beforeNurseryId!=nurserySourceMaterialId||
            beforeP1!=parent1Slot||beforeP1Id!=parent1MaterialId||beforeP1Quantity!=parent1Quantity||
            beforeP2!=parent2Slot||beforeP2Id!=parent2MaterialId||beforeP2Quantity!=parent2Quantity)
            ClearPredictionResult();
    }

    private string? ResolveReason(string? reasonKey,string fallbackKey)
    {
        string key=string.IsNullOrWhiteSpace(reasonKey)?fallbackKey:reasonKey!;
        string? value=TryTranslate(key)??TryTranslate(fallbackKey);
        return string.IsNullOrWhiteSpace(value)?null:value;
    }

    private bool FirstActionEligible(BreedingInventoryItem item)=>
        page==BreedingWorkbenchPage.Nursery?item.CanNursery:
        IsParentPage&&item.CanParent;

    private bool SecondActionEligible(BreedingInventoryItem item)
    {
        if(!UsesSecondParentSlot||!item.CanParent)return false;
        var first=SelectedParent1();
        if(first==null)return false;
        if(!string.IsNullOrWhiteSpace(first.Item.SpeciesId)&&!string.IsNullOrWhiteSpace(item.SpeciesId)&&
            !string.Equals(first.Item.SpeciesId,item.SpeciesId,StringComparison.Ordinal))return false;
        if(first.Item.SlotIndex==item.SlotIndex&&item.Quantity<2)return false;
        return true;
    }

    private string? FirstReason(BreedingInventoryItem item)
    {
        if(FirstActionEligible(item))return null;
        return page==BreedingWorkbenchPage.Nursery
            ?ResolveReason(item.NurseryReasonKey,"workbench.error.harvest_required")
            :ResolveReason(item.ParentReasonKey,"workbench.error.seedling_required");
    }

    private string? SecondReason(BreedingInventoryItem item)
    {
        if(!UsesSecondParentSlot)return null;
        if(!item.CanParent)return ResolveReason(item.ParentReasonKey,"workbench.error.seedling_required");
        var first=SelectedParent1();
        if(first==null)return ResolveReason("workbench.error.select_first_parent","workbench.error.select_first_parent");
        if(!string.IsNullOrWhiteSpace(first.Item.SpeciesId)&&!string.IsNullOrWhiteSpace(item.SpeciesId)&&
            !string.Equals(first.Item.SpeciesId,item.SpeciesId,StringComparison.Ordinal))
            return ResolveReason("workbench.inventory.reason.different-species",
                "workbench.inventory.reason.different-species");
        if(first.Item.SlotIndex==item.SlotIndex&&item.Quantity<2)
            return ResolveReason("workbench.error.insufficient_individuals",
                "workbench.error.insufficient_individuals");
        return null;
    }

    private void RebuildInventory()
    {
        var source=Source();
        var entries=new List<BreedingInventoryEntry>();
        string firstLabel=FirstParentActionLabel;
        string secondLabel=SecondParentActionLabel;
        bool showSecond=UsesSecondParentSlot;
        foreach(var item in source.Inventory??Array.Empty<BreedingInventoryItem>())
        {
            if(!IsRelevantItem(item))continue;
            bool canSelectFirst=FirstActionEligible(item!);
            bool canSelectSecond=showSecond&&SecondActionEligible(item!);
            string status="";
            if(!canSelectFirst)
                status=FirstReason(item!)??string.Empty;
            else if(showSecond&&!canSelectSecond)
                status=SecondReason(item!)??string.Empty;
            var entry=new BreedingInventoryEntry(item!,firstLabel,secondLabel,showSecond,
                canSelectFirst,canSelectSecond,status);
            if(page==BreedingWorkbenchPage.Nursery)
            {
                if(nurserySourceSlot==item!.SlotIndex&&
                    (item.MaterialId==null||string.Equals(nurserySourceMaterialId,item.MaterialId,StringComparison.Ordinal)))
                    entry.SelectedFirst=true;
            }
            else if(IsParentPage)
            {
                if(parent1Slot==item!.SlotIndex&&
                    (item.MaterialId==null||string.Equals(parent1MaterialId,item.MaterialId,StringComparison.Ordinal)))
                    entry.SelectedFirst=true;
                if(showSecond&&parent2Slot==item!.SlotIndex&&
                    (item.MaterialId==null||string.Equals(parent2MaterialId,item.MaterialId,StringComparison.Ordinal)))
                    entry.SelectedSecond=true;
            }
            entries.Add(entry);
        }
        inventory=entries.ToArray();
    }

    private void ClampQuantities()
    {
        int nurseryMax=SelectedNursery()?.Item.Quantity??0;
        nurseryQuantity=nurseryMax<=0?1:Math.Clamp(nurseryQuantity,1,nurseryMax);
        int batchMax=ComputeBatchMax();
        batchQuantity=batchMax<=0?1:Math.Clamp(batchQuantity,1,batchMax);
    }

    private BreedingBatchEntry BuildBatch(HostBreedingBatchView batch)
    {
        string status=batch.Status switch
        {
            HostBreedingBatchStatus.InProgress=>text.Text("workbench.batch.status.in_progress"),
            HostBreedingBatchStatus.Ready=>text.Text("workbench.batch.status.ready"),
            HostBreedingBatchStatus.Claimed=>text.Text("workbench.batch.status.claimed"),
            _=>text.Text("workbench.batch.status.failed")
        };
        string progress=batch.Status==HostBreedingBatchStatus.InProgress
            ?text.Format("workbench.batch.progress",batch.SubmittedDay.ToString(CultureInfo.InvariantCulture),
                batch.ReadyDay.ToString(CultureInfo.InvariantCulture))
            :batch.Status==HostBreedingBatchStatus.Ready
                ?text.Text("workbench.batch.ready_progress"):string.Empty;
        string summary=batch.ClaimedOutputCount>0&&batch.RemainingOutputCount>0
            ?text.Format("workbench.batch.summary.partial",batch.Attempts.ToString(CultureInfo.InvariantCulture),
                batch.OutputCount.ToString(CultureInfo.InvariantCulture),
                batch.ClaimedOutputCount.ToString(CultureInfo.InvariantCulture),
                batch.RemainingOutputCount.ToString(CultureInfo.InvariantCulture))
            :text.Format("workbench.batch.summary",
                batch.Attempts.ToString(CultureInfo.InvariantCulture),batch.OutputCount.ToString(CultureInfo.InvariantCulture));
        var breakdown=new List<string>();
        foreach(var group in (batch.Kind=="Nursery"?Array.Empty<HostBreedingAttemptView>():
            batch.AttemptResults??Array.Empty<HostBreedingAttemptView>())
            .GroupBy(AttemptKey).OrderBy(group=>group.Key,StringComparer.Ordinal))
        {
            string label=text.SafeText("breeding.outcome."+group.Key,
                text.SafeText("breeding.outcome.unknown","Unknown outcome"));
            breakdown.Add(string.Concat(label," x",group.Count().ToString(CultureInfo.InvariantCulture)));
        }
        bool canClaim=batch.Status==HostBreedingBatchStatus.Ready&&Source().CanWrite&&!claimingAll&&IsClaimTechnologyUnlocked();
        string claim=canClaim?text.Text("workbench.batch.claim"):text.Text("workbench.batch.claim_unavailable");
        return new BreedingBatchEntry(batch,status,claim,canClaim,progress,summary,
            string.Join(text.Text("tooltip.separator"),breakdown),text);
    }

    private static string AttemptKey(HostBreedingAttemptView attempt)
    {
        if(attempt==null)return "unknown";
        if(!string.Equals(attempt.Status,nameof(StardewGenetics.Core.Reproduction.ReproductionStatus.Formed),
            StringComparison.Ordinal))
            return (attempt.Status+(attempt.FusionStatus==null?"":"."+attempt.FusionStatus)).ToLowerInvariant();
        if(attempt.Viable!=true)return "formed_nonviable";
        return attempt.Fertile==true?"formed_viable_fertile":"formed_viable_sterile";
    }

    private void NotifyAll()
    {
        foreach(var name in new[]
        {
            nameof(Pages),nameof(HasActivePage),nameof(IsActivePageLocked),nameof(ShowLockedNotice),
            nameof(ActivePageLockCondition),nameof(LockedNoticeText),
            nameof(InventoryHeader),nameof(Entries),nameof(HasEntries),nameof(IsInventoryEmpty),
            nameof(Batches),nameof(HasBatches),nameof(IsBatchesEmpty),nameof(ClaimAllLabel),
            nameof(CanClaimAll),nameof(ClaimAllOpacity),nameof(StatusLabel),nameof(LastActionLabel),
            nameof(HasStatusLabel),nameof(HasLastActionLabel),
            nameof(LastErrorLabel),nameof(HasLastError),nameof(LastActionFailed),nameof(StartOperationLabel),
            nameof(SecondaryOperationLabel),nameof(ShowNurseryControls),nameof(ShowBatchControls),
            nameof(ShowPredictionControls),nameof(ShowHighPrecisionAction),nameof(ShowTargetSelection),
            nameof(PageDescription),nameof(SelectionText),nameof(CompatibilityText),nameof(PageInfo),
            nameof(NurseryQuantityText),nameof(BatchQuantityText),nameof(NurseryCostPreview),
            nameof(BatchCostPreview),nameof(IsPolicyBlocked),nameof(PolicyBlockedLabel),
            nameof(ShowPolicyDetails),nameof(PolicyDetailsToggleLabel),nameof(PolicyDetails),
            nameof(HasPolicyDetails),
            nameof(BatchDurationPreview),nameof(MaxAttemptsPreview),nameof(ReductionPreview),
            nameof(CanWrite),nameof(IsReadOnly),nameof(IsGuestReadOnly),nameof(ReadOnlyReason),
            nameof(ShowWriteControls),nameof(HasPrediction),nameof(HasNoPrediction),nameof(PredictionHeader),
            nameof(PredictionStrategyLabel),nameof(PredictionReasonLabel),nameof(PredictionCompatibilityLabel),
            nameof(PredictionSampleLabel),nameof(PredictionUncertaintyLabel),nameof(PredictionDenominatorLabel),
            nameof(PredictionViableRateLabel),nameof(PredictionFertilityRateLabel),nameof(PredictionTargetLabel),
            nameof(PredictionParentSummary),nameof(HasPredictionOutcomes),nameof(HasPredictionGenotypes),
            nameof(HasPredictionPhenotypes),nameof(HasPredictionResistance),nameof(HasPredictionPloidies),nameof(HasPredictionChromosomes),
            nameof(HasPredictionLinkages),nameof(HasPredictionTargets),nameof(PredictionOutcomeRows),
            nameof(PredictionGenotypeRows),nameof(PredictionPhenotypeRows),nameof(PredictionResistanceRows),nameof(PredictionPloidyRows),
            nameof(PredictionChromosomeRows),nameof(PredictionLinkageRows),nameof(PredictionTargetRows),
            nameof(PredictionUsesHeader),nameof(HasPredictionUses),nameof(ShowPredictionUsesNotice),
            nameof(PredictionUsesNotice),nameof(PredictionUseRows),
            nameof(FirstParentActionLabel),nameof(SecondParentActionLabel),
            nameof(CancelPredictionLabel),nameof(TargetTraitsHeader),
            nameof(IsPredictionRunning),nameof(PredictionProgressLabel)
        })OnPropertyChanged(name);
    }

    private void NotifySelection()
    {
        foreach(var name in new[]
        {
            nameof(SelectionText),nameof(CompatibilityText),nameof(NurseryCostPreview),nameof(BatchCostPreview),
            nameof(IsPolicyBlocked),nameof(PolicyBlockedLabel),nameof(PolicyDetails),nameof(HasPolicyDetails),
            nameof(NurseryQuantityText),nameof(BatchQuantityText),nameof(Entries),nameof(StartOperationLabel),
            nameof(StatusLabel),nameof(HasStatusLabel),nameof(LastActionLabel),nameof(HasLastActionLabel),
            nameof(LastErrorLabel),nameof(HasLastError),nameof(LastActionFailed)
        })OnPropertyChanged(name);
    }

    public void SelectPage(BreedingPageOption option)
    {
        if(option==null)return;
        if(option.Locked||!IsPageUnlocked(option.Page))
        {
            SetTechnologyLockedError(option.Page);
            return;
        }
        if(hasActivePage&&page==option.Page)return;
        page=option.Page;
        hasActivePage=true;
        lastError=null;lastActionMessage=string.Empty;lastActionFailed=false;statusMessage=string.Empty;
        foreach(var item in pages)item.Selected=item.Page==page;
        ClearPredictionResult();
        ClearSelectionsForPage();
        SyncSelections();
        RebuildInventory();
        RefreshQuotes();
        NotifyAll();
    }

    public void PreviousPage()
    {
        int current=hasActivePage?(int)page:-1;
        for(int index=current-1;index>=0;index--)
        {
            if(!IsPageUnlocked(pages[index].Page))continue;
            SelectPage(pages[index]);
            return;
        }
    }

    public void NextPage()
    {
        int current=hasActivePage?(int)page:-1;
        for(int index=current+1;index<pages.Count;index++)
        {
            if(!IsPageUnlocked(pages[index].Page))continue;
            SelectPage(pages[index]);
            return;
        }
        if(!hasActivePage)
        {
            for(int index=0;index<pages.Count;index++)
            {
                if(!IsPageUnlocked(pages[index].Page))continue;
                SelectPage(pages[index]);
                return;
            }
        }
    }

    public void SelectPredictionMode(BreedingPredictionModeOption option)
    {
        if(option==null)return;
        predictionSelf=option.Self;
        foreach(var item in predictionModes)item.Selected=item.Self==predictionSelf;
        ClearPredictionResult();
        if(!UsesSecondParentSlot){parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;}
        SyncSelections();
        RebuildInventory();
        RefreshQuotes();
        NotifyAll();
    }

    public void ToggleTargetTrait(BreedingTargetTraitOption option)
    {
        if(option==null)return;
        option.Selected=!option.Selected;
        ClearPredictionResult();
        OnPropertyChanged(nameof(TargetTraits));
        foreach(var name in new[]
        {
            nameof(HasPrediction),nameof(HasNoPrediction)
        })OnPropertyChanged(name);
    }

    private static BreedingInventoryEntry SelectionHandle(BreedingInventoryItem item)=>
        new(item,string.Empty,string.Empty,false,true,false,string.Empty);

    private BreedingInventoryEntry? SelectedNursery()
    {
        if(page!=BreedingWorkbenchPage.Nursery||nurserySourceSlot==null)return null;
        var item=FindSourceItem(nurserySourceSlot,nurserySourceMaterialId);
        return item!=null&&item.CanNursery?SelectionHandle(item):null;
    }

    private BreedingInventoryEntry? SelectedParent1()
    {
        if(!IsParentPage||parent1Slot==null)return null;
        var item=FindSourceItem(parent1Slot,parent1MaterialId);
        return item!=null&&item.CanParent?SelectionHandle(item):null;
    }

    private BreedingInventoryEntry? SelectedParent2()
    {
        if(!UsesSecondParentSlot||parent2Slot==null)return null;
        var item=FindSourceItem(parent2Slot,parent2MaterialId);
        return item!=null&&item.CanParent?SelectionHandle(item):null;
    }

    private int ComputeBatchMax()
    {
        if(page==BreedingWorkbenchPage.Nursery)
            return Math.Min(EffectiveMaxBatchAttempts,SelectedNursery()?.Item.Quantity??0);
        var first=SelectedParent1();
        if(first==null||!first.Item.CanParent)return 0;
        int max=Math.Min(EffectiveMaxBatchAttempts,first.Item.Quantity);
        if(page==BreedingWorkbenchPage.Cross)
        {
            var second=SelectedParent2();
            if(second==null)return 0;
            if(second.Item.SlotIndex==first.Item.SlotIndex)
                max=Math.Min(max,first.Item.Quantity/2);
            else max=Math.Min(max,Math.Min(first.Item.Quantity,second.Item.Quantity));
        }
        else if(page==BreedingWorkbenchPage.Prediction&&!predictionSelf)
        {
            var second=SelectedParent2();
            if(second==null)return 0;
            if(second.Item.SlotIndex==first.Item.SlotIndex)max=Math.Min(max,first.Item.Quantity/2);
            else max=Math.Min(max,Math.Min(first.Item.Quantity,second.Item.Quantity));
        }
        return Math.Max(0,max);
    }

    public int NurseryQuantity
    {
        get=>nurseryQuantity;
        set
        {
            int max=Math.Max(1,SelectedNursery()?.Item.Quantity??1);
            int clamped=Math.Clamp(value,1,max);
            if(nurseryQuantity==clamped)return;
            nurseryQuantity=clamped;
            ClearPredictionResult();
            RefreshQuotes();
            NotifySelection();
        }
    }

    public int BatchQuantity
    {
        get=>batchQuantity;
        set
        {
            int max=Math.Max(1,ComputeBatchMax());
            int clamped=Math.Clamp(value,1,max);
            if(batchQuantity==clamped)return;
            batchQuantity=clamped;
            ClearPredictionResult();
            RefreshQuotes();
            NotifySelection();
        }
    }

    public void IncreaseQuantity()
    {
        if(page==BreedingWorkbenchPage.Nursery)NurseryQuantity++;
        else BatchQuantity++;
    }

    public void DecreaseQuantity()
    {
        if(page==BreedingWorkbenchPage.Nursery)NurseryQuantity--;
        else BatchQuantity--;
    }

    public void MaxQuantity()
    {
        if(page==BreedingWorkbenchPage.Nursery)
        {
            int max=Math.Max(1,SelectedNursery()?.Item.Quantity??1);
            NurseryQuantity=max;
        }
        else
        {
            int max=Math.Max(1,ComputeBatchMax());
            BatchQuantity=max;
        }
    }

    public void SelectFirst(BreedingInventoryEntry? entry)
    {
        if(entry==null)return;
        if(!hasActivePage||!IsPageUnlocked(page))
        {
            SetTechnologyLockedError(page);
            return;
        }
        if(!Source().CanWrite&&!Source().IsGuestReadOnly)
        {
            SetError("workbench.error.readonly");
            return;
        }
        var current=FindSourceItem(entry.Item.SlotIndex,entry.Item.MaterialId,entry.Item.QualifiedItemId);
        if(current==null)
        {
            SetError("workbench.error.source_changed");
            return;
        }
        if(page==BreedingWorkbenchPage.Nursery)
        {
            if(!current.CanNursery)
            {
                SetError(current.NurseryReasonKey??"workbench.error.harvest_required");
                return;
            }
            SetNursery(current);
        }
        else if(IsParentPage)
        {
            if(!current.CanParent)
            {
                SetError(current.ParentReasonKey??"workbench.error.seedling_required");
                return;
            }
            SetParent1(current);
            if(parent2Slot!=null)
            {
                var selectedSecond=FindSourceItem(parent2Slot,parent2MaterialId);
                if(selectedSecond!=null&&!string.IsNullOrWhiteSpace(current.SpeciesId)&&
                    !string.IsNullOrWhiteSpace(selectedSecond.SpeciesId)&&
                    !string.Equals(current.SpeciesId,selectedSecond.SpeciesId,StringComparison.Ordinal))
                {
                    parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;
                }
            }
        }
        else
        {
            SetError("workbench.error.operation-page");
            return;
        }
        ClearPredictionResult();
        SyncSelections();
        RebuildInventory();
        RefreshQuotes();
        lastError=null;
        lastActionMessage=string.Empty;
        lastActionFailed=false;
        statusMessage=SelectionText;
        NotifyAll();
    }

    public void SelectSecond(BreedingInventoryEntry? entry)
    {
        if(entry==null)return;
        if(!hasActivePage||!IsPageUnlocked(page))
        {
            SetTechnologyLockedError(page);
            return;
        }
        if(page is not (BreedingWorkbenchPage.Cross or BreedingWorkbenchPage.Prediction))
        {
            SetError("workbench.error.second_parent");
            return;
        }
        if(page==BreedingWorkbenchPage.Prediction&&predictionSelf)
        {
            predictionSelf=false;
            foreach(var option in predictionModes)option.Selected=!option.Self;
            OnPropertyChanged(nameof(PredictionModes));
        }
        var current=FindSourceItem(entry.Item.SlotIndex,entry.Item.MaterialId,entry.Item.QualifiedItemId);
        if(current==null)
        {
            SetError("workbench.error.source_changed");
            return;
        }
        if(!current.CanParent)
        {
            SetError(current.ParentReasonKey??"workbench.error.seedling_required");
            return;
        }
        var first=SelectedParent1();
        if(first==null)
        {
            SetError("workbench.error.select_first_parent");
            return;
        }
        if(!string.IsNullOrWhiteSpace(first.Item.SpeciesId)&&!string.IsNullOrWhiteSpace(current.SpeciesId)&&
            !string.Equals(first.Item.SpeciesId,current.SpeciesId,StringComparison.Ordinal))
        {
            SetError("workbench.inventory.reason.different-species");
            return;
        }
        if(first.Item.SlotIndex==current.SlotIndex&&current.Quantity<2)
        {
            SetError("workbench.error.insufficient_individuals");
            return;
        }
        parent2Slot=current.SlotIndex;
        parent2MaterialId=current.MaterialId;
        parent2Quantity=current.Quantity;
        ClearPredictionResult();
        SyncSelections();
        RebuildInventory();
        RefreshQuotes();
        lastError=null;
        lastActionMessage=string.Empty;
        lastActionFailed=false;
        statusMessage=SelectionText;
        NotifyAll();
    }

    private void SetNursery(BreedingInventoryItem item)
    {
        nurserySourceSlot=item.SlotIndex;
        nurserySourceMaterialId=item.MaterialId;
        nurseryQuantity=Math.Clamp(nurseryQuantity,1,Math.Max(1,item.Quantity));
        parent1Slot=null;parent1MaterialId=null;parent1Quantity=0;
        parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;
    }

    private void SetParent1(BreedingInventoryItem item)
    {
        parent1Slot=item.SlotIndex;
        parent1MaterialId=item.MaterialId;
        parent1Quantity=item.Quantity;
        if(item.SlotIndex!=parent2Slot){parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;}
        else if(item.Quantity<2){parent2Slot=null;parent2MaterialId=null;parent2Quantity=0;}
        nurserySourceSlot=null;nurserySourceMaterialId=null;
        batchQuantity=1;
    }

    private string BuildSelectionText()
    {
        var source=Source();
        if(page==BreedingWorkbenchPage.Nursery)
        {
            var entry=SelectedNursery();
            return entry==null?text.Text("workbench.selection.none"):
                text.Format("workbench.selection.harvest",entry.Item.ItemName,entry.Item.Quantity.ToString(
                    CultureInfo.InvariantCulture));
        }
        var first=SelectedParent1();
        var second=SelectedParent2();
        if(first==null)return text.Text("workbench.selection.none");
        if(page is BreedingWorkbenchPage.Cross || page==BreedingWorkbenchPage.Prediction&&!predictionSelf)
        {
            if(second==null)return text.Format("workbench.selection.parent1",first.Item.ItemName,first.Item.Quantity.ToString(
                CultureInfo.InvariantCulture));
            return text.Format("workbench.selection.parents",first.Item.ItemName,second.Item.ItemName,
                first.Item.SlotIndex==second.Item.SlotIndex
                    ?text.SafeText("workbench.selection.relation.same","same slot")
                    :text.SafeText("workbench.selection.relation.distinct","different slots"));
        }
        return text.Format("workbench.selection.parent1",first.Item.ItemName,first.Item.Quantity.ToString(
            CultureInfo.InvariantCulture));
    }

    private string BuildCompatibilityText()
    {
        if(query==null||catalog==null)return text.Text("workbench.compatibility.unavailable");
        if(page is not (BreedingWorkbenchPage.Self or BreedingWorkbenchPage.Cross or BreedingWorkbenchPage.Prediction))
            return text.Text("workbench.compatibility.operation-none");
        var selection=BuildParentChoice(out _,out var error);
        if(selection==null)return string.IsNullOrEmpty(error)?text.Text("workbench.compatibility.select-parents"):
            ResolveError(error);
        var ruleId=BreedingRuleSelector.Select(query,catalog,selection.Value.First,selection.Value.Second,out var compatibility,out _);
        if(ruleId==null||compatibility==null)
        {
            if(compatibility?.BlockingStatus==ReproductionStatus.ParentInfertile)
                return text.Text("breeding.compatible.infertile");
            return text.Text("breeding.compatible.incompatible");
        }
        if(!compatibility.Compatible)
            return compatibility.BlockingStatus==ReproductionStatus.ParentInfertile
                ?text.Text("breeding.compatible.infertile"):text.Text("breeding.compatible.incompatible");
        return text.Text("breeding.compatible.yes");
    }

    private (ReproductionParent First,ReproductionParent? Second)? BuildParentChoice(out bool self,
        out string? error)
    {
        self=page==BreedingWorkbenchPage.Self||page==BreedingWorkbenchPage.Prediction&&predictionSelf;
        error=null;
        var first=SelectedParent1();
        if(first==null||first.Item.Material?.Record==null)
        {
            error="select-parent1";
            return null;
        }
        var firstParent=new ReproductionParent(first.Item.MaterialId??("slot:"+first.Item.SlotIndex),
            first.Item.Material.Record);
        var second=SelectedParent2();
        if(!self)
        {
            if(second==null||second.Item.Material?.Record==null)
            {
                error="select-parent2";
                return null;
            }
            string secondId;
            if(second.Item.SlotIndex==first.Item.SlotIndex)
            {
                if(second.Item.Quantity<2)
                {
                    error="insufficient_individuals";
                    return null;
                }
                secondId=(second.Item.MaterialId??("slot:"+second.Item.SlotIndex))+":2";
            }
            else secondId=second.Item.MaterialId??("slot:"+second.Item.SlotIndex);
            return (firstParent,new ReproductionParent(secondId,second.Item.Material.Record));
        }
        return (firstParent,firstParent);
    }

    private (ReproductionParent First,ReproductionParent? Second)? BuildPredictionPair(
        out ReproductionMode mode,out string? error)
    {
        var pair=BuildParentChoice(out bool self,out error);
        mode=self?ReproductionMode.SelfFertilization:ReproductionMode.CrossFertilization;
        return pair;
    }

    private string ResolveError(string? code)
    {
        if(string.IsNullOrWhiteSpace(code))return GenericErrorText();
        string trimmed=code.Trim();
        string key=trimmed.Replace("host.breeding.","",StringComparison.Ordinal)
            .Replace("host.gameplay_policy.","",StringComparison.Ordinal);
        string? value=TryTranslate("workbench.error."+key);
        if(value!=null)return value;
        string alternate=key.Contains('-')?key.Replace('-','_'):key.Replace('_','-');
        if(!string.Equals(alternate,key,StringComparison.Ordinal))
        {
            value=TryTranslate("workbench.error."+alternate);
            if(value!=null)return value;
        }
        value=TryTranslate("workbench.error."+trimmed);
        if(value!=null)return value;
        if(key.StartsWith("material.",StringComparison.Ordinal)||
            key.StartsWith("host.material.",StringComparison.Ordinal))
            return TryTranslate("workbench.error.unavailable")??GenericErrorText();
        return GenericErrorText();
    }

    private void SetError(string key,string? explicitText=null)
    {
        lastError=!string.IsNullOrWhiteSpace(explicitText)
            ?explicitText
            :TryTranslate(key)??GenericErrorText();
        lastActionFailed=true;
        statusMessage=lastError;
        lastActionMessage=lastError;
        NotifySelection();
        OnPropertyChanged(nameof(LastErrorLabel));
        OnPropertyChanged(nameof(HasLastError));
        OnPropertyChanged(nameof(HasStatusLabel));
        OnPropertyChanged(nameof(HasLastActionLabel));
        OnPropertyChanged(nameof(LastActionFailed));
    }

    public void StartNursery()
    {
        lastActionFailed=false;
        if(!CheckWritable())return;
        if(!IsPageUnlocked(BreedingWorkbenchPage.Nursery)||!hasActivePage)
        {
            SetTechnologyLockedError(BreedingWorkbenchPage.Nursery);
            return;
        }
        if(page!=BreedingWorkbenchPage.Nursery)
        {
            SetError("workbench.error.operation-page");
            return;
        }
        var source=Source();
        var entry=SelectedNursery();
        if(entry==null){SetError("workbench.error.select-harvest");return;}
        if(nurseryQuantity<1||nurseryQuantity>entry.Item.Quantity){SetError("workbench.error.invalid-quantity");return;}
        var quote=nurseryQuote;
        if(quote==null||quote.Status!=HostGameplayQuoteStatus.Available||quote.Quote==null)
        {
            SetError("workbench.error.policy_blocked",BlockedText(quote));
            return;
        }
        var q=quote.Quote;
        var request=new HostBreedingRequest(
            RequestId:Guid.NewGuid().ToString("N"),
            Action:HostBreedingAction.Nursery,
            ExpectedCoreRevision:source.CoreRevision,
            ExpectedBreedingRevision:source.BreedingRevision,
            SourceSlot:entry.Item.SlotIndex,
            Quantity:nurseryQuantity,
            ExpectedSourceQuantity:entry.Item.Quantity,
            ExpectedMaterialId:entry.Item.MaterialId,
            FeePerItem:q.GoldBasePerUnit,
            DurationDays:config.BreedingDurationDays,
            TransplantReductionDays:config.TransplantGrowthReductionDays)
        {
            ExpectedGoldCost=q.GoldCost,
            ExpectedMaterialConsumption=q.MaterialConsumption??nurseryQuantity,
            ExpectedOutputQuantity=q.OutputQuantity??nurseryQuantity
        };
        var result=operations.Submit(request);
        bool previewChanged=HandlePreviewChanged(result);
        ApplyOperationResult(result,"workbench.action.nursery.success",
            r=>text.Format("workbench.action.nursery.success",r.OutputCount.ToString(CultureInfo.InvariantCulture),
                FormatMoney(r.MoneySpent)));
        if(previewChanged)lastError=text.Text("workbench.error.preview_changed");
        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
        {
            nurserySourceSlot=null;nurserySourceMaterialId=null;
        }
        lastActionMessage=lastError??string.Empty;
        Refresh();
    }

    private bool HandlePreviewChanged(HostBreedingOperationResult result)=>
        string.Equals(result.ErrorCode,"host.breeding.preview_changed",StringComparison.Ordinal)||
        string.Equals(result.ErrorCode,"host.breeding.stale",StringComparison.Ordinal);

    public void StartBatch()
    {
        lastActionFailed=false;
        if(!CheckWritable())return;
        if(page is not (BreedingWorkbenchPage.Self or BreedingWorkbenchPage.Cross))
        {
            SetError("workbench.error.operation-page");
            return;
        }
        if(!IsPageUnlocked(page)||!hasActivePage)
        {
            SetTechnologyLockedError(page);
            return;
        }
        bool self=page==BreedingWorkbenchPage.Self;
        var source=Source();
        var first=SelectedParent1();
        if(first==null||first.Item.MaterialId==null){SetError("workbench.error.select-parent1");return;}
        BreedingInventoryEntry? second=null;
        if(!self)
        {
            second=SelectedParent2();
            if(second==null||second.Item.MaterialId==null){SetError("workbench.error.select-parent2");return;}
            if(second.Item.SlotIndex==first.Item.SlotIndex&&first.Item.Quantity<2)
            {
                SetError("workbench.error.insufficient-individuals");
                return;
            }
        }
        if(batchQuantity<1||batchQuantity>ComputeBatchMax())
        {
            SetError("workbench.error.invalid-quantity");
            return;
        }
        var pair=BuildParentChoice(out _,out var parentError);
        if(pair==null){SetError("workbench.error."+(parentError??"select-parents"));return;}
        string? ruleError=null;
        string? ruleId=query!=null&&catalog!=null
            ?BreedingRuleSelector.Select(query,catalog,pair.Value.First,pair.Value.Second,out _,out ruleError)
            :null;
        if(ruleId==null)
        {
            lastError=ResolveError(ruleError??"incompatible");
            lastActionFailed=true;
            statusMessage=lastError;
            lastActionMessage=lastError;
            NotifyAll();
            return;
        }
        var quote=batchQuote;
        if(quote==null||quote.Status!=HostGameplayQuoteStatus.Available||quote.Quote==null)
        {
            SetError("workbench.error.policy_blocked",BlockedText(quote));
            return;
        }
        var q=quote.Quote;
        var request=new HostBreedingRequest(
            RequestId:Guid.NewGuid().ToString("N"),
            Action:self?HostBreedingAction.StartSelfBatch:HostBreedingAction.StartCrossBatch,
            ExpectedCoreRevision:source.CoreRevision,
            ExpectedBreedingRevision:source.BreedingRevision,
            SourceSlot:first.Item.SlotIndex,
            SecondSlot:self?-1:second!.Item.SlotIndex,
            Quantity:batchQuantity,
            ExpectedSourceQuantity:first.Item.Quantity,
            ExpectedSecondQuantity:self?0:second!.Item.Quantity,
            ExpectedMaterialId:first.Item.MaterialId,
            ExpectedSecondMaterialId:self?null:second!.Item.MaterialId,
            FeePerItem:q.GoldBasePerUnit,
            DurationDays:config.BreedingDurationDays,
            TransplantReductionDays:config.TransplantGrowthReductionDays,
            RuleId:ruleId)
        {
            ExpectedGoldCost=q.GoldCost
        };
        var result=operations.Submit(request);
        bool previewChanged=HandlePreviewChanged(result);
        ApplyOperationResult(result,"workbench.action.batch.success",
            r=>text.Format("workbench.action.batch.success",
                Math.Max(0,r.CreatedCount).ToString(CultureInfo.InvariantCulture),
                r.OutputCount.ToString(CultureInfo.InvariantCulture)));
        if(previewChanged)lastError=text.Text("workbench.error.preview_changed");
        lastActionMessage=lastError??statusMessage;
        Refresh();
    }

    public void ClaimBatch(BreedingBatchEntry? entry)
    {
        lastActionFailed=false;
        if(claimingAll)return;
        if(!CheckWritable())return;
        if(!IsClaimTechnologyUnlocked())
        {
            string condition=TechnologyUnlockResolver.DescribeRequirement(text,config.Progression,
                CurrentSkillLevel(),TechnologyKey.ArtificialHybridization);
            SetError("workbench.error.technology_locked",
                text.Format("workbench.error.technology_locked_detail",condition));
            return;
        }
        if(entry==null||!entry.CanClaim){SetError("workbench.error.claim-unavailable");return;}
        var source=Source();
        var request=new HostBreedingRequest(
            RequestId:Guid.NewGuid().ToString("N"),
            Action:HostBreedingAction.ClaimBatch,
            ExpectedCoreRevision:source.CoreRevision,
            ExpectedBreedingRevision:source.BreedingRevision,
            Quantity:1,
            BatchId:entry.BatchId);
        ApplyOperationResult(operations.Submit(request),"workbench.action.claim.success",
            r=>text.Format("workbench.action.claim.success",
                r.CreatedCount.ToString(CultureInfo.InvariantCulture)));
        lastActionMessage=lastError??statusMessage;
        Refresh();
    }

    /// <summary>
    /// 一键领取：按稳定顺序逐批复用现有单批领取事务，跳过未完成/无剩余产物/不具资格批次；
    /// 背包不足或任一事务失败立即停止后续并保留已成功结果，统一刷新并反馈批次数、产物数与原因。
    /// </summary>
    public void ClaimAllBatches()
    {
        if(claimingAll)return;
        lastActionFailed=false;
        if(!CheckWritable())return;
        if(!IsClaimTechnologyUnlocked())
        {
            string condition=TechnologyUnlockResolver.DescribeRequirement(text,config.Progression,
                CurrentSkillLevel(),TechnologyKey.ArtificialHybridization);
            SetError("workbench.error.technology_locked",
                text.Format("workbench.error.technology_locked_detail",condition));
            return;
        }
        Refresh();
        var candidates=batches.Where(entry=>entry.Batch.Status==HostBreedingBatchStatus.Ready&&
                entry.Batch.RemainingOutputCount>0&&Source().CanWrite)
            .OrderBy(entry=>entry.Batch.SubmittedDay)
            .ThenBy(entry=>entry.Batch.ReadyDay)
            .ThenBy(entry=>entry.Batch.BatchId,StringComparer.Ordinal)
            .Select(entry=>entry.Batch.BatchId).ToArray();
        if(candidates.Length==0)
        {
            statusMessage=text.Text("workbench.action.claim-all.empty");
            lastActionMessage=statusMessage;
            lastActionFailed=false;
            Refresh();
            return;
        }
        claimingAll=true;
        int claimedBatches=0,claimedOutputs=0;
        string? stopReason=null;
        try
        {
            NotifyAll();
            var reader=batchSourceReader??sourceReader;
            foreach(string batchId in candidates)
            {
                var source=ReadBatchSource(reader);
                var current=(source.Batches??Array.Empty<HostBreedingBatchView>())
                    .FirstOrDefault(batch=>string.Equals(batch.BatchId,batchId,StringComparison.Ordinal));
                if(source.Status!=HostBreedingReadStatus.Available||current==null||
                    current.Status!=HostBreedingBatchStatus.Ready||
                    current.RemainingOutputCount<=0||!source.CanWrite)continue;
                var request=new HostBreedingRequest(
                    RequestId:Guid.NewGuid().ToString("N"),
                    Action:HostBreedingAction.ClaimBatch,
                    ExpectedCoreRevision:source.CoreRevision,
                    ExpectedBreedingRevision:source.BreedingRevision,
                    Quantity:1,
                    BatchId:batchId);
                var result=operations.Submit(request);
                if(result.Status is not (HostOperationStatus.Completed or HostOperationStatus.Reused))
                {
                    stopReason=ResolveError(result.ErrorCode);
                    lastError=stopReason;
                    break;
                }
                claimedBatches++;
                claimedOutputs+=Math.Max(0,result.CreatedCount);
                var afterSource=ReadBatchSource(reader);
                var after=(afterSource.Batches??Array.Empty<HostBreedingBatchView>())
                    .FirstOrDefault(batch=>string.Equals(batch.BatchId,batchId,StringComparison.Ordinal));
                if(after!=null&&after.Status==HostBreedingBatchStatus.Ready&&after.RemainingOutputCount>0)
                {
                    // 事务成功但该批次仍有剩余产物（空槽不足导致的部分领取）：停止后续批次。
                    stopReason=ResolveError("host.breeding.no_space");
                    lastError=stopReason;
                    break;
                }
            }
            if(claimedBatches>0)
            {
                cache.Clear();
                ClearPredictionResult();
            }
        }
        finally
        {
            claimingAll=false;
        }
        lastActionFailed=stopReason!=null;
        var summary=text.Format("workbench.action.claim-all.success",
            claimedBatches.ToString(CultureInfo.InvariantCulture),claimedOutputs.ToString(CultureInfo.InvariantCulture));
        if(stopReason!=null)
            summary=string.Concat(summary," ",text.Format("workbench.action.claim-all.stopped",stopReason));
        statusMessage=summary;
        lastActionMessage=summary;
        if(stopReason==null)lastError=null;
        Refresh();
    }

    public void OpenGeneBank()=>operations.OpenGeneBank();

    private bool CheckWritable()
    {
        var source=Source();
        if(!source.CanWrite)
        {
            lastError=source.IsGuestReadOnly?text.Text("workbench.readonly.guest"):text.Text("workbench.readonly.host");
            lastActionFailed=true;statusMessage=lastError;lastActionMessage=lastError;
            NotifyAll();
            return false;
        }
        return true;
    }

    private void ApplyOperationResult(HostBreedingOperationResult result,string successKey,
        Func<HostBreedingOperationResult,string> formatter)
    {
        if(result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused)
        {
            lastError=null;lastActionFailed=false;
            statusMessage=formatter(result);
            lastActionMessage=statusMessage;
            cache.Clear();
            ClearPredictionResult();
            return;
        }
        lastError=ResolveError(result.ErrorCode);
        lastActionFailed=true;
        statusMessage=lastError;
        lastActionMessage=lastError;
    }

    public void RunPrediction()=>RunPredictionInternal(false);

    public void RunHighPrecisionPrediction()=>RunPredictionInternal(true);

    public bool IsPredictionRunning=>pendingPrediction!=null;
    public string PredictionProgressLabel=>pendingPrediction==null?"":
        text.Format("workbench.prediction.progress",
            pendingPrediction.ProcessedSamples.ToString(CultureInfo.InvariantCulture),
            pendingPrediction.RequestedSamples.ToString(CultureInfo.InvariantCulture));

    public void CancelPrediction()
    {
        if(pendingPrediction!=null)
        {
            pendingPrediction.Cancel();
            var result=pendingPrediction.Result;
            pendingPrediction=null;
            predictionCancellation?.Dispose();
            predictionCancellation=null;
            pendingPredictionKey=null;
            if(result!=null)prediction=result;
            statusMessage=text.Text("workbench.prediction.cancelled");
            NotifyAll();
            return;
        }
        predictionVersion++;
        ClearPredictionResult();
        statusMessage=text.Text("workbench.prediction.cancelled");
        NotifyAll();
    }

    /// <summary>推进分批蒙特卡洛计算；仅在游戏更新中调用，不每帧重算或并行调用 Core。</summary>
    public bool AdvancePredictionWork(int maxSamples=512)
    {
        if(pendingPrediction==null)return true;
        var job=pendingPrediction;
        try
        {
            job.Advance(maxSamples,predictionCancellation?.Token??CancellationToken.None);
        }
        catch(Exception)
        {
        }
        if(!job.IsCompleted)
        {
            OnPropertyChanged(nameof(PredictionProgressLabel));
            OnPropertyChanged(nameof(IsPredictionRunning));
            return false;
        }
        var result=job.Result;
        string? key=pendingPredictionKey;
        pendingPrediction=null;
        pendingPredictionKey=null;
        predictionCancellation?.Dispose();
        predictionCancellation=null;
        if(result!=null)
        {
            prediction=result;
            if(result.IsComplete&&key!=null)cache.Set(key,result);
        }
        statusMessage=string.Equals(result?.ReasonCode,"cancelled",StringComparison.Ordinal)
            ?text.Text("workbench.prediction.cancelled"):text.Text("workbench.prediction.done");
        NotifyAll();
        return true;
    }

    private void CancelPendingPrediction()
    {
        if(pendingPrediction==null)return;
        try{predictionCancellation?.Cancel();}catch{}
        pendingPrediction=null;
        pendingPredictionKey=null;
        predictionCancellation?.Dispose();
        predictionCancellation=null;
    }

    private void RunPredictionInternal(bool highPrecision)
    {
        lastActionFailed=false;
        if(page!=BreedingWorkbenchPage.Prediction||!hasActivePage)
        {
            SetError("workbench.error.operation-page");
            return;
        }
        if(!IsPageUnlocked(BreedingWorkbenchPage.Prediction))
        {
            SetTechnologyLockedError(BreedingWorkbenchPage.Prediction);
            return;
        }
        if(predictionEngine==null||query==null||catalog==null)
        {
            SetError("workbench.prediction.unavailable");
            return;
        }
        var source=Source();
        var pair=BuildPredictionPair(out var mode,out var error);
        if(pair==null)
        {
            SetError("workbench.error."+(error??"select-parents"));
            return;
        }
        var second=pair.Value.Second;
        var ruleId=BreedingRuleSelector.Select(query,catalog,pair.Value.First,second,out _,out _);
        if(ruleId==null)
        {
            prediction=new BreedingPredictionResult
            {
                Mode=BreedingPredictionMode.Restricted,
                StrategyLabel=text.Text("breeding.prediction.strategy.restricted"),
                ReasonCode="incompatible_parents",
                ReasonText=text.Text("breeding.prediction.reason.incompatible"),
                CompatibilityStatus=text.Text("breeding.compatible.incompatible"),
                Compatible=false
            };
            NotifyAll();
            return;
        }
        int samples=highPrecision?config.PredictionHighPrecisionSamples:config.PredictionDefaultSamples;
        var input=new BreedingPredictionInput(ruleId,pair.Value.First,second,
            SelectedParent1()?.Item.MaterialId,SelectedParent2()?.Item.MaterialId??SelectedParent1()?.Item.MaterialId,
            source.CodexState,source.Difficulty,targetTraits.Where(option=>option.Selected).Select(option=>option.EffectId).ToArray(),
            samples,source.SaveGeneration,source.CodexRevision,catalog.EffectiveRuleFingerprint);
        string key=BreedingPredictionEngine.CacheKey(input,catalog,config,
            lastEvaluationRuleFingerprint??SafeEvaluationRuleFingerprint());
        if(cache.TryGet(key,out var cached)&&cached!=null)
        {
            prediction=cached;
            statusMessage=text.Text("workbench.prediction.cached");
            NotifyAll();
            return;
        }
        CancelPendingPrediction();
        long version=++predictionVersion;
        BreedingPredictionEngine.BreedingMonteCarloJob? job;
        BreedingPredictionResult? immediate;
        try
        {
            job=predictionEngine.CreateJob(input,out immediate);
        }
        catch(Exception)
        {
            job=null;
            immediate=new BreedingPredictionResult
            {
                Mode=BreedingPredictionMode.Restricted,
                StrategyLabel=text.Text("breeding.prediction.strategy.restricted"),
                ReasonCode="prediction_failed",
                ReasonText=text.Text("breeding.prediction.reason.prediction_failed"),
                Compatible=false
            };
        }
        if(version!=predictionVersion)return;
        if(immediate!=null){prediction=immediate;cache.Set(key,immediate);statusMessage=text.Text("workbench.prediction.done");NotifyAll();return;}
        if(job==null)return;
        if(!deferMonteCarlo)
        {
            try{job.Advance(int.MaxValue,input.CancellationToken);}
            catch(Exception){}
            var done=job.Result;
            if(done!=null){prediction=done;if(done.IsComplete)cache.Set(key,done);}
            statusMessage=text.Text("workbench.prediction.done");
            NotifyAll();
            return;
        }
        pendingPrediction=job;
        pendingPredictionKey=key;
        predictionCancellation=new CancellationTokenSource();
        prediction=null;
        statusMessage=text.Text("workbench.prediction.running");
        NotifyAll();
    }

    private void ClearPredictionResult()
    {
        CancelPendingPrediction();
        if(prediction==null)
        {
            predictionVersion++;
            return;
        }
        prediction=null;
        predictionVersion++;
    }
}

internal static class BreedingRuleSelector
{
    internal static string? Select(IGeneticsQuery query,GeneticsCatalog catalog,ReproductionParent first,
        ReproductionParent? second,out ReproductionCompatibility? compatibility,out string? error)
    {
        compatibility=null;
        error=null;
        if(query==null||catalog==null){error="unavailable";return null;}
        string species=first.Record.Material.Identity.SpeciesId;
        bool self=second!=null&&second.IndividualId==first.IndividualId;
        var mode=self?ReproductionMode.SelfFertilization:ReproductionMode.CrossFertilization;
        var rules=catalog.ReproductionRules.Where(rule=>rule.SpeciesId==species&&rule.Mode==mode)
            .OrderBy(rule=>rule.Id,StringComparer.Ordinal).ToArray();
        if(rules.Length==0){error="rule_missing";return null;}
        foreach(var rule in rules)
        {
            var current=query.CheckReproduction(rule.Id,first,second);
            compatibility=current;
            if(current.Compatible)return rule.Id;
        }
        if(compatibility?.BlockingStatus==ReproductionStatus.ParentInfertile)error="parent_infertile";
        else if(compatibility?.Errors.Contains(ReproductionError.ParentNotViable)==true)error="parent_not_viable";
        else if(compatibility?.Errors.Contains(ReproductionError.WrongIndividualRelation)==true)error="insufficient_individuals";
        else error="incompatible";
        return null;
    }
}
