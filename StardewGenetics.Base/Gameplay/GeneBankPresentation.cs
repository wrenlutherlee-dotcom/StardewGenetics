using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>种质库分组方式；分组键仅由当前可见字段构成。</summary>
internal enum GeneBankGroupMode
{
    Species,
    VisiblePhenotype,
    MasteredGenotype
}

internal sealed record GeneBankVisibleTrait(string EffectId,string Label,string Value);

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
    internal bool MasteredAllowed {get;init;}
    internal bool GenotypeMasteredVisible {get;init;}
    internal string? VisibleGenotypeKey {get;init;}
    internal string VisibleGenotypeText {get;init;}="";
    internal string VisibleAlleleText {get;init;}="";
    internal bool LineageAllowed {get;init;}
    internal string VisibleLineageKey {get;init;}="";
    internal string VisibleLineageText {get;init;}="";
    internal int? VisibleGeneration {get;init;}
    internal string VisibleGenerationText {get;init;}="";
    internal string PhenotypeSignature {get;init;}="";
    internal string SearchText {get;init;}="";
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
        CodexSaveState? state,ResearchDifficulty difficulty,GeneticsBrowserText text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if(records==null||records.Count==0)return Array.Empty<GeneBankRecordView>();
        var result=new List<GeneBankRecordView>(records.Count);
        foreach(var record in records)
        {
            if(record==null||string.IsNullOrWhiteSpace(record.RecordId))continue;
            result.Add(BuildOne(record,catalog,query,state,difficulty,text));
        }
        return result.AsReadOnly();
    }

    private static GeneBankRecordView BuildOne(HostGeneBankRecord record,GeneticsCatalog? catalog,
        IGeneticsQuery? query,CodexSaveState? state,ResearchDifficulty difficulty,GeneticsBrowserText text)
    {
        string itemName=string.IsNullOrWhiteSpace(record.DisplayName)
            ?text.Text("bank.item.unnamed")
            :record.DisplayName;
        var detail=CodexPresentation.BuildMaterial(record.Lookup,itemName,catalog,query,state,difficulty,text,null);
        var material=record.Lookup?.Material;
        var genetic=material?.Record?.Material;
        var speciesId=genetic?.Identity.SpeciesId??record.Lookup?.SpeciesId??string.Empty;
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
        bool masteredAllowed=false,genotypeMastered=false;
        string? genotypeKey=null;
        string genotypeText=text.Text("codex.state.restricted");
        string alleleText=text.Text("codex.state.restricted");
        bool lineageAllowed=false;
        string lineageKey="",lineageText=text.Text("codex.state.restricted");
        int? generation=null;
        string generationText=text.Text("codex.state.restricted");
        string phenotypeSignature="";
        var searchParts=new List<string>{itemName,speciesName,roleLabel,
            text.KnowledgeLevelName(level),qualityLabel,record.Quantity.ToString(
                System.Globalization.CultureInfo.InvariantCulture)};
        if(genetic!=null&&material!=null&&detail.Available&&catalog!=null&&query!=null)
        {
            var access=GeneticsVisibility.AccessFor(difficulty);
            if(genetic.Kind==GeneticMaterialKind.Individual)
            {
                var phenotype=CodexPresentation.BuildPhenotypePresentation(material.Record,query,difficulty,text);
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
            masteredAllowed=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.MasteredGenetics);
            if(masteredAllowed)
            {
                var mastered=CodexPresentation.FindMasteredGenotype(state,record.MaterialId,material.Record,catalog);
                if(mastered!=null)
                {
                    genotypeMastered=true;
                    genotypeKey=mastered.GenotypeKey;
                    genotypeText=CodexPresentation.FormatGenotype(mastered.Genes,text);
                    alleleText=CodexPresentation.FormatAlleleSymbols(mastered.Genes);
                    searchParts.Add(genotypeText);
                    searchParts.Add(alleleText);
                }
                else
                {
                    genotypeText=text.Text("codex.state.untested");
                    alleleText=text.Text("codex.state.untested");
                    searchParts.Add(genotypeText);
                }
            }
            else
            {
                searchParts.Add(genotypeText);
            }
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
            MasteredAllowed=masteredAllowed,
            GenotypeMasteredVisible=genotypeMastered,
            VisibleGenotypeKey=genotypeKey,
            VisibleGenotypeText=genotypeText,
            VisibleAlleleText=alleleText,
            LineageAllowed=lineageAllowed,
            VisibleLineageKey=lineageKey,
            VisibleLineageText=lineageText,
            VisibleGeneration=generation,
            VisibleGenerationText=generationText,
            PhenotypeSignature=phenotypeSignature,
            SearchText=string.Join("\n",searchParts.Where(part=>!string.IsNullOrWhiteSpace(part))),
            Detail=detail.Detail
        };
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
            GeneBankGroupMode.MasteredGenotype=>
                !view.MasteredAllowed?"genotype-restricted|"+view.SpeciesId:
                view.VisibleGenotypeKey!=null?"genotype-known|"+view.SpeciesId+"|"+view.VisibleGenotypeKey:
                "genotype-untested|"+view.SpeciesId+"|"+view.PhenotypeSignature,
            _=>"species|"+view.SpeciesId
        };
    }

    internal static string GroupLabel(GeneBankRecordView view,GeneBankGroupMode mode,GeneticsBrowserText text)
    {
        ArgumentNullException.ThrowIfNull(view);
        ArgumentNullException.ThrowIfNull(text);
        return mode switch
        {
            GeneBankGroupMode.VisiblePhenotype=>
                string.Concat(view.SpeciesName," · ",
                    view.VisibleTraits.Count==0
                        ?text.Text("bank.group.no-phenotype")
                        :string.Join(text.Text("tooltip.list-separator"),
                            view.VisibleTraits.OrderBy(row=>row.EffectId,StringComparer.Ordinal)
                                .Select(row=>string.Concat(row.Label,text.Text("tooltip.pair-separator"),row.Value)))),
            GeneBankGroupMode.MasteredGenotype=>
                !view.MasteredAllowed
                    ?string.Concat(view.SpeciesName," · ",text.Text("codex.state.restricted"))
                    :view.VisibleGenotypeKey!=null
                        ?string.Concat(view.SpeciesName," · ",view.VisibleGenotypeText)
                        :string.Concat(view.SpeciesName," · ",text.Text("codex.state.untested"),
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
