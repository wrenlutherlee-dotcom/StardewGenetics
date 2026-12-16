using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using System.Xml.Linq;
using System.Text;

namespace StardewGenetics.Tests;

public sealed class HostCheckpointStorageTests
{
    private static string Checkpoint(string id)
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>core.TryRestoreSave(id,snapshot,out var state)?state:null;
        return SaveBoundCheckpoint.Open(core.CreateSave(id).Export(0),null,Restore).Capture();
    }

    [Fact]
    public void EmbeddedTakesPrecedenceAndNeverFallsBackOnCorruption()
    {
        var valid=Checkpoint("save");
        string? Legacy()=>throw new InvalidOperationException("Unexpected legacy read.");
        Assert.Equal(valid,HostCheckpointStorage.Select("save",true,valid,Legacy));
        Assert.Throws<InvalidDataException>(()=>HostCheckpointStorage.Select("save",true,"broken",Legacy));
        Assert.Throws<InvalidDataException>(()=>HostCheckpointStorage.Select("save",true,null,Legacy));
        Assert.Throws<InvalidDataException>(()=>HostCheckpointStorage.Select("other",true,valid,Legacy));
        Assert.Equal(valid,HostCheckpointStorage.Select("save",false,null,()=>valid));
        Assert.Null(HostCheckpointStorage.Select("save",false,null,()=>null));
        Assert.Throws<InvalidDataException>(()=>HostCheckpointStorage.Select("other",false,null,()=>valid));
    }

    [Fact]
    public void ActualSaveMustContainExactCheckpointAndCurrentConfirmationOnMainPlayer()
    {
        const string key="checkpoint",confirmationKey="confirmation";
        var checkpoint=Checkpoint("save");
        XElement Entry(string name,string value)=>new("item",
            new XElement("key",new XElement("string",name)),
            new XElement("value",new XElement("string",value)));
        XElement Player(string nonce)=>new("player",new XElement("modData",
            Entry(key,checkpoint),Entry(confirmationKey,nonce)));
        bool Matches(string xml)
        {
            using var stream=new MemoryStream(Encoding.UTF8.GetBytes(xml));
            return HostCheckpointStorage.MatchesSavedCheckpoint(stream,key,checkpoint,confirmationKey,"current");
        }
        var valid=new XElement("SaveGame",Player("current"),new XElement("locations",new XElement("location")));
        Assert.True(Matches(valid.ToString()));
        Assert.False(Matches(new XElement("SaveGame",Player("previous")).ToString()));
        Assert.False(Matches(new XElement("SaveGame",Player("previous"),
            new XElement("farmhands",Player("current"))).ToString()));
        Assert.False(Matches(new XElement("SaveGame",new XElement("farmhands",Player("current"))).ToString()));
        Assert.False(Matches(new XElement("SaveGame",Player("current"),Player("current")).ToString()));
        var duplicate=Player("current");
        duplicate.Element("modData")!.Add(Entry(confirmationKey,"current"));
        Assert.False(Matches(new XElement("SaveGame",duplicate).ToString()));
        var wrong=Player("current");
        wrong.Element("modData")!.Elements("item").First().ReplaceWith(Entry(key,"wrong-checkpoint"));
        Assert.False(Matches(new XElement("SaveGame",wrong).ToString()));
        Assert.False(Matches(valid.ToString().Replace("</SaveGame>",string.Empty)));
        Assert.False(Matches("<!DOCTYPE SaveGame [<!ENTITY external SYSTEM 'file:///unavailable'>]>"+valid));
    }

    [Fact]
    public void StageValidatesBeforeWriteAndDetectsFailedReadback()
    {
        var valid=Checkpoint("save");
        string? stored=null;
        HostCheckpointStorage.Stage("save",valid,v=>stored=v,()=>stored);
        Assert.Equal(valid,stored);
        Assert.Throws<InvalidDataException>(()=>HostCheckpointStorage.Stage("other",valid,v=>stored=v,()=>stored));
        Assert.Equal(valid,stored);
        Assert.Throws<InvalidOperationException>(()=>HostCheckpointStorage.Stage("save",valid,_=>{},()=>null));
        Assert.Throws<IOException>(()=>HostCheckpointStorage.Stage("save",valid,_=>throw new IOException(),()=>stored));
    }
}
