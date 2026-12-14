using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class InitialMaterialFactoryTests
{
    [Fact]
    public void CreatesPhasedTriploidWithNoncontiguousChromosomeNumbers()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,
            new[]{new ChromosomeSpec(2,100),new ChromosomeSpec(7,100)},
            new[]{new LocusSpec("L",2,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                  new LocusSpec("M",7,20,new[]{new AlleleSpec("B",1)})})));
        var copies=new[]{"A","a","A"};
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,3,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=copies,["M"]=new[]{"B","B","B"}})));
        copies[0]="a";
        var record=new InitialMaterialFactory(defs).Create("Pack.Plant");
        Assert.Equal(3,record.Material.Ploidy);
        Assert.Equal(new[]{2,7},record.Material.Chromosomes.Keys.OrderBy(x=>x).ToArray());
        Assert.All(record.Material.Chromosomes.Values,n=>Assert.Equal(3,n));
        Assert.Equal(new[]{"A","a","A"},record.Material.Genes["L"].ToArray());
        Assert.NotNull(record.Material.Identity.RuleFingerprint);
        Assert.Empty(new MaterialValidation(defs).Validate(record));
        Assert.True(new StructureAssessment(defs).Evaluate(record).Complete);
        var kernel=new ContractGeneticKernel(defs,new ChromosomeSegregation(defs),
            new SegregationOptions(SegregationMode.SingleGamete,OddSplit.LowerFirst),new Random(1));
        Assert.Equal(1,kernel.Extract(record).Material.Ploidy);
    }

    [Fact]
    public void TrackedFounderIsIdempotentAndPersistsLineageAndHistory()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("Pack.Schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("Pack.Plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"}})));
        var save=core.CreateSave("save");
        var factory=core.InitialMaterials;
        var first=factory.CreateTrackedFounder(save,"Pack.Plant","material-1",3,
            new GeneticTime("game",10),"event-1","node-1","family-1",new Random(17));
        var second=factory.CreateTrackedFounder(save,"Pack.Plant","material-1",3,
            new GeneticTime("game",10),"event-1","node-1","family-1",new Random(999));
        Assert.Equal(first.Material.Genes["L"],second.Material.Genes["L"]);
        Assert.Equal("node-1",second.Lineage!.NodeId);
        Assert.Equal(3,save.Lifecycle.Find("material-1")!.Quantity);
        Assert.Single(save.Lifecycle.History("material-1"));
        var snapshot=save.Export(1);
        Assert.True(core.TryRestoreSave("save",snapshot,out var restored));
        Assert.Equal(first.Material.Genes["L"],restored!.Lifecycle.Find("material-1")!.Record.Material.Genes["L"]);
        Assert.Equal("family-1",restored.Lifecycle.Find("material-1")!.Record.Lineage!.FamilyId);
        Assert.Throws<InvalidOperationException>(()=>factory.CreateTrackedFounder(save,
            "Pack.Plant","material-1",4,new GeneticTime("game",11),"event-2",
            "node-1","family-1",new Random(1)));
    }
    [Fact]
    public void TrackedFounderHonorsObservedPhenotypeCandidateFilter()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("Pack.FilteredFounder",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("Pack.FilteredPlant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"a","a"}})
        {
            InitialPopulation=new[]
            {
                new InitialPopulationEntry(7,new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}}),
                new InitialPopulationEntry(3,new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"a","a"}})
            }
        }));

        var save=core.CreateSave("save-filtered");
        var factory=core.InitialMaterials;
        var founder=factory.CreateTrackedFounder(save,"Pack.FilteredPlant","flower-red",1,
            new GeneticTime("game",1),"event-red","node-red","family-red",new Random(7),
            candidatePredicate:record=>record.Material.Genes["L"].SequenceEqual(new[]{"A","A"}));

        Assert.Equal(new[]{"A","A"},founder.Material.Genes["L"].ToArray());
        Assert.Equal("flower-red",save.Lifecycle.Find("flower-red")!.Record.MaterialId);
        Assert.Throws<InvalidOperationException>(()=>factory.CreateTrackedFounder(save,
            "Pack.FilteredPlant","flower-no-match",1,new GeneticTime("game",2),
            "event-no-match","node-no-match","family-no-match",new Random(7),
            candidatePredicate:_=>false));
        Assert.Null(save.Lifecycle.Find("flower-no-match"));
        Assert.False(save.Lineage.TryGet("node-no-match",out _));
    }

}
