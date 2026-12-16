using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostGroundSaveOmissionsTests
{
    [Fact]
    public void SaveProofProjectsOnlyLoadedStateAndNeverReconstructsItems()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var state=core.CreateSave("save");
        var time=new GeneticTime("stardew:save",1);
        state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"ground",3,time,"created-ground");
        state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"player",2,time,"created-player");
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var restored)?restored:null;
        var session=SaveBoundCheckpoint.Open(state.Export(0),null,Restore);
        string raw=session.Capture();
        var ground=new GeneticInventorySlot(HostGroundSlotAddress.Create("Farm","ground"),"ground",3);
        var player=new GeneticInventorySlot(new("stardew.inventory","player:1","0"),"player",2);
        var live=new GeneticInventorySnapshot("stardew.inventory",0,new[]{ground,player});
        var loaded=live with {Slots=new[]{player}};
        var proof=HostGroundSaveOmissions.Create("save",raw,state,new("stardew:save",2),live);
        var decoded=HostGroundSaveOmissions.Decode(proof.Encode(),raw,state);
        Assert.True(decoded.MatchesInventory(live,loaded:false));
        Assert.True(decoded.MatchesInventory(loaded,loaded:true));
        Assert.False(decoded.MatchesInventory(live,loaded:true));
        Assert.Throws<InvalidDataException>(()=>decoded.ProjectLoadedCheckpoint(raw,live,Restore));
        Assert.Throws<InvalidDataException>(()=>decoded.ProjectLoadedCheckpoint(raw,
            loaded with {Slots=new[]{player,ground with {Address=new("stardew.inventory","player:1","1")}}},Restore));
        string projected=decoded.ProjectLoadedCheckpoint(raw,loaded,Restore);
        Assert.Equal(projected,decoded.ProjectLoadedCheckpoint(raw,loaded,Restore));
        Assert.Equal(raw,session.Capture());
        Assert.Equal("core.active",state.Lifecycle.Find("ground")!.State);
        Assert.True(TransactionCheckpointCodec.TryDecode(projected,out var checkpoint));
        var terminal=Restore(checkpoint!.State)!;
        Assert.Equal("core.destroyed",terminal.Lifecycle.Find("ground")!.State);
        Assert.Equal(3,terminal.Lifecycle.Find("ground")!.Quantity);
        Assert.Equal("core.active",terminal.Lifecycle.Find("player")!.State);
        Assert.Throws<InvalidDataException>(()=>HostGroundSaveOmissions.Decode(proof.Encode(),projected,terminal));
        Assert.Throws<InvalidDataException>(()=>HostGroundSaveOmissions.Decode(
            (proof with {Slots=new[]{ground with {Quantity=2}}}).Encode(),raw,state));
        Assert.Throws<InvalidDataException>(()=>HostGroundSaveOmissions.Decode(
            (proof with {Slots=new[]{player}}).Encode(),raw,state));
        Assert.Throws<InvalidDataException>(()=>HostGroundSaveOmissions.Decode(
            (proof with {Slots=new[]{ground,ground}}).Encode(),raw,state));
        Assert.False(proof.MatchesInventory(live with {Slots=new[]{player,ground with {Quantity=2}}},loaded:false));
    }
}
