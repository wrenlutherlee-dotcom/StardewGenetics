using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Tests;

public sealed class CopyPositionsTests
{
    [Fact]
    public void SparsePositionIsExplicitAndValidated()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var m=new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),GeneticMaterialKind.Gamete,2,
            new Dictionary<int,int>{[1]=2},new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A"}});
        Assert.False(CopyPositions.TryGet(m,"L",1,out _));
        m=m with { CopyIndices=new Dictionary<string,IReadOnlyList<int>>{["L"]=new[]{1}} };
        Assert.True(CopyPositions.TryGet(m,"L",1,out var indices));
        Assert.Equal(1,Assert.Single(indices));
        var validation=new MaterialValidation(defs);
        Assert.Empty(validation.Validate(new GeneticRecord(1,m)));
        Assert.Contains(MaterialError.CopyCountMismatch,validation.Validate(new GeneticRecord(1,m with {
            CopyIndices=new Dictionary<string,IReadOnlyList<int>>{["L"]=new[]{2}}
        })));
    }
}
