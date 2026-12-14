using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Tests;

public sealed class CoreSaveJournalTests
{
    [Fact]
    public void RestoreRequiresJournalServiceAndRetainsFailedCalculation()
    {
        var defs=new DefinitionRegistry();
        var snapshot=CoreSaveState.Create(defs,"save").Export(1) with {
            OperationJournal=new[]{new CalculationEntry<OperationResult>("id","fingerprint",
                new(false,Array.Empty<StardewGenetics.Core.Contracts.GeneticRecord>(),"failed"))}
        };
        Assert.False(CoreSaveState.TryRestore(defs,"save",snapshot,out _));
        Assert.True(CoreSaveState.TryRestore(defs,"save",snapshot,out var restored,
            createOperations:()=>new JournaledOperations(new OperationRegistry(defs))));
        Assert.Equal("failed",Assert.Single(restored!.Operations!.Export()).Result.Error);
    }
}
