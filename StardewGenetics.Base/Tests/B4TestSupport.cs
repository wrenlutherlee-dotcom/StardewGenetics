using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

internal sealed class B4PredictionEnv
{
    internal const string Owner="Demo.B4";
    internal const string SchemaId=Owner+".schema";
    internal const string SpeciesId=Owner+".species";
    internal const string SelfRule=Owner+".reproduction.self";
    internal const string CrossRule=Owner+".reproduction.cross";
    internal const string EffectA=Owner+".effect.a";
    internal const string EffectB=Owner+".effect.b";
    internal const string TraitA=Owner+".trait.a";
    internal const string TraitB=Owner+".trait.b";
    private static readonly JsonSerializerOptions JsonOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    internal GeneticsCore Core {get;}
    internal StardewGenetics.Core.Api.GeneticsCatalog Catalog {get;}
    internal BreedingContentPack Config {get;}
    internal GeneticsBrowserText Text {get;}=B2TestSupport.EnglishText();
    internal int Ploidy {get;}

    internal B4PredictionEnv(int ploidy=2,bool randomFailure=false,double recombination=0,
        bool sexualOnlyRules=true,int maxCombinations=4096,int defaultSamples=2048,int highSamples=8192)
    {
        Ploidy=ploidy;
        string[] alleles(string value)=>Enumerable.Repeat(value,ploidy).ToArray();
        var schema=new SchemaReference(SchemaId,1);
        var pack=new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId=Owner,
            Version="1.0.0",
            Schemas=new[]
            {
                new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
                    new[]{
                        new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                        new LocusSpec("B",1,40,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})
                    })
            },
            Species=new[]
            {
                new SpeciesDefinition(SpeciesId,schema,ploidy,new Dictionary<string,IReadOnlyList<string>>{
                    ["A"]=alleles("A"),["B"]=alleles("B")})
            },
            Bindings=new[]
            {
                new SpeciesBinding("stardew","(O)100",MaterialRoles.Seed,SpeciesId),
                new SpeciesBinding("stardew","(O)100",MaterialRoles.Item,SpeciesId),
                new SpeciesBinding("stardew","100",MaterialRoles.Plant,SpeciesId),
                new SpeciesBinding("stardew","(O)101",MaterialRoles.Harvest,SpeciesId),
                new SpeciesBinding("stardew","(O)101",MaterialRoles.Item,SpeciesId),
                new SpeciesBinding("stardew","(O)DemoB4Seedling",MaterialRoles.Seed,SpeciesId),
                new SpeciesBinding("stardew","DemoB4Seedling",MaterialRoles.Plant,SpeciesId),
                new SpeciesBinding("stardew","(O)DemoB4Seedling","seedling",SpeciesId)
            },
            Effects=new[]
            {
                new EffectDefinition(EffectA,EffectAggregation.Priority,0,1),
                new EffectDefinition(EffectB,EffectAggregation.Priority,0,1)
            },
            Traits=new[]
            {
                new TraitRule(TraitA,schema,EffectA,new[]{new AlleleCondition("A","A",1)},0,NumericValue:1),
                new TraitRule(TraitB,schema,EffectB,new[]{new AlleleCondition("B","B",1)},0,NumericValue:1)
            },
            Interactions=recombination>0
                ?new[]
                {
                    new GeneInteractionRule(Owner+".interaction.recombination",schema,"segregation",
                        "recombination_rate",Array.Empty<AlleleCondition>(),Array.Empty<PhaseCondition>(),
                        InteractionAction.Add,recombination,0)
                }
                :Array.Empty<GeneInteractionRule>(),
            Reproduction=sexualOnlyRules
                ?new[]
                {
                    new ReproductionDefinition(SelfRule,SpeciesId,ReproductionMode.SelfFertilization,
                        TransferMode.Pollination,Array.Empty<string>()),
                    new ReproductionDefinition(CrossRule,SpeciesId,ReproductionMode.CrossFertilization,
                        TransferMode.Pollination,Array.Empty<string>())
                }
                :new[]
                {
                    new ReproductionDefinition(Owner+".reproduction.clone",SpeciesId,ReproductionMode.Clonal,
                        TransferMode.Direct,Array.Empty<string>())
                },
            Development=new[]
            {
                new DevelopmentRule(SpeciesId,1,8,1,8,Array.Empty<string>(),randomFailure?new[]{"development_failure"}:Array.Empty<string>(),
                    Array.Empty<string>(),0,0,randomFailure?0.25:0)
            }
        };
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(Owner,JsonSerializer.Serialize(pack,JsonOptions))});
        Assert.Empty(loaded.Errors);
        Core=Assert.IsType<GeneticsCore>(loaded.Core);
        Core.FreezeRules();
        Catalog=Core.Query.GetCatalog();
        Config=new BreedingContentPack
        {
            PredictionMaxCombinations=maxCombinations,
            PredictionDefaultSamples=defaultSamples,
            PredictionHighPrecisionSamples=highSamples
        };
    }

    internal BreedingPredictionEngine Engine()=>new(Core.Query,Catalog,Config,Text);

    internal GeneticRecord Record(params (string Locus,string[] Alleles)[] genes)
    {
        var source=Core.InitialMaterials.Create(SpeciesId);
        var map=source.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        foreach(var pair in genes)map[pair.Locus]=Array.AsReadOnly(pair.Alleles.ToArray());
        return source with {Material=source.Material with {
            Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(map)}};
    }

    internal CodexSaveState MasterState(ResearchDifficulty difficulty,params (string MaterialId,GeneticRecord Record)[] parents)
    {
        var state=new CodexSaveState {Difficulty=difficulty};
        foreach(var parent in parents)
        {
            var tracked=B2TestSupport.TrackMaterial(Core,parent.Record,parent.MaterialId,1,"b4-pred");
            Assert.True(CodexDiscovery.RecordDetection(state,parent.MaterialId,tracked,Catalog,Core.Query));
        }
        return state;
    }

    internal BreedingPredictionInput Input(string ruleId,ReproductionParent first,ReproductionParent? second,
        CodexSaveState? state,ResearchDifficulty difficulty,string? firstId,string? secondId=null,
        IReadOnlyList<string>? targets=null,int? samples=null,long saveGeneration=0,long codexRevision=0,
        Random? random=null,CancellationToken cancellationToken=default)=>
        new(ruleId,first,second??(ruleId==SelfRule?first:null),firstId,
            secondId??firstId,state,difficulty,targets,samples,saveGeneration,codexRevision,
            Catalog.EffectiveRuleFingerprint,cancellationToken,random);
}

internal sealed class B4FakeBreedingOperations : IBreedingOperations
{
    internal List<HostBreedingRequest> Requests {get;}=new();
    internal int GeneBankOpens;
    internal Func<HostBreedingRequest,HostBreedingOperationResult> Handler {get;set;}=
        _=>new HostBreedingOperationResult(HostOperationStatus.Completed,BatchId:"batch-1");
    public HostBreedingOperationResult Submit(HostBreedingRequest request)
    {
        Requests.Add(request);
        return Handler(request);
    }
    public void OpenGeneBank()=>GeneBankOpens++;
}

internal sealed class B4ViewModelHarness
{
    internal BreedingViewSource Source {get;set;}
    internal B4FakeBreedingOperations Operations {get;}=new();
    internal BreedingContentPack Config {get;}
    internal Func<int,int>? BatchCapacityResolver {get;set;}
    internal B4PredictionEnv? Env {get;}
    internal GeneticsBrowserText Text {get;}=B2TestSupport.EnglishText();
    private BreedingWorkbenchViewModel? viewModel;

    private readonly Func<HostGameplayPreviewRequest,HostGameplayQuoteResult?>? policyQuoteProvider;

    internal B4ViewModelHarness(B4PredictionEnv? env,params BreedingInventoryItem[] items)
        : this(env,null,items)
    {
    }

    internal B4ViewModelHarness(B4PredictionEnv? env,
        Func<HostGameplayPreviewRequest,HostGameplayQuoteResult?>? policyQuoteProvider,
        params BreedingInventoryItem[] items)
    {
        Env=env;
        this.policyQuoteProvider=policyQuoteProvider;
        Config=env?.Config??new BreedingContentPack();
        Source=new BreedingViewSource(HostBreedingReadStatus.Available,null,0,0,5,true,false,null,
            Array.Empty<HostBreedingBatchView>(),items,new CodexSaveState(),ResearchDifficulty.Normal,1,1);
    }

    internal BreedingWorkbenchViewModel Vm=>viewModel??=
        new BreedingWorkbenchViewModel(()=>Source,Env?.Core.Query,Env?.Catalog,Config,Text,Operations,
            batchCapacityResolver:BatchCapacityResolver,policyQuoteProvider:policyQuoteProvider,
            skillLevelProvider:()=>10);

    internal static BreedingInventoryItem Item(int slot,string name,int quantity,bool nursery,bool parent,
        string? materialId,TrackedMaterial? material=null,string speciesId=B4PredictionEnv.SpeciesId,
        string qualifiedItemId="(O)100")=>
        new(slot,name,quantity,"detail",nursery,parent,materialId,speciesId,material,qualifiedItemId);
}
