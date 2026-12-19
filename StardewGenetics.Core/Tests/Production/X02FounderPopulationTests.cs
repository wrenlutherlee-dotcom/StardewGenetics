using System.Text.Json;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class X02FounderPopulationTests
{
    private static readonly SchemaReference SchemaId=new("x02.schema",1);
    private static readonly string[] ExpectedLoci={"A","B"};

    private static GenomeSchema Schema()=>new(SchemaId,
        new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)},
        new[]{
            new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
            new LocusSpec("B",2,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)}),
            new LocusSpec("C",2,30,new[]{new AlleleSpec("C",1),new AlleleSpec("c",0)})
        });

    private static Dictionary<string,IReadOnlyList<string>> Genes(params string[] copies)
        =>new(){["A"]=copies};

    private static Dictionary<string,IReadOnlyList<string>> Pair(string first,string second,string third,string fourth)
        =>new(){["A"]=new[]{first,second},["B"]=new[]{third,fourth}};

    private static SpeciesDefinition Species(string id="x02.species",int ploidy=2,
        IReadOnlyList<FounderPopulationDefinition>? populations=null)
    {
        var genes=new Dictionary<string,IReadOnlyList<string>>{
            ["A"]=Enumerable.Repeat("a",ploidy).ToArray(),
            ["B"]=Enumerable.Repeat("b",ploidy).ToArray()
        };
        return new SpeciesDefinition(id,SchemaId,ploidy,genes){FounderPopulations=populations};
    }

    private static DefinitionRegistry Registry(SpeciesDefinition species)
    {
        var registry=new DefinitionRegistry();
        Assert.Empty(registry.RegisterSchema(Schema()));
        Assert.Empty(registry.RegisterSpecies(species));
        return registry;
    }

    private static string GenesKey(GeneticRecord record)=>string.Join("|",
        record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>pair.Key+":"+string.Join(",",pair.Value)));

    private sealed class ScriptedRandom : Random
    {
        private readonly Queue<long> tickets;
        private readonly List<long> maxima=new();
        public ScriptedRandom(params long[] values) => tickets=new(values);
        public IReadOnlyList<long> Maxima=>maxima;
        public override long NextInt64(long maxValue)
        {
            Assert.NotEmpty(tickets);
            Assert.InRange(maxValue,1,long.MaxValue);
            maxima.Add(maxValue);
            long ticket=tickets.Dequeue();
            Assert.InRange(ticket,0L,maxValue-1);
            return ticket;
        }
    }

    private sealed class NoRandom : Random
    {
        public int Calls {get;private set;}
        public override long NextInt64(long maxValue)
        {
            Calls++;
            throw new InvalidOperationException("Random must not be consumed for a fixed genotype.");
        }
    }

    [Fact]
    public void NamedPopulationsAreIsolatedPerSpeciesAndDefaultPathRemainsCompatible()
    {
        var onePool=new[]{
            new InitialPopulationEntry(1,Pair("A","A","B","b")),
            new InitialPopulationEntry(1,Pair("a","a","b","b"))
        };
        var speciesOne=Species("x02.one",2,new[]{
            new FounderPopulationDefinition("wild",WeightedGenotypes:onePool)
        }) with {InitialPopulation=new[]{new InitialPopulationEntry(1,Pair("a","a","b","b"))}};
        var speciesTwo=Species("x02.two",2,new[]{
            new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                new InitialPopulationEntry(7,Pair("A","a","B","B"))
            })
        });
        var registry=new DefinitionRegistry();
        Assert.Empty(registry.RegisterSchema(Schema()));
        Assert.Empty(registry.RegisterSpecies(speciesOne));
        Assert.Empty(registry.RegisterSpecies(speciesTwo));
        var factory=new InitialMaterialFactory(registry);

        // 未指定群体时仍走原有 InitialPopulation 默认逻辑，不自动选择命名群体。
        Assert.Equal(new[]{"a","a"},factory.Select("x02.one",new Random(7))!.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"b","b"},factory.Select("x02.one",new Random(7))!.Material.Genes["B"].ToArray());
        Assert.Equal(new[]{"a","a"},factory.Create("x02.one").Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"b","b"},factory.Create("x02.one").Material.Genes["B"].ToArray());

        var observed=new HashSet<string>();
        for(int seed=0;seed<32;seed++)
            observed.Add(GenesKey(factory.Select("x02.one",new Random(seed),null,"wild")!));
        Assert.Equal(GenesKey(factory.Select("x02.one",new Random(5),null,"wild")!),
            GenesKey(factory.Create("x02.one","wild",new Random(5))));
        Assert.Contains("A:A,A|B:B,b",observed);
        Assert.Contains("A:a,a|B:b,b",observed);
        Assert.Equal(2,observed.Count);

        // 相同名称在不同物种中互不冲突且解析到各自物种配置。
        var fixedRandom=new NoRandom();
        var second=factory.Select("x02.two",fixedRandom,null,"wild")!;
        Assert.Equal("A:A,a|B:B,B",GenesKey(second));
        Assert.Equal(0,fixedRandom.Calls);
        Assert.Equal("x02.two",second.Material.Identity.SpeciesId);
        Assert.NotNull(second.Material.Identity.RuleFingerprint);
        Assert.Null(second.MaterialId);
        Assert.Null(second.Lineage);
        Assert.Empty(new MaterialValidation(registry).Validate(second,StardewGenetics.Core.RuleCompatibility.Strict));

        // 显式群体不存在时明确失败，不回退到默认逻辑。
        Assert.Throws<ArgumentException>(()=>factory.Select("x02.one",new Random(1),null,"missing"));
        Assert.Throws<ArgumentException>(()=>factory.Select("x02.two",new Random(1),null,"WILD"));
        Assert.Throws<ArgumentException>(()=>factory.Create("x02.one","missing",new Random(1)));
    }

    [Fact]
    public void WeightedPoolSelectionUsesDeclaredWeightsAndSingleCandidateIsFixed()
    {
        var weighted=Species("x02.weighted",2,new[]{
            new FounderPopulationDefinition("weights",WeightedGenotypes:new[]{
                new InitialPopulationEntry(3,Pair("A","A","B","b")),
                new InitialPopulationEntry(1,Pair("a","a","b","b"))
            }),
            new FounderPopulationDefinition("fixed",WeightedGenotypes:new[]{
                new InitialPopulationEntry(5,Pair("A","a","B","B"))
            }),
            new FounderPopulationDefinition("boundary",WeightedGenotypes:new[]{
                new InitialPopulationEntry(int.MaxValue,Pair("A","A","B","B")),
                new InitialPopulationEntry(int.MaxValue,Pair("A","a","B","b")),
                new InitialPopulationEntry(int.MaxValue,Pair("a","a","b","b"))
            })
        });
        var factory=new InitialMaterialFactory(Registry(weighted));
        var first=new ScriptedRandom(0);
        Assert.Equal("A:A,A|B:B,b",GenesKey(factory.Select(weighted.Id,first,null,"weights")!));
        Assert.Equal(new[]{4L},first.Maxima);
        var second=new ScriptedRandom(2);
        Assert.Equal("A:A,A|B:B,b",GenesKey(factory.Select(weighted.Id,second,null,"weights")!));
        var third=new ScriptedRandom(3);
        Assert.Equal("A:a,a|B:b,b",GenesKey(factory.Select(weighted.Id,third,null,"weights")!));

        // 单一候选固定基因型，不消耗随机数。
        var noRandom=new NoRandom();
        Assert.Equal("A:A,a|B:B,B",GenesKey(factory.Select(weighted.Id,noRandom,null,"fixed")!));
        Assert.Equal(0,noRandom.Calls);

        // 大权重使用 long 总计，边界不溢出。
        var boundary=new ScriptedRandom(int.MaxValue-1L,int.MaxValue,3L*int.MaxValue-1);
        Assert.Equal("A:A,A|B:B,B",GenesKey(factory.Select(weighted.Id,boundary,null,"boundary")!));
        Assert.Equal("A:A,a|B:B,b",GenesKey(factory.Select(weighted.Id,boundary,null,"boundary")!));
        Assert.Equal("A:a,a|B:b,b",GenesKey(factory.Select(weighted.Id,boundary,null,"boundary")!));
        Assert.All(boundary.Maxima,value=>Assert.Equal(3L*int.MaxValue,value));
    }

    [Fact]
    public void AlleleDistributionProducesLegalPhasedPloidyAndUsesTemplateFallback()
    {
        var triploid=Species("x02.triploid",3,new[]{
            new FounderPopulationDefinition("mixed",AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                ["A"]=new[]{new AlleleWeightEntry("A",3),new AlleleWeightEntry("a",1)}
            }),
            new FounderPopulationDefinition("fixed",AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                ["A"]=new[]{new AlleleWeightEntry("a",5)}
            }),
            new FounderPopulationDefinition("multi",AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                ["A"]=new[]{new AlleleWeightEntry("A",1),new AlleleWeightEntry("a",3)},
                ["B"]=new[]{new AlleleWeightEntry("B",2),new AlleleWeightEntry("b",3)}
            })
        });
        var registry=Registry(triploid);
        var factory=new InitialMaterialFactory(registry);
        var random=new ScriptedRandom(0,3,3);
        var record=factory.Select(triploid.Id,random,null,"mixed")!;
        Assert.Equal(new[]{"A","a","a"},record.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"b","b","b"},record.Material.Genes["B"].ToArray());
        Assert.Equal(3,record.Material.Ploidy);
        Assert.All(record.Material.Chromosomes.Values,count=>Assert.Equal(3,count));
        Assert.Equal(ExpectedLoci,record.Material.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal).ToArray());
        Assert.Equal(new[]{4L,4L,4L},random.Maxima);
        Assert.Empty(new MaterialValidation(registry).Validate(record,StardewGenetics.Core.RuleCompatibility.Strict));
        Assert.True(new StructureAssessment(registry).Evaluate(record).Complete);

        var fixedRandom=new NoRandom();
        var fixedRecord=factory.Select(triploid.Id,fixedRandom,null,"fixed")!;
        Assert.Equal(new[]{"a","a","a"},fixedRecord.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"b","b","b"},fixedRecord.Material.Genes["B"].ToArray());
        Assert.Equal(0,fixedRandom.Calls);

        var seedA=new Random(1234);
        var seedB=new Random(1234);
        for(int i=0;i<64;i++)
        {
            var first=factory.Select(triploid.Id,seedA,null,"multi")!;
            var second=factory.Select(triploid.Id,seedB,null,"multi")!;
            Assert.Equal(GenesKey(first),GenesKey(second));
            Assert.Empty(new MaterialValidation(registry).Validate(first,StardewGenetics.Core.RuleCompatibility.Strict));
            Assert.Equal(triploid.InitialPloidy,first.Material.Genes["A"].Count);
            Assert.Equal(triploid.InitialPloidy,first.Material.Genes["B"].Count);
            Assert.All(first.Material.Genes["A"],allele=>Assert.Contains(allele,new[]{"A","a"}));
            Assert.All(first.Material.Genes["B"],allele=>Assert.Contains(allele,new[]{"B","b"}));
        }
    }

    [Fact]
    public void AlleleDistributionConditionalPredicateUsesExactFilteredWeights()
    {
        var species=Species("x02.predicate",2,new[]{
            new FounderPopulationDefinition("dist",AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                ["A"]=new[]{new AlleleWeightEntry("A",1),new AlleleWeightEntry("a",3)}
            })
        });
        var factory=new InitialMaterialFactory(Registry(species));
        Func<GeneticRecord,bool> containsRecessive=candidate=>candidate.Material.Genes["A"].Contains("a");
        var first=new ScriptedRandom(0);
        Assert.Equal(new[]{"A","a"},factory.Select(species.Id,first,containsRecessive,"dist")!.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{15L},first.Maxima);
        var second=new ScriptedRandom(3);
        Assert.Equal(new[]{"a","A"},factory.Select(species.Id,second,containsRecessive,"dist")!.Material.Genes["A"].ToArray());
        var third=new ScriptedRandom(6);
        Assert.Equal(new[]{"a","a"},factory.Select(species.Id,third,containsRecessive,"dist")!.Material.Genes["A"].ToArray());

        // 单一匹配候选固定，不消耗随机数。
        var noRandom=new NoRandom();
        Assert.Equal(new[]{"a","a"},factory.Select(species.Id,noRandom,
            candidate=>candidate.Material.Genes["A"].SequenceEqual(new[]{"a","a"}),"dist")!.Material.Genes["A"].ToArray());
        Assert.Equal(0,noRandom.Calls);
        Assert.Null(factory.Select(species.Id,new Random(1),_=>false,"dist"));

        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(Schema()));
        Assert.Empty(core.Definitions.RegisterSpecies(species));
        var trackedSave=core.CreateSave("save-predicate");
        Assert.Throws<InvalidOperationException>(()=>factory.CreateTrackedFounder(trackedSave,species.Id,"m-none",1,
            new GeneticTime("game",1),"e-none","n-none","f-none",new Random(1),"dist",
            candidatePredicate:_=>false));
        Assert.Null(trackedSave.Lifecycle.Find("m-none"));
        Assert.False(trackedSave.Lineage.TryGet("n-none",out _));
    }

    [Fact]
    public void ExplicitMissingPopulationFailsWithoutFallbackOrPartialWrite()
    {
        var species=Species("x02.missing",2,new[]{
            new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                new InitialPopulationEntry(1,Pair("A","a","B","B"))
            })
        });
        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(Schema()));
        Assert.Empty(core.Definitions.RegisterSpecies(species));
        core.FreezeRules();
        var factory=core.InitialMaterials;
        var save=core.CreateSave("save-missing");
        var time=new GeneticTime("game",10);

        Assert.Throws<ArgumentException>(()=>factory.Select(species.Id,new Random(1),null,"not-there"));
        Assert.Throws<ArgumentException>(()=>factory.Select(species.Id,new Random(1),null,""));
        Assert.Throws<ArgumentException>(()=>factory.Select(species.Id,new Random(1),null," "));
        Assert.Throws<ArgumentException>(()=>factory.Create(species.Id,"not-there",new Random(1)));
        Assert.Throws<ArgumentException>(()=>factory.CreateFounder(species.Id,save.Lineage,"n-direct","f-direct",
            "not-there",new Random(1)));
        Assert.Throws<ArgumentException>(()=>factory.CreateTrackedFounder(save,species.Id,"m-missing",1,time,
            "e-missing","n-missing","f-missing",new Random(1),"not-there"));
        Assert.Null(save.Lifecycle.Find("m-missing"));
        Assert.False(save.Lineage.TryGet("n-missing",out _));
        Assert.False(save.Lineage.TryGet("n-direct",out _));
        var untouched=CoreSaveCodec.Encode(save.Export(0));
        Assert.DoesNotContain("not-there",untouched,StringComparison.Ordinal);

        var record=factory.CreateTrackedFounder(save,species.Id,"m-good",2,time,"e-good","n-good","f-good",
            new Random(1),"wild");
        Assert.Equal(new[]{"A","a"},record.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"B","B"},record.Material.Genes["B"].ToArray());
        Assert.Empty(core.Query.Validate(record));
        Assert.Equal(factory.Create(species.Id).Material.Identity,record.Material.Identity);
        Assert.Null(record.Annotations.Origin);
        Assert.Empty(record.Annotations.Modifications);
        Assert.Equal(2,save.Lifecycle.Find("m-good")!.Quantity);
        var snapshot=save.Export(1);
        Assert.DoesNotContain("wild",CoreSaveCodec.Encode(snapshot),StringComparison.Ordinal);
        Assert.True(core.TryRestoreSave("save-missing",snapshot,out var restored));
        Assert.Equal(new[]{"A","a"},restored!.Lifecycle.Find("m-good")!.Record.Material.Genes["A"].ToArray());
    }

    [Fact]
    public void InvalidFounderPopulationConfigurationsAreRejectedAtomically()
    {
        var validPool=new[]{new InitialPopulationEntry(1,Pair("A","a","B","b"))};
        var validDistribution=new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
            ["A"]=new[]{new AlleleWeightEntry("A",1),new AlleleWeightEntry("a",1)}
        };
        var cases=new (string Name, IReadOnlyList<FounderPopulationDefinition>? Populations)[]
        {
            ("duplicate",new[]{
                new FounderPopulationDefinition("wild",WeightedGenotypes:validPool),
                new FounderPopulationDefinition("wild",WeightedGenotypes:validPool)}),
            ("invalid-name-empty",new[]{new FounderPopulationDefinition("",WeightedGenotypes:validPool)}),
            ("invalid-name-space",new[]{new FounderPopulationDefinition("wild group",WeightedGenotypes:validPool)}),
            ("invalid-name-empty-segment",new[]{new FounderPopulationDefinition("a..b",WeightedGenotypes:validPool)}),
            ("invalid-name-prefix-dot",new[]{new FounderPopulationDefinition(".wild",WeightedGenotypes:validPool)}),
            ("invalid-name-suffix-dot",new[]{new FounderPopulationDefinition("wild.",WeightedGenotypes:validPool)}),
            ("invalid-name-too-long",new[]{new FounderPopulationDefinition(new string('x',129),WeightedGenotypes:validPool)}),
            ("both-strategies",new[]{new FounderPopulationDefinition("wild",validPool,validDistribution)}),
            ("no-strategy",new[]{new FounderPopulationDefinition("wild")}),
            ("empty-pool",new[]{new FounderPopulationDefinition("wild",WeightedGenotypes:Array.Empty<InitialPopulationEntry>())}),
            ("zero-pool-weight",new[]{new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                new InitialPopulationEntry(0,Pair("A","a","B","b"))})}),
            ("negative-pool-weight",new[]{new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                new InitialPopulationEntry(-1,Pair("A","a","B","b"))})}),
            ("unknown-pool-allele",new[]{new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                new InitialPopulationEntry(1,Pair("X","a","B","b"))})}),
            ("pool-wrong-copies",new[]{new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                new InitialPopulationEntry(1,Genes("A"))})}),
            ("pool-missing-locus",new[]{new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                new InitialPopulationEntry(1,Genes("A","a"))})}),
            ("pool-extra-locus",new[]{new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                new InitialPopulationEntry(1,new Dictionary<string,IReadOnlyList<string>>{
                    ["A"]=new[]{"A","a"},["B"]=new[]{"B","B"},["C"]=new[]{"C","C"}})})}),
            ("empty-distribution",new[]{new FounderPopulationDefinition("wild",
                AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>())}),
            ("empty-allele-list",new[]{new FounderPopulationDefinition("wild",
                AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                    ["A"]=Array.Empty<AlleleWeightEntry>()})}),
            ("zero-allele-weight",new[]{new FounderPopulationDefinition("wild",
                AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                    ["A"]=new[]{new AlleleWeightEntry("A",0)}})}),
            ("negative-allele-weight",new[]{new FounderPopulationDefinition("wild",
                AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                    ["A"]=new[]{new AlleleWeightEntry("A",-2)}})}),
            ("unknown-allele",new[]{new FounderPopulationDefinition("wild",
                AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                    ["A"]=new[]{new AlleleWeightEntry("X",1)}})}),
            ("duplicate-allele",new[]{new FounderPopulationDefinition("wild",
                AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                    ["A"]=new[]{new AlleleWeightEntry("A",1),new AlleleWeightEntry("A",2)}})}),
            ("unknown-locus",new[]{new FounderPopulationDefinition("wild",
                AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                    ["Z"]=new[]{new AlleleWeightEntry("A",1)}})}),
            ("schema-locus-not-in-template",new[]{new FounderPopulationDefinition("wild",
                AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                    ["C"]=new[]{new AlleleWeightEntry("C",1)}})})
        };
        foreach(var (name,populations) in cases)
        {
            var registry=new DefinitionRegistry();
            Assert.Empty(registry.RegisterSchema(Schema()));
            var errors=registry.RegisterSpecies(Species("x02.invalid."+name,2,populations));
            Assert.True(errors.Contains(DefinitionError.InvalidTemplate),name);
            Assert.False(registry.TryGetSpecies("x02.invalid."+name,out _),name);
            Assert.Empty(registry.ExportSpecies());

            // 失败不破坏后续合法注册，也不残留部分定义。
            Assert.Empty(registry.RegisterSpecies(Species("x02.invalid."+name)));
            Assert.True(registry.TryGetSpecies("x02.invalid."+name,out _));
        }

        // 注册时深拷贝输入，调用方后续修改不影响已注册配置。
        var mutableGenes=Pair("A","a","B","b");
        var mutablePool=new List<InitialPopulationEntry>{
            new(3,mutableGenes),new(1,Pair("a","a","b","b"))
        };
        var mutableAlleles=new List<AlleleWeightEntry>{new("A",2),new("a",1)};
        var mutableDistribution=new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{["A"]=mutableAlleles};
        var mutablePopulations=new List<FounderPopulationDefinition>{
            new("pool",WeightedGenotypes:mutablePool),
            new("dist",AlleleDistribution:mutableDistribution)
        };
        var snapshotRegistry=Registry(Species("x02.snapshot",2,mutablePopulations));
        mutableGenes["A"]=new[]{"a","a"};
        mutablePool.Clear();
        mutableAlleles.Clear();
        mutableDistribution.Clear();
        mutablePopulations.Clear();
        Assert.True(snapshotRegistry.TryGetSpecies("x02.snapshot",out var stored));
        Assert.Equal(2,stored!.FounderPopulations!.Count);
        Assert.Equal(2,stored.FounderPopulations[0].WeightedGenotypes!.Count);
        Assert.Equal(new[]{"A","a"},stored.FounderPopulations[0].WeightedGenotypes![0].Genes["A"].ToArray());
        Assert.Equal(2,stored.FounderPopulations[1].AlleleDistribution!["A"].Count);
    }

    [Fact]
    public void ContentPacksAndThirdPartyRegistrationSupportNamedPopulationsWithoutPartialLoad()
    {
        var thirdPartySchema=Schema() with {Identity=new SchemaReference("Example.ThirdParty.schema",1)};
        var validPack=new GeneticContentPack
        {
            FormatVersion=1,OwnerId="Example.ThirdParty",Version="1.0.0",
            Schemas=new[]{thirdPartySchema},
            Species=new[]{
                new SpeciesDefinition("Example.ThirdParty.crop",thirdPartySchema.Identity,2,
                    new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"},["B"]=new[]{"b","b"}})
                {
                    FounderPopulations=new[]{
                        new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                            new InitialPopulationEntry(1,Pair("A","a","B","b"))}),
                        new FounderPopulationDefinition("mixed",AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                            ["A"]=new[]{new AlleleWeightEntry("A",1),new AlleleWeightEntry("a",3)}
                        })
                    }
                }
            }
        };
        var options=new JsonSerializerOptions{PropertyNameCaseInsensitive=true};
        var loaded=ContentPackLoader.Load(new[]{
            new ContentPackSource("Example.ThirdParty",JsonSerializer.Serialize(validPack,options))
        });
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        core.FreezeRules();
        Assert.Equal("A:A,a|B:B,b",GenesKey(core.InitialMaterials.Select("Example.ThirdParty.crop",
            new NoRandom(),null,"wild")!));
        Assert.Equal(new[]{"A","a"},core.InitialMaterials.Select("Example.ThirdParty.crop",
            new ScriptedRandom(0,3),null,"mixed")!.Material.Genes["A"].ToArray());
        Assert.Throws<ArgumentException>(()=>core.InitialMaterials.Select("Example.ThirdParty.crop",
            new Random(1),null,"missing"));

        var badSchema=Schema() with {Identity=new SchemaReference("Example.BadPack.schema",1)};
        var badPack=new GeneticContentPack
        {
            FormatVersion=1,OwnerId="Example.BadPack",Version="1.0.0",
            Schemas=new[]{badSchema},
            Species=new[]{
                new SpeciesDefinition("Example.BadPack.crop",badSchema.Identity,2,
                    new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"},["B"]=new[]{"b","b"}})
                {
                    FounderPopulations=new[]{
                        new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                            new InitialPopulationEntry(1,Pair("A","a","B","b"))}),
                        new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                            new InitialPopulationEntry(1,Pair("a","a","b","b"))})
                    }
                }
            }
        };
        var failed=ContentPackLoader.Load(new[]{
            new ContentPackSource("Example.ThirdParty",JsonSerializer.Serialize(validPack,options)),
            new ContentPackSource("Example.BadPack",JsonSerializer.Serialize(badPack,options))
        });
        Assert.Null(failed.Core);
        var error=Assert.Single(failed.Errors,item=>item.OwnerId=="Example.BadPack"&&item.Stage=="Species");
        Assert.Equal("InvalidOrDuplicate",error.Code);
        Assert.Equal("Example.BadPack.crop",error.ResourceId);

        // 原始 JSON 解析同样支持命名群体，不依赖 Base。
        var json=@"{
          ""FormatVersion"": 1,
          ""OwnerId"": ""Example.RawPack"",
          ""Version"": ""1.0.0"",
          ""Schemas"": [{
            ""Identity"": {""Id"": ""Example.RawPack.schema"", ""Version"": 1},
            ""Chromosomes"": [{""Number"": 1, ""Length"": 50}],
            ""Loci"": [{""Id"": ""A"", ""Chromosome"": 1, ""Position"": 10,
              ""Alleles"": [{""Id"": ""A"", ""Dominance"": 1}, {""Id"": ""a"", ""Dominance"": 0}]}]
          }],
          ""Species"": [{
            ""Id"": ""Example.RawPack.crop"",
            ""Schema"": {""Id"": ""Example.RawPack.schema"", ""Version"": 1},
            ""InitialPloidy"": 2,
            ""InitialGenes"": {""A"": [""a"", ""a""]},
            ""FounderPopulations"": [{
              ""Name"": ""Example.RawPack.population.fixed"",
              ""WeightedGenotypes"": [{""Weight"": 1, ""Genes"": {""A"": [""A"", ""a""]}}]
            }]
          }]
        }";
        var raw=ContentPackLoader.Load(new[]{new ContentPackSource("Example.RawPack",json)});
        Assert.Empty(raw.Errors);
        raw.Core!.FreezeRules();
        Assert.Equal(new[]{"A","a"},raw.Core.InitialMaterials.Create("Example.RawPack.crop",
            "Example.RawPack.population.fixed",new NoRandom()).Material.Genes["A"].ToArray());
    }

    [Fact]
    public void PopulationConfigChangesOnlyAffectFutureInitializationAndFingerprints()
    {
        GeneticsCore BuildCore(FounderPopulationDefinition? population)
        {
            var core=new GeneticsCore();
            Assert.Empty(core.Definitions.RegisterSchema(Schema()));
            Assert.Empty(core.Definitions.RegisterSpecies(Species("x02.evolution",2,
                population==null?null:new[]{population})));
            Assert.True(core.Development.Register(new DevelopmentRule("x02.evolution",2,2,2,2,
                new[]{"A","B"},Array.Empty<string>(),Array.Empty<string>())));
            Assert.Empty(core.ReproductionRules.Register(new ReproductionDefinition("x02.evolution.clone",
                "x02.evolution",ReproductionMode.Clonal,TransferMode.Direct,Array.Empty<string>())));
            Assert.Empty(core.ReproductionRules.Register(new ReproductionDefinition("x02.evolution.self",
                "x02.evolution",ReproductionMode.SelfFertilization,TransferMode.Pollination,Array.Empty<string>())));
            core.FreezeRules();
            return core;
        }
        var originalPopulation=new FounderPopulationDefinition("wild",AlleleDistribution:
            new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                ["A"]=new[]{new AlleleWeightEntry("A",1)},
                ["B"]=new[]{new AlleleWeightEntry("B",1)}
            });
        var changedPopulation=new FounderPopulationDefinition("wild",AlleleDistribution:
            new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                ["A"]=new[]{new AlleleWeightEntry("a",1)},
                ["B"]=new[]{new AlleleWeightEntry("b",1)}
            });
        var coreA=BuildCore(originalPopulation);
        var coreB=BuildCore(changedPopulation);
        Assert.True(coreA.Definitions.TryGetSchema(SchemaId,out var schema));
        Assert.True(coreA.Definitions.TryGetSpecies("x02.evolution",out var speciesA));
        Assert.True(coreB.Definitions.TryGetSpecies("x02.evolution",out var speciesB));
        Assert.Equal(DefinitionFingerprint.Compute(schema!,speciesA!),
            DefinitionFingerprint.Compute(schema!,speciesB!));
        Assert.Equal(DefinitionFingerprint.Compute(schema!,speciesA!),
            DefinitionFingerprint.Compute(schema!,speciesA! with {FounderPopulations=null}));
        Assert.NotEqual(coreA.EffectiveRuleFingerprint,coreB.EffectiveRuleFingerprint);
        Assert.Equal(JsonSerializer.Serialize(coreA.Query.GetCatalog().ReproductionRules),
            JsonSerializer.Serialize(coreB.Query.GetCatalog().ReproductionRules));
        Assert.Equal(JsonSerializer.Serialize(coreA.Query.GetCatalog().DevelopmentRules),
            JsonSerializer.Serialize(coreB.Query.GetCatalog().DevelopmentRules));
        Assert.Equal(JsonSerializer.Serialize(coreA.Query.GetCatalog().Traits),
            JsonSerializer.Serialize(coreB.Query.GetCatalog().Traits));

        // 旧材料在配置变化后保持原基因型、指纹与严格校验通过，恢复不重抽。
        var saveA=coreA.CreateSave("save-evolution");
        var time=new GeneticTime("game",1);
        var original=coreA.InitialMaterials.CreateTrackedFounder(saveA,"x02.evolution","m1",3,time,
            "e1","n1","f1",new Random(1),"wild");
        Assert.Equal(new[]{"A","A"},original.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"B","B"},original.Material.Genes["B"].ToArray());
        var snapshot=saveA.Export(1);
        Assert.True(coreB.TryRestoreSave("save-evolution",snapshot,out var restored));
        var restoredMaterial=restored!.Lifecycle.Find("m1")!;
        Assert.Equal(new[]{"A","A"},restoredMaterial.Record.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"B","B"},restoredMaterial.Record.Material.Genes["B"].ToArray());
        Assert.Equal(original.Material.Identity,restoredMaterial.Record.Material.Identity);
        Assert.Empty(coreB.Validation.Validate(restoredMaterial.Record,StardewGenetics.Core.RuleCompatibility.Strict));
        var repeated=coreB.InitialMaterials.CreateTrackedFounder(restored,"x02.evolution","m1",3,time,
            "e1","n1","f1",new Random(999),"wild");
        Assert.Equal(new[]{"A","A"},repeated.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"B","B"},repeated.Material.Genes["B"].ToArray());

        // 仅未来初始化使用新配置。
        var future=coreB.InitialMaterials.Create("x02.evolution","wild",new Random(3));
        Assert.Equal(new[]{"a","a"},future.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"b","b"},future.Material.Genes["B"].ToArray());

        // 未配置命名群体的既有内容定义/有效规则指纹保持固定基线。
        var baseline=BuildCore(null);
        Assert.Equal(DefinitionFingerprint.Compute(schema!,speciesA!),DefinitionFingerprint.Compute(
            schema!,baseline.Definitions.ExportSpecies().Single()));
        Assert.NotEqual(baseline.EffectiveRuleFingerprint,coreA.EffectiveRuleFingerprint);
        Assert.Equal(coreA.EffectiveRuleFingerprint,BuildCore(originalPopulation).EffectiveRuleFingerprint);
    }

    [Fact]
    public void HostInitializationPathValidatesPopulationAndCommitsThroughExistingTransaction()
    {
        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(Schema()));
        var species=Species("x02.host",2,new[]{
            new FounderPopulationDefinition("wild",WeightedGenotypes:new[]{
                new InitialPopulationEntry(1,Pair("A","a","B","B"))
            })
        });
        Assert.Empty(core.Definitions.RegisterSpecies(species));
        core.FreezeRules();
        Assert.True(core.Definitions.TryGetSpecies(species.Id,out var definition));
        Assert.True(HostFounderCandidateSelection.IsEligiblePopulation(definition,null));
        Assert.True(HostFounderCandidateSelection.IsEligiblePopulation(definition,"wild"));
        Assert.False(HostFounderCandidateSelection.IsEligiblePopulation(definition,"missing"));
        Assert.False(HostFounderCandidateSelection.IsEligiblePopulation(definition,"wild "));
        Assert.False(HostFounderCandidateSelection.IsEligiblePopulation(definition,""));
        Assert.False(HostFounderCandidateSelection.IsEligiblePopulation(null,"wild"));

        var initial=core.CreateSave("save-host").Export(0);
        var store=new InMemoryCoreTransactionStore(initial);
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            core.TryRestoreSave("save-host",snapshot,out var state)?state:null;
        var transactions=new CoreTransactions(store,Restore);
        var time=new GeneticTime("game",12);
        var rejected=transactions.Prepare("tx-missing","fp-missing",0,state=>
        {
            try
            {
                core.InitialMaterials.CreateTrackedFounder(state,species.Id,"m-missing",1,time,
                    "e-missing","n-missing","f-missing",new Random(1),"missing");
                return true;
            }
            catch(ArgumentException){return false;}
        },out var rejectedPrepared);
        Assert.Equal(TransactionStatus.Rejected,rejected.Status);
        Assert.Null(rejectedPrepared);
        Assert.Equal(0L,store.Read().Revision);
        Assert.Empty(store.Export().Receipts);
        Assert.Null(Restore(store.Read())!.Lifecycle.Find("m-missing"));
        Assert.False(Restore(store.Read())!.Lineage.TryGet("n-missing",out _));

        var preparedResult=transactions.Prepare("tx-good","fp-good",0,state=>
        {
            var founder=core.InitialMaterials.CreateTrackedFounder(state,species.Id,"m-good",1,time,
                "e-good","n-good","f-good",new Random(3),"wild");
            return founder.Material.Identity.SpeciesId==species.Id;
        },out var prepared,new[]{new GeneticEventDraft("core.material.founder.registered","m-good","{}")});
        Assert.Equal(TransactionStatus.Prepared,preparedResult.Status);
        var preparedTransaction=Assert.IsType<PreparedTransaction>(prepared);
        var commit=transactions.Commit(preparedTransaction);
        Assert.Equal(TransactionStatus.Committed,commit.Status);
        var committed=Restore(store.Read())!.Lifecycle.Find("m-good")!;
        Assert.Equal(new[]{"A","a"},committed.Record.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"B","B"},committed.Record.Material.Genes["B"].ToArray());
        Assert.Null(committed.Record.Annotations.Origin);
        Assert.Equal(1L,store.Read().Revision);
        Assert.Single(commit.Receipt!.Events);
        Assert.Equal(TransactionStatus.Reused,transactions.Commit(preparedTransaction).Status);
    }

    [Fact]
    public void HostOperationRequestCarriesOptionalPopulationWithoutChangingIdempotency()
    {
        var submitted=new List<HostOperationRequest>();
        var api=new StartupApi(_=>true,
            isInitialized:()=>true,
            saveSessionAvailable:()=>true,
            canWrite:()=>true,
            role:()=>HostMultiplayerRole.SinglePlayer,
            submitOperation:request=>{submitted.Add(request);return new HostOperationResult(HostOperationStatus.Completed);});
        api.Complete(new GeneticsCore());
        var request=new HostOperationRequest("req-population",HostOperationKind.RegisterInventoryFounder,0)
        {
            FounderPopulation="wild"
        };
        Assert.Equal(HostOperationStatus.Completed,api.SubmitOperation(request).Status);
        Assert.Single(submitted);
        Assert.Equal("wild",submitted[0].FounderPopulation);
        Assert.Equal(HostOperationStatus.Reused,api.SubmitOperation(request with { }).Status);
        var conflict=api.SubmitOperation(request with {FounderPopulation="other"});
        Assert.Equal(HostOperationStatus.Rejected,conflict.Status);
        Assert.Equal("host.request.conflict",conflict.ErrorCode);
        Assert.Single(submitted);
        var defaultRequest=new HostOperationRequest("req-default",HostOperationKind.RegisterInventoryFounder,0);
        Assert.Equal(HostOperationStatus.Completed,api.SubmitOperation(defaultRequest).Status);
        Assert.Null(submitted[^1].FounderPopulation);
        Assert.Equal(HostOperationStatus.InvalidRequest,
            api.SubmitOperation(new HostOperationRequest("req-blank",HostOperationKind.RegisterInventoryFounder,0)
            {
                FounderPopulation=" "
            }).Status);
        Assert.Equal(HostOperationStatus.InvalidRequest,
            api.SubmitOperation(new HostOperationRequest("req-kind",HostOperationKind.SplitInventoryMaterial,0,1,1)
            {
                FounderPopulation="wild"
            }).Status);
    }

    [Fact]
    public void SingleAlleleDistributionFillsAllCopiesForDiploidAndPolyploid()
    {
        foreach(int ploidy in new[]{2,3,4})
        {
            var species=new SpeciesDefinition("x02.single."+ploidy,SchemaId,ploidy,
                new Dictionary<string,IReadOnlyList<string>>{
                    ["A"]=Enumerable.Repeat("A",ploidy).ToArray(),
                    ["B"]=Enumerable.Repeat("b",ploidy).ToArray()
                })
            {
                FounderPopulations=new[]{
                    new FounderPopulationDefinition("single-a",AlleleDistribution:
                        new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                            ["A"]=new[]{new AlleleWeightEntry("a",5)}
                        })
                }
            };
            var registry=new DefinitionRegistry();
            Assert.Empty(registry.RegisterSchema(Schema()));
            Assert.Empty(registry.RegisterSpecies(species));
            var factory=new InitialMaterialFactory(registry);
            var baseline=factory.Create(species.Id);
            Assert.Equal(Enumerable.Repeat("A",ploidy).ToArray(),baseline.Material.Genes["A"].ToArray());
            Assert.Equal(Enumerable.Repeat("b",ploidy).ToArray(),baseline.Material.Genes["B"].ToArray());

            // 显式单一等位基因必须填充全部倍性副本，不能保留默认 AA；仅未配置位点 B 回退初始模板。
            var random=new NoRandom();
            var selected=factory.Select(species.Id,random,null,"single-a")!;
            Assert.Equal(Enumerable.Repeat("a",ploidy).ToArray(),selected.Material.Genes["A"].ToArray());
            Assert.Equal(Enumerable.Repeat("b",ploidy).ToArray(),selected.Material.Genes["B"].ToArray());
            Assert.Equal(ploidy,selected.Material.Ploidy);
            Assert.Equal(0,random.Calls);
            Assert.Empty(new MaterialValidation(registry).Validate(
                selected,StardewGenetics.Core.RuleCompatibility.Strict));
            Assert.True(new StructureAssessment(registry).Evaluate(selected).Complete);

            // 条件谓词路径同样使用显式单一等位基因填充全部副本。
            var conditionalRandom=new NoRandom();
            var conditional=factory.Select(species.Id,conditionalRandom,
                candidate=>candidate.Material.Genes["A"].SequenceEqual(Enumerable.Repeat("a",ploidy)),
                "single-a")!;
            Assert.Equal(Enumerable.Repeat("a",ploidy).ToArray(),conditional.Material.Genes["A"].ToArray());
            Assert.Equal(Enumerable.Repeat("b",ploidy).ToArray(),conditional.Material.Genes["B"].ToArray());
            Assert.Equal(0,conditionalRandom.Calls);
        }
    }

    [Fact]
    public void ConditionalEnumerationEnforcesCandidateLimitWhileUnconditionalSelectionBypassesEnumeration()
    {
        const string schemaId="x02.large.schema";
        const string speciesId="x02.large";
        var schemaRef=new SchemaReference(schemaId,1);
        var alleleIds=Enumerable.Range(0,10).Select(index=>"a"+index).ToArray();
        var schema=new GenomeSchema(schemaRef,new[]{new ChromosomeSpec(1,100)},
            new[]{
                new LocusSpec("A",1,10,alleleIds.Select(id=>new AlleleSpec(id,0)).ToArray()),
                new LocusSpec("B",1,20,alleleIds.Select(id=>new AlleleSpec(id,0)).ToArray())
            });
        var species=new SpeciesDefinition(speciesId,schemaRef,3,
            new Dictionary<string,IReadOnlyList<string>>{
                ["A"]=new[]{"a0","a0","a0"},
                ["B"]=new[]{"a0","a0","a0"}
            })
        {
            FounderPopulations=new[]{
                new FounderPopulationDefinition("large",AlleleDistribution:
                    new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                        ["A"]=alleleIds.Select(id=>new AlleleWeightEntry(id,1)).ToArray(),
                        ["B"]=alleleIds.Select(id=>new AlleleWeightEntry(id,1)).ToArray()
                    })
            }
        };
        var registry=new DefinitionRegistry();
        Assert.Empty(registry.RegisterSchema(schema));
        Assert.Empty(registry.RegisterSpecies(species));
        var factory=new InitialMaterialFactory(registry);

        // 条件空间 10^3 × 10^3 = 1,000,000 超过上限；无条件生成不走枚举，按副本直接抽取。
        var random=new ScriptedRandom(0,1,2,3,4,5);
        var selected=factory.Select(speciesId,random,null,"large")!;
        Assert.Equal(new[]{10L,10L,10L,10L,10L,10L},random.Maxima);
        Assert.Equal(new[]{"a0","a1","a2"},selected.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"a3","a4","a5"},selected.Material.Genes["B"].ToArray());
        Assert.Empty(new MaterialValidation(registry).Validate(
            selected,StardewGenetics.Core.RuleCompatibility.Strict));

        var noRandom=new NoRandom();
        var limit=Assert.Throws<InvalidOperationException>(()=>
            factory.Select(speciesId,noRandom,_=>true,"large"));
        Assert.Contains("conditional selection limit",limit.Message);
        Assert.Equal(0,noRandom.Calls);

        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(schema));
        Assert.Empty(core.Definitions.RegisterSpecies(species));
        core.FreezeRules();
        var save=core.CreateSave("save-limit");
        var time=new GeneticTime("game",1);
        Assert.Throws<InvalidOperationException>(()=>core.InitialMaterials.CreateTrackedFounder(save,speciesId,
            "m-limit",1,time,"e-limit","n-limit","f-limit",new NoRandom(),"large",
            candidatePredicate:_=>true));
        Assert.Null(save.Lifecycle.Find("m-limit"));
        Assert.False(save.Lineage.TryGet("n-limit",out _));

        var initial=core.CreateSave("save-limit-tx").Export(0);
        var store=new InMemoryCoreTransactionStore(initial);
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            core.TryRestoreSave("save-limit-tx",snapshot,out var state)?state:null;
        var rejected=new CoreTransactions(store,Restore).Prepare("tx-limit","fp-limit",0,state=>
        {
            try
            {
                core.InitialMaterials.CreateTrackedFounder(state,speciesId,"m-limit-tx",1,time,
                    "e-limit-tx","n-limit-tx","f-limit-tx",new NoRandom(),"large",
                    candidatePredicate:_=>true);
                return true;
            }
            catch(InvalidOperationException){return false;}
        },out var prepared);
        Assert.Equal(TransactionStatus.Rejected,rejected.Status);
        Assert.Null(prepared);
        Assert.Equal(0L,store.Read().Revision);
        Assert.Empty(store.Export().Receipts);
        Assert.Null(Restore(store.Read())!.Lifecycle.Find("m-limit-tx"));
        Assert.False(Restore(store.Read())!.Lineage.TryGet("n-limit-tx",out _));
    }

    [Fact]
    public void ConditionalWeightOverflowFailsWithoutPartialMaterialLineageOrTransactionWrites()
    {
        var species=Species("x02.overflow",2,new[]{
            new FounderPopulationDefinition("overflow",AlleleDistribution:
                new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                    ["A"]=new[]{new AlleleWeightEntry("A",int.MaxValue),new AlleleWeightEntry("a",int.MaxValue)},
                    ["B"]=new[]{new AlleleWeightEntry("B",int.MaxValue),new AlleleWeightEntry("b",int.MaxValue)}
                })
        });
        var registry=Registry(species);
        var factory=new InitialMaterialFactory(registry);

        // 无条件生成按位点总计 2×int.MaxValue 抽取，不需要跨位点权重乘积，不进入枚举路径。
        var random=new ScriptedRandom(int.MaxValue-1L,int.MaxValue-1L,int.MaxValue-1L,int.MaxValue-1L);
        var selected=factory.Select(species.Id,random,null,"overflow")!;
        Assert.Equal(new[]{"A","A"},selected.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"B","B"},selected.Material.Genes["B"].ToArray());
        Assert.All(random.Maxima,value=>Assert.Equal(2L*int.MaxValue,value));
        Assert.Empty(new MaterialValidation(registry).Validate(
            selected,StardewGenetics.Core.RuleCompatibility.Strict));

        var noRandom=new NoRandom();
        var overflow=Assert.Throws<InvalidOperationException>(()=>
            factory.Select(species.Id,noRandom,_=>true,"overflow"));
        Assert.Contains("weight overflow",overflow.Message);
        Assert.Equal(0,noRandom.Calls);

        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(Schema()));
        Assert.Empty(core.Definitions.RegisterSpecies(species));
        core.FreezeRules();
        var save=core.CreateSave("save-overflow");
        var time=new GeneticTime("game",1);
        Assert.Throws<InvalidOperationException>(()=>core.InitialMaterials.CreateTrackedFounder(save,species.Id,
            "m-overflow",1,time,"e-overflow","n-overflow","f-overflow",new NoRandom(),"overflow",
            candidatePredicate:_=>true));
        Assert.Null(save.Lifecycle.Find("m-overflow"));
        Assert.False(save.Lineage.TryGet("n-overflow",out _));

        var initial=core.CreateSave("save-overflow-tx").Export(0);
        var store=new InMemoryCoreTransactionStore(initial);
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            core.TryRestoreSave("save-overflow-tx",snapshot,out var state)?state:null;
        var rejected=new CoreTransactions(store,Restore).Prepare("tx-overflow","fp-overflow",0,state=>
        {
            try
            {
                core.InitialMaterials.CreateTrackedFounder(state,species.Id,"m-overflow-tx",1,time,
                    "e-overflow-tx","n-overflow-tx","f-overflow-tx",new NoRandom(),"overflow",
                    candidatePredicate:_=>true);
                return true;
            }
            catch(InvalidOperationException){return false;}
        },out var prepared);
        Assert.Equal(TransactionStatus.Rejected,rejected.Status);
        Assert.Null(prepared);
        Assert.Equal(0L,store.Read().Revision);
        Assert.Empty(store.Export().Receipts);
        Assert.Null(Restore(store.Read())!.Lifecycle.Find("m-overflow-tx"));
        Assert.False(Restore(store.Read())!.Lineage.TryGet("n-overflow-tx",out _));
    }

    [Fact]
    public void PopulationConfigChangePreservesTransactionCheckpointRecoveryAndIdempotentRetry()
    {
        GeneticsCore BuildCore(FounderPopulationDefinition population)
        {
            var core=new GeneticsCore();
            Assert.Empty(core.Definitions.RegisterSchema(Schema()));
            Assert.Empty(core.Definitions.RegisterSpecies(Species("x02.tx",2,new[]{population})));
            core.FreezeRules();
            return core;
        }
        var originalPopulation=new FounderPopulationDefinition("wild",AlleleDistribution:
            new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                ["A"]=new[]{new AlleleWeightEntry("A",1)},
                ["B"]=new[]{new AlleleWeightEntry("B",1)}
            });
        var changedPopulation=new FounderPopulationDefinition("wild",AlleleDistribution:
            new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                ["A"]=new[]{new AlleleWeightEntry("a",1)},
                ["B"]=new[]{new AlleleWeightEntry("b",1)}
            });
        var coreA=BuildCore(originalPopulation);
        var coreB=BuildCore(changedPopulation);
        CoreSaveState? RestoreA(CoreSaveSnapshot snapshot)=>
            coreA.TryRestoreSave("save-tx",snapshot,out var state)?state:null;
        CoreSaveState? RestoreB(CoreSaveSnapshot snapshot)=>
            coreB.TryRestoreSave("save-tx",snapshot,out var state)?state:null;
        var time=new GeneticTime("game",5);
        var checkpoint=SaveBoundCheckpoint.Open(coreA.CreateSave("save-tx").Export(0),null,RestoreA);
        var transactionsA=new CoreTransactions(checkpoint.Store,RestoreA);
        var preparedResult=transactionsA.Prepare("tx-founder","fp-founder",0,state=>
        {
            var founder=coreA.InitialMaterials.CreateTrackedFounder(state,"x02.tx","m1",1,time,
                "e1","n1","f1",new Random(1),"wild");
            return founder.Material.Genes["A"].SequenceEqual(new[]{"A","A"});
        },out var prepared,new[]{new GeneticEventDraft("core.material.founder.registered","m1","{}")});
        Assert.Equal(TransactionStatus.Prepared,preparedResult.Status);
        var preparedTransaction=Assert.IsType<PreparedTransaction>(prepared);
        Assert.Equal(TransactionStatus.Committed,transactionsA.Commit(preparedTransaction).Status);
        var savedCheckpoint=checkpoint.Capture();

        // 配置变化后从原事务检查点恢复：旧材料严格校验/身份不变，旧事务回执可幂等重试/冲突拒绝。
        var restoredCheckpoint=SaveBoundCheckpoint.Open(coreB.CreateSave("save-tx").Export(0),
            savedCheckpoint,RestoreB);
        var restoredMaterial=RestoreB(restoredCheckpoint.Store.Read())!.Lifecycle.Find("m1")!;
        Assert.Equal(new[]{"A","A"},restoredMaterial.Record.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"B","B"},restoredMaterial.Record.Material.Genes["B"].ToArray());
        Assert.Empty(coreB.Validation.Validate(restoredMaterial.Record,
            StardewGenetics.Core.RuleCompatibility.Strict));
        var transactionsB=new CoreTransactions(restoredCheckpoint.Store,RestoreB);
        bool replayed=false;
        var reused=transactionsB.Prepare("tx-founder","fp-founder",1,state=>{replayed=true;return true;},
            out var reusedPrepared);
        Assert.Equal(TransactionStatus.Reused,reused.Status);
        Assert.Null(reusedPrepared);
        Assert.False(replayed);
        var conflict=transactionsB.Prepare("tx-founder","fp-other",1,_=>true,out var conflictPrepared);
        Assert.Equal(TransactionStatus.Conflict,conflict.Status);
        Assert.Null(conflictPrepared);
        Assert.Equal(1L,restoredCheckpoint.Store.Read().Revision);

        var next=transactionsB.Prepare("tx-future","fp-future",1,state=>
        {
            var founder=coreB.InitialMaterials.CreateTrackedFounder(state,"x02.tx","m2",1,time,
                "e2","n2","f2",new Random(2),"wild");
            return founder.Material.Genes["A"].SequenceEqual(new[]{"a","a"});
        },out var nextPrepared);
        Assert.Equal(TransactionStatus.Prepared,next.Status);
        Assert.Equal(TransactionStatus.Committed,
            transactionsB.Commit(Assert.IsType<PreparedTransaction>(nextPrepared)).Status);
        var finalState=RestoreB(restoredCheckpoint.Store.Read())!;
        var oldMaterial=finalState.Lifecycle.Find("m1")!.Record;
        var newMaterial=finalState.Lifecycle.Find("m2")!.Record;
        Assert.Equal(new[]{"A","A"},oldMaterial.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"a","a"},newMaterial.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"b","b"},newMaterial.Material.Genes["B"].ToArray());
        Assert.Empty(coreB.Validation.Validate(oldMaterial,StardewGenetics.Core.RuleCompatibility.Strict));
        Assert.Empty(coreB.Validation.Validate(newMaterial,StardewGenetics.Core.RuleCompatibility.Strict));
        Assert.Equal(2L,restoredCheckpoint.Store.Read().Revision);
    }
}
