using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class ReproductionRegistryTests
{
    [Fact]
    public void OneSpeciesSupportsMultipleModesAndIdentityControlsSelfing()
    {
        var defs = new DefinitionRegistry();
        var id = new SchemaReference("Pack.Schema", 1);
        var genes = new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "A", "A" } };
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id, new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("Color", 1, 1, new[] { new AlleleSpec("A", 1) }) })));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant", id, 2, genes)));
        var rules = new ReproductionRegistry(defs);
        Assert.Empty(rules.Register(new("self", "Pack.Plant", ReproductionMode.SelfFertilization, TransferMode.Pollination, Array.Empty<string>())));
        Assert.Empty(rules.Register(new("cross", "Pack.Plant", ReproductionMode.CrossFertilization, TransferMode.Pollination, Array.Empty<string>())));
        Assert.Empty(rules.Register(new("clone", "Pack.Plant", ReproductionMode.Clonal, TransferMode.Direct, Array.Empty<string>())));
        Assert.Equal(3, rules.ForSpecies("Pack.Plant").Count);
        var record = new GeneticRecord(1, new GeneticMaterial(new GeneticIdentity("Pack.Plant", id),
            GeneticMaterialKind.Individual, 2, new Dictionary<int,int> { [1] = 2 }, genes));
        var a = new ReproductionParent("a", record);
        var b = new ReproductionParent("b", record);
        var check = new ReproductionEligibility(rules, new MaterialValidation(defs), _ => true);
        Assert.Empty(check.Check("self", a, a));
        Assert.Empty(check.Check("cross", a, b));
        Assert.Empty(check.Check("clone", a));
        Assert.Contains(ReproductionError.WrongIndividualRelation, check.Check("self", a, b));
        Assert.Contains(ReproductionError.WrongIndividualRelation, check.Check("cross", a, a));
        Assert.Contains(ReproductionError.WrongParentCount, check.Check("clone", a, b));
        var blocked = new ReproductionEligibility(rules, new MaterialValidation(defs), _ => false);
        Assert.Contains(ReproductionError.ParentNotViable, blocked.Check("clone", a));
    }
}
