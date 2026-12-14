using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostRecoveryJournalTests : IDisposable
{
    private readonly string directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
    private string JournalPath=>Path.Combine(directory,"journal.json");
    public HostRecoveryJournalTests()=>Directory.CreateDirectory(directory);
    private HostJointRecoveryJournal Open(string save="save")=>new(JournalPath,save);
    private static JointInventoryIntent Intent()=>new(
        new PreparedTransaction("tx","fingerprint",0,"candidate"),
        new GeneticInventoryPlan("tx","adapter",0,Array.Empty<InventorySlotChange>()));

    [Fact]
    public void CompletionSurvivesReloadUntilExplicitConfirmation()
    {
        var journal=Open();
        Assert.True(journal.TryBegin(Intent()));
        Assert.False(journal.TryBegin(Intent()));
        Assert.Equal(InventoryApplyState.NotApplied,Open().GetApplyState("tx"));
        journal.MarkApplying("tx");
        Assert.Equal(InventoryApplyState.Unknown,Open().GetApplyState("tx"));
        journal.MarkApplied("tx");
        journal.Complete("tx");
        journal=Open();
        Assert.NotNull(journal.Read());
        Assert.False(journal.TryConfirmCheckpoint("tx",_=>false));
        Assert.False(journal.TryConfirmCheckpoint("other",_=>true));
        Assert.True(journal.TryConfirmCheckpoint("tx",intent=>intent.Core.Fingerprint=="fingerprint"));
        Assert.Null(Open().Read());
        Assert.True(Open().TryBegin(Intent()));
    }

    [Fact]
    public void UncompletedIntentCannotBeCleared()
    {
        var journal=Open();
        Assert.True(journal.TryBegin(Intent()));
        journal.MarkApplying("tx");
        journal.MarkApplied("tx");
        Assert.False(journal.TryConfirmCheckpoint("tx",_=>true));
        Assert.NotNull(Open().Read());
    }

    [Fact]
    public void WrongSaveAndInterruptedReplacementPreserveEvidence()
    {
        Assert.True(Open().TryBegin(Intent()));
        Assert.Throws<InvalidDataException>(()=>Open("other").Read());
        File.WriteAllText(JournalPath+".tmp","interrupted");
        var journal=Open();
        Assert.Throws<InvalidDataException>(()=>journal.Read());
        Assert.Throws<InvalidOperationException>(()=>journal.Read());
        Assert.True(File.Exists(JournalPath));
        Assert.True(File.Exists(JournalPath+".tmp"));
    }

    public void Dispose()=>Directory.Delete(directory,true);
}
