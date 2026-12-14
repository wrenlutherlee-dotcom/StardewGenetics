using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class OffspringDevelopmentTests
{
    [Fact]
    public void ConfiguredBirthMutationIsNotRepeated()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"a","a"}};
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,genes)));
        var child=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Individual,2,new Dictionary<int,int>{[1]=2},genes));
        var development=new DevelopmentRules(defs);
        Assert.True(development.Register(new("Pack.Plant",2,4,2,4,new[]{"L"},Array.Empty<string>(),Array.Empty<string>())));
        var mutations=new MutationService(defs);
        Assert.True(mutations.Register(new("Pack.Forward",id,"birth","L","a","A",1,Array.Empty<AlleleCondition>())));
        Assert.True(mutations.Register(new("Pack.Reverse",id,"birth","L","A","a",1,Array.Empty<AlleleCondition>())));
        var service=new OffspringDevelopment(development,mutations,_=>"birth");
        var result=service.Complete(child,"Pack.Clone",new[]{"parent"},new Random(1));
        Assert.Equal(ReproductionStatus.Formed,result.Status);
        Assert.Equal(new[]{"A","A"},result.Offspring!.Material.Genes["L"].ToArray());
        var again=service.Complete(result.Offspring,"Pack.Clone",new[]{"parent"},new Random(2));
        Assert.Equal(new[]{"A","A"},again.Offspring!.Material.Genes["L"].ToArray());
        Assert.Equal("parent",Assert.Single(again.Offspring.Annotations.Origin!.ParentRecordIds));
    }
}
