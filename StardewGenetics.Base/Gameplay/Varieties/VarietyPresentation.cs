using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>按 (物种 ID, 规范基因型键) 查找已登记品种的稳定索引委托；运行期由品种控制器 O(1) 索引提供。</summary>
internal delegate VarietyRecord? VarietyGenotypeLookup(string speciesId,string genotypeKey);

/// <summary>材料界面使用的品种展示状态；当前难度隐藏实际基因型时绝不返回匹配名称，避免成为基因型探测入口。</summary>
internal sealed record MaterialVarietyPresentation(bool Allowed,bool GenotypeKnown,string? VarietyName);

/// <summary>品种详情展示结果；无合法材料或定义缺失时 Available=false 并给出不可用说明。</summary>
internal sealed record VarietyDetailView(bool Available,string Note,IReadOnlyList<PresentationSection> Sections)
{
    internal static VarietyDetailView Unavailable(string note,IReadOnlyList<PresentationSection> sections)=>
        new(false,note,sections);
}

/// <summary>
/// 品种展示与可见性适配：复用统一科研难度权限与 CodexPresentation 的表型/用途评价过滤规则，
/// 品种匹配仅在当前难度允许实际基因型/等位基因时返回名称；材料数据缺失单独标记为未知。
/// </summary>
internal static class VarietyPresentation
{
    internal static string FormatRegisteredDay(int day,GeneticsBrowserText text)=>
        text.Format("variety.date.value",day.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>材料详情/品种面板统一状态文本：受限、未知、已登记名称或未登记。</summary>
    internal static string MaterialStatusText(MaterialVarietyPresentation? variety,GeneticsBrowserText text)
    {
        if(variety==null)return string.Empty;
        if(!variety.Allowed)return text.Text("codex.state.restricted");
        if(!variety.GenotypeKnown)return text.Text("codex.state.unknown");
        if(!string.IsNullOrWhiteSpace(variety.VarietyName))
            return text.Format("variety.status.matched",variety.VarietyName!);
        return text.Text("variety.state.unregistered");
    }

    /// <summary>
    /// 解析材料可展示的品种信息：
    /// 1) 当前难度不允许实际基因型/等位基因时始终隐藏匹配；
    /// 2) 遗传数据有效但缺失时仅返回未知状态，不透露是否已登记；
    /// 3) 使用材料真实规范化基因型查询品种稳定身份索引并返回名称，不依赖 Mastered 检测记录。
    /// </summary>
    internal static MaterialVarietyPresentation ForMaterial(string? materialId,GeneticRecord? record,
        CodexSaveState? codexState,GeneticsCatalog? catalog,IGeneticsQuery? query,ResearchDifficulty difficulty,
        VarietyGenotypeLookup? lookup)
    {
        _=materialId;
        _=codexState;
        if(!GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualGenotype)||
            !GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualAlleles))
            return new MaterialVarietyPresentation(false,false,null);
        if(record?.Material==null||catalog==null||!catalog.RulesFrozen||query==null)
            return new MaterialVarietyPresentation(true,false,null);
        if(!TryGetValidatedSpeciesSchema(record,catalog,query,out var species,out var schema)||
            species==null||schema==null)
            return new MaterialVarietyPresentation(true,false,null);
        if(!VarietyGenotypeIdentity.TryCreate(record,schema,out var genotypeKey)||
            string.IsNullOrWhiteSpace(genotypeKey))
            return new MaterialVarietyPresentation(true,false,null);
        string? varietyName=lookup?.Invoke(record.Material.Identity.SpeciesId,genotypeKey!)?.Name;
        return new MaterialVarietyPresentation(true,true,varietyName);
    }

    /// <summary>
    /// 登记前可见性门禁：保持既有“已掌握完整基因型”登记条件，并要求当前难度允许实际基因型/等位基因；
    /// 在查询任何已有登记/Duplicate 状态之前调用，避免通过登记成功/重复差异探测隐藏品种身份。
    /// </summary>
    internal static VarietyMutationStatus? RegistrationVisibilityFailure(GeneticRecord? record,
        CodexSaveState? codexState,GeneticsCatalog? catalog,IGeneticsQuery? query,ResearchDifficulty difficulty)
    {
        if(catalog==null||!catalog.RulesFrozen||query==null)return VarietyMutationStatus.Unavailable;
        if(!GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualGenotype)||
            !GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualAlleles))
            return VarietyMutationStatus.GenotypeNotVisible;
        if(record?.Material==null||
            !TryGetValidatedSpeciesSchema(record,catalog,query,out var species,out var schema)||
            species==null||schema==null)
            return VarietyMutationStatus.GenotypeNotVisible;
        var signature=GenotypeSignature.Compute(record,schema);
        if(string.IsNullOrWhiteSpace(signature))return VarietyMutationStatus.GenotypeNotVisible;
        var known=FindKnownGenotype(codexState,record.Material.Identity.SpeciesId,
            record.Material.Identity.Schema,signature);
        if(known!=null)return null;
        return GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualGenotype)&&
            GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualAlleles)
                ?VarietyMutationStatus.GenotypeNotKnown
                :VarietyMutationStatus.GenotypeNotVisible;
    }

    /// <summary>育种预测结果（仅在按预测策略允许展示基因型的难度调用）匹配已登记品种名称。</summary>
    internal static string? ResolvePredictionName(GeneticRecord? record,GeneticsCatalog? catalog,
        IGeneticsQuery? query,ResearchDifficulty difficulty,VarietyGenotypeLookup? lookup)
    {
        if(lookup==null||record?.Material==null||catalog==null||!catalog.RulesFrozen||query==null)
            return null;
        if(!GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualGenotype)||
            !GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualAlleles)||
            !GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ExactOffspringPrediction))
            return null;
        if(record.Material.Kind!=GeneticMaterialKind.Individual)
            return null;
        if(!TryGetValidatedSpeciesSchema(record,catalog,query,out var species,out var schema)||
            species==null||schema==null||species.Schema!=schema.Identity)
            return null;
        if(!VarietyGenotypeIdentity.TryCreate(record,schema,out var genotypeKey)||
            string.IsNullOrWhiteSpace(genotypeKey))
            return null;
        return lookup(record.Material.Identity.SpeciesId,genotypeKey!)?.Name;
    }

    /// <summary>为已登记品种构建可见性过滤后的详情；优先复用合法材料查询提供的真实遗传记录。</summary>
    internal static VarietyDetailView BuildDetail(VarietyRecord variety,HostMaterialEntityLookup? materialLookup,
        string? itemId,string? category,GeneticsCatalog? catalog,IGeneticsQuery? query,CodexSaveState? codexState,
        ResearchDifficulty difficulty,GeneticsBrowserText text,EvaluationService? evaluationService,
        EvaluationRuleSet? ruleSet,EvaluationAuthority authority,string saveScopeId,
        IReadOnlyDictionary<string,TastingEffectRange>? effectRanges=null,int evaluationDisplayDecimals=1,
        IReadOnlyList<HostCropSeason>? nativeSeasons=null)
    {
        ArgumentNullException.ThrowIfNull(variety);
        ArgumentNullException.ThrowIfNull(text);
        var overview=new List<PresentationRow>
        {
            new(text.Text("variety.field.name"),variety.Name),
            new(text.Text("variety.field.registered"),FormatRegisteredDay(variety.RegisteredDay,text)),
            new(text.Text("material.field.species"),text.DisplaySpeciesName(variety.SpeciesId))
        };
        var sections=new List<PresentationSection>
        {
            new(text.Text("variety.section.overview"),overview)
        };
        var record=materialLookup?.Material?.Record;
        var material=record?.Material;
        if(materialLookup==null||!materialLookup.Resolved||material==null||record==null)
            return VarietyDetailView.Unavailable(text.Text("variety.detail.unavailable.material"),sections);
        if(catalog==null||!catalog.RulesFrozen||query==null)
            return VarietyDetailView.Unavailable(text.Text("variety.detail.unavailable.content"),sections);
        if(!TryGetValidatedSpeciesSchema(record,catalog,query,out var species,out var schema)||
            species==null||schema==null||species.Schema!=schema.Identity||
            !string.Equals(species.Id,variety.SpeciesId,StringComparison.Ordinal))
            return VarietyDetailView.Unavailable(text.Text("variety.detail.unavailable.content"),sections);
        if(!VarietyGenotypeIdentity.TryCreate(record,schema,out var genotypeKey)||
            !string.Equals(genotypeKey,variety.GenotypeKey,StringComparison.Ordinal))
            return VarietyDetailView.Unavailable(text.Text("variety.detail.unavailable.mismatch"),sections);
        // 当前难度隐藏基因型或数据无效时，不与“无合法材料”产生可观察差异，避免以详情可用性探测材料是否匹配品种。
        var visibility=ForMaterial(materialLookup.MaterialId,record,codexState,catalog,query,difficulty,null);
        if(!visibility.Allowed||!visibility.GenotypeKnown)
            return VarietyDetailView.Unavailable(text.Text("variety.detail.unavailable.material"),sections);

        sections.Add(BuildStructureSection(variety,record,material,schema,difficulty,text));

        IReadOnlyList<PhenotypeEffect>? effects=null;
        try{effects=query.EvaluatePhenotype(record);}
        catch(Exception){effects=null;}
        var phenotype=effects!=null
            ?CodexPresentation.BuildPhenotypePresentation(effects,difficulty,text)
            :new CodexPresentation.PhenotypePresentation(Array.Empty<PresentationRow>(),
                Array.Empty<string>(),Array.Empty<CodexPresentation.VisiblePhenotypeRow>());
        var phenotypeRows=new List<PresentationRow>();
        if(effects==null)
        {
            phenotypeRows.Add(new(text.Text("material.field.traits"),
                text.Text("variety.detail.unavailable.phenotype")));
        }
        else
        {
            foreach(var row in phenotype.Details)
            {
                if(IsStabilityOrMarketEffect(row.EffectId))continue;
                phenotypeRows.Add(new(row.Label,row.Value));
            }
            if(phenotypeRows.Count==0)
                phenotypeRows.Add(new(text.Text("material.field.traits"),text.Text("material.value.no-phenotype")));
        }
        sections.Add(new(text.Text("material.section.phenotype"),phenotypeRows));
        var resolvedSeasons=nativeSeasons??CropSeasonSource.Resolve(species.Id);
        sections.AddRange(CropResistancePresentation.BuildMaterialSections(record,schema,species,catalog,
            effects,difficulty,text,resolvedSeasons));
        sections.AddRange(CropTraitPresentation.BuildMaterialSections(record,schema,species,catalog,
            effects,difficulty,text,CropTraitSource.Resolve(species.Id)));

        var specialRows=new List<PresentationRow>();
        AddHighlightRow(specialRows,phenotype.Details,"genetic_stability",text);
        AddHighlightRow(specialRows,phenotype.Details,"market_value_multiplier",text);
        specialRows.Add(new(text.Text("variety.field.market-value-note"),
            text.Text("variety.detail.market-value-note")));
        sections.Add(new(text.Text("variety.section.stability-value"),specialRows));

        sections.Add(BuildEvaluationSection(variety,species,schema,difficulty,effects,record,catalog,itemId,category,
            text,evaluationService,ruleSet,authority,saveScopeId,effectRanges,evaluationDisplayDecimals));
        return new VarietyDetailView(true,string.Empty,sections.AsReadOnly());
    }

    private static PresentationSection BuildStructureSection(VarietyRecord variety,GeneticRecord record,
        GeneticMaterial material,GenomeSchema schema,ResearchDifficulty difficulty,GeneticsBrowserText text)
    {
        _=variety;
        var rows=new List<PresentationRow>();
        if(GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ChromosomeStructure))
        {
            foreach(var chromosome in schema.Chromosomes.OrderBy(item=>item.Number))
            {
                rows.Add(new PresentationRow(
                    text.Format("codex.template.chromosome-label",chromosome.Number),
                    text.Format("codex.template.chromosome-length",chromosome.Length)));
            }
        }
        else
        {
            rows.Add(new PresentationRow(text.Text("variety.field.chromosomes"),
                text.Text("codex.state.restricted")));
        }
        rows.Add(new PresentationRow(text.Text("material.field.ploidy"),
            GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.MaterialPloidy)
                ?text.PloidyText(material.Ploidy)
                :text.Text("codex.state.restricted")));
        bool genotypeAllowed=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualGenotype);
        bool allelesAllowed=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualAlleles);
        bool actualGenesAvailable=CodexPresentation.TryGetActualGenes(record,out var actualGenes,
            GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ChromosomeStructure));
        if(!genotypeAllowed||!allelesAllowed)
            rows.Add(new PresentationRow(text.Text("material.field.genotype"),text.Text("codex.state.restricted")));
        else if(!actualGenesAvailable)
            rows.Add(new PresentationRow(text.Text("material.field.genotype"),text.Text("codex.state.unknown")));
        else
            CodexPresentation.AddGenotypeLocusRows(rows,actualGenes,text);
        return new PresentationSection(text.Text("variety.section.structure"),rows);
    }

    private static PresentationSection BuildEvaluationSection(VarietyRecord variety,SpeciesDefinition species,
        GenomeSchema schema,ResearchDifficulty difficulty,IReadOnlyList<PhenotypeEffect>? effects,
        GeneticRecord record,GeneticsCatalog catalog,string? itemId,
        string? category,GeneticsBrowserText text,EvaluationService? evaluationService,EvaluationRuleSet? ruleSet,
        EvaluationAuthority authority,string saveScopeId,
        IReadOnlyDictionary<string,TastingEffectRange>? effectRanges,int displayDecimals)
    {
        var rows=new List<PresentationRow>();
        bool appended=false;
        if(effects!=null&&evaluationService!=null&&ruleSet!=null&&ruleSet.IsTrusted)
        {
            try
            {
                var phenotypeInput=EvaluationPhenotypeAdapter.FromCore(effects,record,catalog);
                if(phenotypeInput.Status==EvaluationInputStatus.Trusted)
                {
                    var subject=EvaluationSubjectFactory.RawMaterial(species.Id,itemId,category);
                    var items=UseEvaluationPresenter.EvaluateAll(evaluationService,ruleSet,subject,phenotypeInput,
                        authority,displayDecimals,string.IsNullOrWhiteSpace(saveScopeId)?"default":saveScopeId,
                        true,null,difficulty,text,effectRanges);
                    var built=UseEvaluationText.BuildMaterialRows(items,text,subject.Category);
                    if(built.Count>0)
                    {
                        rows.AddRange(built);
                        appended=true;
                    }
                }
            }
            catch(Exception)
            {
                appended=false;
            }
        }
        if(!appended)
            rows.Add(new PresentationRow(text.Text("material.section.evaluation"),
                text.Text("variety.evaluation.unavailable")));
        return new PresentationSection(text.Text("material.section.evaluation"),rows);
    }

    private static void AddHighlightRow(List<PresentationRow> rows,
        IReadOnlyList<CodexPresentation.VisiblePhenotypeRow> details,string shortEffectId,GeneticsBrowserText text)
    {
        var match=details.FirstOrDefault(row=>
            string.Equals(GeneticsBrowserText.ShortId(row.EffectId),shortEffectId,StringComparison.Ordinal));
        rows.Add(new PresentationRow(text.EffectName(shortEffectId),
            string.IsNullOrWhiteSpace(match?.Value)?text.Text("variety.value.not-expressed"):match!.Value));
    }

    private static bool IsStabilityOrMarketEffect(string? effectId)
    {
        string shortId=GeneticsBrowserText.ShortId(effectId);
        return string.Equals(shortId,"genetic_stability",StringComparison.Ordinal)||
            string.Equals(shortId,"market_value_multiplier",StringComparison.Ordinal);
    }

    internal static GenotypeKnowledgeEntry? FindKnownGenotype(CodexSaveState? state,string speciesId,
        SchemaReference schema,string genotypeSignature)
    {
        if(state==null||state.Genotypes==null||string.IsNullOrWhiteSpace(genotypeSignature))return null;
        return state.Genotypes.FirstOrDefault(item=>item!=null&&item.Level==KnowledgeLevel.Mastered&&
            string.Equals(item.SpeciesId,speciesId,StringComparison.Ordinal)&&
            string.Equals(item.SchemaId,schema.Id,StringComparison.Ordinal)&&
            item.SchemaVersion==schema.Version&&
            string.Equals(item.GenotypeKey,genotypeSignature,StringComparison.Ordinal));
    }

    private static bool TryGetValidatedSpeciesSchema(GeneticRecord record,GeneticsCatalog catalog,
        IGeneticsQuery query,out SpeciesDefinition? species,out GenomeSchema? schema)
    {
        species=null;
        schema=null;
        var genetic=record?.Material;
        if(genetic?.Identity==null)return false;
        species=catalog.Species.FirstOrDefault(item=>item!=null&&
            string.Equals(item.Id,genetic.Identity.SpeciesId,StringComparison.Ordinal));
        if(species==null||species.Schema!=genetic.Identity.Schema)return false;
        schema=catalog.Schemas.FirstOrDefault(item=>item!=null&&item.Identity==genetic.Identity.Schema);
        if(schema==null||schema.Identity!=species.Schema)return false;
        try
        {
            if(query.Validate(record!).Count!=0)return false;
        }
        catch(Exception)
        {
            return false;
        }
        return true;
    }
}
