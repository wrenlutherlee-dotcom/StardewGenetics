using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class FlowerFounderSelectionTests
{
    private sealed class Handler:ITraitEffectHandler
    {
        public string EffectId=>"pack.color";
        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context)=>
            new[]{new TraitEffectIntent(EffectId,FlowerColorSelection.Action,context.SubjectId,
                System.Text.Json.JsonSerializer.Serialize(context.Effect.DiscreteValues.Single()))};
    }
    [Fact]
    public void MatchesAllDeclaredCandidatesWithExactExpressedColor()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.flower",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}}) {
            InitialPopulation=new[]{
                new InitialPopulationEntry(1,new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"A","A"}}),
                new InitialPopulationEntry(3,new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"A","a"}}),
                new InitialPopulationEntry(6,new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})
            }
        }));
        Assert.True(core.Phenotypes.Register(new("pack.color",EffectAggregation.DiscreteSet)));
        Assert.True(core.Traits.Register(new TraitRule("pack.red",schema,"pack.color",
            new[]{new AlleleCondition("A","A",1)},0,DiscreteValue:"#FF0000")));
        Assert.True(core.Traits.Register(new TraitRule("pack.blue",schema,"pack.color",
            new[]{new AlleleCondition("A","A",0,0)},0,DiscreteValue:"#0000FF")));
        Assert.True(core.Effects.Register(new("pack.color",EffectValueKind.Discrete,new[]{FlowerColorSelection.Trigger})));
        Assert.True(core.EffectHandlers.Register(new Handler()));
        var initial=core.InitialMaterials.Create("pack.flower");
        GeneticRecord Candidate(params string[] alleles)=>initial with {Material=initial.Material with {
            Genes=new Dictionary<string,IReadOnlyList<string>>{["A"]=alleles}}};
        var selection=new FlowerFounderSelection(core.Validation,core.Phenotypes,core.Effects);
        var candidates=new[]{initial,Candidate("A","a"),Candidate("A","A")};
        Assert.Equal(2,selection.Match("pack.flower",new FlowerColor(255,0,0),candidates).Count);
        Assert.Single(selection.Match("pack.flower",new FlowerColor(0,0,255),candidates));
        Assert.Empty(selection.Match("pack.flower",new FlowerColor(0,255,0),candidates));
        Assert.Null(selection.Select(core.InitialMaterials,"pack.flower",new FlowerColor(0,255,0),new Random(1)));
        Assert.Equal(new[]{"a","a"},selection.Select(core.InitialMaterials,"pack.flower",new FlowerColor(0,0,255),new Random(1))!.Material.Genes["A"].ToArray());
        var random=new Random(42);
        for(int i=0;i<100;i++)
            Assert.Contains("A",selection.Select(core.InitialMaterials,"pack.flower",new FlowerColor(255,0,0),random)!.Material.Genes["A"]);
        Assert.Empty(selection.Match("pack.flower",new FlowerColor(0,0,255),new[]{initial with {MaterialId="existing"}}));
    }
}
