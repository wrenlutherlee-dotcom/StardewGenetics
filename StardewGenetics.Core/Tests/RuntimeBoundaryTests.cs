using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
namespace StardewGenetics.Tests;
public sealed class RuntimeBoundaryTests
{
    [Fact]
    public void ContractKernelSupportsNonContiguousChromosomeNumbers()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(3,100),new ChromosomeSpec(7,100)},
            new[]{new LocusSpec("A",3,10,new[]{new AlleleSpec("a",0)}),new LocusSpec("B",7,10,new[]{new AlleleSpec("b",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"},["B"]=new[]{"b","b"}})));
        var parent=core.InitialMaterials.Create("pack.plant");
        var kernel=new ContractGeneticKernel(core.Definitions,core.Segregation,new SegregationOptions(SegregationMode.SingleGamete),new Random(1));
        var gamete=kernel.Extract(parent);
        Assert.Equal(1,gamete.Material.Ploidy);
        Assert.Equal(new[]{3,7},gamete.Material.Chromosomes.Keys.OrderBy(x=>x).ToArray());
        Assert.Empty(core.Validation.Validate(gamete));
    }
}
