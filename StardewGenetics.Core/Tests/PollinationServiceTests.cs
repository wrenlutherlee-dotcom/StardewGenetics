using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class PollinationServiceTests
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
        var k=new ContractGeneticKernel(defs,new ChromosomeSegregation(defs),
            new SegregationOptions(SegregationMode.SingleGamete),new Random(1));
        var recipient=new ReproductionParent("recipient",new InitialMaterialFactory(defs).Create("Pack.Plant"));
        var donor=new ReproductionParent("donor",new InitialMaterialFactory(defs).Create("Pack.Plant"));
        var service=new PollinationService(defs,rules,development,new GametePermissions(),_=>k,new Random(2));
        var transfer=service.Transfer("p1","Pack.Cross",recipient,new[]{new PollenCandidate(donor,1)},10,20);
        Assert.Equal(PollinationStatus.Transferred,transfer.Status);
        Assert.Empty(service.FindPending("recipient",9));
        Assert.Empty(service.FindPending("donor",10));
        Assert.Empty(service.FindPending("recipient",20));
        Assert.Empty(service.FindPending("",10));
        Assert.Empty(service.FindPending("recipient",-1));
        var pending=Assert.Single(service.FindPending("recipient",10));
        Assert.Equal("p1",pending.Id);
        Assert.NotSame(transfer.Transfer!.Pollen,pending.Pollen);
        Assert.Equal("p1",Assert.Single(service.FindPending("recipient",19)).Id);
        var result=service.Fertilize("p1",recipient,11);
        Assert.Empty(service.FindPending("recipient",11));
        Assert.Equal(ReproductionStatus.Formed,result.Status);
        Assert.Equal(transfer.Transfer!.Pollen.Material.Genes["Color"][0],result.Offspring!.Material.Genes["Color"][1]);
        Assert.Equal(ReproductionStatus.Rejected,service.Fertilize("p1",recipient,12).Status);
    }
    [Fact]
    public void ExpirationIsTargetedAndCannotConsumeValidPollen()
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
        var k=new ContractGeneticKernel(defs,new ChromosomeSegregation(defs),
            new SegregationOptions(SegregationMode.SingleGamete),new Random(1));
        var recipient=new ReproductionParent("recipient",new InitialMaterialFactory(defs).Create("Pack.Plant"));
        var donor=new ReproductionParent("donor",new InitialMaterialFactory(defs).Create("Pack.Plant"));
        var service=new PollinationService(defs,rules,development,new GametePermissions(),_=>k,new Random(2));
        var transfer=service.Transfer("p1","Pack.Cross",recipient,new[]{new PollenCandidate(donor,1)},10,20);
        Assert.Equal(PollinationStatus.Transferred,transfer.Status);
        Assert.Equal(PollinationStatus.Transferred,service.Transfer("p2","Pack.Cross",recipient,
            new[]{new PollenCandidate(donor,1)},10,30).Status);
        Assert.False(service.TryExpire("p1","recipient",19));
        Assert.False(service.TryExpire("p1","donor",20));
        Assert.True(service.TryExpire("p1","recipient",20));
        Assert.False(service.TryExpire("p1","recipient",21));
        Assert.Equal("p2",Assert.Single(service.FindPending("recipient",20)).Id);
        Assert.Equal(ReproductionStatus.Rejected,service.Fertilize("p1",recipient,20).Status);
        Assert.Equal(ReproductionStatus.Formed,service.Fertilize("p2",recipient,20).Status);
    }
}
