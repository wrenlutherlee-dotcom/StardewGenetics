using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class A5MutationAndPhenotypeTests
{
    private static readonly SchemaReference SchemaId = new("A5.Expression.Schema", 1);

    private sealed class SequenceRandom : Random
    {
        private readonly Queue<double> values;
        public SequenceRandom(params double[] values) => this.values = new(values);
        public int Remaining => values.Count;
        public override double NextDouble() => values.Count == 0
            ? throw new InvalidOperationException("Unexpected random draw.")
            : values.Dequeue();
    }

    private sealed class ThrowRandom : Random
    {
        public override double NextDouble() => throw new InvalidOperationException("Unexpected random draw.");
    }

    private static (DefinitionRegistry Registry, GenomeSchema Schema, SpeciesDefinition Species) Setup()
    {
        var schema = new GenomeSchema(SchemaId, new[] { new ChromosomeSpec(1, 100) },
            new[]
            {
                new LocusSpec("Stability", 1, 10, new[] { new AlleleSpec("S", 1), new AlleleSpec("s", 0) }),
                new LocusSpec("Trait", 1, 20, new[] { new AlleleSpec("a", 0), new AlleleSpec("A", 1) })
            });
        var genes = new Dictionary<string, IReadOnlyList<string>>
        {
            ["Stability"] = new[] { "S", "S" },
            ["Trait"] = new[] { "a", "a" }
        };
        var species = new SpeciesDefinition("A5.Plant", SchemaId, 2, genes);
        var registry = new DefinitionRegistry();
        Assert.Empty(registry.RegisterSchema(schema));
        Assert.Empty(registry.RegisterSpecies(species));
        return (registry, schema, species);
    }

    private static GeneticRecord Individual(string species, IReadOnlyDictionary<string, IReadOnlyList<string>> genes) =>
        new(1, new GeneticMaterial(new GeneticIdentity(species, SchemaId),
            GeneticMaterialKind.Individual, 2, new Dictionary<int, int> { [1] = 2 }, genes));

    [Fact]
    public void StabilityGateUsesConfiguredStableAndUnstableAlleles()
    {
        var (registry, schema, _) = Setup();
        var mutations = new MutationService(registry);
        Assert.True(mutations.Register(new("A5.Forward", SchemaId, "mature", "Trait", "a", "A", 1,
            Array.Empty<AlleleCondition>())));
        Assert.True(mutations.RegisterStability(new("A5.Gate", SchemaId, "mature", "Stability", "S", "s", 0.5, 0.75)));

        var stable = Individual("A5.Plant", new Dictionary<string, IReadOnlyList<string>>
        {
            ["Stability"] = new[] { "S", "S" },
            ["Trait"] = new[] { "a", "a" }
        });
        var stableOutcome = mutations.Apply(stable, "mature", new ThrowRandom());
        Assert.Empty(stableOutcome.Events);
        Assert.Same(stable, stableOutcome.Record);

        var heterozygous = Individual("A5.Plant", new Dictionary<string, IReadOnlyList<string>>
        {
            ["Stability"] = new[] { "S", "s" },
            ["Trait"] = new[] { "a", "a" }
        });
        var passed = new SequenceRandom(0.24, 0.0, 0.0, 0.0, 0.0);
        var mutated = mutations.Apply(heterozygous, "mature", passed);
        Assert.Equal(new[] { "A", "A" }, mutated.Record.Material.Genes["Trait"].ToArray());
        Assert.Equal(2, mutated.Events.Count);
        Assert.Equal(0, passed.Remaining);

        var failed = new SequenceRandom(0.25);
        var skipped = mutations.Apply(heterozygous, "mature", failed);
        Assert.Empty(skipped.Events);
        Assert.Same(heterozygous, skipped.Record);
        Assert.Equal(0, failed.Remaining);

        var missingStability = Individual("A5.Plant", new Dictionary<string, IReadOnlyList<string>>
        {
            ["Trait"] = new[] { "a", "a" }
        });
        Assert.Empty(mutations.Apply(missingStability, "mature", new SequenceRandom(0.8)).Events);
        var missingPassed = mutations.Apply(missingStability, "mature", new SequenceRandom(0.1, 0, 0, 0, 0));
        Assert.Equal(new[] { "A", "A" }, missingPassed.Record.Material.Genes["Trait"].ToArray());

        var environmentZero = mutations.Apply(heterozygous, "mature", new ThrowRandom(), 0);
        Assert.Empty(environmentZero.Events);

        Assert.True(mutations.TryEvaluateStabilityChance(stable, "mature", out var stableChance));
        Assert.Equal(0, stableChance);
        Assert.True(mutations.TryEvaluateStabilityChance(heterozygous, "mature", out var heteroChance));
        Assert.Equal(0.25, heteroChance);
        Assert.True(mutations.TryEvaluateStabilityChance(missingStability, "mature", out var missingChance));
        Assert.Equal(0.75, missingChance);
        Assert.False(mutations.TryEvaluateStabilityChance(stable, "other", out _));
    }

    [Fact]
    public void StabilityLocusMutationIsBlockedUnlessGateAllowsIt()
    {
        var (registry, _, _) = Setup();
        var blocked = new MutationService(registry);
        Assert.True(blocked.Register(new("A5.Stability", SchemaId, "mature", "Stability", "S", "s", 1,
            Array.Empty<AlleleCondition>())));
        Assert.True(blocked.RegisterStability(new("A5.Gate", SchemaId, "mature", "Stability", "S", "s", 1)));
        var record = Individual("A5.Plant", new Dictionary<string, IReadOnlyList<string>>
        {
            ["Stability"] = new[] { "S", "s" },
            ["Trait"] = new[] { "a", "a" }
        });
        var blockedOutcome = blocked.Apply(record, "mature", new SequenceRandom(0.1));
        Assert.Empty(blockedOutcome.Events);
        Assert.Same(record, blockedOutcome.Record);

        var allowed = new MutationService(registry);
        Assert.True(allowed.Register(new("A5.Stability", SchemaId, "mature", "Stability", "S", "s", 1,
            Array.Empty<AlleleCondition>())));
        Assert.True(allowed.RegisterStability(new("A5.Gate", SchemaId, "mature", "Stability", "S", "s", 1,
            AllowStabilityMutation: true)));
        var allowedOutcome = allowed.Apply(record, "mature", new SequenceRandom(0.1, 0.0, 0.0));
        Assert.Equal(new[] { "s", "s" }, allowedOutcome.Record.Material.Genes["Stability"].ToArray());
        Assert.Single(allowedOutcome.Events);
    }

    [Fact]
    public void SpeciesRestrictionAndRegistrationValidationApplyToMutations()
    {
        var (registry, _, _) = Setup();
        Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition("A5.Other", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>>
            {
                ["Stability"] = new[] { "S", "S" },
                ["Trait"] = new[] { "a", "a" }
            })));
        var mutations = new MutationService(registry);
        var restricted = new MutationDefinition("A5.Forward", SchemaId, "mature", "Trait", "a", "A", 1,
            Array.Empty<AlleleCondition>()) { SpeciesId = "A5.Plant" };
        Assert.True(mutations.Register(restricted));
        Assert.False(mutations.Register(restricted with { Id = "A5.WrongSpecies", SpeciesId = "Missing" }));
        Assert.False(mutations.Register(new("A5.BadChance", SchemaId, "mature", "Trait", "a", "A", 1.1,
            Array.Empty<AlleleCondition>())));
        Assert.False(mutations.Register(new("A5.BadTarget", SchemaId, "mature", "Trait", "a", "missing", 1,
            Array.Empty<AlleleCondition>())));
        Assert.False(mutations.Register(new("A5.BadCondition", SchemaId, "mature", "Trait", "a", "A", 1,
            new[] { new AlleleCondition("Trait", "A", 2, 1) })));
        Assert.False(mutations.RegisterStability(new("A5.BadGate", SchemaId, "mature", "Stability", "S", "s", 1.2)));
        Assert.True(mutations.RegisterStability(new("A5.Gate", SchemaId, "mature", "Stability", "S", "s", 0.5)));
        Assert.False(mutations.RegisterStability(new("A5.SecondGate", SchemaId, "mature", "Stability", "S", "s", 0.5)));

        var other = Individual("A5.Other", new Dictionary<string, IReadOnlyList<string>>
        {
            ["Stability"] = new[] { "S", "S" },
            ["Trait"] = new[] { "a", "a" }
        });
        var blocked = new MutationService(registry);
        blocked.Register(new MutationDefinition("A5.Forward", SchemaId, "mature", "Trait", "a", "A", 1,
            Array.Empty<AlleleCondition>()) { SpeciesId = "A5.Plant" });
        Assert.Empty(blocked.Apply(other, "mature", new ThrowRandom()).Events);
        var allowed = blocked.Apply(Individual("A5.Plant", new Dictionary<string, IReadOnlyList<string>>
        {
            ["Stability"] = new[] { "S", "S" },
            ["Trait"] = new[] { "a", "a" }
        }), "mature", new SequenceRandom(0.0, 0.0, 0.0, 0.0));
        Assert.Equal(2, allowed.Events.Count);
        Assert.Equal(new[] { "A", "A" }, allowed.Record.Material.Genes["Trait"].ToArray());
    }

    [Fact]
    public void FreezeRejectsUncomputableExpressionReferences()
    {
        var core = new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(SchemaId,
            new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("L", 1, 10, new[] { new AlleleSpec("A", 1) }) })));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("A5.Plant", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>> { ["L"] = new[] { "A", "A" } })));
        Assert.True(core.Traits.Register(new TraitRule("A5.Trait", SchemaId, "A5.Missing",
            Array.Empty<AlleleCondition>(), 0, NumericValue: 1)));
        var error = Assert.Throws<InvalidOperationException>(() => core.FreezeRules());
        Assert.Contains("A5.Trait", error.Message);
        Assert.Contains("A5.Missing", error.Message);
        Assert.False(core.RulesFrozen);

        var mismatch = new GeneticsCore();
        Assert.Empty(mismatch.Definitions.RegisterSchema(new GenomeSchema(SchemaId,
            new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("L", 1, 10, new[] { new AlleleSpec("A", 1) }) })));
        Assert.Empty(mismatch.Definitions.RegisterSpecies(new SpeciesDefinition("A5.Plant", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>> { ["L"] = new[] { "A", "A" } })));
        Assert.True(mismatch.Phenotypes.Register(new EffectDefinition("A5.Discrete", EffectAggregation.DiscreteSet)));
        Assert.True(mismatch.Traits.Register(new TraitRule("A5.Trait", SchemaId, "A5.Discrete",
            Array.Empty<AlleleCondition>(), 0, NumericValue: 1)));
        Assert.Throws<InvalidOperationException>(() => mismatch.FreezeRules());

        var duplicate = new GeneticsCore();
        Assert.Empty(duplicate.Definitions.RegisterSchema(new GenomeSchema(SchemaId,
            new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("L", 1, 10, new[] { new AlleleSpec("A", 1) }) })));
        Assert.Empty(duplicate.Definitions.RegisterSpecies(new SpeciesDefinition("A5.Plant", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>> { ["L"] = new[] { "A", "A" } })));
        Assert.True(duplicate.Phenotypes.Register(new EffectDefinition("A5.Numeric", EffectAggregation.Sum)));
        Assert.True(duplicate.Traits.Register(new TraitRule("A5.Same", SchemaId, "A5.Numeric",
            Array.Empty<AlleleCondition>(), 0, NumericValue: 1)));
        Assert.True(duplicate.Dosage.Register(new DosageTraitRule("A5.Same", SchemaId, "L", "A5.Numeric",
            AlleleExpressionMode.Dosage, DosageBasis.ChromosomeCopies,
            new Dictionary<string, double> { ["A"] = 1 })));
        Assert.Throws<InvalidOperationException>(() => duplicate.FreezeRules());
    }

    [Fact]
    public void MultiLocusPhenotypeAggregatesConditionsDosageAndInteractions()
    {
        var core = new GeneticsCore();
        var schema = new SchemaReference("A5.Multi.Schema", 1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[] { new ChromosomeSpec(1, 100), new ChromosomeSpec(2, 100) },
            new[]
            {
                new LocusSpec("L1", 1, 10, new[] { new AlleleSpec("A", 1), new AlleleSpec("a", 0) }),
                new LocusSpec("L2", 2, 10, new[] { new AlleleSpec("B", 1), new AlleleSpec("b", 0) })
            })));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("A5.Plant", schema, 2,
            new Dictionary<string, IReadOnlyList<string>>
            {
                ["L1"] = new[] { "A", "a" },
                ["L2"] = new[] { "B", "b" }
            })));
        Assert.True(core.Phenotypes.Register(new EffectDefinition("A5.Score", EffectAggregation.Sum)));
        Assert.True(core.Traits.Register(new TraitRule("A5.L1", schema, "A5.Score",
            new[] { new AlleleCondition("L1", "A", 1) }, 1, NumericValue: 2)));
        Assert.True(core.Dosage.Register(new DosageTraitRule("A5.L2", schema, "L2", "A5.Score",
            AlleleExpressionMode.Dosage, DosageBasis.ChromosomeCopies,
            new Dictionary<string, double> { ["B"] = 6 })));
        Assert.True(core.Interactions.Register(new GeneInteractionRule("A5.Interaction", schema,
            "phenotype", "A5.Score", Array.Empty<AlleleCondition>(), Array.Empty<PhaseCondition>(),
            InteractionAction.Multiply, 2)));
        core.FreezeRules();
        var record = core.InitialMaterials.Create("A5.Plant");
        var effect = Assert.Single(core.Query.EvaluatePhenotype(record));
        Assert.Equal("A5.Score", effect.EffectId);
        Assert.Equal(10, effect.NumericValue);
        Assert.Equal(2, effect.Contributors.Count);
        Assert.Equal(new[] { "A5.Interaction" }, effect.Interactions);
    }

    [Fact]
    public void TraitPriorityAndSpeciesScopedInteractionsAreStable()
    {
        var schema = new GenomeSchema(SchemaId,
            new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("L", 1, 10, new[] { new AlleleSpec("A", 1), new AlleleSpec("a", 0) }) });
        var defs = new DefinitionRegistry();
        Assert.Empty(defs.RegisterSchema(schema));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("A5.First", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>> { ["L"] = new[] { "A", "a" } })));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("A5.Second", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>> { ["L"] = new[] { "A", "a" } })));
        var traits = new TraitExpression(defs);
        Assert.True(traits.Register(new TraitRule("A5.Low", SchemaId, "A5.Value",
            new[] { new AlleleCondition("L", "A") }, 1, NumericValue: 1)));
        Assert.True(traits.Register(new TraitRule("A5.High", SchemaId, "A5.Value",
            new[] { new AlleleCondition("L", "A") }, 5, NumericValue: 5)));
        var first = Individual("A5.First", new Dictionary<string, IReadOnlyList<string>> { ["L"] = new[] { "A", "a" } });
        var effects = traits.Evaluate(first);
        Assert.Equal("A5.Value", Assert.Single(effects).EffectId);
        Assert.Equal(5d, Assert.Single(effects).NumericValue);
        Assert.Equal(2, traits.EvaluateAll(first).Count);

        var interactions = new GeneInteractions(defs);
        Assert.True(interactions.Register(new GeneInteractionRule("A5.OnlyFirst", SchemaId, "stage", "target",
            Array.Empty<AlleleCondition>(), Array.Empty<PhaseCondition>(), InteractionAction.Add, 4)
        { SpeciesId = "A5.First" }));
        Assert.Equal(5, interactions.Evaluate(first, "stage", "target", 1).Value);
        var second = Individual("A5.Second", new Dictionary<string, IReadOnlyList<string>> { ["L"] = new[] { "A", "a" } });
        Assert.Equal(1, interactions.Evaluate(second, "stage", "target", 1).Value);
        Assert.Empty(interactions.Evaluate(second, "stage", "target", 1).AppliedRules);

        var dosage = new DosageTraits(defs);
        var invalid = first with { Material = first.Material with { Ploidy = 0 } };
        Assert.Throws<ArgumentException>(() => dosage.Evaluate(invalid));
    }
}
