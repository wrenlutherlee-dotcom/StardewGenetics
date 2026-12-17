using System.Text.Json;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class A5ResourceRegistrationTests
{
    [Fact]
    public void ContentPackLoadsMutationGateAndFreezesRules()
    {
        var schema = new SchemaReference("pack.a.schema", 1);
        var genes = new Dictionary<string, IReadOnlyList<string>>
        {
            ["Stability"] = new[] { "S", "s" },
            ["Trait"] = new[] { "a", "a" }
        };
        var pack = new GeneticContentPack
        {
            FormatVersion = 1,
            OwnerId = "pack.a",
            Version = "1.0",
            Schemas = new[]
            {
                new GenomeSchema(schema, new[] { new ChromosomeSpec(1, 100) },
                    new[]
                    {
                        new LocusSpec("Stability", 1, 10, new[] { new AlleleSpec("S", 1), new AlleleSpec("s", 0) }),
                        new LocusSpec("Trait", 1, 20, new[] { new AlleleSpec("a", 0), new AlleleSpec("A", 1) })
                    })
            },
            Species = new[] { new SpeciesDefinition("pack.a.plant", schema, 2, genes) },
            Mutations = new[]
            {
                new MutationDefinition("pack.a.forward", schema, "mature", "Trait", "a", "A", 1,
                    Array.Empty<AlleleCondition>())
            },
            MutationGates = new[]
            {
                new MutationStabilityRule("pack.a.gate", schema, "mature", "Stability", "S", "s", 0.5)
            }
        };
        var json = JsonSerializer.Serialize(pack, new JsonSerializerOptions
        {
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter(null, false) }
        });
        var result = ContentPackLoader.Load(new[] { new ContentPackSource("pack.a", json) });
        Assert.Empty(result.Errors);
        Assert.NotNull(result.Core);
        Assert.Equal("pack.a.gate", Assert.Single(result.Core!.Mutations.ExportStabilityRules()).Id);
        result.Core.FreezeRules();
        Assert.StartsWith("sg-effective-v2:", result.Core.EffectiveRuleFingerprint);
        Assert.False(string.IsNullOrWhiteSpace(result.Core.EffectiveRuleFingerprint));
    }

    [Fact]
    public void RecipeRegistrationRejectsUnknownOperationAndKindMismatch()
    {
        var defs = new DefinitionRegistry();
        var schema = new SchemaReference("A5.Recipe.Schema", 1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(schema,
            new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("L", 1, 10, new[] { new AlleleSpec("A", 1) }) })));
        var operations = new OperationRegistry(defs);
        BasicOperations.Register(operations, new GametePermissions());
        var recipes = new OperationRecipes(operations);
        Assert.False(recipes.Register(new OperationRecipe("A5.Missing", "missing.operation",
            new[] { new GeneticInputRequirement(GeneticMaterialKind.Gamete, true) },
            Array.Empty<ResourceRequirement>(), 1)));
        Assert.False(recipes.Register(new OperationRecipe("A5.WrongKind", BasicOperations.Copy,
            new[] { new GeneticInputRequirement(GeneticMaterialKind.Individual, true) },
            Array.Empty<ResourceRequirement>(), 1)));
        Assert.True(recipes.Register(new OperationRecipe("A5.Copy", BasicOperations.Copy,
            new[] { new GeneticInputRequirement(GeneticMaterialKind.Gamete, true) },
            Array.Empty<ResourceRequirement>(), 1)));
        Assert.False(recipes.Register(new OperationRecipe("A5.BadParameter", BasicOperations.Copy,
            new[] { new GeneticInputRequirement(GeneticMaterialKind.Gamete, true) },
            Array.Empty<ResourceRequirement>(), 1,
            new Dictionary<string, string> { [" "] = "value" })));
    }
}
