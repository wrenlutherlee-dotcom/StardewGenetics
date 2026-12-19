using System.Collections.ObjectModel;
using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>B8.4 官方内容、来源映射与平衡专项校验；官方平衡目标仅在 Base 测试中约束，不硬编码为 Core 通用限制。</summary>
public sealed class B84OfficialContentTests
{
    private const string Owner="StardewGenetics.Base";
    private const string StdSchema=Owner+".schema.crop.standard.v1";
    private const string GrowthEffect="StardewGenetics.Host.effect.growth_speed";
    private const string FlowerEffect="StardewGenetics.Host.effect.flower_color";
    private const string YieldEffect=Owner+".effect.yield_bonus";
    private const string MarketEffect=Owner+".effect.market_value_multiplier";
    private const string RegrowthEffect=Owner+".effect.regrowth_speed";
    private const string ProcessingEffect=Owner+".effect.processing_bonus";
    private const string SweetnessEffect=Owner+".effect.sweetness";

    private static string SpeciesId(string slug)=>BaseOfficialContent.SpeciesIdFor(slug);
    private static string WildId(string slug)=>BaseOfficialContent.WildSpeciesIdFor(slug);
    private static string Population(string slug,string suffix)=>BaseOfficialContent.CropPopulationIdFor(slug,suffix);
    private static string WildPopulation(string slug)=>BaseOfficialContent.WildPopulationIdFor(slug);

    private static double? OptionalNumeric(GeneticsCore core,GeneticRecord record,string effectId)=>
        core.Query.EvaluatePhenotype(record).SingleOrDefault(effect=>effect.EffectId==effectId)?.NumericValue;

    private static double Numeric(GeneticsCore core,GeneticRecord record,string effectId)=>
        OptionalNumeric(core,record,effectId)??throw new InvalidOperationException("Missing effect "+effectId);

    private static GeneticRecord WithGenes(GeneticRecord source,params (string Locus,string[] Alleles)[] overrides)
    {
        var genes=source.Material.Genes.ToDictionary(pair=>pair.Key,pair=>(string[])pair.Value.ToArray(),
            StringComparer.Ordinal);
        foreach(var pair in overrides)genes[pair.Locus]=pair.Alleles;
        var readonlyGenes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value),StringComparer.Ordinal));
        return source with {Material=source.Material with {Genes=readonlyGenes}};
    }

    private static bool SameGenes(IReadOnlyDictionary<string,IReadOnlyList<string>> left,
        IReadOnlyDictionary<string,IReadOnlyList<string>> right)=>
        left.Count==right.Count&&left.All(pair=>right.TryGetValue(pair.Key,out var other)&&
            pair.Value.SequenceEqual(other));

    private static Dictionary<string,double> PopulationAlleleFrequencies(SpeciesDefinition species,string populationName)
    {
        var population=species.FounderPopulations!.Single(item=>item.Name==populationName);
        var result=new Dictionary<string,double>(StringComparer.Ordinal);
        foreach(var (locus,entries) in population.AlleleDistribution!)
        {
            double total=entries.Sum(entry=>entry.Weight);
            foreach(var entry in entries)
                result[locus+":"+entry.Allele]=entry.Weight/total;
        }
        if(population.WeightedGenotypes!=null)
        {
            long total=population.WeightedGenotypes.Sum(entry=>entry.Weight);
            foreach(var locus in species.InitialGenes.Keys)
            {
                var counts=new Dictionary<string,long>(StringComparer.Ordinal);
                foreach(var entry in population.WeightedGenotypes)
                {
                    foreach(var allele in entry.Genes[locus])
                        counts[allele]=counts.GetValueOrDefault(allele)+entry.Weight;
                }
                long copies=total*species.InitialPloidy;
                foreach(var pair in counts)result[locus+":"+pair.Key]=pair.Value/(double)copies;
            }
        }
        return result;
    }

    [Fact]
    public void OfficialCoverageIdentifiersBindingsAndLocalizationAreCompleteAndUnique()
    {
        var (_,catalog)=B2TestSupport.LoadOfficial();
        Assert.Null(BaseOfficialContent.ValidateCatalog(catalog));
        Assert.Equal(60,catalog.Species.Count);
        Assert.Equal(46,BaseOfficialContent.SpeciesSlugs.Length);
        Assert.Equal(14,BaseOfficialContent.WildSpeciesSlugs.Length);
        Assert.Equal(3,catalog.Schemas.Count);
        Assert.Equal(16,catalog.Effects.Count(effect=>effect.Id.StartsWith(Owner+".effect.",StringComparison.Ordinal)));
        Assert.Equal(catalog.Species.Count,BaseOfficialContent.AllSpeciesSlugs.Length);

        var speciesIds=catalog.Species.Select(species=>species.Id).ToArray();
        Assert.Equal(speciesIds.Length,speciesIds.Distinct(StringComparer.Ordinal).Count());
        var bindingKeys=catalog.Bindings
            .Select(binding=>(binding.AdapterId,binding.ObjectId,binding.Role))
            .ToArray();
        Assert.Equal(bindingKeys.Length,bindingKeys.Distinct().Count());
        Assert.All(catalog.Bindings,binding=>
        {
            Assert.Equal("stardew",binding.AdapterId);
            Assert.Contains(binding.SpeciesId,catalog.Species.Select(species=>species.Id));
        });
        Assert.Equal(381,catalog.Bindings.Count);

        var wildItemIds=new Dictionary<string,string>(StringComparer.Ordinal)
        {
            ["wild_horseradish"]="(O)16",["daffodil"]="(O)18",["leek"]="(O)20",["dandelion"]="(O)22",
            ["fiddlehead_fern"]="(O)259",["holly"]="(O)283",["spice_berry"]="(O)396",["sweet_pea"]="(O)402",
            ["wild_plum"]="(O)406",["hazelnut"]="(O)408",["blackberry"]="(O)410",
            ["crystal_fruit"]="(O)414",["crocus"]="(O)418",["coconut"]="(O)88"
        };
        foreach(var (slug,itemId) in wildItemIds)
        {
            var id=WildId(slug);
            var bindings=catalog.Bindings.Where(binding=>binding.SpeciesId==id).ToArray();
            var binding=Assert.Single(bindings);
            Assert.Equal(itemId,binding.ObjectId);
            Assert.Equal(MaterialRoles.Item,binding.Role);
            Assert.Null(binding.CarrierDefinitionId);
            Assert.DoesNotContain(catalog.ReproductionRules,rule=>
                rule.SpeciesId==id&&rule.Mode!=ReproductionMode.Clonal);
            var capability=Assert.Single(catalog.InheritanceCapabilities,item=>item.SpeciesId==id);
            Assert.Equal(new[]{MaterialRoles.Item},capability.ExtractionSourceRoles.ToArray());
            Assert.Empty(capability.EditableRoles);
        }
        // 暂缓/排除原版物品不得进入官方映射：四季野种/混合种/真菌/鱼贝类/海产采集/果树树苗/春葱姜/冬根雪山药/洞穴胡萝卜。
        var excludedItems=new HashSet<string>(StringComparer.Ordinal)
        {
            "(O)495","(O)496","(O)497","(O)498","(O)770","(O)257","(O)281","(O)404","(O)420","(O)422","(O)851",
            "(O)372","(O)718","(O)719","(O)723","(O)392","(O)393","(O)394","(O)397",
            "(O)399","(O)829","(O)412","(O)416","(O)78","(O)628","(O)629","(O)630","(O)631","(O)632","(O)633",
            "(O)69","(O)835","(O)309","(O)310","(O)311","(O)292","(O)891","(O)MysticTreeSeed"
        };
        Assert.DoesNotContain(catalog.Bindings,binding=>excludedItems.Contains(binding.ObjectId));

        // 原版 46 常规作物仍具备完整种子/植株/收获物/物品/实验植株映射；野生物种仅物品映射。
        foreach(var slug in BaseOfficialContent.SpeciesSlugs)
        {
            string id=SpeciesId(slug);
            var roles=catalog.Bindings.Where(binding=>binding.SpeciesId==id)
                .Select(binding=>binding.Role).ToHashSet(StringComparer.Ordinal);
            Assert.Contains(MaterialRoles.Seed,roles);
            Assert.Contains(MaterialRoles.Plant,roles);
            Assert.Contains(MaterialRoles.Harvest,roles);
            Assert.Contains(MaterialRoles.Item,roles);
            Assert.Contains(BaseOfficialContent.SeedlingRole,roles);
        }

        var english=B2TestSupport.FileTranslator("default.json");
        var chinese=B2TestSupport.FileTranslator("zh.json");
        foreach(var slug in BaseOfficialContent.WildSpeciesSlugs)
        {
            string key="species."+WildId(slug);
            string? en=english(key),zh=chinese(key);
            Assert.False(string.IsNullOrWhiteSpace(en),key);
            Assert.False(string.IsNullOrWhiteSpace(zh),key);
            Assert.NotEqual(key,en);
            Assert.NotEqual(key,zh);
            Assert.NotEqual(en,zh);
        }
    }

    [Fact]
    public void GeneticStructuresDefaultAndNamedPopulationsAreValidAndSampleable()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var schemaById=catalog.Schemas.ToDictionary(schema=>schema.Identity.Id);
        var sampledPopulations=0;
        foreach(var species in catalog.Species)
        {
            bool wild=species.Id.StartsWith(Owner+".species.wild.",StringComparison.Ordinal);
            Assert.True(schemaById.TryGetValue(species.Schema.Id,out var schema));
            var loci=schema!.Loci.ToDictionary(locus=>locus.Id,StringComparer.Ordinal);
            Assert.True(species.InitialGenes.Count>=3);
            Assert.True(species.InitialGenes.Count<=(wild?8:species.Id==BaseOfficialContent.StrawberrySpeciesId||
                species.Id==BaseOfficialContent.GrapeSpeciesId?20:8));
            Assert.Equal(wild?2:species.Id==BaseOfficialContent.StrawberrySpeciesId?4:
                species.Id==BaseOfficialContent.GrapeSpeciesId?3:2,species.InitialPloidy);
            var template=core.InitialMaterials.Create(species.Id);
            Assert.Empty(core.Query.Validate(template));
            Assert.True(core.Query.AssessDevelopment(template).Viable,species.Id);
            Assert.True(core.Query.AssessDevelopment(template).Fertile,species.Id);
            Assert.NotEmpty(species.InitialPopulation);
            Assert.Equal(100,species.InitialPopulation.Sum(entry=>entry.Weight));
            Assert.Contains(species.InitialPopulation,entry=>SameGenes(entry.Genes,species.InitialGenes));
            foreach(var entry in species.InitialPopulation)
            {
                Assert.True(entry.Weight>0);
                Assert.Equal(species.InitialGenes.Keys.OrderBy(key=>key,StringComparer.Ordinal),
                    entry.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal));
                foreach(var (locusId,copies) in entry.Genes)
                {
                    Assert.Equal(species.InitialPloidy,copies.Count);
                    Assert.All(copies,allele=>Assert.Contains(loci[locusId].Alleles,spec=>spec.Id==allele));
                }
            }
            // 默认群体与全部命名群体通过生产 Core 抽样并保持结构/发育合法。
            var defaultSamples=new HashSet<string>(StringComparer.Ordinal);
            for(int seed=0;seed<24;seed++)
            {
                var record=core.InitialMaterials.Select(species.Id,new Random(seed))
                    ??throw new InvalidOperationException("Default founder missing for "+species.Id);
                Assert.Empty(core.Query.Validate(record));
                Assert.True(core.Query.AssessDevelopment(record).Viable,species.Id);
                Assert.Equal(species.InitialGenes.Keys.OrderBy(key=>key,StringComparer.Ordinal),
                    record.Material.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal));
                Assert.All(record.Material.Genes.Values,copies=>Assert.Equal(species.InitialPloidy,copies.Count));
                defaultSamples.Add(string.Join("|",record.Material.Genes.Select(pair=>
                    pair.Key+":"+string.Join(",",pair.Value))));
            }
            Assert.True(defaultSamples.Count>1,species.Id);
            foreach(var population in species.FounderPopulations??Array.Empty<FounderPopulationDefinition>())
            {
                Assert.StartsWith(Owner+".population.",population.Name,StringComparison.Ordinal);
                Assert.True(population.WeightedGenotypes!=null^population.AlleleDistribution!=null,population.Name);
                if(population.AlleleDistribution!=null)
                {
                    Assert.NotEmpty(population.AlleleDistribution);
                    foreach(var (locusId,entries) in population.AlleleDistribution)
                    {
                        Assert.Contains(locusId,species.InitialGenes.Keys);
                        Assert.NotEmpty(entries);
                        Assert.All(entries,entry=>Assert.True(entry.Weight>0));
                        Assert.All(entries,entry=>Assert.Contains(loci[locusId].Alleles,spec=>spec.Id==entry.Allele));
                    }
                }
                if(population.WeightedGenotypes!=null)
                {
                    Assert.NotEmpty(population.WeightedGenotypes);
                    foreach(var entry in population.WeightedGenotypes)
                    {
                        Assert.True(entry.Weight>0);
                        Assert.Equal(species.InitialGenes.Keys.OrderBy(key=>key,StringComparer.Ordinal),
                            entry.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal));
                        foreach(var (locusId,copies) in entry.Genes)
                        {
                            Assert.Equal(species.InitialPloidy,copies.Count);
                            Assert.All(copies,allele=>Assert.Contains(loci[locusId].Alleles,spec=>spec.Id==allele));
                        }
                    }
                }
                for(int seed=0;seed<16;seed++)
                {
                    var selected=core.InitialMaterials.Select(species.Id,new Random(seed),null,population.Name)
                        ??throw new InvalidOperationException("Named population missing: "+population.Name);
                    Assert.Empty(core.Query.Validate(selected));
                    Assert.True(core.Query.AssessDevelopment(selected).Viable,population.Name);
                    Assert.Equal(species.InitialGenes.Keys.OrderBy(key=>key,StringComparer.Ordinal),
                        selected.Material.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal));
                    Assert.All(selected.Material.Genes.Values,copies=>Assert.Equal(species.InitialPloidy,copies.Count));
                    if(population.WeightedGenotypes!=null)
                        Assert.Contains(population.WeightedGenotypes,entry=>SameGenes(entry.Genes,selected.Material.Genes));
                }
                sampledPopulations++;
            }
        }
        Assert.Equal(52,sampledPopulations);
        // 全部官方命名群体均有合法结构与物种一致性；除既有遗留 strawberry.wild 外均被官方来源映射引用。
        var mappings=BaseFounderSourceContent.LoadAsset(B2TestSupport.BaseDirectory())[Owner].FounderSourceMappings!;
        var mappedPopulations=mappings.Select(mapping=>mapping.Population).ToHashSet(StringComparer.Ordinal);
        foreach(var species in catalog.Species)
            foreach(var population in species.FounderPopulations??Array.Empty<FounderPopulationDefinition>())
                if(population.Name!=BaseOfficialContent.StrawberryWildPopulationId)
                    Assert.Contains(population.Name,mappedPopulations);
    }

    [Fact]
    public void RareAllelesStayRestrictedAndReachableThroughOfficialSourcesAndMutations()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var strawberry=catalog.Species.Single(species=>species.Id==BaseOfficialContent.StrawberrySpeciesId);
        var grape=catalog.Species.Single(species=>species.Id==BaseOfficialContent.GrapeSpeciesId);
        Assert.DoesNotContain(strawberry.InitialPopulation,entry=>
            entry.Genes["Sweetness"].Contains("Sx",StringComparer.Ordinal));
        Assert.DoesNotContain(grape.InitialPopulation,entry=>
            entry.Genes["Aroma"].Contains("Mu",StringComparer.Ordinal));
        Assert.Contains(strawberry.FounderPopulations!,population=>
            population.Name==BaseOfficialContent.StrawberrySpecialPopulationId);
        Assert.Contains(grape.FounderPopulations!,population=>
            population.Name==BaseOfficialContent.GrapeMuscatPopulationId);
        var strawberrySpecial=PopulationAlleleFrequencies(strawberry,
            BaseOfficialContent.StrawberrySpecialPopulationId);
        var grapeMuscat=PopulationAlleleFrequencies(grape,BaseOfficialContent.GrapeMuscatPopulationId);
        Assert.InRange(strawberrySpecial["Sweetness:Sx"],0.005,0.03);
        Assert.InRange(grapeMuscat["Aroma:Mu"],0.005,0.03);
        // Sx/Mu 仅限对应特色命名群体、初始群体与既有突变路径；其他命名群体不得携带。
        foreach(var population in strawberry.FounderPopulations!)
        {
            if(population.Name==BaseOfficialContent.StrawberrySpecialPopulationId)continue;
            var frequencies=PopulationAlleleFrequencies(strawberry,population.Name);
            Assert.False(frequencies.ContainsKey("Sweetness:Sx"),population.Name);
        }
        foreach(var population in grape.FounderPopulations!)
        {
            if(population.Name==BaseOfficialContent.GrapeMuscatPopulationId)continue;
            var frequencies=PopulationAlleleFrequencies(grape,population.Name);
            Assert.False(frequencies.ContainsKey("Aroma:Mu"),population.Name);
        }
        Assert.Contains(catalog.Mutations,rule=>rule.LocusId=="Sweetness"&&rule.From=="Sw"&&rule.To=="Sx");
        Assert.Contains(catalog.Mutations,rule=>rule.LocusId=="Aroma"&&rule.From=="Ar"&&rule.To=="Mu");

        // 实际可达：从映射到真实来源的特色群体抽样可获得稀有等位基因。
        var rng=new Random(20261219);
        bool foundSx=false;
        for(int i=0;i<1200&&!foundSx;i++)
        {
            var record=core.InitialMaterials.Select(strawberry.Id,rng,null,
                BaseOfficialContent.StrawberrySpecialPopulationId)!;
            foundSx=record.Material.Genes["Sweetness"].Contains("Sx",StringComparer.Ordinal);
        }
        Assert.True(foundSx);
        bool foundMu=false;
        for(int i=0;i<1200&&!foundMu;i++)
        {
            var record=core.InitialMaterials.Select(grape.Id,rng,null,
                BaseOfficialContent.GrapeMuscatPopulationId)!;
            foundMu=record.Material.Genes["Aroma"].Contains("Mu",StringComparer.Ordinal);
        }
        Assert.True(foundMu);

        // 默认群体等位基因频率分布符合常见/普通/不常见梯度，且稳定位点保持多态。
        var parsnip=catalog.Species.Single(species=>species.Id==SpeciesId("parsnip"));
        long totalWeight=parsnip.InitialPopulation.Sum(entry=>entry.Weight);
        double growthA=parsnip.InitialPopulation.Sum(entry=>entry.Weight*
            entry.Genes["GrowthRate"].Count(allele=>allele=="A"))/(double)(totalWeight*2);
        double stabilityS=parsnip.InitialPopulation.Sum(entry=>entry.Weight*
            entry.Genes["Stability"].Count(allele=>allele=="S"))/(double)(totalWeight*2);
        Assert.InRange(growthA,0.05,0.20);
        Assert.InRange(stabilityS,0.35,0.70);
    }

    [Fact]
    public void OfficialFounderSourceMappingsResolveExactGenericAndDefaultForSupportedChannels()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var official=BaseFounderSourceContent.LoadAsset(B2TestSupport.BaseDirectory());
        var pack=Assert.Single(official).Value;
        var validation=FounderSourceContentValidator.Validate(official,catalog);
        Assert.True(validation.IsTrusted);
        Assert.Empty(validation.Diagnostics);
        var table=Assert.IsType<FounderSourceMappingTable>(validation.Table);
        Assert.Equal(51,table.Count);
        Assert.Equal(51,pack.FounderSourceMappings!.Count);
        Assert.All(pack.FounderSourceMappings!,mapping=>
        {
            Assert.True(mapping.SourceType is "stardew.shop" or "stardew.wild",mapping.SourceType);
            Assert.Contains(catalog.Species,species=>species.Id==mapping.Species);
            var species=catalog.Species.Single(item=>item.Id==mapping.Species);
            Assert.Contains(species.FounderPopulations??Array.Empty<FounderPopulationDefinition>(),
                population=>population.Name==mapping.Population);
        });

        HostFounderSourceResolution Resolve(string species,string type,string? id)=>
            table.Resolve(species,type,id);
        // 精确优先于通用；通用命中不改变物种隔离；无匹配默认。
        Assert.Equal(BaseOfficialContent.GrapeEfficiencyPopulationId,
            Resolve(SpeciesId("grape"),"stardew.shop","Joja").Population);
        Assert.Equal(BaseOfficialContent.GrapeCommercialPopulationId,
            Resolve(SpeciesId("grape"),"stardew.shop","SeedShop").Population);
        Assert.Equal(BaseOfficialContent.CropPopulationIdFor("wheat","commercial"),
            Resolve(SpeciesId("wheat"),"stardew.shop","SomeOtherGoldShop").Population);
        Assert.Equal(BaseOfficialContent.ParsnipHeirloomPopulationId,
            Resolve(SpeciesId("parsnip"),"stardew.shop","SeedShop").Population);
        Assert.Equal(BaseOfficialContent.ParsnipWildPopulationId,
            Resolve(SpeciesId("parsnip"),"stardew.shop","Festival_NightMarket_MagicBoat_Day1").Population);
        Assert.Equal(HostFounderSourceResolutionStatus.Default,
            Resolve(SpeciesId("parsnip"),"stardew.shop","Joja").Status);
        Assert.Equal(BaseOfficialContent.SweetGemBerryRarePopulationId,
            Resolve(SpeciesId("sweet_gem_berry"),"stardew.shop","Traveler").Population);
        Assert.Equal(BaseOfficialContent.CoffeeBeanRarePopulationId,
            Resolve(SpeciesId("coffee_bean"),"stardew.shop","Traveler").Population);
        Assert.Equal(BaseOfficialContent.CropPopulationIdFor("starfruit","desert"),
            Resolve(SpeciesId("starfruit"),"stardew.shop","Sandy").Population);
        Assert.Equal(BaseOfficialContent.CropPopulationIdFor("rhubarb","desert"),
            Resolve(SpeciesId("rhubarb"),"stardew.shop","Sandy").Population);
        Assert.Equal(BaseOfficialContent.CropPopulationIdFor("beet","desert"),
            Resolve(SpeciesId("beet"),"stardew.shop","Sandy").Population);
        Assert.Equal(BaseOfficialContent.CactusFruitDesertPopulationId,
            Resolve(SpeciesId("cactus_fruit"),"stardew.shop","Sandy").Population);
        Assert.Equal(BaseOfficialContent.StrawberrySpecialPopulationId,
            Resolve(SpeciesId("strawberry"),"stardew.shop","Festival_EggFestival_Pierre").Population);
        Assert.Equal(BaseOfficialContent.GrapeMuscatPopulationId,
            Resolve(SpeciesId("grape"),"stardew.shop","Festival_NightMarket_MagicBoat_Day3").Population);
        Assert.Equal(BaseOfficialContent.CactusFruitWildPopulationId,
            Resolve(SpeciesId("cactus_fruit"),"stardew.wild","Desert").Population);
        Assert.Equal(BaseOfficialContent.GrapeWildPopulationId,
            Resolve(SpeciesId("grape"),"stardew.wild","Backwoods").Population);
        Assert.Equal(WildPopulation("wild_horseradish"),
            Resolve(WildId("wild_horseradish"),"stardew.wild","Forest").Population);
        Assert.Equal(WildPopulation("wild_plum"),
            Resolve(WildId("wild_plum"),"stardew.wild","UnknownPermanentLocation").Population);
        Assert.Equal(HostFounderSourceResolutionStatus.Default,
            Resolve(SpeciesId("parsnip"),"stardew.quest","OrderA").Status);
        Assert.Equal(HostFounderSourceResolutionStatus.Default,
            Resolve(SpeciesId("parsnip"),"stardew.mail","MailA").Status);
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            Resolve(SpeciesId("parsnip"),"stardew.shop"," SeedShop ").Status);
        Assert.DoesNotContain(table.Entries,entry=>entry.SourceType is "stardew.quest" or "stardew.mail");

        // 来源标识与真实原版商店/地面采集数据一致（本地 1.6.15 Data/Shops、Data/Locations 只读调查结果）。
        var supportedShopSeedIds=new Dictionary<string,Dictionary<string,string>>(StringComparer.Ordinal)
        {
            ["SeedShop"]=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["parsnip"]="(O)472",["green_bean"]="(O)473",["cauliflower"]="(O)474",["potato"]="(O)475",
                ["garlic"]="(O)476",["rice"]="(O)273",["kale"]="(O)477",["melon"]="(O)479",
                ["tomato"]="(O)480",["blueberry"]="(O)481",["hot_pepper"]="(O)482",["wheat"]="(O)483",
                ["radish"]="(O)484",["red_cabbage"]="(O)485",["poppy"]="(O)453",["summer_spangle"]="(O)455",
                ["hops"]="(O)302",["corn"]="(O)487",["sunflower"]="(O)431",["pumpkin"]="(O)490",
                ["eggplant"]="(O)488",["bok_choy"]="(O)491",["yam"]="(O)492",["cranberry"]="(O)493",
                ["wheat_fall"]="(O)483",["tulip"]="(O)427",["blue_jazz"]="(O)429",["fairy_rose"]="(O)425",
                ["amaranth"]="(O)299",["grape"]="(O)301",["artichoke"]="(O)489"
            },
            ["Joja"]=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["parsnip"]="(O)472",["green_bean"]="(O)473",["cauliflower"]="(O)474",["potato"]="(O)475",
                ["tulip"]="(O)427",["blue_jazz"]="(O)429",["kale"]="(O)477",["tomato"]="(O)480",
                ["hot_pepper"]="(O)482",["wheat"]="(O)483",["radish"]="(O)484",["melon"]="(O)479",
                ["hops"]="(O)302",["poppy"]="(O)453",["summer_spangle"]="(O)455",["sunflower"]="(O)431",
                ["corn"]="(O)487",["eggplant"]="(O)488",["pumpkin"]="(O)490",["amaranth"]="(O)299",
                ["grape"]="(O)301",["yam"]="(O)492",["bok_choy"]="(O)491",["cranberry"]="(O)493",
                ["fairy_rose"]="(O)425"
            },
            ["Traveler"]=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["sweet_gem_berry"]="(O)347",["coffee_bean"]="(O)433",["red_cabbage"]="(O)485"
            },
            ["Sandy"]=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["cactus_fruit"]="(O)802",["rhubarb"]="(O)478",["starfruit"]="(O)486",["beet"]="(O)494"
            },
            ["Festival_EggFestival_Pierre"]=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["strawberry"]="(O)745"
            },
            ["Festival_NightMarket_MagicBoat_Day1"]=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["parsnip"]="(O)472",["green_bean"]="(O)473",["cauliflower"]="(O)474",["potato"]="(O)475",
                ["tulip"]="(O)427",["kale"]="(O)477",["blue_jazz"]="(O)429",["garlic"]="(O)476"
            },
            ["Festival_NightMarket_MagicBoat_Day2"]=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["melon"]="(O)479",["tomato"]="(O)480",["blueberry"]="(O)481",["hot_pepper"]="(O)482",
                ["wheat"]="(O)483",["radish"]="(O)484",["poppy"]="(O)453",["summer_spangle"]="(O)455",
                ["hops"]="(O)302",["corn"]="(O)487",["sunflower"]="(O)431",["red_cabbage"]="(O)485"
            },
            ["Festival_NightMarket_MagicBoat_Day3"]=new Dictionary<string,string>(StringComparer.Ordinal)
            {
                ["corn"]="(O)487",["eggplant"]="(O)488",["pumpkin"]="(O)490",["bok_choy"]="(O)491",
                ["yam"]="(O)492",["cranberry"]="(O)493",["wheat"]="(O)483",["fairy_rose"]="(O)425",
                ["amaranth"]="(O)299",["grape"]="(O)301",["sunflower"]="(O)431",["artichoke"]="(O)489"
            }
        };
        var seedItemBySlug=catalog.Bindings
            .Where(binding=>binding.Role==MaterialRoles.Seed&&!binding.ObjectId.Contains("Seedling",StringComparison.Ordinal))
            .GroupBy(binding=>binding.SpeciesId).ToDictionary(group=>group.Key,group=>group.First().ObjectId);
        foreach(var entry in table.Entries.Where(entry=>entry.SourceType=="stardew.shop"&&entry.SourceId!=null))
        {
            Assert.True(supportedShopSeedIds.TryGetValue(entry.SourceId!,out var sold),entry.SourceId);
            string slug=entry.SpeciesId.Split('.').Last();
            Assert.True(sold!.TryGetValue(slug,out var itemId),entry.SpeciesId+"@"+entry.SourceId);
            Assert.Equal(itemId,seedItemBySlug[entry.SpeciesId]);
        }
        // 未配置来源的官方物种/商店走默认；姜岛商人/浣熊等交易物商店与特殊订单/邮件不虚构映射。
        Assert.DoesNotContain(table.Entries,entry=>entry.SourceId is "IslandTrade" or "Raccoon" or "DesertFestival_Maru");
        var wildGroundItems=new HashSet<string>(StringComparer.Ordinal)
        {
            "(O)16","(O)18","(O)20","(O)22","(O)88","(O)90","(O)259","(O)283","(O)396","(O)398",
            "(O)402","(O)406","(O)408","(O)410","(O)414","(O)418"
        };
        foreach(var entry in table.Entries.Where(entry=>entry.SourceType=="stardew.wild"))
        {
            var items=catalog.Bindings.Where(item=>item.SpeciesId==entry.SpeciesId&&item.Role==MaterialRoles.Item)
                .Select(item=>item.ObjectId).ToArray();
            if(entry.SpeciesId.StartsWith(Owner+".species.wild.",StringComparison.Ordinal))
            {
                var binding=Assert.Single(items);
                Assert.Contains(binding,wildGroundItems);
            }
            else
            {
                Assert.Contains(items,item=>wildGroundItems.Contains(item));
            }
        }
    }

    [Fact]
    public void PhenotypeBoundsAndBalanceTargetsReachReferenceCeilingsWithIntegerDayBoundaries()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var effectsById=catalog.Effects.ToDictionary(effect=>effect.Id,StringComparer.Ordinal);
        Assert.Equal(18,effectsById.Count); // 16 Base + 2 Host
        Assert.DoesNotContain(effectsById.Keys,key=>key.Contains("quality",StringComparison.OrdinalIgnoreCase)||
            key.Contains("size",StringComparison.OrdinalIgnoreCase)||key.Contains("yield_potential",StringComparison.OrdinalIgnoreCase));
        foreach(var trait in catalog.Traits)
        {
            Assert.True(effectsById.ContainsKey(trait.EffectId),trait.Id);
            var contract=effectsById[trait.EffectId];
            if(contract.Aggregation==EffectAggregation.DiscreteSet)
            {
                Assert.False(string.IsNullOrWhiteSpace(trait.DiscreteValue),trait.Id);
            }
            else
            {
                Assert.NotNull(trait.NumericValue);
                if(contract.Minimum is double min)Assert.True(trait.NumericValue>=min,trait.Id);
                if(contract.Maximum is double max)Assert.True(trait.NumericValue<=max,trait.Id);
            }
        }
        foreach(var dosage in catalog.DosageTraits)
        {
            Assert.True(effectsById.ContainsKey(dosage.EffectId),dosage.Id);
            var contract=effectsById[dosage.EffectId];
            if(dosage.Minimum is double min&&contract.Minimum is double contractMin)Assert.True(min>=contractMin);
            if(dosage.Maximum is double max&&contract.Maximum is double contractMax)Assert.True(max<=contractMax);
        }

        // 标准二倍体：杂合为普通/优良过渡，纯合达到官方优良/极限参考。
        var parsnip=core.InitialMaterials.Create(SpeciesId("parsnip"));
        var standard=WithGenes(parsnip,("GrowthRate",new[]{"A","A"}),("RegrowthRate",new[]{"R","R"}),
            ("Yield",new[]{"B","B"}),("MarketValue",new[]{"V","V"}),("Processing",new[]{"P","P"}));
        Assert.Equal(1.45,Numeric(core,standard,GrowthEffect),6);
        Assert.Equal(1.45,Numeric(core,standard,RegrowthEffect),6);
        Assert.Equal(0.40,Numeric(core,standard,YieldEffect),6);
        Assert.Equal(1.35,Numeric(core,standard,MarketEffect),6);
        Assert.Equal(0.25,Numeric(core,standard,ProcessingEffect),6);
        var hetero=WithGenes(parsnip,("GrowthRate",new[]{"A","a"}),("Yield",new[]{"B","b"}),
            ("MarketValue",new[]{"V","v"}));
        Assert.Equal(1.12,Numeric(core,hetero,GrowthEffect),6);
        Assert.Equal(0.10,Numeric(core,hetero,YieldEffect),6);
        Assert.Equal(1.10,Numeric(core,hetero,MarketEffect),6);
        // 感官上限 0.9（纯合）与 0.6（杂合）。
        var sweetHetero=WithGenes(parsnip,("Sweetness",new[]{"Sw","sw"}));
        var sweetHomo=WithGenes(parsnip,("Sweetness",new[]{"Sw","Sw"}));
        Assert.Equal(0.60,Numeric(core,sweetHetero,SweetnessEffect),6);
        Assert.Equal(0.90,Numeric(core,sweetHomo,SweetnessEffect),6);

        // 进阶多倍体：四倍体草莓可达 50% 生长周期与 200% 产量；三倍体葡萄可达 200% 产量。
        var strawberry=core.InitialMaterials.Create(BaseOfficialContent.StrawberrySpeciesId);
        var strawberryElite=WithGenes(strawberry,("GrowthRate",new[]{"A","A","A","A"}),
            ("Yield",new[]{"B","B","B","B"}),("RegrowthRate",new[]{"R","R","R","R"}),
            ("MarketValue",new[]{"V","V","V","V"}));
        Assert.Equal(2.0,Numeric(core,strawberryElite,GrowthEffect),6);
        Assert.Equal(1.0,Numeric(core,strawberryElite,YieldEffect),6);
        Assert.Equal(1.50,Numeric(core,strawberryElite,RegrowthEffect),6);
        Assert.Equal(1.35,Numeric(core,strawberryElite,MarketEffect),6);
        var strawberryRare=WithGenes(strawberryElite,("Sweetness",new[]{"Sw","Sw","Sw","Sx"}));
        Assert.Equal(1.50,Numeric(core,strawberryRare,MarketEffect),6);
        var grape=core.InitialMaterials.Create(BaseOfficialContent.GrapeSpeciesId);
        var grapeElite=WithGenes(grape,("GrowthRate",new[]{"A","A","A"}),("Yield",new[]{"B","B","B"}),
            ("MarketValue",new[]{"V","V","V"}),("Processing",new[]{"P","P","P"}));
        Assert.Equal(1.75,Numeric(core,grapeElite,GrowthEffect),6);
        Assert.Equal(1.0,Numeric(core,grapeElite,YieldEffect),6);
        Assert.Equal(1.50,Numeric(core,grapeElite,MarketEffect),6);
        Assert.Equal(0.35,Numeric(core,grapeElite,ProcessingEffect),6);
        var grapeMuscatElite=WithGenes(grapeElite,("Aroma",new[]{"Mu","ar","ar"}));
        Assert.Equal(0.40,Numeric(core,grapeMuscatElite,ProcessingEffect),6);

        // 整数生长阶段下限遵循 Core GrowthPhaseProjection：短周期作物受每阶段至少1天限制。
        var parsnipDays=GrowthPhaseProjection.Calculate(new[]{1,1,1,1},1.45)!;
        Assert.Equal(4,parsnipDays.Sum());
        var starfruitDays=GrowthPhaseProjection.Calculate(new[]{2,3,2,3,3},1.45)!;
        Assert.Equal(9,starfruitDays.Sum());
        var strawberryDays=GrowthPhaseProjection.Calculate(new[]{1,1,2,2,2},2.0)!;
        Assert.Equal(5,strawberryDays.Sum());
        Assert.All(parsnipDays,day=>Assert.True(day>=1));
        Assert.All(strawberryDays,day=>Assert.True(day>=1));

        // 官方数值目标仅是 Base 内容校验，不构成 Core 对第三方内容的全局限制。
        var thirdSchema=new SchemaReference("Example.B84.schema",1);
        var thirdPack=new GeneticContentPack
        {
            FormatVersion=1,OwnerId="Example.B84",Version="1.0.0",
            Schemas=new[]{new GenomeSchema(thirdSchema,new[]{new ChromosomeSpec(1,50)},
                new[]{new LocusSpec("Boost",1,10,new[]{new AlleleSpec("X",1),new AlleleSpec("x",0)})})},
            Effects=new[]{new EffectDefinition("Example.B84.effect.custom",EffectAggregation.Priority,0,500)},
            Traits=new[]{new TraitRule("Example.B84.trait.custom",thirdSchema,"Example.B84.effect.custom",
                new[]{new AlleleCondition("Boost","X",1)},0,NumericValue:321.5)},
            Species=new[]{new SpeciesDefinition("Example.B84.species",thirdSchema,2,
                new Dictionary<string,IReadOnlyList<string>>{["Boost"]=new[]{"X","x"}})
            {
                InitialPopulation=new[]{new InitialPopulationEntry(100,
                    new Dictionary<string,IReadOnlyList<string>>{["Boost"]=new[]{"X","x"}})}
            }}
        };
        var thirdLoaded=ContentPackLoader.Load(new[]{
            new ContentPackSource(Owner,B2TestSupport.OfficialJson()),
            new ContentPackSource("Example.B84",B2TestSupport.PackJson(thirdPack))
        });
        Assert.Empty(thirdLoaded.Errors);
        Assert.True(HostEffectContracts.Register(thirdLoaded.Core!));
        thirdLoaded.Core!.FreezeRules();
        var thirdRecord=thirdLoaded.Core.InitialMaterials.Create("Example.B84.species");
        Assert.Equal(321.5,OptionalNumeric(thirdLoaded.Core,thirdRecord,"Example.B84.effect.custom"));
    }

    [Fact]
    public void OfficialSourceMappingsDriveProductionShopWildAndSpecialPlannersWithoutSemanticDrift()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var provider=new FounderSourceContentProvider(
            ()=>BaseFounderSourceContent.LoadAsset(B2TestSupport.BaseDirectory()),
            ()=>core.Query.GetCatalog());
        Assert.True(provider.WarmUp().IsTrusted);
        byte[] secret=Enumerable.Range(1,32).Select(i=>(byte)i).ToArray();
        var baseline=new GeneticInventorySnapshot("stardew.inventory",0,Array.Empty<GeneticInventorySlot>());

        const string saveId="b84-official-planner";
        HostShopSeedPurchasePlan ShopPlan(string shopId,string itemId)
        {
            var store=new InMemoryCoreTransactionStore(core.CreateSave(saveId).Export(0));
            var request=new HostShopSeedPurchaseRequest
            {
                SaveId=saveId,AbsoluteDay=10,Time=new GeneticTime("stardew:"+saveId,100600),
                PlayerContainerId="player:1",PlayerUniqueId=1,TargetSlot=0,
                InventorySlotCount=36,TargetSlotEmpty=true,HostReady=true,HostMainPlayer=true,
                CanPurchaseAllowed=true,ShopId=shopId,QualifiedItemId=itemId,Category=-74,
                ItemStackPerSet=1,RequestedSets=1,MaxStackSize=999,MenuStock=int.MaxValue,
                UnitPrice=20,Money=500,SyncedStockAvailable=true
            };
            var plan=HostShopSeedPurchasePlanner.Prepare(core,store,baseline,
                Array.Empty<ObservedInventorySlot>(),secret,request,_=>true,provider.Resolve);
            Assert.True(plan.Status==HostShopSeedPurchaseStatus.Prepared,$"{shopId} {itemId}: {plan.ErrorCode}");
            Assert.Equal(0L,store.Read().Revision);
            Assert.Empty(store.Export().Receipts);
            Assert.True(CoreSaveCodec.TryDecode(plan.Prepared!.CandidateJson,out var snapshot));
            var restored=core.TryRestoreSave(saveId,snapshot!,out var state)&&state!=null
                ?state.Lifecycle.Find(plan.MaterialId!):null;
            Assert.NotNull(restored);
            Assert.Empty(core.Query.Validate(restored!.Record));
            return plan;
        }
        Assert.Equal(BaseOfficialContent.ParsnipHeirloomPopulationId,ShopPlan("SeedShop","(O)472").Population);
        Assert.Null(ShopPlan("Joja","(O)472").Population);
        Assert.Equal(BaseOfficialContent.CropPopulationIdFor("wheat","commercial"),
            ShopPlan("SeedShop","(O)483").Population);
        Assert.Equal(BaseOfficialContent.CropPopulationIdFor("wheat","efficiency"),
            ShopPlan("Joja","(O)483").Population);
        Assert.Equal(BaseOfficialContent.CropPopulationIdFor("wheat","commercial"),
            ShopPlan("SomeOtherGoldShop","(O)483").Population);
        Assert.Equal(BaseOfficialContent.CropPopulationIdFor("grape","efficiency"),
            ShopPlan("Joja","(O)301").Population);
        Assert.Equal(BaseOfficialContent.GrapeMuscatPopulationId,
            ShopPlan("Festival_NightMarket_MagicBoat_Day3","(O)301").Population);
        Assert.Equal(BaseOfficialContent.StrawberrySpecialPopulationId,
            ShopPlan("Festival_EggFestival_Pierre","(O)745").Population);
        Assert.Equal(BaseOfficialContent.SweetGemBerryRarePopulationId,
            ShopPlan("Traveler","(O)347").Population);
        Assert.Equal(BaseOfficialContent.CoffeeBeanRarePopulationId,
            ShopPlan("Traveler","(O)433").Population);
        Assert.Equal(BaseOfficialContent.CropPopulationIdFor("starfruit","desert"),
            ShopPlan("Sandy","(O)486").Population);
        Assert.Null(ShopPlan("Sandy","(O)472").Population);

        HostStackView WildView(string itemId)=>new(true,"StardewValley.Object",itemId,"Forage",0,null,"",999,
            Array.Empty<KeyValuePair<string,string>>());
        HostWildForagePickupPlan WildPlan(string itemId,string location)
        {
            var store=new InMemoryCoreTransactionStore(core.CreateSave(saveId).Export(0));
            var request=new HostWildForagePickupRequest
            {
                SaveId=saveId,AbsoluteDay=10,Time=new GeneticTime("stardew:"+saveId,100600),
                PlayerContainerId="player:1",PlayerUniqueId=1,InventorySlotCount=1,
                HostReady=true,HostMainPlayer=true,LocationUniqueName=location,TileX=5,TileY=6,
                QualifiedItemId=itemId,ItemView=WildView(itemId),Quality=0,DesiredQuantity=1,
                InventorySlots=new[]{new HostWildForageInventorySlot
                {
                    Address=new("stardew.inventory","player:1","0"),Empty=true,MaterialId=null,Quantity=0,
                    RuntimeStackCompatible=false,MaximumStackSize=999
                }}
            };
            var plan=HostWildForagePickupPlanner.Prepare(core,store,baseline,
                Array.Empty<ObservedInventorySlot>(),secret,request,provider.Resolve);
            Assert.Equal(0L,store.Read().Revision);
            return plan;
        }
        var horseradish=WildPlan("(O)16","Forest");
        Assert.Equal(HostWildForagePickupStatus.Prepared,horseradish.Status);
        Assert.Equal(WildPopulation("wild_horseradish"),horseradish.Population);
        var wildGrape=WildPlan("(O)398","Backwoods");
        Assert.Equal(HostWildForagePickupStatus.Prepared,wildGrape.Status);
        Assert.Equal(BaseOfficialContent.GrapeWildPopulationId,wildGrape.Population);
        var wildCactus=WildPlan("(O)90","Desert");
        Assert.Equal(HostWildForagePickupStatus.Prepared,wildCactus.Status);
        Assert.Equal(BaseOfficialContent.CactusFruitWildPopulationId,wildCactus.Population);
        // 暂缓真菌仍不进入野生渠道。
        var mushroom=WildPlan("(O)420","Forest");
        Assert.Equal(HostWildForagePickupStatus.Rejected,mushroom.Status);
        Assert.Equal("wild-item-mapping-invalid",mushroom.ErrorCode);

        // 官方未配置特殊订单/邮件种子来源：保留默认群体回退与既有规划语义，不虚构映射。
        HostStackView SeedView(string itemId)=>new(true,"StardewValley.Object",itemId,"Seed",0,null,"",999,
            Array.Empty<KeyValuePair<string,string>>());
        {
            var store=new InMemoryCoreTransactionStore(core.CreateSave(saveId).Export(0));
            var request=new HostSpecialOrderRewardRequest
            {
                SaveId=saveId,AbsoluteDay=10,Time=new GeneticTime("stardew:"+saveId,100600),
                PlayerContainerId="player:1",PlayerUniqueId=1,InventorySlotCount=1,
                HostReady=true,HostMainPlayer=true,OrderKey="OfficialProbeOrder",GenerationSeed=7,
                RewardIndex=0,QualifiedItemId="(O)472",Category=-74,Quantity=1,ItemView=SeedView("(O)472"),
                InventorySlots=new[]{new HostSpecialOrderRewardInventorySlot
                {
                    Address=new("stardew.inventory","player:1","0"),Empty=true,MaterialId=null,Quantity=0,
                    RuntimeStackCompatible=false,MaximumStackSize=999
                }}
            };
            var plan=HostSpecialOrderRewardPlanner.Prepare(core,store,baseline,
                Array.Empty<ObservedInventorySlot>(),secret,request,provider.Resolve);
            Assert.Equal(HostSpecialOrderRewardStatus.Prepared,plan.Status);
            Assert.Null(plan.Population);
            Assert.Equal(0L,store.Read().Revision);
        }
        {
            var store=new InMemoryCoreTransactionStore(core.CreateSave(saveId).Export(0));
            var request=new HostMailAttachmentRequest
            {
                SaveId=saveId,AbsoluteDay=10,Time=new GeneticTime("stardew:"+saveId,100600),
                PlayerContainerId="player:1",PlayerUniqueId=1,InventorySlotCount=1,
                HostReady=true,HostMainPlayer=true,MailId="OfficialProbeMail",
                QualifiedItemId="(O)472",Category=-74,Quantity=1,ItemView=SeedView("(O)472"),
                InventorySlots=new[]{new HostMailAttachmentInventorySlot
                {
                    Address=new("stardew.inventory","player:1","0"),Empty=true,MaterialId=null,Quantity=0,
                    RuntimeStackCompatible=false,MaximumStackSize=999
                }}
            };
            var plan=HostMailAttachmentPlanner.Prepare(core,store,baseline,
                Array.Empty<ObservedInventorySlot>(),secret,request,provider.Resolve);
            Assert.Equal(HostMailAttachmentStatus.Prepared,plan.Status);
            Assert.Null(plan.Population);
            Assert.Equal(0L,store.Read().Revision);
        }
    }

    [Fact]
    public void ThirdPartyDefaultsCustomMappingsAndInvalidOfficialMappingsFailClosed()
    {
        var (catalogCore,catalog)=B2TestSupport.LoadOfficial();
        var thirdSchema=new SchemaReference("Example.B84Third.schema",1);
        var thirdPack=new GeneticContentPack
        {
            FormatVersion=1,OwnerId="Example.B84Third",Version="1.0.0",
            Schemas=new[]{new GenomeSchema(thirdSchema,new[]{new ChromosomeSpec(1,40)},
                new[]{new LocusSpec("Marker",1,20,new[]{new AlleleSpec("M",1),new AlleleSpec("m",0)})})},
            Effects=new[]{new EffectDefinition("Example.B84Third.effect",EffectAggregation.Priority,0,10)},
            Traits=new[]{new TraitRule("Example.B84Third.trait",thirdSchema,"Example.B84Third.effect",
                new[]{new AlleleCondition("Marker","M",1)},0,NumericValue:2.5)},
            Species=new[]{
                new SpeciesDefinition("Example.B84Third.default",thirdSchema,2,
                    new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","m"}})
                {
                    InitialPopulation=new[]{
                        new InitialPopulationEntry(60,new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","m"}}),
                        new InitialPopulationEntry(40,new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"m","m"}})
                    }
                },
                new SpeciesDefinition("Example.B84Third.custom",thirdSchema,2,
                    new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","m"}})
                {
                    InitialPopulation=new[]{new InitialPopulationEntry(100,
                        new Dictionary<string,IReadOnlyList<string>>{["Marker"]=new[]{"M","m"}})},
                    FounderPopulations=new[]{new FounderPopulationDefinition(
                        "Example.B84Third.population.custom",
                        AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                            ["Marker"]=new[]{new AlleleWeightEntry("M",8),new AlleleWeightEntry("m",2)}
                        })}
                }
            }
        };
        var loaded=ContentPackLoader.Load(new[]{
            new ContentPackSource(Owner,B2TestSupport.OfficialJson()),
            new ContentPackSource("Example.B84Third",B2TestSupport.PackJson(thirdPack))
        });
        Assert.Empty(loaded.Errors);
        var combined=loaded.Core!;
        Assert.True(HostEffectContracts.Register(combined));
        combined.FreezeRules();
        var officialMappings=BaseFounderSourceContent.LoadAsset(B2TestSupport.BaseDirectory());
        var thirdMappings=new FounderSourceContentPack
        {
            FormatVersion=1,OwnerId="Example.B84Third",Version="1.0.0",
            FounderSourceMappings=new List<FounderSourceMappingConfig>
            {
                new(){Species="Example.B84Third.custom",SourceType="stardew.shop",
                    SourceId="SeedShop",Population="Example.B84Third.population.custom"}
            }
        };
        var merged=new Dictionary<string,FounderSourceContentPack>(officialMappings,StringComparer.Ordinal)
        {
            ["Example.B84Third"]=thirdMappings
        };
        var valid=FounderSourceContentValidator.Validate(merged,combined.Query.GetCatalog());
        Assert.True(valid.IsTrusted);
        Assert.Empty(valid.Diagnostics);
        var table=Assert.IsType<FounderSourceMappingTable>(valid.Table);
        Assert.Equal("Example.B84Third.population.custom",
            table.Resolve("Example.B84Third.custom","stardew.shop","SeedShop").Population);
        // 未配置命名群体/来源映射的第三方物种继续使用默认初始群体，不泄漏官方映射。
        Assert.Equal(HostFounderSourceResolutionStatus.Default,
            table.Resolve("Example.B84Third.default","stardew.shop","SeedShop").Status);
        var defaultRecord=combined.InitialMaterials.Create("Example.B84Third.default");
        Assert.Empty(combined.Query.Validate(defaultRecord));
        Assert.Equal(2.5,Numeric(combined,defaultRecord,"Example.B84Third.effect"));
        var selected=combined.InitialMaterials.Select("Example.B84Third.custom",new Random(3),null,
            "Example.B84Third.population.custom");
        Assert.NotNull(selected);
        Assert.Empty(combined.Query.Validate(selected!));
        // 重复官方键/跨物种群体/未知物种均整组 fail-closed，不发布部分映射。
        var duplicated=new Dictionary<string,FounderSourceContentPack>(merged,StringComparer.Ordinal)
        {
            ["Example.B84ThirdDup"]=new FounderSourceContentPack
            {
                FormatVersion=1,OwnerId="Example.B84ThirdDup",Version="1.0.0",
                FounderSourceMappings=new List<FounderSourceMappingConfig>
                {
                    new(){Species=SpeciesId("potato"),SourceType="stardew.shop",
                        SourceId="Joja",Population=Population("potato","efficiency")}
                }
            }
        };
        var dupResult=FounderSourceContentValidator.Validate(duplicated,combined.Query.GetCatalog());
        Assert.False(dupResult.IsTrusted);
        Assert.Null(dupResult.Table);
        var originalOfficial=officialMappings[Owner];
        var crossSpecies=new Dictionary<string,FounderSourceContentPack>(officialMappings,StringComparer.Ordinal)
        {
            [Owner]=new FounderSourceContentPack
            {
                FormatVersion=originalOfficial.FormatVersion,OwnerId=originalOfficial.OwnerId,
                Version=originalOfficial.Version,
                FounderSourceMappings=new List<FounderSourceMappingConfig>(
                    originalOfficial.FounderSourceMappings!.Select(mapping=>new FounderSourceMappingConfig
                    {
                        Species=mapping.Species,SourceType=mapping.SourceType,
                        SourceId=mapping.SourceId,Population=mapping.Population
                    }))
            }
        };
        crossSpecies[Owner].FounderSourceMappings!.Add(new FounderSourceMappingConfig
        {
            Species=SpeciesId("potato"),SourceType="stardew.shop",SourceId="BadShop",
            Population=Population("grape","commercial")
        });
        var crossResult=FounderSourceContentValidator.Validate(crossSpecies,combined.Query.GetCatalog());
        Assert.False(crossResult.IsTrusted);
        Assert.Null(crossResult.Table);
        Assert.Contains(crossResult.Diagnostics,message=>message.Contains("unknown or cross-species",StringComparison.Ordinal));
        var provider=new FounderSourceContentProvider(()=>crossSpecies,()=>combined.Query.GetCatalog());
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,provider.Resolve(
            new HostFounderSourceRequest(SpeciesId("potato"),"stardew.shop","SeedShop")).Status);
    }

    [Fact]
    public void OfficialUseEvaluationAndSafetyBalanceSettingsRemainConsistent()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var evaluationProvider=new EvaluationContentProvider(
            ()=>BaseEvaluationContent.LoadAsset(B2TestSupport.BaseDirectory()),
            ()=>BaseEvaluationContent.OfficialKnownEffectIds());
        var ruleSet=evaluationProvider.GetRuleSet();
        Assert.True(ruleSet.IsTrusted);
        Assert.Empty(ruleSet.Diagnostics);
        var knownEffects=catalog.Effects.Select(effect=>effect.Id).ToHashSet(StringComparer.Ordinal);
        Assert.All(ruleSet.Rules.SelectMany(rule=>rule.Criteria),criterion=>
            Assert.Contains(criterion.EffectId,knownEffects));
        Assert.All(ruleSet.OfficialTastingSensoryEffectIds,effectId=>
            Assert.Contains(effectId,knownEffects));
        var service=new EvaluationService(evaluationProvider);
        var subject=EvaluationSubjectFactory.RawMaterial(SpeciesId("strawberry"),"(O)400","fruit");
        var defaultRecord=core.InitialMaterials.Create(BaseOfficialContent.StrawberrySpeciesId);
        var specialRecord=core.InitialMaterials.Select(BaseOfficialContent.StrawberrySpeciesId,new Random(11),null,
            BaseOfficialContent.StrawberrySpecialPopulationId)!;
        var defaultInput=EvaluationPhenotypeAdapter.FromCore(core.Query.EvaluatePhenotype(defaultRecord));
        var specialInput=EvaluationPhenotypeAdapter.FromCore(core.Query.EvaluatePhenotype(specialRecord));
        var context=new EvaluationContext(BaseEvaluationContent.ProductionUseId,EvaluationAuthority.LocalAuthoritative,
            2,"b84-official-eval",true);
        var defaultResult=service.EvaluateAuthoritative(subject,defaultInput,context);
        var specialResult=service.EvaluateAuthoritative(subject,specialInput,context);
        Assert.Equal(EvaluationStatus.Evaluated,defaultResult.Status);
        Assert.Equal(EvaluationStatus.Evaluated,specialResult.Status);
        Assert.NotNull(defaultResult.RawScoreFixed);
        Assert.NotNull(specialResult.RawScoreFixed);
        Assert.True(specialResult.RawScoreFixed>=defaultResult.RawScoreFixed);
        // 用途评价与加工纯逻辑配置引用合法；官方未引入第二套数值效果/品质效果或 NPC 喜好框架。
        Assert.Equal(6,ruleSet.UseIds.Count);
        Assert.Equal(9,ruleSet.ProcessingRules.Count);
        Assert.Equal(9,ruleSet.OfficialEconomicEffects!.GetType().GetProperties().Count(property=>
            property.Name.EndsWith("Cap",StringComparison.Ordinal)||
            property.Name.StartsWith("Apply",StringComparison.Ordinal)));

        // 官方成本参数与双安全开关固定；难度不改变遗传规律，仅通过既有可见性契约生效。
        var breeding=BaseBreedingConfig.ParseSingle(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"assets","breeding.json")));
        Assert.Equal(20,breeding.NurseryFee);
        Assert.Equal(10,breeding.HybridizationFee);
        Assert.Equal(30,breeding.ExtractionFee);
        Assert.Equal(50,breeding.GeneEditingFee);
        Assert.Equal(50,breeding.GeneEditingModificationSurcharge);
        Assert.Equal(150,breeding.BlankCarrierPrice);
        Assert.False(breeding.Progression.RealExperienceSettlementEnabled);
        Assert.False(breeding.Progression.DailyPracticeSummaryEnabled);
        Assert.Equal(5,breeding.Progression.Technology.GeneEngineeringBasic);
        Assert.Equal(8,breeding.Progression.Technology.GeneEngineeringAdvanced);
        Assert.Equal(new[]{("338",1),("334",1),("771",5)},
            breeding.BlankCarrierRecipe.Select(item=>(item.ItemId,item.Count)).ToArray());
        Assert.Equal("1.3.0",BaseOfficialContent.LoadAsset(B2TestSupport.BaseDirectory())[Owner].Version);
        var defaultSkill=GeneticsSkillConfig.Default();
        Assert.Equal(0.75,defaultSkill.Effects.TraditionalBreedingCostMultiplier);
        Assert.Equal(0.75,defaultSkill.Effects.GeneEngineeringCostMultiplier);
        Assert.Equal(0.8,defaultSkill.Effects.NurseryResourceCostMultiplier);
        Assert.Equal(1.25,defaultSkill.Effects.PropagationEfficiencyMultiplier);
        // 四档难度仅映射信息可见性权限（不新增遗传规则/成本倍率实现）。
        Assert.Equal(4,GeneticsVisibility.All.Length);
        Assert.Equal(GeneticInfoAccess.None,
            GeneticsVisibility.AccessFor((ResearchDifficulty)99));
    }
}
