using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class A5LineageAndCloneTests
{
    private static readonly SchemaReference SchemaId = new("A5.Lineage.Schema", 1);

    private sealed class ZeroRandom : Random
    {
        public override double NextDouble() => 0;
    }

    private static (DefinitionRegistry Registry, SpeciesDefinition Species) Setup()
    {
        var schema = new GenomeSchema(SchemaId, new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("L", 1, 10, new[] { new AlleleSpec("a", 0), new AlleleSpec("A", 1), new AlleleSpec("T", 0) }) });
        var genes = new Dictionary<string, IReadOnlyList<string>> { ["L"] = new[] { "a", "a" } };
        var registry = new DefinitionRegistry();
        Assert.Empty(registry.RegisterSchema(schema));
        var species = new SpeciesDefinition("A5.Plant", SchemaId, 2, genes);
        Assert.Empty(registry.RegisterSpecies(species));
        return (registry, species);
    }

    [Fact]
    public void CloneDeepCopiesGeneticContentAndDropsAnnotationsAndLineage()
    {
        var (registry, _) = Setup();
        var mutableGenes = new List<string> { "a", "a" };
        var genes = new Dictionary<string, IReadOnlyList<string>> { ["L"] = mutableGenes };
        var chromosomes = new Dictionary<int, int> { [1] = 2 };
        var parent = new GeneticRecord(1, new GeneticMaterial(new GeneticIdentity("A5.Plant", SchemaId),
            GeneticMaterialKind.Individual, 2, chromosomes, genes))
        {
            Annotations = new GeneticAnnotations
            {
                Abnormalities = new[] { new GeneticAbnormality("A5.History", "recorded", "birth") },
                Modifications = new[] { new GeneticModification("A5.Modified") },
                Origin = new GeneticOrigin("A5.Method", new[] { "parent-1" })
            },
            Lineage = new LineageReference("family", "node", 0, LineageStatus.Known)
        };
        var kernel = new ContractGeneticKernel(registry, new ChromosomeSegregation(registry),
            new SegregationOptions(SegregationMode.SingleGamete), new Random(1));
        var clone = kernel.CloneGeneticContent(parent);
        Assert.Equal(parent.Material.Identity, clone.Material.Identity);
        Assert.Equal(parent.Material.Ploidy, clone.Material.Ploidy);
        Assert.Equal(parent.Material.Genes["L"].ToArray(), clone.Material.Genes["L"].ToArray());
        Assert.NotSame(parent.Material.Genes, clone.Material.Genes);
        Assert.NotSame(parent.Material.Genes["L"], clone.Material.Genes["L"]);
        Assert.NotSame(parent.Material.Chromosomes, clone.Material.Chromosomes);
        Assert.Null(clone.Lineage);
        Assert.Null(clone.MaterialId);
        Assert.Empty(clone.Annotations.Abnormalities);
        Assert.Empty(clone.Annotations.Modifications);
        Assert.Null(clone.Annotations.Origin);
        Assert.NotEmpty(parent.Annotations.Abnormalities);
        mutableGenes[0] = "A";
        chromosomes[1] = 9;
        Assert.Equal(new[] { "a", "a" }, clone.Material.Genes["L"].ToArray());
        Assert.Equal(2, clone.Material.Chromosomes[1]);
    }

    [Fact]
    public void InducedMutationSelectionDoesNotDependOnRegistrationOrder()
    {
        var (registry, _) = Setup();
        var record = new GeneticRecord(1, new GeneticMaterial(new GeneticIdentity("A5.Plant", SchemaId),
            GeneticMaterialKind.Individual, 2, new Dictionary<int, int> { [1] = 2 },
            new Dictionary<string, IReadOnlyList<string>> { ["L"] = new[] { "a", "a" } }));
        MutationOutcome Run(bool reverse)
        {
            var service = new MutationService(registry);
            var rules = new[]
            {
                new MutationDefinition("A5.RuleB", SchemaId, "induce", "L", "a", "A", 1, Array.Empty<AlleleCondition>()),
                new MutationDefinition("A5.RuleA", SchemaId, "induce", "L", "a", "T", 1, Array.Empty<AlleleCondition>())
            };
            foreach (var rule in reverse ? rules.Reverse() : rules)
                Assert.True(service.Register(rule));
            return service.Induce(record, "induce", "L", 0, new ZeroRandom());
        }
        var forward = Run(false);
        var reversed = Run(true);
        var eventForward = Assert.Single(forward.Events);
        var eventReversed = Assert.Single(reversed.Events);
        Assert.Equal("A5.RuleA", eventForward.RuleId);
        Assert.Equal(eventForward, eventReversed);
        Assert.Equal(new[] { "T", "a" }, forward.Record.Material.Genes["L"].ToArray());
        Assert.Equal(new[] { "a", "a" }, record.Material.Genes["L"].ToArray());
    }

    [Fact]
    public void LineagePoliciesAndUnknownOrMixedParentsRemainExplicit()
    {
        var (registry, _) = Setup();
        var template = new InitialMaterialFactory(registry).Create("A5.Plant");
        var lineage = new LineageService(registry);
        var a = lineage.Found(template, "a", "family-a");
        var b = lineage.Found(template, "b", "family-b");
        var hybrid = lineage.Descend(template, "c", "cross", LineageOperation.Sexual, new[] { a, b }, "hybrid");
        Assert.Equal("hybrid", hybrid.Lineage!.FamilyId);
        Assert.Equal(1, hybrid.Lineage.Generation);
        var firstParent = lineage.Descend(template, "d", "cross", LineageOperation.Sexual, new[] { a, b },
            "ignored-family", HybridFamilyPolicy.FirstParent);
        Assert.Equal("family-a", firstParent.Lineage!.FamilyId);
        Assert.Equal(1, firstParent.Lineage.Generation);
        var sameFamilyChild = lineage.Descend(template, "e", "self", LineageOperation.Sexual,
            new[] { hybrid, hybrid }, "unused-family");
        Assert.Equal("hybrid", sameFamilyChild.Lineage!.FamilyId);
        Assert.Equal(2, sameFamilyChild.Lineage.Generation);
        var clone = lineage.Descend(template, "f", "clone", LineageOperation.Clonal, new[] { hybrid });
        Assert.Equal("hybrid", clone.Lineage!.FamilyId);
        Assert.Equal(1, clone.Lineage.Generation);

        var unknownParent = template with
        {
            Lineage = new LineageReference("unknown-family", null, null, LineageStatus.Unknown)
        };
        var unknownClone = lineage.Descend(template, "g", "clone", LineageOperation.Clonal,
            new[] { unknownParent }, "new-unknown-family");
        Assert.Equal(LineageStatus.Unknown, unknownClone.Lineage!.Status);
        Assert.Null(unknownClone.Lineage.Generation);
        Assert.Equal("new-unknown-family", unknownClone.Lineage.FamilyId);

        var mixedParent = template with
        {
            Lineage = new LineageReference("mixed-family", null, null, LineageStatus.Mixed)
        };
        var mixedChild = lineage.Descend(template, "h", "cross", LineageOperation.Sexual,
            new[] { mixedParent, a }, "new-mixed-family");
        Assert.Equal(LineageStatus.Mixed, mixedChild.Lineage!.Status);
        Assert.Null(mixedChild.Lineage.Generation);
        Assert.Equal("new-mixed-family", mixedChild.Lineage.FamilyId);

        var snapshot = lineage.Export();
        var tampered = snapshot with
        {
            Nodes = snapshot.Nodes.Select(n => n.Id == "f" ? n with { FamilyId = "wrong" } : n).ToArray()
        };
        var restored = new LineageService(registry);
        Assert.False(restored.Restore(tampered));
        Assert.Empty(restored.Export().Nodes);
        Assert.True(restored.Restore(snapshot));
        Assert.Equal(snapshot.Nodes.Count, restored.Export().Nodes.Count);
    }
}
