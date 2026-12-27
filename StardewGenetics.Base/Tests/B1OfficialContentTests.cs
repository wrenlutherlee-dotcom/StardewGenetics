using System.Collections.ObjectModel;
using StardewGenetics.Core.Api;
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

public sealed class B1OfficialContentTests
{
    private const string Owner=BaseOfficialContent.OwnerId;
    private const string StandardSchema=BaseOfficialContent.SchemaId;
    private const string StrawberrySchema=BaseOfficialContent.StrawberrySchemaId;
    private const string GrapeSchema=BaseOfficialContent.GrapeSchemaId;
    private const string MaturityTrigger="stardew.maturity";

    private static readonly (string Slug,string ItemId)[] ExpectedWildSpecies=
    {
        ("wild_horseradish","16"),("daffodil","18"),("leek","20"),("dandelion","22"),
        ("fiddlehead_fern","259"),("holly","283"),("spice_berry","396"),("sweet_pea","402"),
        ("wild_plum","406"),("hazelnut","408"),("blackberry","410"),("crystal_fruit","414"),
        ("crocus","418"),("coconut","88")
    };

    private static readonly (string Slug,string SeedId,string HarvestId)[] ExpectedCrops=
    {
        ("parsnip","472","24"),("green_bean","473","188"),("cauliflower","474","190"),
        ("potato","475","192"),("garlic","476","248"),("rice","273","271"),("taro","831","830"),
        ("kale","477","250"),("rhubarb","478","252"),("strawberry","745","400"),("melon","479","254"),
        ("tomato","480","256"),("blueberry","481","258"),("hot_pepper","482","260"),("wheat","483","262"),
        ("radish","484","264"),("red_cabbage","485","266"),("starfruit","486","268"),
        ("pineapple","833","832"),("coffee_bean","433","433"),("cactus_fruit","802","90"),
        ("corn","487","270"),("hops","302","304"),("grape","301","398"),("amaranth","299","300"),
        ("eggplant","488","272"),("artichoke","489","274"),("pumpkin","490","276"),("bok_choy","491","278"),
        ("yam","492","280"),("cranberry","493","282"),("beet","494","284"),("ancient_fruit","499","454"),
        ("tulip","427","591"),("blue_jazz","429","597"),("poppy","453","376"),
        ("summer_spangle","455","593"),("sunflower","431","421"),("fairy_rose","425","595"),
        ("sweet_gem_berry","347","417"),("fiber","885","771"),("qi_fruit","890","889"),
        ("carrot","CarrotSeeds","Carrot"),("summer_squash","SummerSquashSeeds","SummerSquash"),
        ("broccoli","BroccoliSeeds","Broccoli"),("powdermelon","PowdermelonSeeds","Powdermelon")
    };

    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string OfficialJson()=>File.ReadAllText(
        Path.Combine(RepoRoot(),"StardewGenetics.Base","assets","genetics.json"));

    private static (GeneticsCore Core, GeneticsCatalog Catalog) LoadOfficial(string? json=null)
    {
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(Owner,json??OfficialJson())});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        Assert.True(HostEffectContracts.Register(core));
        core.FreezeRules();
        return (core,core.Query.GetCatalog());
    }

    private static string SpeciesId(string slug)=>BaseOfficialContent.SpeciesIdFor(slug);

    private static GeneticRecord WithGenes(GeneticRecord source,params (string Locus,string[] Alleles)[] overrides)
    {
        var genes=source.Material.Genes.ToDictionary(pair=>pair.Key,pair=>(string[])pair.Value.ToArray(),
            StringComparer.Ordinal);
        foreach(var pair in overrides)genes[pair.Locus]=pair.Alleles;
        var readonlyGenes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value),StringComparer.Ordinal));
        return source with { Material=source.Material with { Genes=readonlyGenes } };
    }

    private static double? OptionalNumeric(GeneticsCore core,GeneticRecord record,string effectId)=>
        core.Phenotypes.Evaluate(record).SingleOrDefault(effect=>effect.EffectId==effectId)?.NumericValue;

    private static double Numeric(GeneticsCore core,GeneticRecord record,string effectId)=>
        OptionalNumeric(core,record,effectId)??throw new InvalidOperationException("Missing effect "+effectId);

    private static PhenotypeEffectPlan PlanFor(GeneticsCore core,GeneticRecord record,string trigger)
    {
        const string subject="probe";
        var effects=core.Phenotypes.Evaluate(record);
        return new(subject,trigger,effects.Select(effect=>
            new PlannedPhenotypeEffect(effect,core.Effects.Plan(new(subject,trigger,effect)))).ToArray());
    }

    private static string ThirdPartyPackJson()
    {
        var schema=new SchemaReference("Example.ThirdParty.schema",1);
        var pack=new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId="Example.ThirdParty",
            Version="1.0.0",
            Schemas=new[]{new GenomeSchema(schema,new[]{new ChromosomeSpec(1,20)},
                new[]{new LocusSpec("Marker",1,10,new[]{new AlleleSpec("M",1),new AlleleSpec("m",0)})})},
            Species=new[]{new SpeciesDefinition("Example.ThirdParty.plant",schema,2,
                new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","m"}})},
            Bindings=new[]{new SpeciesBinding("stardew","(O)9991",MaterialRoles.Seed,"Example.ThirdParty.plant")}
        };
        return System.Text.Json.JsonSerializer.Serialize(pack,new System.Text.Json.JsonSerializerOptions
        {
            PropertyNameCaseInsensitive=true,
            Converters={new System.Text.Json.Serialization.JsonStringEnumConverter(null,false)}
        });
    }

    [Fact]
    public void OfficialContentCoversAllRegularVanillaCropsWithCompleteUniqueBindings()
    {
        var (_,catalog)=LoadOfficial();

        Assert.Equal(46,ExpectedCrops.Length);
        Assert.Equal(46,ExpectedCrops.Select(crop=>crop.Slug).Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(ExpectedCrops.Length,BaseOfficialContent.SpeciesSlugs.Length);
        Assert.Equal(ExpectedWildSpecies.Length,BaseOfficialContent.WildSpeciesSlugs.Length);
        Assert.Equal(14,ExpectedWildSpecies.Length);
        Assert.Equal(
            ExpectedCrops.Select(crop=>SpeciesId(crop.Slug)).OrderBy(id=>id,StringComparer.Ordinal),
            BaseOfficialContent.SpeciesSlugs.Select(SpeciesId).OrderBy(id=>id,StringComparer.Ordinal));
        Assert.Equal(
            ExpectedWildSpecies.Select(crop=>BaseOfficialContent.WildSpeciesIdFor(crop.Slug)).OrderBy(id=>id,StringComparer.Ordinal),
            BaseOfficialContent.WildSpeciesSlugs.Select(BaseOfficialContent.WildSpeciesIdFor).OrderBy(id=>id,StringComparer.Ordinal));
        Assert.Equal(
            ExpectedCrops.Select(crop=>SpeciesId(crop.Slug))
                .Concat(ExpectedWildSpecies.Select(wild=>BaseOfficialContent.WildSpeciesIdFor(wild.Slug)))
                .OrderBy(id=>id,StringComparer.Ordinal),
            catalog.Species.Select(species=>species.Id).OrderBy(id=>id,StringComparer.Ordinal));

        var expectedBindings=new HashSet<(string Adapter,string ObjectId,string Role,string Species)>();
        foreach(var crop in ExpectedCrops)
        {
            var species=SpeciesId(crop.Slug);
            expectedBindings.Add(("stardew","(O)"+crop.SeedId,MaterialRoles.Seed,species));
            expectedBindings.Add(("stardew","(O)"+crop.SeedId,MaterialRoles.Item,species));
            expectedBindings.Add(("stardew",crop.SeedId,MaterialRoles.Plant,species));
            expectedBindings.Add(("stardew","(O)"+crop.HarvestId,MaterialRoles.Harvest,species));
            expectedBindings.Add(("stardew","(O)"+crop.HarvestId,MaterialRoles.Item,species));
            string seedlingItem=BaseOfficialContent.SeedlingItemId(crop.Slug);
            expectedBindings.Add(("stardew","(O)"+seedlingItem,MaterialRoles.Seed,species));
            expectedBindings.Add(("stardew",seedlingItem,MaterialRoles.Plant,species));
            expectedBindings.Add(("stardew","(O)"+seedlingItem,BaseOfficialContent.SeedlingRole,species));
            expectedBindings.Add(("stardew","(O)"+BaseOfficialContent.GameteItemId(crop.Slug),
                MaterialRoles.Gamete,species));
        }
        foreach(var wild in ExpectedWildSpecies)
        {
            var species=BaseOfficialContent.WildSpeciesIdFor(wild.Slug);
            expectedBindings.Add(("stardew","(O)"+wild.ItemId,MaterialRoles.Item,species));
        }
        var actualBindings=catalog.Bindings
            .Select(binding=>(binding.AdapterId,binding.ObjectId,binding.Role,binding.SpeciesId))
            .ToHashSet();
        Assert.Equal(expectedBindings,actualBindings);
        Assert.Equal(427,actualBindings.Count);
        Assert.DoesNotContain(actualBindings,binding=>binding.ObjectId is "(O)495" or "(O)496" or "(O)497" or "(O)498" or "(O)770");
        Assert.DoesNotContain(actualBindings,binding=>binding.ObjectId is "495" or "496" or "497" or "498");

        Assert.Equal(8,catalog.Bindings.Count(binding=>binding.SpeciesId==SpeciesId("coffee_bean")));
        Assert.Equal(9,catalog.Bindings.Count(binding=>binding.SpeciesId==SpeciesId("parsnip")));
        Assert.Equal(9,catalog.Bindings.Count(binding=>binding.SpeciesId==SpeciesId("carrot")));
    }

    [Fact]
    public void OfficialContentDefinitionsAreLegalAndAdvancedCropsAreLimited()
    {
        var (core,catalog)=LoadOfficial();

        Assert.Equal(3,catalog.Schemas.Count);
        Assert.Contains(catalog.Schemas,schema=>schema.Identity.Id==StandardSchema);
        Assert.Contains(catalog.Schemas,schema=>schema.Identity.Id==StrawberrySchema);
        Assert.Contains(catalog.Schemas,schema=>schema.Identity.Id==GrapeSchema);
        Assert.Equal(60,catalog.Species.Count);
        Assert.Equal(46,catalog.Species.Count(species=>species.Id.StartsWith(BaseOfficialContent.OwnerId+".species.crop.",StringComparison.Ordinal)));
        Assert.Equal(14,catalog.Species.Count(species=>species.Id.StartsWith(BaseOfficialContent.OwnerId+".species.wild.",StringComparison.Ordinal)));
        Assert.Equal(3,catalog.MutationStabilityRules.Count);
        Assert.All(catalog.MutationStabilityRules,gate=>Assert.Equal(MaturityTrigger,gate.TriggerId));
        Assert.All(catalog.Mutations,rule=>Assert.Equal(MaturityTrigger,rule.TriggerId));
        Assert.Equal(152,catalog.ReproductionRules.Count);
        Assert.Equal(138,catalog.ReproductionRules.Count(rule=>rule.SpeciesId.StartsWith(BaseOfficialContent.OwnerId+".species.crop.",StringComparison.Ordinal)));
        Assert.All(catalog.ReproductionRules.Where(rule=>rule.Mode==ReproductionMode.CrossFertilization),
            rule=>Assert.Empty(rule.CompatibleSpecies));

        var schemaById=catalog.Schemas.ToDictionary(schema=>schema.Identity.Id);
        foreach(var definition in catalog.Species)
        {
            bool isWild=definition.Id.StartsWith(BaseOfficialContent.OwnerId+".species.wild.",StringComparison.Ordinal);
            var isStrawberry=definition.Id==BaseOfficialContent.StrawberrySpeciesId;
            var isGrape=definition.Id==BaseOfficialContent.GrapeSpeciesId;
            var expectedSchema=isStrawberry?StrawberrySchema:isGrape?GrapeSchema:StandardSchema;
            Assert.Equal(expectedSchema,definition.Schema.Id);
            Assert.Equal(isStrawberry?4:isGrape?3:2,definition.InitialPloidy);

            var schema=schemaById[expectedSchema];
            var loci=schema.Loci.ToDictionary(locus=>locus.Id,StringComparer.Ordinal);
            Assert.True(definition.InitialGenes.Count>=(isWild?4:3),definition.Id);
            Assert.True(definition.InitialGenes.Count<=(isStrawberry||isGrape?20:9),definition.Id);
            var initial=core.InitialMaterials.Create(definition.Id);
            Assert.Empty(core.Query.Validate(initial));
            var development=core.Query.AssessDevelopment(initial);
            Assert.True(development.Valid,definition.Id);
            Assert.True(development.Viable,definition.Id);
            Assert.True(development.Fertile,definition.Id);
            var population=definition.InitialPopulation;
            Assert.NotEmpty(population);
            Assert.Equal(100,population.Sum(entry=>entry.Weight));
            Assert.Contains(population,entry=>SameGenes(entry.Genes,definition.InitialGenes));
            foreach(var entry in population)
            {
                Assert.True(entry.Weight>0);
                Assert.Equal(definition.InitialGenes.Keys.OrderBy(key=>key,StringComparer.Ordinal),
                    entry.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal));
                foreach(var (locusId,copies) in entry.Genes)
                {
                    Assert.Equal(definition.InitialPloidy,copies.Count);
                    var locus=loci[locusId];
                    Assert.All(copies,allele=>Assert.Contains(locus.Alleles,item=>item.Id==allele));
                }
            }

            var reproduction=catalog.ReproductionRules
                .Where(rule=>rule.SpeciesId==definition.Id).ToArray();
            if(isWild)
            {
                var wildClone=Assert.Single(reproduction,rule=>rule.Mode==ReproductionMode.Clonal);
                Assert.Equal(TransferMode.Direct,wildClone.Transfer);
                Assert.Empty(wildClone.CompatibleSpecies);
                var wildDev=catalog.DevelopmentRules.Single(rule=>rule.SpeciesId==definition.Id);
                Assert.Equal(2,wildDev.MinViablePloidy);
                Assert.Equal(2,wildDev.MaxViablePloidy);
                Assert.Equal(2,wildDev.MinFertilePloidy);
                Assert.Equal(2,wildDev.MaxFertilePloidy);
                Assert.Equal(0,wildDev.RandomDevelopmentFailureChance);
                Assert.Equal(new[]{0,0},new[]{wildDev.MaxMissingChromosomes,wildDev.MaxExtraChromosomes});
                Assert.Empty(wildDev.LethalAbnormalityTypes);
                Assert.Empty(wildDev.SterileAbnormalityTypes);
                continue;
            }
            Assert.Equal(3,reproduction.Length);
            var selfing=Assert.Single(reproduction,
                rule=>rule.Mode==ReproductionMode.SelfFertilization);
            var crossing=Assert.Single(reproduction,
                rule=>rule.Mode==ReproductionMode.CrossFertilization);
            var clone=Assert.Single(reproduction,rule=>rule.Mode==ReproductionMode.Clonal);
            Assert.Equal(TransferMode.Pollination,selfing.Transfer);
            Assert.Equal(TransferMode.Pollination,crossing.Transfer);
            Assert.Equal(TransferMode.Direct,clone.Transfer);
            Assert.Empty(selfing.CompatibleSpecies);
            Assert.Empty(crossing.CompatibleSpecies);
            Assert.Empty(clone.CompatibleSpecies);
            Assert.Null(clone.Fusion);
            Assert.Equal(isStrawberry||isGrape,selfing.ParentPloidy!=null);
            Assert.Equal(selfing.ParentPloidy,crossing.ParentPloidy);
            var dev=catalog.DevelopmentRules.Single(rule=>rule.SpeciesId==definition.Id);
            Assert.Equal(isStrawberry?3:isGrape?2:2,dev.MinViablePloidy);
            Assert.Equal(isStrawberry?5:isGrape?4:2,dev.MaxViablePloidy);
            Assert.Equal(isStrawberry?3:isGrape?2:2,dev.MinFertilePloidy);
            Assert.Equal(isStrawberry?5:isGrape?4:2,dev.MaxFertilePloidy);
            Assert.Equal(0,dev.RandomDevelopmentFailureChance);
            Assert.Equal(new[]{0,0},new[]{dev.MaxMissingChromosomes,dev.MaxExtraChromosomes});
            Assert.Empty(dev.LethalAbnormalityTypes);
            Assert.Empty(dev.SterileAbnormalityTypes);
        }
        Assert.Equal(new[]{"grape","strawberry"},
            catalog.Species.Where(species=>species.InitialPloidy!=2).Select(species=>
                species.Id.Split('.').Last()).OrderBy(name=>name,StringComparer.Ordinal));
        Assert.Equal(BaseOfficialContent.FlowerSpeciesSlugs.Length,
            BaseOfficialContent.FlowerSpeciesSlugs.Count(slug=>
                catalog.Traits.Count(trait=>trait.SpeciesId==SpeciesId(slug)&&
                    trait.EffectId==BaseOfficialContent.FlowerColorEffectId)==3));
        Assert.All(BaseOfficialContent.FlowerSpeciesSlugs,slug=>
            Assert.Equal(new[]{"FlowerColor"},catalog.DevelopmentRules
                .Single(rule=>rule.SpeciesId==SpeciesId(slug)).RequiredLoci.ToArray()));
    }

    private static bool SameGenes(IReadOnlyDictionary<string,IReadOnlyList<string>> left,
        IReadOnlyDictionary<string,IReadOnlyList<string>> right)=>
        left.Count==right.Count&&left.All(pair=>right.TryGetValue(pair.Key,out var other)&&
            pair.Value.SequenceEqual(other));

    [Fact]
    public void TraitExpressionCoversNineCategoriesAndHostEffectsExecuteThroughContracts()
    {
        var (core,catalog)=LoadOfficial();

        var parsnip=core.InitialMaterials.Create(SpeciesId("parsnip"));
        Assert.Equal(0.5,Numeric(core,parsnip,"StardewGenetics.Base.effect.genetic_stability"));

        var potato=core.InitialMaterials.Create(SpeciesId("potato"));
        var potatoPlan=PlanFor(core,potato,GrowthActionSelection.Trigger);
        Assert.Equal(1.12,GrowthActionSelection.Select(potatoPlan));

        var tulip=core.InitialMaterials.Create(SpeciesId("tulip"));
        var tulipPlan=PlanFor(core,tulip,FlowerColorSelection.Trigger);
        Assert.Equal(new FlowerColor(255,80,0),FlowerColorSelection.Select(tulipPlan));
        foreach(var slug in BaseOfficialContent.FlowerSpeciesSlugs)
        {
            foreach(var alleles in new[]{new[]{"F","F"},new[]{"F","f"},new[]{"f","f"}})
            {
                var flower=WithGenes(core.InitialMaterials.Create(SpeciesId(slug)),("FlowerColor",alleles));
                var color=FlowerColorSelection.Select(PlanFor(core,flower,FlowerColorSelection.Trigger));
                Assert.NotNull(color);
                var effects=core.Phenotypes.Evaluate(flower)
                    .Where(effect=>effect.EffectId==BaseOfficialContent.FlowerColorEffectId).ToArray();
                Assert.Single(effects);
                Assert.Single(effects[0].DiscreteValues);
                var selection=new FlowerFounderSelection(core.Validation,core.Phenotypes,core.Effects);
                Assert.Single(selection.Match(SpeciesId(slug),color!,new[]{flower}));
                Assert.NotNull(selection.Select(core.InitialMaterials,SpeciesId(slug),color!,new Random(1)));
            }
        }

        var wheat=core.InitialMaterials.Create(SpeciesId("wheat"));
        Assert.Equal(0.6,Numeric(core,wheat,"StardewGenetics.Base.effect.heat_resistance"));
        Assert.Equal(0.6,Numeric(core,wheat,"StardewGenetics.Base.effect.drought_resistance"));
        Assert.Equal(1.0,Numeric(core,WithGenes(wheat,("Heat",new[]{"T","T"})),
            "StardewGenetics.Base.effect.heat_resistance"));

        var tomato=core.InitialMaterials.Create(SpeciesId("tomato"));
        Assert.Equal(0.6,Numeric(core,tomato,"StardewGenetics.Base.effect.acidity"));
        Assert.Null(OptionalNumeric(core,tomato,"StardewGenetics.Base.effect.sweetness"));
        Assert.Equal(0.6,Numeric(core,WithGenes(tomato,("Sweetness",new[]{"Sw","sw"})),
            "StardewGenetics.Base.effect.sweetness"));

        var cactus=core.InitialMaterials.Create(SpeciesId("cactus_fruit"));
        Assert.Equal(1.15,Numeric(core,cactus,"StardewGenetics.Base.effect.nutrition_multiplier"));
        Assert.Null(OptionalNumeric(core,cactus,"StardewGenetics.Base.effect.healing_multiplier"));
        Assert.Equal(1.15,Numeric(core,WithGenes(cactus,("Healing",new[]{"H","h"})),
            "StardewGenetics.Base.effect.healing_multiplier"));

        var sunflower=core.InitialMaterials.Create(SpeciesId("sunflower"));
        Assert.Null(OptionalNumeric(core,sunflower,"StardewGenetics.Base.effect.processing_bonus"));
        Assert.Equal(0.12,Numeric(core,WithGenes(sunflower,("Processing",new[]{"P","p"})),
            "StardewGenetics.Base.effect.processing_bonus"));

        var ancient=core.InitialMaterials.Create(SpeciesId("ancient_fruit"));
        Assert.Equal(1.0,Numeric(core,ancient,"StardewGenetics.Base.effect.genetic_stability"));
        Assert.Equal(1.10,Numeric(core,ancient,"StardewGenetics.Base.effect.market_value_multiplier"));

        Assert.Equal(0.1,core.Interactions.Evaluate(parsnip,"segregation","recombination_rate",0).Value,6);
        Assert.Equal(0.50,Numeric(core,WithGenes(parsnip,("Recombination",new[]{"Rm","rm"})),
            "StardewGenetics.Base.effect.recombination_tendency"));
        Assert.Equal(0.15,core.Interactions.Evaluate(
            WithGenes(parsnip,("Recombination",new[]{"Rm","rm"}),
                ("Aroma",new[]{"Ar","ar"})),"segregation","recombination_rate",0).Value,6);

        var effectsById=catalog.Effects.ToDictionary(effect=>effect.Id,StringComparer.Ordinal);
        foreach(var definition in catalog.Species)
        {
            var record=core.InitialMaterials.Create(definition.Id);
            foreach(var effect in core.Phenotypes.Evaluate(record))
            {
                Assert.True(effectsById.ContainsKey(effect.EffectId));
                var contract=effectsById[effect.EffectId];
                if(contract.Aggregation==EffectAggregation.DiscreteSet)
                {
                    Assert.Null(effect.NumericValue);
                    Assert.NotEmpty(effect.DiscreteValues);
                }
                else
                {
                    Assert.NotNull(effect.NumericValue);
                    if(contract.Minimum is double min)Assert.True(effect.NumericValue>=min);
                    if(contract.Maximum is double max)Assert.True(effect.NumericValue<=max);
                }
            }
        }
    }

    [Fact]
    public void AdvancedCropsUseDosagePhaseInteractionNegativeTradeoffsAndRareAlleles()
    {
        var (core,catalog)=LoadOfficial();

        var strawberry=core.InitialMaterials.Create(BaseOfficialContent.StrawberrySpeciesId);
        Assert.Equal(0.0,Numeric(core,strawberry,"StardewGenetics.Base.effect.yield_bonus"),6);
        Assert.Equal(0.40,Numeric(core,strawberry,"StardewGenetics.Base.effect.sweetness"),6);
        Assert.Equal(0.70,Numeric(core,strawberry,"StardewGenetics.Base.effect.aroma"),6);
        Assert.Equal(0.50,Numeric(core,strawberry,"StardewGenetics.Base.effect.acidity"),6);
        Assert.Equal(0.50,Numeric(core,strawberry,"StardewGenetics.Base.effect.genetic_stability"),6);
        Assert.Equal(1.10,Numeric(core,strawberry,"StardewGenetics.Base.effect.market_value_multiplier"),6);
        Assert.Equal(0.60,Numeric(core,strawberry,"StardewGenetics.Base.effect.fruit_gloss"),6);
        Assert.Equal(0.50,Numeric(core,strawberry,"StardewGenetics.Base.effect.recombination_tendency"),6);
        var strawberryPlan=PlanFor(core,strawberry,GrowthActionSelection.Trigger);
        Assert.Equal(1.0,GrowthActionSelection.Select(strawberryPlan));
        var strawberryElite=WithGenes(strawberry,("GrowthRate",new[]{"A","A","A","A"}),
            ("Yield",new[]{"B","B","B","B"}),("MarketValue",new[]{"V","V","V","V"}));
        Assert.Equal(2.0,GrowthActionSelection.Select(PlanFor(core,strawberryElite,GrowthActionSelection.Trigger)));
        Assert.Equal(1.0,Numeric(core,strawberryElite,"StardewGenetics.Base.effect.yield_bonus"),6);
        Assert.Equal(1.35,Numeric(core,strawberryElite,"StardewGenetics.Base.effect.market_value_multiplier"),6);
        var strawberryEliteRare=WithGenes(strawberryElite,("Sweetness",new[]{"Sw","Sw","Sw","Sx"}));
        Assert.Equal(0.85,Numeric(core,strawberryEliteRare,"StardewGenetics.Base.effect.yield_bonus"),6);
        Assert.Equal(1.5,Numeric(core,strawberryEliteRare,"StardewGenetics.Base.effect.market_value_multiplier"),6);

        var trans=WithGenes(strawberry,("Aroma",new[]{"ar","ar","Ar","Ar"}));
        Assert.Equal(0.50,Numeric(core,trans,"StardewGenetics.Base.effect.aroma"),6);
        var rare=WithGenes(strawberry,("Sweetness",new[]{"Sw","Sw","Sw","Sx"}),
            ("Yield",new[]{"B","b","b","b"}));
        Assert.Equal(0.90,Numeric(core,rare,"StardewGenetics.Base.effect.sweetness"),6);
        Assert.Equal(0.2125,Numeric(core,rare,"StardewGenetics.Base.effect.yield_bonus"),6);
        Assert.Equal(1.265,Numeric(core,rare,"StardewGenetics.Base.effect.market_value_multiplier"),6);

        var grape=core.InitialMaterials.Create(BaseOfficialContent.GrapeSpeciesId);
        Assert.Equal(0.6666667,Numeric(core,grape,"StardewGenetics.Base.effect.sweetness"),6);
        Assert.Equal(0.3333333,Numeric(core,grape,"StardewGenetics.Base.effect.acidity"),6);
        Assert.Equal(0.20,Numeric(core,grape,"StardewGenetics.Base.effect.aroma"),6);
        Assert.Equal(0.3333333,Numeric(core,grape,"StardewGenetics.Base.effect.genetic_stability"),6);
        Assert.Equal(0.40,Numeric(core,grape,"StardewGenetics.Base.effect.cold_resistance"),6);
        Assert.Equal(0.50,Numeric(core,grape,"StardewGenetics.Base.effect.recombination_tendency"),6);
        var diluted=WithGenes(grape,("Yield",new[]{"B","B","b"}));
        Assert.Equal(0.6666667,Numeric(core,diluted,"StardewGenetics.Base.effect.yield_bonus"),6);
        Assert.Equal(0.6666667*0.85,Numeric(core,diluted,"StardewGenetics.Base.effect.sweetness"),6);

        var muscat=WithGenes(grape,("Aroma",new[]{"Mu","ar","ar"}),
            ("MarketValue",new[]{"V","v","v"}),("Processing",new[]{"P","p","p"}));
        Assert.Equal(1.0/3.0+0.2,Numeric(core,muscat,"StardewGenetics.Base.effect.aroma"),6);
        Assert.Equal(1.10*1.2,Numeric(core,muscat,"StardewGenetics.Base.effect.market_value_multiplier"),6);
        Assert.Equal(0.17,Numeric(core,muscat,"StardewGenetics.Base.effect.processing_bonus"),6);
        var grapeElite=WithGenes(grape,("GrowthRate",new[]{"A","A","A"}),("Yield",new[]{"B","B","B"}),
            ("MarketValue",new[]{"V","V","V"}),("Aroma",new[]{"Mu","ar","ar"}),
            ("Processing",new[]{"P","P","P"}));
        Assert.Equal(1.75,GrowthActionSelection.Select(PlanFor(core,grapeElite,GrowthActionSelection.Trigger)));
        Assert.Equal(1.0,Numeric(core,grapeElite,"StardewGenetics.Base.effect.yield_bonus"),6);
        Assert.Equal(1.5,Numeric(core,grapeElite,"StardewGenetics.Base.effect.market_value_multiplier"),6);
        Assert.Equal(0.40,Numeric(core,grapeElite,"StardewGenetics.Base.effect.processing_bonus"),6);

        Assert.DoesNotContain(catalog.Mutations,rule=>rule.LocusId=="Sweetness"&&rule.From=="sw"&&rule.To=="Sx");
        Assert.Contains(catalog.Mutations,rule=>rule.LocusId=="Sweetness"&&rule.From=="Sw"&&rule.To=="Sx");
        Assert.Contains(catalog.Mutations,rule=>rule.LocusId=="Aroma"&&rule.From=="Ar"&&rule.To=="Mu");
        Assert.All(catalog.Species.Where(species=>species.Id is BaseOfficialContent.StrawberrySpeciesId or BaseOfficialContent.GrapeSpeciesId),
            species=>Assert.DoesNotContain(species.InitialPopulation,entry=>
                entry.Genes.TryGetValue("Sweetness",out var alleles)&&alleles.Contains("Sx")||
                entry.Genes.TryGetValue("Aroma",out var aroma)&&aroma.Contains("Mu")));
    }

    [Fact]
    public void FounderDistributionIsDeterministicWithLegalSourceIndependentFallback()
    {
        var (core,catalog)=LoadOfficial();
        foreach(var definition in catalog.Species)
        {
            var baseline=core.InitialMaterials.Create(definition.Id);
            Assert.Equal(definition.InitialGenes.Keys.OrderBy(key=>key,StringComparer.Ordinal),
                baseline.Material.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal));
            Assert.All(baseline.Material.Genes,item=>Assert.Equal(definition.InitialPloidy,item.Value.Count));
            var selected=new List<GeneticRecord>();
            for(int seed=0;seed<16;seed++)
            {
                var founder=core.InitialMaterials.Select(definition.Id,new Random(seed));
                Assert.NotNull(founder);
                Assert.Empty(core.Query.Validate(founder!));
                Assert.True(core.Query.AssessDevelopment(founder!).Viable);
                selected.Add(founder!);
            }
            var distinct=new HashSet<string>(selected.Select(record=>
                string.Join("|",record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
                    .Select(pair=>pair.Key+":"+string.Join(",",pair.Value)))));
            Assert.True(distinct.Count<=definition.InitialPopulation.Count,definition.Id);
            Assert.All(selected,record=>Assert.Equal(definition.InitialGenes.Keys.OrderBy(key=>key,StringComparer.Ordinal),
                record.Material.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal)));
        }

        var save=core.CreateSave("identity");
        var time=new GeneticTime("stardew:identity",1);
        var first=core.InitialMaterials.CreateTrackedFounder(save,SpeciesId("parsnip"),"material-1",3,
            time,"event-1","node-1","family-1",new Random(1));
        var second=core.InitialMaterials.CreateTrackedFounder(save,SpeciesId("parsnip"),"material-1",3,
            time,"event-1","node-1","family-1",new Random(99));
        Assert.Equal("material-1",save.Lifecycle.Find("material-1")!.Record.MaterialId);
        Assert.True(SameGenes(first.Material.Genes,second.Material.Genes));
        Assert.Equal(first.Material.Ploidy,second.Material.Ploidy);
        Assert.Equal(3,save.Lifecycle.Find("material-1")!.Quantity);
    }

    [Fact]
    public void MutationsStayWithinDefinedLocationsAndStabilityGateApplies()
    {
        var (core,catalog)=LoadOfficial();
        var parsnip=core.InitialMaterials.Create(SpeciesId("parsnip"));
        var ancient=core.InitialMaterials.Create(SpeciesId("ancient_fruit"));
        var strawberry=core.InitialMaterials.Create(BaseOfficialContent.StrawberrySpeciesId);
        var grape=core.InitialMaterials.Create(BaseOfficialContent.GrapeSpeciesId);

        Assert.Equal(0.125,core.Query.EvaluateStability(parsnip,MaturityTrigger).StabilityGateChance,6);
        Assert.Equal(0,core.Query.EvaluateStability(ancient,MaturityTrigger).StabilityGateChance,6);
        Assert.Equal(0.20,core.Query.EvaluateStability(strawberry,MaturityTrigger).StabilityGateChance,6);
        Assert.Equal(0.4*2.0/3.0,core.Query.EvaluateStability(grape,MaturityTrigger).StabilityGateChance,6);
        Assert.True(core.Query.EvaluateStability(parsnip,MaturityTrigger).RuleConfigured);

        for(int seed=0;seed<64;seed++)
            Assert.Empty(core.Mutations.Apply(ancient,MaturityTrigger,new Random(seed)).Events);

        var naturalMutated=false;
        for(int seed=0;seed<1000;seed++)
        {
            var outcome=core.Mutations.Apply(parsnip,MaturityTrigger,new Random(seed));
            Assert.Empty(core.Query.Validate(outcome.Record));
            Assert.Equal(parsnip.Material.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal),
                outcome.Record.Material.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal));
            Assert.Equal(parsnip.Material.Genes["Stability"].ToArray(),
                outcome.Record.Material.Genes["Stability"].ToArray());
            foreach(var mutation in outcome.Events)
            {
                naturalMutated=true;
                Assert.Contains(catalog.Mutations,rule=>rule.Id==mutation.RuleId&&rule.LocusId==mutation.LocusId&&
                    rule.To==mutation.To&&rule.From==mutation.From);
            }
        }
        Assert.True(naturalMutated);

        var induced=core.Mutations.Induce(parsnip,MaturityTrigger,"GrowthRate",0,new Random(1));
        var inducedEvent=Assert.Single(induced.Events);
        Assert.Equal("a",inducedEvent.From);
        Assert.Equal("A",inducedEvent.To);
        Assert.Equal("A",induced.Record.Material.Genes["GrowthRate"][0]);
        Assert.Empty(core.Query.Validate(induced.Record));

        var rareFound=false;
        for(int seed=0;seed<100&&!rareFound;seed++)
        {
            var rare=core.Mutations.Induce(strawberry,MaturityTrigger,"Sweetness",0,new Random(seed));
            if(rare.Events.Any(evt=>evt.To=="Sx"))
            {
                rareFound=true;
                Assert.Empty(core.Query.Validate(rare.Record));
                Assert.All(rare.Record.Material.Genes["Sweetness"],allele=>Assert.Contains(allele,new[]{"Sw","sw","Sx"}));
            }
        }
        Assert.True(rareFound);
        Assert.All(catalog.Mutations,rule=>
        {
            Assert.Equal(MaturityTrigger,rule.TriggerId);
            Assert.Contains(catalog.Schemas,schema=>schema.Identity==rule.Schema);
        });
    }

    [Fact]
    public void SexualReproductionAndCloningPreserveIdentityRules()
    {
        var (core,_)=LoadOfficial();
        var parsnip=core.InitialMaterials.Create(SpeciesId("parsnip"));
        var parent=new ReproductionParent("parsnip-plant",parsnip);
        var sexual=core.Query.SimulateReproduction(
            Owner+".reproduction.crop.parsnip",parent,parent,new Random(1));
        Assert.Equal(ReproductionStatus.Formed,sexual.Status);
        Assert.NotNull(sexual.Offspring);
        Assert.Empty(core.Query.Validate(sexual.Offspring!));
        Assert.Equal(2,sexual.Offspring!.Material.Ploidy);
        Assert.True(core.Query.AssessDevelopment(sexual.Offspring).Viable);

        var grape=core.InitialMaterials.Create(BaseOfficialContent.GrapeSpeciesId);
        var grapeParent=new ReproductionParent("grape-plant",grape);
        var ploidies=new HashSet<int>();
        for(int seed=0;seed<16;seed++)
        {
            var outcome=core.Query.SimulateReproduction(
                Owner+".reproduction.crop.grape",grapeParent,grapeParent,new Random(seed));
            Assert.Equal(ReproductionStatus.Formed,outcome.Status);
            Assert.NotNull(outcome.Offspring);
            Assert.Empty(core.Query.Validate(outcome.Offspring!));
            Assert.InRange(outcome.Offspring!.Material.Ploidy,2,4);
            Assert.True(core.Query.AssessDevelopment(outcome.Offspring).Viable);
            ploidies.Add(outcome.Offspring.Material.Ploidy);
        }
        Assert.True(ploidies.Count>=2);

        foreach(var (slug,record) in new[]
                {
                    ("parsnip",parsnip),(BaseOfficialContent.StrawberrySpeciesId.Split('.').Last(),core.InitialMaterials.Create(BaseOfficialContent.StrawberrySpeciesId)),
                    ("grape",grape)
                })
        {
            var clone=core.Query.SimulateReproduction(
                Owner+".reproduction.crop."+slug+".clone",new ReproductionParent(slug+"-plant",record),null,new Random(1));
            Assert.Equal(ReproductionStatus.Formed,clone.Status);
            Assert.NotNull(clone.Offspring);
            Assert.Equal(record.Material.Ploidy,clone.Offspring!.Material.Ploidy);
            Assert.True(SameGenes(record.Material.Genes,clone.Offspring.Material.Genes));
        }
    }

    [Fact]
    public void ContentRevisionFreezeFingerprintAndFrozenDefinitionsRemainStable()
    {
        var originalJson=OfficialJson();
        var changedJson=originalJson.Replace("\"NumericValue\": 1.12","\"NumericValue\": 1.13",StringComparison.Ordinal);
        Assert.NotEqual(originalJson,changedJson);
        var originalLoad=ContentPackLoader.Load(new[]{new ContentPackSource(Owner,originalJson)});
        var changedLoad=ContentPackLoader.Load(new[]{new ContentPackSource(Owner,changedJson)});
        Assert.Empty(originalLoad.Errors);
        Assert.Empty(changedLoad.Errors);
        Assert.NotEqual(originalLoad.ContentRevision,changedLoad.ContentRevision);
        Assert.True(HostEffectContracts.Register(originalLoad.Core!));
        Assert.True(HostEffectContracts.Register(changedLoad.Core!));
        originalLoad.Core!.FreezeRules();
        changedLoad.Core!.FreezeRules();
        Assert.NotEqual(originalLoad.Core.EffectiveRuleFingerprint,changedLoad.Core.EffectiveRuleFingerprint);

        var (core,catalog)=LoadOfficial();
        var before=catalog.EffectiveRuleFingerprint;
        Assert.False(core.Bindings.Register(new("stardew","(O)9998",MaterialRoles.Seed,SpeciesId("parsnip"))));
        Assert.False(core.Phenotypes.Register(new("StardewGenetics.Base.effect.late",EffectAggregation.Priority)));
        Assert.False(core.Mutations.Register(new("StardewGenetics.Base.mutation.late",new SchemaReference(StandardSchema,1),
            MaturityTrigger,"GrowthRate","a","A",0.1,Array.Empty<AlleleCondition>())));
        Assert.Equal(before,core.Query.GetCatalog().EffectiveRuleFingerprint);
        Assert.Equal(before,core.Query.Capabilities.EffectiveRuleFingerprint);
    }

    [Fact]
    public void OfficialContentCoexistsWithThirdPartyContentAndDoesNotLeakIntoEmptyRuntime()
    {
        var sources=new[]
        {
            new ContentPackSource(Owner,OfficialJson()),
            new ContentPackSource("Example.ThirdParty",ThirdPartyPackJson())
        };
        var loaded=ContentPackLoader.Load(sources);
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        Assert.True(HostEffectContracts.Register(core));
        core.FreezeRules();
        var catalog=core.Query.GetCatalog();
        Assert.Contains(catalog.Species,species=>species.Id==SpeciesId("parsnip"));
        Assert.Contains(catalog.Species,species=>species.Id=="Example.ThirdParty.plant");
        Assert.Equal("Example.ThirdParty.plant",
            core.Bindings.Find("stardew","(O)9991",MaterialRoles.Seed)?.SpeciesId);
        Assert.Equal(SpeciesId("parsnip"),
            core.Bindings.Find("stardew","(O)472",MaterialRoles.Seed)?.SpeciesId);

        var thirdOnly=ContentPackLoader.Load(new[]{new ContentPackSource("Example.ThirdParty",ThirdPartyPackJson())});
        Assert.Empty(thirdOnly.Errors);
        Assert.True(HostEffectContracts.Register(thirdOnly.Core!));
        thirdOnly.Core!.FreezeRules();
        var thirdCatalog=thirdOnly.Core.Query.GetCatalog();
        Assert.DoesNotContain(thirdCatalog.Species,species=>species.Id.StartsWith(Owner+".species.",StringComparison.Ordinal));
        Assert.Empty(thirdCatalog.Bindings.Where(binding=>binding.SpeciesId.StartsWith(Owner+".species.",StringComparison.Ordinal)));

        var empty=new GeneticsCore();
        empty.FreezeRules();
        Assert.Empty(empty.Query.GetCatalog().Species);
        Assert.Empty(empty.Query.GetCatalog().Bindings);
    }
}
