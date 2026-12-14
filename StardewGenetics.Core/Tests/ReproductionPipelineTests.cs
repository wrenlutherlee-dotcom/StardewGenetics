using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class ReproductionPipelineTests
{
    [Fact]
    public void PollinationRequiresTransferAndReturnsRecordedOffspring()
    {
        var defs = new DefinitionRegistry();
        var id = new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[] { new ChromosomeSpec(1,100) },
            new[] { new LocusSpec("Color",1,10,new[] { new AlleleSpec("A",1),new AlleleSpec("a",0) }) })));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "A","a" } })));
        var rules = new ReproductionRegistry(defs);
        Assert.Empty(rules.Register(new("Pack.Self","Pack.Plant",ReproductionMode.SelfFertilization,
            TransferMode.Pollination,Array.Empty<string>())));
        var development = new DevelopmentRules(defs);
        Assert.True(development.Register(new("Pack.Plant",2,4,2,4,new[] { "Color" },
            Array.Empty<string>(),Array.Empty<string>())));
        var kernel = new GeneticKernelAdapter(defs,"Pack.Plant",new Random(1));
        var parent = new ReproductionParent("plant-1",kernel.CreateInitial());
        var pipeline = new ReproductionPipeline(defs,rules,development,new GametePermissions(),_ => kernel,new Random(2));
        Assert.Equal(ReproductionStatus.TransferRequired,pipeline.Execute("Pack.Self",parent,parent).Status);
        // 布尔确认不能绕过真实花粉传递。
        Assert.Equal(ReproductionStatus.TransferRequired,pipeline.Execute("Pack.Self",parent,parent,true).Status);
        var pollination = new PollinationService(defs,rules,development,new GametePermissions(),_ => kernel,new Random(2));
        Assert.Equal(PollinationStatus.Transferred,pollination.Transfer("self-pollen","Pack.Self",parent,
            new[]{new PollenCandidate(parent,1)},10,20).Status);
        var result = pollination.Fertilize("self-pollen",parent,11);
        Assert.Equal(ReproductionStatus.Formed,result.Status);
        Assert.True(result.Assessment!.Viable);
        Assert.Equal(2,result.Offspring!.Material.Ploidy);
        Assert.Equal("Pack.Self",result.Offspring.Annotations.Origin!.OperationId);
        Assert.Single(result.Offspring.Annotations.Modifications);
        Assert.Equal(ReproductionStatus.Rejected,pollination.Fertilize("self-pollen",parent,12).Status);
    }
}
