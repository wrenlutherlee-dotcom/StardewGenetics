using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Tests;

public sealed class CoreSaveStateTests
{
    [Fact]
    public void RoundTripAndRejectDanglingLineage()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var state=CoreSaveState.Create(defs,"save1");
        var founder=new InitialMaterialFactory(defs).CreateFounder("Pack.Plant",state.Lineage,"n","f");
        state.Lifecycle.Track(founder,"m",1,new GeneticTime("game",1),"e");
        var snapshot=state.Export(1);
        Assert.True(CoreSaveCodec.TryDecode(CoreSaveCodec.Encode(snapshot),out var decoded));
        Assert.True(CoreSaveState.TryRestore(defs,"save1",decoded!,out var restored));
        Assert.Equal("n",restored!.Lifecycle.Find("m")!.Record.Lineage!.NodeId);
        Assert.False(CoreSaveState.TryRestore(defs,"save2",decoded!,out _));
        Assert.False(CoreSaveState.TryRestore(defs,"save1",snapshot with {
            Lineage=snapshot.Lineage with {Nodes=Array.Empty<StardewGenetics.Core.Lineage.LineageNode>()}
        },out var rejected));
        Assert.Null(rejected);
    }
}
