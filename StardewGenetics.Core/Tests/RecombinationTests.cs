using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class RecombinationTests
{
    [Fact]
    public void ReciprocalExchangeConservesAllelesAndZeroRatePreservesLinkage()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,0,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                  new LocusSpec("M",1,100,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})})));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"},["M"]=new[]{"B","b"}};
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,genes)));
        var parent=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Individual,2,new Dictionary<int,int>{[1]=2},genes));
        var segregation=new ChromosomeSegregation(defs);
        string Haplotype(GeneticRecord r)=>r.Material.Genes["L"][0]+r.Material.Genes["M"][0];
        bool recombinant=false;
        for(int seed=0;seed<100;seed++)
        {
            var ordinary=segregation.Split(parent,new(SegregationMode.Complete),new Random(seed));
            Assert.All(ordinary.Products,p=>Assert.Contains(Haplotype(p),new[]{"AB","ab"}));
            var crossed=segregation.Split(parent,new(SegregationMode.Complete,RecombinationPer100:1),new Random(seed));
            foreach(var locus in genes.Keys)
                Assert.Equal(genes[locus].OrderBy(a=>a).ToArray(),
                    crossed.Products.SelectMany(p=>p.Material.Genes[locus]).OrderBy(a=>a).ToArray());
            recombinant|=crossed.Products.Any(p=>Haplotype(p)=="Ab");
        }
        Assert.True(recombinant);
        Assert.Equal(new[]{"B","b"},parent.Material.Genes["M"].ToArray());
    }
}
