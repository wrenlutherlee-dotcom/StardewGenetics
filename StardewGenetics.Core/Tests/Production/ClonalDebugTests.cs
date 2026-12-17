using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class ClonalRuleGuardTests
{
    [Fact]
    public void CoreClonalOutcomeRejectsNonClonalAndUnknownRules()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})));
        Assert.Empty(core.ReproductionRules.Register(new("pack.self","pack.plant",
            ReproductionMode.SelfFertilization,TransferMode.Direct,Array.Empty<string>())));
        Assert.Empty(core.ReproductionRules.Register(new("pack.clone","pack.plant",
            ReproductionMode.Clonal,TransferMode.Direct,Array.Empty<string>())));
        Assert.True(core.Development.Register(new("pack.plant",2,4,2,4,new[]{"Color"},
            Array.Empty<string>(),Array.Empty<string>())));
        core.FreezeRules();
        var parent=new InitialMaterialFactory(core.Definitions).Create("pack.plant");
        Assert.Equal(ReproductionStatus.Rejected,
            core.CreateClonalOutcome("save","tx","fp","pack.self","parent",parent).Status);
        Assert.Equal(ReproductionStatus.Rejected,
            core.CreateClonalOutcome("save","tx","fp","missing","parent",parent).Status);
        Assert.Equal(ReproductionStatus.Formed,
            core.CreateClonalOutcome("save","tx","fp","pack.clone","parent",parent).Status);
    }
}
