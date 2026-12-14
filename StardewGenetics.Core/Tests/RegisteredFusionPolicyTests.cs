using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class RegisteredFusionPolicyTests
{
    [Fact]
    public void DirectAndPollinationUseRegisteredFusionLimit()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var rules=new ReproductionRegistry(defs);
        var policy=new FusionPolicy(MaxOffspringPloidy:1);
        Assert.Empty(rules.Register(new("direct","Pack.Plant",ReproductionMode.SelfFertilization,TransferMode.Direct,Array.Empty<string>(),policy)));
        Assert.Empty(rules.Register(new("pollen","Pack.Plant",ReproductionMode.SelfFertilization,TransferMode.Pollination,Array.Empty<string>(),policy)));
        Assert.NotEmpty(rules.Register(new("invalid","Pack.Plant",ReproductionMode.Clonal,TransferMode.Direct,Array.Empty<string>(),policy)));
        var development=new DevelopmentRules(defs);
        Assert.True(development.Register(new("Pack.Plant",1,4,1,4,new[]{"L"},Array.Empty<string>(),Array.Empty<string>())));
        var random=new Random(1);
        var kernel=new ContractGeneticKernel(defs,new ChromosomeSegregation(defs),new(SegregationMode.SingleGamete),random);
        var permissions=new GametePermissions();
        var parent=new ReproductionParent("plant",new InitialMaterialFactory(defs).Create("Pack.Plant"));
        var direct=new ReproductionPipeline(defs,rules,development,permissions,_=>kernel,random);
        Assert.Equal(FusionStatus.PolicyRejected,direct.Execute("direct",parent,parent).Fusion);
        var pollination=new PollinationService(defs,rules,development,permissions,_=>kernel,random);
        Assert.Equal(PollinationStatus.Transferred,pollination.Transfer("transfer","pollen",parent,new[]{new PollenCandidate(parent,1)},0,10).Status);
        Assert.Equal(FusionStatus.PolicyRejected,pollination.Fertilize("transfer",parent,1).Fusion);
    }
}
