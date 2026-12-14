using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Lineage;

namespace StardewGenetics.Tests;

public sealed class LineageServiceTests
{
    [Fact]
    public void IdenticalFoundersRemainDistinctAndSexualGenerationAdvances()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var template=new InitialMaterialFactory(defs).Create("Pack.Plant");
        var lineage=new LineageService(defs);
        var a=lineage.Found(template,"a","family-a");
        var b=lineage.Found(template,"b","family-b");
        Assert.NotEqual(a.Lineage!.FamilyId,b.Lineage!.FamilyId);
        var child=lineage.Descend(template,"c","cross",LineageOperation.Sexual,new[]{a,b},"hybrid");
        Assert.Equal(1,child.Lineage!.Generation);
        Assert.Equal("hybrid",child.Lineage.FamilyId);
        var clone=lineage.Descend(template,"d","clone",LineageOperation.Clonal,new[]{child});
        Assert.Equal(1,clone.Lineage!.Generation);
        Assert.Equal("hybrid",clone.Lineage.FamilyId);
        Assert.Equal(3,lineage.Ancestors("d").Count);
    }
}
