using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class ChromosomeSegregationTests
{
    [Fact]
    public void CompleteAndPartialPreserveLinkedCopiesAndAccountForResidual()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L1",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                  new LocusSpec("L2",1,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})})));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L1"]=new[]{"A","a","A"},["L2"]=new[]{"B","b","B"}};
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,3,genes)));
        var parent=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Individual,3,new Dictionary<int,int>{[1]=3},genes));
        var service=new ChromosomeSegregation(defs);
        var complete=service.Split(parent,new(SegregationMode.Complete,OddSplit.LowerFirst),new Random(1));
        Assert.Equal(new[]{1,2},complete.Products.Select(p=>p.Material.Ploidy).ToArray());
        foreach(var p in complete.Products)
            for(int i=0;i<p.Material.Ploidy;i++)
                Assert.Equal(p.Material.Genes["L1"][i]=="A",p.Material.Genes["L2"][i]=="B");
        Assert.Equal(3,complete.Products.Sum(p=>p.Material.Genes["L1"].Count));
        var partial=service.Split(parent,new(SegregationMode.Partial,LossChance:1),new Random(1));
        Assert.All(partial.Products,p=>Assert.Empty(p.Material.Genes));
        Assert.Equal(3,partial.Residual!.Material.Genes["L1"].Count);
        var abnormal=service.Split(parent,new(SegregationMode.Complete,NondisjunctionChance:1),new Random(1));
        Assert.Single(abnormal.NondisjunctionChromosomes);
        Assert.Equal(3,abnormal.Products.Sum(p=>p.Material.Ploidy));
    }
}
