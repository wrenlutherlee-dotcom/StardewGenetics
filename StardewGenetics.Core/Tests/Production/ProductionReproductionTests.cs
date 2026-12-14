using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class ProductionPollinationServiceTests
{
    [Fact]
    public void TransferredPollenIsUsedOnceWithoutDonorLookup()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})));
        var rules=new ReproductionRegistry(defs);
        Assert.Empty(rules.Register(new("Pack.Cross","Pack.Plant",ReproductionMode.CrossFertilization,
            TransferMode.Pollination,Array.Empty<string>())));
        var development=new DevelopmentRules(defs);
        Assert.True(development.Register(new("Pack.Plant",2,4,2,4,new[]{"Color"},Array.Empty<string>(),Array.Empty<string>())));
        var k=new ContractGeneticKernel(defs,new ChromosomeSegregation(defs),new SegregationOptions(SegregationMode.SingleGamete),new Random(1));
        var recipient=new ReproductionParent("recipient",new InitialMaterialFactory(defs).Create("Pack.Plant"));
        var donor=new ReproductionParent("donor",new InitialMaterialFactory(defs).Create("Pack.Plant"));
        var service=new PollinationService(defs,rules,development,new GametePermissions(),_=>k,new Random(2));
        var transfer=service.Transfer("p1","Pack.Cross",recipient,new[]{new PollenCandidate(donor,1)},10,20);
        Assert.Equal(PollinationStatus.Transferred,transfer.Status);
        var result=service.Fertilize("p1",recipient,11);
        Assert.Equal(ReproductionStatus.Formed,result.Status);
        Assert.Equal(transfer.Transfer!.Pollen.Material.Genes["Color"][0],result.Offspring!.Material.Genes["Color"][1]);
        Assert.Equal(ReproductionStatus.Rejected,service.Fertilize("p1",recipient,12).Status);
    }
}

public sealed class ProductionReproductionPipelineTests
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
        var kernel = new ContractGeneticKernel(defs,new ChromosomeSegregation(defs),new SegregationOptions(SegregationMode.SingleGamete),new Random(1));
        var parent = new ReproductionParent("plant-1",new InitialMaterialFactory(defs).Create("Pack.Plant"));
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

public sealed class ProductionKernelIndependenceTests
{
    [Fact]
    public void RegisteredDiploidProducesGameteAndIndependentClone()
    {
        var registry = new DefinitionRegistry();
        var id = new SchemaReference("Pack.Schema", 1);
        Assert.Empty(registry.RegisterSchema(new GenomeSchema(id, new[] { new ChromosomeSpec(1, 100) },
            new[] { new LocusSpec("Color", 1, 10, new[] { new AlleleSpec("A", 1), new AlleleSpec("a", 0) }) })));
        Assert.Empty(registry.RegisterSpecies(new SpeciesDefinition("Pack.Plant", id, 2,
            new Dictionary<string,IReadOnlyList<string>> { ["Color"] = new[] { "A", "a" } })));
        var kernel = new ContractGeneticKernel(registry,new ChromosomeSegregation(registry),new SegregationOptions(SegregationMode.SingleGamete),new Random(42));
        var parent = new InitialMaterialFactory(registry).Create("Pack.Plant");
        var gamete = kernel.Extract(parent);
        Assert.Equal(GeneticMaterialKind.Gamete, gamete.Material.Kind);
        Assert.Equal(1, gamete.Material.Ploidy);
        Assert.Contains(Assert.Single(gamete.Material.Genes["Color"]), new[] { "A", "a" });
        Assert.Empty(new MaterialValidation(registry).Validate(gamete));
        var clone = kernel.CloneGeneticContent(parent);
        Assert.Equal(parent.Material.Genes["Color"].ToArray(), clone.Material.Genes["Color"].ToArray());
        Assert.NotSame(parent.Material.Genes, clone.Material.Genes);
    }
}
