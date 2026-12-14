using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class FusionPolicyTests
{
    [Fact]
    public void UnequalPloidyCanBeAllowedOrRejectedIndependentlyOfDevelopment()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        GeneticRecord Gamete(int n)=>new(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Gamete,n,new Dictionary<int,int>{[1]=n},
            new Dictionary<string,IReadOnlyList<string>>{["L"]=Enumerable.Repeat("A",n).ToArray()}));
        var fusion=new GameteFusion(defs,new GametePermissions());
        var formed=fusion.Combine(Gamete(1),Gamete(2));
        Assert.Equal(FusionStatus.Formed,formed.Status);
        Assert.Equal(3,formed.Offspring!.Material.Ploidy);
        Assert.Empty(new MaterialValidation(defs).Validate(formed.Offspring,StardewGenetics.Core.RuleCompatibility.Strict));
        Assert.Equal(FusionStatus.PolicyRejected,fusion.Combine(Gamete(1),Gamete(2),policy:new(RequireEqualPloidy:true)).Status);
        Assert.Equal(FusionStatus.PolicyRejected,fusion.Combine(Gamete(1),Gamete(2),policy:new(MaxOffspringPloidy:2)).Status);
    }
}
