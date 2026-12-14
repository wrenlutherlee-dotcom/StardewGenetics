using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class FounderGameteLineageTests
{
    [Fact]
    public void ExtractionAndResidualPreserveSourceWithoutCreatingNodes()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var lineage=new LineageService(defs);
        var founder=new InitialMaterialFactory(defs).CreateFounder("Pack.Plant",lineage,"node","family");
        var segregation=new ChromosomeSegregation(defs);
        var complete=segregation.Split(founder,new(SegregationMode.Complete),new Random(1));
        Assert.All(complete.Products,p=>Assert.Equal(founder.Lineage,p.Lineage));
        var partial=segregation.Split(founder,new(SegregationMode.Partial,LossChance:1),new Random(1));
        Assert.Equal(founder.Lineage,partial.Residual!.Lineage);
        Assert.Single(lineage.Export().Nodes);
        Assert.Equal(0,founder.Lineage!.Generation);
    }
}
