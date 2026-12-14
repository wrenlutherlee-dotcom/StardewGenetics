using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class ContractGeneticKernelTests
{
    [Fact]
    public void ClonePreservesGeneticContentAndExtractionUsesNewContracts()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"}};
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,genes)));
        var parent=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Individual,2,new Dictionary<int,int>{[1]=2},genes));
        IGeneticKernel kernel=new ContractGeneticKernel(defs,new ChromosomeSegregation(defs),
            new SegregationOptions(SegregationMode.SingleGamete),new Random(1));
        var clone=kernel.CloneGeneticContent(parent);
        Assert.Equal(parent.Material.Identity,clone.Material.Identity);
        Assert.Equal(new[]{"A","a"},clone.Material.Genes["L"].ToArray());
        var gamete=kernel.Extract(parent);
        Assert.Equal(GeneticMaterialKind.Gamete,gamete.Material.Kind);
        Assert.Equal(1,gamete.Material.Ploidy);
        Assert.Single(gamete.Material.Genes["L"]);
    }
}
