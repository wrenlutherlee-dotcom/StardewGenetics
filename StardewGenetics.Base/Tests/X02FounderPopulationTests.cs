using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class X02FounderPopulationTests
{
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

    private static (GeneticsCore Core, GeneticsCatalog Catalog) LoadContent(string json)
    {
        var loaded=ContentPackLoader.Load(new[]{
            new ContentPackSource(BaseOfficialContent.OwnerId,json)
        });
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        Assert.True(HostEffectContracts.Register(core));
        core.FreezeRules();
        return (core,core.Query.GetCatalog());
    }

    private static (GeneticsCore Core, GeneticsCatalog Catalog) LoadOfficial()=>LoadContent(OfficialJson());

    private static string GenesKey(GeneticRecord record)=>string.Join("|",
        record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>pair.Key+":"+string.Join(",",pair.Value)));

    private static bool SameGenes(IReadOnlyDictionary<string,IReadOnlyList<string>> left,
        IReadOnlyDictionary<string,IReadOnlyList<string>> right)=>
        left.Count==right.Count&&left.All(pair=>right.TryGetValue(pair.Key,out var other)&&
            pair.Value.SequenceEqual(other));

    [Fact]
    public void OfficialContentConfiguresNamedFounderPopulationsWithBothStrategies()
    {
        var (core,catalog)=LoadOfficial();
        Assert.Null(BaseOfficialContent.ValidateCatalog(catalog));
        var parsnip=Assert.Single(catalog.Species,item=>item.Id==BaseOfficialContent.ParsnipSpeciesId);
        var strawberry=Assert.Single(catalog.Species,item=>item.Id==BaseOfficialContent.StrawberrySpeciesId);
        var grape=Assert.Single(catalog.Species,item=>item.Id==BaseOfficialContent.GrapeSpeciesId);
        Assert.Equal(new[]{BaseOfficialContent.ParsnipHeirloomPopulationId,BaseOfficialContent.ParsnipWildPopulationId},
            parsnip.FounderPopulations!.Select(item=>item.Name).ToArray());
        Assert.Equal(new[]{BaseOfficialContent.StrawberryWildPopulationId,BaseOfficialContent.StrawberrySpecialPopulationId},
            strawberry.FounderPopulations!.Select(item=>item.Name).ToArray());
        Assert.Equal(new[]{
                BaseOfficialContent.GrapeWildPopulationId,BaseOfficialContent.GrapeCommercialPopulationId,
                BaseOfficialContent.GrapeEfficiencyPopulationId,BaseOfficialContent.GrapeMuscatPopulationId},
            grape.FounderPopulations!.Select(item=>item.Name).ToArray());
        var strawberrySpecial=strawberry.FounderPopulations!.Single(item=>item.Name==BaseOfficialContent.StrawberrySpecialPopulationId);
        Assert.NotNull(strawberrySpecial.AlleleDistribution);
        Assert.Contains(strawberrySpecial.AlleleDistribution!["Sweetness"],entry=>entry.Allele=="Sx"&&entry.Weight>0);
        var grapeMuscat=grape.FounderPopulations!.Single(item=>item.Name==BaseOfficialContent.GrapeMuscatPopulationId);
        Assert.NotNull(grapeMuscat.AlleleDistribution);
        Assert.Contains(grapeMuscat.AlleleDistribution!["Aroma"],entry=>entry.Allele=="Mu"&&entry.Weight>0);
        var heirloom=parsnip.FounderPopulations!.Single(item=>item.Name==BaseOfficialContent.ParsnipHeirloomPopulationId);
        Assert.NotNull(heirloom.WeightedGenotypes);
        Assert.Null(heirloom.AlleleDistribution);
        var wild=parsnip.FounderPopulations!.Single(item=>item.Name==BaseOfficialContent.ParsnipWildPopulationId);
        Assert.Null(wild.WeightedGenotypes);
        Assert.NotNull(wild.AlleleDistribution);
        Assert.NotEmpty(wild.AlleleDistribution!);

        foreach (var definition in new[]{parsnip,strawberry,grape})
        {
            var schema=catalog.Schemas.Single(item=>item.Identity==definition.Schema);
            var loci=schema.Loci.ToDictionary(item=>item.Id,StringComparer.Ordinal);
            foreach (var population in definition.FounderPopulations!)
            {
                var seen=new HashSet<string>();
                for(int seed=0;seed<24;seed++)
                {
                    var selected=core.InitialMaterials.Select(definition.Id,new Random(seed),null,population.Name);
                    Assert.NotNull(selected);
                    Assert.Equal(definition.Id,selected!.Material.Identity.SpeciesId);
                    Assert.Null(selected.MaterialId);
                    Assert.Null(selected.Lineage);
                    Assert.Empty(core.Query.Validate(selected));
                    Assert.True(core.Query.AssessStructure(selected).Complete);
                    var development=core.Query.AssessDevelopment(selected);
                    Assert.True(development.Valid);
                    Assert.True(development.Viable);
                    Assert.Equal(definition.InitialPloidy,selected.Material.Ploidy);
                    Assert.Equal(definition.InitialGenes.Keys.OrderBy(key=>key,StringComparer.Ordinal),
                        selected.Material.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal));
                    foreach(var (locusId,copies) in selected.Material.Genes)
                    {
                        Assert.Equal(definition.InitialPloidy,copies.Count);
                        Assert.All(copies,allele=>Assert.Contains(loci[locusId].Alleles,spec=>spec.Id==allele));
                    }
                    if (population.WeightedGenotypes != null)
                        Assert.Contains(population.WeightedGenotypes,entry=>SameGenes(entry.Genes,selected.Material.Genes));
                    else
                        Assert.NotNull(population.AlleleDistribution);
                    Assert.Equal(GenesKey(selected),
                        GenesKey(core.InitialMaterials.Select(definition.Id,new Random(seed),null,population.Name)!));
                    seen.Add(GenesKey(selected));
                }
                Assert.NotEmpty(seen);
            }
        }

        // 等位基因分布未覆盖位点沿用物种初始模板，且四倍体/三倍体保持各自倍性。
        for(int seed=0;seed<16;seed++)
        {
            var parsnipWild=core.InitialMaterials.Select(parsnip.Id,new Random(seed),null,
                BaseOfficialContent.ParsnipWildPopulationId)!;
            Assert.Equal(parsnip.InitialGenes["Nutrition"].ToArray(),parsnipWild.Material.Genes["Nutrition"].ToArray());
            Assert.Equal(parsnip.InitialGenes["Yield"].ToArray(),parsnipWild.Material.Genes["Yield"].ToArray());
            var strawberryWild=core.InitialMaterials.Select(strawberry.Id,new Random(seed),null,
                BaseOfficialContent.StrawberryWildPopulationId)!;
            Assert.Equal(4,strawberryWild.Material.Ploidy);
            Assert.All(strawberryWild.Material.Genes.Values,copies=>Assert.Equal(4,copies.Count));
            Assert.Equal(strawberry.InitialGenes["Aroma"].ToArray(),strawberryWild.Material.Genes["Aroma"].ToArray());
            Assert.DoesNotContain("Sx",strawberryWild.Material.Genes["Sweetness"]);
            var grapeWild=core.InitialMaterials.Select(grape.Id,new Random(seed),null,
                BaseOfficialContent.GrapeWildPopulationId)!;
            Assert.Equal(3,grapeWild.Material.Ploidy);
            Assert.All(grapeWild.Material.Genes.Values,copies=>Assert.Equal(3,copies.Count));
            Assert.Equal(grape.InitialGenes["Processing"].ToArray(),grapeWild.Material.Genes["Processing"].ToArray());
            Assert.DoesNotContain("Mu",grapeWild.Material.Genes["Aroma"]);
            var grapeMuscatSample=core.InitialMaterials.Select(grape.Id,new Random(seed),null,
                BaseOfficialContent.GrapeMuscatPopulationId)!;
            Assert.Equal(3,grapeMuscatSample.Material.Ploidy);
            Assert.All(grapeMuscatSample.Material.Genes.Values,copies=>Assert.Equal(3,copies.Count));
        }

        // 未指定群体时原有默认行为（初始模板与 InitialPopulation）保持不变。
        Assert.Equal(new[]{"a","a"},core.InitialMaterials.Create(parsnip.Id).Material.Genes["GrowthRate"].ToArray());
        foreach(var definition in new[]{parsnip,strawberry,grape})
        {
            var selected=core.InitialMaterials.Select(definition.Id,new Random(3))!;
            Assert.Contains(definition.InitialPopulation,entry=>SameGenes(entry.Genes,selected.Material.Genes));
        }
        Assert.Throws<ArgumentException>(()=>core.InitialMaterials.Select(parsnip.Id,new Random(1),null,
            BaseOfficialContent.StrawberryWildPopulationId));
        Assert.Throws<ArgumentException>(()=>core.InitialMaterials.Select(strawberry.Id,new Random(1),null,
            "StardewGenetics.Base.population.strawberry.missing"));
    }

    [Fact]
    public void OfficialPopulationConfigChangesDoNotAffectExistingMaterialsOrBreeding()
    {
        var originalJson=OfficialJson();
        var (originalCore,originalCatalog)=LoadContent(originalJson);
        var parsnipId=BaseOfficialContent.ParsnipSpeciesId;
        var save=originalCore.CreateSave("save-official-population");
        var original=originalCore.InitialMaterials.CreateTrackedFounder(save,parsnipId,"material-parsnip",2,
            new GeneticTime("game",20),"event-parsnip","node-parsnip","family-parsnip",new Random(7),
            BaseOfficialContent.ParsnipWildPopulationId);
        var snapshot=save.Export(1);

        // 仅修改命名群体配置：未覆盖位点固定，仍为合法配置；不新增存档字段。
        var pack=BaseOfficialContent.ParseAsset(originalJson)[BaseOfficialContent.OwnerId];
        var modifiedSpecies=pack.Species.Select(species=>species.Id!=parsnipId?species:species with
        {
            FounderPopulations=species.FounderPopulations!.Select(population=>population.Name!=
                BaseOfficialContent.ParsnipWildPopulationId?population:new FounderPopulationDefinition(
                    population.Name,AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                        ["GrowthRate"]=new[]{new AlleleWeightEntry("A",1)},
                        ["Stability"]=new[]{new AlleleWeightEntry("S",1)}
                    })).ToArray()
        }).ToArray();
        var jsonOptions=new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive=true,
            Converters={new JsonStringEnumConverter(null,false)}
        };
        var modifiedJson=JsonSerializer.Serialize(pack with {Species=modifiedSpecies},jsonOptions);
        var (modifiedCore,modifiedCatalog)=LoadContent(modifiedJson);
        Assert.True(originalCore.Definitions.TryGetSchema(new SchemaReference(BaseOfficialContent.SchemaId,1),
            out var originalSchema));
        Assert.True(originalCore.Definitions.TryGetSpecies(parsnipId,out var originalSpecies));
        Assert.True(modifiedCore.Definitions.TryGetSpecies(parsnipId,out var modifiedSpeciesDefinition));
        Assert.Equal(DefinitionFingerprint.Compute(originalSchema!,originalSpecies!),
            DefinitionFingerprint.Compute(originalSchema!,modifiedSpeciesDefinition!));
        Assert.NotEqual(originalCore.EffectiveRuleFingerprint,modifiedCore.EffectiveRuleFingerprint);
        Assert.Equal(JsonSerializer.Serialize(originalCatalog.ReproductionRules),
            JsonSerializer.Serialize(modifiedCatalog.ReproductionRules));
        Assert.Equal(originalCatalog.ReproductionRules.Count,modifiedCatalog.ReproductionRules.Count);

        // 已有材料遗传数据、严格校验、恢复与幂等重试不受群体配置变化影响。
        Assert.True(modifiedCore.TryRestoreSave("save-official-population",snapshot,out var restored));
        var restoredMaterial=restored!.Lifecycle.Find("material-parsnip")!;
        Assert.Equal(original.Material.Genes["GrowthRate"].ToArray(),
            restoredMaterial.Record.Material.Genes["GrowthRate"].ToArray());
        Assert.Equal(original.Material.Genes["Stability"].ToArray(),
            restoredMaterial.Record.Material.Genes["Stability"].ToArray());
        Assert.Equal(original.Material.Identity,restoredMaterial.Record.Material.Identity);
        Assert.Empty(modifiedCore.Validation.Validate(restoredMaterial.Record,
            StardewGenetics.Core.RuleCompatibility.Strict));
        var repeated=modifiedCore.InitialMaterials.CreateTrackedFounder(restored,parsnipId,"material-parsnip",2,
            new GeneticTime("game",20),"event-parsnip","node-parsnip","family-parsnip",
            new Random(999),BaseOfficialContent.ParsnipWildPopulationId);
        Assert.Equal(original.Material.Genes["GrowthRate"].ToArray(),repeated.Material.Genes["GrowthRate"].ToArray());
        Assert.Equal(original.Material.Genes["Stability"].ToArray(),repeated.Material.Genes["Stability"].ToArray());
        Assert.Null(repeated.Annotations.Origin);
        Assert.DoesNotContain(BaseOfficialContent.ParsnipWildPopulationId,
            CoreSaveCodec.Encode(snapshot),StringComparison.Ordinal);

        // 配置变化只影响未来初始化。
        var future=modifiedCore.InitialMaterials.Create(parsnipId,
            BaseOfficialContent.ParsnipWildPopulationId,new Random(2));
        Assert.Equal(new[]{"A","A"},future.Material.Genes["GrowthRate"].ToArray());
        Assert.Equal(new[]{"S","S"},future.Material.Genes["Stability"].ToArray());
        Assert.Equal(originalCore.InitialMaterials.Create(parsnipId).Material.Identity,future.Material.Identity);
        Assert.Equal(originalCore.InitialMaterials.Create(parsnipId).Material.Genes["GrowthRate"].ToArray(),
            modifiedCore.InitialMaterials.Select(parsnipId,new Random(5))!.Material.Genes["GrowthRate"].ToArray());
        Assert.Empty(modifiedCore.Query.Validate(future));
    }

    [Fact]
    public void PopulationConfigChangeDoesNotReuseBreedingPredictionCacheEntry()
    {
        var originalJson=OfficialJson();
        var (originalCore,originalCatalog)=LoadContent(originalJson);
        var parsnipId=BaseOfficialContent.ParsnipSpeciesId;
        var pack=BaseOfficialContent.ParseAsset(originalJson)[BaseOfficialContent.OwnerId];
        var modifiedSpecies=pack.Species.Select(species=>species.Id!=parsnipId?species:species with
        {
            FounderPopulations=species.FounderPopulations!.Select(population=>population.Name!=
                BaseOfficialContent.ParsnipWildPopulationId?population:new FounderPopulationDefinition(
                    population.Name,AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                        ["GrowthRate"]=new[]{new AlleleWeightEntry("a",1)},
                        ["Stability"]=new[]{new AlleleWeightEntry("s",1)}
                    })).ToArray()
        }).ToArray();
        var jsonOptions=new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive=true,
            Converters={new JsonStringEnumConverter(null,false)}
        };
        var (_,modifiedCatalog)=LoadContent(JsonSerializer.Serialize(pack with {Species=modifiedSpecies},jsonOptions));
        Assert.NotEqual(originalCatalog.EffectiveRuleFingerprint,modifiedCatalog.EffectiveRuleFingerprint);

        var rule=originalCatalog.ReproductionRules.First(item=>item.SpeciesId==parsnipId&&
            item.Mode==ReproductionMode.SelfFertilization);
        var record=originalCore.InitialMaterials.Create(parsnipId);
        var parent=new ReproductionParent("parsnip-parent",record);
        var input=new BreedingPredictionInput(rule.Id,parent,parent,"material-1","material-1",
            null,ResearchDifficulty.Normal,TargetEffectIds:Array.Empty<string>(),SampleCount:2048,
            SaveGeneration:1,CodexRevision:2,RuleFingerprint:originalCatalog.EffectiveRuleFingerprint);
        var config=new BreedingContentPack();
        var originalKey=BreedingPredictionEngine.CacheKey(input,originalCatalog,config);
        var sameKey=BreedingPredictionEngine.CacheKey(input,originalCatalog,config);
        var modifiedKey=BreedingPredictionEngine.CacheKey(input,modifiedCatalog,config);
        Assert.Equal(originalKey,sameKey);
        Assert.NotEqual(originalKey,modifiedKey);
    }
}
