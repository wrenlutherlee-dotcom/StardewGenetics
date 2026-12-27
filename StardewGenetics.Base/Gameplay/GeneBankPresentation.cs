using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>种质库分组方式；分组键仅由当前可见字段构成。</summary>
internal enum GeneBankGroupMode
{
    Species,
    VisiblePhenotype,
    Genotype
}

internal sealed record GeneBankVisibleTrait(string EffectId,string Label,string Value);

/// <summary>按当前难度与可见性投影生成的遗传检索词条；仅保存可见位点/等位基因。</summary>
internal sealed record GeneBankGeneSearchEntry(string LocusId,string LocusName,IReadOnlyList<string> Alleles);

internal sealed record GeneBankComparisonRow(string Label,IReadOnlyList<string> Values)
{
    public string ValuesText=>string.Join(" | ",Values);
}

/// <summary>种质库记录的统一可见性过滤视图；不保存未掌握或被难度隐藏的遗传字段。</summary>
internal sealed class GeneBankRecordView
{
    internal string RecordId {get;init;}="";
    internal string MaterialId {get;init;}="";
    internal string ItemName {get;init;}="";
    internal int Quantity {get;init;}
    internal int Quality {get;init;}
    internal string QualityLabel {get;init;}="";
    internal bool Protected {get;init;}
    internal string SpeciesId {get;init;}="";
    internal string SpeciesName {get;init;}="";
    internal string RoleLabel {get;init;}="";
    internal KnowledgeLevel Knowledge {get;init;}
    internal string KnowledgeLabel {get;init;}="";
    internal IReadOnlyList<GeneBankVisibleTrait> VisibleTraits {get;init;}=Array.Empty<GeneBankVisibleTrait>();
    internal bool PloidyVisible {get;init;}
    internal int? VisiblePloidy {get;init;}
    internal string VisiblePloidyText {get;init;}="";
    internal bool GenotypeAllowed {get;init;}
    internal bool GenotypeVisible {get;init;}
    internal string? VisibleGenotypeKey {get;init;}
    internal string VisibleGenotypeText {get;init;}="";
    internal string VisibleAlleleText {get;init;}="";
    internal bool LineageAllowed {get;init;}
    internal string VisibleLineageKey {get;init;}="";
    internal string VisibleLineageText {get;init;}="";
    internal int? VisibleGeneration {get;init;}
    internal string VisibleGenerationText {get;init;}="";
    internal string PhenotypeSignature {get;init;}="";
    internal string? VisibleVarietyName {get;init;}
    internal string SearchText {get;init;}="";
    internal IReadOnlyList<GeneBankGeneSearchEntry> GeneSearch {get;init;}=
        Array.Empty<GeneBankGeneSearchEntry>();
    internal bool IsCarrier {get;init;}
    internal string CarrierSummary {get;init;}="";
    internal IReadOnlyDictionary<string,UseEvaluationItem> UseEvaluations {get;init;}=
        new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal);
    /// <summary>按需评价使用的可信主体元数据；仅对可评价个人材料填充表型输入。</summary>
    internal string? EvaluationItemId {get;init;}
    internal string? EvaluationCategory {get;init;}
    internal EvaluationPhenotypeInput? EvaluationPhenotype {get;init;}
    internal MaterialDetailViewModel Detail {get;init;}=new("","","","",Array.Empty<PresentationSection>(),"");
}

/// <summary>从权威只读记录构建可见性过滤后的种质库展示模型；与图鉴展示共用同一规则。</summary>
internal static class GeneBankPresentation
{
    internal static string QualityLabel(int quality,GeneticsBrowserText text)=>quality switch
    {
        1=>text.Text("bank.quality.silver"),
        2=>text.Text("bank.quality.gold"),
        4=>text.Text("bank.quality.iridium"),
        _=>text.Text("bank.quality.normal")
    };

    internal static string ProtectionLabel(bool protectedFlag,GeneticsBrowserText text)=>
        text.Text(protectedFlag?"bank.protected.yes":"bank.protected.no");

    internal static IReadOnlyList<GeneBankRecordView> BuildRecords(
        IReadOnlyList<HostGeneBankRecord>? records,GeneticsCatalog? catalog,IGeneticsQuery? query,
        CodexSaveState? state,ResearchDifficulty difficulty,GeneticsBrowserText text,
        IReadOnlyList<HostGeneBankCarrierEntry>? carrierEntries=null,
        EvaluationService? evaluationService=null,EvaluationRuleSet? ruleSet=null,
        EvaluationAuthority authority=EvaluationAuthority.HostAuthoritative,string saveScopeId="default",
        IReadOnlyDictionary<string,TastingEffectRange>? effectRanges=null,int evaluationDisplayDecimals=1,
        Func<string,string?>? categoryResolver=null,VarietyGenotypeLookup? varietyLookup=null,
        Func<string,IReadOnlyList<HostCropSeason>?>? seasonResolver=null)
    {
        ArgumentNullException.ThrowIfNull(text);
        if(records==null||records.Count==0)return Array.Empty<GeneBankRecordView>();
        var carriers=new Dictionary<string,HostGeneBankCarrierEntry>(StringComparer.Ordinal);
        if(carrierEntries!=null)
            foreach(var entry in carrierEntries)
                if(entry!=null&&!string.IsNullOrWhiteSpace(entry.RecordId))carriers.TryAdd(entry.RecordId,entry);
        var result=new List<GeneBankRecordView>(records.Count);
        foreach(var record in records)
        {
            if(record==null||string.IsNullOrWhiteSpace(record.RecordId))continue;
            result.Add(record.IsCarrier
                ?BuildCarrierOne(record,carriers.GetValueOrDefault(record.RecordId),text)
                :BuildOne(record,catalog,query,state,difficulty,text,evaluationService,ruleSet,authority,
                    saveScopeId,effectRanges,evaluationDisplayDecimals,categoryResolver,varietyLookup,
                    seasonResolver));
        }
        return result.AsReadOnly();
    }

    private static GeneBankRecordView BuildCarrierOne(HostGeneBankRecord record,
        HostGeneBankCarrierEntry? carrier,GeneticsBrowserText text)
    {
        string itemName=string.IsNullOrWhiteSpace(record.DisplayName)
            ?text.Text("bank.carrier.role")
            :record.DisplayName;
        string speciesId=carrier?.SpeciesId??record.Lookup?.SpeciesId??string.Empty;
        string speciesName=string.IsNullOrWhiteSpace(speciesId)
            ?text.Text("species.unknown")
            :text.DisplaySpeciesName(speciesId);
        string roleLabel=text.Text("bank.carrier.role");
        string knowledgeLabel=text.Text("bank.carrier.knowledge");
        string qualityLabel=QualityLabel(record.Quality,text);
        var rows=new List<PresentationRow>();
        string? definitionId=null,resourceId=null,locusId=null,alleleId=null,sourceMaterialId=null,traceId=null,clockId=null;
        int? copyPosition=null;
        long? tick=null;
        if(carrier!=null)
        {
            var visibility=Enum.IsDefined(typeof(HostEngineeringInfoVisibility),carrier.Visibility)
                ?carrier.Visibility:HostEngineeringInfoVisibility.SpeciesOnly;
            bool full=visibility==HostEngineeringInfoVisibility.Full;
            bool structure=full||visibility==HostEngineeringInfoVisibility.NoChromosomeStructure;
            bool allele=structure||visibility==HostEngineeringInfoVisibility.NoAlleleDetails;
            definitionId=allele?carrier.DefinitionId:null;
            resourceId=allele?carrier.ResourceId:null;
            locusId=structure?carrier.LocusId:null;
            copyPosition=full?carrier.SourceCopyPosition:null;
            alleleId=structure?carrier.AlleleId:null;
            sourceMaterialId=allele?carrier.SourceMaterialId:null;
            traceId=allele?carrier.TraceId:null;
            clockId=allele?carrier.ExtractedAtClockId:null;
            tick=allele?carrier.ExtractedAtTick:null;
            void Add(string? value,string labelKey)
            {
                if(!string.IsNullOrWhiteSpace(value))rows.Add(new PresentationRow(text.Text(labelKey),value!));
            }
            Add(definitionId,"bank.carrier.field.definition");
            Add(resourceId,"bank.carrier.field.resource");
            if(!string.IsNullOrWhiteSpace(locusId))
                rows.Add(new PresentationRow(text.Text("bank.carrier.field.locus"),text.LocusName(locusId!)));
            if(copyPosition is int copy)
                rows.Add(new PresentationRow(text.Text("bank.carrier.field.copy"),
                    text.Format("engineering.structure.copy-label",
                        copy.ToString(System.Globalization.CultureInfo.InvariantCulture))));
            Add(alleleId,"bank.carrier.field.allele");
            Add(sourceMaterialId,"bank.carrier.field.source");
            Add(traceId,"bank.carrier.field.trace");
            if(!string.IsNullOrWhiteSpace(clockId)||tick.HasValue)
                rows.Add(new PresentationRow(text.Text("bank.carrier.field.extracted"),
                    string.Concat(clockId??string.Empty,
                        tick.HasValue?" @ "+tick.Value.ToString(
                            System.Globalization.CultureInfo.InvariantCulture):string.Empty)));
        }
        string restrictedNote=text.Text("bank.carrier.restricted");
        string carrierSummary=rows.Count>0
            ?string.Join(text.Text("tooltip.separator"),rows.Select(row=>string.Concat(
                row.Label,text.Text("tooltip.pair-separator"),row.Value)))
            :restrictedNote;
        var sections=rows.Count>0
            ?new[]{new PresentationSection(text.Text("bank.carrier.section"),rows.ToArray())}
            :Array.Empty<PresentationSection>();
        var detail=new MaterialDetailViewModel(text.Text("material.title"),itemName,knowledgeLabel,
            rows.Count>0?string.Empty:restrictedNote,sections,text.Text("material.help"));
        var searchParts=new List<string>{itemName,speciesName,roleLabel,knowledgeLabel,qualityLabel,
            record.Quantity.ToString(System.Globalization.CultureInfo.InvariantCulture),carrierSummary};
        foreach(var row in rows)
        {
            searchParts.Add(row.Label);
            searchParts.Add(row.Value);
        }
        string signature=carrier!=null
            ?string.Join("|",new[]{carrier.SpeciesId??string.Empty,definitionId??string.Empty,
                resourceId??string.Empty,locusId??string.Empty,
                copyPosition?.ToString(System.Globalization.CultureInfo.InvariantCulture)??string.Empty,
                alleleId??string.Empty,sourceMaterialId??string.Empty,traceId??string.Empty,
                clockId??string.Empty,
                tick?.ToString(System.Globalization.CultureInfo.InvariantCulture)??string.Empty})
            :"carrier-unresolved";
        string notApplicable=text.Text("codex.state.not-applicable");
        return new GeneBankRecordView
        {
            RecordId=record.RecordId,
            MaterialId=record.MaterialId,
            ItemName=itemName,
            Quantity=record.Quantity,
            Quality=record.Quality,
            QualityLabel=qualityLabel,
            Protected=record.Protected,
            SpeciesId=speciesId,
            SpeciesName=speciesName,
            RoleLabel=roleLabel,
            Knowledge=KnowledgeLevel.Encountered,
            KnowledgeLabel=knowledgeLabel,
            VisibleTraits=Array.Empty<GeneBankVisibleTrait>(),
            PloidyVisible=false,
            VisiblePloidy=null,
            VisiblePloidyText=notApplicable,
            GenotypeAllowed=false,
            GenotypeVisible=false,
            VisibleGenotypeKey=null,
            VisibleGenotypeText=notApplicable,
            VisibleAlleleText=notApplicable,
            LineageAllowed=false,
            VisibleLineageKey=string.Empty,
            VisibleLineageText=notApplicable,
            VisibleGeneration=null,
            VisibleGenerationText=notApplicable,
            PhenotypeSignature=signature,
            SearchText=string.Join("\n",searchParts.Where(part=>!string.IsNullOrWhiteSpace(part))),
            IsCarrier=true,
            CarrierSummary=carrierSummary,
            Detail=detail
        };
    }

    private static GeneBankRecordView BuildOne(HostGeneBankRecord record,GeneticsCatalog? catalog,
        IGeneticsQuery? query,CodexSaveState? state,ResearchDifficulty difficulty,GeneticsBrowserText text,
        EvaluationService? evaluationService,EvaluationRuleSet? ruleSet,EvaluationAuthority authority,
        string saveScopeId,IReadOnlyDictionary<string,TastingEffectRange>? effectRanges,int evaluationDisplayDecimals,
        Func<string,string?>? categoryResolver,VarietyGenotypeLookup? varietyLookup,
        Func<string,IReadOnlyList<HostCropSeason>?>? seasonResolver)
    {
        string itemName=string.IsNullOrWhiteSpace(record.DisplayName)
            ?text.Text("bank.item.unnamed")
            :record.DisplayName;
        var material=record.Lookup?.Material;
        var genetic=material?.Record?.Material;
        var speciesId=genetic?.Identity.SpeciesId??record.Lookup?.SpeciesId??string.Empty;
        string? category=categoryResolver?.Invoke(record.QualifiedItemId);
        EvaluationPhenotypeInput? phenotypeInput=null;
        IReadOnlyList<PhenotypeEffect>? phenotypeEffects=null;
        bool phenotypeEvaluated=false;
        if(material?.Record?.Material!=null&&material.Record.Material.Kind==GeneticMaterialKind.Individual&&
            record.Lookup!=null&&record.Lookup.Resolved&&query!=null&&catalog!=null&&catalog.RulesFrozen)
        {
            phenotypeEvaluated=true;
            try
            {
                phenotypeEffects=query.EvaluatePhenotype(material.Record);
                phenotypeInput=EvaluationPhenotypeAdapter.FromCore(phenotypeEffects,material.Record,catalog);
            }
            catch(Exception)
            {
                phenotypeEffects=null;
                phenotypeInput=EvaluationPhenotypeInput.Unavailable();
            }
        }
        var evaluationOptions=ruleSet!=null&&evaluationService!=null
            ?new MaterialEvaluationPresentationOptions(evaluationService,ruleSet,authority,saveScopeId,
                category,effectRanges,evaluationDisplayDecimals)
            :null;
        MaterialVarietyPresentation? varietyPresentation=null;
        if(material!=null&&record.Lookup!=null&&query!=null&&catalog!=null&&catalog.RulesFrozen)
        {
            try
            {
                varietyPresentation=VarietyPresentation.ForMaterial(record.MaterialId,material.Record,state,
                    catalog,query,difficulty,varietyLookup);
            }
            catch(Exception)
            {
                varietyPresentation=null;
            }
        }
        var detail=CodexPresentation.BuildMaterial(record.Lookup,itemName,catalog,query,state,difficulty,text,null,
            evaluationOptions,null,false,phenotypeEvaluated,phenotypeEffects,phenotypeInput,varietyPresentation,
            nativeSeasons: speciesId.Length==0?null:(seasonResolver??CropSeasonSource.Resolve).Invoke(speciesId));
        var useEvaluations=BuildUseEvaluations(record,speciesId,record.QualifiedItemId,category,phenotypeInput,
            difficulty,evaluationService,ruleSet,authority,saveScopeId,effectRanges,evaluationDisplayDecimals,
            text);
        var speciesName=string.IsNullOrWhiteSpace(speciesId)
            ?text.Text("species.unknown")
            :text.DisplaySpeciesName(speciesId);
        var schema=genetic?.Identity.Schema;
        KnowledgeLevel level=KnowledgeLevel.Unknown;
        if(state!=null&&!string.IsNullOrWhiteSpace(speciesId)&&schema!=null)
        {
            level=state.Species.FirstOrDefault(entry=>
                string.Equals(entry.SpeciesId,speciesId,StringComparison.Ordinal)&&
                string.Equals(entry.SchemaId,schema.Id,StringComparison.Ordinal)&&
                entry.SchemaVersion==schema.Version)?.Level??KnowledgeLevel.Unknown;
        }
        string qualityLabel=QualityLabel(record.Quality,text);
        string roleLabel=text.RoleName(record.Lookup?.Role);
        var visibleTraits=new List<GeneBankVisibleTrait>();
        bool ploidyVisible=false;
        int? ploidy=null;
        string ploidyText=text.Text("codex.state.restricted");
        bool genotypeAllowed=false,genotypeVisible=false,allelesAllowed=false;
        string? genotypeKey=null;
        string genotypeText=text.Text("codex.state.restricted");
        string alleleText=text.Text("codex.state.restricted");
        bool lineageAllowed=false;
        string lineageKey="",lineageText=text.Text("codex.state.restricted");
        int? generation=null;
        string generationText=text.Text("codex.state.restricted");
        string phenotypeSignature="";
        var geneSearch=new List<GeneBankGeneSearchEntry>();
        var searchParts=new List<string>{itemName,speciesName,roleLabel,
            text.KnowledgeLevelName(level),qualityLabel,record.Quantity.ToString(
                System.Globalization.CultureInfo.InvariantCulture)};
        if(genetic!=null&&material!=null&&detail.Available&&catalog!=null&&query!=null)
        {
            var access=GeneticsVisibility.AccessFor(difficulty);
            if(genetic.Kind==GeneticMaterialKind.Individual)
            {
                var phenotype=CodexPresentation.BuildPhenotypePresentation(phenotypeEffects,difficulty,text);
                foreach(var row in phenotype.Details)
                {
                    visibleTraits.Add(new(row.EffectId,row.Label,row.Value));
                    searchParts.Add(row.Label);
                    searchParts.Add(row.Value);
                }
                phenotypeSignature=string.Join("|",visibleTraits.OrderBy(row=>row.EffectId,StringComparer.Ordinal)
                    .Select(row=>row.EffectId+"="+row.Value));
            }
            if(GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.MaterialPloidy))
            {
                ploidyVisible=true;
                ploidy=genetic.Ploidy;
                ploidyText=text.PloidyText(genetic.Ploidy);
                searchParts.Add(ploidyText);
            }
            bool individual=genetic.Kind==GeneticMaterialKind.Individual;
            IReadOnlyList<GenotypeGeneEntry> actualGenes=Array.Empty<GenotypeGeneEntry>();
            bool actualGenesAvailable=individual&&CodexPresentation.TryGetActualGenes(material.Record,out actualGenes,
                access.HasFlag(GeneticInfoAccess.ChromosomeStructure));
            string? signature=null;
            if(actualGenesAvailable)
            {
                var genomeSchema=catalog.Schemas.FirstOrDefault(item=>item.Identity==genetic.Identity.Schema);
                if(genomeSchema!=null)signature=GenotypeSignature.Compute(material.Record,genomeSchema);
            }
            genotypeAllowed=access.HasFlag(GeneticInfoAccess.ActualGenotype);
            allelesAllowed=access.HasFlag(GeneticInfoAccess.ActualAlleles);
            if(genotypeAllowed)
            {
                if(actualGenesAvailable)
                {
                    genotypeVisible=true;
                    genotypeKey=signature;
                    genotypeText=CodexPresentation.FormatGenotype(actualGenes,text);
                    foreach(var gene in actualGenes.OrderBy(item=>item.LocusId,StringComparer.Ordinal))
                    {
                        string locusName=text.LocusName(gene.LocusId);
                        geneSearch.Add(new GeneBankGeneSearchEntry(gene.LocusId,locusName,
                            allelesAllowed?Array.AsReadOnly(gene.Alleles.ToArray()):Array.Empty<string>()));
                        searchParts.Add(gene.LocusId);
                        searchParts.Add(locusName);
                    }
                }
                else
                {
                    genotypeText=individual?text.Text("codex.state.unknown"):text.Text("codex.state.not-applicable");
                }
                searchParts.Add(genotypeText);
            }
            else
            {
                genotypeText=text.Text("codex.state.restricted");
                searchParts.Add(genotypeText);
            }
            if(allelesAllowed)
            {
                alleleText=actualGenesAvailable
                    ?CodexPresentation.FormatAlleleSymbols(actualGenes)
                    :individual?text.Text("codex.state.unknown"):text.Text("codex.state.not-applicable");
            }
            else
            {
                alleleText=text.Text("codex.state.restricted");
            }
            searchParts.Add(alleleText);
            lineageAllowed=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.LineageAndGeneration);
            if(lineageAllowed)
            {
                var lineage=material.Record.Lineage;
                lineageKey=lineage?.Status switch
                {
                    LineageStatus.Known=>"known",
                    LineageStatus.Mixed=>"mixed",
                    _=>"unknown"
                };
                lineageText=text.Text("lineage.status."+lineageKey);
                generation=lineage?.Generation;
                generationText=generation is int value
                    ?text.Format("lineage.generation",value)
                    :text.Text("codex.state.unknown");
                searchParts.Add(lineageText);
                searchParts.Add(generationText);
            }
        }
        foreach(var section in detail.Detail.Sections)
        {
            searchParts.Add(section.Header);
            foreach(var row in section.Rows)
            {
                searchParts.Add(row.Label);
                searchParts.Add(row.Value);
            }
        }
        return new GeneBankRecordView
        {
            RecordId=record.RecordId,
            MaterialId=record.MaterialId,
            ItemName=itemName,
            Quantity=record.Quantity,
            Quality=record.Quality,
            QualityLabel=qualityLabel,
            Protected=record.Protected,
            SpeciesId=speciesId,
            SpeciesName=speciesName,
            RoleLabel=roleLabel,
            Knowledge=level,
            KnowledgeLabel=text.KnowledgeLevelName(level),
            VisibleTraits=visibleTraits.AsReadOnly(),
            PloidyVisible=ploidyVisible,
            VisiblePloidy=ploidy,
            VisiblePloidyText=ploidyText,
            GenotypeAllowed=genotypeAllowed,
            GenotypeVisible=genotypeVisible,
            VisibleGenotypeKey=genotypeVisible?genotypeKey:null,
            VisibleGenotypeText=genotypeText,
            VisibleAlleleText=alleleText,
            LineageAllowed=lineageAllowed,
            VisibleLineageKey=lineageKey,
            VisibleLineageText=lineageText,
            VisibleGeneration=generation,
            VisibleGenerationText=generationText,
            PhenotypeSignature=phenotypeSignature,
            VisibleVarietyName=varietyPresentation?.Allowed==true&&varietyPresentation.GenotypeKnown
                ?varietyPresentation.VarietyName:null,
            SearchText=string.Join("\n",searchParts.Where(part=>!string.IsNullOrWhiteSpace(part))),
            GeneSearch=geneSearch.AsReadOnly(),
            UseEvaluations=useEvaluations,
            EvaluationItemId=record.QualifiedItemId,
            EvaluationCategory=category,
            EvaluationPhenotype=phenotypeEvaluated?phenotypeInput:null,
            Detail=detail.Detail
        };
    }

    private static IReadOnlyDictionary<string,UseEvaluationItem> BuildUseEvaluations(
        HostGeneBankRecord record,string speciesId,string? itemId,string? category,
        EvaluationPhenotypeInput? phenotypeInput,ResearchDifficulty difficulty,
        EvaluationService? evaluationService,EvaluationRuleSet? ruleSet,EvaluationAuthority authority,
        string saveScopeId,IReadOnlyDictionary<string,TastingEffectRange>? effectRanges,
        int evaluationDisplayDecimals,GeneticsBrowserText text)
    {
        var map=new Dictionary<string,UseEvaluationItem>(StringComparer.Ordinal);
        if(evaluationService==null||ruleSet==null||!ruleSet.IsTrusted||phenotypeInput==null)return map;
        try
        {
            var subject=EvaluationSubjectFactory.RawMaterial(speciesId,itemId,category);
            var items=UseEvaluationPresenter.EvaluateAll(evaluationService,ruleSet,subject,phenotypeInput,
                authority,evaluationDisplayDecimals,saveScopeId,true,null,difficulty,text,effectRanges);
            foreach(var item in items)map[item.UseId]=item;
        }
        catch(Exception)
        {
        }
        return map;
    }

    internal static IReadOnlyList<GeneBankComparisonRow> BuildComparison(
        IReadOnlyList<GeneBankRecordView>? records,GeneticsBrowserText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if(records==null||records.Count==0)return Array.Empty<GeneBankComparisonRow>();
        var rows=new List<GeneBankComparisonRow>();
        void Add(string label,Func<GeneBankRecordView,string> selector)=>
            rows.Add(new(label,records.Select(selector).ToArray()));
        Add(text.Text("bank.compare.field.item"),view=>view.ItemName);
        Add(text.Text("bank.compare.field.species"),view=>view.SpeciesName);
        Add(text.Text("bank.compare.field.quantity"),view=>view.Quantity.ToString(
            System.Globalization.CultureInfo.InvariantCulture));
        Add(text.Text("bank.compare.field.quality"),view=>view.QualityLabel);
        Add(text.Text("bank.compare.field.protection"),view=>ProtectionLabel(view.Protected,text));
        Add(text.Text("bank.compare.field.knowledge"),view=>view.KnowledgeLabel);
        Add(text.Text("bank.compare.field.traits"),view=>FormatTraits(view,text));
        Add(text.Text("bank.compare.field.ploidy"),view=>view.VisiblePloidyText);
        Add(text.Text("bank.compare.field.genotype"),view=>view.VisibleGenotypeText);
        Add(text.Text("bank.compare.field.alleles"),view=>view.VisibleAlleleText);
        Add(text.Text("bank.compare.field.lineage"),view=>view.VisibleLineageText);
        Add(text.Text("bank.compare.field.generation"),view=>view.VisibleGenerationText);
        return rows.AsReadOnly();
    }

    private static string FormatTraits(GeneBankRecordView view,GeneticsBrowserText text)
    {
        if(view.IsCarrier)
            return string.IsNullOrWhiteSpace(view.CarrierSummary)
                ?text.Text("bank.carrier.restricted"):view.CarrierSummary;
        if(view.VisibleTraits.Count==0)return text.Text("material.value.no-phenotype");
        return string.Join(text.Text("tooltip.list-separator"),
            view.VisibleTraits.Select(row=>string.Concat(row.Label,text.Text("tooltip.pair-separator"),row.Value)));
    }
}

/// <summary>分组键与标签完全由可见展示字段推导，未知/隐藏基因型仅进入安全桶。</summary>
internal static class GeneBankGrouping
{
    internal static string GroupKey(GeneBankRecordView view,GeneBankGroupMode mode)
    {
        ArgumentNullException.ThrowIfNull(view);
        return mode switch
        {
            GeneBankGroupMode.VisiblePhenotype=>
                "phenotype|"+view.SpeciesId+"|"+view.PhenotypeSignature,
            GeneBankGroupMode.Genotype=>
                !view.GenotypeAllowed?"genotype-restricted|"+view.SpeciesId:
                view.GenotypeVisible&&view.VisibleGenotypeKey!=null
                    ?"genotype-visible|"+view.SpeciesId+"|"+view.VisibleGenotypeKey:
                view.GenotypeVisible
                    ?"genotype-unkeyed|"+view.SpeciesId+"|"+view.PhenotypeSignature:
                "genotype-unknown|"+view.SpeciesId+"|"+view.PhenotypeSignature,
            _=>"species|"+view.SpeciesId
        };
    }

    internal static string GroupLabel(GeneBankRecordView view,GeneBankGroupMode mode,GeneticsBrowserText text)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(text);
        if(view.IsCarrier)
            return string.Concat(view.SpeciesName," · ",text.Text("bank.carrier.role")," · ",
                string.IsNullOrWhiteSpace(view.CarrierSummary)?text.Text("bank.carrier.restricted"):view.CarrierSummary);
        return mode switch
        {
            GeneBankGroupMode.VisiblePhenotype=>
                string.Concat(view.SpeciesName," · ",
                    view.VisibleTraits.Count==0
                        ?text.Text("bank.group.no-phenotype")
                        :string.Join(text.Text("tooltip.list-separator"),
                            view.VisibleTraits.OrderBy(row=>row.EffectId,StringComparer.Ordinal)
                                .Select(row=>string.Concat(row.Label,text.Text("tooltip.pair-separator"),row.Value)))),
            GeneBankGroupMode.Genotype=>
                !view.GenotypeAllowed
                    ?string.Concat(view.SpeciesName," · ",text.Text("codex.state.restricted"))
                    :view.GenotypeVisible
                        ?string.Concat(view.SpeciesName," · ",view.VisibleGenotypeText)
                        :string.Concat(view.SpeciesName," · ",text.Text("codex.state.unknown"),
                            string.IsNullOrEmpty(view.PhenotypeSignature)
                                ?string.Empty
                                :text.Text("tooltip.separator")+
                                    string.Join(text.Text("tooltip.list-separator"),
                                        view.VisibleTraits.OrderBy(row=>row.EffectId,StringComparer.Ordinal)
                                            .Select(row=>row.Label))),
            _=>view.SpeciesName
        };
    }
}

/// <summary>
/// 种质资源库搜索匹配：基因名称/标识使用不区分大小写的模糊包含；
/// 等位基因与完整基因型严格区分大小写，基因型表达式按同基因座顺序无关匹配，
/// 并只使用当前可见投影与既有 SearchText 索引，不在搜索时重算遗传信息。
/// </summary>
internal static class GeneBankSearch
{
    internal static bool Matches(GeneBankRecordView? view,string? query,HashSet<string>? alleleVocabulary)
    {
        if(view==null)return false;
        string trimmed=(query??string.Empty).Trim();
        if(trimmed.Length==0)return true;
        if(TryParseGenotypeQuery(trimmed,out var tokens))
        {
            if(view.GeneSearch.Count==0)
            {
                if(tokens.Length<=2)
                    return view.GenotypeAllowed&&view.GenotypeVisible&&
                        !string.IsNullOrWhiteSpace(view.SearchText)&&
                        view.SearchText.Contains(trimmed,StringComparison.Ordinal);
                if(tokens.Length>2&&tokens.Distinct(StringComparer.Ordinal).Count()==tokens.Length&&
                    trimmed.Contains(" / ",StringComparison.Ordinal)&&view.GenotypeAllowed&&view.GenotypeVisible&&
                    !string.IsNullOrWhiteSpace(view.SearchText))
                    return view.SearchText.Contains(trimmed,StringComparison.Ordinal);
                return false;
            }
            foreach(var entry in view.GeneSearch)
                if(SameAlleleMultiset(entry.Alleles,tokens))return true;
            // 兼容既有“全部等位基因摘要”搜索文本；仅在完整可见时生效且不改变单基因座基因型匹配。
            if(tokens.Length>2&&tokens.Distinct(StringComparer.Ordinal).Count()==tokens.Length&&
                trimmed.Contains(" / ",StringComparison.Ordinal)&&view.GenotypeAllowed&&view.GenotypeVisible&&
                !string.IsNullOrWhiteSpace(view.SearchText)&&
                view.SearchText.Contains(trimmed,StringComparison.Ordinal))
                return true;
            return false;
        }
        bool singleToken=!trimmed.Any(char.IsWhiteSpace)&&!trimmed.Contains('/');
        if(singleToken&&(alleleVocabulary==null||alleleVocabulary.Count==0))
        {
            alleleVocabulary=new HashSet<string>(StringComparer.Ordinal);
            foreach(var entry in view.GeneSearch)
                foreach(var allele in entry.Alleles)
                    if(!string.IsNullOrWhiteSpace(allele))alleleVocabulary.Add(allele);
            if(view.GeneSearch.Count==0&&view.GenotypeAllowed&&view.GenotypeVisible&&
                !string.IsNullOrWhiteSpace(view.VisibleAlleleText))
                foreach(string allele in view.VisibleAlleleText.Split('/'))
                {
                    string value=allele.Trim();
                    if(value.Length>0)alleleVocabulary.Add(value);
                }
        }
        if(singleToken&&alleleVocabulary!=null)
        {
            bool exactAllele=alleleVocabulary.Any(allele=>
                string.Equals(allele,trimmed,StringComparison.Ordinal));
            bool alleleCaseVariant=exactAllele||alleleVocabulary.Any(allele=>
                string.Equals(allele,trimmed,StringComparison.OrdinalIgnoreCase));
            if(alleleCaseVariant)
            {
                // 单 token 命中可见等位基因（含大小写变体）时只按区分大小写的等位基因匹配，
                // 不回退到物品名或基因型全文，避免 s 误匹配 S/S。
                if(!exactAllele)return false;
                if(view.GeneSearch.Count==0)
                    return view.GenotypeAllowed&&view.GenotypeVisible&&
                        !string.IsNullOrWhiteSpace(view.VisibleAlleleText)&&
                        view.VisibleAlleleText.Split('/').Any(allele=>
                            string.Equals(allele.Trim(),trimmed,StringComparison.Ordinal));
                foreach(var entry in view.GeneSearch)
                    foreach(var allele in entry.Alleles)
                        if(string.Equals(allele,trimmed,StringComparison.Ordinal))return true;
                return false;
            }
        }
        foreach(var entry in view.GeneSearch)
            if(FuzzyContains(entry.LocusId,trimmed)||FuzzyContains(entry.LocusName,trimmed))return true;
        // 含斜杠的完整基因型/等位基因摘要退回既有可见 SearchText 时仍保持大小写敏感。
        return view.SearchText.Contains(trimmed,trimmed.Contains('/')
            ?StringComparison.Ordinal:StringComparison.OrdinalIgnoreCase);
    }

    internal static IReadOnlyList<GeneBankGeneSearchEntry> ParseVisibleGenotype(string? genotypeText,
        GeneticsBrowserText text)
    {
        if(string.IsNullOrWhiteSpace(genotypeText)||text==null)
            return Array.Empty<GeneBankGeneSearchEntry>();
        string listSeparator=text.Text("tooltip.list-separator");
        string pairSeparator=text.Text("tooltip.pair-separator");
        if(string.IsNullOrEmpty(listSeparator)||string.IsNullOrEmpty(pairSeparator))
            return Array.Empty<GeneBankGeneSearchEntry>();
        var result=new List<GeneBankGeneSearchEntry>();
        foreach(var segment in genotypeText.Split(listSeparator,
            StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries))
        {
            int pairIndex=segment.IndexOf(pairSeparator,StringComparison.Ordinal);
            if(pairIndex<=0)continue;
            string locusName=segment[..pairIndex].Trim();
            string alleleText=segment[(pairIndex+pairSeparator.Length)..];
            var alleles=alleleText.Split('/',StringSplitOptions.RemoveEmptyEntries)
                .Select(allele=>allele.Trim()).Where(allele=>allele.Length>0).ToArray();
            if(locusName.Length==0||alleles.Length==0)continue;
            result.Add(new GeneBankGeneSearchEntry(locusName,locusName,Array.AsReadOnly(alleles)));
        }
        return result.AsReadOnly();
    }

    private static bool TryParseGenotypeQuery(string query,out string[] tokens)
    {
        tokens=Array.Empty<string>();
        if(!query.Contains('/'))return false;
        var parts=query.Split('/');
        if(parts.Length<2)return false;
        var parsed=new string[parts.Length];
        for(int i=0;i<parts.Length;i++)
        {
            string part=parts[i].Trim();
            if(part.Length==0||part.Any(c=>char.IsWhiteSpace(c)||c==':'||c==';'))return false;
            parsed[i]=part;
        }
        tokens=parsed;
        return true;
    }

    private static bool SameAlleleMultiset(IReadOnlyList<string> alleles,string[] tokens)
    {
        if(alleles.Count!=tokens.Length)return false;
        var remaining=new List<string>(alleles);
        foreach(var token in tokens)
        {
            int index=remaining.FindIndex(allele=>string.Equals(allele,token,StringComparison.Ordinal));
            if(index<0)return false;
            remaining.RemoveAt(index);
        }
        return remaining.Count==0;
    }

    private static bool FuzzyContains(string? source,string query)
    {
        if(string.IsNullOrWhiteSpace(source)||string.IsNullOrWhiteSpace(query))return false;
        if(source.Contains(query,StringComparison.OrdinalIgnoreCase))return true;
        string normalizedSource=Normalize(source);
        string normalizedQuery=Normalize(query);
        return normalizedQuery.Length>0&&
            normalizedSource.Contains(normalizedQuery,StringComparison.OrdinalIgnoreCase);
    }

    private static string Normalize(string value)
    {
        var buffer=new System.Text.StringBuilder(value.Length);
        foreach(char c in value)
            if(!char.IsWhiteSpace(c)&&c!='_'&&c!='-')buffer.Append(c);
        return buffer.ToString();
    }
}
