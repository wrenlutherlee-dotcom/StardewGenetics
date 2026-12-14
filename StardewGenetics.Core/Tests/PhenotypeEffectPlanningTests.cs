using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class PhenotypeEffectPlanningTests
{
    private sealed class Handler:ITraitEffectHandler
    {
        public string EffectId=>"pack.yield";
        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context)=>
            new[]{new TraitEffectIntent(EffectId,"pack.add",context.SubjectId,"2")};
    }
    [Fact]
    public void PlansOnlyAuthoritativeActiveIndividualsAndFailsClosed()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Phenotypes.Register(new("pack.yield",EffectAggregation.Sum)));
        Assert.True(core.Traits.Register(new TraitRule("pack.trait",schema,"pack.yield",Array.Empty<AlleleCondition>(),0,2)));
        Assert.True(core.Effects.Register(new("pack.yield",EffectValueKind.Numeric,new[]{"harvest"},0,10)));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"plant",1,new GeneticTime("game",1),"created");
        var service=new PhenotypeEffectPlanning(core.Phenotypes,core.Effects);
        Assert.Null(service.Plan("missing","harvest",save.Lifecycle.Find));
        var missing=service.Plan("plant","harvest",save.Lifecycle.Find)!;
        Assert.False(missing.CanApply);
        Assert.Empty(missing.Intents);
        Assert.True(core.EffectHandlers.Register(new Handler()));
        var planned=service.Plan("plant","harvest",save.Lifecycle.Find)!;
        Assert.True(planned.CanApply);
        Assert.Single(planned.Intents);
        Assert.Empty(service.Plan("plant","day",save.Lifecycle.Find)!.Intents);
    }
}
