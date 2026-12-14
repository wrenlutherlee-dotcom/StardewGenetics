using StardewGenetics.Core.Operations;

namespace StardewGenetics.Tests;

public sealed class CalculationJournalTests
{
    [Fact]
    public void ReusesResultAndRejectsConflictingIdentityAfterRestore()
    {
        var journal=new CalculationJournal<int[]>(x=>x.ToArray());
        int calls=0;
        var first=journal.Calculate("operation-1","request-1",()=>new[]{++calls});
        Assert.Equal(CalculationStatus.Calculated,first.Status);
        first.Entry!.Result[0]=99;
        var restored=new CalculationJournal<int[]>(x=>x.ToArray());
        Assert.True(restored.Restore(journal.Export()));
        var second=restored.Calculate("operation-1","request-1",()=>new[]{++calls});
        Assert.Equal(CalculationStatus.Reused,second.Status);
        Assert.Equal(1,Assert.Single(second.Entry!.Result));
        Assert.Equal(CalculationStatus.Conflict,restored.Calculate("operation-1","request-2",()=>new[]{++calls}).Status);
        Assert.Equal(1,calls);
    }
    [Fact]
    public void FailedRestoreDoesNotImportPartialEntries()
    {
        var journal=new CalculationJournal<int>(x=>x);
        Assert.False(journal.Restore(new[]{new CalculationEntry<int>("a","x",1),new CalculationEntry<int>("a","y",2)}));
        Assert.Empty(journal.Export());
    }
}
