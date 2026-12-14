using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Tests;

public sealed class ProtectedSaveLoaderTests
{
    [Fact]
    public void MissingPackPreservesRawAndCanRetry()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var state=CoreSaveState.Create(defs,"save");
        state.Lifecycle.Track(new InitialMaterialFactory(defs).CreateFounder("Pack.Plant",state.Lineage,"n","f"),
            "m",1,new GeneticTime("game",1),"e");
        var raw=CoreSaveCodec.Encode(state.Export(1));
        var blocked=ProtectedSaveLoader.Load(new DefinitionRegistry(),"save",raw);
        Assert.Equal(ProtectedLoadStatus.MissingDefinitions,blocked.Status);
        Assert.Equal(raw,blocked.Original);
        Assert.Null(blocked.State);
        Assert.Equal(ProtectedLoadStatus.Ready,ProtectedSaveLoader.Load(defs,"save",blocked.Original).Status);
    }
}
