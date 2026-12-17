using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class A6QueryContractsTests
{
    private static readonly SchemaReference SchemaId=new("A6.Schema",1);
    private const string SpeciesId="A6.Plant";

    private sealed class CountingRandom:Random
    {
        public int Draws {get;private set;}
        public void Reset()=>Draws=0;
        public override int Next()=>++Draws;
        public override int Next(int maxValue){Draws++;return 0;}
        public override int Next(int minValue,int maxValue){Draws++;return minValue;}
        public override long NextInt64(){Draws++;return 0;}
        public override long NextInt64(long maxValue){Draws++;return 0;}
        public override long NextInt64(long minValue,long maxValue){Draws++;return minValue;}
        public override double NextDouble(){Draws++;return 0;}
        public override void NextBytes(byte[] buffer)=>Draws++;
        public override void NextBytes(Span<byte> buffer)=>Draws++;
    }

    private static GenomeSchema Schema()=>new(SchemaId,
        new[]{new ChromosomeSpec(1,100)},
        new[]{
            new LocusSpec("Color",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
            new LocusSpec("Stability",1,20,new[]{new AlleleSpec("S",1),new AlleleSpec("s",0)})
        });

    private static SpeciesDefinition Species()=>new(SpeciesId,SchemaId,2,
        new Dictionary<string,IReadOnlyList<string>>{
            ["Color"]=new[]{"A","a"},["Stability"]=new[]{"S","s"}
        });

    private static GeneticRecord Individual(string[] color,string[] stability,int ploidy=2)=>
        new(1,new GeneticMaterial(new GeneticIdentity(SpeciesId,SchemaId),GeneticMaterialKind.Individual,
            ploidy,new Dictionary<int,int>{[1]=ploidy},
            new Dictionary<string,IReadOnlyList<string>>{
                ["Color"]=color,["Stability"]=stability
            }));

    private static GeneticRecord IndividualWithoutStability()=>
        new(1,new GeneticMaterial(new GeneticIdentity(SpeciesId,SchemaId),GeneticMaterialKind.Individual,
            2,new Dictionary<int,int>{[1]=2},
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}}));

    private static GeneticRecord EmptyIndividual()=>
        new(1,new GeneticMaterial(new GeneticIdentity(SpeciesId,SchemaId),GeneticMaterialKind.Individual,
            2,new Dictionary<int,int>{[1]=2},
            new Dictionary<string,IReadOnlyList<string>>()));

    private static (GeneticsCore Core,CountingRandom ProductionRandom) Setup(bool withMutationGate=false,
        bool withBirthMutation=false,bool withRandomFailure=false,SegregationOptions? options=null)
    {
        var productionRandom=new CountingRandom();
        var core=new GeneticsCore(()=>productionRandom,
            segregationOptions:options==null?null:_=>options);
        Assert.Empty(core.Definitions.RegisterSchema(Schema()));
        Assert.Empty(core.Definitions.RegisterSpecies(Species()));
        Assert.True(core.Phenotypes.Register(new EffectDefinition("A6.Effect",EffectAggregation.Sum,0,100)));
        Assert.True(core.Traits.Register(new TraitRule("A6.Trait",SchemaId,"A6.Effect",
            new[]{new AlleleCondition("Color","A",1)},0,NumericValue:1)));
        Assert.Empty(core.ReproductionRules.Register(new("A6.Self",SpeciesId,
            ReproductionMode.SelfFertilization,TransferMode.Direct,Array.Empty<string>())));
        Assert.Empty(core.ReproductionRules.Register(new("A6.Cross",SpeciesId,
            ReproductionMode.CrossFertilization,TransferMode.Direct,Array.Empty<string>())));
        Assert.Empty(core.ReproductionRules.Register(new("A6.CrossPollinate",SpeciesId,
            ReproductionMode.CrossFertilization,TransferMode.Pollination,Array.Empty<string>())));
        Assert.Empty(core.ReproductionRules.Register(new("A6.Clone",SpeciesId,
            ReproductionMode.Clonal,TransferMode.Direct,Array.Empty<string>())));
        Assert.True(core.Development.Register(new(SpeciesId,1,4,1,4,
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>(),
            RandomDevelopmentFailureChance:withRandomFailure?0.25:0)));
        Assert.True(core.Bindings.Register(new("stardew","A6Seed","seed",SpeciesId)));
        if(withMutationGate)
            Assert.True(core.Mutations.RegisterStability(new("A6.Gate",SchemaId,"mature","Stability","S","s",0.5,0.75)));
        if(withBirthMutation)
            Assert.True(core.Mutations.Register(new("A6.Birth",SchemaId,"birth","Color","a","A",1,
                Array.Empty<AlleleCondition>())));
        core.FreezeRules();
        productionRandom.Reset();
        return(core,productionRandom);
    }

    [Fact]
    public void CatalogCapabilitiesAndReadOnlyQueriesExposeFormalContracts()
    {
        var (core,_)=Setup(withMutationGate:true);
        var query=core.Query;
        Assert.Equal(GeneticsApiVersion.Current,query.Capabilities.ApiVersion);
        Assert.True(query.Capabilities.RulesFrozen);
        Assert.StartsWith("sg-effective-v2:",query.Capabilities.EffectiveRuleFingerprint);
        Assert.True(query.Capabilities.Features.HasFlag(GeneticsCapability.ReproductionPrediction));
        Assert.True(query.Capabilities.Features.HasFlag(GeneticsCapability.StabilityEvaluation));

        var catalog=query.GetCatalog();
        Assert.True(catalog.RulesFrozen);
        Assert.Equal(SchemaId,Assert.Single(catalog.Schemas).Identity);
        Assert.Equal(SpeciesId,Assert.Single(catalog.Species).Id);
        Assert.Single(catalog.Bindings);
        Assert.Equal(4,catalog.ReproductionRules.Count);
        Assert.Equal("A6.Gate",Assert.Single(catalog.MutationStabilityRules).Id);
        Assert.Contains("seed",catalog.MaterialRoles);
        Assert.Contains("core.ignore_species_restriction",catalog.Permissions);
        Assert.Contains(LifecycleService.CoreStates,state=>state.Id=="core.active");
        Assert.Throws<NotSupportedException>(()=>((IList<GenomeSchema>)catalog.Schemas).Clear());
        Assert.Throws<NotSupportedException>(()=>((IList<string>)catalog.MaterialRoles).Add("x"));

        var parent=Individual(new[]{"A","a"},new[]{"S","S"});
        Assert.Empty(query.Validate(parent));
        var structure=query.AssessStructure(parent);
        Assert.True(structure.Valid);
        Assert.True(structure.Complete);
        Assert.True(structure.PhaseKnown);
        Assert.Empty(structure.Issues);
        Assert.True(query.AssessDevelopment(parent).Viable);
        Assert.True(query.AssessDevelopment(parent).Fertile);
        var expression=query.EvaluateExpression(parent,"Color",AlleleExpressionMode.Codominance);
        Assert.Equal(2,expression.Alleles.Count);
        Assert.All(expression.Alleles,a=>Assert.True(a.Expressed));
        Assert.Throws<NotSupportedException>(()=>((IList<AlleleDose>)expression.Alleles).Clear());
        var phenotype=Assert.Single(query.EvaluatePhenotype(parent));
        Assert.Equal(1, phenotype.NumericValue);
        Assert.Throws<NotSupportedException>(()=>((IList<string>)phenotype.Contributors).Clear());
    }

    [Fact]
    public void ExactPredictionCoversSelfCrossPloidyAndEmptyGameteSemantics()
    {
        var (core,productionRandom)=Setup();
        var query=core.Query;
        var parent=Individual(new[]{"A","a"},new[]{"S","s"});
        var selfParent=new ReproductionParent("self",parent);
        var self=query.PredictReproduction("A6.Self",selfParent,selfParent);
        Assert.Equal(ReproductionPredictionCapability.Exact,self.Capability);
        Assert.Equal(4,self.TotalCombinations);
        Assert.Equal(3,self.Outcomes.Count);
        Assert.Equal(1,self.Outcomes.Sum(o=>o.Probability),6);
        var colorProbabilities=self.Outcomes.ToDictionary(
            o=>GenotypeKey(o.Offspring!),o=>o.Probability);
        Assert.Equal(0.25,colorProbabilities["AA"],6);
        Assert.Equal(0.5,colorProbabilities["Aa"],6);
        Assert.Equal(0.25,colorProbabilities["aa"],6);

        var second=Individual(new[]{"A","A"},new[]{"S","S"});
        var cross=query.PredictReproduction("A6.Cross",
            new ReproductionParent("first",parent),new ReproductionParent("second",second));
        Assert.Equal(ReproductionPredictionCapability.Exact,cross.Capability);
        Assert.Equal(2,cross.Outcomes.Count);
        Assert.Equal(0.5,cross.Outcomes.Single(o=>GenotypeKey(o.Offspring!)=="AA").Probability,6);
        Assert.Equal(0.5,cross.Outcomes.Single(o=>GenotypeKey(o.Offspring!)=="Aa").Probability,6);

        var tetraploid=Individual(new[]{"A","A","a","a"},new[]{"S","S","S","S"},4);
        var ploidy=query.PredictReproduction("A6.Cross",
            new ReproductionParent("first",parent),new ReproductionParent("tetra",tetraploid));
        Assert.Equal(ReproductionPredictionCapability.Exact,ploidy.Capability);
        Assert.All(ploidy.Outcomes,o=>{
            Assert.Equal(ReproductionStatus.Formed,o.Status);
            Assert.Equal(3,o.Offspring!.Material.Ploidy);
        });

        var empty=EmptyIndividual();
        var emptyPrediction=query.PredictReproduction("A6.Self",
            new ReproductionParent("empty",empty),new ReproductionParent("empty",empty));
        Assert.Equal(ReproductionPredictionCapability.Exact,emptyPrediction.Capability);
        var noGamete=Assert.Single(emptyPrediction.Outcomes);
        Assert.Equal(ReproductionStatus.NoGamete,noGamete.Status);
        Assert.Null(noGamete.Offspring);
        Assert.Equal(1,noGamete.Probability,6);

        var clone=query.PredictReproduction("A6.Clone",new ReproductionParent("clone-parent",parent));
        Assert.Equal(ReproductionPredictionCapability.Exact,clone.Capability);
        var cloned=Assert.Single(clone.Outcomes);
        Assert.Equal(1,cloned.Probability,6);
        Assert.Equal(ReproductionStatus.Formed,cloned.Status);
        Assert.Equal(new[]{"A","a"},cloned.Offspring!.Material.Genes["Color"].ToArray());
        Assert.Equal(new[]{"S","s"},cloned.Offspring.Material.Genes["Stability"].ToArray());

        Assert.Equal(0,productionRandom.Draws);
        Assert.Empty(core.CreateSave("query-save").Operations!.Export());
    }

    [Fact]
    public void PredictionReportsUnsupportedRulesAndCombinationLimits()
    {
        var (core,_)=Setup();
        var parent=Individual(new[]{"A","a"},new[]{"S","s"});
        var first=new ReproductionParent("first",parent);
        var second=new ReproductionParent("second",parent);
        var limited=core.Query.PredictReproduction("A6.Cross",first,second,maxCombinations:2);
        Assert.Equal(ReproductionPredictionCapability.LimitExceeded,limited.Capability);
        Assert.Equal("core.prediction.combination_limit",limited.Limitation);
        Assert.Equal(4,limited.TotalCombinations);
        Assert.Empty(limited.Outcomes);

        var (recombCore,_)=Setup(options:new SegregationOptions(SegregationMode.SingleGamete,RecombinationPer100:1));
        var unsupported=recombCore.Query.PredictReproduction("A6.Cross",
            new ReproductionParent("first",parent),new ReproductionParent("second",parent));
        Assert.Equal(ReproductionPredictionCapability.Unsupported,unsupported.Capability);
        Assert.Equal("core.prediction.segregation_rule",unsupported.Limitation);
        Assert.Empty(unsupported.Outcomes);

        var (birthCore,_)=Setup(withBirthMutation:true);
        // 无触发配置时突变不参与；配置 birth 触发器后返回明确限制。
        Assert.Equal(ReproductionPredictionCapability.Exact,
            birthCore.Query.PredictReproduction("A6.Cross",
                new ReproductionParent("first",parent),new ReproductionParent("second",parent)).Capability);

        var (randomCore,_)=Setup(withRandomFailure:true);
        var randomFailure=randomCore.Query.PredictReproduction("A6.Cross",
            new ReproductionParent("first",parent),new ReproductionParent("second",parent));
        Assert.Equal(ReproductionPredictionCapability.Unsupported,randomFailure.Capability);
        Assert.Equal("core.prediction.random_development",randomFailure.Limitation);

        var custom=new GeneticsCore(randomFactory:()=>new Random(1),birthMutationTrigger:_=>"birth");
        Assert.Empty(custom.Definitions.RegisterSchema(Schema()));
        Assert.Empty(custom.Definitions.RegisterSpecies(Species()));
        Assert.Empty(custom.ReproductionRules.Register(new("A6.Cross",SpeciesId,
            ReproductionMode.CrossFertilization,TransferMode.Direct,Array.Empty<string>())));
        Assert.True(custom.Development.Register(new(SpeciesId,1,4,1,4,
            Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
        Assert.True(custom.Mutations.Register(new("A6.Birth",SchemaId,"birth","Color","a","A",1,
            Array.Empty<AlleleCondition>())));
        custom.FreezeRules();
        var mutationLimited=custom.Query.PredictReproduction("A6.Cross",
            new ReproductionParent("first",parent),new ReproductionParent("second",parent));
        Assert.Equal(ReproductionPredictionCapability.Unsupported,mutationLimited.Capability);
        Assert.Equal("core.prediction.mutation_rules",mutationLimited.Limitation);
    }

    [Fact]
    public void SimulationCompatibilityAndStabilityUseExplicitRandomWithoutProductionState()
    {
        var (core,productionRandom)=Setup(withMutationGate:true);
        var parent=Individual(new[]{"A","a"},new[]{"S","s"});
        var stable=Individual(new[]{"A","a"},new[]{"S","S"});
        var missing=IndividualWithoutStability();
        var first=new ReproductionParent("first",parent);
        var second=new ReproductionParent("second",stable);
        var query=core.Query;

        var compatibility=query.CheckReproduction("A6.Cross",first,second);
        Assert.True(compatibility.Compatible);
        Assert.Equal(ReproductionMode.CrossFertilization,compatibility.Mode);
        Assert.False(compatibility.TransferRequired);
        Assert.Empty(compatibility.Errors);
        var pollinate=query.CheckReproduction("A6.CrossPollinate",first,second);
        Assert.True(pollinate.Compatible);
        Assert.True(pollinate.TransferRequired);
        Assert.Null(pollinate.BlockingStatus);
        var unknown=query.CheckReproduction("missing",first,second);
        Assert.False(unknown.Compatible);
        Assert.Equal(ReproductionError.UnknownRule,Assert.Single(unknown.Errors));
        Assert.Equal(ReproductionStatus.Rejected,unknown.BlockingStatus);

        var simulateRandom=new Random(17);
        var firstOutcome=query.SimulateReproduction("A6.Cross",first,second,simulateRandom);
        var secondOutcome=query.SimulateReproduction("A6.Cross",first,second,new Random(17));
        Assert.Equal(ReproductionStatus.Formed,firstOutcome.Status);
        Assert.Equal(firstOutcome.Offspring!.Material.Genes["Color"].ToArray(),
            secondOutcome.Offspring!.Material.Genes["Color"].ToArray());
        Assert.Equal(firstOutcome.Offspring.Material.Ploidy,secondOutcome.Offspring.Material.Ploidy);
        var pollination=query.SimulateReproduction("A6.CrossPollinate",first,second,new Random(3));
        Assert.Equal(ReproductionStatus.Formed,pollination.Status);

        var stableGate=query.EvaluateStability(stable,"mature");
        Assert.True(stableGate.RuleConfigured);
        Assert.Equal(0,stableGate.StabilityGateChance);
        Assert.Equal(0.25,query.EvaluateStability(parent,"mature").StabilityGateChance);
        Assert.Equal(0.75,query.EvaluateStability(missing,"mature").StabilityGateChance);
        var otherTrigger=query.EvaluateStability(parent,"other");
        Assert.False(otherTrigger.RuleConfigured);
        Assert.Equal(0,otherTrigger.StabilityGateChance);

        var save=core.CreateSave("save");
        save.Lifecycle.Track(parent,"material",3,new GeneticTime("game",1),"created");
        var snapshotBefore=CoreSaveCodec.Encode(save.Export(0));
        _=query.GetCatalog();
        _=query.AssessStructure(parent);
        _=query.AssessDevelopment(parent);
        _=query.EvaluatePhenotype(parent);
        _=query.PredictReproduction("A6.Self",first,first);
        _=query.SimulateReproduction("A6.Cross",first,second,new Random(5));
        _=query.EvaluateStability(parent,"mature");
        Assert.Equal(0,productionRandom.Draws);
        Assert.Equal(snapshotBefore,CoreSaveCodec.Encode(save.Export(0)));
        Assert.Empty(save.Operations!.Export());
        Assert.Empty(save.Reproduction!.Export());
    }

    private static string GenotypeKey(GeneticRecord record)
    {
        var copies=record.Material.Genes["Color"].OrderBy(a=>a,StringComparer.Ordinal).ToArray();
        return string.Concat(copies);
    }
}
