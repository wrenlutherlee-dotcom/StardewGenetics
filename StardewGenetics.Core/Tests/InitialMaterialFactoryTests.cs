using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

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
}
