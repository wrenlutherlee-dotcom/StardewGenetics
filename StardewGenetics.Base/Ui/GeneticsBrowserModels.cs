using System.ComponentModel;
using System.Globalization;
using System.Runtime.CompilerServices;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Base;

/// <summary>物种列表条目展示模型；仅保存稳定标识与显示名称。</summary>
internal sealed record GeneticsBrowserSpeciesItem(string Id,string DisplayName);

/// <summary>详情区域中的单行标签与值。</summary>
internal sealed record GeneticsDetailRow(string Label,string Value);

/// <summary>详情区域分组；用于只读展示冻结目录转换后的文本。</summary>
internal sealed record GeneticsDetailSection(string Header,IReadOnlyList<GeneticsDetailRow> Rows);

/// <summary>
/// 遗传资源浏览器视图模型；由正式冻结目录转换而来，仅用于只读展示与选择状态，
/// 不持有或修改遗传材料、权威事务或第二份遗传资源定义。
/// </summary>
internal sealed class GeneticsBrowserViewModel : INotifyPropertyChanged
{
    private readonly IReadOnlyDictionary<string,IReadOnlyList<GeneticsDetailSection>> detailsById;
    private GeneticsBrowserSpeciesItem? selectedSpecies;
    private IReadOnlyList<GeneticsDetailSection> selectedSections=Array.Empty<GeneticsDetailSection>();

    private GeneticsBrowserViewModel(
        GeneticsBrowserText text,
        string? ruleFingerprint,
        IReadOnlyList<GeneticsBrowserSpeciesItem> species,
        IReadOnlyDictionary<string,IReadOnlyList<GeneticsDetailSection>> detailsById)
    {
        this.detailsById=detailsById;
        Title=text.Text("browser.title");
        Subtitle=text.Text("browser.subtitle");
        EmptyMessage=text.Text("browser.empty");
        SpeciesHeader=text.Format("browser.species-header",species.Count);
        RuleFingerprint=ruleFingerprint;
        FingerprintText=string.IsNullOrWhiteSpace(ruleFingerprint)
            ?text.Text("browser.value.none")
            :text.Format("browser.template.fingerprint",ruleFingerprint);
        Species=species;
        HasSpecies=species.Count>0;
        IsEmpty=!HasSpecies;
        if(HasSpecies)
        {
            selectedSpecies=species[0];
            selectedSections=ResolveSections(selectedSpecies.Id);
        }
    }

    /// <summary>属性变化通知；选择物种时通知名称、标识与详情区域。</summary>
    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>界面标题。</summary>
    public string Title {get;}
    /// <summary>界面说明。</summary>
    public string Subtitle {get;}
    /// <summary>空目录提示。</summary>
    public string EmptyMessage {get;}
    /// <summary>物种列表标题，包含物种数量。</summary>
    public string SpeciesHeader {get;}
    /// <summary>冻结规则指纹展示文本。</summary>
    public string FingerprintText {get;}
    /// <summary>冻结规则指纹原始值；仅来自正式目录快照。</summary>
    public string? RuleFingerprint {get;}
    /// <summary>已注册物种列表。</summary>
    public IReadOnlyList<GeneticsBrowserSpeciesItem> Species {get;}
    /// <summary>目录是否存在物种。</summary>
    public bool HasSpecies {get;}
    /// <summary>目录是否为空。</summary>
    public bool IsEmpty {get;}
    /// <summary>当前选中物种的展示名称。</summary>
    public string SelectedSpeciesName=>selectedSpecies?.DisplayName??string.Empty;
    /// <summary>当前选中物种的正式标识。</summary>
    public string SelectedSpeciesId=>selectedSpecies?.Id??string.Empty;
    /// <summary>当前选中物种的详情区域。</summary>
    public IReadOnlyList<GeneticsDetailSection> SelectedSections=>selectedSections;

    /// <summary>选择指定标识的物种并更新详情；未知标识保持不变并返回 false。</summary>
    public bool SelectSpecies(string? speciesId)
    {
        if(string.IsNullOrWhiteSpace(speciesId)||!HasSpecies)return false;
        if(selectedSpecies!=null&&string.Equals(selectedSpecies.Id,speciesId,StringComparison.Ordinal))
            return true;
        var match=Species.FirstOrDefault(item=>string.Equals(item.Id,speciesId,StringComparison.Ordinal));
        if(match==null)return false;
        selectedSpecies=match;
        selectedSections=ResolveSections(match.Id);
        OnPropertyChanged(nameof(SelectedSpeciesName));
        OnPropertyChanged(nameof(SelectedSpeciesId));
        OnPropertyChanged(nameof(SelectedSections));
        return true;
    }

    /// <summary>从冻结的正式查询目录构建只读展示模型与初始选择状态。</summary>
    internal static GeneticsBrowserViewModel FromCatalog(GeneticsCatalog catalog,GeneticsBrowserText text)
    {
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentNullException.ThrowIfNull(text);
        var species=catalog.Species
            .OrderBy(item=>item.Id,StringComparer.Ordinal)
            .Select(item=>new GeneticsBrowserSpeciesItem(item.Id,text.SpeciesName(item.Id)))
            .ToArray();
        var details=new Dictionary<string,IReadOnlyList<GeneticsDetailSection>>(StringComparer.Ordinal);
        foreach(var definition in catalog.Species)
            details[definition.Id]=BuildDetails(catalog,definition,text);
        return new GeneticsBrowserViewModel(text,catalog.EffectiveRuleFingerprint,species,details);
    }

    private IReadOnlyList<GeneticsDetailSection> ResolveSections(string speciesId)=>
        detailsById.TryGetValue(speciesId,out var sections)?sections:Array.Empty<GeneticsDetailSection>();

    private static IReadOnlyList<GeneticsDetailSection> BuildDetails(
        GeneticsCatalog catalog,SpeciesDefinition species,GeneticsBrowserText text)
    {
        var none=text.Text("browser.value.none");
        var sections=new List<GeneticsDetailSection>();
        var overview=new List<GeneticsDetailRow>
        {
            new(text.Text("browser.field.species-id"),species.Id),
            new(text.Text("browser.field.schema"),text.Format("browser.template.schema",species.Schema.Id,species.Schema.Version)),
            new(text.Text("browser.field.initial-ploidy"),species.InitialPloidy.ToString(CultureInfo.InvariantCulture)),
            new(text.Text("browser.field.initial-genes"),FormatGenotype(species,text,none))
        };
        sections.Add(new(text.Text("browser.section.overview"),overview));

        var schema=catalog.Schemas.FirstOrDefault(item=>item.Identity==species.Schema);
        var chromosomes=schema?.Chromosomes
            .OrderBy(item=>item.Number)
            .Select(item=>new GeneticsDetailRow(
                text.Format("browser.template.chromosome-label",item.Number),
                text.Format("browser.template.chromosome",item.Length)))
            .ToArray()??Array.Empty<GeneticsDetailRow>();
        sections.Add(new(
            text.Text("browser.section.chromosomes"),
            chromosomes.Length==0?new[]{new GeneticsDetailRow(none,string.Empty)}:chromosomes));

        var loci=schema?.Loci
            .OrderBy(item=>item.Chromosome)
            .ThenBy(item=>item.Position)
            .ThenBy(item=>item.Id,StringComparer.Ordinal)
            .Select(item=>new GeneticsDetailRow(
                text.Format("browser.template.locus-label",item.Id),
                text.Format("browser.template.locus",item.Chromosome,item.Position,FormatAlleles(item.Alleles,text,none))))
            .ToArray()??Array.Empty<GeneticsDetailRow>();
        sections.Add(new(
            text.Text("browser.section.loci"),
            loci.Length==0?new[]{new GeneticsDetailRow(none,string.Empty)}:loci));

        var bindings=catalog.Bindings
            .Where(item=>string.Equals(item.SpeciesId,species.Id,StringComparison.Ordinal))
            .OrderBy(item=>item.AdapterId,StringComparer.Ordinal)
            .ThenBy(item=>item.ObjectId,StringComparer.Ordinal)
            .ThenBy(item=>item.Role,StringComparer.Ordinal)
            .Select(item=>new GeneticsDetailRow(
                text.Format("browser.template.binding-label",item.AdapterId,item.Role),
                string.IsNullOrWhiteSpace(item.CarrierDefinitionId)
                    ?text.Format("browser.template.binding-value",item.ObjectId)
                    :text.Format("browser.template.binding-carrier",item.ObjectId,item.CarrierDefinitionId)))
            .ToArray();
        sections.Add(new(
            text.Text("browser.section.bindings"),
            bindings.Length==0?new[]{new GeneticsDetailRow(none,string.Empty)}:bindings));

        var traits=catalog.Traits
            .Where(item=>item.Schema==species.Schema&&(item.SpeciesId==null||string.Equals(item.SpeciesId,species.Id,StringComparison.Ordinal)))
            .OrderBy(item=>item.Id,StringComparer.Ordinal)
            .ToArray();
        if(traits.Length>0)
        {
            var rows=traits.Select(item=>
            {
                var value=item.NumericValue.HasValue
                    ?item.NumericValue.Value.ToString("0.###",CultureInfo.InvariantCulture)
                    :item.DiscreteValue??none;
                var conditions=item.Conditions.Count==0
                    ?none
                    :string.Join("; ",item.Conditions
                        .OrderBy(condition=>condition.LocusId,StringComparer.Ordinal)
                        .ThenBy(condition=>condition.AlleleId,StringComparer.Ordinal)
                        .Select(condition=>text.Format("browser.template.trait-condition",
                            condition.LocusId,condition.AlleleId,condition.Minimum,condition.Maximum)));
                return new GeneticsDetailRow(
                    item.Id,
                    text.Format("browser.template.trait",item.EffectId,item.Priority,value,conditions));
            }).ToArray();
            sections.Add(new(text.Text("browser.section.traits"),rows));

            var effectIds=traits.Select(item=>item.EffectId)
                .Where(id=>!string.IsNullOrWhiteSpace(id))
                .ToHashSet(StringComparer.Ordinal);
            var effects=catalog.Effects
                .Where(item=>effectIds.Contains(item.Id))
                .OrderBy(item=>item.Id,StringComparer.Ordinal)
                .Select(item=>new GeneticsDetailRow(
                    item.Id,
                    text.Format("browser.template.effect",
                        item.Aggregation,
                        item.Minimum.HasValue?item.Minimum.Value.ToString(CultureInfo.InvariantCulture):text.Text("browser.value.unbounded"),
                        item.Maximum.HasValue?item.Maximum.Value.ToString(CultureInfo.InvariantCulture):text.Text("browser.value.unbounded"))))
                .ToArray();
            if(effects.Length>0)
                sections.Add(new(text.Text("browser.section.effects"),effects));
        }

        var reproduction=catalog.ReproductionRules
            .Where(item=>string.Equals(item.SpeciesId,species.Id,StringComparison.Ordinal))
            .OrderBy(item=>item.Id,StringComparer.Ordinal)
            .Select(item=>new GeneticsDetailRow(
                item.Id,
                text.Format("browser.template.reproduction",
                    item.Mode,
                    item.Transfer,
                    item.CompatibleSpecies.Count==0
                        ?none
                        :string.Join(", ",item.CompatibleSpecies.OrderBy(id=>id,StringComparer.Ordinal)))))
            .ToArray();
        if(reproduction.Length>0)
            sections.Add(new(text.Text("browser.section.reproduction"),reproduction));

        var development=catalog.DevelopmentRules
            .Where(item=>string.Equals(item.SpeciesId,species.Id,StringComparison.Ordinal))
            .OrderBy(item=>item.SpeciesId,StringComparer.Ordinal)
            .Select(item=>new GeneticsDetailRow(
                item.SpeciesId,
                text.Format("browser.template.development",
                    item.MinViablePloidy,item.MaxViablePloidy,
                    item.MinFertilePloidy,item.MaxFertilePloidy,
                    item.MaxMissingChromosomes,item.MaxExtraChromosomes)))
            .ToArray();
        if(development.Length>0)
            sections.Add(new(text.Text("browser.section.development"),development));

        return sections;
    }

    private static string FormatGenotype(SpeciesDefinition species,GeneticsBrowserText text,string none)
    {
        if(species.InitialGenes.Count==0)return none;
        return string.Join(", ",species.InitialGenes
            .OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>string.IsNullOrEmpty(pair.Key)
                ?none
                :string.Concat(pair.Key,": ",pair.Value.Count==0?none:string.Join(" / ",pair.Value))));
    }

    private static string FormatAlleles(IReadOnlyList<AlleleSpec> alleles,GeneticsBrowserText text,string none)
    {
        if(alleles.Count==0)return none;
        return string.Join(", ",alleles
            .OrderBy(item=>item.Id,StringComparer.Ordinal)
            .Select(item=>text.Format("browser.template.allele",item.Id,item.Dominance)));
    }

    private void OnPropertyChanged([CallerMemberName] string? propertyName=null)=>
        PropertyChanged?.Invoke(this,new PropertyChangedEventArgs(propertyName));
}
