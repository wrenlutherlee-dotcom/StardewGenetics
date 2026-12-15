using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostRecoveryFileSystemTests
{
    private sealed class FaultingFileSystem : IHostRecoveryFileSystem
    {
        private readonly Dictionary<string,string> files=new(StringComparer.Ordinal);
        internal bool FailAfterTemporaryFlush { get; set; }
        internal bool FailReplace { get; set; }
        internal bool FailDelete { get; set; }
        public bool Exists(string path)=>files.ContainsKey(path);
        public string ReadAllText(string path)=>files.TryGetValue(path,out var value)
            ?value:throw new FileNotFoundException(path);
        public void WriteTemporaryAndFlush(string path,string contents)
        {
            var temporary=path+".tmp";
            if(files.ContainsKey(temporary))throw new IOException("Temporary file already exists.");
            files.Add(temporary,contents);
            if(FailAfterTemporaryFlush)throw new IOException("Injected failure after durable temporary write.");
        }
        public void ReplaceTemporary(string path)
        {
            if(FailReplace)throw new IOException("Injected atomic replacement failure.");
            var temporary=path+".tmp";
            if(!files.Remove(temporary,out var contents))throw new FileNotFoundException(temporary);
            files[path]=contents;
        }
        public void Delete(string path)
        {
            if(FailDelete)throw new IOException("Injected journal deletion failure.");
            files.Remove(path);
        }
    }

    private static JointInventoryIntent Intent()=>new(
        new PreparedTransaction("tx","fingerprint",0,"candidate"),
        new GeneticInventoryPlan("tx","adapter",0,Array.Empty<InventorySlotChange>()));

    private static (HostJointRecoveryJournal Journal,string CheckpointAfterFirst,
        GeneticInventorySnapshot InventoryAfterFirst) CreateTwoIntentChain(
        IHostRecoveryFileSystem files,string path="journal")
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var initialCheckpoint=session.Capture();
        var transactions=new CoreTransactions(session.Store,Restore);
        var address=new InventoryAddress("adapter","bag","0");
        var before=new GeneticInventorySlot(address,"material-before",3);
        var afterFirst=new GeneticInventorySlot(address,"material-first",2);
        var afterSecond=new GeneticInventorySlot(address,"material-second",1);
        var journal=new HostJointRecoveryJournal(path,"save",files);

        Assert.Equal(TransactionStatus.Prepared,
            transactions.Prepare("first","first-fingerprint",0,_=>true,out var first).Status);
        var firstPlan=new GeneticInventoryPlan("first","adapter",0,
            new[]{new InventorySlotChange(address,before,afterFirst)});
        var firstScope=journal.ForNext(initialCheckpoint);
        Assert.True(firstScope.TryBegin(new(first!,firstPlan)));
        journal.MarkApplying("first");
        journal.MarkApplied("first");
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(first!).Status);
        firstScope.Complete("first");
        var checkpointAfterFirst=session.Capture();

        Assert.Equal(TransactionStatus.Prepared,
            transactions.Prepare("second","second-fingerprint",1,_=>true,out var second).Status);
        var secondPlan=new GeneticInventoryPlan("second","adapter",1,
            new[]{new InventorySlotChange(address,afterFirst,afterSecond)});
        var secondScope=journal.ForNext(checkpointAfterFirst);
        Assert.True(secondScope.TryBegin(new(second!,secondPlan)));
        journal.MarkApplying("second");
        journal.MarkApplied("second");
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(second!).Status);
        secondScope.Complete("second");

        return (journal,checkpointAfterFirst,
            new GeneticInventorySnapshot("adapter",0,new[]{afterFirst}));
    }

    [Fact]
    public void TemporaryFlushFailureLeavesEvidenceAndFaultsTheSession()
    {
        var files=new FaultingFileSystem{FailAfterTemporaryFlush=true};
        var journal=new HostJointRecoveryJournal("journal","save",files);
        Assert.Throws<IOException>(()=>journal.TryBegin(Intent()));
        Assert.True(files.Exists("journal.tmp"));
        Assert.False(files.Exists("journal"));
        Assert.Throws<InvalidOperationException>(()=>journal.Read());
        Assert.Throws<InvalidDataException>(()=>new HostJointRecoveryJournal("journal","save",files).Read());
        Assert.True(files.Exists("journal.tmp"));
    }

    [Fact]
    public void AtomicReplaceFailureNeverTreatsTemporaryFileAsCommitted()
    {
        var files=new FaultingFileSystem();
        var journal=new HostJointRecoveryJournal("journal","save",files);
        Assert.True(journal.TryBegin(Intent()));
        var original=files.ReadAllText("journal");

        files.FailReplace=true;
        Assert.Throws<IOException>(()=>journal.MarkApplying("tx"));
        Assert.True(files.Exists("journal"));
        Assert.True(files.Exists("journal.tmp"));
        Assert.Throws<InvalidDataException>(()=>new HostJointRecoveryJournal("journal","save",files).Read());
        Assert.Equal(original,files.ReadAllText("journal"));
    }

    [Fact]
    public void JournalDeleteFailurePreservesCompletedRecoveryEvidence()
    {
        var files=new FaultingFileSystem();
        var journal=new HostJointRecoveryJournal("journal","save",files);
        Assert.True(journal.TryBegin(Intent()));
        journal.MarkApplying("tx");
        journal.MarkApplied("tx");
        journal.Complete("tx");

        files.FailDelete=true;
        Assert.Throws<IOException>(()=>journal.TryConfirmCheckpoint("tx",intent=>
            intent.Core.Fingerprint=="fingerprint"));
        Assert.True(files.Exists("journal"));
        Assert.Throws<InvalidOperationException>(()=>journal.Read());

        files.FailDelete=false;
        var reloaded=new HostJointRecoveryJournal("journal","save",files);
        Assert.Equal("tx",reloaded.Read()!.Core.Id);
        Assert.Equal(InventoryApplyState.Applied,reloaded.GetApplyState("tx"));
    }

    [Fact]
    public void FailedMultiIntentTailTrimPreservesOriginalJournalAndQuarantinesTemporaryFile()
    {
        var files=new FaultingFileSystem();
        var chain=CreateTwoIntentChain(files);
        string original=files.ReadAllText("journal");
        files.FailReplace=true;

        Assert.Throws<IOException>(()=>chain.Journal.TryConfirmRollbackToBoundary(
            chain.CheckpointAfterFirst,chain.InventoryAfterFirst,_=>true,out _));
        Assert.True(files.Exists("journal"));
        Assert.True(files.Exists("journal.tmp"));
        Assert.Equal(original,files.ReadAllText("journal"));
        Assert.Throws<InvalidDataException>(()=>
            new HostJointRecoveryJournal("journal","save",files).Read());
    }

    [Fact]
    public void PhysicalFileSystemFlushesAndReopensJournalAcrossInstances()
    {
        var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path=Path.Combine(directory,"journal.json");
            var first=new HostJointRecoveryJournal(path,"save",new PhysicalHostRecoveryFileSystem());
            Assert.True(first.TryBegin(Intent()));
            var reopened=new HostJointRecoveryJournal(path,"save",new PhysicalHostRecoveryFileSystem());
            Assert.Equal("tx",reopened.Read()!.Core.Id);
            Assert.Equal(InventoryApplyState.NotApplied,reopened.GetApplyState("tx"));
            Assert.False(File.Exists(path+".tmp"));
        }
        finally{Directory.Delete(directory,true);}
    }

    [Fact]
    public void PhysicalInterruptedReplacementPreservesBothFilesAndQuarantinesReload()
    {
        var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path=Path.Combine(directory,"journal.json");
            var files=new PhysicalHostRecoveryFileSystem();
            var journal=new HostJointRecoveryJournal(path,"save",files);
            Assert.True(journal.TryBegin(Intent()));
            var original=File.ReadAllText(path);
            files.WriteTemporaryAndFlush(path,"interrupted replacement");
            Assert.Throws<InvalidDataException>(()=>
                new HostJointRecoveryJournal(path,"save").Read());
            Assert.Equal(original,File.ReadAllText(path));
            Assert.Equal("interrupted replacement",File.ReadAllText(path+".tmp"));
            Assert.Throws<IOException>(()=>files.WriteTemporaryAndFlush(path,"overwrite"));
            Assert.Equal("interrupted replacement",File.ReadAllText(path+".tmp"));
        }
        finally{Directory.Delete(directory,true);}
    }

    [Fact]
    public void PhysicalOrphanTemporaryFileNeverOpensWritableJournal()
    {
        var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path=Path.Combine(directory,"journal.json");
            new PhysicalHostRecoveryFileSystem().WriteTemporaryAndFlush(path,"partial");
            var journal=new HostJointRecoveryJournal(path,"save");
            Assert.Throws<InvalidDataException>(()=>journal.Read());
            Assert.Throws<InvalidOperationException>(()=>journal.TryBegin(Intent()));
            Assert.False(File.Exists(path));
            Assert.Equal("partial",File.ReadAllText(path+".tmp"));
        }
        finally{Directory.Delete(directory,true);}
    }

    private sealed class InterruptedPhysicalReplacement : IHostRecoveryFileSystem
    {
        private readonly PhysicalHostRecoveryFileSystem physical=new();
        internal bool Interrupt { get; set; }
        public bool Exists(string path)=>physical.Exists(path);
        public string ReadAllText(string path)=>physical.ReadAllText(path);
        public void WriteTemporaryAndFlush(string path,string contents)
            =>physical.WriteTemporaryAndFlush(path,contents);
        public void ReplaceTemporary(string path)
        {
            if(Interrupt)throw new IOException("Injected interruption before physical rename.");
            physical.ReplaceTemporary(path);
        }
        public void Delete(string path)=>physical.Delete(path);
    }

    [Fact]
    public void PhysicalTailTrimInterruptionPreservesOriginalChainAndCandidate()
    {
        var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path=Path.Combine(directory,"journal.json");
            var files=new InterruptedPhysicalReplacement();
            var chain=CreateTwoIntentChain(files,path);
            var original=File.ReadAllText(path);
            files.Interrupt=true;
            Assert.Throws<IOException>(()=>chain.Journal.TryConfirmRollbackToBoundary(
                chain.CheckpointAfterFirst,chain.InventoryAfterFirst,_=>true,out _));
            Assert.Equal(original,File.ReadAllText(path));
            var candidate=File.ReadAllText(path+".tmp");
            Assert.NotEqual(original,candidate);
            Assert.Throws<InvalidDataException>(()=>new HostJointRecoveryJournal(path,"save").Read());
            Assert.Equal(candidate,File.ReadAllText(path+".tmp"));
            Assert.Equal(original,File.ReadAllText(path));
        }
        finally{Directory.Delete(directory,true);}
    }

    private sealed class CommitThenThrowFileSystem : IHostRecoveryFileSystem
    {
        private readonly PhysicalHostRecoveryFileSystem physical=new();
        internal bool ThrowAfterReplace { get; set; }
        public bool Exists(string path)=>physical.Exists(path);
        public string ReadAllText(string path)=>physical.ReadAllText(path);
        public void WriteTemporaryAndFlush(string path,string contents)
            =>physical.WriteTemporaryAndFlush(path,contents);
        public void ReplaceTemporary(string path)
        {
            physical.ReplaceTemporary(path);
            if(ThrowAfterReplace)
                throw new IOException("Injected interruption after atomic replacement committed.");
        }
        public void Delete(string path)=>physical.Delete(path);
    }

    [Fact]
    public void AtomicReplacementThatCommitsBeforeInterruptionIsRecognizedAfterReload()
    {
        var directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var path=Path.Combine(directory,"journal.json");
            var files=new CommitThenThrowFileSystem();
            var journal=new HostJointRecoveryJournal(path,"save",files);
            Assert.True(journal.TryBegin(Intent()));
            Assert.Equal(InventoryApplyState.NotApplied,journal.GetApplyState("tx"));

            files.ThrowAfterReplace=true;
            Assert.Throws<IOException>(()=>journal.MarkApplying("tx"));
            Assert.False(File.Exists(path+".tmp"));

            var reopened=new HostJointRecoveryJournal(path,"save",new PhysicalHostRecoveryFileSystem());
            Assert.Equal("tx",reopened.Read()!.Core.Id);
            Assert.Equal(InventoryApplyState.Unknown,reopened.GetApplyState("tx"));
            Assert.Throws<InvalidOperationException>(()=>journal.Read());
        }
        finally{Directory.Delete(directory,true);}
    }

}
