using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostGenericRecoveryTests : IDisposable
{
    private readonly string directory=Path.Combine(Path.GetTempPath(),"sg-generic-recovery-"+Guid.NewGuid().ToString("N"));
    public HostGenericRecoveryTests()=>Directory.CreateDirectory(directory);
    public void Dispose()
    {
        try{Directory.Delete(directory,true);}catch(IOException){}catch(UnauthorizedAccessException){}
    }

    [Fact]
    public void RecoveryJournalLivesBesideSaveAndMigratesLegacyFilesWithoutOverwriting()
    {
        string modDirectory=Path.Combine(directory,"Mods","StardewGenetics.Dev");
        string legacy=Path.Combine(modDirectory,HostRecoveryPaths.LegacyModDirectory);
        string saveFolder=Path.Combine(directory,"Saves","泡泡_457505872");
        Directory.CreateDirectory(legacy);
        Directory.CreateDirectory(saveFolder);
        string saveId="泡泡_457505872";
        string key=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(saveId)));
        string journal=Path.Combine(legacy,key+".json");
        string history=journal+".history";
        string snapshot=journal+".snapshot-1";
        string other=Path.Combine(legacy,new string('A',64)+".json");
        File.WriteAllText(journal,"journal");
        File.WriteAllText(history,"history");
        File.WriteAllText(snapshot,"snapshot");
        File.WriteAllText(other,"other-save");
        string path=HostRecoveryPaths.PrepareJournal(modDirectory,saveFolder,saveId);
        string targetDirectory=Path.Combine(directory,"Saves",HostRecoveryPaths.SaveSiblingDirectory);
        Assert.Equal(Path.Combine(targetDirectory,key+".json"),path);
        Assert.Equal("journal",File.ReadAllText(path));
        Assert.Equal("history",File.ReadAllText(path+".history"));
        Assert.Equal("snapshot",File.ReadAllText(path+".snapshot-1"));
        Assert.False(File.Exists(Path.Combine(targetDirectory,new string('A',64)+".json")));
        File.WriteAllText(path,"newer");
        File.WriteAllText(journal,"older");
        Assert.Equal(path,HostRecoveryPaths.PrepareJournal(modDirectory,saveFolder,saveId));
        Assert.Equal("newer",File.ReadAllText(path));
    }

    [Fact]
    public void QuickSaveTailReplaysCommittedBatchSplitNotOnlyFounderRegistrations()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        core.FreezeRules();
        var initial=core.CreateSave("save");
        initial.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"original",4,
            new GeneticTime("stardew:save",1),"created-original");
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(initial.Export(0),null,Restore);
        const string adapter="stardew.inventory";
        const string player="player:1";
        var source=new InventoryAddress(adapter,player,"0");
        var target=new InventoryAddress(adapter,player,"1");
        var baseline=new GeneticInventorySnapshot(adapter,0,
            new[]{new GeneticInventorySlot(source,"original",4)});
        var prepare=new BatchJointPreparation(session.Store,Restore,core.Merge);
        var intent=prepare.Prepare("split","rules",0,baseline,source,target,"child",
            new GeneticTime("stardew:save",2),1,999);
        Assert.NotNull(intent);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(intent!));
        var journal=new HostJointRecoveryJournal(Path.Combine(directory,"journal.json"),"save");
        string initialCheckpoint=session.Capture();
        var scope=journal.ForNext(initialCheckpoint);
        Assert.True(scope.TryBegin(intent!));
        journal.MarkApplying("split");
        journal.MarkApplied("split");
        var transactions=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(intent!.Core).Status);
        scope.Complete("split");
        var after=new GeneticInventorySnapshot(adapter,1,new[]{
            new GeneticInventorySlot(source,"original",3),new GeneticInventorySlot(target,"child",1)});
        bool Verify(HostSaveSession candidate)=>journal.TryConfirmJointCommit(core,candidate.Capture(),after,
            _=>true,entries=>HostCropHistoryAnalyzer.CollectBoundaries(entries,_=>null,true),()=>true,
            committedPlayerContainerId:player,clearJournal:false);
        HostSaveSession? recovered=null;
        Assert.True(journal.TryRestoreCommittedInventoryTail(core,initialCheckpoint,Verify,out recovered));
        Assert.NotNull(recovered);
        Assert.Equal(session.Capture(),recovered!.Capture());
        recovered.Dispose();
        Assert.True(File.Exists(Path.Combine(directory,"journal.json")));
    }
}
