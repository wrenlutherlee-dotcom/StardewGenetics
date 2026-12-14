using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Transactions;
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
        Assert.Equal(InventoryApplyState.NotApplied,new HostJointRecoveryJournal("journal","save",files).GetApplyState("tx"));

        files.FailReplace=true;
        Assert.Throws<IOException>(()=>journal.MarkApplying("tx"));
        Assert.True(files.Exists("journal"));
        Assert.True(files.Exists("journal.tmp"));
        Assert.Throws<InvalidDataException>(()=>new HostJointRecoveryJournal("journal","save",files).Read());
        Assert.Equal(InventoryApplyState.NotApplied,new HostJointRecoveryJournal("journal","save",files).GetApplyState("tx"));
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
}
