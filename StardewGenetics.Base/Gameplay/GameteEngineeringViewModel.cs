using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>完整配子工作台操作按钮；未解锁操作保持可见并显示技能条件。</summary>
internal sealed class GameteOperationOption
{
    internal HostEngineeringOperation Operation {get;}
    internal string Name {get;}
    public string DisplayName => (Selected?"▶ ":"  ")+Name;
    public string Hint {get;}
    public bool Selected {get;}
    public bool Locked {get;}
    public bool Unlocked => !Locked;
    public float Opacity => Locked ? TechnologyUnlockResolver.LockedOptionOpacity : Selected ? 1f : 0.86f;

    internal GameteOperationOption(HostEngineeringOperation operation,string name,string hint,
        bool selected,bool locked)
    {
        Operation=operation;Name=name;Hint=hint;Selected=selected;Locked=locked;
    }
}

/// <summary>完整配子工作台的背包材料行；不同槽位、材料身份或结构永不合并。</summary>
internal sealed class GameteMaterialRow
{
    internal EngineeringMaterialEntry Entry {get;}
    public string DisplayPrefix => Selected?"▶ ":IsPartner?"◆ ":"  ";
    public string DisplayLine {get;}
    public string SummaryLine {get;}
    public string SelectLabel {get;}
    public string PartnerButtonLabel {get;}
    public bool ShowPartnerButton {get;}
    public string RoleLabel {get;}
    public bool HasRoleLabel => !string.IsNullOrWhiteSpace(RoleLabel);
    public bool Selected {get;}
    public bool IsPartner {get;}
    public float Opacity => Selected||IsPartner?1f:0.9f;

    internal GameteMaterialRow(EngineeringMaterialEntry entry,string displayLine,string summaryLine,
        string selectLabel,string partnerLabel,bool showPartner,bool selected,bool partner,string roleLabel)
    {
        Entry=entry;DisplayLine=displayLine;SummaryLine=summaryLine;SelectLabel=selectLabel;
        PartnerButtonLabel=partnerLabel;ShowPartnerButton=showPartner;Selected=selected;IsPartner=partner;
        RoleLabel=roleLabel;
    }
}

/// <summary>染色体/位点副本选择行；仅携带已按科研可见性筛选的显示文字和临时选择值。</summary>
internal sealed class GameteChoiceRow
{
    internal string LocusId {get;}
    internal int ChromosomeNumber {get;}
    internal int CopyPosition {get;}
    public string DisplayPrefix => Selected?"▶ ":"  ";
    public string DisplayLine {get;}
    public string SelectLabel {get;}
    public bool Selected {get;}
    public float Opacity => Selected?1f:0.9f;

    internal GameteChoiceRow(string locusId,int chromosomeNumber,int copyPosition,string displayLine,
        string selectLabel,bool selected)
    {
        LocusId=locusId;ChromosomeNumber=chromosomeNumber;CopyPosition=copyPosition;
        DisplayLine=displayLine;SelectLabel=selectLabel;Selected=selected;
    }
}

/// <summary>
/// 完整配子工程工作台视图模型：只经正式 Host 预览/执行接口规划，不直接修改游戏实体；
/// 通过背包权威材料条目、科研难度可见性以及真实染色体/副本位置组织 Lv5/Lv8 操作。
/// </summary>
internal sealed class GameteEngineeringViewModel : ObservableObject
{
    private readonly Func<EngineeringViewSource> sourceReader;
    private readonly IGeneticsQuery? query;
    private readonly GeneticsCatalog? catalog;
    private readonly Func<BreedingContentPack?> configProvider;
    private readonly GeneticsBrowserText text;
    private readonly IEngineeringOperations operations;
    private EngineeringViewSource source=EngineeringViewSource.Unavailable();
    private readonly List<EngineeringMaterialEntry> entries=new();
    private readonly List<GameteOperationOption> operationList=new();
    private readonly List<GameteMaterialRow> materialRows=new();
    private readonly List<GameteChoiceRow> chromosomeRows=new();
    private readonly List<GameteChoiceRow> donorChromosomeRows=new();
    private readonly List<GameteChoiceRow> targetLocusRows=new();
    private readonly List<GameteChoiceRow> donorLocusRows=new();
    private HostEngineeringOperation activeOperation=HostEngineeringOperation.GameteExtraction;
    private bool hasActiveOperation;
    private string? selectedSourceKey;
    private string? selectedSecondKey;
    private string? selectedLocusId;
    private int selectedChromosome=-1;
    private int selectedCopyPosition=-1;
    private int selectedDonorCopyPosition=-1;
    private HostEngineeringRequest? previewRequest;
    private HostEngineeringPreviewResult? previewResult;
    private string? previewSemanticKey;
    private string lastSourceSignature=string.Empty;
    private string statusText=string.Empty;
    private string resultText=string.Empty;
    private bool executing;
    private bool closed;

    internal GameteEngineeringViewModel(Func<EngineeringViewSource> sourceReader,IGeneticsQuery? query,
        GeneticsCatalog? catalog,BreedingContentPack config,GeneticsBrowserText text,
        IEngineeringOperations operations,Func<BreedingContentPack?>? liveConfigProvider=null)
    {
        this.sourceReader=sourceReader??throw new ArgumentNullException(nameof(sourceReader));
        this.query=query;
        this.catalog=catalog;
        var initialConfig=config??BaseBreedingConfig.Default();
        configProvider=liveConfigProvider??(()=>initialConfig);
        this.text=text??throw new ArgumentNullException(nameof(text));
        this.operations=operations??throw new ArgumentNullException(nameof(operations));
        Refresh();
    }

    internal static IReadOnlyList<HostEngineeringOperation> GameteOperations {get;}=new[]
    {
        HostEngineeringOperation.GameteExtraction,
        HostEngineeringOperation.ChromosomeExtraction,
        HostEngineeringOperation.ChromosomeDeletion,
        HostEngineeringOperation.ChromosomeInsertion,
        HostEngineeringOperation.GameteUnrestriction,
        HostEngineeringOperation.GameteFusion,
        HostEngineeringOperation.LocusExtraction,
        HostEngineeringOperation.LocusDeletion,
        HostEngineeringOperation.LocusInsertion,
        HostEngineeringOperation.AlleleReplacement
    };

    private BreedingContentPack CurrentConfig=>configProvider()??BaseBreedingConfig.Default();
    private ResearchDifficulty Difficulty=>source.Difficulty;
    private GeneticInfoAccess Access=>GeneticsVisibility.AccessFor(Difficulty);
    private bool ShowStructure=>Access.HasFlag(GeneticInfoAccess.ChromosomeStructure);
    private bool ShowActualAlleles=>Access.HasFlag(GeneticInfoAccess.ActualAlleles);
    private bool ShowPloidy=>Access.HasFlag(GeneticInfoAccess.MaterialPloidy);

    // ---------------------------------------------------------------- header / operations
    public string Title => text.Text("gamete.title");
    public string Subtitle => text.Text("gamete.subtitle");
    public IReadOnlyList<GameteOperationOption> Operations => operationList;
    public string OperationHeader => text.Text("gamete.operation.header");
    public string ActiveOperationName => OperationName(activeOperation);
    public string ActiveOperationHint => OperationHint(activeOperation);
    public int? EffectiveSkillLevel => source.SkillAvailable?source.SkillLevel:null;
    public bool IsActiveOperationLocked => !IsUnlocked(activeOperation);
    public string ActiveOperationLockLabel => IsActiveOperationLocked
        ? text.Format("gamete.locked.notice",RequiredLevel(activeOperation).ToString(CultureInfo.InvariantCulture))
        : string.Empty;
    public bool ShowLockedNotice => IsActiveOperationLocked;
    public string LockedNoticeText => ActiveOperationLockLabel;
    public bool ShowReadOnlyNotice => IsReadOnly;
    public string ReadOnlyReason => ReadOnlyReasonText();
    public bool IsReadOnly => !CanWrite;
    public bool CanWrite => !closed&&source.Access==EngineeringWorkbenchAccess.Available&&source.CanWrite;
    public bool CanPreview => !closed&&!executing&&IsHostReadable&&!IsActiveOperationLocked;
    public bool CanExecute => CanWrite&&CanPreview&&PreviewStillValid();
    public float PreviewOpacity => CanPreview?1f:0.55f;
    public float ExecuteOpacity => CanExecute?1f:0.55f;
    public bool IsExecuting => executing;
    public bool ShowExecutionNotice => executing;
    public string ExecutionNotice => executing?text.Text("gamete.status.executing"):string.Empty;
    private bool IsHostReadable=>source.Access is EngineeringWorkbenchAccess.Available or EngineeringWorkbenchAccess.ReadOnly&&
        source.EngineeringSupported;

    private static TechnologyKey KeyFor(HostEngineeringOperation operation)=>
        HostEngineeringOperationTaxonomy.IsAdvancedGamete(operation)
            ?TechnologyKey.GeneEngineeringAdvanced:TechnologyKey.GeneEngineeringBasic;
    private int RequiredLevel(HostEngineeringOperation operation)=>
        TechnologyUnlockResolver.ConfiguredLevel(CurrentConfig.Progression,KeyFor(operation));
    private bool IsUnlocked(HostEngineeringOperation operation)=>
        TechnologyUnlockResolver.IsUnlocked(CurrentConfig.Progression,EffectiveSkillLevel,KeyFor(operation));
    private string OperationName(HostEngineeringOperation operation)=>operation switch
    {
        HostEngineeringOperation.GameteExtraction=>text.Text("gamete.op.extraction"),
        HostEngineeringOperation.ChromosomeExtraction=>text.Text("gamete.op.chromosome-extract"),
        HostEngineeringOperation.ChromosomeDeletion=>text.Text("gamete.op.chromosome-delete"),
        HostEngineeringOperation.ChromosomeInsertion=>text.Text("gamete.op.chromosome-insert"),
        HostEngineeringOperation.GameteUnrestriction=>text.Text("gamete.op.unrestrict"),
        HostEngineeringOperation.GameteFusion=>text.Text("gamete.op.fusion"),
        HostEngineeringOperation.LocusExtraction=>text.Text("gamete.op.locus-extract"),
        HostEngineeringOperation.LocusDeletion=>text.Text("gamete.op.locus-delete"),
        HostEngineeringOperation.LocusInsertion=>text.Text("gamete.op.locus-insert"),
        HostEngineeringOperation.AlleleReplacement=>text.Text("gamete.op.replace"),
        _=>operation.ToString()
    };
    private string OperationHint(HostEngineeringOperation operation)=>operation switch
    {
        HostEngineeringOperation.GameteExtraction=>text.Text("gamete.hint.extraction"),
        HostEngineeringOperation.ChromosomeExtraction=>text.Text("gamete.hint.chromosome-extract"),
        HostEngineeringOperation.ChromosomeDeletion=>text.Text("gamete.hint.chromosome-delete"),
        HostEngineeringOperation.ChromosomeInsertion=>text.Text("gamete.hint.chromosome-insert"),
        HostEngineeringOperation.GameteUnrestriction=>text.Text("gamete.hint.unrestrict"),
        HostEngineeringOperation.GameteFusion=>text.Text("gamete.hint.fusion"),
        HostEngineeringOperation.LocusExtraction=>text.Text("gamete.hint.locus-extract"),
        HostEngineeringOperation.LocusDeletion=>text.Text("gamete.hint.locus-delete"),
        HostEngineeringOperation.LocusInsertion=>text.Text("gamete.hint.locus-insert"),
        HostEngineeringOperation.AlleleReplacement=>text.Text("gamete.hint.replace"),
        _=>string.Empty
    };

    // ---------------------------------------------------------------- material selection
    public IReadOnlyList<GameteMaterialRow> Materials => materialRows;
    public bool IsMaterialListEmpty => materialRows.Count==0;
    public string MaterialListEmptyText => text.Text("gamete.material.empty");
    public string MaterialHeader => text.Format("gamete.material.header",materialRows.Count.ToString(CultureInfo.InvariantCulture));
    public string SourceRoleName => activeOperation==HostEngineeringOperation.GameteExtraction
        ?text.Text("gamete.role.extraction-source"):text.Text("gamete.role.target-gamete");
    public string SecondRoleName => activeOperation==HostEngineeringOperation.GameteFusion
        ?text.Text("gamete.role.fusion-partner"):text.Text("gamete.role.donor-gamete");
    public string SourceSelectionText => SelectedSource==null
        ?text.Text("gamete.selection.source-none")
        :text.Format(activeOperation==HostEngineeringOperation.GameteExtraction
            ?"gamete.selection.source-extraction":"gamete.selection.source-target",MaterialLine(SelectedSource));
    public string SecondSelectionText => !NeedsSecond?string.Empty:SelectedSecond==null
        ?text.Format("gamete.selection.second-none-role",SecondRoleName)
        :text.Format(activeOperation==HostEngineeringOperation.GameteFusion
            ?"gamete.selection.second-partner":"gamete.selection.second-donor",MaterialLine(SelectedSecond));
    public bool ShowSecondSelection => NeedsSecond;
    public bool ShowSecondMaterialNotice => NeedsSecond&&SelectedSecond==null&&SelectedSource!=null;
    public string SecondMaterialNotice => text.Text("gamete.selection.second-required");
    public bool NeedsSecond => activeOperation is HostEngineeringOperation.ChromosomeInsertion or
        HostEngineeringOperation.LocusInsertion or HostEngineeringOperation.AlleleReplacement or
        HostEngineeringOperation.GameteFusion;
    private EngineeringMaterialEntry? SelectedSource=>entries.FirstOrDefault(entry=>entry.Key==selectedSourceKey);
    private EngineeringMaterialEntry? SelectedSecond=>entries.FirstOrDefault(entry=>entry.Key==selectedSecondKey);
    private static string MaterialLine(EngineeringMaterialEntry entry)=>entry.DisplayName;
    public bool ShowDonorAuthorization => activeOperation is HostEngineeringOperation.ChromosomeInsertion or
        HostEngineeringOperation.LocusInsertion or HostEngineeringOperation.AlleleReplacement;
    public string DonorAuthorizationText => SelectedSecond==null
        ?text.Text("gamete.selection.donor-authorization-none")
        :IsDonorAuthorized(SelectedSecond.Tracked?.Record)
            ?text.Text("gamete.selection.donor-authorized")
            :text.Text("gamete.selection.donor-not-authorized");
    public bool HasSourceStructure => SelectedSource!=null&&ShowAnyGeneticDetails;
    public string SourceStructureHeader => text.Text("gamete.structure.target-header");
    public string SourceStructureText => DescribeRecord(SelectedSource?.Tracked?.Record);
    public bool HasSecondStructure => SelectedSecond!=null&&NeedsSecond&&ShowAnyGeneticDetails;
    public string SecondStructureHeader => text.Text(activeOperation==HostEngineeringOperation.GameteFusion
        ?"gamete.structure.partner-header":"gamete.structure.donor-header");
    public string SecondStructureText => DescribeRecord(SelectedSecond?.Tracked?.Record);
    private bool ShowAnyGeneticDetails=>ShowStructure||ShowActualAlleles||ShowPloidy;
    private static bool IsDonorAuthorized(GeneticRecord? record)=>record!=null&&
        record.Annotations.Permissions.Contains(GametePermissions.IgnoreSpeciesRestriction,StringComparer.Ordinal);

    // ---------------------------------------------------------------- parameters / choices
    public bool HasParameterPicker => IsChromosomeOperation(activeOperation)||IsLocusOperation(activeOperation);
    public bool ShowParameterPickerHeader => HasParameterPicker&&activeOperation!=HostEngineeringOperation.ChromosomeInsertion;
    public string ParameterPickerHeader => IsChromosomeOperation(activeOperation)
        ?text.Text(activeOperation==HostEngineeringOperation.ChromosomeInsertion
            ?"gamete.picker.donor-chromosome":"gamete.picker.target-chromosome")
        :text.Text("gamete.picker.locus");
    public bool ShowChromosomeChoices => chromosomeRows.Count>0;
    public IReadOnlyList<GameteChoiceRow> ChromosomeChoices => chromosomeRows;
    public bool ShowDonorChromosomeChoices => donorChromosomeRows.Count>0;
    public IReadOnlyList<GameteChoiceRow> DonorChromosomeChoices => donorChromosomeRows;
    public string DonorChromosomeHeader => text.Text("gamete.picker.donor-chromosome");
    public bool ShowTargetLocusChoices => targetLocusRows.Count>0;
    public IReadOnlyList<GameteChoiceRow> TargetLocusChoices => targetLocusRows;
    public bool ShowDonorLocusChoices => donorLocusRows.Count>0;
    public IReadOnlyList<GameteChoiceRow> DonorLocusChoices => donorLocusRows;
    public string TargetLocusHeader => text.Text("gamete.picker.target-locus");
    public string DonorLocusHeader => text.Text("gamete.picker.donor-locus");
    public string ChoiceEmptyText => text.Text("gamete.picker.no-choice");
    public bool ShowChoiceEmpty => HasParameterPicker&&chromosomeRows.Count==0&&donorChromosomeRows.Count==0&&targetLocusRows.Count==0&&
        donorLocusRows.Count==0;
    public string SelectionSummaryText
    {
        get
        {
            var lines=new List<string>();
            if(SelectedSource!=null&&activeOperation==HostEngineeringOperation.GameteExtraction)
                lines.Add(text.Format("gamete.selection.role",
                    ExtractRole??text.Text("gamete.selection.role-unknown")));
            if(selectedChromosome>=0)
                lines.Add(ShowStructure
                    ?text.Format(activeOperation==HostEngineeringOperation.ChromosomeInsertion
                        ?"gamete.selection.donor-chromosome":"gamete.selection.chromosome",
                        selectedChromosome.ToString(CultureInfo.InvariantCulture))
                    :text.Text("gamete.selection.chromosome-hidden"));
            if(selectedCopyPosition>=0)
                lines.Add(ShowStructure?text.Format("gamete.selection.copy",
                    selectedCopyPosition.ToString(CultureInfo.InvariantCulture)):
                    text.Text("gamete.selection.copy-hidden"));
            if(selectedDonorCopyPosition>=0)
                lines.Add(ShowStructure?text.Format("gamete.selection.donor-copy",
                    selectedDonorCopyPosition.ToString(CultureInfo.InvariantCulture)):
                    text.Text("gamete.selection.copy-hidden"));
            if(!string.IsNullOrWhiteSpace(selectedLocusId))
                lines.Add(text.Format("gamete.selection.locus",text.LocusName(selectedLocusId!)));
            if(NeedsSecond)
                lines.Add(SecondSelectionText);
            if(ShowDonorAuthorization)
                lines.Add(DonorAuthorizationText);
            if(ShowStructure)
                lines.Add(text.Text("gamete.structure.visible"));
            else if(ShowPloidy)
                lines.Add(text.Text("gamete.structure.blind"));
            return string.Join("\n",lines);
        }
    }
    private string? ExtractRole
    {
        get
        {
            var source=SelectedSource;
            if(source==null)return null;
            if(!string.IsNullOrWhiteSpace(source.Role)&&source.Role is not ("gamete" or "item"))return source.Role;
            return source.ExtractionEligibility?.OperationRole;
        }
    }
    private static bool IsChromosomeOperation(HostEngineeringOperation operation)=>
        operation is HostEngineeringOperation.ChromosomeExtraction or HostEngineeringOperation.ChromosomeDeletion
            or HostEngineeringOperation.ChromosomeInsertion;
    private static bool IsLocusOperation(HostEngineeringOperation operation)=>
        operation is HostEngineeringOperation.LocusExtraction or HostEngineeringOperation.LocusDeletion
            or HostEngineeringOperation.LocusInsertion or HostEngineeringOperation.AlleleReplacement;

    // ---------------------------------------------------------------- preview / status
    public string PreviewText => BuildPreviewText();
    public string StatusText => statusText;
    public string ResultText => resultText;
    public bool HasStatus => !string.IsNullOrWhiteSpace(statusText);
    public bool HasResult => !string.IsNullOrWhiteSpace(resultText);
    public bool HasPreview => previewResult!=null;
    public bool ShowPreview => previewResult!=null;
    public bool ShowStaleNotice => previewResult==null&&!string.IsNullOrWhiteSpace(statusText)&&
        statusText==text.Text("gamete.error.preview-required");
    public string PreviewLabel => text.Text("gamete.preview.button");
    public string ExecuteLabel => text.Text("gamete.execute.button");
    public string StatusHeader => text.Text("gamete.status.header");
    public string PreviewHeader => text.Text("gamete.preview.header");
    public string FooterHint => text.Text("gamete.footer.hint");

    // ---------------------------------------------------------------- lifecycle
    internal void OnClosed()
    {
        closed=true;
        previewRequest=null;
        previewResult=null;
        previewSemanticKey=null;
        entries.Clear();
        materialRows.Clear();
        chromosomeRows.Clear();
        donorChromosomeRows.Clear();
        targetLocusRows.Clear();
        donorLocusRows.Clear();
        operationList.Clear();
    }

    public void Refresh()
    {
        if(closed)return;
        EngineeringViewSource next;
        try{next=sourceReader()??EngineeringViewSource.Unavailable();}
        catch(Exception){next=EngineeringViewSource.Unavailable("host.engineering.internal");}
        string signature=SourceSignature(next);
        bool changed=!string.Equals(signature,lastSourceSignature,StringComparison.Ordinal);
        source=next;
        lastSourceSignature=signature;
        var available=source.Entries?.Where(entry=>entry!=null&&entry.Source==EngineeringMaterialSource.Backpack&&
            entry.Tracked?.Record!=null&&
            entry.Tracked.State is "core.active" or "core.stored").ToList()??new();
        entries.Clear();
        entries.AddRange(available);
        if(changed&&previewResult!=null)
            ClearPreview();
        if(selectedSourceKey!=null&&SelectedSource==null){selectedSourceKey=null;ClearParameterSelections();}
        if(selectedSecondKey!=null&&SelectedSecond==null){selectedSecondKey=null;ClearParameterSelections();}
        if(!hasActiveOperation)SelectInitialOperation();
        if(!IsUnlocked(activeOperation)&&previewResult!=null)ClearPreview();
        Rebuild();
        NotifyAll();
    }

    public void SelectOperation(GameteOperationOption? option)
    {
        if(closed||option==null||option.Locked)return;
        activeOperation=option.Operation;
        hasActiveOperation=true;
        selectedSecondKey=null;
        ClearParameterSelections();
        ClearPreview();
        resultText=string.Empty;
        statusText=string.Empty;
        Rebuild();
        NotifyAll();
    }

    public void SelectMaterial(GameteMaterialRow? row)
    {
        if(closed||row==null)return;
        selectedSourceKey=row.Entry.Key;
        selectedSecondKey=null;
        ClearParameterSelections();
        ClearPreview();
        resultText=string.Empty;
        Rebuild();
        NotifyAll();
    }

    public void SelectPartnerMaterial(GameteMaterialRow? row)
    {
        if(closed||row==null||!NeedsSecond)return;
        selectedSecondKey=row.Entry.Key;
        ClearParameterSelections();
        ClearPreview();
        resultText=string.Empty;
        Rebuild();
        NotifyAll();
    }

    public void SelectChromosome(GameteChoiceRow? row)
    {
        if(closed||row==null||row.ChromosomeNumber<0)return;
        selectedChromosome=row.ChromosomeNumber;
        if(activeOperation==HostEngineeringOperation.ChromosomeInsertion)
        {
            selectedDonorCopyPosition=row.CopyPosition;
            selectedCopyPosition=-1;
        }
        else
        {
            selectedCopyPosition=row.CopyPosition;
            selectedDonorCopyPosition=-1;
        }
        ClearPreview();
        resultText=string.Empty;
        Rebuild();
        NotifyAll();
    }

    public void SelectTargetLocus(GameteChoiceRow? row)
    {
        if(closed||row==null||string.IsNullOrWhiteSpace(row.LocusId))return;
        selectedLocusId=row.LocusId;
        selectedCopyPosition=row.CopyPosition;
        selectedDonorCopyPosition=-1;
        ClearPreview();
        resultText=string.Empty;
        Rebuild();
        NotifyAll();
    }

    public void SelectDonorLocus(GameteChoiceRow? row)
    {
        if(closed||row==null||string.IsNullOrWhiteSpace(row.LocusId)||row.LocusId!=selectedLocusId)return;
        selectedDonorCopyPosition=row.CopyPosition;
        ClearPreview();
        resultText=string.Empty;
        Rebuild();
        NotifyAll();
    }

    public void Preview()
    {
        if(closed||executing)return;
        if(!CanPreview||IsActiveOperationLocked)
        {
            statusText=IsActiveOperationLocked?LockedNoticeText:text.Text("gamete.error.readonly");
            NotifyAll();
            return;
        }
        var request=BuildRequest("gamete-preview-"+Guid.NewGuid().ToString("N"));
        if(request==null)return;
        HostEngineeringPreviewResult result;
        try{result=operations.Preview(request)??new HostEngineeringPreviewResult(
            HostEngineeringPreviewStatus.Unavailable,"host.engineering.unavailable");}
        catch(Exception){result=new HostEngineeringPreviewResult(
            HostEngineeringPreviewStatus.Unavailable,"host.engineering.internal");}
        previewRequest=request;
        previewResult=result;
        previewSemanticKey=CurrentSemanticKey();
        statusText=result.Status==HostEngineeringPreviewStatus.Available
            ?text.Text("gamete.status.preview-ready"):DescribeError(result.ErrorCode);
        resultText=string.Empty;
        Rebuild();
        NotifyAll();
    }

    public void Execute()
    {
        if(closed||executing)return;
        if(!CanWrite)
        {
            statusText=ReadOnlyReasonText();
            NotifyAll();
            return;
        }
        if(!PreviewStillValid()||previewResult==null||previewResult.Status!=HostEngineeringPreviewStatus.Available)
        {
            ClearPreview();
            previewResult=null;
            statusText=text.Text("gamete.error.preview-required");
            Rebuild();
            NotifyAll();
            return;
        }
        var request=previewRequest==null?null:previewRequest with
        {
            ExpectedGoldCost=previewResult.GoldCost,ExpectedPlanToken=previewResult.PlanToken
        };
        if(request==null)return;
        executing=true;
        statusText=text.Text("gamete.status.executing");
        resultText=string.Empty;
        NotifyAll();
        HostEngineeringOperationResult? result=null;
        try{result=operations.Execute(request);}
        catch(Exception){result=new HostEngineeringOperationResult(HostOperationStatus.Unavailable,
            "host.engineering.internal");}
        executing=false;
        ClearPreview();
        bool success=result!=null&&result.Status is HostOperationStatus.Completed or HostOperationStatus.Reused;
        if(success)
        {
            selectedSourceKey=null;
            selectedSecondKey=null;
            ClearParameterSelections();
            resultText=BuildExecutionResultText(result!);
            statusText=text.Text(result!.Status==HostOperationStatus.Reused
                ?"gamete.status.success-reused":"gamete.status.success");
        }
        else
        {
            statusText=DescribeError(result?.ErrorCode);
        }
        ReloadSourceWithoutStatus();
        Rebuild();
        NotifyAll();
    }

    private void ReloadSourceWithoutStatus()
    {
        try{source=sourceReader()??EngineeringViewSource.Unavailable();}
        catch(Exception){source=EngineeringViewSource.Unavailable("host.engineering.internal");}
        lastSourceSignature=SourceSignature(source);
        entries.Clear();
        entries.AddRange(source.Entries?.Where(entry=>entry!=null&&entry.Source==EngineeringMaterialSource.Backpack&&
            entry.Tracked?.Record!=null&&
            entry.Tracked.State is "core.active" or "core.stored")??Array.Empty<EngineeringMaterialEntry>());
        if(selectedSourceKey!=null&&SelectedSource==null)selectedSourceKey=null;
        if(selectedSecondKey!=null&&SelectedSecond==null)selectedSecondKey=null;
        if(!hasActiveOperation)SelectInitialOperation();
    }

    private void SelectInitialOperation()
    {
        activeOperation=GameteOperations.FirstOrDefault(IsUnlocked,HostEngineeringOperation.GameteExtraction);
        hasActiveOperation=true;
    }

    private void ClearPreview()
    {
        previewRequest=null;
        previewResult=null;
        previewSemanticKey=null;
    }

    private void ClearParameterSelections()
    {
        selectedLocusId=null;
        selectedChromosome=-1;
        selectedCopyPosition=-1;
        selectedDonorCopyPosition=-1;
    }

    private HostEngineeringRequest? BuildRequest(string requestId,int? expectedGold=null,string? planToken=null)
    {
        var selected=SelectedSource;
        if(selected==null)
        {
            statusText=text.Text("gamete.error.source-required");
            return null;
        }
        if(IsActiveOperationLocked)
        {
            statusText=LockedNoticeText;
            return null;
        }
        var second=SelectedSecond;
        if(NeedsSecond&&second==null)
        {
            statusText=text.Text("gamete.error.second-required");
            return null;
        }
        bool chromosomeOp=IsChromosomeOperation(activeOperation);
        bool locusOp=IsLocusOperation(activeOperation);
        if(activeOperation==HostEngineeringOperation.GameteExtraction&&string.IsNullOrWhiteSpace(ExtractRole))
        {
            statusText=text.Text("gamete.error.role-required");
            return null;
        }
        if(chromosomeOp&&selectedChromosome<0||
            chromosomeOp&&activeOperation==HostEngineeringOperation.ChromosomeInsertion&&selectedDonorCopyPosition<0||
            chromosomeOp&&activeOperation!=HostEngineeringOperation.ChromosomeInsertion&&selectedCopyPosition<0)
        {
            statusText=text.Text("gamete.error.chromosome-required");
            return null;
        }
        if(locusOp&&(string.IsNullOrWhiteSpace(selectedLocusId)||selectedCopyPosition<0))
        {
            statusText=text.Text("gamete.error.locus-required");
            return null;
        }
        if(activeOperation is HostEngineeringOperation.LocusInsertion or HostEngineeringOperation.AlleleReplacement&&
            selectedDonorCopyPosition<0)
        {
            statusText=text.Text("gamete.error.donor-copy-required");
            return null;
        }
        var donor=activeOperation is HostEngineeringOperation.ChromosomeInsertion or
            HostEngineeringOperation.LocusInsertion or HostEngineeringOperation.AlleleReplacement
            ?second?.Slot:null;
        var partner=activeOperation==HostEngineeringOperation.GameteFusion?second?.Slot:null;
        int copyPosition=chromosomeOp
            ?(activeOperation==HostEngineeringOperation.ChromosomeInsertion?-1:selectedCopyPosition)
            :locusOp?selectedCopyPosition:-1;
        return new HostEngineeringRequest(requestId,activeOperation,source.CoreRevision,selected.Slot,
            activeOperation==HostEngineeringOperation.GameteExtraction?ExtractRole??string.Empty:string.Empty,
            locusOp?selectedLocusId:null,copyPosition,null,null,null,null,
            EngineeringContent.HostVisibilityFor(source.Difficulty),expectedGold,planToken)
        {
            Donor=donor,Partner=partner,
            ChromosomeNumber=chromosomeOp?selectedChromosome:-1,
            DonorCopyPosition=activeOperation is HostEngineeringOperation.ChromosomeInsertion or
                HostEngineeringOperation.LocusInsertion or HostEngineeringOperation.AlleleReplacement
                ?selectedDonorCopyPosition:-1
        };
    }

    private bool PreviewStillValid()=>previewResult?.Status==HostEngineeringPreviewStatus.Available&&
        previewRequest!=null&&previewSemanticKey==CurrentSemanticKey()&&
        previewRequest.ExpectedCoreRevision==source.CoreRevision;

    private string CurrentSemanticKey()
    {
        var selected=SelectedSource;
        var second=SelectedSecond;
        return string.Join("|",new[]{
            ((int)activeOperation).ToString(CultureInfo.InvariantCulture),source.CoreRevision.ToString(CultureInfo.InvariantCulture),
            source.PlayerMoney.ToString(CultureInfo.InvariantCulture),lastSourceSignature,
            selected?.Key??string.Empty,second?.Key??string.Empty,selectedLocusId??string.Empty,
            selectedChromosome.ToString(CultureInfo.InvariantCulture),selectedCopyPosition.ToString(CultureInfo.InvariantCulture),
            selectedDonorCopyPosition.ToString(CultureInfo.InvariantCulture),
            ((int)EngineeringContent.HostVisibilityFor(source.Difficulty)).ToString(CultureInfo.InvariantCulture)
        });
    }

    private static string SourceSignature(EngineeringViewSource value)
    {
        var parts=value.Entries?.OrderBy(entry=>entry.Key,StringComparer.Ordinal).Select(entry=>
            string.Join(",",entry.Key,entry.MaterialId??string.Empty,entry.ItemId,entry.Quantity.ToString(CultureInfo.InvariantCulture),
                entry.Tracked?.State??string.Empty))??Array.Empty<string>();
        return string.Join("|",new[]{
            ((int)value.Access).ToString(CultureInfo.InvariantCulture),value.EngineeringSupported.ToString(),
            value.CanWrite.ToString(),value.CoreRevision.ToString(CultureInfo.InvariantCulture),
            value.PlayerMoney.ToString(CultureInfo.InvariantCulture),value.SaveGeneration.ToString(CultureInfo.InvariantCulture),
            ((int)value.Difficulty).ToString(CultureInfo.InvariantCulture),
            value.SkillAvailable?value.SkillLevel?.ToString(CultureInfo.InvariantCulture)??"null":"unknown",
            value.GeneEngineerActive.ToString()
        }.Concat(parts));
    }

    // ---------------------------------------------------------------- build view rows
    private void Rebuild()
    {
        var currentEntries=entries.ToArray();
        operationList.Clear();
        foreach(var operation in GameteOperations)
            operationList.Add(new GameteOperationOption(operation,OperationName(operation),OperationHint(operation),
                operation==activeOperation,!IsUnlocked(operation)));
        bool partnerLabelIsFusion=activeOperation==HostEngineeringOperation.GameteFusion;
        string partnerLabel=partnerLabelIsFusion?text.Text("gamete.action.select-partner")
            :text.Text("gamete.action.select-donor");
        string sourceLabel=text.Text(activeOperation==HostEngineeringOperation.GameteExtraction
            ?"gamete.action.select-source-extraction":"gamete.action.select-source-target");
        materialRows.Clear();
        foreach(var entry in currentEntries.OrderBy(item=>SlotIndex(item.Slot)).ThenBy(item=>item.DisplayName,StringComparer.Ordinal))
        {
            string species=text.DisplaySpeciesName(entry.SpeciesId??entry.Tracked!.Record.Material.Identity.SpeciesId);
            string kind=entry.Tracked!.Record.Material.Kind==GeneticMaterialKind.Gamete
                ?text.Text("gamete.material.kind-gamete"):text.Text("gamete.material.kind-individual");
            string ploidy=ShowPloidy
                ?text.Format("gamete.material.ploidy",entry.Tracked.Record.Material.Ploidy.ToString(CultureInfo.InvariantCulture))
                :text.Text("codex.state.restricted");
            string summary=text.Format("gamete.material.summary",species,kind,entry.Quantity.ToString(CultureInfo.InvariantCulture),ploidy);
            bool isSource=entry.Key==selectedSourceKey;
            bool isSecond=NeedsSecond&&entry.Key==selectedSecondKey;
            string roleLabel=isSource&&isSecond?string.Concat(SourceRoleName," / ",SecondRoleName):
                isSource?SourceRoleName:isSecond?SecondRoleName:string.Empty;
            materialRows.Add(new GameteMaterialRow(entry,entry.DisplayName,summary,
                sourceLabel,partnerLabel,NeedsSecond,isSource,isSecond,roleLabel));
        }
        chromosomeRows.Clear();
        donorChromosomeRows.Clear();
        targetLocusRows.Clear();
        donorLocusRows.Clear();
        if(activeOperation==HostEngineeringOperation.ChromosomeInsertion)
        {
            if(SelectedSecond!=null)BuildChromosomeRows(SelectedSecond.Tracked!.Record,true);
        }
        else if(SelectedSource!=null&&IsChromosomeOperation(activeOperation))
            BuildChromosomeRows(SelectedSource.Tracked!.Record,false);
        if(SelectedSource!=null&&IsLocusOperation(activeOperation))
            BuildTargetLocusRows(SelectedSource.Tracked!.Record);
        if(SelectedSecond!=null&&selectedLocusId!=null&&activeOperation is HostEngineeringOperation.LocusInsertion or
            HostEngineeringOperation.AlleleReplacement)
            BuildDonorLocusRows(SelectedSecond.Tracked!.Record,selectedLocusId);
    }

    private static int SlotIndex(HostEngineeringSlotRef slot)=>int.TryParse(slot.Slot,NumberStyles.None,
        CultureInfo.InvariantCulture,out int index)?index:int.MaxValue;
    private GenomeSchema? SchemaOf(GeneticRecord record)=>
        catalog?.Schemas.FirstOrDefault(schema=>schema.Identity==record.Material.Identity.Schema);

    private void BuildChromosomeRows(GeneticRecord record,bool donor)
    {
        var target=donor?donorChromosomeRows:chromosomeRows;
        if(ShowStructure)
        {
            if(catalog==null)return;
            var view=EngineeringStructureBuilder.Build(new EngineeringStructureContext(record,
                text.DisplaySpeciesName(record.Material.Identity.SpeciesId),null,null,1,catalog,query,
                source.Difficulty,text,EngineeringStructureViewMode.Chromosomes));
            foreach(var row in view.Chromosomes.Where(item=>item.HomologCount>0))
            {
                int index=row.HomologIndex;
                bool selected=donor
                    ?selectedChromosome==row.ChromosomeNumber&&selectedDonorCopyPosition==index
                    :selectedChromosome==row.ChromosomeNumber&&selectedCopyPosition==index;
                target.Add(new GameteChoiceRow(string.Empty,row.ChromosomeNumber,index,row.DisplayLine,
                    text.Text("gamete.action.select-choice"),selected));
            }
            return;
        }
        var schema=SchemaOf(record);
        if(schema==null)return;
        int ordinal=1;
        foreach(var chromosome in schema.Chromosomes.OrderBy(item=>item.Number))
        {
            // 每染色体真实副本数；不能以整体倍性代替（非平衡配子可能为 0/1/2 等不同值）。
            int copies=ShowPloidy?(record.Material.Chromosomes.TryGetValue(chromosome.Number,out int explicitCopies)
                ?explicitCopies:record.Material.Ploidy):0;
            if(copies<=0)continue;
            for(int index=0;index<copies;index++)
            {
                string display=text.Format("gamete.choice.blind-option",ordinal.ToString(CultureInfo.InvariantCulture));
                ordinal++;
                bool selected=donor
                    ?selectedChromosome==chromosome.Number&&selectedDonorCopyPosition==index
                    :selectedChromosome==chromosome.Number&&selectedCopyPosition==index;
                target.Add(new GameteChoiceRow(string.Empty,chromosome.Number,index,display,
                    text.Text("gamete.action.select-choice"),selected));
            }
        }
    }

    private IEnumerable<LocusSpec> OrderedLoci(GenomeSchema schema)=>ShowStructure
        ?schema.Loci.OrderBy(item=>item.Chromosome).ThenBy(item=>item.Position)
            .ThenBy(item=>item.Id,StringComparer.Ordinal)
        :schema.Loci.OrderBy(item=>text.LocusName(item.Id),StringComparer.OrdinalIgnoreCase)
            .ThenBy(item=>item.Id,StringComparer.Ordinal);

    private void BuildTargetLocusRows(GeneticRecord record)
    {
        if(!ShowActualAlleles||!ShowPloidy)return;
        var schema=SchemaOf(record);
        if(schema==null)return;
        if(activeOperation==HostEngineeringOperation.LocusInsertion)
        {
            foreach(var locus in OrderedLoci(schema))
            {
                bool present=record.Material.Genes.TryGetValue(locus.Id,out var copies)&&copies!=null&&copies.Count>0;
                var positions=new HashSet<int>();
                if(present)
                {
                    // 已存在位点必须给出完整且一致的副本位置；未知相位不能猜一个“空位”交给操作。
                    if(copies==null||!CopyPositions.TryGet(record.Material,locus.Id,locus.Chromosome,
                        out var existingPositions)||existingPositions.Count!=copies.Count)continue;
                    foreach(int position in existingPositions)positions.Add(position);
                }
                int copiesAvailable=record.Material.Chromosomes.GetValueOrDefault(locus.Chromosome,
                    record.Material.Ploidy);
                if(copiesAvailable<=0)continue;
                if(!ShowStructure)
                {
                    int available=-1;
                    for(int position=0;position<copiesAvailable;position++)
                        if(!positions.Contains(position)){available=position;break;}
                    if(available<0)continue;
                    string hiddenLabel=string.Concat(text.LocusName(locus.Id)," · ",
                        text.Text("gamete.choice.empty"));
                    targetLocusRows.Add(new GameteChoiceRow(locus.Id,0,available,hiddenLabel,
                        text.Text("gamete.action.select-choice"),
                        selectedLocusId==locus.Id&&selectedCopyPosition==available));
                    continue;
                }
                for(int position=0;position<copiesAvailable;position++)
                {
                    if(positions.Contains(position))continue;
                    string label=string.Concat(text.LocusName(locus.Id)," · ",
                        CopyLabel(position)," · ",text.Text("gamete.choice.empty"));
                    targetLocusRows.Add(new GameteChoiceRow(locus.Id,0,position,label,
                        text.Text("gamete.action.select-choice"),
                        selectedLocusId==locus.Id&&selectedCopyPosition==position));
                }
            }
            return;
        }
        foreach(var locus in OrderedLoci(schema))
        {
            if(!record.Material.Genes.TryGetValue(locus.Id,out var copies)||copies==null||copies.Count==0||
                !CopyPositions.TryGet(record.Material,locus.Id,locus.Chromosome,out var positions)||
                positions.Count!=copies.Count)continue;
            if(ShowStructure)
            {
                for(int i=0;i<copies.Count;i++)
                {
                    string label=string.Concat(text.LocusName(locus.Id)," · ",CopyLabel(positions[i])," · ",copies[i]);
                    targetLocusRows.Add(new GameteChoiceRow(locus.Id,0,positions[i],label,
                        text.Text("gamete.action.select-choice"),
                        selectedLocusId==locus.Id&&selectedCopyPosition==positions[i]));
                }
                continue;
            }
            // Normal: show each actual allele once in canonical allele order; the real copy position
            // remains an internal Host parameter and is never displayed or inferred from row order.
            foreach(string allele in copies.Distinct(StringComparer.Ordinal).OrderBy(value=>value,StringComparer.Ordinal))
            {
                int first=0;
                while(first<copies.Count&&!string.Equals(copies[first],allele,StringComparison.Ordinal))first++;
                string label=string.Concat(text.LocusName(locus.Id)," · ",allele);
                targetLocusRows.Add(new GameteChoiceRow(locus.Id,0,positions[first],label,
                    text.Text("gamete.action.select-choice"),
                    selectedLocusId==locus.Id&&selectedCopyPosition==positions[first]));
            }
        }
    }

    private void BuildDonorLocusRows(GeneticRecord record,string locusId)
    {
        if(!ShowActualAlleles||!ShowPloidy)return;
        var schema=SchemaOf(record);
        if(schema==null)return;
        var locus=schema.Loci.FirstOrDefault(item=>item.Id==locusId);
        if(locus==null||!record.Material.Genes.TryGetValue(locusId,out var copies)||copies==null||copies.Count==0||
            !CopyPositions.TryGet(record.Material,locusId,locus.Chromosome,out var positions)||
            positions.Count!=copies.Count)return;
        if(!ShowStructure)
        {
            foreach(string allele in copies.Distinct(StringComparer.Ordinal).OrderBy(value=>value,StringComparer.Ordinal))
            {
                int first=0;
                while(first<copies.Count&&!string.Equals(copies[first],allele,StringComparison.Ordinal))first++;
                string label=string.Concat(text.LocusName(locusId)," · ",allele);
                donorLocusRows.Add(new GameteChoiceRow(locusId,0,positions[first],label,
                    text.Text("gamete.action.select-choice"),selectedDonorCopyPosition==positions[first]));
            }
            return;
        }
        for(int i=0;i<copies.Count;i++)
        {
            string label=string.Concat(text.LocusName(locusId)," · ",CopyLabel(positions[i])," · ",copies[i]);
            donorLocusRows.Add(new GameteChoiceRow(locusId,0,positions[i],label,
                text.Text("gamete.action.select-choice"),selectedDonorCopyPosition==positions[i]));
        }
    }

    private string CopyLabel(int position)=>text.Format("engineering.structure.copy-label",
        position.ToString(CultureInfo.InvariantCulture));

    // ---------------------------------------------------------------- text / preview projections
    private string BuildPreviewText()
    {
        if(previewResult==null)return string.Empty;
        var lines=new List<string>();
        if(previewResult.Status!=HostEngineeringPreviewStatus.Available)
        {
            lines.Add(DescribeError(previewResult.ErrorCode));
            if(previewResult.Viability is { } failedViability&&
                failedViability.Status==HostGameteViabilityStatus.Nonviable)
                lines.Add(ViabilityText(failedViability));
            return string.Join("\n",lines);
        }
        lines.Add(text.Format("gamete.preview.cost",previewResult.GoldCost.ToString(CultureInfo.InvariantCulture)));
        if(previewResult.Results is {Count:>0} results)
        {
            foreach(var result in results)
            {
                lines.Add(ResultPreviewText(result));
                var genetics=DescribePreviewResult(result);
                if(!string.IsNullOrWhiteSpace(genetics))lines.Add(genetics);
            }
        }
        else if(previewResult.ExpectedResult!=null)
        {
            lines.Add(ResultPreviewText(previewResult.ExpectedResult));
            var genetics=DescribePreviewResult(previewResult.ExpectedResult);
            if(!string.IsNullOrWhiteSpace(genetics))lines.Add(genetics);
        }
        string? previewSpeciesId=previewResult.ExpectedResult?.SpeciesId ??
            previewResult.Results?.FirstOrDefault(item=>item!=null)?.SpeciesId;
        var resistanceSummary=CropResistancePresentation.BuildEngineeringSummary(
            previewResult.PredictedPhenotype?.Effects,CropSeasonSource.Resolve(previewSpeciesId),text);
        if(!string.IsNullOrWhiteSpace(resistanceSummary))lines.Add(resistanceSummary);
        var cropTraitSummary=CropTraitPresentation.BuildEngineeringSummary(
            previewResult.PredictedPhenotype?.Effects,CropTraitSource.Resolve(previewSpeciesId),text);
        if(!string.IsNullOrWhiteSpace(cropTraitSummary))lines.Add(cropTraitSummary);
        if(previewResult.Viability is { } viability&&viability.Status!=HostGameteViabilityStatus.NotApplicable)
            lines.Add(ViabilityText(viability));
        return string.Join("\n",lines);
    }

    private string ResultPreviewText(HostEngineeringResultPreview result)
    {
        string kind=result.Kind switch
        {
            "Gamete"=>text.Text("gamete.result.kind-gamete"),
            "Individual"=>text.Text("gamete.result.kind-individual"),
            _=>result.Kind??text.Text("gamete.result.kind-unknown")
        };
        string species=string.IsNullOrWhiteSpace(result.SpeciesId)?text.Text("species.unknown"):
            text.DisplaySpeciesName(result.SpeciesId!);
        string ploidy=result.Ploidy.HasValue
            ?text.Format("gamete.result.ploidy",result.Ploidy.Value.ToString(CultureInfo.InvariantCulture))
            :string.Empty;
        return text.Format("gamete.result.line",kind,species,ploidy);
    }

    private string DescribeRecord(GeneticRecord? record)
    {
        if(record==null||catalog==null)return string.Empty;
        var displayRecord=ShowActualAlleles&&ShowPloidy&&!ShowStructure
            ?WithPhaseHiddenForDisplay(record):record;
        var view=EngineeringStructureBuilder.Build(new EngineeringStructureContext(displayRecord,
            text.DisplaySpeciesName(record.Material.Identity.SpeciesId),null,null,0,catalog,query,
            source.Difficulty,text,ShowStructure?EngineeringStructureViewMode.Chromosomes:
                EngineeringStructureViewMode.Loci));
        return DescribeStructure(view);
    }

    /// <summary>Normal 的仅展示副本：等位基因逐位点独立排序并去除真实相位，绝不传给 Host 请求或写回 Core。</summary>
    private static GeneticRecord WithPhaseHiddenForDisplay(GeneticRecord record)
    {
        var genes=CanonicalGenes(record.Material.Genes);
        var copies=genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<int>)Array.AsReadOnly(Enumerable.Range(0,pair.Value.Count).ToArray()),
            StringComparer.Ordinal);
        var material=new GeneticMaterial(record.Material.Identity,record.Material.Kind,
            record.Material.Ploidy,record.Material.Chromosomes,genes){CopyIndices=copies};
        return new GeneticRecord(record.DataVersion,material,record.Lineage){Annotations=record.Annotations};
    }

    private static Dictionary<string,IReadOnlyList<string>> CanonicalGenes(
        IReadOnlyDictionary<string,IReadOnlyList<string>> source)=>
        source.OrderBy(pair=>pair.Key,StringComparer.Ordinal).ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.OrderBy(allele=>allele,
                StringComparer.Ordinal).ToArray()),StringComparer.Ordinal);

    private string DescribePreviewResult(HostEngineeringResultPreview result)
    {
        if(catalog==null||(result.Genes==null&&result.CopyIndices==null&&result.Chromosomes==null))
            return string.Empty;
        var species=catalog.Species.FirstOrDefault(item=>
            string.Equals(item.Id,result.SpeciesId,StringComparison.Ordinal));
        if(species==null)return string.Empty;
        GeneticMaterialKind? kind=result.Kind switch
        {
            "Gamete"=>GeneticMaterialKind.Gamete,
            "Individual"=>GeneticMaterialKind.Individual,
            _=>null
        };
        if(kind==null)return string.Empty;
        bool hidePhase=ShowActualAlleles&&ShowPloidy&&!ShowStructure;
        var chromosomes=hidePhase||result.Chromosomes==null?new Dictionary<int,int>():
            result.Chromosomes.ToDictionary(pair=>pair.Key,pair=>pair.Value);
        var rawGenes=result.Genes==null?new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal):
            result.Genes.ToDictionary(pair=>pair.Key,
                pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var genes=hidePhase?CanonicalGenes(rawGenes):rawGenes;
        var copies=hidePhase?genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<int>)Array.AsReadOnly(Enumerable.Range(0,pair.Value.Count).ToArray()),
            StringComparer.Ordinal):result.CopyIndices==null?new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal):
            result.CopyIndices.ToDictionary(pair=>pair.Key,
                pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var record=new GeneticRecord(1,new GeneticMaterial(
            new GeneticIdentity(species.Id,species.Schema),kind.Value,result.Ploidy??0,chromosomes,genes)
        {
            CopyIndices=copies
        });
        var view=EngineeringStructureBuilder.Build(new EngineeringStructureContext(record,
            text.DisplaySpeciesName(species.Id),null,null,0,catalog,query,source.Difficulty,text,
            ShowStructure?EngineeringStructureViewMode.Chromosomes:EngineeringStructureViewMode.Loci));
        return DescribeStructure(view);
    }

    private string DescribeStructure(EngineeringStructureView view)
    {
        var lines=new List<string>();
        if(view.HasStructureSummary)lines.Add(view.StructureSummary);
        if(view.ShowChromosomeView)
        {
            if(view.HasChromosomeNotice)lines.Add(view.ChromosomeNotice);
            foreach(var row in view.Chromosomes.Where(item=>item.HomologCount>0))
                lines.Add(row.DisplayLine);
        }
        else
        {
            if(view.HasLocusNotice)lines.Add(view.LocusNotice);
            foreach(var row in view.Loci)
                lines.Add(string.Concat(string.IsNullOrWhiteSpace(row.AddressLabel)?row.Name:row.AddressLabel,
                    " · ",row.StateLabel));
        }
        return string.Join("\n",lines);
    }

    private string ViabilityText(HostGameteViabilityPrediction viability)
    {
        if(viability.Status==HostGameteViabilityStatus.Viable)
        {
            string fertile=viability.Fertile==true?text.Text("gamete.viability.fertile"):
                viability.Fertile==false?text.Text("gamete.viability.sterile"):string.Empty;
            return string.Concat(text.Text("gamete.viability.viable")," ",
                viability.OffspringPloidy.HasValue
                    ?text.Format("gamete.result.ploidy",viability.OffspringPloidy.Value.ToString(CultureInfo.InvariantCulture))
                    :string.Empty," ",fertile);
        }
        if(viability.Status==HostGameteViabilityStatus.Nonviable)
        {
            string reason=viability.Reasons?.Select(ViabilityReasonText).FirstOrDefault(item=>!string.IsNullOrWhiteSpace(item))
                ??string.Empty;
            return string.IsNullOrWhiteSpace(reason)?text.Text("gamete.viability.nonviable"):
                string.Concat(text.Text("gamete.viability.nonviable")," ",reason);
        }
        if(viability.Status==HostGameteViabilityStatus.Unknown)return text.Text("gamete.viability.unknown");
        return string.Empty;
    }

    private string ViabilityReasonText(string reason)=>reason switch
    {
        "core.viability.ploidy" or "core.viability.parent_ploidy"=>text.Text("gamete.reason.ploidy"),
        "core.viability.chromosomes" or "core.viability.abnormality"=>text.Text("gamete.reason.chromosome"),
        "structure.locus_copy_missing"=>text.Text("gamete.reason.missing-copy"),
        "structure.locus_copy_extra"=>text.Text("gamete.reason.extra-copy"),
        "structure.phase_unknown"=>text.Text("gamete.reason.phase"),
        "core.viability.required_locus"=>text.Text("gamete.reason.required-locus"),
        "offspring_not_viable"=>text.Text("gamete.viability.nonviable"),
        "visibility_restricted"=>text.Text("gamete.reason.visibility"),
        _=>reason.StartsWith("structure.",StringComparison.Ordinal)?text.Text("gamete.reason.structure"):string.Empty
    };

    private string BuildExecutionResultText(HostEngineeringOperationResult result)
    {
        if(result.Results is not {Count:>0} results)return string.Empty;
        return string.Join("\n",results.Select(item=>{
            string kind=item.Kind=="Gamete"?text.Text("gamete.result.kind-gamete"):
                item.Kind=="Individual"?text.Text("gamete.result.kind-individual"):item.Kind;
            return text.Format("gamete.result.line",kind,text.DisplaySpeciesName(item.SpeciesId),string.Empty);
        }));
    }

    private string DescribeError(string? code)=>code switch
    {
        HostGameteErrors.MaterialType=>text.Text("gamete.error.material-type"),
        HostGameteErrors.UnknownLocus=>text.Text("gamete.error.unknown-locus"),
        HostGameteErrors.MissingCopy=>text.Text("gamete.error.missing-copy"),
        HostGameteErrors.IncompatibleChromosome=>text.Text("gamete.error.incompatible-chromosome"),
        HostGameteErrors.IncompatibleSchema=>text.Text("gamete.error.incompatible-schema"),
        HostGameteErrors.IncompatibleSpecies=>text.Text("gamete.error.incompatible-species"),
        HostGameteErrors.DonorPermission=>text.Text("gamete.error.donor-permission"),
        HostGameteErrors.IncompatiblePloidy or HostGameteErrors.OffspringPloidy=>text.Text("gamete.error.ploidy"),
        HostGameteErrors.OffspringNotViable=>text.Text("gamete.error.offspring-not-viable"),
        HostGameteErrors.OffspringStructure=>text.Text("gamete.error.offspring-structure"),
        HostGameteErrors.CopyAlreadyPresent=>text.Text("gamete.error.copy-present"),
        HostGameteErrors.SourceNotViable=>text.Text("gamete.error.source-not-viable"),
        HostGameteErrors.NoChange=>text.Text("gamete.error.no-change"),
        HostGameteErrors.NoOutputSpace=>text.Text("gamete.error.no-output-space"),
        HostGameteErrors.GoldInsufficient=>text.Text("gamete.error.gold"),
        HostGameteErrors.UnsupportedTemplate=>text.Text("gamete.error.unsupported-template"),
        HostEngineeringErrors.Locked=>text.Text("gamete.error.locked"),
        HostEngineeringErrors.FeePolicyUnavailable=>text.Text("gamete.error.policy-unavailable"),
        HostGameteErrors.PlanChanged or HostGameteErrors.StaleRevision or HostGameteErrors.TransactionRejected=>
            text.Text("gamete.error.preview-stale"),
        HostGameteErrors.LegacyClosed=>text.Text("gamete.error.legacy-closed"),
        HostGameteErrors.InvalidRequest=>text.Text("gamete.error.invalid-request"),
        HostGameteErrors.InvalidState or HostGameteErrors.InvalidInventory=>text.Text("gamete.error.invalid-state"),
        HostGameteErrors.UnsupportedContainer or HostGameteErrors.ContainerUnavailable=>
            text.Text("gamete.error.container"),
        HostGameteErrors.SourceChanged=>text.Text("gamete.error.source-changed"),
        null or ""=>text.Text("gamete.error.unavailable"),
        _=>text.Text("gamete.error.generic")
    };

    private string ReadOnlyReasonText()=>!string.IsNullOrWhiteSpace(source.ReadOnlyReason)
        ?source.ReadOnlyReason!:text.Text("engineering.readonly.default");

    private void NotifyAll()
    {
        foreach(var property in GetType().GetProperties(System.Reflection.BindingFlags.Public|
            System.Reflection.BindingFlags.Instance))
            OnPropertyChanged(property.Name);
    }
}
