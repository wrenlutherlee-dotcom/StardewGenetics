using StardewGenetics.Core.Contracts;
using System.Text.Json;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class Alpha5GameteWorkbenchTests
{
    [Fact]
    public void GameteWorkbenchViewLocalizationAndPackagingBindingsStaySynchronized()
    {
        string baseDirectory=B2TestSupport.BaseDirectory();
        string source=File.ReadAllText(Path.Combine(baseDirectory,"Gameplay","GameteEngineeringViewModel.cs"));
        var english=B2TestSupport.FileTranslator("default.json");
        var chinese=B2TestSupport.FileTranslator("zh.json");
        var keys=System.Text.RegularExpressions.Regex.Matches(source,
                "\"(gamete\\.[A-Za-z0-9_.-]+)\"").Select(match=>match.Groups[1].Value)
            .Append("item.gamete.name").Append("item.gamete.description").Distinct().ToArray();
        Assert.NotEmpty(keys);
        foreach(string key in keys)
        {
            Assert.NotNull(english(key));
            Assert.NotNull(chinese(key));
        }
        string project=File.ReadAllText(Path.Combine(baseDirectory,"StardewGenetics.Base.csproj"));
        string script=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),"scripts","package-dev.ps1"));
        Assert.Contains("assets/views/GameteEngineeringWorkbench.sml",project,StringComparison.Ordinal);
        Assert.Contains("assets/views/GameteEngineeringWorkbench.sml",script,StringComparison.Ordinal);
        string view=File.ReadAllText(Path.Combine(baseDirectory,"assets","views","GameteEngineeringWorkbench.sml"));
        foreach(string binding in new[]
                {
                    "SelectMaterial(this)","SelectPartnerMaterial(this)","SelectOperation(this)",
                    "SelectChromosome(this)","SelectTargetLocus(this)","SelectDonorLocus(this)",
                    "Preview()","Execute()","ShowPreview","PreviewText","ShowDonorChromosomeChoices",
                    "DonorChromosomeChoices","ShowDonorAuthorization","DonorAuthorizationText",
                    "HasSourceStructure","SourceStructureText","HasSecondStructure","SecondStructureText"
                })
            Assert.Contains(binding,view,StringComparison.Ordinal);
        Assert.DoesNotContain("EngineeringWorkbench.sml",source,StringComparison.Ordinal);
    }

    private static GeneticRecord Gamete(GeneticsCore core,GeneticRecord parent,int seed=1)=>
        core.Segregation.Split(parent,new(SegregationMode.SingleGamete,OddSplit.LowerFirst),
            new Random(seed)).Products.Single();

    private static GeneticRecord NonBalancedGamete(GeneticsCore core)
    {
        var initial=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        var schema=core.Query.GetCatalog().Schemas.Single(item=>item.Identity==initial.Material.Identity.Schema);
        var chromosomesByLocus=schema.Loci.ToDictionary(item=>item.Id,item=>item.Chromosome,StringComparer.Ordinal);
        var genes=initial.Material.Genes.Where(pair=>pair.Value.Count>0&&
                chromosomesByLocus.TryGetValue(pair.Key,out int chromosome)&&chromosome!=3)
            .ToDictionary(pair=>pair.Key,pair=>(IReadOnlyList<string>)new[]{pair.Value[0]},StringComparer.Ordinal);
        var copyIndices=genes.Keys.ToDictionary(locus=>locus,
            locus=>(IReadOnlyList<int>)new[]{0},StringComparer.Ordinal);
        return initial with
        {
            Material=new GeneticMaterial(initial.Material.Identity,GeneticMaterialKind.Gamete,1,
                new Dictionary<int,int>{[1]=2,[2]=1,[3]=0,[4]=1,[5]=1},genes){CopyIndices=copyIndices}
        };
    }

    private sealed class GameteVmHarness
    {
        internal B64Env Env {get;init;}=null!;
        internal B64FakeOperations Ops {get;init;}=null!;
        internal EngineeringViewSource Source {get;set;}=null!;
        internal GameteEngineeringViewModel Vm {get;set;}=null!;
    }

    private static GameteVmHarness CreateViewModel(int skillLevel=5,ResearchDifficulty difficulty=ResearchDifficulty.Normal,
            EngineeringWorkbenchAccess access=EngineeringWorkbenchAccess.Available,bool canWrite=true)
    {
        var env=new B64Env();
        var core=env.Core;
        var parsnip=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        var gamete=Gamete(core,parsnip);
        var melon=core.InitialMaterials.Create(BaseOfficialContent.SpeciesIdFor("melon"));
        var donor=core.Permissions.Set(Gamete(core,melon,2),GametePermissions.IgnoreSpeciesRestriction,true,
            "test.authorize");
        env.AddMaterial("0","seed-1",parsnip,"parsnip","seed","(O)472");
        env.AddMaterial("1","gamete-1",gamete,"parsnip","gamete",
            BaseOfficialContent.GameteQualifiedItemId("parsnip"));
        env.AddMaterial("2","gamete-heat",donor,"melon","gamete",
            BaseOfficialContent.GameteQualifiedItemId("melon"));
        var source=B64Harness.MakeSource(env,skillLevel:skillLevel,difficulty:difficulty,
            access:access,canWrite:canWrite,coreRevision:5);
        var ops=new B64FakeOperations();
        ops.PreviewHandler=request=>new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Available,
            null,request.Operation,request.ExpectedCoreRevision,GoldBaseCost:100,GoldCost:120,
            ModificationSurcharge:20,GoldMultiplier:1m,Policies:Array.Empty<HostGameplayPolicyLine>(),
            ExpectedResult:new HostEngineeringResultPreview(
                request.Operation==HostEngineeringOperation.GameteFusion?"Individual":"Gamete",
                BaseOfficialContent.ParsnipSpeciesId,Ploidy:request.Operation==HostEngineeringOperation.GameteFusion?2:1,
                ResourceId:BaseOfficialContent.GameteQualifiedItemId("parsnip")),
            PlanToken:"plan-token-alpha5",TargetSlot:new HostEngineeringSlotRef("player","0"))
        {
            Results=new[]{new HostEngineeringResultPreview(
                request.Operation==HostEngineeringOperation.GameteFusion?"Individual":"Gamete",
                BaseOfficialContent.ParsnipSpeciesId,Ploidy:request.Operation==HostEngineeringOperation.GameteFusion?2:1,
                ResourceId:BaseOfficialContent.GameteQualifiedItemId("parsnip"))},
            Viability=new HostGameteViabilityPrediction(
                OffspringPloidy:request.Operation==HostEngineeringOperation.GameteFusion?2:null,
                Status:request.Operation==HostEngineeringOperation.GameteFusion?
                    HostGameteViabilityStatus.Viable:HostGameteViabilityStatus.NotApplicable,
                Fertile:request.Operation==HostEngineeringOperation.GameteFusion?true:null,
                Reasons:Array.Empty<string>())
        };
        ops.ExecuteHandler=request=>new HostEngineeringOperationResult(HostOperationStatus.Completed,
            TransactionId:"tx-alpha5",ResultId:"result-alpha5",ResultKind:request.Operation==
                HostEngineeringOperation.GameteFusion?"Individual":"Gamete",
            ResultSpeciesId:BaseOfficialContent.ParsnipSpeciesId,
            ResultItemId:BaseOfficialContent.GameteQualifiedItemId("parsnip"),GoldSpent:120,
            TargetSlot:new HostEngineeringSlotRef("player","0"),PlanToken:"plan-token-alpha5")
        {
            Results=new[]{new HostEngineeringOperationResultItem("result-alpha5",
                request.Operation==HostEngineeringOperation.GameteFusion?"Individual":"Gamete",
                BaseOfficialContent.ParsnipSpeciesId,BaseOfficialContent.GameteQualifiedItemId("parsnip"))}
        };
        var harness=new GameteVmHarness{Env=env,Ops=ops,Source=source};
        harness.Vm=new GameteEngineeringViewModel(()=>harness.Source,core.Query,env.Catalog,
            BaseBreedingConfig.Default(),env.Text,ops,()=>BaseBreedingConfig.Default());
        return harness;
    }

    [Fact]
    public void GameteWorkbenchPreviewsExecutesOnceAndRequiresANewPreviewAfterSuccess()
    {
        var harness=CreateViewModel(skillLevel:5);
        var env=harness.Env;var ops=harness.Ops;var vm=harness.Vm;
        Assert.True(vm.Operations.Single(option=>option.Operation==HostEngineeringOperation.GameteExtraction).Unlocked);
        Assert.False(vm.Operations.Single(option=>option.Operation==HostEngineeringOperation.LocusInsertion).Unlocked);
        var seed=vm.Materials.Single(row=>row.Entry.MaterialId=="seed-1");
        vm.SelectMaterial(seed);
        Assert.Equal("Extract Complete Gamete",vm.ActiveOperationName);
        Assert.True(vm.CanPreview);
        vm.Preview();
        var preview=Assert.Single(ops.PreviewRequests);
        Assert.Equal(HostEngineeringOperation.GameteExtraction,preview.Operation);
        Assert.Equal("seed",preview.Role);
        Assert.Equal("0",preview.Source.Slot);
        Assert.True(vm.CanExecute);
        Assert.Contains("Complete gamete",vm.PreviewText);
        vm.Execute();
        var execute=Assert.Single(ops.ExecuteRequests);
        Assert.Equal("plan-token-alpha5",execute.ExpectedPlanToken);
        Assert.Equal(120,execute.ExpectedGoldCost);
        Assert.Equal(preview.RequestId,execute.RequestId);
        Assert.Contains("Operation completed",vm.StatusText);
        Assert.False(vm.CanExecute);
        vm.Execute();
        Assert.Single(ops.ExecuteRequests);
        Assert.Empty(ops.PreviewRequests.Skip(1));
        Assert.Equal(46,env.Catalog.Bindings.Count(binding=>binding.Role=="gamete"));
    }

    [Fact]
    public void GameteWorkbenchAtLvEightSelectsAnAbsentSchemaLocusAndVisibleDonorCopy()
    {
        var harness=CreateViewModel(skillLevel:8);
        var ops=harness.Ops;var vm=harness.Vm;
        var target=vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-1");
        var donor=vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-heat");
        vm.SelectMaterial(target);
        vm.SelectOperation(vm.Operations.Single(option=>option.Operation==HostEngineeringOperation.LocusInsertion));
        vm.SelectPartnerMaterial(donor);
        Assert.Contains(vm.TargetLocusChoices,row=>row.LocusId=="Heat");
        var targetHeat=vm.TargetLocusChoices.First(row=>row.LocusId=="Heat"&&row.CopyPosition==0);
        vm.SelectTargetLocus(targetHeat);
        Assert.True(vm.ShowDonorLocusChoices);
        var donorHeat=vm.DonorLocusChoices.First(row=>row.LocusId=="Heat"&&row.CopyPosition==0);
        vm.SelectDonorLocus(donorHeat);
        vm.Preview();
        var request=Assert.Single(ops.PreviewRequests);
        Assert.Equal(HostEngineeringOperation.LocusInsertion,request.Operation);
        Assert.Equal("Heat",request.LocusId);
        Assert.Equal(0,request.CopyPosition);
        Assert.Equal(0,request.DonorCopyPosition);
        Assert.Equal("1",request.Source.Slot);
        Assert.Equal("2",request.Donor?.Slot);
        Assert.Null(request.Partner);
    }

    [Fact]
    public void GameteWorkbenchRespectsResearchVisibilityReadOnlyAndStalePreview()
    {
        var harness=CreateViewModel(skillLevel:8,difficulty:ResearchDifficulty.Hard);
        var vm=harness.Vm;
        var target=vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-1");
        vm.SelectMaterial(target);
        vm.SelectOperation(vm.Operations.Single(option=>option.Operation==HostEngineeringOperation.LocusInsertion));
        Assert.False(vm.ShowTargetLocusChoices);
        Assert.True(vm.ShowChoiceEmpty);
        var readOnly=CreateViewModel(skillLevel:5,access:EngineeringWorkbenchAccess.ReadOnly,canWrite:false);
        Assert.False(readOnly.Vm.CanWrite);
        readOnly.Vm.SelectMaterial(readOnly.Vm.Materials.Single(row=>row.Entry.MaterialId=="seed-1"));
        Assert.True(readOnly.Vm.CanPreview);
        Assert.False(readOnly.Vm.CanExecute);
        readOnly.Vm.Preview();
        Assert.Single(readOnly.Ops.PreviewRequests);
        readOnly.Vm.Execute();
        Assert.Empty(readOnly.Ops.ExecuteRequests);
        // 修改核心修订并刷新后，旧预览不得直接执行。
        readOnly.Source=readOnly.Source with {CoreRevision=6};
        readOnly.Vm.Refresh();
        Assert.False(readOnly.Vm.CanExecute);
        readOnly.Vm.Execute();
        Assert.Empty(readOnly.Ops.ExecuteRequests);
    }

    private static GeneticRecord Apply(GeneticsCore core,string id,IReadOnlyList<GeneticRecord> inputs,
        IReadOnlyDictionary<string,string>? parameters=null)
    {
        var result=core.Engineering.Execute(new(id,inputs,parameters));
        Assert.True(result.Success,result.Error);
        return Assert.Single(result.Products);
    }

    private static GeneticRecord CutChromosome(GeneticsCore core,GeneticRecord source,int chromosome,int copy)=>Apply(
        core,ChromosomeEditing.Cut,new[]{source},new Dictionary<string,string>
        {
            ["chromosome"]=chromosome.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["index"]=copy.ToString(System.Globalization.CultureInfo.InvariantCulture)
        });

    private static GeneticRecord DeleteChromosome(GeneticsCore core,GeneticRecord source,int chromosome,int copy)=>Apply(
        core,ChromosomeEditing.Delete,new[]{source},new Dictionary<string,string>
        {
            ["chromosome"]=chromosome.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["index"]=copy.ToString(System.Globalization.CultureInfo.InvariantCulture)
        });

    private static GeneticRecord Insert(GeneticsCore core,GeneticRecord target,GeneticRecord donor)=>
        Apply(core,ChromosomeEditing.Insert,new[]{target,donor});

    private static GeneticRecord InsertLocus(GeneticsCore core,GeneticRecord target,GeneticRecord donor,
        string locus,int targetCopy,int donorCopy)=>Apply(core,SparseLocusEditing.Insert,
            new[]{target,donor},new Dictionary<string,string>
            {
                ["locus"]=locus,
                ["index"]=targetCopy.ToString(System.Globalization.CultureInfo.InvariantCulture),
                ["donorIndex"]=donorCopy.ToString(System.Globalization.CultureInfo.InvariantCulture)
            });

    private static GeneticRecord Authorize(GeneticsCore core,GeneticRecord gamete)=>
        core.Permissions.Set(gamete,GametePermissions.IgnoreSpeciesRestriction,true,"test.authorize");

    [Fact]
    public void OfficialParsnipCanReceiveHeatByChromosomeEngineeringAndThenBreedTraditionally()
    {
        var (core,_)=B2TestSupport.LoadOfficial();
        Assert.DoesNotContain(core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId).Material.Genes,
            pair=>pair.Key=="Heat");
        var parsnip=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        var melon=core.InitialMaterials.Create(BaseOfficialContent.SpeciesIdFor("melon"));
        var firstTarget=Gamete(core,parsnip,1);
        var secondTarget=Gamete(core,parsnip,2);
        var firstDonor=Authorize(core,Gamete(core,melon,3));
        var secondDonor=Authorize(core,Gamete(core,melon,4));
        Assert.Contains("Heat",firstDonor.Material.Genes.Keys);
        var firstEngineered=Insert(core,DeleteChromosome(core,firstTarget,3,0),
            CutChromosome(core,firstDonor,3,0));
        var secondEngineered=Insert(core,DeleteChromosome(core,secondTarget,3,0),
            CutChromosome(core,secondDonor,3,0));
        Assert.Single(firstEngineered.Material.Genes["Heat"]);
        Assert.Contains(firstEngineered.Material.Genes["Heat"][0],new[]{"T","t"});
        Assert.Equal(firstEngineered.Material.Genes.Keys.OrderBy(x=>x),
            secondEngineered.Material.Genes.Keys.OrderBy(x=>x));
        var fusion=core.Fusion.Combine(firstEngineered,secondEngineered);
        Assert.Equal(FusionStatus.Formed,fusion.Status);
        var child=fusion.Offspring!;
        Assert.True(core.Development.Evaluate(child).Viable);
        Assert.True(new StructureAssessment(core.Definitions).Evaluate(child).Complete);
        Assert.Contains("Heat",child.Material.Genes.Keys);
        var selfParent=new ReproductionParent("engineered-child",child);
        var traditional=core.Query.SimulateReproduction(BaseOfficialContent.OwnerId+".reproduction.crop.parsnip",
            selfParent,selfParent,new Random(5));
        Assert.Equal(ReproductionStatus.Formed,traditional.Status);
        Assert.Equal(BaseOfficialContent.ParsnipSpeciesId,child.Material.Identity.SpeciesId);
    }

    [Fact]
    public void OfficialLv8SingleLocusInsertionAggregatesHeatAndKeepsACompleteViableChild()
    {
        var (core,_)=B2TestSupport.LoadOfficial();
        var parsnip=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        var melon=core.InitialMaterials.Create(BaseOfficialContent.SpeciesIdFor("melon"));
        var first=Gamete(core,parsnip,11);
        var second=Gamete(core,parsnip,12);
        var donorA=Authorize(core,Gamete(core,melon,13));
        var donorB=Authorize(core,Gamete(core,melon,14));
        Assert.False(first.Material.Genes.ContainsKey("Heat"));
        var firstHeat=InsertLocus(core,first,donorA,"Heat",0,0);
        var secondHeat=InsertLocus(core,second,donorB,"Heat",0,0);
        Assert.Equal(new[]{"T"},firstHeat.Material.Genes["Heat"].ToArray());
        var fusion=core.Fusion.Combine(firstHeat,secondHeat);
        Assert.Equal(FusionStatus.Formed,fusion.Status);
        var child=fusion.Offspring!;
        Assert.Equal(new[]{"T","T"},child.Material.Genes["Heat"].ToArray());
        Assert.True(core.Development.Evaluate(child).Viable);
        Assert.True(new StructureAssessment(core.Definitions).Evaluate(child).Complete);
        var selfParent=new ReproductionParent("engineered-self",child);
        var self=core.Query.SimulateReproduction(BaseOfficialContent.OwnerId+".reproduction.crop.parsnip",
            selfParent,selfParent,new Random(7));
        Assert.Equal(ReproductionStatus.Formed,self.Status);
        Assert.Contains("Heat",self.Offspring!.Material.Genes.Keys);
    }

    [Fact]
    public void OfficialStrawberryAndGrapeFollowTheirOwnSchemasAndPloidyRules()
    {
        var (core,_)=B2TestSupport.LoadOfficial();
        var strawberryId=BaseOfficialContent.StrawberrySpeciesId;
        var grapeId=BaseOfficialContent.GrapeSpeciesId;
        Assert.DoesNotContain(core.Query.GetCatalog().Schemas.Single(schema=>schema.Identity==
            new SchemaReference(BaseOfficialContent.StrawberrySchemaId,1)).Loci,locus=>locus.Id=="Heat");
        Assert.DoesNotContain(core.Query.GetCatalog().Schemas.Single(schema=>schema.Identity==
            new SchemaReference(BaseOfficialContent.GrapeSchemaId,1)).Loci,locus=>locus.Id=="Heat");
        var strawberry=core.InitialMaterials.Create(strawberryId);
        var strawberryA=Gamete(core,strawberry,21);
        var strawberryB=Gamete(core,strawberry,22);
        Assert.Equal(2,strawberryA.Material.Ploidy);
        Assert.All(strawberryA.Material.Chromosomes.Values,count=>Assert.Equal(2,count));
        var strawberryChild=core.Fusion.Combine(strawberryA,strawberryB).Offspring!;
        Assert.True(core.Development.Evaluate(strawberryChild).Viable);
        Assert.True(new StructureAssessment(core.Definitions).Evaluate(strawberryChild).Complete);
        Assert.Equal(4,strawberryChild.Material.Ploidy);
        var grape=core.InitialMaterials.Create(grapeId);
        var gametes=new List<int>();
        for(int seed=31;seed<39;seed++)
        {
            var first=Gamete(core,grape,seed*2);
            var second=core.Segregation.Split(grape,
                new(SegregationMode.SingleGamete,OddSplit.UpperFirst),new Random(seed*2+1)).Products.Single();
            gametes.Add(first.Material.Ploidy);
            gametes.Add(second.Material.Ploidy);
            var fusion=core.Fusion.Combine(first,second);
            Assert.Equal(FusionStatus.Formed,fusion.Status);
            var child=fusion.Offspring!;
            Assert.InRange(child.Material.Ploidy,2,4);
            Assert.True(core.Development.Evaluate(child).Viable);
            Assert.True(new StructureAssessment(core.Definitions).Evaluate(child).Complete);
        }
        Assert.Contains(1,gametes);
        Assert.Contains(2,gametes);
        var parsnip=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        var cross=core.Fusion.Combine(Gamete(core,parsnip,41),strawberryA);
        Assert.Equal(FusionStatus.IncompatibleSchema,cross.Status);
        var melon=core.InitialMaterials.Create(BaseOfficialContent.SpeciesIdFor("melon"));
        var ordinaryCross=core.Fusion.Combine(Gamete(core,parsnip,42),Gamete(core,melon,43));
        Assert.Equal(FusionStatus.IncompatibleSpecies,ordinaryCross.Status);
        Assert.False(core.Definitions.TryGetSchema(new SchemaReference(BaseOfficialContent.GrapeSchemaId,1),out var grapeSchema)&&
            grapeSchema!.Loci.Any(locus=>locus.Id=="Heat"));
    }

    [Fact]
    public void ChromosomeInsertionSeparatesTargetDonorChoicesAndShowsAuthorization()
    {
        var harness=CreateViewModel(skillLevel:5,difficulty:ResearchDifficulty.Casual);
        var env=harness.Env;var ops=harness.Ops;var vm=harness.Vm;
        var target=vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-1");
        var donor=vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-heat");
        vm.SelectMaterial(target);
        vm.SelectOperation(vm.Operations.Single(option=>option.Operation==HostEngineeringOperation.ChromosomeInsertion));
        vm.SelectPartnerMaterial(donor);
        Assert.False(vm.ShowParameterPickerHeader);
        Assert.False(vm.ShowChromosomeChoices);
        Assert.DoesNotContain(vm.Materials,row=>row.Selected&&row.IsPartner);
        Assert.Equal(env.Text.Text("gamete.role.target-gamete"),vm.Materials.Single(row=>
            row.Entry.MaterialId=="gamete-1").RoleLabel);
        Assert.Equal(env.Text.Text("gamete.role.donor-gamete"),vm.Materials.Single(row=>
            row.Entry.MaterialId=="gamete-heat").RoleLabel);
        Assert.True(vm.ShowDonorChromosomeChoices);
        Assert.NotEmpty(vm.DonorChromosomeChoices);
        Assert.Equal(env.Text.Text("gamete.selection.donor-authorized"),vm.DonorAuthorizationText);
        var donorLabel=env.Text.LocusName("Growth");
        Assert.Contains(vm.DonorChromosomeChoices,row=>row.DisplayLine.Contains(donorLabel,StringComparison.Ordinal));
        var choice=vm.DonorChromosomeChoices[0];
        vm.SelectChromosome(choice);
        Assert.Contains(env.Text.Text("gamete.selection.donor-chromosome").Replace("{0}",
            choice.ChromosomeNumber.ToString()),vm.SelectionSummaryText);
        Assert.True(vm.HasSourceStructure);
        Assert.Contains(env.Text.Text("gamete.structure.target-header"),
            vm.SourceStructureHeader);
        Assert.False(string.IsNullOrWhiteSpace(vm.SourceStructureText));
        vm.Preview();
        var request=Assert.Single(ops.PreviewRequests);
        Assert.Equal(choice.ChromosomeNumber,request.ChromosomeNumber);
        Assert.Equal(choice.CopyPosition,request.DonorCopyPosition);
        Assert.Equal(-1,request.CopyPosition);
        Assert.Equal("2",request.Donor?.Slot);
        Assert.Null(request.Partner);

        var fusion=CreateViewModel(skillLevel:5,difficulty:ResearchDifficulty.Casual);
        fusion.Vm.SelectMaterial(fusion.Vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-1"));
        fusion.Vm.SelectOperation(fusion.Vm.Operations.Single(option=>
            option.Operation==HostEngineeringOperation.GameteFusion));
        fusion.Vm.SelectPartnerMaterial(fusion.Vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-heat"));
        Assert.False(fusion.Vm.ShowDonorAuthorization);
        Assert.Equal(fusion.Env.Text.Text("gamete.role.fusion-partner"),
            fusion.Vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-heat").RoleLabel);
        Assert.Equal(fusion.Env.Text.Text("gamete.role.target-gamete"),
            fusion.Vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-1").RoleLabel);
    }

    [Fact]
    public void GameteWorkbenchShowsStructuresAndPreviewGeneticsOnlyWithinVisibility()
    {
        var normal=CreateViewModel(skillLevel:5,difficulty:ResearchDifficulty.Normal);
        normal.Vm.SelectMaterial(normal.Vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-1"));
        normal.Vm.SelectOperation(normal.Vm.Operations.Single(option=>
            option.Operation==HostEngineeringOperation.GameteUnrestriction));
        Assert.True(normal.Vm.HasSourceStructure);
        Assert.Contains(normal.Env.Text.LocusName("GrowthRate"),normal.Vm.SourceStructureText);
        Assert.DoesNotContain(normal.Env.Text.Text("engineering.structure.chromosomes.restricted"),
            normal.Vm.SourceStructureText);
        normal.Ops.PreviewHandler=request=>GametePreviewWithSecretGenes(request,includeChromosomes:false);
        normal.Vm.Preview();
        Assert.Contains("SECRET_ALLELE",normal.Vm.PreviewText);
        Assert.DoesNotContain(normal.Env.Text.Text("engineering.structure.chromosomes.restricted"),
            normal.Vm.PreviewText);
        Assert.DoesNotContain("Copy ",normal.Vm.SourceStructureText,StringComparison.Ordinal);
        Assert.DoesNotContain("Copy ",normal.Vm.PreviewText,StringComparison.Ordinal);

        var normalBlind=CreateViewModel(skillLevel:10,difficulty:ResearchDifficulty.Normal);
        normalBlind.Vm.SelectMaterial(normalBlind.Vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-1"));
        normalBlind.Vm.SelectOperation(normalBlind.Vm.Operations.Single(option=>
            option.Operation==HostEngineeringOperation.ChromosomeDeletion));
        Assert.True(normalBlind.Vm.ShowChromosomeChoices);
        Assert.Equal(normalBlind.Env.Text.Format("gamete.choice.blind-option","1"),
            normalBlind.Vm.ChromosomeChoices[0].DisplayLine);
        Assert.All(normalBlind.Vm.ChromosomeChoices,row=>
        {
            Assert.DoesNotContain(normalBlind.Env.Text.Format("engineering.structure.chromosome-label","1"),
                row.DisplayLine,StringComparison.Ordinal);
            Assert.DoesNotContain("Copy ",row.DisplayLine,StringComparison.Ordinal);
        });
        var blindChoice=normalBlind.Vm.ChromosomeChoices[0];
        normalBlind.Vm.SelectChromosome(blindChoice);
        Assert.Contains(normalBlind.Env.Text.Text("gamete.selection.chromosome-hidden"),
            normalBlind.Vm.SelectionSummaryText);
        Assert.Contains(normalBlind.Env.Text.Text("gamete.selection.copy-hidden"),
            normalBlind.Vm.SelectionSummaryText);
        normalBlind.Vm.Preview();
        var blindRequest=Assert.Single(normalBlind.Ops.PreviewRequests);
        Assert.Equal(blindChoice.ChromosomeNumber,blindRequest.ChromosomeNumber);
        Assert.Equal(blindChoice.CopyPosition,blindRequest.CopyPosition);

        var normalLoci=CreateViewModel(skillLevel:10,difficulty:ResearchDifficulty.Normal);
        normalLoci.Vm.SelectMaterial(normalLoci.Vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-1"));
        normalLoci.Vm.SelectOperation(normalLoci.Vm.Operations.Single(option=>
            option.Operation==HostEngineeringOperation.LocusDeletion));
        Assert.NotEmpty(normalLoci.Vm.TargetLocusChoices);
        Assert.All(normalLoci.Vm.TargetLocusChoices,row=>
            Assert.DoesNotContain("Copy ",row.DisplayLine,StringComparison.Ordinal));
        normalLoci.Vm.SelectTargetLocus(normalLoci.Vm.TargetLocusChoices[0]);
        Assert.Contains(normalLoci.Env.Text.Text("gamete.selection.copy-hidden"),
            normalLoci.Vm.SelectionSummaryText);
        Assert.DoesNotContain(normalLoci.Env.Text.Format("gamete.selection.copy","0"),
            normalLoci.Vm.SelectionSummaryText,StringComparison.Ordinal);

        var hard=CreateViewModel(skillLevel:5,difficulty:ResearchDifficulty.Hard);
        hard.Vm.SelectMaterial(hard.Vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-1"));
        hard.Vm.SelectOperation(hard.Vm.Operations.Single(option=>
            option.Operation==HostEngineeringOperation.GameteUnrestriction));
        Assert.True(hard.Vm.HasSourceStructure);
        Assert.Contains(hard.Env.Text.Text("engineering.structure.loci.restricted"),
            hard.Vm.SourceStructureText);
        Assert.DoesNotContain(hard.Env.Text.LocusName("GrowthRate"),hard.Vm.SourceStructureText);
        hard.Ops.PreviewHandler=request=>GametePreviewWithSecretGenes(request,includeChromosomes:true);
        hard.Vm.Preview();
        Assert.DoesNotContain("SECRET_ALLELE",hard.Vm.PreviewText);
        Assert.DoesNotContain(hard.Env.Text.LocusName("GrowthRate"),hard.Vm.PreviewText);

        var casual=CreateViewModel(skillLevel:5,difficulty:ResearchDifficulty.Casual);
        casual.Vm.SelectMaterial(casual.Vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-1"));
        casual.Vm.SelectOperation(casual.Vm.Operations.Single(option=>
            option.Operation==HostEngineeringOperation.GameteUnrestriction));
        Assert.Contains(casual.Env.Text.LocusName("GrowthRate"),casual.Vm.SourceStructureText);
        Assert.Contains(casual.Env.Text.Format("engineering.structure.chromosome-label","1"),
            casual.Vm.SourceStructureText);
        casual.Ops.PreviewHandler=request=>GametePreviewWithSecretGenes(request,includeChromosomes:true);
        casual.Vm.Preview();
        Assert.Contains("SECRET_ALLELE",casual.Vm.PreviewText);
    }

    [Fact]
    public void NormalHidesPhaseOrderingWhileKeepingRealOperationCoordinatesInternal()
    {
        var harness=CreateViewModel(skillLevel:10,difficulty:ResearchDifficulty.Normal);
        var initial=harness.Env.Record("parsnip");
        var heterozygous=B2TestSupport.WithGenes(initial with
        {
            Material=initial.Material with {Kind=GeneticMaterialKind.Gamete}
        },("GrowthRate",new[]{"a","A"}),("Yield",new[]{"b","B"}));
        harness.Env.AddMaterial("9","gamete-hetero",heterozygous,"parsnip","gamete",
            BaseOfficialContent.GameteQualifiedItemId("parsnip"));
        harness.Source=B64Harness.MakeSource(harness.Env,skillLevel:10,
            difficulty:ResearchDifficulty.Normal,access:EngineeringWorkbenchAccess.Available,
            canWrite:true,coreRevision:5);
        harness.Vm=new GameteEngineeringViewModel(()=>harness.Source,harness.Env.Core.Query,
            harness.Env.Catalog,BaseBreedingConfig.Default(),harness.Env.Text,harness.Ops,
            ()=>BaseBreedingConfig.Default());
        var vm=harness.Vm;
        vm.SelectMaterial(vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-hetero"));
        vm.SelectOperation(vm.Operations.Single(option=>
            option.Operation==HostEngineeringOperation.GameteUnrestriction));
        string heterozygousLabel=harness.Env.Text.Text("engineering.structure.state.heterozygous");
        Assert.Contains(string.Concat(heterozygousLabel," (A / a)"),vm.SourceStructureText,
            StringComparison.Ordinal);
        Assert.Contains(string.Concat(heterozygousLabel," (B / b)"),vm.SourceStructureText,
            StringComparison.Ordinal);
        Assert.DoesNotContain(string.Concat(heterozygousLabel," (b / B)"),vm.SourceStructureText,
            StringComparison.Ordinal);
        Assert.DoesNotContain(string.Concat(heterozygousLabel," (a / A)"),vm.SourceStructureText,
            StringComparison.Ordinal);
        Assert.DoesNotContain("Copy ",vm.SourceStructureText,StringComparison.Ordinal);

        vm.SelectOperation(vm.Operations.Single(option=>
            option.Operation==HostEngineeringOperation.LocusDeletion));
        var growthRows=vm.TargetLocusChoices.Where(row=>row.LocusId=="GrowthRate")
            .OrderBy(row=>row.DisplayLine,StringComparer.Ordinal).ToArray();
        Assert.Equal(2,growthRows.Length);
        Assert.Equal(string.Concat(harness.Env.Text.LocusName("GrowthRate")," · A"),
            growthRows[0].DisplayLine);
        Assert.Equal(string.Concat(harness.Env.Text.LocusName("GrowthRate")," · a"),
            growthRows[1].DisplayLine);
        Assert.All(growthRows,row=>Assert.DoesNotContain("Copy ",row.DisplayLine,StringComparison.Ordinal));
        Assert.Equal(1,growthRows[0].CopyPosition);
        Assert.Equal(0,growthRows[1].CopyPosition);
        vm.SelectTargetLocus(growthRows[0]);
        Assert.Contains(harness.Env.Text.Text("gamete.selection.copy-hidden"),vm.SelectionSummaryText,
            StringComparison.Ordinal);
        Assert.DoesNotContain(harness.Env.Text.Format("gamete.selection.copy","1"),
            vm.SelectionSummaryText,StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Normal")]
    [InlineData("Casual")]
    public void NonBalancedGameteChromosomeChoicesUseActualPerChromosomeCopyPositions(
        string difficultyName)
    {
        ResearchDifficulty difficulty=difficultyName=="Casual"?ResearchDifficulty.Casual:ResearchDifficulty.Normal;
        var harness=CreateViewModel(skillLevel:10,difficulty:difficulty);
        var record=NonBalancedGamete(harness.Env.Core);
        harness.Env.AddMaterial("9","gamete-unbalanced",record,"parsnip","gamete",
            BaseOfficialContent.GameteQualifiedItemId("parsnip"));
        harness.Source=B64Harness.MakeSource(harness.Env,skillLevel:10,difficulty:difficulty,
            access:EngineeringWorkbenchAccess.Available,canWrite:true,coreRevision:5);
        harness.Vm=new GameteEngineeringViewModel(()=>harness.Source,harness.Env.Core.Query,
            harness.Env.Catalog,BaseBreedingConfig.Default(),harness.Env.Text,harness.Ops,
            ()=>BaseBreedingConfig.Default());
        var vm=harness.Vm;
        vm.SelectMaterial(vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-unbalanced"));
        vm.SelectOperation(vm.Operations.Single(option=>
            option.Operation==HostEngineeringOperation.ChromosomeDeletion));
        var expected=record.Material.Chromosomes.OrderBy(pair=>pair.Key).SelectMany(pair=>
                Enumerable.Range(0,pair.Value).Select(index=>(pair.Key,index)))
            .OrderBy(pair=>pair.Key).ThenBy(pair=>pair.Item2).ToArray();
        var actual=vm.ChromosomeChoices.Select(row=>(row.ChromosomeNumber,row.CopyPosition))
            .OrderBy(pair=>pair.ChromosomeNumber).ThenBy(pair=>pair.CopyPosition).ToArray();
        Assert.Equal(expected,actual);
        Assert.DoesNotContain(actual,pair=>pair.ChromosomeNumber==3);
        Assert.Contains(actual,pair=>pair.ChromosomeNumber==1&&pair.CopyPosition==1);
        if(difficulty==ResearchDifficulty.Normal)
        {
            Assert.All(vm.ChromosomeChoices,row=>
            {
                Assert.DoesNotContain(harness.Env.Text.Format("engineering.structure.chromosome-label",
                    row.ChromosomeNumber.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                    row.DisplayLine,StringComparison.Ordinal);
                Assert.DoesNotContain("Copy ",row.DisplayLine,StringComparison.Ordinal);
            });
        }
        var legal=vm.ChromosomeChoices.Single(row=>row.ChromosomeNumber==1&&row.CopyPosition==1);
        vm.SelectChromosome(legal);
        if(difficulty==ResearchDifficulty.Normal)
        {
            Assert.Contains(harness.Env.Text.Text("gamete.selection.chromosome-hidden"),
                vm.SelectionSummaryText,StringComparison.Ordinal);
            Assert.Contains(harness.Env.Text.Text("gamete.selection.copy-hidden"),
                vm.SelectionSummaryText,StringComparison.Ordinal);
            Assert.DoesNotContain(harness.Env.Text.Format("gamete.selection.chromosome","1"),
                vm.SelectionSummaryText,StringComparison.Ordinal);
        }
        vm.Preview();
        var request=Assert.Single(harness.Ops.PreviewRequests);
        Assert.Equal(HostEngineeringOperation.ChromosomeDeletion,request.Operation);
        Assert.Equal(1,request.ChromosomeNumber);
        Assert.Equal(1,request.CopyPosition);
    }

    [Fact]
    public void NonBalancedGameteInsertionTargetsUseRealCopiesWithoutDisplayingThemAtNormal()
    {
        var harness=CreateViewModel(skillLevel:10,difficulty:ResearchDifficulty.Normal);
        var record=NonBalancedGamete(harness.Env.Core);
        harness.Env.AddMaterial("9","gamete-unbalanced",record,"parsnip","gamete",
            BaseOfficialContent.GameteQualifiedItemId("parsnip"));
        harness.Source=B64Harness.MakeSource(harness.Env,skillLevel:10,difficulty:ResearchDifficulty.Normal,
            access:EngineeringWorkbenchAccess.Available,canWrite:true,coreRevision:5);
        harness.Vm=new GameteEngineeringViewModel(()=>harness.Source,harness.Env.Core.Query,
            harness.Env.Catalog,BaseBreedingConfig.Default(),harness.Env.Text,harness.Ops,
            ()=>BaseBreedingConfig.Default());
        var vm=harness.Vm;
        vm.SelectMaterial(vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-unbalanced"));
        vm.SelectOperation(vm.Operations.Single(option=>
            option.Operation==HostEngineeringOperation.LocusInsertion));
        var donorRow=vm.Materials.Single(row=>row.Entry.MaterialId=="gamete-heat");
        vm.SelectPartnerMaterial(donorRow);
        var schema=harness.Env.Catalog.Schemas.Single(item=>item.Identity==record.Material.Identity.Schema);
        var chromosomesByLocus=schema.Loci.ToDictionary(item=>item.Id,item=>item.Chromosome,StringComparer.Ordinal);
        var presentChromosomeOne=record.Material.Genes.Keys
            .Where(id=>chromosomesByLocus[id]==1).ToArray();
        Assert.NotEmpty(presentChromosomeOne);
        foreach(string locusId in presentChromosomeOne)
        {
            var target=Assert.Single(vm.TargetLocusChoices,row=>row.LocusId==locusId);
            Assert.Equal(1,target.CopyPosition);
            Assert.DoesNotContain("Copy ",target.DisplayLine,StringComparison.Ordinal);
        }
        Assert.DoesNotContain(vm.TargetLocusChoices,row=>chromosomesByLocus[row.LocusId]==3);
        var donorRecord=donorRow.Entry.Tracked?.Record;
        Assert.NotNull(donorRecord);
        string common=presentChromosomeOne.First(id=>donorRecord!.Material.Genes.ContainsKey(id));
        var targetRow=vm.TargetLocusChoices.Single(row=>row.LocusId==common);
        vm.SelectTargetLocus(targetRow);
        Assert.Contains(harness.Env.Text.Text("gamete.selection.copy-hidden"),
            vm.SelectionSummaryText,StringComparison.Ordinal);
        Assert.DoesNotContain(harness.Env.Text.Format("gamete.selection.copy","1"),
            vm.SelectionSummaryText,StringComparison.Ordinal);
        var donorChoice=vm.DonorLocusChoices.First(row=>row.LocusId==common);
        vm.SelectDonorLocus(donorChoice);
        vm.Preview();
        var request=Assert.Single(harness.Ops.PreviewRequests);
        Assert.Equal(HostEngineeringOperation.LocusInsertion,request.Operation);
        Assert.Equal(common,request.LocusId);
        Assert.Equal(1,request.CopyPosition);
        Assert.Equal(donorChoice.CopyPosition,request.DonorCopyPosition);
    }

    private static HostEngineeringPreviewResult GametePreviewWithSecretGenes(HostEngineeringRequest request,
        bool includeChromosomes)
    {
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["GrowthRate"]=Array.AsReadOnly(new[]{"SECRET_ALLELE"})
        };
        var copies=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal)
        {
            ["GrowthRate"]=Array.AsReadOnly(new[]{0})
        };
        var preview=new HostEngineeringResultPreview("Gamete",BaseOfficialContent.ParsnipSpeciesId,Ploidy:1,
            ResourceId:BaseOfficialContent.GameteQualifiedItemId("parsnip"))
        {
            Chromosomes=includeChromosomes?new Dictionary<int,int>{[1]=1,[2]=1,[3]=1,[4]=1}:null,
            Genes=genes,
            CopyIndices=copies
        };
        return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Available,null,request.Operation,
            request.ExpectedCoreRevision,GoldBaseCost:100,GoldCost:120,ModificationSurcharge:20,GoldMultiplier:1m,
            Policies:Array.Empty<HostGameplayPolicyLine>(),ExpectedResult:preview,
            PlanToken:"plan-token-r1",TargetSlot:new HostEngineeringSlotRef("player","0"))
        {
            Results=new[]{preview},
            Viability=new HostGameteViabilityPrediction(HostGameteViabilityStatus.NotApplicable)
        };
    }

    [Fact]
    public void HostMaterialEligibilityAcceptsGametesForGeneBankAndGameteEditing()
    {
        var env=new R03EligibilityEnv((core,save)=>{
            var parsnip=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
            var gamete=core.Segregation.Split(parsnip,new(SegregationMode.SingleGamete,OddSplit.LowerFirst),
                new Random(7)).Products.Single();
            Assert.NotNull(save.Lifecycle.Track(gamete with {MaterialId=null},"parsnip-gamete",1,
                R03EligibilityEnv.InitialTime,"r1-gamete"));
        });
        string itemId=BaseOfficialContent.GameteQualifiedItemId("parsnip");
        var deposit=env.QueryItem(itemId,"parsnip-gamete",1,HostMaterialUse.GeneBankDeposit);
        Assert.True(deposit.Relevant);
        Assert.True(deposit.Eligible);
        Assert.Equal(MaterialRoles.Gamete,deposit.OperationRole);
        var editing=env.QueryItem(itemId,"parsnip-gamete",1,HostMaterialUse.EngineeringGeneEditing);
        Assert.True(editing.Eligible);
        Assert.Equal(MaterialRoles.Gamete,editing.OperationRole);
    }

    [Fact]
    public void NewGameteEventObservationsAndStructureFactsReachExistingResearchFlow()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var parent=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        var record=core.Segregation.Split(parent,new(SegregationMode.SingleGamete,OddSplit.LowerFirst),
            new Random(7)).Products.Single();
        var tracked=B2TestSupport.TrackMaterial(core,record,"r1-gamete-out",1,"r1-save");
        TrackedMaterial? Find(string? id)=>id=="r1-gamete-out"?tracked:null;
        string payload=System.Text.Json.JsonSerializer.Serialize(new
        {
            Kind="gamete",
            Outputs=new[]{new{MaterialId="r1-gamete-out",Kind="Gamete"}},
            Plan=new
            {
                Changes=new[]
                {
                    new{Address=new{AdapterId="stardew.inventory",ContainerId="player:42",SlotId="0"}}
                }
            }
        });
        var state=new CodexSaveState();
        var session=new CodexSession();
        session.LoadHost(state,true,"r1-save");
        var knowledge=CodexKnowledgeEvents.ProcessDetailed(session,catalog,core.Query,Find,
            CodexKnowledgeEvents.GameteEngineeringEventType,"r1-gamete-out",payload);
        Assert.True(knowledge.Changed);
        Assert.Contains(knowledge.ResearchFacts,fact=>fact.Kind==ResearchKind.Species);
        var input=ProgressionEventReader.Read(CodexKnowledgeEvents.GameteEngineeringEventType,"r1-gamete-out",
            payload,"r1-tx",0,"42",10,10,knowledge,Find,catalog,core.Query,null);
        Assert.NotNull(input);
        Assert.Contains(input!.Facts,fact=>fact.Kind==ResearchKind.Structure);
        Assert.Null(input.Practice);
        Assert.False(CodexKnowledgeEvents.TryParseGameteEngineeringOutputIds(
            JsonSerializer.Serialize(new{Kinds="other",Outputs=new[]{new{MaterialId="x"}}}),out _));
        Assert.False(CodexKnowledgeEvents.TryParseGameteEngineeringOutputIds(
            JsonSerializer.Serialize(new{Kind="gamete",Outputs=new[]{new{MaterialId="x"},new{MaterialId="x"}}}),out _));
    }

    [Fact]
    public void LegacyCarrierMessagesAndMaterialPathsReflectCurrentPlayableBoundary()
    {
        var english=B2TestSupport.FileTranslator("default.json");
        var chinese=B2TestSupport.FileTranslator("zh.json");
        Assert.Contains("Legacy",english("item.blank_carrier.description")??"",StringComparison.Ordinal);
        Assert.Contains("Legacy",english("item.loaded_carrier.description")??"",StringComparison.Ordinal);
        Assert.Contains("历史",chinese("item.blank_carrier.description")??"",StringComparison.Ordinal);
        Assert.Contains("旧版",chinese("item.loaded_carrier.description")??"",StringComparison.Ordinal);
        string recipe=EngineeringContent.BuildBlankCarrierRecipe(null,"Blank Genetic Carrier",out _);
        Assert.Contains(BaseOfficialContent.BlankCarrierRecipeId,recipe,StringComparison.Ordinal);
        string root=B2TestSupport.RepoRoot();
        string mod=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","ModEntry.cs"));
        Assert.Contains("OpenGameteEngineeringWorkbench",mod,StringComparison.Ordinal);
        Assert.DoesNotContain("engineeringRuntime.CreateViewModel()",mod,StringComparison.Ordinal);
        string workbench=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","Gameplay","WorkbenchContent.cs"));
        Assert.DoesNotContain("SyncRecipeKnowledge(player,BaseOfficialContent.BlankCarrierRecipeId",workbench,
            StringComparison.Ordinal);
        Assert.Contains("recipes[BaseOfficialContent.BlankCarrierRecipeId]=blankRecipe;",workbench,
            StringComparison.Ordinal);
        Assert.Contains("SyncRecipeKnowledge(player,BaseOfficialContent.GeneWorkbenchRecipeId",workbench,
            StringComparison.Ordinal);
        Assert.DoesNotContain("BaseOfficialContent.BlankCarrierRecipeId",mod,StringComparison.Ordinal);
        foreach(string file in new[]
                {
                    "SmapiPlayerInventoryPreparation.cs","SmapiGeneticItemFactory.cs",
                    "HostJointTransactionExecutor.cs","SmapiGroundSlotMutation.cs"
                })
        {
            string source=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host",file));
            Assert.Contains("GeneticMaterialKind.Gamete",source,StringComparison.Ordinal);
            Assert.DoesNotContain("Kind!=StardewGenetics.Core.Contracts.GeneticMaterialKind.Individual",source,
                StringComparison.Ordinal);
        }
    }

    [Fact]
    public void LegacyCarrierRecipeIsNoLongerGrantedButDefinitionAndLearnedKnowledgeRemain()
    {
        string recipe=EngineeringContent.BuildBlankCarrierRecipe(null,"Blank Genetic Carrier",out _);
        Assert.Contains(BaseOfficialContent.BlankCarrierRecipeId,recipe,StringComparison.Ordinal);
        string root=B2TestSupport.RepoRoot();
        string workbench=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","Gameplay",
            "WorkbenchContent.cs"));
        int syncStart=workbench.IndexOf("internal static bool EnsureGeneEngineeringRecipesUnlocked(",
            StringComparison.Ordinal);
        Assert.True(syncStart>=0);
        int syncOpen=workbench.IndexOf('{',syncStart);
        int syncDepth=0,syncEnd=-1;
        for(int i=syncOpen;i>=0&&i<workbench.Length;i++)
        {
            if(workbench[i]=='{')syncDepth++;
            else if(workbench[i]=='}'&&--syncDepth==0){syncEnd=i+1;break;}
        }
        Assert.True(syncEnd>syncStart);
        string syncBody=workbench[syncStart..syncEnd];
        Assert.DoesNotContain("BlankCarrierRecipeId",syncBody,StringComparison.Ordinal);
        Assert.Contains("GeneWorkbenchRecipeId",syncBody,StringComparison.Ordinal);
        Assert.Contains("recipes[BaseOfficialContent.BlankCarrierRecipeId]=blankRecipe;",workbench,
            StringComparison.Ordinal);

        string mod=File.ReadAllText(Path.Combine(root,"StardewGenetics.Base","ModEntry.cs"));
        int checkStart=mod.IndexOf("private void EnsureGeneEngineeringRecipesUnlocked(bool force=false)",
            StringComparison.Ordinal);
        Assert.True(checkStart>=0);
        int checkEnd=mod.IndexOf("private void FailInitialization",checkStart,StringComparison.Ordinal);
        Assert.True(checkEnd>checkStart);
        string checkBody=mod[checkStart..checkEnd];
        Assert.DoesNotContain("BlankCarrierRecipeId",checkBody,StringComparison.Ordinal);
        Assert.Contains("GeneWorkbenchRecipeId",checkBody,StringComparison.Ordinal);
    }
}
