using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class A5ReproductionTests
{
    private static readonly SchemaReference SchemaId = new("A5.Repro.Schema", 1);

    private static DefinitionRegistry Registry()
    {
        var registry = new DefinitionRegistry();
        Assert.Empty(registry.RegisterSchema(new GenomeSchema(SchemaId,
            new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("Color", 1, 10, new[] { new AlleleSpec("A", 1), new AlleleSpec("a", 0) }) })));
        Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition("A5.First", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>> { ["Color"] = new[] { "A", "a" } })));
        Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition("A5.Second", SchemaId, 2,
            new Dictionary<string, IReadOnlyList<string>> { ["Color"] = new[] { "A", "a" } })));
        return registry;
    }

    private static GeneticRecord Gamete(string species, params string[] alleles) =>
        new(1, new GeneticMaterial(new GeneticIdentity(species, SchemaId),
            GeneticMaterialKind.Gamete, alleles.Length,
            new Dictionary<int, int> { [1] = alleles.Length },
            new Dictionary<string, IReadOnlyList<string>> { ["Color"] = alleles }));

    private static GeneticRecord EmptyGamete(string species) =>
        new(1, new GeneticMaterial(new GeneticIdentity(species, SchemaId),
            GeneticMaterialKind.Gamete, 0,
            new Dictionary<int, int>(),
            new Dictionary<string, IReadOnlyList<string>>()));

    [Fact]
    public void UniversalEmptyGameteComplementsButOrdinaryEmptyIsRejected()
    {
        var registry = Registry();
        var permissions = new GametePermissions();
        var fusion = new GameteFusion(registry, permissions);
        var ordinary = Gamete("A5.Second", "A");
        var empty = EmptyGamete("A5.First");
        Assert.Equal(FusionStatus.InvalidGamete, fusion.Combine(empty, ordinary).Status);
        var universal = permissions.Set(empty, GametePermissions.IgnoreSpeciesRestriction, true, "A5.Unrestrict");
        var result = fusion.Combine(universal, ordinary);
        Assert.Equal(FusionStatus.Formed, result.Status);
        Assert.Equal("A5.Second", result.Offspring!.Material.Identity.SpeciesId);
        Assert.Equal(1, result.Offspring.Material.Ploidy);
        Assert.Equal(new[] { "A" }, result.Offspring.Material.Genes["Color"]);
        Assert.Empty(result.Offspring.Annotations.Permissions);
        var secondEmpty = permissions.Set(EmptyGamete("A5.Second"),
            GametePermissions.IgnoreSpeciesRestriction, true, "A5.Unrestrict");
        Assert.Equal(FusionStatus.EmptyOffspring, fusion.Combine(universal, secondEmpty).Status);
    }

    [Fact]
    public void PollinationTransferIsIndependentOfCandidateOrderAndRejectsDuplicates()
    {
        var registry = Registry();
        var rules = new ReproductionRegistry(registry);
        Assert.Empty(rules.Register(new("A5.Cross", "A5.First", ReproductionMode.CrossFertilization,
            TransferMode.Pollination, Array.Empty<string>())));
        var development = new DevelopmentRules(registry);
        Assert.True(development.Register(new("A5.First", 2, 4, 2, 4, new[] { "Color" },
            Array.Empty<string>(), Array.Empty<string>())));
        var factory = new InitialMaterialFactory(registry);
        var recipient = factory.Create("A5.First") with { MaterialId = "recipient" };
        var first = factory.Create("A5.First") with { MaterialId = "donor-1" };
        var second = factory.Create("A5.First") with { MaterialId = "donor-2" };
        var recipientParent = new ReproductionParent("recipient", recipient);
        var candidateOne = new PollenCandidate(new ReproductionParent("donor-1", first), 1);
        var candidateTwo = new PollenCandidate(new ReproductionParent("donor-2", second), 1);
        static PollinationService Service(DefinitionRegistry registry, ReproductionRegistry rules,
            DevelopmentRules development, int seed)
        {
            Random random = new(seed);
            IGeneticKernel Kernel(string _) => new ContractGeneticKernel(registry, new ChromosomeSegregation(registry),
                new SegregationOptions(SegregationMode.SingleGamete), new Random(seed + 1));
            return new(registry, rules, development, new GametePermissions(), Kernel, random);
        }
        var firstService = Service(registry, rules, development, 7);
        var secondService = Service(registry, rules, development, 7);
        var firstTransfer = firstService.Transfer("p1", "A5.Cross", recipientParent, new[] { candidateOne, candidateTwo }, 10, 20);
        var secondTransfer = secondService.Transfer("p1", "A5.Cross", recipientParent, new[] { candidateTwo, candidateOne }, 10, 20);
        Assert.Equal(PollinationStatus.Transferred, firstTransfer.Status);
        Assert.Equal(PollinationStatus.Transferred, secondTransfer.Status);
        Assert.Equal(firstTransfer.Transfer!.DonorId, secondTransfer.Transfer!.DonorId);
        Assert.Equal(firstTransfer.Transfer.Pollen.Material.Genes["Color"], secondTransfer.Transfer.Pollen.Material.Genes["Color"]);
        Assert.Equal(PollinationStatus.Rejected, firstService.Transfer("p2", "A5.Cross", recipientParent,
            new[] { candidateOne, candidateOne }, 10, 20).Status);
    }

    [Fact]
    public void EmptySegregationProductHasZeroPloidyAndNoChromosomes()
    {
        var registry = Registry();
        var parent = new GeneticRecord(1, new GeneticMaterial(new GeneticIdentity("A5.First", SchemaId),
            GeneticMaterialKind.Individual, 2, new Dictionary<int, int> { [1] = 2 },
            new Dictionary<string, IReadOnlyList<string>>()));
        var outcome = new ChromosomeSegregation(registry).Split(parent,
            new SegregationOptions(SegregationMode.SingleGamete), new Random(1));
        var product = Assert.Single(outcome.Products);
        Assert.Equal(0, product.Material.Ploidy);
        Assert.Empty(product.Material.Genes);
        Assert.Empty(product.Material.Chromosomes);
        Assert.Empty(new MaterialValidation(registry).Validate(product));
    }

    [Fact]
    public void InfertileParentCannotReproduceSexuallyButCanClone()
    {
        var registry = Registry();
        var rules = new ReproductionRegistry(registry);
        Assert.Empty(rules.Register(new("A5.Self", "A5.First", ReproductionMode.SelfFertilization,
            TransferMode.Direct, Array.Empty<string>())));
        Assert.Empty(rules.Register(new("A5.Clone", "A5.First", ReproductionMode.Clonal,
            TransferMode.Direct, Array.Empty<string>())));
        var development = new DevelopmentRules(registry);
        Assert.True(development.Register(new("A5.First", 2, 4, 2, 2, new[] { "Color" },
            Array.Empty<string>(), Array.Empty<string>())));
        var parentRecord = new GeneticRecord(1, new GeneticMaterial(new GeneticIdentity("A5.First", SchemaId),
            GeneticMaterialKind.Individual, 3, new Dictionary<int, int> { [1] = 3 },
            new Dictionary<string, IReadOnlyList<string>> { ["Color"] = new[] { "A", "a", "a" } }));
        var parent = new ReproductionParent("plant", parentRecord);
        Random random = new(1);
        IGeneticKernel Kernel(string _) => new ContractGeneticKernel(registry, new ChromosomeSegregation(registry),
            new SegregationOptions(SegregationMode.SingleGamete), random);
        var pipeline = new ReproductionPipeline(registry, rules, development, new GametePermissions(), Kernel, random);
        Assert.Equal(ReproductionStatus.ParentInfertile, pipeline.Execute("A5.Self", parent, parent).Status);
        var clone = pipeline.Execute("A5.Clone", parent);
        Assert.Equal(ReproductionStatus.Formed, clone.Status);
        Assert.Equal(3, clone.Offspring!.Material.Ploidy);
    }

    [Fact]
    public void ExplicitCrossSpeciesRuleRequiresResolver()
    {
        var registry = Registry();
        var rules = new ReproductionRegistry(registry);
        Assert.Empty(rules.Register(new("A5.Cross", "A5.First", ReproductionMode.CrossFertilization,
            TransferMode.Direct, new[] { "A5.Second" })));
        var development = new DevelopmentRules(registry);
        Assert.True(development.Register(new("A5.First", 2, 4, 2, 4, new[] { "Color" },
            Array.Empty<string>(), Array.Empty<string>())));
        Assert.True(development.Register(new("A5.Second", 2, 4, 2, 4, new[] { "Color" },
            Array.Empty<string>(), Array.Empty<string>())));
        var first = new ReproductionParent("first", new InitialMaterialFactory(registry).Create("A5.First"));
        var second = new ReproductionParent("second", new InitialMaterialFactory(registry).Create("A5.Second"));
        Random random = new(1);
        IGeneticKernel Kernel(string _) => new ContractGeneticKernel(registry, new ChromosomeSegregation(registry),
            new SegregationOptions(SegregationMode.SingleGamete), random);
        var pipeline = new ReproductionPipeline(registry, rules, development, new GametePermissions(), Kernel, random);
        Assert.Equal(ReproductionStatus.FusionFailed, pipeline.Execute("A5.Cross", first, second).Status);
        Assert.Equal(FusionStatus.UnresolvedOffspring, pipeline.Execute("A5.Cross", first, second).Fusion);
        var formed = pipeline.Execute("A5.Cross", first, second, resolveOffspring: (_, _) => "A5.Second");
        Assert.Equal(ReproductionStatus.Formed, formed.Status);
        Assert.Equal("A5.Second", formed.Offspring!.Material.Identity.SpeciesId);
    }
}
