using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Tests;

public sealed class A5IntegrationRegressionTests
{
    private static readonly SchemaReference SchemaId = new("A5.Integration.Schema", 1);
    private static readonly byte[] Secret = Enumerable.Range(1, 32).Select(i => (byte)i).ToArray();

    private static (GeneticsCore Core, InMemoryCoreTransactionStore Store,
        Func<CoreSaveSnapshot, CoreSaveState?> Restore) Setup(IReadOnlyList<string> stability, bool registerGate)
    {
        var core = new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(SchemaId,
            new[] { new ChromosomeSpec(1, 100) },
            new[]
            {
                new LocusSpec("Stability", 1, 10, new[] { new AlleleSpec("S", 1), new AlleleSpec("s", 0) }),
                new LocusSpec("Trait", 1, 20, new[] { new AlleleSpec("a", 0), new AlleleSpec("A", 1) })
            })));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("A5.Plant", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>>
            {
                ["Stability"] = new[] { "S", "S" },
                ["Trait"] = new[] { "a", "a" }
            })));
        Assert.True(core.Mutations.Register(new("A5.Forward", SchemaId, "mature", "Trait", "a", "A", 1,
            Array.Empty<AlleleCondition>())));
        if (registerGate)
            Assert.True(core.Mutations.RegisterStability(new("A5.Gate", SchemaId, "mature", "Stability", "S", "s", 1,
                MissingChance: 1)));
        var genes = new Dictionary<string, IReadOnlyList<string>>
        {
            ["Trait"] = new[] { "a", "a" }
        };
        if (stability.Count > 0) genes["Stability"] = stability;
        var record = new GeneticRecord(1, new GeneticMaterial(new GeneticIdentity("A5.Plant", SchemaId),
            GeneticMaterialKind.Individual, 2, new Dictionary<int, int> { [1] = 2 }, genes));
        var save = core.CreateSave("save");
        save.Lifecycle.Track(record, "plant", 1, new GeneticTime("game", 1), "created");
        var store = new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot) =>
            core.TryRestoreSave("save", snapshot, out var state) ? state : null;
        return (core, store, Restore);
    }

    [Fact]
    public void MaturityPreparationAppliesStabilityGateAndCommitsOnce()
    {
        var (core, store, restore) = Setup(Array.Empty<string>(), registerGate: true);
        var service = new MaturityPreparation(store, restore, core.Mutations, new CalculationRandom(Secret));
        var result = service.Prepare("plant", 0, "rules", 0, "mature", new GeneticTime("game", 2), 1, out var prepared);
        Assert.Equal(TransactionStatus.Prepared, result.Status);
        Assert.Equal(TransactionStatus.Committed, new CoreTransactions(store, restore).Commit(prepared!).Status);
        var material = restore(store.Read())!.Lifecycle.Find("plant")!;
        Assert.Equal(new[] { "A", "A" }, material.Record.Material.Genes["Trait"].ToArray());
        Assert.Equal(TransactionStatus.Reused,
            service.Prepare("plant", 0, "rules", 1, "mature", new GeneticTime("game", 2), 1, out _).Status);
        Assert.Equal(1, store.Read().Revision);
    }

    [Fact]
    public void StableMaterialSkipsMutationThroughMaturityPreparation()
    {
        var (core, store, restore) = Setup(new[] { "S", "S" }, registerGate: true);
        var service = new MaturityPreparation(store, restore, core.Mutations, new CalculationRandom(Secret));
        var result = service.Prepare("plant", 0, "rules", 0, "mature", new GeneticTime("game", 2), 1, out var prepared);
        Assert.Equal(TransactionStatus.Prepared, result.Status);
        Assert.Equal(TransactionStatus.Committed, new CoreTransactions(store, restore).Commit(prepared!).Status);
        var material = restore(store.Read())!.Lifecycle.Find("plant")!;
        Assert.Equal(new[] { "a", "a" }, material.Record.Material.Genes["Trait"].ToArray());
        Assert.Empty(restore(store.Read())!.Lifecycle.GeneticHistory("plant"));
    }
}
