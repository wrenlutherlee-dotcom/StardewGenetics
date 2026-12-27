using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>展示用单行标签与值；只包含经过可见性过滤的文本。</summary>
internal sealed record PresentationRow(string Label,string Value);

/// <summary>展示用分组；只包含经过可见性过滤的行。</summary>
internal sealed record PresentationSection(string Header,IReadOnlyList<PresentationRow> Rows);

/// <summary>遗传材料详情面板视图模型；所有字段均已按当前难度与发现状态过滤。</summary>
internal sealed class MaterialDetailViewModel : ObservableObject
{
    private readonly VarietyMaterialPanel? varietyPanel;

    internal MaterialDetailViewModel(string title,string itemName,string statusLabel,string note,
        IReadOnlyList<PresentationSection> sections,string helpText,VarietyMaterialPanel? varietyPanel=null)
    {
        Title=title;
        ItemName=itemName;
        StatusLabel=statusLabel;
        Note=note;
        Sections=sections;
        HelpText=helpText;
        this.varietyPanel=varietyPanel;
    }

    public string Title {get;}
    public string ItemName {get;}
    public string StatusLabel {get;}
    public string Note {get;}
    public IReadOnlyList<PresentationSection> Sections {get;}
    public string HelpText {get;}
    public bool HasSections=>Sections.Count>0;
    public bool HasVarietyPanel=>varietyPanel!=null;
    public string VarietyPanelHeader=>varietyPanel?.Header??string.Empty;
    public string VarietyFieldLabel=>varietyPanel?.FieldLabel??string.Empty;
    public string VarietyStatusText=>varietyPanel?.StatusText??string.Empty;
    public bool HasVarietyStatus=>!string.IsNullOrWhiteSpace(VarietyStatusText);
    public string VarietyNameInput
    {
        get=>varietyPanel?.NameInput??string.Empty;
        set
        {
            if(varietyPanel==null)return;
            string normalized=value??string.Empty;
            if(string.Equals(varietyPanel.NameInput,normalized,StringComparison.Ordinal))return;
            varietyPanel.NameInput=normalized;
            OnPropertyChanged();
        }
    }
    public string VarietyRegisterLabel=>varietyPanel?.RegisterLabel??string.Empty;
    public string VarietyFeedback=>varietyPanel?.Feedback??string.Empty;
    public bool HasVarietyFeedback=>!string.IsNullOrWhiteSpace(VarietyFeedback);

    public void RegisterVariety()
    {
        if(varietyPanel==null)return;
        varietyPanel.Register();
        OnPropertyChanged(nameof(VarietyNameInput));
        OnPropertyChanged(nameof(VarietyStatusText));
        OnPropertyChanged(nameof(HasVarietyStatus));
        OnPropertyChanged(nameof(VarietyFeedback));
        OnPropertyChanged(nameof(HasVarietyFeedback));
    }

    internal void NotifyChanged()=>OnPropertyChanged(nameof(StatusLabel));
}

/// <summary>材料详情展示与悬停摘要的组合结果。</summary>
internal sealed record MaterialPresentation(MaterialDetailViewModel Detail,string? TooltipSuffix,bool Available);

/// <summary>遗传图鉴条目类别。</summary>
internal enum CodexEntryKind
{
    Species,
    Trait,
    Ploidy,
    Allele,
    Genotype
}

/// <summary>图鉴条目数据；搜索文本仅由当前可见字段组成，不包含被限制或未掌握的信息。</summary>
internal sealed class CodexEntryData
{
    internal string Key {get;init;}="";
    internal CodexEntryKind Kind {get;init;}
    internal KnowledgeLevel Level {get;init;}
    internal string KindLabel {get;init;}="";
    internal string Title {get;init;}="";
    internal string Subtitle {get;init;}="";
    internal string StatusLabel {get;init;}="";
    internal string CategoryLabel {get;init;}="";
    internal IReadOnlyList<PresentationSection> Sections {get;init;}=Array.Empty<PresentationSection>();
    internal string SearchText {get;init;}="";
}

/// <summary>B2 玩家信息展示：材料详情、悬停摘要、图鉴条目均经统一可见性过滤生成。</summary>
internal static class CodexPresentation
{
    // A passive tooltip is deliberately short; all other effects remain in material details.
    private static readonly string[] HoverTraitPriority=
    {
        "growth_speed","yield_bonus","market_value_multiplier","regrowth_speed","flower_color"
    };
    private const int MaxHoverTraits=3;

    private static readonly string[] MultiplierEffects=
    {
        "growth_speed","regrowth_speed","market_value_multiplier","nutrition_multiplier","healing_multiplier"
    };

    internal static MaterialPresentation BuildMaterial(HostMaterialEntityLookup? lookup,string? itemDisplayName,
        GeneticsCatalog? catalog,IGeneticsQuery? query,CodexSaveState? state,ResearchDifficulty difficulty,
        GeneticsBrowserText text,string? inspectKeyDisplay,
        MaterialEvaluationPresentationOptions? evaluation=null,TastingKnowledgeView? tasting=null,
        bool includeTastingSection=false,bool phenotypePreEvaluated=false,
        IReadOnlyList<PhenotypeEffect>? phenotypeEffects=null,
        EvaluationPhenotypeInput? phenotypeInputOverride=null,
        MaterialVarietyPresentation? variety=null,VarietyMaterialPanel? varietyPanel=null,
        IReadOnlyList<HostCropSeason>? nativeSeasons=null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var title=text.Text("material.title");
        var help=text.Text("material.help");
        var name=string.IsNullOrWhiteSpace(itemDisplayName)?text.Text("material.item.unnamed"):itemDisplayName.Trim();
        if(lookup==null)
            return Unavailable(title,name,text.Text("material.status.unavailable"),
                text.Text("material.note.unavailable"),text,help);
        switch(lookup.Status)
        {
            case HostMaterialLookupStatus.Unbound:
                return StatusOnly(title,name,text.Text("material.status.unbound"),text.Text("material.note.unbound"),text,help);
            case HostMaterialLookupStatus.UnsupportedEntity:
                return StatusOnly(title,name,text.Text("material.status.unsupported"),text.Text("material.note.unsupported"),text,help);
            case HostMaterialLookupStatus.Unauthorized:
                return StatusOnly(title,name,text.Text("material.status.unauthorized"),text.Text("material.note.unauthorized"),text,help);
            case HostMaterialLookupStatus.InvalidBinding:
            case HostMaterialLookupStatus.ForeignSave:
            case HostMaterialLookupStatus.MissingMaterial:
            case HostMaterialLookupStatus.InactiveMaterial:
            case HostMaterialLookupStatus.QuantityMismatch:
            case HostMaterialLookupStatus.MappingMismatch:
                return StatusOnly(title,name,text.Text("material.status.invalid"),text.Text("material.note.invalid"),text,help);
            case HostMaterialLookupStatus.Unavailable:
                return StatusOnly(title,name,text.Text("material.status.unavailable"),text.Text("material.note.unavailable"),text,help);
        }
        var material=lookup.Material;
        if(material?.Record?.Material==null||string.IsNullOrWhiteSpace(lookup.MaterialId)||
            catalog==null||!catalog.RulesFrozen||query==null)
            return StatusOnly(title,name,text.Text("material.status.unavailable"),text.Text("material.note.unavailable"),text,help);
        var record=material.Record;
        var genetic=record.Material;
        var species=catalog.Species.FirstOrDefault(item=>
            string.Equals(item.Id,genetic.Identity.SpeciesId,StringComparison.Ordinal));
        if(species==null||species.Schema!=genetic.Identity.Schema)
            return StatusOnly(title,name,text.Text("material.status.outdated"),text.Text("material.note.outdated"),text,help);
        var access=GeneticsVisibility.AccessFor(difficulty);
        var speciesName=text.DisplaySpeciesName(species.Id);
        if(string.Equals(name,text.Text("material.item.unnamed"),StringComparison.Ordinal))
            name=speciesName;
        var speciesEntry=state?.Species.FirstOrDefault(item=>
            string.Equals(item.SpeciesId,species.Id,StringComparison.Ordinal)&&
            string.Equals(item.SchemaId,species.Schema.Id,StringComparison.Ordinal)&&
            item.SchemaVersion==species.Schema.Version);
        var level=speciesEntry?.Level??KnowledgeLevel.Unknown;
        var statusLabel=text.KnowledgeLevelName(level);
        var sections=new List<PresentationSection>();
        var overview=new List<PresentationRow>
        {
            new(text.Text("material.field.species"),speciesName)
        };
        if(!string.IsNullOrWhiteSpace(lookup.Role))
        {
            var roleName=text.RoleName(lookup.Role);
            if(!string.IsNullOrWhiteSpace(roleName))overview.Add(new(text.Text("material.field.role"),roleName));
        }
        if(variety!=null)
            overview.Add(new(text.Text("material.field.variety"),
                VarietyPresentation.MaterialStatusText(variety,text)));
        overview.Add(new(text.Text("material.field.knowledge"),statusLabel));
        sections.Add(new(text.Text("material.section.overview"),overview));

        var individual=genetic.Kind==GeneticMaterialKind.Individual;
        IReadOnlyList<GenotypeGeneEntry> actualGenes=Array.Empty<GenotypeGeneEntry>();
        bool actualGenesAvailable=individual&&TryGetActualGenes(record,out actualGenes,
            access.HasFlag(GeneticInfoAccess.ChromosomeStructure));
        IReadOnlyList<PhenotypeEffect>? resolvedEffects=null;
        EvaluationPhenotypeInput phenotypeInput=EvaluationPhenotypeInput.Unavailable();
        if(individual)
        {
            if(phenotypePreEvaluated)
            {
                resolvedEffects=phenotypeEffects;
                phenotypeInput=phenotypeInputOverride??EvaluationPhenotypeInput.Unavailable();
            }
            else if(query!=null)
            {
                try
                {
                    resolvedEffects=query.EvaluatePhenotype(record);
                    phenotypeInput=EvaluationPhenotypeAdapter.FromCore(resolvedEffects,record,catalog);
                }
                catch(Exception)
                {
                    resolvedEffects=null;
                    phenotypeInput=EvaluationPhenotypeInput.Unavailable();
                }
            }
        }
        var phenotype=individual&&resolvedEffects!=null
            ?BuildPhenotypePresentation(resolvedEffects,difficulty,text)
            :new PhenotypePresentation(Array.Empty<PresentationRow>(),Array.Empty<string>(),
                Array.Empty<VisiblePhenotypeRow>());
        var phenotypeSectionRows=!individual
            ?new[]{new PresentationRow(text.Text("material.field.traits"),text.Text("codex.state.not-applicable"))}
            :phenotype.Rows.Count==0
                ?new[]{new PresentationRow(text.Text("material.field.traits"),text.Text("material.value.no-phenotype"))}
                :phenotype.Rows.ToArray();
        sections.Add(new(text.Text("material.section.phenotype"),phenotypeSectionRows));
        if(individual&&resolvedEffects!=null)
        {
            var schema=catalog.Schemas.FirstOrDefault(item=>item.Identity==genetic.Identity.Schema);
            var seasons=nativeSeasons??CropSeasonSource.Resolve(species.Id);
            sections.AddRange(CropResistancePresentation.BuildMaterialSections(record,schema,species,catalog,
                resolvedEffects,difficulty,text,seasons));
            sections.AddRange(CropTraitPresentation.BuildMaterialSections(record,schema,species,catalog,
                resolvedEffects,difficulty,text,CropTraitSource.Resolve(species.Id)));
        }

        if(GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.MaterialPloidy))
            sections.Add(new(text.Text("material.section.ploidy"),new[]
            {
                new PresentationRow(text.Text("material.field.ploidy"),text.PloidyText(genetic.Ploidy))
            }));
        else
            sections.Add(new(text.Text("material.section.ploidy"),new[]
            {
                new PresentationRow(text.Text("material.field.ploidy"),text.Text("codex.state.restricted"))
            }));

        var genotypeRows=new List<PresentationRow>();
        bool genotypeAllowed=access.HasFlag(GeneticInfoAccess.ActualGenotype);
        bool allelesAllowed=access.HasFlag(GeneticInfoAccess.ActualAlleles);
        if(!individual)
            genotypeRows.Add(new(text.Text("material.field.genotype"),text.Text("codex.state.not-applicable")));
        else if(!(genotypeAllowed&&allelesAllowed))
            genotypeRows.Add(new(text.Text("material.field.genotype"),text.Text("codex.state.restricted")));
        else if(!actualGenesAvailable)
            genotypeRows.Add(new(text.Text("material.field.genotype"),text.Text("codex.state.unknown")));
        else
            AddGenotypeLocusRows(genotypeRows,actualGenes,text);
        sections.Add(new(text.Text("material.section.genotype"),genotypeRows));

        var lineageRows=new List<PresentationRow>();
        if(GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.LineageAndGeneration))
        {
            var lineage=record.Lineage;
            var status=lineage?.Status switch
            {
                LineageStatus.Known=>text.Text("lineage.status.known"),
                LineageStatus.Mixed=>text.Text("lineage.status.mixed"),
                _=>text.Text("lineage.status.unknown")
            };
            var generation=lineage?.Generation is int value
                ?text.Format("lineage.generation",value)
                :text.Text("codex.state.unknown");
            lineageRows.Add(new(text.Text("material.field.lineage-status"),status));
            lineageRows.Add(new(text.Text("material.field.generation"),generation));
        }
        else
        {
            lineageRows.Add(new(text.Text("material.field.lineage-status"),text.Text("codex.state.restricted")));
            lineageRows.Add(new(text.Text("material.field.generation"),text.Text("codex.state.restricted")));
        }
        sections.Add(new(text.Text("material.section.lineage"),lineageRows));

        if(individual&&evaluation!=null&&evaluation.Service!=null&&evaluation.RuleSet is {IsTrusted:true})
        {
            var evaluationSubject=EvaluationSubjectFactory.RawMaterial(species.Id,lookup.ObjectId,
                evaluation.SubjectCategory);
            IReadOnlyList<UseEvaluationItem> useItems;
            try
            {
                useItems=UseEvaluationPresenter.EvaluateAll(evaluation.Service,evaluation.RuleSet,
                    evaluationSubject,phenotypeInput,evaluation.Authority,evaluation.DisplayDecimals,
                    evaluation.SaveScopeId,evaluation.AllowPlayerExplicitRules,evaluation.ExplicitRules,
                    difficulty,text,evaluation.EffectRanges);
            }
            catch(Exception)
            {
                useItems=Array.Empty<UseEvaluationItem>();
            }
            var evaluationRows=UseEvaluationText.BuildMaterialRows(useItems,text,evaluationSubject.Category);
            if(evaluationRows.Count>0)
                sections.Add(new(text.Text("material.section.evaluation"),evaluationRows));
        }
        if(individual&&includeTastingSection)
        {
            var tastingRows=new List<PresentationRow>();
            if(tasting==null)
            {
                tastingRows.Add(new(text.Text("tasting.field.status"),text.Text("tasting.status.untasted")));
            }
            else
            {
                tastingRows.Add(new(text.Text("tasting.field.status"),
                    text.Text(tasting.PersonalRecord?"tasting.status.personal":"tasting.status.shared")));
                if(tasting.Knowledge.Observations.Count==0)
                {
                    tastingRows.Add(new(text.Text("tasting.field.observations"),
                        text.Text("tasting.sensory.none")));
                }
                else
                {
                    foreach(var observation in tasting.Knowledge.Observations
                        .OrderBy(item=>item.EffectId,StringComparer.Ordinal))
                        tastingRows.Add(TastingKnowledgePresenter.ObservationRow(observation,text));
                }
                tastingRows.Add(new(text.Text("tasting.field.conclusion"),
                    TastingKnowledgePresenter.ConclusionLabel(tasting.Knowledge.Conclusion,text)));
                tastingRows.Add(new(text.Text("tasting.field.scope"),
                    text.Text("tasting.disclaimer")));
            }
            sections.Add(new(text.Text("material.section.tasting"),tastingRows));
        }

        var note=HasRestrictedMaterialInfo(access)
            ?text.Text("material.note.restricted")
            :string.Empty;
        var detail=new MaterialDetailViewModel(title,name,statusLabel,note,sections,help,varietyPanel);
        var tooltipLines=new List<string>
        {
            text.Format("tooltip.species",speciesName)
        };
        if(!individual)
            tooltipLines.Add(text.Format("tooltip.traits",text.Text("codex.state.not-applicable")));
        else if(phenotype.TooltipParts.Count==0)
            tooltipLines.Add(text.Format("tooltip.traits",text.Text("tooltip.none")));
        else
            tooltipLines.Add(text.Format("tooltip.traits",string.Join(text.Text("tooltip.separator"),
                SelectHoverTraitParts(phenotype))));
        if(individual&&resolvedEffects!=null)
        {
            var resistanceSummary=CropResistancePresentation.BuildHoverResistanceSummary(phenotype.Details,text);
            if(!string.IsNullOrWhiteSpace(resistanceSummary))
                tooltipLines.Add(text.Format("tooltip.resistances",resistanceSummary));
            var cropTraitSummary=CropTraitPresentation.BuildHoverSummary(phenotype.Details,text);
            if(!string.IsNullOrWhiteSpace(cropTraitSummary))
                tooltipLines.Add(text.Format("tooltip.crop-traits",cropTraitSummary));
        }
        if(GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.MaterialPloidy))
            tooltipLines.Add(text.Format("tooltip.ploidy",text.PloidyText(genetic.Ploidy)));
        if(GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.LineageAndGeneration)&&
            record.Lineage?.Generation is int visibleGeneration)
            tooltipLines.Add(text.Format("lineage.generation",visibleGeneration));
        if(access.HasFlag(GeneticInfoAccess.ActualGenotype))
            tooltipLines.Add(text.Text(!individual?"tooltip.genotype.not-applicable":
                actualGenesAvailable?"tooltip.genotype.known":"tooltip.genotype.unknown"));
        else
            tooltipLines.Add(text.Text("tooltip.genotype.restricted"));
        if(variety!=null&&variety.Allowed&&variety.GenotypeKnown&&
            !string.IsNullOrWhiteSpace(variety.VarietyName))
            tooltipLines.Add(text.Format("tooltip.variety",variety.VarietyName));
        if(!string.IsNullOrWhiteSpace(note))tooltipLines.Add(note);
        if(!string.IsNullOrWhiteSpace(inspectKeyDisplay))
            tooltipLines.Add(text.Format("tooltip.hint",inspectKeyDisplay));
        return new(detail,string.Join("\n",tooltipLines),true);
    }

    internal static IReadOnlyList<string> SelectHoverTraitParts(PhenotypePresentation phenotype)
    {
        int Priority(string id)
        {
            int index=Array.IndexOf(HoverTraitPriority,GeneticsBrowserText.ShortId(id));
            return index<0?int.MaxValue:index;
        }
        return phenotype.Details.Zip(phenotype.TooltipParts,(detail,part)=>(EffectId:detail.EffectId,Part:part))
            .OrderBy(entry=>Priority(entry.EffectId))
            .ThenBy(entry=>entry.EffectId,StringComparer.Ordinal)
            .Take(MaxHoverTraits).Select(entry=>entry.Part).ToArray();
    }

    private static MaterialPresentation StatusOnly(string title,string name,string status,string note,
        GeneticsBrowserText text,string help)=>
        new(new MaterialDetailViewModel(title,name,status,note,Array.Empty<PresentationSection>(),help),null,false);

    private static MaterialPresentation Unavailable(string title,string name,string status,string note,
        GeneticsBrowserText text,string help)=>StatusOnly(title,name,status,note,text,help);

    private static bool HasRestrictedMaterialInfo(GeneticInfoAccess access)
    {
        if(!access.HasFlag(GeneticInfoAccess.ObservablePhenotype))return true;
        if(!access.HasFlag(GeneticInfoAccess.PhenotypeValues))return true;
        if(!access.HasFlag(GeneticInfoAccess.MaterialPloidy))return true;
        if(!access.HasFlag(GeneticInfoAccess.ActualGenotype))return true;
        if(!access.HasFlag(GeneticInfoAccess.ActualAlleles))return true;
        if(!access.HasFlag(GeneticInfoAccess.LineageAndGeneration))return true;
        return false;
    }

    internal sealed record VisiblePhenotypeRow(string EffectId,string Label,string Value);
    internal sealed record PhenotypePresentation(IReadOnlyList<PresentationRow> Rows,IReadOnlyList<string> TooltipParts,
        IReadOnlyList<VisiblePhenotypeRow> Details);

    private static PhenotypePresentation BuildPhenotypeRows(GeneticRecord record,IGeneticsQuery query,
        ResearchDifficulty difficulty,GeneticsBrowserText text)=>BuildPhenotypePresentation(record,query,difficulty,text);

    /// <summary>构建统一可见性过滤后的表型展示行；供材料详情与种质库共用同一规则。</summary>
    internal static PhenotypePresentation BuildPhenotypePresentation(GeneticRecord record,IGeneticsQuery query,
        ResearchDifficulty difficulty,GeneticsBrowserText text)
    {
        IReadOnlyList<PhenotypeEffect> effects;
        try{effects=query.EvaluatePhenotype(record);}
        catch(Exception)
        {
            return new(Array.Empty<PresentationRow>(),Array.Empty<string>(),Array.Empty<VisiblePhenotypeRow>());
        }
        return BuildPhenotypePresentation(effects,difficulty,text);
    }

    /// <summary>基于已取得表型效果构建可见展示行，避免同一材料重复查询 Core 表型。</summary>
    internal static PhenotypePresentation BuildPhenotypePresentation(IReadOnlyList<PhenotypeEffect>? effects,
        ResearchDifficulty difficulty,GeneticsBrowserText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if(effects==null)
            return new(Array.Empty<PresentationRow>(),Array.Empty<string>(),Array.Empty<VisiblePhenotypeRow>());
        var access=GeneticsVisibility.AccessFor(difficulty);
        if(!access.HasFlag(GeneticInfoAccess.ObservablePhenotype))
            return new(Array.Empty<PresentationRow>(),Array.Empty<string>(),Array.Empty<VisiblePhenotypeRow>());
        var rows=new List<PresentationRow>();
        var tooltip=new List<string>();
        var details=new List<VisiblePhenotypeRow>();
        foreach(var effect in effects
            .Where(effect=>!string.IsNullOrWhiteSpace(effect.EffectId))
            .OrderBy(effect=>effect.EffectId,StringComparer.Ordinal))
        {
            var label=text.EffectName(effect.EffectId);
            if(string.IsNullOrWhiteSpace(label))continue;
            var value=FormatPhenotypeValue(effect,access,text);
            rows.Add(new(label,value));
            details.Add(new(effect.EffectId,label,value));
            tooltip.Add(access.HasFlag(GeneticInfoAccess.PhenotypeValues)
                ?string.Concat(label," ",value)
                :string.Concat(label,"（",value,"）"));
        }
        return new(rows,tooltip,details);
    }

    private static string FormatPhenotypeValue(PhenotypeEffect effect,GeneticInfoAccess access,GeneticsBrowserText text)
    {
        if(effect.Blocked)return text.Text("phenotype.blocked");
        var shortId=GeneticsBrowserText.ShortId(effect.EffectId);
        if(string.Equals(shortId,"continuous_harvest",StringComparison.Ordinal)&&
            effect.NumericValue is double continuous)
            return text.Text(continuous>=1d
                ?"phenotype.continuous_harvest.active"
                :"phenotype.continuous_harvest.inactive");
        if(effect.DiscreteValues.Count>0)
        {
            if(string.Equals(shortId,"flower_color",StringComparison.Ordinal))
                return string.Join(text.Text("tooltip.separator"),
                    effect.DiscreteValues.Select(value=>text.ColorName(value)));
            return string.Join(text.Text("tooltip.separator"),effect.DiscreteValues);
        }
        if(!effect.NumericValue.HasValue)return text.Text("phenotype.value.none");
        double value=effect.NumericValue.Value;
        bool multiplier=MultiplierEffects.Contains(shortId,StringComparer.Ordinal);
        if(!access.HasFlag(GeneticInfoAccess.PhenotypeValues))
        {
            if(multiplier)
            {
                var key=value>1.05?"phenotype.qualitative.elevated":
                    value<0.95?"phenotype.qualitative.reduced":"phenotype.qualitative.normal";
                return text.Text(key);
            }
            var qualitative=value>0.67?"phenotype.qualitative.strong":
                value>0.34?"phenotype.qualitative.medium":
                value>0.01?"phenotype.qualitative.weak":"phenotype.qualitative.none";
            return text.Text(qualitative);
        }
        if(multiplier)
            return text.Format("phenotype.value.multiplier",value.ToString("0.##",CultureInfo.InvariantCulture));
        double percent=Math.Round(value*100,0,MidpointRounding.AwayFromZero);
        return text.Format("phenotype.value.percent",percent.ToString("0",CultureInfo.InvariantCulture));
    }

    private static IReadOnlyList<HostCropSeason>? ResolveSeasons(
        Func<string,IReadOnlyList<HostCropSeason>?> resolver,string speciesId)
    {
        if(resolver==null||string.IsNullOrWhiteSpace(speciesId))return null;
        try{return resolver(speciesId);}
        catch(Exception){return null;}
    }

    internal static IReadOnlyList<CodexEntryData> BuildCodexEntries(GeneticsCatalog? catalog,IGeneticsQuery? query,
        CodexSaveState? state,ResearchDifficulty difficulty,GeneticsBrowserText text,
        Func<string,IReadOnlyList<HostCropSeason>?>? seasonResolver=null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if(catalog==null||!catalog.RulesFrozen||state==null)return Array.Empty<CodexEntryData>();
        var access=GeneticsVisibility.AccessFor(difficulty);
        var entries=new List<CodexEntryData>();
        var schemaById=catalog.Schemas.ToDictionary(schema=>schema.Identity.Id,StringComparer.Ordinal);
        var speciesById=catalog.Species.ToDictionary(species=>species.Id,StringComparer.Ordinal);
        var effectIds=catalog.Effects.Select(effect=>effect.Id).ToHashSet(StringComparer.Ordinal);
        var validSpecies=new Dictionary<(string,string,int),(SpeciesKnowledgeEntry,SpeciesDefinition,GenomeSchema)>();
        var resolveSeasons=seasonResolver??CropSeasonSource.Resolve;
        foreach(var entry in state.Species)
        {
            if(!speciesById.TryGetValue(entry.SpeciesId,out var species))continue;
            if(species.Schema.Id!=entry.SchemaId||species.Schema.Version!=entry.SchemaVersion)continue;
            if(!schemaById.TryGetValue(species.Schema.Id,out var schema)||schema.Identity!=species.Schema)continue;
            validSpecies[(entry.SpeciesId,entry.SchemaId,entry.SchemaVersion)]=(entry,species,schema);
        }
        foreach(var value in validSpecies.Values
            .OrderBy(item=>text.DisplaySpeciesName(item.Item2.Id),StringComparer.Ordinal)
            .ThenBy(item=>item.Item2.Id,StringComparer.Ordinal))
            entries.Add(BuildSpeciesEntry(value.Item1,value.Item2,value.Item3,state,catalog,access,text,
                ResolveSeasons(resolveSeasons,value.Item2.Id)));
        foreach(var entry in state.Traits)
        {
            if(!validSpecies.TryGetValue((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion),out var speciesInfo))
                continue;
            if(!effectIds.Contains(entry.EffectId))continue;
            entries.Add(BuildTraitEntry(entry,speciesInfo.Item2,speciesInfo.Item3,catalog,access,text,
                ResolveSeasons(resolveSeasons,speciesInfo.Item2.Id)));
        }
        foreach(var value in validSpecies.Values)
        {
            var entry=value.Item1;
            if(!access.HasFlag(GeneticInfoAccess.MaterialPloidy))continue;
            if(entry.ObservedPloidies.Count==0)continue;
            entries.Add(BuildPloidyEntry(entry,value.Item2,text));
        }
        if(access.HasFlag(GeneticInfoAccess.ActualAlleles))
        {
            foreach(var entry in state.Alleles)
            {
                if(!validSpecies.TryGetValue((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion),out var speciesInfo))
                    continue;
                var locus=speciesInfo.Item3.Loci.FirstOrDefault(item=>
                    string.Equals(item.Id,entry.LocusId,StringComparison.Ordinal));
                if(locus==null||!locus.Alleles.Any(allele=>
                    string.Equals(allele.Id,entry.AlleleId,StringComparison.Ordinal)))continue;
                entries.Add(BuildAlleleEntry(entry,speciesInfo.Item2,speciesInfo.Item3,locus,access,text));
            }
        }
        if(access.HasFlag(GeneticInfoAccess.ActualGenotype))
        {
            foreach(var entry in state.Genotypes)
            {
                if(!validSpecies.TryGetValue((entry.SpeciesId,entry.SchemaId,entry.SchemaVersion),out var speciesInfo))
                    continue;
                if(entry.Ploidy<=0||string.IsNullOrWhiteSpace(entry.GenotypeKey)||entry.Genes.Count==0)
                    continue;
                entries.Add(BuildGenotypeEntry(entry,speciesInfo.Item2,access,text));
            }
        }
        var order=new Dictionary<CodexEntryKind,int>
        {
            [CodexEntryKind.Species]=0,[CodexEntryKind.Trait]=1,[CodexEntryKind.Ploidy]=2,
            [CodexEntryKind.Allele]=3,[CodexEntryKind.Genotype]=4
        };
        return entries.OrderBy(entry=>order[entry.Kind]).ThenBy(entry=>entry.Title,StringComparer.Ordinal)
            .ThenBy(entry=>entry.Key,StringComparer.Ordinal).ToArray();
    }

    private static CodexEntryData BuildSpeciesEntry(SpeciesKnowledgeEntry entry,SpeciesDefinition species,
        GenomeSchema schema,CodexSaveState state,GeneticsCatalog catalog,GeneticInfoAccess access,
        GeneticsBrowserText text,IReadOnlyList<HostCropSeason>? nativeSeasons)
    {
        var speciesName=text.DisplaySpeciesName(species.Id);
        var statusLabel=text.KnowledgeLevelName(entry.Level);
        var categoryLabel=text.Text("codex.category.species");
        var sections=new List<PresentationSection>();
        var overview=new List<PresentationRow>
        {
            new(text.Text("codex.field.species"),speciesName),
            new(text.Text("codex.field.knowledge"),statusLabel)
        };
        sections.Add(new(text.Text("material.section.overview"),overview));
        var traitRows=state.Traits
            .Where(trait=>trait.SpeciesId==species.Id&&trait.SchemaId==species.Schema.Id&&
                trait.SchemaVersion==species.Schema.Version&&
                catalog.Effects.Any(effect=>effect.Id==trait.EffectId))
            .OrderBy(trait=>trait.EffectId,StringComparer.Ordinal)
            .Select(trait=>new PresentationRow(text.EffectName(trait.EffectId),
                text.EffectCategoryName(trait.EffectId)))
            .ToArray();
        sections.Add(new(text.Text("codex.section.observed-traits"),
            traitRows.Length==0
                ?new[]{new PresentationRow(text.Text("codex.value.none"),string.Empty)}
                :traitRows));
        var resistanceRules=CropResistancePresentation.BuildCodexRuleSection(species,
            CropResistanceRules.OfficialPolicy,access,text,nativeSeasons);
        if(resistanceRules!=null)sections.Add(resistanceRules);
        var cropTraitRules=CropTraitPresentation.BuildCodexRuleSection(schema,access,text);
        if(cropTraitRules!=null)sections.Add(cropTraitRules);
        if(access.HasFlag(GeneticInfoAccess.MaterialPloidy))
        {
            var values=entry.ObservedPloidies.Count==0
                ?text.Text("codex.value.none")
                :string.Join(text.Text("tooltip.separator"),
                    entry.ObservedPloidies.OrderBy(value=>value).Select(text.PloidyText));
            sections.Add(new(text.Text("codex.section.ploidy"),
                new[]{new PresentationRow(text.Text("codex.field.ploidy"),values)}));
        }
        else
        {
            sections.Add(new(text.Text("codex.section.ploidy"),
                new[]{new PresentationRow(text.Text("codex.field.ploidy"),
                    entry.ObservedPloidies.Count==0?text.Text("codex.value.none"):text.Text("codex.state.restricted"))}));
        }
        if(access.HasFlag(GeneticInfoAccess.ChromosomeStructure))
        {
            var rows=schema.Chromosomes.OrderBy(chromosome=>chromosome.Number)
                .Select(chromosome=>new PresentationRow(
                    text.Format("codex.template.chromosome-label",chromosome.Number),
                    text.Format("codex.template.chromosome-length",chromosome.Length)))
                .ToArray();
            sections.Add(new(text.Text("codex.section.chromosomes"),rows));
        }
        if(access.HasFlag(GeneticInfoAccess.SpeciesAlleleReference))
        {
            var dominance=access.HasFlag(GeneticInfoAccess.AlleleDominance);
            var rows=schema.Loci.OrderBy(locus=>locus.Chromosome).ThenBy(locus=>locus.Position)
                .ThenBy(locus=>locus.Id,StringComparer.Ordinal)
                .Select(locus=>new PresentationRow(text.LocusName(locus.Id),
                    string.Join(" / ",locus.Alleles.OrderBy(allele=>allele.Id,StringComparer.Ordinal)
                        .Select(allele=>dominance
                            ?text.Format("codex.template.allele-dominance",allele.Id,allele.Dominance)
                            :allele.Id))))
                .ToArray();
            sections.Add(new(text.Text("codex.section.reference-genes"),rows));
        }
        else
        {
            overview.Add(new(text.Text("codex.field.genetic-reference"),text.Text("codex.state.restricted")));
        }
        var title=speciesName;
        var subtitle=text.Text("codex.entry.species-subtitle");
        return CreateEntry($"species|{entry.SpeciesId}|{entry.SchemaId}|{entry.SchemaVersion}",CodexEntryKind.Species,
            entry.Level,title,subtitle,statusLabel,categoryLabel,sections,text);
    }

    private static CodexEntryData BuildTraitEntry(TraitKnowledgeEntry entry,SpeciesDefinition species,
        GenomeSchema schema,GeneticsCatalog catalog,GeneticInfoAccess access,GeneticsBrowserText text,
        IReadOnlyList<HostCropSeason>? nativeSeasons)
    {
        var speciesName=text.DisplaySpeciesName(species.Id);
        var effectName=text.EffectName(entry.EffectId);
        var statusLabel=text.KnowledgeLevelName(entry.Level);
        var categoryLabel=text.EffectCategoryName(entry.EffectId);
        var sections=new List<PresentationSection>();
        var overview=new List<PresentationRow>
        {
            new(text.Text("codex.field.trait"),effectName),
            new(text.Text("codex.field.species"),speciesName),
            new(text.Text("codex.field.trait-category"),categoryLabel)
        };
        var description=text.EffectDescription(entry.EffectId);
        if(!string.IsNullOrWhiteSpace(description))
            overview.Add(new(text.Text("codex.field.description"),description));
        var rules=catalog.Traits.Where(rule=>rule.EffectId==entry.EffectId&&rule.Schema==schema.Identity&&
            (rule.SpeciesId==null||rule.SpeciesId==species.Id)).ToArray();
        var dosageRules=catalog.DosageTraits.Where(rule=>rule.EffectId==entry.EffectId&&
            rule.Schema==schema.Identity&&(rule.SpeciesId==null||rule.SpeciesId==species.Id)).ToArray();
        if(access.HasFlag(GeneticInfoAccess.TraitConditions))
        {
            var rows=new List<PresentationRow>();
            rows.AddRange(rules.SelectMany(rule=>rule.Conditions.Select(condition=>new PresentationRow(
                text.LocusName(condition.LocusId),
                text.Format("codex.template.trait-condition",condition.AlleleId,condition.Minimum,
                    condition.Maximum.HasValue?condition.Maximum.Value.ToString(CultureInfo.InvariantCulture)
                        :text.Text("codex.value.unbounded"))))));
            rows.AddRange(dosageRules.Select(rule=>new PresentationRow(
                text.LocusName(rule.LocusId),
                text.Format("codex.template.trait-dosage",rule.Mode,
                    rule.Baseline.ToString("0.###",CultureInfo.InvariantCulture),
                    string.Join(text.Text("tooltip.separator"),rule.AlleleValues
                        .OrderBy(pair=>pair.Key,StringComparer.Ordinal)
                        .Select(pair=>string.Concat(pair.Key,"=",
                            pair.Value.ToString("0.###",CultureInfo.InvariantCulture))))))));
            if(rows.Count>0)sections.Add(new(text.Text("codex.section.genetic-basis"),rows.ToArray()));
        }
        else if(rules.Length>0||dosageRules.Length>0)
        {
            overview.Add(new(text.Text("codex.field.genetic-basis"),text.Text("codex.state.restricted")));
        }
        var resistanceRules=CropResistancePresentation.BuildCodexRuleSection(species,
            CropResistanceRules.OfficialPolicy,access,text,nativeSeasons);
        if(resistanceRules!=null)sections.Add(resistanceRules);
        var cropTraitRules=CropTraitPresentation.BuildCodexRuleSection(schema,access,text);
        if(cropTraitRules!=null)sections.Add(cropTraitRules);
        sections.Insert(0,new(text.Text("material.section.overview"),overview));
        var subtitle=text.Format("codex.entry.trait-subtitle",speciesName);
        return CreateEntry($"trait|{entry.SpeciesId}|{entry.SchemaId}|{entry.SchemaVersion}|{entry.EffectId}",
            CodexEntryKind.Trait,entry.Level,effectName,subtitle,statusLabel,categoryLabel,sections,text);
    }

    private static CodexEntryData BuildPloidyEntry(SpeciesKnowledgeEntry entry,SpeciesDefinition species,
        GeneticsBrowserText text)
    {
        var speciesName=text.DisplaySpeciesName(species.Id);
        var statusLabel=text.KnowledgeLevelName(KnowledgeLevel.Observed);
        var categoryLabel=text.Text("codex.category.ploidy");
        var values=string.Join(text.Text("tooltip.separator"),
            entry.ObservedPloidies.OrderBy(value=>value).Select(text.PloidyText));
        var sections=new[]
        {
            new PresentationSection(text.Text("material.section.overview"),new[]
            {
                new PresentationRow(text.Text("codex.field.species"),speciesName),
                new PresentationRow(text.Text("codex.field.ploidy"),values)
            })
        };
        var subtitle=text.Text("codex.entry.ploidy-subtitle");
        return CreateEntry($"ploidy|{entry.SpeciesId}|{entry.SchemaId}|{entry.SchemaVersion}",CodexEntryKind.Ploidy,
            KnowledgeLevel.Observed,speciesName,subtitle,statusLabel,categoryLabel,sections,text);
    }

    private static CodexEntryData BuildAlleleEntry(AlleleKnowledgeEntry entry,SpeciesDefinition species,
        GenomeSchema schema,LocusSpec locus,GeneticInfoAccess access,GeneticsBrowserText text)
    {
        var speciesName=text.DisplaySpeciesName(species.Id);
        var locusName=text.LocusName(entry.LocusId);
        var statusLabel=text.KnowledgeLevelName(entry.Level);
        var categoryLabel=text.Text("codex.category.allele");
        var overview=new List<PresentationRow>
        {
            new(text.Text("codex.field.species"),speciesName),
            new(text.Text("codex.field.locus"),locusName),
            new(text.Text("codex.field.allele"),entry.AlleleId)
        };
        if(access.HasFlag(GeneticInfoAccess.AlleleDominance))
        {
            var dominance=locus.Alleles.FirstOrDefault(allele=>
                string.Equals(allele.Id,entry.AlleleId,StringComparison.Ordinal))?.Dominance;
            if(dominance.HasValue)
                overview.Add(new(text.Text("codex.field.dominance"),
                    dominance.Value.ToString(CultureInfo.InvariantCulture)));
        }
        else
        {
            overview.Add(new(text.Text("codex.field.dominance"),text.Text("codex.state.restricted")));
        }
        var sections=new[]{new PresentationSection(text.Text("material.section.overview"),overview)};
        var title=text.Format("codex.template.allele-title",locusName,entry.AlleleId);
        var subtitle=text.Format("codex.entry.trait-subtitle",speciesName);
        return CreateEntry($"allele|{entry.SpeciesId}|{entry.SchemaId}|{entry.SchemaVersion}|{entry.LocusId}|{entry.AlleleId}",
            CodexEntryKind.Allele,entry.Level,title,subtitle,statusLabel,categoryLabel,sections,text);
    }

    private static CodexEntryData BuildGenotypeEntry(GenotypeKnowledgeEntry entry,SpeciesDefinition species,
        GeneticInfoAccess access,GeneticsBrowserText text)
    {
        var speciesName=text.DisplaySpeciesName(species.Id);
        var statusLabel=text.KnowledgeLevelName(entry.Level);
        var categoryLabel=text.Text("codex.category.genotype");
        var overview=new List<PresentationRow>
        {
            new(text.Text("codex.field.species"),speciesName),
            new(text.Text("codex.field.ploidy"),
                access.HasFlag(GeneticInfoAccess.MaterialPloidy)
                    ?text.PloidyText(entry.Ploidy)
                    :text.Text("codex.state.restricted")),
            new(text.Text("codex.field.genotype"),FormatGenotype(entry.Genes,text)),
            new(text.Text("codex.field.alleles"),FormatAlleleSymbols(entry.Genes))
        };
        var sections=new[]{new PresentationSection(text.Text("material.section.overview"),overview)};
        var title=text.Format("codex.template.genotype-title",speciesName);
        string alleles=FormatAlleleSymbols(entry.Genes);
        var subtitle=string.IsNullOrWhiteSpace(alleles)
            ?text.Text("codex.entry.genotype-subtitle")
            :string.Concat(text.Text("codex.entry.genotype-subtitle")," ",alleles);
        return CreateEntry(
            $"genotype|{entry.SpeciesId}|{entry.SchemaId}|{entry.SchemaVersion}|{entry.GenotypeKey}",
            CodexEntryKind.Genotype,entry.Level,title,subtitle,statusLabel,categoryLabel,sections,text);
    }

    private static string KindLabel(CodexEntryKind kind,GeneticsBrowserText text)=>text.Text(kind switch
    {
        CodexEntryKind.Species=>"codex.kind.species",
        CodexEntryKind.Trait=>"codex.kind.trait",
        CodexEntryKind.Ploidy=>"codex.kind.ploidy",
        CodexEntryKind.Allele=>"codex.kind.allele",
        CodexEntryKind.Genotype=>"codex.kind.genotype",
        _=>"codex.kind.species"
    });

    private static CodexEntryData CreateEntry(string key,CodexEntryKind kind,KnowledgeLevel level,string title,
        string subtitle,string statusLabel,string categoryLabel,IReadOnlyList<PresentationSection> sections,
        GeneticsBrowserText text)
    {
        string kindLabel=KindLabel(kind,text);
        var searchParts=new List<string>{kindLabel,title,subtitle,statusLabel,categoryLabel};
        foreach(var section in sections)
        {
            searchParts.Add(section.Header);
            foreach(var row in section.Rows)
            {
                searchParts.Add(row.Label);
                searchParts.Add(row.Value);
            }
        }
        return new CodexEntryData
        {
            Key=key,
            Kind=kind,
            Level=level,
            KindLabel=kindLabel,
            Title=title,
            Subtitle=subtitle,
            StatusLabel=statusLabel,
            CategoryLabel=categoryLabel,
            Sections=sections,
            SearchText=string.Join("\n",searchParts.Where(part=>!string.IsNullOrWhiteSpace(part)))
        };
    }

    /// <summary>从真实遗传记录提取当前实际基因型基因列表；仅用于已获权限允许的展示或比较，不依赖知识掌握记录。</summary>
    internal static bool TryGetActualGenes(GeneticRecord? record,out IReadOnlyList<GenotypeGeneEntry> genes,
        bool preservePhase=true)
    {
        genes=Array.Empty<GenotypeGeneEntry>();
        var material=record?.Material;
        if(material?.Genes==null||material.Genes.Count==0)return false;
        var list=new List<GenotypeGeneEntry>(material.Genes.Count);
        foreach(var pair in material.Genes.OrderBy(item=>item.Key,StringComparer.Ordinal))
        {
            if(string.IsNullOrWhiteSpace(pair.Key)||pair.Value==null||pair.Value.Count==0)return false;
            if(pair.Value.Any(string.IsNullOrWhiteSpace))return false;
            list.Add(new GenotypeGeneEntry
            {
                LocusId=pair.Key,
                Alleles=preservePhase?pair.Value.ToList():
                    pair.Value.OrderBy(allele=>allele,StringComparer.Ordinal).ToList()
            });
        }
        genes=list.AsReadOnly();
        return genes.Count>0;
    }

    /// <summary>按位点逐行追加当前材料实际基因型；保留实际拷贝数量、顺序、倍性与第三方自定义位点。</summary>
    internal static void AddGenotypeLocusRows(List<PresentationRow> rows,IReadOnlyList<GenotypeGeneEntry> genes,
        GeneticsBrowserText text)
    {
        foreach(var gene in genes.OrderBy(item=>item.LocusId,StringComparer.Ordinal))
            rows.Add(new PresentationRow(text.LocusName(gene.LocusId),string.Join("/",gene.Alleles)));
    }

    internal static string FormatGenotype(IReadOnlyList<GenotypeGeneEntry> genes,GeneticsBrowserText text)=>
        string.Join(text.Text("tooltip.list-separator"),
            genes.OrderBy(gene=>gene.LocusId,StringComparer.Ordinal)
                .Select(gene=>string.Concat(text.LocusName(gene.LocusId),text.Text("tooltip.pair-separator"),
                    string.Join(" / ",gene.Alleles))));

    internal static string FormatAlleleSymbols(IReadOnlyList<GenotypeGeneEntry> genes)=>
        string.Join(" / ",genes.OrderBy(gene=>gene.LocusId,StringComparer.Ordinal)
            .SelectMany(gene=>gene.Alleles).Distinct(StringComparer.Ordinal));
}
