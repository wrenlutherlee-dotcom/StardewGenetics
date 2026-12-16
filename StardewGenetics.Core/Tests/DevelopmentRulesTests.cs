using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class DevelopmentRulesTests
{
    [Fact]
    public void AbnormalTriploidCanLiveButBeSterileAndBirthIsRecordedOnce()
    {
        var registry = new DefinitionRegistry();
        var id = new SchemaReference("Pack.Schema",1);
        Assert.Empty(registry.RegisterSchema(new GenomeSchema(id,new[] { new ChromosomeSpec(1,100) },
            new[] { new LocusSpec("Color",1,10,new[] { new AlleleSpec("A",1) }) })));
        Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "A","A" } })));
        var rules = new DevelopmentRules(registry);
        Assert.True(rules.Register(new("Pack.Plant",2,4,2,2,new[] { "Color" },
            new[] { "development_failure" },Array.Empty<string>(),RandomDevelopmentFailureChance:1)));
        var record = new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Individual,3,new Dictionary<int,int> { [1] = 3 },
            new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "A","A","A" } }));
        var result = rules.Evaluate(record);
        Assert.True(result.Valid);
        Assert.True(result.Viable);
        Assert.False(result.Fertile);
        Assert.Contains(result.Abnormalities,a => a.Type == "nonreference_ploidy");
        // 材料终态不改变其遗传发育能力；实际死亡不能由 Evaluate 推断。
        var lifecycle=new StardewGenetics.Core.History.LifecycleService(registry);
        lifecycle.Track(record,"plant",1,new("game",1),"created");
        Assert.True(lifecycle.ChangeState("plant","core.dead",new("game",2),"dead","test"));
        Assert.True(rules.Evaluate(lifecycle.Find("plant")!.Record).Viable);
        var restored=new StardewGenetics.Core.History.LifecycleService(registry);
        Assert.True(restored.Restore(lifecycle.Export()));
        Assert.Equal("core.dead",restored.Find("plant")!.State);
        Assert.True(rules.Evaluate(restored.Find("plant")!.Record).Viable);
        var born = rules.RecordBirthOutcome(record,new Random(1));
        Assert.False(rules.Evaluate(born).Viable);
        Assert.Same(born,rules.RecordBirthOutcome(born,new Random(2)));
        Assert.Single(born.Annotations.Abnormalities);
    }
}
