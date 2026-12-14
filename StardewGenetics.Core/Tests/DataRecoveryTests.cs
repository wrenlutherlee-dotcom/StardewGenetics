using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Recovery;

namespace StardewGenetics.Tests;

public sealed class DataRecoveryTests
{
    [Fact]
    public void OnlyExplicitLegacyOriginCanRegenerate()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var current=new DataOrigin("Pack","core",1);
        var old=new DataOrigin("Pack","preview",1);
        var service=new DataRecovery(defs,current);
        Assert.True(service.Register(new(old,RecoveryStrategy.Regenerate)));
        Assert.False(service.Register(new(current,RecoveryStrategy.Regenerate)));
        var input=new RecoveryInput(old,"Pack.Plant",GeneticMaterialKind.Individual,"old payload");
        var plan=service.Prepare(input);
        Assert.Equal(RecoveryStrategy.Regenerate,plan.Strategy);
        Assert.Null(plan.Replacement!.Lineage);
        Assert.Null(plan.Replacement.MaterialId);
        Assert.Equal("old payload",plan.Original.RawData);
        Assert.Equal(RecoveryStrategy.Preserve,service.Prepare(input with {Origin=current}).Strategy);
        Assert.Equal(RecoveryStrategy.Preserve,service.Prepare(input with {Origin=old with {Version=2}}).Strategy);
        Assert.Equal(RecoveryStrategy.Preserve,service.Prepare(input with {Kind=GeneticMaterialKind.Gamete}).Strategy);
    }
}
