using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Lineage;

namespace StardewGenetics.Tests;

public sealed class LineagePersistenceTests
{
    [Fact]
    public void RestoreRejectsCyclesAndInvalidGenerationsWithoutPartialImport()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var service=new LineageService(defs);
        var template=new InitialMaterialFactory(defs).Create("Pack.Plant");
        var a=service.Found(template,"a","family");
        service.Descend(template,"b","self",LineageOperation.Sexual,new[]{a,a});
        var snapshot=service.Export();
        var restored=new LineageService(defs);
        var b=snapshot.Nodes.Single(n=>n.Id=="b");
        Assert.False(restored.Restore(new(1,snapshot.Nodes.Select(n=>n.Id=="b"?n with {Generation=9}:n).ToArray())));
        Assert.Empty(restored.Export().Nodes);
        Assert.False(restored.Restore(new(1,new[]{b with {Operation=LineageOperation.Clonal,Parents=new[]{"b"}}})));
        Assert.Empty(restored.Export().Nodes);
        Assert.True(restored.Restore(snapshot));
        Assert.Single(restored.Ancestors("b"));
        Assert.False(restored.Restore(snapshot));
    }
}
