using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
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
                    "Preview()","Execute()","ShowPreview","PreviewText"
                })
            Assert.Contains(binding,view,StringComparison.Ordinal);
        Assert.DoesNotContain("EngineeringWorkbench.sml",source,StringComparison.Ordinal);
    }

    private static GeneticRecord Gamete(GeneticsCore core,GeneticRecord parent,int seed=1)=>
        core.Segregation.Split(parent,new(SegregationMode.SingleGamete,OddSplit.LowerFirst),
            new Random(seed)).Products.Single();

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
        var donor=Gamete(core,melon,2);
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
}
