using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B9VarietyPresentationUiTests
{
    private static GeneticRecord Mutated(GeneticRecord record,GeneticsCatalog catalog)
    {
        var locus=catalog.Schemas.Single(schema=>schema.Identity==record.Material.Identity.Schema)
            .Loci.First(item=>item.Alleles.Count>=2&&record.Material.Genes.ContainsKey(item.Id));
        var alleles=record.Material.Genes[locus.Id].ToArray();
        string original=alleles[0];
        alleles[0]=locus.Alleles.First(allele=>allele.Id!=original).Id;
        return B2TestSupport.WithGenes(record,(locus.Id,alleles));
    }

    private static void AssertLocusGenotypeRows(PresentationSection section,GeneticRecord record,
        GeneticsBrowserText text)
    {
        Assert.True(CodexPresentation.TryGetActualGenes(record,out var genes));
        foreach(var gene in genes)
        {
            var row=Assert.Single(section.Rows,item=>item.Label==text.LocusName(gene.LocusId));
            Assert.Equal(string.Join("/",gene.Alleles),row.Value);
        }
        Assert.DoesNotContain(section.Rows,row=>row.Label==text.Text("material.field.genotype"));
        Assert.DoesNotContain(section.Rows,row=>row.Label==text.Text("material.field.alleles"));
    }

    [Fact]
    public void VarietyMatchAndDetailsRespectGeneticsVisibilityWithoutHiddenProbe()
    {
        var (core,catalog)=B9VarietySupport.Official();
        string speciesId=B2TestSupport.SpeciesId("parsnip");
        var record=core.InitialMaterials.Create(speciesId);
        var registry=new VarietyRegistry(new VarietySaveState());
        var variety=B9VarietySupport.Register(registry,record,catalog,core.Query,"Golden Parsnip",11,
            B9VarietySupport.IdGenerator(1));
        VarietyGenotypeLookup lookup=(species,key)=>registry.FindByGenotype(species,key);
        var text=B2TestSupport.EnglishText();
        var lookupEntity=B9VarietySupport.Lookup(core,catalog,record,"m-1");

        var masteredNormal=new CodexSaveState{Difficulty=ResearchDifficulty.Normal};
        B9VarietySupport.MasterGenotype(core,catalog,masteredNormal,record,"m-1");
        var unmasteredNormal=new CodexSaveState{Difficulty=ResearchDifficulty.Normal};
        var masteredHardcore=new CodexSaveState{Difficulty=ResearchDifficulty.Hardcore};
        B9VarietySupport.MasterGenotype(core,catalog,masteredHardcore,record,"m-1");

        var normalPresentation=VarietyPresentation.ForMaterial("m-1",record,masteredNormal,catalog,core.Query,
            ResearchDifficulty.Normal,lookup);
        Assert.True(normalPresentation.Allowed);
        Assert.True(normalPresentation.GenotypeKnown);
        Assert.Equal("Golden Parsnip",normalPresentation.VarietyName);
        var unmasteredPresentation=VarietyPresentation.ForMaterial("m-1",record,unmasteredNormal,catalog,core.Query,
            ResearchDifficulty.Normal,lookup);
        Assert.True(unmasteredPresentation.Allowed);
        Assert.True(unmasteredPresentation.GenotypeKnown);
        Assert.Equal("Golden Parsnip",unmasteredPresentation.VarietyName);
        var hardcorePresentation=VarietyPresentation.ForMaterial("m-1",record,masteredHardcore,catalog,core.Query,
            ResearchDifficulty.Hardcore,lookup);
        Assert.False(hardcorePresentation.Allowed);
        Assert.False(hardcorePresentation.GenotypeKnown);
        Assert.Null(hardcorePresentation.VarietyName);

        var visible=CodexPresentation.BuildMaterial(lookupEntity,"Parsnip Seeds",catalog,core.Query,
            masteredNormal,ResearchDifficulty.Normal,text,null,variety:normalPresentation);
        Assert.Contains("Variety: Golden Parsnip",visible.TooltipSuffix!,StringComparison.Ordinal);
        Assert.Contains(visible.Detail.Sections,section=>section.Rows.Any(row=>
            row.Label==text.Text("material.field.variety")&&row.Value.Contains("Golden Parsnip",StringComparison.Ordinal)));
        var visibleWithoutMastery=CodexPresentation.BuildMaterial(lookupEntity,"Parsnip Seeds",catalog,core.Query,
            unmasteredNormal,ResearchDifficulty.Normal,text,null,variety:unmasteredPresentation);
        Assert.Contains("Variety: Golden Parsnip",visibleWithoutMastery.TooltipSuffix!,StringComparison.Ordinal);
        Assert.Contains(visibleWithoutMastery.Detail.Sections,section=>section.Rows.Any(row=>
            row.Label==text.Text("material.field.variety")&&row.Value.Contains("Golden Parsnip",StringComparison.Ordinal)));
        Assert.DoesNotContain("Not yet mastered",visibleWithoutMastery.TooltipSuffix!,StringComparison.Ordinal);
        var hiddenHardcore=CodexPresentation.BuildMaterial(lookupEntity,"Parsnip Seeds",catalog,core.Query,
            masteredHardcore,ResearchDifficulty.Hardcore,text,null,variety:hardcorePresentation);
        Assert.DoesNotContain("Golden Parsnip",hiddenHardcore.TooltipSuffix!,StringComparison.Ordinal);
        Assert.Equal(text.Text("codex.state.restricted"),
            B9VarietySupport.FindRowValue(hiddenHardcore.Detail.Sections,text.Text("material.field.variety")));

        // 普通非遗传物品保持原版行为：无品种行、无悬停后缀。
        var unbound=CodexPresentation.BuildMaterial(new HostMaterialEntityLookup(HostMaterialLookupStatus.Unbound),
            "Stone",catalog,core.Query,masteredNormal,ResearchDifficulty.Normal,text,null,variety:normalPresentation);
        Assert.False(unbound.Available);
        Assert.Null(unbound.TooltipSuffix);
        Assert.Equal(text.Text("material.status.unbound"),unbound.Detail.StatusLabel);

        // 种质资源库展示与搜索：隐藏基因型时不泄露品种名称。
        var bankRecord=new HostGeneBankRecord("rec-1","m-1",1,"(O)472","Parsnip Seeds",0,null,false,lookupEntity);
        var bankVisible=GeneBankPresentation.BuildRecords(new[]{bankRecord},catalog,core.Query,masteredNormal,
            ResearchDifficulty.Normal,text,varietyLookup:lookup).Single();
        Assert.Equal("Golden Parsnip",bankVisible.VisibleVarietyName);
        Assert.Contains("Golden Parsnip",bankVisible.SearchText,StringComparison.Ordinal);
        Assert.True(B9VarietySupport.ContainsText(bankVisible.Detail.Sections,"Golden Parsnip"));
        var bankItem=new GeneBankRecordItem(bankVisible,false,text);
        Assert.Contains("Golden Parsnip",bankItem.DisplayLine,StringComparison.Ordinal);
        Assert.Contains("Golden Parsnip",bankItem.Summary,StringComparison.Ordinal);
        var bankVisibleWithoutMastery=GeneBankPresentation.BuildRecords(new[]{bankRecord},catalog,core.Query,
            unmasteredNormal,ResearchDifficulty.Normal,text,varietyLookup:lookup).Single();
        Assert.Equal("Golden Parsnip",bankVisibleWithoutMastery.VisibleVarietyName);
        Assert.Contains("Golden Parsnip",bankVisibleWithoutMastery.SearchText,StringComparison.Ordinal);
        var visibleBankItem=new GeneBankRecordItem(bankVisibleWithoutMastery,false,text);
        Assert.Contains("Golden Parsnip",visibleBankItem.DisplayLine,StringComparison.Ordinal);
        Assert.Contains("Golden Parsnip",visibleBankItem.Summary,StringComparison.Ordinal);
        var bankHardcore=GeneBankPresentation.BuildRecords(new[]{bankRecord},catalog,core.Query,masteredHardcore,
            ResearchDifficulty.Hardcore,text,varietyLookup:lookup).Single();
        Assert.Null(bankHardcore.VisibleVarietyName);
        Assert.DoesNotContain("Golden Parsnip",bankHardcore.SearchText,StringComparison.Ordinal);

        // 育种预测名称仅在允许展示基因型的难度返回。
        Assert.Equal("Golden Parsnip",VarietyPresentation.ResolvePredictionName(record,catalog,core.Query,
            ResearchDifficulty.Casual,lookup));
        Assert.Equal("Golden Parsnip",VarietyPresentation.ResolvePredictionName(record,catalog,core.Query,
            ResearchDifficulty.Normal,lookup));
        Assert.Null(VarietyPresentation.ResolvePredictionName(record,catalog,core.Query,
            ResearchDifficulty.Hard,lookup));
        Assert.Null(VarietyPresentation.ResolvePredictionName(record,catalog,core.Query,
            ResearchDifficulty.Hardcore,lookup));
        Assert.Null(VarietyPresentation.ResolvePredictionName(Mutated(record,catalog),catalog,core.Query,
            ResearchDifficulty.Normal,lookup));

        // 品种详情：难度过滤遗传结构、倍性、基因型、表型数值与用途评价；市场价值说明实际支持范围且不是登记奖励。
        var rules=B74TestSupport.OfficialRules();
        var service=B72TestSupport.OfficialService();
        var casual=VarietyPresentation.BuildDetail(variety,lookupEntity,"(O)472","vegetable",catalog,core.Query,
            masteredNormal,ResearchDifficulty.Casual,text,service,rules,EvaluationAuthority.HostAuthoritative,"save-test");
        Assert.True(casual.Available);
        var casualStructure=casual.Sections.Single(section=>section.Header==text.Text("variety.section.structure"));
        Assert.Contains(casualStructure.Rows,row=>row.Label.StartsWith("Chromosome ",StringComparison.Ordinal)&&
            row.Value.Contains("Length",StringComparison.Ordinal));
        Assert.DoesNotContain(casualStructure.Rows,row=>row.Value==text.Text("codex.state.restricted"));
        AssertLocusGenotypeRows(casualStructure,record,text);
        Assert.True(B9VarietySupport.ContainsText(casual.Sections,text.Text("variety.detail.market-value-note")));
        Assert.Contains(casual.Sections.SelectMany(section=>section.Rows),row=>
            row.Value.Contains("final sale price = vanilla final sale price × multiplier",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(casual.Sections.SelectMany(section=>section.Rows),row=>
            row.Value.Contains("not yet applied",StringComparison.OrdinalIgnoreCase));
        Assert.Contains(casual.Sections,section=>section.Header==text.Text("material.section.evaluation")&&
            section.Rows.Any(row=>row.Label!=text.Text("material.section.evaluation")));

        var normalDetail=VarietyPresentation.BuildDetail(variety,lookupEntity,"(O)472","vegetable",catalog,core.Query,
            masteredNormal,ResearchDifficulty.Normal,text,service,rules,EvaluationAuthority.HostAuthoritative,"save-test");
        Assert.True(normalDetail.Available);
        Assert.Equal(text.Text("codex.state.restricted"),
            B9VarietySupport.FindRowValue(normalDetail.Sections,text.Text("variety.field.chromosomes")));

        var hardNoMaterial=VarietyPresentation.BuildDetail(variety,null,null,null,catalog,core.Query,
            masteredNormal,ResearchDifficulty.Hard,text,service,rules,
            EvaluationAuthority.HostAuthoritative,"save-test");
        var hardDetail=VarietyPresentation.BuildDetail(variety,lookupEntity,"(O)472","vegetable",catalog,core.Query,
            masteredNormal,ResearchDifficulty.Hard,text,service,rules,EvaluationAuthority.HostAuthoritative,"save-test");
        Assert.False(hardDetail.Available);
        Assert.Equal(text.Text("variety.detail.unavailable.material"),hardDetail.Note);
        Assert.Equal(hardNoMaterial.Note,hardDetail.Note);
        Assert.Equal(hardNoMaterial.Sections.Count,hardDetail.Sections.Count);
        Assert.DoesNotContain(variety.GenotypeKey,JsonSerializer.Serialize(hardDetail.Sections),
            StringComparison.Ordinal);

        // 硬核隐藏已掌握遗传信息时，即使存在匹配材料也与“无合法材料”返回同一不可用状态，避免通过详情可用性探测隐藏匹配。
        var hardcoreDetail=VarietyPresentation.BuildDetail(variety,lookupEntity,"(O)472","vegetable",catalog,
            core.Query,masteredHardcore,ResearchDifficulty.Hardcore,text,service,rules,
            EvaluationAuthority.HostAuthoritative,"save-test");
        var hardcoreNoMaterial=VarietyPresentation.BuildDetail(variety,null,null,null,catalog,core.Query,
            masteredHardcore,ResearchDifficulty.Hardcore,text,service,rules,
            EvaluationAuthority.HostAuthoritative,"save-test");
        Assert.False(hardcoreDetail.Available);
        Assert.Equal(text.Text("variety.detail.unavailable.material"),hardcoreDetail.Note);
        Assert.Equal(hardcoreNoMaterial.Note,hardcoreDetail.Note);
        Assert.Equal(hardcoreNoMaterial.Sections.Count,hardcoreDetail.Sections.Count);
        Assert.Single(hardcoreDetail.Sections);
        Assert.Equal(VarietyPresentation.FormatRegisteredDay(variety.RegisteredDay,text),
            B9VarietySupport.FindRowValue(hardcoreDetail.Sections,text.Text("variety.field.registered")));
        Assert.DoesNotContain("Golden Parsnip",hardcoreDetail.Sections.SelectMany(section=>section.Rows)
            .Where(row=>row.Label!=text.Text("variety.field.name")).Select(row=>row.Value));
        Assert.DoesNotContain(variety.GenotypeKey,JsonSerializer.Serialize(hardcoreDetail.Sections),
            StringComparison.Ordinal);

        // 普通难度不使用 Mastered 检测记录作为前置：未掌握知识但实际基因型可见时详情正常可读。
        var normalUnmasteredDetail=VarietyPresentation.BuildDetail(variety,lookupEntity,"(O)472","vegetable",catalog,
            core.Query,unmasteredNormal,ResearchDifficulty.Normal,text,service,rules,
            EvaluationAuthority.HostAuthoritative,"save-test");
        var normalUnmasteredNoMaterial=VarietyPresentation.BuildDetail(variety,null,null,null,catalog,core.Query,
            unmasteredNormal,ResearchDifficulty.Normal,text,service,rules,
            EvaluationAuthority.HostAuthoritative,"save-test");
        Assert.True(normalUnmasteredDetail.Available);
        AssertLocusGenotypeRows(normalUnmasteredDetail.Sections.Single(section=>
            section.Header==text.Text("variety.section.structure")),record,text);
        Assert.Contains(normalUnmasteredDetail.Sections.SelectMany(section=>section.Rows),row=>
            row.Value.Contains("final sale price = vanilla final sale price",StringComparison.OrdinalIgnoreCase));
        Assert.False(normalUnmasteredNoMaterial.Available);
        Assert.Equal(text.Text("variety.detail.unavailable.material"),normalUnmasteredNoMaterial.Note);

        // 无合法材料/无内容/身份不匹配：给出不可用状态，不反序列化虚构基因型。
        var noMaterial=VarietyPresentation.BuildDetail(variety,null,null,null,catalog,core.Query,masteredNormal,
            ResearchDifficulty.Normal,text,service,rules,EvaluationAuthority.HostAuthoritative,"save-test");
        Assert.False(noMaterial.Available);
        Assert.Equal(text.Text("variety.detail.unavailable.material"),noMaterial.Note);
        Assert.Single(noMaterial.Sections);
        var noContent=VarietyPresentation.BuildDetail(variety,null,null,null,null,null,masteredNormal,
            ResearchDifficulty.Normal,text,null,null,EvaluationAuthority.HostAuthoritative,"save-test");
        Assert.False(noContent.Available);
        var mismatchLookup=B9VarietySupport.Lookup(core,catalog,Mutated(record,catalog),"m-2");
        var mismatch=VarietyPresentation.BuildDetail(variety,mismatchLookup,"(O)472","vegetable",catalog,core.Query,
            masteredNormal,ResearchDifficulty.Normal,text,service,rules,EvaluationAuthority.HostAuthoritative,"save-test");
        Assert.False(mismatch.Available);
        Assert.Equal(text.Text("variety.detail.unavailable.mismatch"),mismatch.Note);
    }

    [Fact]
    public void RegistrationVisibilityGateBlocksHiddenGenotypesBeforeDuplicateLookup()
    {
        var (core,catalog)=B9VarietySupport.Official();
        var record=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var masteredNormal=new CodexSaveState{Difficulty=ResearchDifficulty.Normal};
        B9VarietySupport.MasterGenotype(core,catalog,masteredNormal,record,"m-1");
        var unmasteredNormal=new CodexSaveState{Difficulty=ResearchDifficulty.Normal};
        var masteredHardcore=new CodexSaveState{Difficulty=ResearchDifficulty.Hardcore};
        B9VarietySupport.MasterGenotype(core,catalog,masteredHardcore,record,"m-1");
        var text=B2TestSupport.EnglishText();

        // R05：普通难度可见但尚未掌握完整基因型时返回独立原因，不再与困难/硬核不可见混淆。
        Assert.Equal(VarietyMutationStatus.GenotypeNotKnown,
            VarietyPresentation.RegistrationVisibilityFailure(record,unmasteredNormal,catalog,core.Query,
                ResearchDifficulty.Normal));
        Assert.Equal(VarietyMutationStatus.GenotypeNotVisible,
            VarietyPresentation.RegistrationVisibilityFailure(record,masteredHardcore,catalog,core.Query,
                ResearchDifficulty.Hardcore));
        Assert.Equal(VarietyMutationStatus.GenotypeNotVisible,
            VarietyPresentation.RegistrationVisibilityFailure(record,new CodexSaveState{Difficulty=ResearchDifficulty.Hard},
                catalog,core.Query,ResearchDifficulty.Hard));
        Assert.Null(VarietyPresentation.RegistrationVisibilityFailure(record,masteredNormal,catalog,core.Query,
            ResearchDifficulty.Normal));
        Assert.Null(VarietyPresentation.RegistrationVisibilityFailure(record,masteredNormal,catalog,core.Query,
            ResearchDifficulty.Casual));
        Assert.Equal(VarietyMutationStatus.GenotypeNotVisible,
            VarietyPresentation.RegistrationVisibilityFailure(record,masteredNormal,catalog,core.Query,
                ResearchDifficulty.Hard));
        Assert.Equal(VarietyMutationStatus.Unavailable,
            VarietyPresentation.RegistrationVisibilityFailure(record,masteredNormal,null,core.Query,
                ResearchDifficulty.Normal));

        Assert.Equal(text.Text("variety.error.genotype-not-visible"),
            VarietyFeedbackFormatter.Describe(new(VarietyMutationStatus.GenotypeNotVisible),text));
        Assert.Equal(text.Text("variety.error.genotype-not-known"),
            VarietyFeedbackFormatter.Describe(new(VarietyMutationStatus.GenotypeNotKnown),text));
        var chinese=B2TestSupport.ChineseText();
        Assert.Equal(chinese.Text("variety.error.genotype-not-visible"),
            VarietyFeedbackFormatter.Describe(new(VarietyMutationStatus.GenotypeNotVisible),chinese));
        Assert.Equal(chinese.Text("variety.error.genotype-not-known"),
            VarietyFeedbackFormatter.Describe(new(VarietyMutationStatus.GenotypeNotKnown),chinese));
        Assert.NotEqual(text.Text("variety.error.genotype-not-visible"),
            chinese.Text("variety.error.genotype-not-visible"));
        Assert.NotEqual(text.Text("variety.error.genotype-not-known"),
            chinese.Text("variety.error.genotype-not-known"));
        Assert.NotEqual(text.Text("variety.error.genotype-not-visible"),
            text.Text("variety.error.genotype-not-known"));
    }

    [Fact]
    public void BreedingPredictionResultDetailsShowVisibleVarietyNamesAndRespectRestrictions()
    {
        var env=new B4PredictionEnv();
        var record=env.Record(("A",new[]{"A","a"}),("B",new[]{"B","b"}));
        var parent=B2TestSupport.TrackMaterial(env.Core,record,"p1",1,"b9-breed");
        var registry=new VarietyRegistry(new VarietySaveState());
        var variety=B9VarietySupport.Register(registry,record,env.Catalog,env.Core.Query,"B4 Elite",2,
            B9VarietySupport.IdGenerator(70));
        var state=env.MasterState(ResearchDifficulty.Normal,("p1",parent.Record));
        var items=new[]
        {
            B4ViewModelHarness.Item(1,"Seedling A",2,false,true,"p1",parent,
                speciesId:B4PredictionEnv.SpeciesId,qualifiedItemId:"(O)DemoB4Seedling")
        };
        var source=new BreedingViewSource(HostBreedingReadStatus.Available,null,0,0,5,true,false,null,
            Array.Empty<HostBreedingBatchView>(),items,state,ResearchDifficulty.Normal,1,2);
        var operations=new B4FakeBreedingOperations();
        VarietyGenotypeLookup lookup=(species,key)=>registry.FindByGenotype(species,key);
        var vm=new BreedingWorkbenchViewModel(()=>source,env.Core.Query,env.Catalog,env.Config,env.Text,operations,
            varietyNameResolver:candidate=>VarietyPresentation.ResolvePredictionName(candidate,env.Catalog,
                env.Core.Query,source.Difficulty,lookup),skillLevelProvider:()=>10);
        vm.SelectPage(vm.Pages[3]);
        vm.SelectFirst(vm.Entries.Single(entry=>entry.Item.SlotIndex==1));
        vm.RunPrediction();
        Assert.True(vm.HasPrediction);
        Assert.NotEmpty(vm.PredictionGenotypeRows);
        Assert.Contains(vm.PredictionGenotypeRows,row=>row.DisplayLine.Contains("B4 Elite",StringComparison.Ordinal));
        Assert.All(vm.PredictionGenotypeRows.Where(row=>row.DisplayLine.Contains("B4 Elite",StringComparison.Ordinal)),
            row=>Assert.Contains(variety.Name,row.DisplayLine,StringComparison.Ordinal));

        // 受限难度不提供预测基因型结果，也不泄露已登记品种名称。
        var hardState=env.MasterState(ResearchDifficulty.Hard,("p1",parent.Record));
        source=source with {Difficulty=ResearchDifficulty.Hard,CodexRevision=3,CodexState=hardState};
        vm.Refresh();
        vm.SelectPage(vm.Pages[3]);
        vm.SelectFirst(vm.Entries.Single(entry=>entry.Item.SlotIndex==1));
        vm.RunPrediction();
        Assert.Empty(vm.PredictionGenotypeRows);
        Assert.DoesNotContain(vm.PredictionOutcomeRows,row=>row.DisplayLine.Contains("B4 Elite",StringComparison.Ordinal));
    }

    private sealed class FakeVarietyUi : IVarietyPageOperations
    {
        internal List<VarietyRecord> Records {get;}=new();
        internal List<VarietyCandidateMaterialView> Candidates {get;}=new();
        internal Dictionary<string,VarietyRecord> CandidateIdentities {get;}=new(StringComparer.Ordinal);
        internal VarietyViewMode Mode {get;set;}=VarietyViewMode.Ready;
        internal string ReadOnlyReason {get;set;}="";
        internal GeneticsBrowserText Text {get;set;}=B2TestSupport.EnglishText();
        internal int RegisterCalls,RenameCalls,UnregisterCalls;
        private int nextId=100;

        internal VarietyPageSource Source()=>new()
        {
            Mode=Mode,
            ReadOnlyReason=ReadOnlyReason,
            Varieties=Records.ToArray(),
            Candidates=Candidates.ToArray(),
            DetailBuilder=record=>new VarietyDetailView(true,string.Empty,new[]
            {
                new PresentationSection("Overview",new[]
                {
                    new PresentationRow("Name",record.Name),
                    new PresentationRow("Species",Text.DisplaySpeciesName(record.SpeciesId))
                })
            })
        };

        public VarietyMutationResult Register(string candidateId,string? name)
        {
            RegisterCalls++;
            if(Mode!=VarietyViewMode.Ready)return new(VarietyMutationStatus.ReadOnly);
            if(!VarietyNameRules.TryNormalize(name,out var normalized,out var nameError))
                return new(VarietyNameRules.ToMutationStatus(nameError));
            if(!CandidateIdentities.TryGetValue(candidateId,out var identity))return new(VarietyMutationStatus.InvalidMaterial);
            var existing=Records.FirstOrDefault(record=>record.SpeciesId==identity.SpeciesId&&
                record.GenotypeKey==identity.GenotypeKey);
            if(existing!=null)return new(VarietyMutationStatus.Duplicate,existing);
            var created=identity with {VarietyId=B9VarietySupport.VarietyId(nextId++),Name=normalized};
            Records.Add(created);
            return new(VarietyMutationStatus.Registered,created);
        }

        public VarietyMutationResult Rename(string varietyId,string? name)
        {
            RenameCalls++;
            if(Mode!=VarietyViewMode.Ready)return new(VarietyMutationStatus.ReadOnly);
            if(!VarietyNameRules.TryNormalize(name,out var normalized,out var nameError))
                return new(VarietyNameRules.ToMutationStatus(nameError));
            int index=Records.FindIndex(record=>record.VarietyId==varietyId);
            if(index<0)return new(VarietyMutationStatus.NotFound);
            if(Records[index].Name==normalized)return new(VarietyMutationStatus.NoChange,Records[index]);
            var updated=Records[index] with {Name=normalized};
            Records[index]=updated;
            return new(VarietyMutationStatus.Renamed,updated);
        }

        public VarietyMutationResult Unregister(string varietyId)
        {
            UnregisterCalls++;
            if(Mode!=VarietyViewMode.Ready)return new(VarietyMutationStatus.ReadOnly);
            int index=Records.FindIndex(record=>record.VarietyId==varietyId);
            if(index<0)return new(VarietyMutationStatus.NotFound);
            var removed=Records[index];
            Records.RemoveAt(index);
            return new(VarietyMutationStatus.Removed,removed);
        }
    }

    private static FakeVarietyUi CreateFakeUi()
    {
        var text=B2TestSupport.EnglishText();
        var fake=new FakeVarietyUi{Text=text};
        string parsnip=B2TestSupport.SpeciesId("parsnip");
        string strawberry=BaseOfficialContent.StrawberrySpeciesId;
        fake.Records.AddRange(new[]
        {
            new VarietyRecord(B9VarietySupport.VarietyId(1),parsnip,"genotype-secret-alpha","Alpha",1),
            new VarietyRecord(B9VarietySupport.VarietyId(2),strawberry,"genotype-secret-beta","Beta",2),
            new VarietyRecord(B9VarietySupport.VarietyId(3),"ThirdParty.Missing","genotype-secret-gamma","Gamma",3)
        });
        fake.Candidates.AddRange(new[]
        {
            new VarietyCandidateMaterialView("slot:0","Parsnip Seeds ×2",""),
            new VarietyCandidateMaterialView("slot:1","Strawberry Seeds ×5","")
        });
        fake.CandidateIdentities["slot:0"]=new VarietyRecord("",parsnip,"genotype-secret-alpha","",0);
        fake.CandidateIdentities["slot:1"]=new VarietyRecord("",strawberry,"genotype-secret-new","",0);
        return fake;
    }

    [Fact]
    public void VarietyPageViewModelSupportsListSearchFilterDetailRegistrationRenameAndUnregister()
    {
        var fake=CreateFakeUi();
        var vm=new VarietyPageViewModel(fake.Source,fake,fake.Text);

        Assert.Equal(3,vm.Entries.Count);
        Assert.Equal(new[]{"Alpha","Beta","Gamma"},vm.Entries.Select(item=>item.Name).ToArray());
        Assert.Equal(4,vm.SpeciesFilters.Count);
        Assert.Equal("All species",vm.SpeciesFilters[0].Name);
        Assert.True(vm.SpeciesFilters[0].Selected);
        Assert.Contains("Unknown species",vm.Entries.Single(item=>item.Name=="Gamma").SpeciesName);
        Assert.Contains("Day 1",vm.Entries[0].DisplayLine,StringComparison.Ordinal);
        Assert.True(vm.HasSelectedVariety);
        Assert.Equal("Alpha",vm.SelectedVarietyTitle);
        Assert.Equal("Alpha",vm.RenameText);
        Assert.True(B9VarietySupport.ContainsText(vm.SelectedSections,"Alpha"));
        Assert.False(vm.IsEmpty);
        Assert.False(vm.HasPendingUnregister);

        vm.SearchText="BE";
        Assert.Single(vm.Entries);
        Assert.Equal("Beta",vm.Entries[0].Name);
        Assert.Equal("Beta",vm.SelectedVarietyTitle);
        vm.SearchText="genotype-secret";
        Assert.Empty(vm.Entries);
        Assert.True(vm.IsEmpty);
        Assert.False(vm.HasSelectedVariety);
        Assert.Equal(fake.Text.Text("variety.empty.filtered"),vm.EmptyMessage);
        vm.SearchText="";
        Assert.Equal(3,vm.Entries.Count);

        var strawberryFilter=vm.SpeciesFilters.Single(option=>option.SpeciesId==BaseOfficialContent.StrawberrySpeciesId);
        vm.SelectSpecies(strawberryFilter);
        Assert.Single(vm.Entries);
        Assert.Equal("Beta",vm.Entries[0].Name);
        Assert.True(strawberryFilter.Selected);
        vm.SelectSpecies(vm.SpeciesFilters[0]);
        var missingFilter=vm.SpeciesFilters.Single(option=>option.SpeciesId=="ThirdParty.Missing");
        vm.SelectSpecies(missingFilter);
        Assert.Single(vm.Entries);
        Assert.Equal("Gamma",vm.Entries[0].Name);
        Assert.Equal("Unknown species",vm.Entries[0].SpeciesName);
        vm.SearchText="no-such";
        Assert.True(vm.IsEmpty);
        vm.SearchText="";
        vm.SelectSpecies(vm.SpeciesFilters[0]);

        // 选择材料并登记新品种。
        vm.SelectCandidate(vm.Candidates[1]);
        Assert.True(vm.HasSelectedCandidate);
        Assert.Contains("Strawberry Seeds",vm.SelectedCandidateLine,StringComparison.Ordinal);
        vm.NewName="  Delta  ";
        vm.RegisterSelected();
        Assert.Equal(1,fake.RegisterCalls);
        Assert.Equal(4,fake.Records.Count);
        Assert.Contains("Registered variety",vm.RegisterFeedback,StringComparison.Ordinal);
        Assert.Contains("Delta",vm.RegisterFeedback,StringComparison.Ordinal);
        Assert.Equal("Delta",vm.SelectedVarietyTitle);
        Assert.Equal(string.Empty,vm.NewName);
        Assert.Equal(4,vm.Entries.Count);

        // 重复登记返回已有记录且不创建重复身份。
        vm.SelectCandidate(vm.Candidates[1]);
        vm.NewName="Another Name";
        vm.RegisterSelected();
        Assert.Equal(2,fake.RegisterCalls);
        Assert.Equal(4,fake.Records.Count);
        Assert.Contains("already registered",vm.RegisterFeedback,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Delta",vm.RegisterFeedback,StringComparison.Ordinal);

        // 名称校验反馈。
        vm.SelectCandidate(vm.Candidates[0]);
        foreach(var (invalid,expectedKey) in new[]
                {
                    ("", "variety.error.name-empty"),
                    (new string('x',VarietyContract.MaxNameLength+1),"variety.error.name-too-long"),
                    ("bad\nname","variety.error.name-invalid")
                })
        {
            vm.NewName=invalid;
            vm.RegisterSelected();
            Assert.Equal(fake.Text.Format(expectedKey,VarietyContract.MaxNameLength),vm.RegisterFeedback);
        }
        Assert.Equal(4,fake.Records.Count);

        // 重命名：ID 保持不变，列表与详情更新。
        vm.SelectEntry(vm.Entries.Single(item=>item.Name=="Beta"));
        string betaId=fake.Records.Single(record=>record.Name=="Beta").VarietyId;
        vm.RenameText="  Beta Prime  ";
        vm.RenameSelected();
        Assert.Equal(1,fake.RenameCalls);
        Assert.Contains("Renamed variety",vm.OperationFeedback,StringComparison.Ordinal);
        Assert.Equal("Beta Prime",vm.SelectedVarietyTitle);
        Assert.Equal(betaId,fake.Records.Single(record=>record.Name=="Beta Prime").VarietyId);
        vm.RenameText="   ";
        vm.RenameSelected();
        Assert.Equal(fake.Text.Text("variety.error.name-empty"),vm.OperationFeedback);

        // 注销确认：说明只移除登记，不删除遗传材料；取消不调用操作。
        vm.RequestUnregister();
        Assert.True(vm.HasPendingUnregister);
        Assert.Contains("Beta Prime",vm.PendingUnregisterText,StringComparison.Ordinal);
        Assert.Contains("removes only the variety registration",vm.PendingUnregisterText,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not deleted",vm.PendingUnregisterText,StringComparison.OrdinalIgnoreCase);
        int callsBefore=fake.UnregisterCalls;
        vm.CancelUnregister();
        Assert.False(vm.HasPendingUnregister);
        Assert.Equal(callsBefore,fake.UnregisterCalls);
        Assert.Equal(4,fake.Records.Count);
        vm.RequestUnregister();
        vm.ConfirmUnregister();
        Assert.Equal(1,fake.UnregisterCalls);
        Assert.Equal(3,fake.Records.Count);
        Assert.Contains("Unregistered variety",vm.OperationFeedback,StringComparison.Ordinal);
        Assert.DoesNotContain(fake.Records,record=>record.VarietyId==betaId);
        Assert.False(vm.HasPendingUnregister);

        // 空列表状态与只读/损坏状态。
        var emptyFake=new FakeVarietyUi{Text=fake.Text};
        var emptyVm=new VarietyPageViewModel(emptyFake.Source,emptyFake,emptyFake.Text);
        Assert.True(emptyVm.IsEmpty);
        Assert.Equal(fake.Text.Text("variety.empty.none"),emptyVm.EmptyMessage);
        Assert.Empty(emptyVm.Candidates);
        Assert.True(emptyVm.IsCandidateEmpty);
        emptyVm.NewName="No candidate";
        emptyVm.RegisterSelected();
        Assert.Equal(fake.Text.Text("variety.error.no-candidate"),emptyVm.RegisterFeedback);
        Assert.Equal(0,emptyFake.RegisterCalls);

        var readOnlyFake=CreateFakeUi();
        readOnlyFake.Mode=VarietyViewMode.ReadOnly;
        readOnlyFake.ReadOnlyReason="Corrupt variety save";
        var readOnlyVm=new VarietyPageViewModel(readOnlyFake.Source,readOnlyFake,readOnlyFake.Text);
        Assert.True(readOnlyVm.IsReadOnly);
        Assert.False(readOnlyVm.CanModify);
        Assert.Equal("Corrupt variety save",readOnlyVm.ReadOnlyReason);
        Assert.Equal(3,readOnlyVm.Entries.Count);
        readOnlyVm.SelectCandidate(readOnlyVm.Candidates[0]);
        readOnlyVm.NewName="Blocked";
        readOnlyVm.RegisterSelected();
        Assert.Equal(fake.Text.Text("variety.error.readonly"),readOnlyVm.RegisterFeedback);
        Assert.Equal(0,readOnlyFake.RegisterCalls);
        readOnlyVm.RenameText="Blocked";
        readOnlyVm.RenameSelected();
        Assert.Equal(fake.Text.Text("variety.error.readonly"),readOnlyVm.OperationFeedback);
        Assert.Equal(0,readOnlyFake.RenameCalls);
        readOnlyVm.RequestUnregister();
        Assert.False(readOnlyVm.HasPendingUnregister);

        var unavailableFake=new FakeVarietyUi{Mode=VarietyViewMode.Unavailable,Text=fake.Text};
        var unavailableVm=new VarietyPageViewModel(unavailableFake.Source,unavailableFake,unavailableFake.Text);
        Assert.True(unavailableVm.IsEmpty);
        Assert.Equal(fake.Text.Text("variety.unavailable"),unavailableVm.EmptyMessage);
        Assert.Equal(fake.Text.Text("variety.unavailable"),unavailableVm.ReadOnlyReason);
    }

    [Fact]
    public void MaterialDetailVarietyPanelAndCodexPageWiringRespectVisibilityAndLocalization()
    {
        var (core,catalog)=B9VarietySupport.Official();
        var record=core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip"));
        var lookupEntity=B9VarietySupport.Lookup(core,catalog,record,"m-1");
        var text=B2TestSupport.EnglishText();
        var registry=new VarietyRegistry(new VarietySaveState());
        var variety=B9VarietySupport.Register(registry,record,catalog,core.Query,"Panel Variety",6,
            B9VarietySupport.IdGenerator(1));
        var hidden=new MaterialVarietyPresentation(false,false,null);
        int registrations=0;
        string? attemptedName=null;
        var restrictedPanel=new VarietyMaterialPanel(text,name=>
        {
            registrations++;
            attemptedName=name;
            return new VarietyMutationResult(VarietyMutationStatus.Registered,
                variety with {Name=name});
        },hidden);
        Assert.Equal(text.Text("codex.state.restricted"),restrictedPanel.StatusText);
        restrictedPanel.NameInput="Typed Name";
        restrictedPanel.Register();
        Assert.Equal(1,registrations);
        Assert.Equal("Typed Name",attemptedName);
        Assert.Contains("Registered variety",restrictedPanel.Feedback,StringComparison.Ordinal);
        Assert.Equal(text.Text("codex.state.restricted"),restrictedPanel.StatusText);
        Assert.Equal(string.Empty,restrictedPanel.NameInput);

        var allowedPanel=new VarietyMaterialPanel(text,_=>new VarietyMutationResult(VarietyMutationStatus.Unavailable),
            new MaterialVarietyPresentation(true,true,null));
        Assert.Equal(text.Text("variety.state.unregistered"),allowedPanel.StatusText);
        var allowedRegistered=new VarietyMaterialPanel(text,name=>
        {
            return new VarietyMutationResult(VarietyMutationStatus.Registered,variety with {Name=name});
        },new MaterialVarietyPresentation(true,true,null));
        allowedRegistered.NameInput="New Panel Name";
        allowedRegistered.Register();
        Assert.Contains("New Panel Name",allowedRegistered.StatusText,StringComparison.Ordinal);
        Assert.Contains("Registered variety",allowedRegistered.Feedback,StringComparison.Ordinal);
        var duplicateHidden=new VarietyMaterialPanel(text,_=>new VarietyMutationResult(VarietyMutationStatus.Duplicate),
            new MaterialVarietyPresentation(true,false,null));
        duplicateHidden.NameInput="Again";
        duplicateHidden.Register();
        Assert.Equal(text.Text("variety.feedback.duplicate-hidden"),duplicateHidden.Feedback);

        var panel=new VarietyMaterialPanel(text,_=>new VarietyMutationResult(VarietyMutationStatus.Unavailable),
            new MaterialVarietyPresentation(true,true,variety.Name));
        var presentation=CodexPresentation.BuildMaterial(lookupEntity,"Parsnip Seeds",catalog,core.Query,
            new CodexSaveState{Difficulty=ResearchDifficulty.Normal},ResearchDifficulty.Normal,text,null,
            variety:new MaterialVarietyPresentation(true,true,variety.Name),varietyPanel:panel);
        Assert.True(presentation.Detail.HasVarietyPanel);
        Assert.True(presentation.Detail.HasVarietyStatus);
        Assert.Contains("Panel Variety",presentation.Detail.VarietyStatusText,StringComparison.Ordinal);
        int changed=0;
        presentation.Detail.PropertyChanged+=(_,args)=>{if(args.PropertyName==nameof(MaterialDetailViewModel.VarietyFeedback))changed++;};
        presentation.Detail.VarietyNameInput="Next Name";
        Assert.Equal("Next Name",presentation.Detail.VarietyNameInput);
        presentation.Detail.RegisterVariety();
        Assert.True(presentation.Detail.HasVarietyFeedback);
        Assert.True(changed>0);

        // Chinese localization symmetric and resolvable for new keys.
        var english=B2TestSupport.FileTranslator("default.json");
        var chinese=B2TestSupport.FileTranslator("zh.json");
        var englishKeys=LoadKeys("default.json");
        var chineseKeys=LoadKeys("zh.json");
        Assert.Equal(englishKeys.OrderBy(key=>key,StringComparer.Ordinal),
            chineseKeys.OrderBy(key=>key,StringComparer.Ordinal));
        foreach(var key in englishKeys.Where(key=>key.StartsWith("variety.",StringComparison.Ordinal)))
        {
            Assert.True(!string.IsNullOrWhiteSpace(english(key)),"default.json:"+key);
            Assert.True(!string.IsNullOrWhiteSpace(chinese(key)),"zh.json:"+key);
        }
        var zhVm=new VarietyPageViewModel(CreateFakeUi().Source,new FakeVarietyUi{Text=B2TestSupport.ChineseText()},
            B2TestSupport.ChineseText());
        Assert.Equal(B2TestSupport.ChineseText().Text("variety.title"),zhVm.Title);
        Assert.NotEqual(english("variety.title"),chinese("variety.title"));
        Assert.True(CodexPageReflectionAndViewBindingsAreComplete());
    }

    private static string[] LoadKeys(string file)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"i18n",file)));
        return document.RootElement.EnumerateObject().Select(property=>property.Name).ToArray();
    }

    private static bool CodexPageReflectionAndViewBindingsAreComplete()
    {
        var codexView=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"assets","views","Codex.sml"));
        var detailView=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"assets","views","MaterialDetail.sml"));
        foreach(var expected in new[]
                {
                    "IsCodexPage","IsVarietyPage","HasVarietyPage","OpenVarietiesPage()","VarietySpeciesFilters",
                    "SelectVarietySpecies(this)","VarietySearchText","VarietyEntries","SelectVarietyEntry(this)",
                    "VarietyEmptyMessage","VarietyCandidates","SelectVarietyCandidate(this)","VarietyNewName",
                    "RegisterSelectedVariety()","VarietyRenameText","RenameSelectedVariety()",
                    "RequestUnregisterVariety()","VarietyHasPendingUnregister","ConfirmUnregisterVariety()",
                    "CancelUnregisterVariety()","VarietySelectedSections","VarietyReadOnlyReason"
                })
            Assert.Contains(expected,codexView,StringComparison.Ordinal);
        foreach(var expected in new[]
                {
                    "HasVarietyPanel","VarietyNameInput","RegisterVariety()","VarietyFeedback","VarietyStatusText"
                })
            Assert.Contains(expected,detailView,StringComparison.Ordinal);
        var codexProperties=typeof(CodexViewModel).GetProperties(BindingFlags.Public|BindingFlags.Instance)
            .Select(property=>property.Name).ToHashSet(StringComparer.Ordinal);
        foreach(var property in new[]
                {
                    "HasVarietyPage","IsCodexPage","IsVarietyPage","VarietyPageEntryLabel","VarietyPageBackLabel",
                    "VarietyTitle","VarietySubtitle","VarietySearchPlaceholder","VarietySpeciesHeader",
                    "VarietySpeciesFilters","VarietySearchText","VarietyEntriesHeader","VarietyEntries",
                    "HasVarietyEntries","IsVarietyEmpty","VarietyEmptyMessage","VarietyCandidates",
                    "HasVarietyCandidates","IsVarietyCandidateEmpty","VarietyCandidateEmptyMessage",
                    "HasSelectedVarietyCandidate","VarietySelectedCandidateLine","VarietyNewName",
                    "VarietyRegisterLabel","VarietyRegisterFeedback","HasVarietyRegisterFeedback",
                    "HasVarietySelected","VarietySelectedTitle","VarietySelectedSubtitle","VarietySelectedNote",
                    "HasVarietySelectedNote","VarietySelectedSections","VarietyRenameHeader","VarietyRenameText",
                    "VarietyRenameLabel","VarietyUnregisterLabel","VarietyConfirmLabel","VarietyCancelLabel",
                    "VarietyOperationFeedback","HasVarietyOperationFeedback","VarietyHasPendingUnregister",
                    "VarietyPendingUnregisterText","VarietyCanModify","VarietyIsReadOnly","VarietyReadOnlyReason",
                    "VarietyRegisterHeader","VarietyCandidatesHeader","VarietyNewNamePlaceholder",
                    "VarietyRenamePlaceholder"
                })
            Assert.Contains(property,codexProperties);
        var codexMethods=typeof(CodexViewModel).GetMethods(BindingFlags.Public|BindingFlags.Instance)
            .Select(method=>method.Name).ToHashSet(StringComparer.Ordinal);
        foreach(var method in new[]
                {
                    "OpenVarietiesPage","OpenCodexPage","SelectVarietySpecies","SelectVarietyEntry",
                    "SelectVarietyCandidate","RegisterSelectedVariety","RenameSelectedVariety",
                    "RequestUnregisterVariety","ConfirmUnregisterVariety","CancelUnregisterVariety"
                })
            Assert.Contains(method,codexMethods);
        var detailProperties=typeof(MaterialDetailViewModel).GetProperties(BindingFlags.Public|BindingFlags.Instance)
            .Select(property=>property.Name).ToHashSet(StringComparer.Ordinal);
        foreach(var property in new[]
                {
                    "HasVarietyPanel","VarietyPanelHeader","VarietyFieldLabel","VarietyStatusText",
                    "HasVarietyStatus","VarietyNameInput","VarietyRegisterLabel","VarietyFeedback","HasVarietyFeedback"
                })
            Assert.Contains(property,detailProperties);
        Assert.Contains("RegisterVariety",typeof(MaterialDetailViewModel)
            .GetMethods(BindingFlags.Public|BindingFlags.Instance).Select(method=>method.Name));
        return true;
    }

    [Fact]
    public void VarietyCodeStaysSinglePlayerBoundarySafeAndPreservesExistingGates()
    {
        string root=B2TestSupport.RepoRoot();
        string baseDir=Path.Combine(root,"StardewGenetics.Base");
        string runtime=File.ReadAllText(Path.Combine(baseDir,"VarietyRuntime.cs"));
        foreach(var forbidden in new[]
                {
                    "SubmitOperation","SubmitGeneBankOperation","GetEvents(","RecordDetection","ObserveMaterial",
                    "modData","addMoney","AddExperience","TryAddExperienceOnce","HarmonyLib","SendMessage",
                    "SyncRequest","SyncMessage","OnModMessageReceived","OnPeerConnected","Recipes","CraftingRecipe"
                })
            Assert.DoesNotContain(forbidden,runtime,StringComparison.Ordinal);
        Assert.Contains("genetics-varieties-v1",runtime,StringComparison.Ordinal);
        Assert.Contains("ReadSaveData<string>(VarietyContract.SaveDataKey)",runtime,StringComparison.Ordinal);
        Assert.Contains("WriteSaveData(VarietyContract.SaveDataKey",runtime,StringComparison.Ordinal);
        Assert.Contains("is not (HostMultiplayerRole.Guest or HostMultiplayerRole.Unknown)",runtime,StringComparison.Ordinal);
        var varietiesDir=Path.Combine(baseDir,"Gameplay","Varieties");
        foreach(var file in Directory.GetFiles(varietiesDir,"*.cs"))
        {
            string text=File.ReadAllText(file);
            foreach(var forbidden in new[]
                    {
                        "using StardewValley","using StardewModdingAPI","Game1.","SubmitOperation",
                        "SubmitGeneBankOperation","AddExperience","addMoney","modData","HarmonyLib","ReadSaveData",
                        "WriteSaveData"
                    })
                Assert.DoesNotContain(forbidden,text,StringComparison.Ordinal);
        }
        foreach(var pure in new[]
                {
                    "VarietyContracts.cs","VarietyGenotypeIdentity.cs","VarietySaveState.cs","VarietyRegistry.cs",
                    "VarietyPersistenceController.cs","VarietyPresentation.cs","VarietyMaterialPanel.cs",
                    "VarietyViewModels.cs"
                })
            Assert.True(File.Exists(Path.Combine(varietiesDir,pure)),pure);

        string entry=File.ReadAllText(Path.Combine(baseDir,"ModEntry.cs"));
        Assert.Contains("varietyRuntime?.OnSaveLoaded()",entry,StringComparison.Ordinal);
        Assert.Contains("varietyRuntime?.OnReturnedToTitle()",entry,StringComparison.Ordinal);
        Assert.Contains("varietyRuntime?.OnSaving()",entry,StringComparison.Ordinal);
        Assert.Contains("varietyRuntime.StateChanged+=",entry,StringComparison.Ordinal);
        Assert.Contains("codexRuntime?.OnVarietyStateChanged()",entry,StringComparison.Ordinal);
        Assert.Contains("geneBankRuntime?.OnVarietyStateChanged()",entry,StringComparison.Ordinal);
        Assert.Contains("breedingRuntime?.OnVarietyStateChanged()",entry,StringComparison.Ordinal);
        Assert.DoesNotContain("varietyRuntime?.OnModMessageReceived",entry,StringComparison.Ordinal);
        Assert.DoesNotContain("varietyRuntime?.OnPeerConnected",entry,StringComparison.Ordinal);
        foreach(var lifecycle in new[]{"Planting","Harvest","Maturity","Pollination","Clonal","Machine"})
            Assert.DoesNotContain("varietyRuntime?.On"+lifecycle,entry,StringComparison.Ordinal);
        string runtimeNormalized=runtime.Replace("\r\n","\n");
        int visibilityGate=runtimeNormalized.IndexOf("RegistrationVisibilityFailure(",StringComparison.Ordinal);
        int firstRegister=runtimeNormalized.IndexOf("controller.Register(",StringComparison.Ordinal);
        Assert.True(visibilityGate>0&&firstRegister>visibilityGate);
        Assert.Contains("if(visibilityFailure!=null)return new(visibilityFailure.Value);",runtimeNormalized,
            StringComparison.Ordinal);
        string codexRuntime=File.ReadAllText(Path.Combine(baseDir,"CodexRuntime.cs"));
        string codexRuntimeNormalized=codexRuntime.Replace("\r\n","\n");
        Assert.Contains("internal void OnVarietyStateChanged()",codexRuntime,StringComparison.Ordinal);
        Assert.Contains("VarietyPresentation.ForMaterial",codexRuntime,StringComparison.Ordinal);
        Assert.Contains("    internal void OnVarietyStateChanged()\n    {\n",codexRuntimeNormalized,
            StringComparison.Ordinal);
        var onVariety=codexRuntimeNormalized.Substring(codexRuntimeNormalized.IndexOf(
            "internal void OnVarietyStateChanged()",StringComparison.Ordinal));
        onVariety=onVariety.Substring(0,onVariety.IndexOf("\n    }",StringComparison.Ordinal));
        Assert.DoesNotContain("pendingUiRefresh=true",onVariety,StringComparison.Ordinal);
        Assert.Contains("ClearCaches();",onVariety,StringComparison.Ordinal);
        int onCodexStart=runtimeNormalized.IndexOf("internal void OnCodexStateChanged()",StringComparison.Ordinal);
        Assert.True(onCodexStart>0);
        var onCodex=runtimeNormalized.Substring(onCodexStart);
        onCodex=onCodex.Substring(0,onCodex.IndexOf("\n    }",StringComparison.Ordinal));
        Assert.DoesNotContain("pendingUiRefresh=true",onCodex,StringComparison.Ordinal);
        Assert.Contains("ClearDetailCache();",onCodex,StringComparison.Ordinal);
        string geneBankRuntime=File.ReadAllText(Path.Combine(baseDir,"GeneBankRuntime.cs"));
        Assert.Contains("internal void OnVarietyStateChanged()",geneBankRuntime,StringComparison.Ordinal);
        Assert.Contains("InvalidateHostCache();",geneBankRuntime,StringComparison.Ordinal);
        string breedingRuntime=File.ReadAllText(Path.Combine(baseDir,"BreedingRuntime.cs"));
        Assert.Contains("internal void OnVarietyStateChanged()",breedingRuntime,StringComparison.Ordinal);
        string breedingView=File.ReadAllText(Path.Combine(baseDir,"Gameplay","BreedingViewModels.cs"));
        Assert.Contains("varietyNames",breedingView,StringComparison.Ordinal);
        string registry=File.ReadAllText(Path.Combine(varietiesDir,"VarietyRegistry.cs"));
        Assert.Contains("Dictionary<(string SpeciesId,string GenotypeKey),VarietyRecord>",registry,StringComparison.Ordinal);
        Assert.Contains("byIdentity.TryGetValue",registry,StringComparison.Ordinal);

        var progression=ProgressionConfig.Default();
        Assert.True(progression.RealExperienceSettlementEnabled);
        Assert.True(progression.DailyPracticeSummaryEnabled);
        string network=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host","SmapiNetworkAdapter.cs"));
        Assert.Contains("internal static readonly bool RealRemoteWritesEnabled=false;",network,StringComparison.Ordinal);
        string breedingAsset=File.ReadAllText(Path.Combine(baseDir,"assets","breeding.json"));
        Assert.Contains("\"RealExperienceSettlementEnabled\": true",breedingAsset,StringComparison.Ordinal);
        Assert.Contains("\"DailyPracticeSummaryEnabled\": true",breedingAsset,StringComparison.Ordinal);

        string project=File.ReadAllText(Path.Combine(baseDir,"Tests","StardewGenetics.Base.Tests.csproj"));
        foreach(var linked in new[]
                {
                    "Varieties/VarietyContracts.cs","Varieties/VarietyGenotypeIdentity.cs",
                    "Varieties/VarietySaveState.cs","Varieties/VarietyRegistry.cs",
                    "Varieties/VarietyPersistenceController.cs","Varieties/VarietyPresentation.cs",
                    "Varieties/VarietyMaterialPanel.cs","Varieties/VarietyViewModels.cs"
                })
            Assert.Contains(linked,project,StringComparison.Ordinal);
    }
}
