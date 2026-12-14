using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Operations;

namespace StardewGenetics.Tests;

public sealed class ApiSnapshotIsolationTests
{
    [Fact]
    public void MaterialAndCalculationSnapshotsDoNotShareMutableInputs()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var alleles=new List<string>{"a"};
        var genes=new Dictionary<string,IReadOnlyList<string>>{["A"]=alleles};
        var chromosomes=new Dictionary<int,int>{[1]=1};
        var source=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("pack.plant",schema),
            GeneticMaterialKind.Gamete,1,chromosomes,genes));
        var save=core.CreateSave("save");
        var tracked=save.Lifecycle.Track(source,"material",1,new GeneticTime("game",1),"created");
        var operations=new OperationSession(core,save,"rules",(_,_)=>true).ForOwner("pack");
        var resources=new ResourceSession(save,(_,_,_)=>true).ForOwner("pack");
        var request=new OperationRequest(BasicOperations.Copy,new[]{tracked});
        var first=operations.CalculateEngineering("copy",request);
        Assert.Equal(CalculationStatus.Calculated,first.Status);
        var product=Assert.Single(first.Entry!.Result.Products);
        alleles[0]="A";
        genes.Clear();
        chromosomes[1]=2;
        var read=resources.FindMaterial("material")!.Record;
        Assert.Equal("a",Assert.Single(read.Material.Genes["A"]));
        Assert.Equal(1,read.Material.Chromosomes[1]);
        Assert.Throws<NotSupportedException>(()=>((IDictionary<string,IReadOnlyList<string>>)read.Material.Genes).Clear());
        Assert.Throws<NotSupportedException>(()=>((IList<string>)product.Material.Genes["A"])[0]="A");
        Assert.Throws<NotSupportedException>(()=>((IList<GeneticRecord>)first.Entry.Result.Products).Clear());
        var reused=operations.CalculateEngineering("copy",request);
        Assert.Equal(CalculationStatus.Reused,reused.Status);
        Assert.Equal("a",Assert.Single(Assert.Single(reused.Entry!.Result.Products).Material.Genes["A"]));
        Assert.Equal("a",Assert.Single(resources.FindMaterial("material")!.Record.Material.Genes["A"]));
    }
}
