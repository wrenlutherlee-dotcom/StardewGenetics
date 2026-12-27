using System.Collections.ObjectModel;
using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>
/// Alpha R04.2-A 遗传信息可见性统一回归：覆盖四档权限矩阵、无 Mastered 记录的新档材料展示、
/// 种质库/图鉴/品种/预测/工程/载体投影及难度切换、旧存档与多人只读边界。
/// </summary>
public sealed class AlphaR04R2AGeneticsVisibilityTests
{
    private const string SaveId="r04-r2a-save";

    private sealed record Fixture(GeneticsCore Core,GeneticsCatalog Catalog,GeneticsBrowserText Text,
        string SpeciesId,GeneticRecord Record,TrackedMaterial Tracked,HostMaterialEntityLookup Lookup,
        string GenotypeText,string AlleleText);

    private static GeneticRecord DenseRecord(GeneticsCore core,GeneticsCatalog catalog,string speciesId,
        int alleleChoice=0)
    {
        var initial=core.InitialMaterials.Create(speciesId);
        var schema=catalog.Schemas.Single(item=>item.Identity==initial.Material.Identity.Schema);
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var locus in schema.Loci)
        {
            if(locus.Alleles.Count==0)continue;
            string allele=locus.Alleles[Math.Min(alleleChoice,locus.Alleles.Count-1)].Id;
            genes[locus.Id]=Array.AsReadOnly(Enumerable.Repeat(allele,initial.Material.Ploidy).ToArray());
        }
        var chromosomes=new Dictionary<int,int>();
        foreach(var chromosome in schema.Chromosomes)chromosomes[chromosome.Number]=initial.Material.Ploidy;
        var record=initial with
        {
            Lineage=new LineageReference("family-r04","node-1",2,LineageStatus.Known),
            Material=initial.Material with
            {
                Chromosomes=chromosomes,
                Genes=genes,
                CopyIndices=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal)
            }
        };
        Assert.Empty(core.Query.Validate(record));
        return record;
    }

    private static Fixture CreateFixture(string slug="parsnip",int alleleChoice=0,string chunk="1",string saveId=SaveId)
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        string speciesId=B2TestSupport.SpeciesId(slug);
        var text=B2TestSupport.EnglishText();
        var record=DenseRecord(core,catalog,speciesId,alleleChoice);
        string materialId="mat-"+chunk;
        var tracked=B2TestSupport.TrackMaterial(core,record,materialId,1,saveId);
        string itemId=catalog.Bindings.First(binding=>binding.AdapterId=="stardew"&&
            binding.Role==MaterialRoles.Seed&&binding.SpeciesId==speciesId&&
            binding.ObjectId.StartsWith("(O)",StringComparison.Ordinal)).ObjectId;
        string rawBinding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,materialId));
        var lookup=HostMaterialEntityLookupLogic.ResolveItem(rawBinding,itemId,1,saveId,core.Bindings,
            id=>id==materialId?tracked:null);
        Assert.True(lookup.Resolved);
        Assert.True(CodexPresentation.TryGetActualGenes(tracked.Record,out var genes));
        return new(core,catalog,text,speciesId,tracked.Record,tracked,lookup,
            CodexPresentation.FormatGenotype(genes,text),CodexPresentation.FormatAlleleSymbols(genes));
    }

    private static CodexSaveState ObservedAndDetected(Fixture fixture,ResearchDifficulty difficulty=ResearchDifficulty.Normal)
    {
        var state=new CodexSaveState {Difficulty=difficulty};
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,fixture.Tracked,ObserveMode.Observe,
            difficulty,fixture.Catalog,fixture.Core.Query));
        Assert.True(CodexDiscovery.RecordDetection(state,fixture.Tracked.Record.MaterialId!,fixture.Tracked,
            fixture.Catalog,fixture.Core.Query));
        return state;
    }

    private static HostGeneBankRecord BankRecord(Fixture fixture,string recordId="rec-1")=>
        new(recordId,fixture.Tracked.Record.MaterialId!,1,fixture.Lookup.ObjectId??"(O)472","Parsnip Seeds",0,null,
            false,fixture.Lookup);

    private static string MaterialText(MaterialDetailViewModel detail)=>
        string.Join("\n",detail.Sections.SelectMany(section=>new[]{section.Header}.Concat(
            section.Rows.SelectMany(row=>new[]{row.Label,row.Value}))));

    private static string RowValue(IReadOnlyList<PresentationSection> sections,string label)
    {
        foreach(var section in sections)
            foreach(var row in section.Rows)
                if(string.Equals(row.Label,label,StringComparison.Ordinal))return row.Value;
        return string.Empty;
    }

    private static void AssertLocusGenotypeRows(Fixture fixture,MaterialDetailViewModel detail)
    {
        Assert.True(CodexPresentation.TryGetActualGenes(fixture.Record,out var genes));
        var section=Assert.Single(detail.Sections,item=>item.Header==fixture.Text.Text("material.section.genotype"));
        Assert.Equal(genes.Count,section.Rows.Count);
        foreach(var gene in genes)
        {
            var row=Assert.Single(section.Rows,item=>item.Label==fixture.Text.LocusName(gene.LocusId));
            Assert.Equal(string.Join("/",gene.Alleles),row.Value);
        }
        Assert.DoesNotContain(section.Rows,row=>row.Label==fixture.Text.Text("material.field.genotype"));
        Assert.DoesNotContain(section.Rows,row=>row.Label==fixture.Text.Text("material.field.alleles"));
    }

    private static string EntryText(CodexEntryData entry)=>
        string.Join("\n",new[]{entry.Title,entry.Subtitle,entry.StatusLabel,entry.CategoryLabel,entry.SearchText}
            .Concat(entry.Sections.SelectMany(section=>new[]{section.Header}.Concat(
                section.Rows.SelectMany(row=>new[]{row.Label,row.Value})))));

    private sealed class NoOpBankOperations : IGeneBankOperations
    {
        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)=>
            new(HostOperationStatus.Rejected,"host.bank.unavailable");
    }

    [Fact]
    public void NormalNewSaveMaterialDetailShowsActualGenotypeAndAllelesWithoutMasteredOrWrites()
    {
        var fixture=CreateFixture();
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        string before=CodexSaveStateCodec.Encode(state);
        Assert.Empty(state.Detections);
        Assert.Empty(state.Genotypes);
        Assert.Empty(state.Alleles);

        var presentation=CodexPresentation.BuildMaterial(fixture.Lookup,"Parsnip Seeds",fixture.Catalog,
            fixture.Core.Query,state,ResearchDifficulty.Normal,fixture.Text,"F8");

        Assert.True(presentation.Available);
        AssertLocusGenotypeRows(fixture,presentation.Detail);
        Assert.DoesNotContain("Not yet mastered",MaterialText(presentation.Detail),StringComparison.Ordinal);
        Assert.DoesNotContain(fixture.Text.Text("codex.state.restricted"),
            MaterialText(presentation.Detail),StringComparison.Ordinal);
        Assert.Equal(string.Empty,presentation.Detail.Note);
        Assert.Contains("Genotype: Known",presentation.TooltipSuffix!,StringComparison.Ordinal);
        Assert.Contains(fixture.Text.Format("lineage.generation",2),presentation.TooltipSuffix!,StringComparison.Ordinal);
        Assert.DoesNotContain("Not yet mastered",presentation.TooltipSuffix!,StringComparison.Ordinal);
        Assert.Equal(before,CodexSaveStateCodec.Encode(state));

        // 只读 Host 实体解析与 CodexSession 主机状态不要求任何检测/科研/等级写入即可显示实际基因型。
        var session=new CodexSession();
        session.LoadHost(state,true,"r04-session");
        var viaSession=CodexPresentation.BuildMaterial(fixture.Lookup,"Parsnip Seeds",fixture.Catalog,
            fixture.Core.Query,session.State,session.State!.Difficulty,fixture.Text,null);
        AssertLocusGenotypeRows(fixture,viaSession.Detail);
        Assert.Empty(state.Detections);
        Assert.Empty(state.Genotypes);
        Assert.Empty(state.Contributions);
        Assert.Equal(before,CodexSaveStateCodec.Encode(state));
    }

    [Fact]
    public void CasualShowsAllPermittedInformationWhileNormalHidesStructureAndTraitConditions()
    {
        var fixture=CreateFixture("tulip");
        var state=ObservedAndDetected(fixture);
        string before=CodexSaveStateCodec.Encode(state);
        var casualEntries=CodexPresentation.BuildCodexEntries(fixture.Catalog,fixture.Core.Query,state,
            ResearchDifficulty.Casual,fixture.Text);
        var normalEntries=CodexPresentation.BuildCodexEntries(fixture.Catalog,fixture.Core.Query,state,
            ResearchDifficulty.Normal,fixture.Text);
        var casualSpecies=Assert.Single(casualEntries,entry=>entry.Kind==CodexEntryKind.Species);
        var normalSpecies=Assert.Single(normalEntries,entry=>entry.Kind==CodexEntryKind.Species);
        string chromosomesHeader=fixture.Text.Text("codex.section.chromosomes");
        string geneticBasisHeader=fixture.Text.Text("codex.section.genetic-basis");
        Assert.Contains(casualSpecies.Sections,section=>section.Header==chromosomesHeader&&section.Rows.Count>0);
        Assert.DoesNotContain(normalSpecies.Sections,section=>section.Header==chromosomesHeader);
        Assert.Contains(casualSpecies.Sections,section=>section.Header==fixture.Text.Text("codex.section.reference-genes"));
        Assert.Contains(normalSpecies.Sections,section=>section.Header==fixture.Text.Text("codex.section.reference-genes"));
        var casualTraitEntries=casualEntries.Where(entry=>entry.Kind==CodexEntryKind.Trait).ToArray();
        var normalTraitEntries=normalEntries.Where(entry=>entry.Kind==CodexEntryKind.Trait).ToArray();
        Assert.NotEmpty(casualTraitEntries);
        Assert.NotEmpty(normalTraitEntries);
        Assert.Contains(casualTraitEntries,entry=>entry.Sections.Any(section=>
            section.Header==geneticBasisHeader&&section.Rows.Count>0));
        Assert.DoesNotContain(normalTraitEntries,entry=>entry.Sections.Any(section=>section.Header==geneticBasisHeader));
        Assert.Contains(normalTraitEntries.SelectMany(entry=>entry.Sections).SelectMany(section=>section.Rows),row=>
            row.Label==fixture.Text.Text("codex.field.genetic-basis")&&
            row.Value==fixture.Text.Text("codex.state.restricted"));
        Assert.Contains(casualEntries,entry=>entry.Kind==CodexEntryKind.Allele);
        Assert.Contains(casualEntries,entry=>entry.Kind==CodexEntryKind.Genotype);
        Assert.Contains(normalEntries,entry=>entry.Kind==CodexEntryKind.Allele);
        Assert.Contains(normalEntries,entry=>entry.Kind==CodexEntryKind.Genotype);

        var normalMaterial=CodexPresentation.BuildMaterial(fixture.Lookup,"Tulip Seeds",fixture.Catalog,
            fixture.Core.Query,state,ResearchDifficulty.Normal,fixture.Text,null);
        AssertLocusGenotypeRows(fixture,normalMaterial.Detail);
        Assert.Equal(fixture.Text.Text("2n"),RowValue(normalMaterial.Detail.Sections,
            fixture.Text.Text("material.field.ploidy")));
        Assert.Contains("F2",RowValue(normalMaterial.Detail.Sections,
            fixture.Text.Text("material.field.generation")),StringComparison.Ordinal);
        Assert.Equal(string.Empty,normalMaterial.Detail.Note);

        // 工程结构：休闲允许染色体/条件，普通隐藏染色体结构并禁止条件定位，但保留实际等位基因。
        EngineeringStructureView Structure(ResearchDifficulty difficulty,EngineeringStructureViewMode mode)=>
            EngineeringStructureBuilder.Build(new EngineeringStructureContext(fixture.Record,"Tulip Seeds",null,null,1,
                fixture.Catalog,fixture.Core.Query,difficulty,fixture.Text,mode));
        var casualChromosomes=Structure(ResearchDifficulty.Casual,EngineeringStructureViewMode.Chromosomes);
        var normalChromosomes=Structure(ResearchDifficulty.Normal,EngineeringStructureViewMode.Chromosomes);
        Assert.NotEmpty(casualChromosomes.Chromosomes);
        Assert.Empty(normalChromosomes.Chromosomes);
        Assert.Contains("restricted",normalChromosomes.ChromosomeNotice,StringComparison.OrdinalIgnoreCase);
        var normalLoci=Structure(ResearchDifficulty.Normal,EngineeringStructureViewMode.Loci);
        Assert.NotEmpty(normalLoci.Loci);
        Assert.DoesNotContain("Chr ",string.Join("\n",normalLoci.Loci.Select(row=>row.AddressLabel)),StringComparison.Ordinal);
        var normalTraits=Structure(ResearchDifficulty.Normal,EngineeringStructureViewMode.Traits);
        Assert.NotEmpty(normalTraits.Traits);
        Assert.All(normalTraits.Traits,row=>Assert.Equal(fixture.Text.Text("codex.state.restricted"),
            row.RelatedLociLabel));
        var casualTraits=Structure(ResearchDifficulty.Casual,EngineeringStructureViewMode.Traits);
        Assert.Contains(casualTraits.Traits,row=>row.CanLocateLoci);
        Assert.Equal(before,CodexSaveStateCodec.Encode(state));
    }

    [Fact]
    public void HardAndHardcoreHideActualGeneticsEvenWithHistoricalMasteredKnowledge()
    {
        var fixture=CreateFixture("tulip");
        var state=ObservedAndDetected(fixture);
        string before=CodexSaveStateCodec.Encode(state);
        string genotypeKey=Assert.Single(state.Genotypes).GenotypeKey;
        Assert.NotEmpty(state.Detections);
        Assert.NotEmpty(state.Alleles);
        var state_snapshot=(state.Species.Count,state.Traits.Count,state.Alleles.Count,state.Genotypes.Count,
            state.Detections.Count);
        var bankRecord=BankRecord(fixture);

        foreach(var difficulty in new[]{ResearchDifficulty.Hard,ResearchDifficulty.Hardcore})
        {
            bool hardcore=difficulty==ResearchDifficulty.Hardcore;
            var material=CodexPresentation.BuildMaterial(fixture.Lookup,"Tulip Seeds",fixture.Catalog,
                fixture.Core.Query,state,difficulty,fixture.Text,null);
            Assert.Equal(fixture.Text.Text("codex.state.restricted"),RowValue(material.Detail.Sections,
                fixture.Text.Text("material.field.genotype")));
            Assert.DoesNotContain(material.Detail.Sections.SelectMany(section=>section.Rows),
                row=>row.Label==fixture.Text.Text("material.field.alleles"));
            Assert.Equal(fixture.Text.Text("material.note.restricted"),material.Detail.Note);
            Assert.Contains("Genotype: Restricted by research difficulty",material.TooltipSuffix!,
                StringComparison.Ordinal);
            string materialText=MaterialText(material.Detail);
            Assert.DoesNotContain(fixture.GenotypeText,materialText,StringComparison.Ordinal);
            Assert.DoesNotContain(fixture.AlleleText,materialText,StringComparison.Ordinal);
            Assert.DoesNotContain("Not yet mastered",materialText,StringComparison.Ordinal);
            Assert.DoesNotContain(fixture.GenotypeText,material.TooltipSuffix!,StringComparison.Ordinal);
            if(hardcore)
            {
                Assert.DoesNotContain(fixture.Text.Format("lineage.generation",2),material.TooltipSuffix!,StringComparison.Ordinal);
                Assert.Equal(fixture.Text.Text("codex.state.restricted"),RowValue(material.Detail.Sections,
                    fixture.Text.Text("material.field.ploidy")));
                Assert.DoesNotContain("2n",materialText,StringComparison.Ordinal);
                Assert.DoesNotContain("%",materialText,StringComparison.Ordinal);
                Assert.DoesNotContain("F2",materialText,StringComparison.Ordinal);
            }
            else
            {
                Assert.Equal(fixture.Text.Text("2n"),RowValue(material.Detail.Sections,
                    fixture.Text.Text("material.field.ploidy")));
                Assert.Contains("%",materialText,StringComparison.Ordinal);
                Assert.Contains("F2",materialText,StringComparison.Ordinal);
            }

            var entries=CodexPresentation.BuildCodexEntries(fixture.Catalog,fixture.Core.Query,state,
                difficulty,fixture.Text);
            Assert.DoesNotContain(entries,entry=>entry.Kind==CodexEntryKind.Allele);
            Assert.DoesNotContain(entries,entry=>entry.Kind==CodexEntryKind.Genotype);
            string entriesText=string.Join("\n",entries.Select(EntryText));
            Assert.DoesNotContain(fixture.GenotypeText,entriesText,StringComparison.Ordinal);
            Assert.DoesNotContain(fixture.AlleleText,entriesText,StringComparison.Ordinal);
            Assert.DoesNotContain(genotypeKey,entriesText,StringComparison.Ordinal);
            Assert.Contains(entries,entry=>entry.Kind==CodexEntryKind.Species);
            Assert.Contains(entries,entry=>entry.Kind==CodexEntryKind.Trait);
            Assert.Equal(!hardcore,entries.Any(entry=>entry.Kind==CodexEntryKind.Ploidy));
            var speciesEntry=Assert.Single(entries,entry=>entry.Kind==CodexEntryKind.Species);
            Assert.DoesNotContain(speciesEntry.Sections,section=>
                section.Header==fixture.Text.Text("codex.section.chromosomes"));
            Assert.DoesNotContain(speciesEntry.Sections,section=>
                section.Header==fixture.Text.Text("codex.section.reference-genes"));

            var bankView=Assert.Single(GeneBankPresentation.BuildRecords(new[]{bankRecord},fixture.Catalog,
                fixture.Core.Query,state,difficulty,fixture.Text));
            Assert.False(bankView.GenotypeAllowed);
            Assert.False(bankView.GenotypeVisible);
            Assert.Null(bankView.VisibleGenotypeKey);
            Assert.Equal(fixture.Text.Text("codex.state.restricted"),bankView.VisibleGenotypeText);
            Assert.Equal(fixture.Text.Text("codex.state.restricted"),bankView.VisibleAlleleText);
            Assert.DoesNotContain(fixture.GenotypeText,bankView.SearchText,StringComparison.Ordinal);
            Assert.DoesNotContain(fixture.AlleleText,bankView.SearchText,StringComparison.Ordinal);
            Assert.DoesNotContain(genotypeKey,bankView.SearchText,StringComparison.Ordinal);
            string groupKey=GeneBankGrouping.GroupKey(bankView,GeneBankGroupMode.Genotype);
            Assert.StartsWith("genotype-restricted|",groupKey,StringComparison.Ordinal);
            string groupLabel=GeneBankGrouping.GroupLabel(bankView,GeneBankGroupMode.Genotype,fixture.Text);
            Assert.Contains(fixture.Text.Text("codex.state.restricted"),groupLabel,StringComparison.Ordinal);
            var comparison=GeneBankPresentation.BuildComparison(new[]{bankView,bankView},fixture.Text);
            string comparisonText=string.Join("\n",comparison.SelectMany(row=>new[]{row.Label}.Concat(row.Values)));
            Assert.DoesNotContain(fixture.GenotypeText,comparisonText,StringComparison.Ordinal);
            Assert.DoesNotContain(fixture.AlleleText,comparisonText,StringComparison.Ordinal);
            Assert.DoesNotContain(genotypeKey,comparisonText,StringComparison.Ordinal);
            if(hardcore)
            {
                Assert.False(bankView.PloidyVisible);
                Assert.False(bankView.LineageAllowed);
                Assert.DoesNotContain("2n",bankView.SearchText,StringComparison.Ordinal);
                Assert.DoesNotContain("F2",bankView.SearchText,StringComparison.Ordinal);
            }
            else
            {
                Assert.True(bankView.PloidyVisible);
                Assert.True(bankView.LineageAllowed);
            }

            // 客机共享快照不包含受限字段；错误难度/伪造可见标记被拒绝。
            var message=GeneBankSharedSync.CreateMessage("r04-guest",1,new[]{bankView},difficulty,3);
            string json=JsonSerializer.Serialize(message);
            Assert.DoesNotContain(fixture.GenotypeText,json,StringComparison.Ordinal);
            Assert.DoesNotContain(fixture.AlleleText,json,StringComparison.Ordinal);
            Assert.DoesNotContain(genotypeKey,json,StringComparison.Ordinal);
            var guest=new GeneBankGuestSession();
            Assert.True(guest.Apply(message,difficulty,3));
            var guestView=GeneBankSharedSync.ToView(guest.Records[0],"",fixture.Text.Text("material.title"),
                fixture.Text.Text("material.help"),fixture.Text);
            Assert.False(guestView.GenotypeAllowed);
            Assert.False(guestView.GenotypeVisible);
            Assert.Null(guestView.VisibleGenotypeKey);
            Assert.DoesNotContain(fixture.GenotypeText,guestView.SearchText,StringComparison.Ordinal);
            Assert.DoesNotContain(fixture.AlleleText,guestView.SearchText,StringComparison.Ordinal);

            // 品种匹配与详情与“无合法材料”一致，不能探测隐藏基因型。
            var varietyRegistry=new VarietyRegistry(new VarietySaveState());
            var variety=B9VarietySupport.Register(varietyRegistry,fixture.Record,fixture.Catalog,fixture.Core.Query,
                "Hidden Tulip",1,B9VarietySupport.IdGenerator(1));
            VarietyGenotypeLookup lookup=(species,key)=>varietyRegistry.FindByGenotype(species,key);
            var varietyPresentation=VarietyPresentation.ForMaterial(fixture.Tracked.Record.MaterialId,
                fixture.Record,state,fixture.Catalog,fixture.Core.Query,difficulty,lookup);
            Assert.False(varietyPresentation.Allowed);
            Assert.False(varietyPresentation.GenotypeKnown);
            Assert.Null(varietyPresentation.VarietyName);
            var varietyDetail=VarietyPresentation.BuildDetail(variety,fixture.Lookup,fixture.Lookup.ObjectId,
                "vegetable",fixture.Catalog,fixture.Core.Query,state,difficulty,fixture.Text,null,null,
                EvaluationAuthority.HostAuthoritative,SaveId);
            var varietyNoMaterial=VarietyPresentation.BuildDetail(variety,null,null,null,fixture.Catalog,
                fixture.Core.Query,state,difficulty,fixture.Text,null,null,EvaluationAuthority.HostAuthoritative,SaveId);
            Assert.False(varietyDetail.Available);
            Assert.Equal(varietyNoMaterial.Note,varietyDetail.Note);
            Assert.Equal(varietyNoMaterial.Sections.Count,varietyDetail.Sections.Count);
            // 工程结构/载体投影同样不泄露实际等位基因与位点。
            var structure=EngineeringStructureBuilder.Build(new EngineeringStructureContext(fixture.Record,
                "Tulip Seeds",null,null,1,fixture.Catalog,fixture.Core.Query,difficulty,fixture.Text,
                EngineeringStructureViewMode.Loci));
            Assert.Empty(structure.Loci);
            Assert.Empty(structure.Addresses);
            Assert.Contains("restricted",structure.LocusNotice,StringComparison.OrdinalIgnoreCase);
            var visibility=EngineeringContent.HostVisibilityFor(difficulty);
            Assert.Equal(hardcore?HostEngineeringInfoVisibility.SpeciesOnly:HostEngineeringInfoVisibility.NoAlleleDetails,
                visibility);
            var hostPreviewDetails=new HostEngineeringResultDetails("GeneticMaterial",fixture.SpeciesId,2,
                BaseOfficialContent.InheritanceCarrierId,BaseOfficialContent.LoadedCarrierQualifiedItemId,
                "FlowerColor","F",new[]{new HostEngineeringChangePreview("FlowerColor",0,"f","F")});
            var preview=HostEngineeringPreviewProjection.FilterResult(hostPreviewDetails,visibility)!;
            Assert.Null(preview.Changes);
            Assert.Null(preview.LocusId);
            Assert.Null(preview.AlleleId);
            if(hardcore)
            {
                Assert.Null(preview.Ploidy);
                Assert.Null(preview.DefinitionId);
                Assert.Null(preview.ResourceId);
            }
            else
            {
                Assert.Equal(2,preview.Ploidy);
                Assert.Equal(BaseOfficialContent.InheritanceCarrierId,preview.DefinitionId);
            }
            var projectedCarrier=new HostEngineeringCarrierEntry(0,true,"carrier-1",1,
                BaseOfficialContent.LoadedCarrierQualifiedItemId,visibility,fixture.SpeciesId,
                BaseOfficialContent.InheritanceCarrierId,BaseOfficialContent.LoadedCarrierQualifiedItemId,
                "FlowerColor",0,"F","source-1","trace-1","game:r04",1);
            var carrierInfo=EngineeringMaterialRules.CarrierInfoFromHost(projectedCarrier);
            Assert.True(carrierInfo.RestrictedByVisibility);
            Assert.Null(carrierInfo.LocusId);
            Assert.Null(carrierInfo.AlleleId);
            Assert.Null(carrierInfo.SourceCopyPosition);
            if(hardcore)
            {
                Assert.Null(carrierInfo.DefinitionId);
                Assert.Null(carrierInfo.ResourceId);
            }
            else
            {
                Assert.Equal(BaseOfficialContent.InheritanceCarrierId,carrierInfo.DefinitionId);
            }
        }
        Assert.Equal(state_snapshot,(state.Species.Count,state.Traits.Count,state.Alleles.Count,state.Genotypes.Count,
            state.Detections.Count));
        Assert.Equal(before,CodexSaveStateCodec.Encode(state));
    }

    [Fact]
    public void DistinguishesUnboundInvalidBindingRestrictedAndMissingOrNotApplicableData()
    {
        var fixture=CreateFixture();
        var text=fixture.Text;
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        var labels=new List<string>();
        foreach(var status in new[]
                {
                    HostMaterialLookupStatus.Unbound,HostMaterialLookupStatus.InvalidBinding,
                    HostMaterialLookupStatus.ForeignSave,HostMaterialLookupStatus.MissingMaterial,
                    HostMaterialLookupStatus.InactiveMaterial,HostMaterialLookupStatus.QuantityMismatch,
                    HostMaterialLookupStatus.MappingMismatch,HostMaterialLookupStatus.Unavailable,
                    HostMaterialLookupStatus.UnsupportedEntity,HostMaterialLookupStatus.Unauthorized
                })
        {
            var presentation=CodexPresentation.BuildMaterial(new HostMaterialEntityLookup(status),"Seeds",
                fixture.Catalog,fixture.Core.Query,state,ResearchDifficulty.Normal,text,null);
            Assert.False(presentation.Available);
            Assert.Null(presentation.TooltipSuffix);
            Assert.False(presentation.Detail.HasSections);
            Assert.False(string.IsNullOrWhiteSpace(presentation.Detail.StatusLabel));
            Assert.False(string.IsNullOrWhiteSpace(presentation.Detail.Note));
            labels.Add(presentation.Detail.StatusLabel);
        }
        Assert.True(labels.Distinct(StringComparer.Ordinal).Count()>=4);
        Assert.Equal("No genetic binding",CodexPresentation.BuildMaterial(
            new HostMaterialEntityLookup(HostMaterialLookupStatus.Unbound),"Stone",null,null,null,
            ResearchDifficulty.Normal,text,null).Detail.StatusLabel);
        Assert.Equal("Genetic binding unavailable",CodexPresentation.BuildMaterial(
            new HostMaterialEntityLookup(HostMaterialLookupStatus.InvalidBinding),"Seeds",null,null,null,
            ResearchDifficulty.Normal,text,null).Detail.StatusLabel);

        var restricted=CodexPresentation.BuildMaterial(fixture.Lookup,"Parsnip Seeds",fixture.Catalog,
            fixture.Core.Query,state,ResearchDifficulty.Hard,text,null);
        Assert.Equal(text.Text("codex.state.restricted"),RowValue(restricted.Detail.Sections,
            text.Text("material.field.genotype")));
        Assert.Equal(text.Text("material.note.restricted"),restricted.Detail.Note);
        Assert.NotEqual(string.Empty,restricted.Detail.StatusLabel);

        // 权限允许但实际数据缺失：显示 Unknown，不伪装成难度限制或“尚未掌握”。
        var missingRecord=fixture.Record with
        {
            MaterialId="mat-missing",
            Material=fixture.Record.Material with
            {
                Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(
                    new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)),
                CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(
                    new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal))
            }
        };
        var missingTracked=new TrackedMaterial(missingRecord,fixture.Tracked.State,1,fixture.Tracked.Level,
            fixture.Tracked.CreatedAt,fixture.Tracked.UpdatedAt);
        var missingLookup=fixture.Lookup with {MaterialId="mat-missing",Material=missingTracked};
        var missing=CodexPresentation.BuildMaterial(missingLookup,"Parsnip Seeds",fixture.Catalog,
            fixture.Core.Query,state,ResearchDifficulty.Normal,text,null);
        Assert.True(missing.Available);
        Assert.Equal(text.Text("codex.state.unknown"),RowValue(missing.Detail.Sections,
            text.Text("material.field.genotype")));
        Assert.DoesNotContain(missing.Detail.Sections.SelectMany(section=>section.Rows),
            row=>row.Label==text.Text("material.field.alleles"));
        Assert.Equal(string.Empty,missing.Detail.Note);
        Assert.Contains("Genotype: Unknown",missing.TooltipSuffix!,StringComparison.Ordinal);
        Assert.DoesNotContain(text.Text("codex.state.restricted"),MaterialText(missing.Detail),StringComparison.Ordinal);

        // 非个体材料在权限允许时显示“不适用”，同样不等于受限或缺失。
        var gameteRecord=fixture.Record with
        {
            MaterialId="mat-gamete",
            Material=fixture.Record.Material with {Kind=GeneticMaterialKind.Gamete}
        };
        var gameteTracked=new TrackedMaterial(gameteRecord,fixture.Tracked.State,1,fixture.Tracked.Level,
            fixture.Tracked.CreatedAt,fixture.Tracked.UpdatedAt);
        var gameteLookup=fixture.Lookup with {MaterialId="mat-gamete",Material=gameteTracked};
        var gamete=CodexPresentation.BuildMaterial(gameteLookup,"Gamete",fixture.Catalog,fixture.Core.Query,state,
            ResearchDifficulty.Normal,text,null);
        Assert.True(gamete.Available);
        Assert.Equal(text.Text("codex.state.not-applicable"),RowValue(gamete.Detail.Sections,
            text.Text("material.field.genotype")));
        Assert.Contains("Genotype: Not applicable",gamete.TooltipSuffix!,StringComparison.Ordinal);
    }

    [Fact]
    public void GeneBankProjectionFiltersGroupingComparisonAndSearchNeverLeakAcrossDifficultySwitch()
    {
        var first=CreateFixture("parsnip",0,"a");
        var second=CreateFixture("parsnip",1,"b");
        Assert.NotEqual(first.GenotypeText,second.GenotypeText);
        string firstKey=GenotypeSignature.Compute(first.Record,first.Catalog.Schemas.Single(
            schema=>schema.Identity==first.Record.Material.Identity.Schema))!;
        string secondKey=GenotypeSignature.Compute(second.Record,second.Catalog.Schemas.Single(
            schema=>schema.Identity==second.Record.Material.Identity.Schema))!;
        Assert.NotEqual(firstKey,secondKey);
        var hostFirst=BankRecord(first,"rec-a");
        var hostSecond=BankRecord(second,"rec-b");
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        string before=CodexSaveStateCodec.Encode(state);
        GeneBankViewSource Source(ResearchDifficulty difficulty)
        {
            var views=GeneBankPresentation.BuildRecords(new[]{hostFirst,hostSecond},first.Catalog,
                first.Core.Query,state,difficulty,first.Text);
            return new GeneBankViewSource(HostGeneBankReadStatus.Available,null,0,0,views,
                Array.Empty<GeneBankInventoryItem>(),true,false,null){Difficulty=difficulty};
        }
        var source=Source(ResearchDifficulty.Normal);
        var vm=new GeneBankViewModel(()=>source,new NoOpBankOperations(),new GeneBankFavoritesState(),"r04-player",
            null,first.Text);
        Assert.Equal(2,vm.TotalEntries);
        var normalEntries=vm.Entries.Select(entry=>entry.View).ToArray();
        Assert.All(normalEntries,view=>Assert.True(view.GenotypeVisible));
        Assert.Equal(new[]{firstKey,secondKey}.OrderBy(key=>key,StringComparer.Ordinal),
            normalEntries.Select(view=>view.VisibleGenotypeKey!).OrderBy(key=>key,StringComparer.Ordinal));
        Assert.Contains(normalEntries,view=>view.SearchText.Contains(first.GenotypeText,StringComparison.Ordinal));
        Assert.Contains(normalEntries,view=>view.SearchText.Contains(second.AlleleText,StringComparison.Ordinal));
        vm.SelectGroupMode(vm.GroupModes.Single(option=>option.Mode==GeneBankGroupMode.Genotype));
        Assert.True(vm.GroupFilters.Count>=3);
        vm.SearchText=first.GenotypeText;
        Assert.Contains(vm.Entries,entry=>entry.RecordId=="rec-a");
        vm.SearchText=first.AlleleText;
        Assert.Contains(vm.Entries,entry=>entry.RecordId=="rec-a");
        var normalFirst=normalEntries.Single(view=>view.RecordId=="rec-a");
        Assert.Equal(firstKey,normalFirst.VisibleGenotypeKey);
        Assert.DoesNotContain(firstKey,normalFirst.SearchText,StringComparison.Ordinal);
        vm.SearchText="";
        var groupA=vm.GroupFilters.Single(option=>option.Name.Contains(first.GenotypeText,StringComparison.Ordinal));
        vm.SelectGroup(groupA);
        Assert.Single(vm.Entries);
        Assert.Equal("rec-a",vm.Entries[0].RecordId);
        vm.SelectGroup(vm.GroupFilters[0]);
        var allCompare=vm.Entries.ToArray();
        foreach(var item in allCompare)vm.ToggleCompare(item);
        var normalComparison=vm.ComparisonRows;
        Assert.Contains(normalComparison,row=>row.Label==first.Text.Text("bank.compare.field.genotype")&&
            row.Values.Distinct(StringComparer.Ordinal).Count()==2);
        vm.ClearComparison();

        // 切换到困难：搜索/分组过滤重置，旧实际基因型/等位基因/内部键不进入列表、分组、比较、筛选。
        source=Source(ResearchDifficulty.Hard);
        vm.Refresh();
        Assert.Equal(string.Empty,vm.SearchText);
        Assert.Equal(2,vm.TotalEntries);
        Assert.All(vm.Entries,entry=>Assert.False(entry.View.GenotypeAllowed));
        Assert.All(vm.Entries,entry=>Assert.False(entry.View.GenotypeVisible));
        string hardVisible=string.Join("\n",vm.Entries.SelectMany(entry=>new[]
        {
            entry.View.SearchText,entry.View.VisibleGenotypeKey??string.Empty,entry.View.VisibleGenotypeText,
            entry.View.VisibleAlleleText,entry.Summary,entry.CoverageLabel,entry.GenotypeLine
        }).Concat(vm.GroupFilters.Select(option=>option.Name)));
        Assert.DoesNotContain(first.GenotypeText,hardVisible,StringComparison.Ordinal);
        Assert.DoesNotContain(second.GenotypeText,hardVisible,StringComparison.Ordinal);
        Assert.DoesNotContain(first.AlleleText,hardVisible,StringComparison.Ordinal);
        Assert.DoesNotContain(second.AlleleText,hardVisible,StringComparison.Ordinal);
        Assert.DoesNotContain(firstKey,hardVisible,StringComparison.Ordinal);
        Assert.DoesNotContain(secondKey,hardVisible,StringComparison.Ordinal);
        vm.SelectGroupMode(vm.GroupModes.Single(option=>option.Mode==GeneBankGroupMode.Genotype));
        Assert.All(vm.GroupFilters.Skip(1),option=>Assert.Contains(first.Text.Text("codex.state.restricted"),
            option.Name,StringComparison.Ordinal));
        vm.SearchText=first.AlleleText;
        Assert.True(vm.IsEmpty);
        vm.SearchText=firstKey;
        Assert.True(vm.IsEmpty);
        vm.SearchText="";
        Assert.Equal(2,vm.TotalEntries);
        var hardEntries=vm.Entries.ToArray();
        foreach(var item in hardEntries)vm.ToggleCompare(item);
        string hardComparison=string.Join("\n",vm.ComparisonRows.SelectMany(row=>new[]{row.Label}.Concat(row.Values)));
        Assert.DoesNotContain(first.GenotypeText,hardComparison,StringComparison.Ordinal);
        Assert.DoesNotContain(second.AlleleText,hardComparison,StringComparison.Ordinal);
        Assert.DoesNotContain(firstKey,hardComparison,StringComparison.Ordinal);
        Assert.Contains("2n",hardComparison,StringComparison.Ordinal);
        Assert.Contains("F2",hardComparison,StringComparison.Ordinal);
        Assert.NotEmpty(vm.PloidyFilters.Skip(1));
        Assert.NotEmpty(vm.LineageFilters.Skip(1));
        vm.ClearComparison();

        // 切换到硬核：倍性/家系筛选选项被重新投影移除，比较/列表/详情不残留旧数据。
        source=Source(ResearchDifficulty.Hardcore);
        vm.Refresh();
        Assert.Equal(string.Empty,vm.SearchText);
        Assert.Equal(2,vm.TotalEntries);
        Assert.Single(vm.PloidyFilters);
        Assert.Single(vm.LineageFilters);
        Assert.Single(vm.GenerationFilters);
        string hardcoreVisible=string.Join("\n",vm.Entries.SelectMany(entry=>new[]
        {
            entry.View.SearchText,entry.View.VisibleGenotypeText,entry.View.VisibleAlleleText,
            entry.View.VisiblePloidyText,entry.View.VisibleLineageText,entry.View.VisibleGenerationText,
            entry.Summary,entry.CoverageLabel,entry.GenotypeLine,entry.PloidyLine
        }).Concat(vm.SelectedSections.SelectMany(section=>new[]{section.Header}.Concat(
            section.Rows.SelectMany(row=>new[]{row.Label,row.Value})))));
        foreach(var secret in new[]
                {
                    first.GenotypeText,second.GenotypeText,first.AlleleText,second.AlleleText,firstKey,secondKey,
                    "2n","F2"
                })
            Assert.DoesNotContain(secret,hardcoreVisible,StringComparison.Ordinal);
        vm.SearchText=first.GenotypeText;
        Assert.True(vm.IsEmpty);
        vm.SearchText=secondKey;
        Assert.True(vm.IsEmpty);
        vm.SearchText="";
        var hardcoreEntries=vm.Entries.ToArray();
        foreach(var item in hardcoreEntries)vm.ToggleCompare(item);
        string hardcoreComparison=string.Join("\n",vm.ComparisonRows.SelectMany(row=>new[]{row.Label}.Concat(row.Values)));
        Assert.DoesNotContain(first.GenotypeText,hardcoreComparison,StringComparison.Ordinal);
        Assert.DoesNotContain("2n",hardcoreComparison,StringComparison.Ordinal);
        Assert.DoesNotContain("F2",hardcoreComparison,StringComparison.Ordinal);
        vm.ClearComparison();

        // 切回普通：实际基因型重新可见；历史存档数据未被删除或写入。
        source=Source(ResearchDifficulty.Normal);
        vm.Refresh();
        Assert.All(vm.Entries,entry=>Assert.True(entry.View.GenotypeVisible));
        Assert.Contains(vm.Entries,entry=>entry.View.SearchText.Contains(first.GenotypeText,StringComparison.Ordinal));
        Assert.Equal(before,CodexSaveStateCodec.Encode(state));
    }

    [Fact]
    public void CodexViewModelDifficultySwitchReprojectsAndClearsStaleFiltersWithoutDeletingKnowledge()
    {
        var fixture=CreateFixture("tulip");
        var state=ObservedAndDetected(fixture);
        var session=new CodexSession();
        session.LoadHost(state,true,"r04-codex");
        var config=new BaseConfig();
        int sharedChanges=0;
        var vm=new CodexViewModel(session,fixture.Catalog,fixture.Core.Query,config,fixture.Text,()=>sharedChanges++);
        Assert.Equal("Normal",vm.CurrentDifficultyName);
        Assert.Contains(vm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Genotype);
        Assert.Contains(vm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Allele);
        vm.SearchText=fixture.GenotypeText;
        Assert.NotEmpty(vm.Entries);
        Assert.All(vm.Entries,entry=>Assert.Contains(fixture.GenotypeText,entry.Data.SearchText,
            StringComparison.Ordinal));

        vm.SelectDifficulty(vm.DifficultyOptions.Single(option=>option.Difficulty==ResearchDifficulty.Hard));
        Assert.Equal(1,sharedChanges);
        Assert.Equal(ResearchDifficulty.Hard,session.State!.Difficulty);
        Assert.Equal(string.Empty,vm.SearchText);
        Assert.DoesNotContain(vm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Genotype);
        Assert.DoesNotContain(vm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Allele);
        vm.SearchText=fixture.GenotypeText;
        Assert.True(vm.IsEmpty);
        vm.SearchText="";
        Assert.Single(session.State.Genotypes);
        Assert.NotEmpty(session.State.Alleles);
        Assert.NotEmpty(session.State.Detections);
        Assert.Empty(session.State.Contributions);
        Assert.Empty(session.State.ResearchAwards);
        string hardText=string.Join("\n",vm.Entries.Select(entry=>EntryText(entry.Data)));
        Assert.DoesNotContain(fixture.GenotypeText,hardText,StringComparison.Ordinal);
        Assert.DoesNotContain(fixture.AlleleText,hardText,StringComparison.Ordinal);

        vm.SelectDifficulty(vm.DifficultyOptions.Single(option=>option.Difficulty==ResearchDifficulty.Hardcore));
        Assert.Equal(ResearchDifficulty.Hardcore,session.State.Difficulty);
        Assert.DoesNotContain(vm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Ploidy);
        string hardcoreText=string.Join("\n",vm.Entries.Select(entry=>EntryText(entry.Data)));
        Assert.DoesNotContain("2n",hardcoreText,StringComparison.Ordinal);
        Assert.DoesNotContain("F / F",hardcoreText,StringComparison.Ordinal);

        vm.SelectDifficulty(vm.DifficultyOptions.Single(option=>option.Difficulty==ResearchDifficulty.Casual));
        Assert.Equal(ResearchDifficulty.Casual,session.State.Difficulty);
        Assert.Contains(vm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Genotype);
        Assert.Contains(vm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Allele);
        Assert.Contains(vm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Ploidy);
        string casualText=string.Join("\n",vm.Entries.Select(entry=>EntryText(entry.Data)));
        Assert.Contains(fixture.GenotypeText,casualText,StringComparison.Ordinal);
        Assert.Contains("2n",casualText,StringComparison.Ordinal);
        Assert.Single(session.State.Genotypes);
        Assert.NotEmpty(session.State.Alleles);
        Assert.Empty(session.State.Contributions);
        Assert.Empty(session.State.ResearchAwards);

        // GMCM 绑定映射保持四档可选，未注册 GMCM 时图鉴回退控件可用。
        foreach(var difficulty in GeneticsVisibility.All)
        {
            string value=GmcmConfigBindings.FormatDifficulty(difficulty);
            Assert.True(GmcmConfigBindings.TryParseDifficulty(value,out var parsed));
            Assert.Equal(difficulty,parsed);
            Assert.False(string.IsNullOrWhiteSpace(vm.DifficultyOptions.Single(option=>
                option.Difficulty==difficulty).Description));
        }
        Assert.True(vm.ShowDifficultyControls);
        Assert.True(vm.CanChangeDifficulty);
        var gmcmNoteVm=new CodexViewModel(session,fixture.Catalog,fixture.Core.Query,config,fixture.Text,
            showDifficultyControls:false);
        Assert.False(gmcmNoteVm.ShowDifficultyControls);
        Assert.False(gmcmNoteVm.CanChangeDifficulty);
        Assert.Contains("Mod Options",gmcmNoteVm.DifficultyNote,StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HostGuestBoundaryReadOnlyQueriesAndDifficultyIsolationRemainIntact()
    {
        var fixture=CreateFixture("tulip");
        var state=ObservedAndDetected(fixture);
        var host=new CodexSession();
        host.LoadHost(state,true,"r04-host");
        var guest=new CodexSession();
        guest.LoadGuest();
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.ObserveMaterial(fixture.Tracked,ObserveMode.Observe,fixture.Catalog,fixture.Core.Query));
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,
            guest.RecordDetection(fixture.Tracked.Record.MaterialId!,fixture.Tracked,fixture.Catalog,fixture.Core.Query));
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,guest.SetDifficulty(ResearchDifficulty.Casual));
        var snapshotNormal=host.CreateHostSnapshot();
        Assert.NotNull(snapshotNormal);
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(snapshotNormal));
        Assert.NotEmpty(guest.State!.Genotypes);
        Assert.Equal(ResearchDifficulty.Normal,guest.State.Difficulty);

        Assert.Equal(CodexMutationResult.Applied,host.SetDifficulty(ResearchDifficulty.Hardcore));
        var snapshotHardcore=host.CreateHostSnapshot()!;
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(snapshotHardcore));
        Assert.Equal(ResearchDifficulty.Hardcore,guest.State!.Difficulty);
        var guestVm=new CodexViewModel(guest,fixture.Catalog,fixture.Core.Query,new BaseConfig(),fixture.Text);
        Assert.False(guestVm.CanChangeDifficulty);
        Assert.True(guestVm.IsGuestReadOnly);
        Assert.DoesNotContain(guestVm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Genotype);
        Assert.DoesNotContain(guestVm.Entries,entry=>entry.Data.Kind==CodexEntryKind.Allele);
        string guestText=string.Join("\n",guestVm.Entries.Select(entry=>EntryText(entry.Data)));
        Assert.DoesNotContain(fixture.GenotypeText,guestText,StringComparison.Ordinal);
        Assert.DoesNotContain(fixture.AlleleText,guestText,StringComparison.Ordinal);
        string guestBefore=CodexSaveStateCodec.Encode(guest.State);
        guestVm.SelectDifficulty(guestVm.DifficultyOptions[0]);
        Assert.Equal(guestBefore,CodexSaveStateCodec.Encode(guest.State));
        Assert.Equal(ResearchDifficulty.Hardcore,guest.State.Difficulty);
        Assert.NotEmpty(host.State!.Genotypes);
        Assert.NotEmpty(host.State.Detections);

        // Host 公共契约与能力位未新增/未变化；BaseHostApiContract 仍要求既有能力集合。
        Assert.Equal("0.3.0-alpha",GeneticsApiVersion.Current);
        Assert.True(BaseHostApiContract.RequiredCapabilities.HasFlag(HostApiCapabilities.SeedPricing));
        Assert.True(BaseHostApiContract.RequiredCapabilities.HasFlag(HostApiCapabilities.GameteEngineering));
        Assert.True(BaseHostApiContract.RequiredCapabilities.HasFlag(HostApiCapabilities.CropEnvironment));
        Assert.Equal(HostApiCapabilities.MaterialEligibility,BaseHostApiContract.RequiredCapabilities&
            HostApiCapabilities.MaterialEligibility);

        // 真实 Core/Host 只读查询与展示构建不写状态、不改遗传数据；难度不改变预测计算数值。
        var env=new R03EligibilityEnv((core,save)=>{
            var record=DenseRecord(core,core.Query.GetCatalog(),BaseOfficialContent.ParsnipSpeciesId,0);
            save.Lifecycle.Track(record with {MaterialId=null,Lineage=null},"mat-ro",1,
                R03EligibilityEnv.InitialTime,"track:mat-ro");
        });
        string checkpoint=env.Checkpoint();
        var roState=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        string roStateBefore=CodexSaveStateCodec.Encode(roState);
        var roLookup=env.LookupItem("(O)472","mat-ro",1);
        Assert.True(roLookup.Resolved);
        _=CodexPresentation.BuildMaterial(roLookup,"Parsnip Seeds",env.Catalog,env.Core.Query,roState,
            ResearchDifficulty.Normal,fixture.Text,"F8");
        var roBankRecord=new HostGeneBankRecord("rec-ro","mat-ro",1,"(O)472","Parsnip Seeds",0,null,false,roLookup);
        _=GeneBankPresentation.BuildRecords(new[]{roBankRecord},env.Catalog,env.Core.Query,roState,
            ResearchDifficulty.Normal,fixture.Text);
        _=CodexPresentation.BuildCodexEntries(env.Catalog,env.Core.Query,roState,ResearchDifficulty.Normal,
            fixture.Text);
        _=EngineeringStructureBuilder.Build(new EngineeringStructureContext(roLookup.Material!.Record,
            "Parsnip Seeds",null,null,1,env.Catalog,env.Core.Query,ResearchDifficulty.Normal,fixture.Text,
            EngineeringStructureViewMode.Loci));
        _=env.QueryItem("(O)472","mat-ro",1,HostMaterialUse.EngineeringExtraction);
        Assert.Equal(checkpoint,env.Checkpoint());
        Assert.Equal(roStateBefore,CodexSaveStateCodec.Encode(roState));
        Assert.Equal(roLookup.Material!.Record.Material.Genes["GrowthRate"],
            env.Current().Lifecycle.Find("mat-ro")!.Record.Material.Genes["GrowthRate"]);

        var predictionEnv=new B4PredictionEnv();
        var predictionRecord=predictionEnv.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var parent=new StardewGenetics.Core.Reproduction.ReproductionParent("parent-r04",predictionRecord);
        var predictionNormal=predictionEnv.Engine().Analyze(predictionEnv.Input(B4PredictionEnv.SelfRule,
            parent,parent,new CodexSaveState{Difficulty=ResearchDifficulty.Normal},ResearchDifficulty.Normal,"mat-p"));
        var predictionCasual=predictionEnv.Engine().Analyze(predictionEnv.Input(B4PredictionEnv.SelfRule,
            parent,parent,new CodexSaveState{Difficulty=ResearchDifficulty.Casual},ResearchDifficulty.Casual,"mat-p"));
        Assert.Equal(predictionNormal.GenotypeRows.Select(row=>row.Key),
            predictionCasual.GenotypeRows.Select(row=>row.Key));
        Assert.Equal(predictionNormal.GenotypeRows.Select(row=>row.Probability),
            predictionCasual.GenotypeRows.Select(row=>row.Probability));
        Assert.Equal(predictionNormal.TargetCombinationProbability,
            predictionCasual.TargetCombinationProbability);
        var coreNormal=predictionEnv.Core.Query.PredictReproduction(B4PredictionEnv.SelfRule,parent,parent);
        var coreHard=predictionEnv.Core.Query.PredictReproduction(B4PredictionEnv.SelfRule,parent,parent);
        Assert.Equal(coreNormal.Outcomes!.Select(outcome=>outcome.Probability),
            coreHard.Outcomes!.Select(outcome=>outcome.Probability));
    }

    [Fact]
    public void LegacySaveKnowledgeMigratesPreservesHistoryAndDisplaysByCurrentDifficulty()
    {
        var fixture=CreateFixture("tulip");
        var state=ObservedAndDetected(fixture);
        string current=CodexSaveStateCodec.Encode(state);
        // 旧 v1 结构不包含 v2 贡献/科研奖励字段，但保留 Detections/Genotypes/Alleles 历史数据。
        using var doc=JsonDocument.Parse(current);
        var legacyParts=new List<string>
        {
            $"\"Version\":1",
            $"\"Difficulty\":\"{state.Difficulty}\""
        };
        foreach(var name in new[]{"Species","Traits","Alleles","Genotypes","Detections"})
        {
            Assert.True(doc.RootElement.TryGetProperty(name,out var element));
            legacyParts.Add($"\"{name}\":{element.GetRawText()}");
        }
        string legacyJson="{"+string.Join(",",legacyParts)+"}";
        Assert.True(CodexSaveStateCodec.TryDecodeLegacyV1(legacyJson,out var legacy));
        Assert.NotNull(legacy);
        var migrated=CodexSaveStateCodec.MigrateV1ToCurrent(legacy!);
        Assert.Equal(CodexSaveState.CurrentVersion,migrated.Version);
        Assert.Single(migrated.Genotypes);
        Assert.NotEmpty(migrated.Alleles);
        Assert.NotEmpty(migrated.Detections);
        string migratedEncoded=CodexSaveStateCodec.Encode(migrated);

        var session=new CodexSession();
        session.LoadHost(migrated,true,"r04-legacy");
        foreach(var difficulty in GeneticsVisibility.All)
        {
            Assert.True(session.SetDifficulty(difficulty) is CodexMutationResult.Applied or CodexMutationResult.NoChange);
            var material=CodexPresentation.BuildMaterial(fixture.Lookup,"Tulip Seeds",fixture.Catalog,
                fixture.Core.Query,session.State,difficulty,fixture.Text,null);
            bool visible=difficulty is ResearchDifficulty.Casual or ResearchDifficulty.Normal;
            if(visible)
            {
                AssertLocusGenotypeRows(fixture,material.Detail);
            }
            else
            {
                Assert.Equal(fixture.Text.Text("codex.state.restricted"),RowValue(material.Detail.Sections,
                    fixture.Text.Text("material.field.genotype")));
                Assert.DoesNotContain(fixture.GenotypeText,MaterialText(material.Detail),StringComparison.Ordinal);
            }
            Assert.Single(session.State!.Genotypes);
            Assert.Equal(state.Alleles.Count,session.State.Alleles.Count);
            Assert.Equal(state.Detections.Count,session.State.Detections.Count);
        }
        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Normal));
        Assert.Equal(migratedEncoded,CodexSaveStateCodec.Encode(session.State!));

        // 品种登记条件未在本阶段解耦：仍要求已掌握完整基因型且当前难度允许可见基因型。
        var unmastered=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        var mastered=new CodexSaveState {Difficulty=ResearchDifficulty.Normal};
        Assert.True(CodexDiscovery.RecordDetection(mastered,fixture.Tracked.Record.MaterialId!,fixture.Tracked,
            fixture.Catalog,fixture.Core.Query));
        Assert.Equal(VarietyMutationStatus.GenotypeNotKnown,VarietyPresentation.RegistrationVisibilityFailure(
            fixture.Record,unmastered,fixture.Catalog,fixture.Core.Query,ResearchDifficulty.Normal));
        Assert.Null(VarietyPresentation.RegistrationVisibilityFailure(fixture.Record,mastered,
            fixture.Catalog,fixture.Core.Query,ResearchDifficulty.Normal));
        Assert.Null(VarietyPresentation.RegistrationVisibilityFailure(fixture.Record,mastered,
            fixture.Catalog,fixture.Core.Query,ResearchDifficulty.Casual));
        Assert.Equal(VarietyMutationStatus.GenotypeNotVisible,VarietyPresentation.RegistrationVisibilityFailure(
            fixture.Record,mastered,fixture.Catalog,fixture.Core.Query,ResearchDifficulty.Hard));
        Assert.Equal(VarietyMutationStatus.GenotypeNotVisible,VarietyPresentation.RegistrationVisibilityFailure(
            fixture.Record,mastered,fixture.Catalog,fixture.Core.Query,ResearchDifficulty.Hardcore));
    }
}
