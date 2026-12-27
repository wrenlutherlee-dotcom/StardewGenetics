using System.Text.Json;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>Alpha.5-D 正式资产、初始分布、全副本隐性持续收获、抗鸟阈值与统一展示。</summary>
public sealed class Alpha5CropTraitTests
{
    private static string Tomato=>BaseOfficialContent.SpeciesIdFor("tomato");
    private static string Potato=>BaseOfficialContent.PotatoSpeciesId;
    private static string Strawberry=>BaseOfficialContent.StrawberrySpeciesId;
    private static string Grape=>BaseOfficialContent.GrapeSpeciesId;
    private static readonly string[] TargetSpecies={Tomato,Potato,Strawberry,Grape};
    private static readonly HashSet<string> NativeRepeatSlugs=new(StringComparer.Ordinal)
    {
        "ancient_fruit","blueberry","broccoli","cactus_fruit","coffee_bean","corn","cranberry",
        "eggplant","grape","green_bean","hops","hot_pepper","pineapple","strawberry","summer_squash","tomato"
    };
    private static readonly HashSet<string> NativeRepeatSpecies=
        NativeRepeatSlugs.Select(BaseOfficialContent.SpeciesIdFor).ToHashSet(StringComparer.Ordinal);

    private static GeneticRecord WithGenes(GeneticRecord source,
        params (string Locus,string[]? Alleles)[] overrides)
    {
        var genes=source.Material.Genes.ToDictionary(pair=>pair.Key,pair=>pair.Value,
            StringComparer.Ordinal);
        var indices=source.Material.CopyIndices.ToDictionary(pair=>pair.Key,pair=>pair.Value,
            StringComparer.Ordinal);
        foreach(var (locus,alleles) in overrides)
        {
            if(alleles==null)
            {
                genes.Remove(locus);
                indices.Remove(locus);
                continue;
            }
            genes[locus]=alleles;
            indices[locus]=Enumerable.Range(0,alleles.Length).ToArray();
        }
        var readonlyGenes=genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var readonlyIndices=indices.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        return source with
        {
            Material=source.Material with
            {
                Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(readonlyGenes),
                CopyIndices=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<int>>(readonlyIndices)
            }
        };
    }

    private static double Effect(GeneticsCore core,GeneticRecord record,string effectId)=>
        core.Query.EvaluatePhenotype(record).FirstOrDefault(effect=>effect.EffectId==effectId)?.NumericValue??0d;

    private static Dictionary<int,double> CopyDistribution(SpeciesDefinition species,string locus,string favorable)
    {
        var result=new Dictionary<int,double>();
        foreach(var entry in species.InitialPopulation)
        {
            int copies=entry.Genes[locus].Count(allele=>allele==favorable);
            result[copies]=result.GetValueOrDefault(copies)+entry.Weight;
        }
        return result;
    }

    private static double FavorableFrequency(SpeciesDefinition species,string locus,string favorable)
    {
        long favorableCount=0,copyCount=0;
        foreach(var entry in species.InitialPopulation)
        {
            var alleles=entry.Genes[locus];
            favorableCount+=entry.Weight*alleles.Count(allele=>allele==favorable);
            copyCount+=entry.Weight*alleles.Count;
        }
        return copyCount==0?0d:favorableCount/(double)copyCount;
    }

    private static void AssertWeights(Dictionary<int,double> actual,params (int Copies,double Weight)[] expected)
    {
        Assert.Equal(expected.OrderBy(item=>item.Copies).ToArray(),
            actual.OrderBy(item=>item.Key).Select(item=>(item.Key,item.Value)).ToArray());
    }

    private static PresentationRow Row(PresentationSection section,string label)=>
        Assert.Single(section.Rows,row=>string.Equals(row.Label,label,StringComparison.Ordinal));

    [Fact]
    public void OfficialAssetsDefineNewLociEffectsDosageAndTraitRules()
    {
        var (_,catalog)=B2TestSupport.LoadOfficial();
        Assert.Equal(3,catalog.Schemas.Count);
        foreach(var schema in catalog.Schemas)
        {
            var continuous=Assert.Single(schema.Loci,
                locus=>locus.Id==BaseOfficialContent.ContinuousHarvestLocusId);
            var bird=Assert.Single(schema.Loci, locus=>locus.Id==BaseOfficialContent.BirdResistanceLocusId);
            Assert.Equal((1,1300),(continuous.Chromosome,continuous.Position));
            Assert.Equal((3,1300),(bird.Chromosome,bird.Position));
            Assert.Equal(new[]{"Ch","ch"},continuous.Alleles.Select(allele=>allele.Id).ToArray());
            Assert.Equal(new[]{1,0},continuous.Alleles.Select(allele=>allele.Dominance).ToArray());
            Assert.Equal(new[]{"Br","br"},bird.Alleles.Select(allele=>allele.Id).ToArray());
            Assert.Equal(new[]{1,0},bird.Alleles.Select(allele=>allele.Dominance).ToArray());
        }
        Assert.Equal(new[]{19,15,14},new[]{
            BaseOfficialContent.SchemaId,BaseOfficialContent.StrawberrySchemaId,BaseOfficialContent.GrapeSchemaId
        }.Select(id=>catalog.Schemas.Single(schema=>schema.Identity.Id==id).Loci.Count).ToArray());
        Assert.Equal(60,catalog.Species.Count);
        foreach(var effectId in new[]{
                    BaseOfficialContent.ContinuousHarvestEffectId,
                    BaseOfficialContent.BirdResistanceEffectId
                })
        {
            var effect=catalog.Effects.Single(item=>item.Id==effectId);
            Assert.Equal(EffectAggregation.Priority,effect.Aggregation);
            Assert.Equal(0d,effect.Minimum);
            Assert.Equal(1d,effect.Maximum);
        }

        foreach(var schema in catalog.Schemas)
        {
            var dosage=Assert.Single(catalog.DosageTraits,rule=>
                rule.Schema==schema.Identity&&rule.EffectId==BaseOfficialContent.ContinuousHarvestEffectId);
            Assert.Equal(BaseOfficialContent.ContinuousHarvestLocusId,dosage.LocusId);
            Assert.Equal(AlleleExpressionMode.Codominance,dosage.Mode);
            Assert.Equal(DosageBasis.ChromosomeCopies,dosage.Basis);
            Assert.Equal(1d,dosage.AlleleValues["Ch"]);
            Assert.Equal(0d,dosage.AlleleValues["ch"]);
            Assert.Equal((0d,1d,0), (dosage.Minimum??double.NaN,dosage.Maximum??double.NaN,dosage.Priority));
            string? expectedSpecies=schema.Identity.Id==BaseOfficialContent.SchemaId?null:
                schema.Identity.Id==BaseOfficialContent.StrawberrySchemaId?Strawberry:Grape;
            Assert.Equal(expectedSpecies,dosage.SpeciesId);

            var suppression=Assert.Single(catalog.Traits,rule=>rule.Schema==schema.Identity&&
                rule.EffectId==BaseOfficialContent.ContinuousHarvestEffectId);
            var condition=Assert.Single(suppression.Conditions);
            Assert.Equal((BaseOfficialContent.ContinuousHarvestLocusId,"ch",1,1),(condition.LocusId,
                condition.AlleleId,condition.Minimum,suppression.Priority));
            Assert.Null(condition.Maximum);
            Assert.Equal(0d,suppression.NumericValue);

            var minor=Assert.Single(catalog.Traits,rule=>rule.Schema==schema.Identity&&
                rule.EffectId==BaseOfficialContent.BirdResistanceEffectId&&rule.Priority==0);
            Assert.Equal(BaseOfficialContent.BirdResistanceLocusId,Assert.Single(minor.Conditions).LocusId);
            Assert.Equal((BaseOfficialContent.BirdResistanceAlleleId,1,1),
                (minor.Conditions[0].AlleleId,minor.Conditions[0].Minimum,minor.Conditions[0].Maximum));
            Assert.Equal(0.6d,minor.NumericValue);
            var major=Assert.Single(catalog.Traits,rule=>rule.Schema==schema.Identity&&
                rule.EffectId==BaseOfficialContent.BirdResistanceEffectId&&rule.Priority==1);
            Assert.Equal((BaseOfficialContent.BirdResistanceAlleleId,2,(int?)null),
                (major.Conditions[0].AlleleId,major.Conditions[0].Minimum,major.Conditions[0].Maximum));
            Assert.Equal(1d,major.NumericValue);
        }

        var expectedBird=new Dictionary<string,bool>(StringComparer.Ordinal)
        {
            [Tomato]=false,[Potato]=true,[Strawberry]=true,[Grape]=true
        };
        foreach(var species in catalog.Species)
        {
            bool expectedContinuous=NativeRepeatSpecies.Contains(species.Id);
            bool expectsBird=expectedBird.TryGetValue(species.Id,out var bird)&&bird;
            Assert.Equal(expectedContinuous,species.InitialGenes.ContainsKey(
                BaseOfficialContent.ContinuousHarvestLocusId));
            Assert.Equal(expectsBird,species.InitialGenes.ContainsKey(BaseOfficialContent.BirdResistanceLocusId));
            if(expectedContinuous)
            {
                Assert.All(species.InitialGenes[BaseOfficialContent.ContinuousHarvestLocusId],allele=>
                    Assert.Equal(BaseOfficialContent.ContinuousHarvestAlleleId,allele));
                Assert.Equal(species.InitialPloidy,
                    species.InitialGenes[BaseOfficialContent.ContinuousHarvestLocusId].Count);
            }
            if(expectsBird)
            {
                Assert.All(species.InitialGenes[BaseOfficialContent.BirdResistanceLocusId],allele=>
                    Assert.Equal(BaseOfficialContent.BirdResistanceUnfavorableAlleleId,allele));
                Assert.Equal(species.InitialPloidy,
                    species.InitialGenes[BaseOfficialContent.BirdResistanceLocusId].Count);
            }
            foreach(var entry in species.InitialPopulation)
            {
                Assert.Equal(expectedContinuous,entry.Genes.ContainsKey(
                    BaseOfficialContent.ContinuousHarvestLocusId));
                Assert.Equal(expectsBird,entry.Genes.ContainsKey(BaseOfficialContent.BirdResistanceLocusId));
                if(expectedContinuous)
                {
                    Assert.All(entry.Genes[BaseOfficialContent.ContinuousHarvestLocusId],allele=>
                        Assert.Equal(BaseOfficialContent.ContinuousHarvestAlleleId,allele));
                    Assert.Equal(species.InitialPloidy,
                        entry.Genes[BaseOfficialContent.ContinuousHarvestLocusId].Count);
                }
            }
        }
        Assert.Equal(60,catalog.Species.Count);
        Assert.Equal(16,catalog.Species.Count(species=>NativeRepeatSpecies.Contains(species.Id)));
    }

    [Fact]
    public void NativeRepeatPoolsStartFullyChAndBirdPoolsMatchConfirmedFrequencies()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        foreach(string speciesId in NativeRepeatSpecies)
        {
            var species=catalog.Species.Single(item=>item.Id==speciesId);
            Assert.Equal(100,species.InitialPopulation.Sum(entry=>entry.Weight));
            var actual=CopyDistribution(species,BaseOfficialContent.ContinuousHarvestLocusId,
                BaseOfficialContent.ContinuousHarvestAlleleId);
            AssertWeights(actual,(species.InitialPloidy,100));
            Assert.Equal(1d,FavorableFrequency(species,BaseOfficialContent.ContinuousHarvestLocusId,
                BaseOfficialContent.ContinuousHarvestAlleleId),12);
            foreach(var population in species.FounderPopulations??Array.Empty<FounderPopulationDefinition>())
            {
                if(population.AlleleDistribution!=null)
                    Assert.False(population.AlleleDistribution.ContainsKey(
                        BaseOfficialContent.ContinuousHarvestLocusId));
                for(int seed=0;seed<8;seed++)
                {
                    var selected=core.InitialMaterials.Select(species.Id,new Random(seed),null,population.Name);
                    if(selected==null)throw new InvalidOperationException("Native repeat population sample missing: "+population.Name);
                    Assert.All(selected.Material.Genes[BaseOfficialContent.ContinuousHarvestLocusId],allele=>
                        Assert.Equal(BaseOfficialContent.ContinuousHarvestAlleleId,allele));
                }
            }
        }
        var bird=new[]{
            (Potato,new Dictionary<int,double>{{0,90},{1,10}}),
            (Strawberry,new Dictionary<int,double>{{0,82},{1,16},{2,2}}),
            (Grape,new Dictionary<int,double>{{0,86},{1,13},{2,1}})
        };
        foreach(var (speciesId,distribution) in bird)
        {
            var species=catalog.Species.Single(item=>item.Id==speciesId);
            var actual=CopyDistribution(species,BaseOfficialContent.BirdResistanceLocusId,
                BaseOfficialContent.BirdResistanceAlleleId);
            AssertWeights(actual,distribution.Select(item=>((int)item.Key,item.Value)).ToArray());
            Assert.Equal(0.05d,FavorableFrequency(species,BaseOfficialContent.BirdResistanceLocusId,
                BaseOfficialContent.BirdResistanceAlleleId),12);
        }

        foreach(var speciesId in TargetSpecies)
        {
            var species=catalog.Species.Single(item=>item.Id==speciesId);
            Assert.NotEmpty(species.FounderPopulations);
            foreach(var population in species.FounderPopulations!)
            {
                Assert.Null(population.WeightedGenotypes);
                Assert.NotNull(population.AlleleDistribution);
                AssertBirdPopulation(species,population);
            }
        }

        static void AssertBirdPopulation(SpeciesDefinition species,FounderPopulationDefinition population)
        {
            string locus=BaseOfficialContent.BirdResistanceLocusId;
            bool expected=species.InitialGenes.ContainsKey(locus);
            Assert.Equal(expected,population.AlleleDistribution!.ContainsKey(locus));
            if(!expected)return;
            var entries=population.AlleleDistribution[locus];
            Assert.Equal(new[]{"Br","br"},
                entries.Select(entry=>entry.Allele).OrderBy(value=>value,StringComparer.Ordinal).ToArray());
            Assert.Equal(100,entries.Sum(entry=>entry.Weight));
            Assert.True(5==entries.Single(entry=>entry.Allele=="Br").Weight);
            Assert.True(95==entries.Single(entry=>entry.Allele!="Br").Weight);
        }
    }

    [Fact]
    public void PhenotypesRequireEveryExpectedCopyForContinuousHarvestAndUseBirdThresholds()
    {
        var (core,_)=B2TestSupport.LoadOfficial();
        GeneticRecord Variant(string speciesId,params (string,string[]?)[] changes)=>
            WithGenes(core.InitialMaterials.Create(speciesId),changes);
        double Continuous(GeneticRecord record)=>Effect(core,record,
            BaseOfficialContent.ContinuousHarvestEffectId);
        double Bird(GeneticRecord record)=>Effect(core,record,BaseOfficialContent.BirdResistanceEffectId);

        foreach(string speciesId in new[]{Tomato,Strawberry,Grape})
        {
            var record=core.InitialMaterials.Create(speciesId);
            int copies=record.Material.Ploidy;
            Assert.Equal(1d,Continuous(Variant(speciesId,(
                BaseOfficialContent.ContinuousHarvestLocusId,Enumerable.Repeat("Ch",copies).ToArray()))));
            Assert.Equal(0d,Continuous(Variant(speciesId,(
                BaseOfficialContent.ContinuousHarvestLocusId,Enumerable.Repeat("ch",copies).ToArray()))));
            Assert.Equal(0d,Continuous(Variant(speciesId,(
                BaseOfficialContent.ContinuousHarvestLocusId,
                new[]{"Ch"}.Concat(Enumerable.Repeat("ch",copies-1)).ToArray()))));
            if(copies>2)
            {
                Assert.Equal(0d,Continuous(Variant(speciesId,(
                    BaseOfficialContent.ContinuousHarvestLocusId,
                    Enumerable.Repeat("Ch",copies-1).Append("ch").ToArray()))));
                var missing=WithGenes(record,(
                    BaseOfficialContent.ContinuousHarvestLocusId,Enumerable.Repeat("Ch",copies-1).ToArray()));
                var effects=core.Query.EvaluatePhenotype(missing);
                Assert.InRange(Effect(core,missing,BaseOfficialContent.ContinuousHarvestEffectId),
                    (copies-1)/(double)copies-0.000001,(copies-1)/(double)copies+0.000001);
                Assert.False(CropTraitRules.ContinuousHarvestActive(effects));
            }
        }
        var noContinuous=WithGenes(core.InitialMaterials.Create(Tomato),
            (BaseOfficialContent.ContinuousHarvestLocusId,null));
        Assert.False(CropTraitRules.ContinuousHarvestActive(core.Query.EvaluatePhenotype(noContinuous)));
        Assert.Equal(0d,Continuous(noContinuous));

        foreach((string speciesId,int copies) in new[]{(Potato,2),(Strawberry,4),(Grape,3)})
        {
            GeneticRecord BirdRecord(int favorable)
            {
                var alleles=Enumerable.Repeat("Br",favorable)
                    .Concat(Enumerable.Repeat("br",copies-favorable)).ToArray();
                return Variant(speciesId,(BaseOfficialContent.BirdResistanceLocusId,alleles));
            }
            Assert.Equal(0d,Bird(BirdRecord(0)));
            Assert.Equal(0.6d,Bird(BirdRecord(1)),6);
            Assert.Equal(1d,Bird(BirdRecord(2)));
            if(copies>2)Assert.Equal(1d,Bird(BirdRecord(copies)));
        }
        var noBird=WithGenes(core.InitialMaterials.Create(Potato),
            (BaseOfficialContent.BirdResistanceLocusId,null));
        Assert.Equal(0d,Bird(noBird));
    }

    [Fact]
    public void MaterialSectionsShowNativeAndInheritedContinuousHarvestAndMissingCopies()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var parsnip=WithGenes(core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId),
            (BaseOfficialContent.ContinuousHarvestLocusId,new[]{"Ch","Ch"}),
            (BaseOfficialContent.BirdResistanceLocusId,new[]{"Br","Br"}));
        var schema=catalog.Schemas.Single(item=>item.Identity==parsnip.Material.Identity.Schema);
        var species=catalog.Species.Single(item=>item.Id==parsnip.Material.Identity.SpeciesId);
        var effects=new[]
        {
            new PhenotypeEffect(BaseOfficialContent.ContinuousHarvestEffectId,1d,
                Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>()),
            new PhenotypeEffect(BaseOfficialContent.RegrowthSpeedEffectId,2d,
                Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>()),
            new PhenotypeEffect(BaseOfficialContent.BirdResistanceEffectId,1d,
                Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>())
        };
        var sections=CropTraitPresentation.BuildMaterialSections(parsnip,schema,species,catalog,effects,
            ResearchDifficulty.Casual,text,new CropNativeTiming(-1,8));
        var continuous=Assert.Single(sections,section=>
            section.Header==text.Text("material.section.continuous-harvest"));
        Assert.Equal(text.Text("material.continuous.original-once"),
            Row(continuous,text.Text("material.continuous.original-label")).Value);
        Assert.Equal(text.Text("material.continuous.ability-inherited"),
            Row(continuous,text.Text("material.continuous.ability-label")).Value);
        Assert.Equal("Expressed: Ch 2/2",
            Row(continuous,text.Text("material.continuous.carrier-label")).Value);
        Assert.Equal("6 days (inherited continuous harvest)",
            Row(continuous,text.Text("material.continuous.period-label")).Value);
        Assert.Equal(text.Format("material.continuous.regrowth-impact","2","8","6"),
            Row(continuous,text.Text("material.continuous.regrowth-label")).Value);
        Assert.Contains("8 vanilla mature days",Row(continuous,
            text.Text("material.continuous.base-label")).Value);
        Assert.Equal(text.Text("material.potential.expressed"),Row(continuous,
            text.Text("material.continuous.potential-label")).Value);
        var bird=Assert.Single(sections,section=>
            section.Header==text.Text("material.section.bird-resistance"));
        Assert.Equal(text.Text("material.bird.immune"),
            Row(bird,text.Text("material.bird.status-label")).Value);
        Assert.Equal(text.Text("material.bird.potential-max"),
            Row(bird,text.Text("material.bird.potential-label")).Value);

        var tomato=WithGenes(core.InitialMaterials.Create(Tomato),
            (BaseOfficialContent.ContinuousHarvestLocusId,new[]{"Ch","Ch"}),
            (BaseOfficialContent.BirdResistanceLocusId,new[]{"Br","br"}));
        var nativeEffects=new[]
        {
            new PhenotypeEffect(BaseOfficialContent.ContinuousHarvestEffectId,1d,
                Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>()),
            new PhenotypeEffect(BaseOfficialContent.RegrowthSpeedEffectId,2d,
                Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>()),
            new PhenotypeEffect(BaseOfficialContent.BirdResistanceEffectId,0.6d,
                Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>())
        };
        var native=CropTraitPresentation.BuildMaterialSections(tomato,
            catalog.Schemas.Single(item=>item.Identity==tomato.Material.Identity.Schema),
            catalog.Species.Single(item=>item.Id==Tomato),catalog,nativeEffects,
            ResearchDifficulty.Casual,text,new CropNativeTiming(4,12));
        var nativeContinuous=Assert.Single(native,section=>
            section.Header==text.Text("material.section.continuous-harvest"));
        Assert.Equal(text.Text("material.continuous.original-repeat"),
            Row(nativeContinuous,text.Text("material.continuous.original-label")).Value);
        Assert.Equal(text.Text("material.continuous.ability-native"),
            Row(nativeContinuous,text.Text("material.continuous.ability-label")).Value);
        Assert.Equal("2 days (native regrowth rule)",
            Row(nativeContinuous,text.Text("material.continuous.period-label")).Value);
        Assert.Equal("Native repeat crop; Ch is expressed",
            Row(nativeContinuous,text.Text("material.continuous.ability-label")).Value);
        Assert.Equal("60%: resists an actual crow attack with a 60% chance",
            Row(Assert.Single(native,section=>section.Header==text.Text("material.section.bird-resistance")),
                text.Text("material.bird.status-label")).Value);

        var strawberry=WithGenes(core.InitialMaterials.Create(Strawberry),
            (BaseOfficialContent.ContinuousHarvestLocusId,new[]{"Ch","Ch","Ch"}));
        var missing=CropTraitPresentation.BuildMaterialSections(strawberry,
            catalog.Schemas.Single(item=>item.Identity==strawberry.Material.Identity.Schema),
            catalog.Species.Single(item=>item.Id==Strawberry),catalog,
            core.Query.EvaluatePhenotype(strawberry),ResearchDifficulty.Casual,text,new CropNativeTiming(4,12));
        var missingContinuous=Assert.Single(missing,section=>
            section.Header==text.Text("material.section.continuous-harvest"));
        Assert.Equal("Carried but not expressed: Ch 3/4",
            Row(missingContinuous,text.Text("material.continuous.carrier-label")).Value);
        Assert.Equal("Native repeat crop; Ch is not expressed (no regrowth)",
            Row(missingContinuous,text.Text("material.continuous.ability-label")).Value);
        Assert.Equal("No regrowth: continuous harvest is not expressed",
            Row(missingContinuous,text.Text("material.continuous.period-label")).Value);
        Assert.Equal("No regrowth: continuous harvest is not expressed, so the plant is removed after harvest",
            Row(missingContinuous,text.Text("material.continuous.regrowth-label")).Value);
    }

    [Fact]
    public void CropTraitPresentationHonorsDifficultyAndRejectsBlockedOrDuplicateValues()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var parsnip=WithGenes(core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId),
            (BaseOfficialContent.ContinuousHarvestLocusId,new[]{"Ch","Ch"}),
            (BaseOfficialContent.BirdResistanceLocusId,new[]{"Br","Br"}));
        var schema=catalog.Schemas.Single(item=>item.Identity==parsnip.Material.Identity.Schema);
        var species=catalog.Species.Single(item=>item.Id==parsnip.Material.Identity.SpeciesId);
        var effects=new[]
        {
            new PhenotypeEffect(BaseOfficialContent.ContinuousHarvestEffectId,1d,
                Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>()),
            new PhenotypeEffect(BaseOfficialContent.BirdResistanceEffectId,1d,
                Array.Empty<string>(),false,Array.Empty<string>(),Array.Empty<string>())
        };
        var casual=CropTraitPresentation.BuildMaterialSections(parsnip,schema,species,catalog,effects,
            ResearchDifficulty.Casual,text,new CropNativeTiming(-1,8));
        var normal=CropTraitPresentation.BuildMaterialSections(parsnip,schema,species,catalog,effects,
            ResearchDifficulty.Normal,text,new CropNativeTiming(-1,8));
        var hard=CropTraitPresentation.BuildMaterialSections(parsnip,schema,species,catalog,effects,
            ResearchDifficulty.Hard,text,new CropNativeTiming(-1,8));
        var hardcore=CropTraitPresentation.BuildMaterialSections(parsnip,schema,species,catalog,effects,
            ResearchDifficulty.Hardcore,text,new CropNativeTiming(-1,8));
        Assert.Equal(2,casual.Count);
        Assert.Equal(2,normal.Count);
        Assert.Equal(2,hard.Count);
        Assert.Empty(hardcore);
        Assert.Equal("Expressed: Ch 2/2",Row(casual[0],text.Text("material.continuous.carrier-label")).Value);
        Assert.Equal(text.Text("codex.state.restricted"),
            Row(hard[0],text.Text("material.continuous.carrier-label")).Value);
        Assert.Equal(text.Text("codex.state.restricted"),
            Row(hard[0],text.Text("material.continuous.potential-label")).Value);
        Assert.Equal(text.Text("codex.state.restricted"),
            Row(hard[1],text.Text("material.bird.potential-label")).Value);
        Assert.DoesNotContain("Ch 2/2",string.Join("\n",hard.SelectMany(section=>
            new[]{section.Header}.Concat(section.Rows.SelectMany(row=>new[]{row.Label,row.Value})))),
            StringComparison.Ordinal);

        var rule=CropTraitPresentation.BuildCodexRuleSection(schema,
            GeneticInfoAccess.TraitConditions,text);
        Assert.NotNull(rule);
        Assert.Equal(2,rule!.Rows.Count);
        Assert.Null(CropTraitPresentation.BuildCodexRuleSection(schema,
            GeneticsVisibility.AccessFor(ResearchDifficulty.Normal),text));
        Assert.Null(CropTraitPresentation.BuildCodexRuleSection(schema,
            GeneticsVisibility.AccessFor(ResearchDifficulty.Hardcore),text));

        var blocked=new[]{
            new PhenotypeEffect(BaseOfficialContent.ContinuousHarvestEffectId,1d,
                Array.Empty<string>(),true,Array.Empty<string>(),Array.Empty<string>()),
            new PhenotypeEffect(BaseOfficialContent.BirdResistanceEffectId,1d,
                Array.Empty<string>(),true,Array.Empty<string>(),Array.Empty<string>())
        };
        Assert.Null(CropTraitRules.EffectValue(blocked,BaseOfficialContent.ContinuousHarvestEffectId));
        Assert.False(CropTraitRules.ContinuousHarvestActive(blocked));
        Assert.Equal(0d,CropTraitRules.BirdResistanceValue(blocked));
        var duplicate=new[]{effects[0],effects[0]};
        Assert.Null(CropTraitRules.EffectValue(duplicate,BaseOfficialContent.ContinuousHarvestEffectId));
        Assert.False(CropTraitRules.ContinuousHarvestActive(duplicate));
    }

    [Fact]
    public void CodexGeneBankAndVarietyDetailsReuseCropTraitSections()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var record=WithGenes(core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId),
            (BaseOfficialContent.ContinuousHarvestLocusId,new[]{"Ch","Ch"}),
            (BaseOfficialContent.BirdResistanceLocusId,new[]{"Br","Br"}));
        var tracked=B2TestSupport.TrackMaterial(core,record,"crop-trait-material");
        var lookup=B2TestSupport.Lookup(tracked);
        var codex=CodexPresentation.BuildMaterial(lookup,"Parsnip Seeds",catalog,core.Query,
            new CodexSaveState(),ResearchDifficulty.Casual,text,"F8",nativeSeasons:Array.Empty<HostCropSeason>());
        Assert.Contains(codex.Detail.Sections,section=>
            section.Header==text.Text("material.section.continuous-harvest"));
        Assert.Contains(codex.Detail.Sections,section=>
            section.Header==text.Text("material.section.bird-resistance"));
        Assert.Contains("Crop traits:",codex.TooltipSuffix,StringComparison.Ordinal);
        Assert.Contains("Continuous Harvest",codex.TooltipSuffix,StringComparison.Ordinal);
        Assert.Contains("Bird Resistance",codex.TooltipSuffix,StringComparison.Ordinal);

        var bank=new HostGeneBankRecord("bank-record",tracked.Record.MaterialId!,1,"(O)472",
            "Parsnip Seeds",0,null,false,lookup);
        var bankView=Assert.Single(GeneBankPresentation.BuildRecords(new[]{bank},catalog,core.Query,
            new CodexSaveState(),ResearchDifficulty.Casual,text));
        Assert.Contains(bankView.Detail.Sections,section=>
            section.Header==text.Text("material.section.continuous-harvest"));
        Assert.Contains(bankView.Detail.Sections,section=>
            section.Header==text.Text("material.section.bird-resistance"));

        var registry=new VarietyRegistry(new VarietySaveState());
        var variety=B9VarietySupport.Register(registry,record,catalog,core.Query,
            "Alpha5 Crop Trait Parsnip",3,B9VarietySupport.IdGenerator(601));
        var detail=VarietyPresentation.BuildDetail(variety,lookup,lookup.ObjectId,"vegetable",catalog,
            core.Query,new CodexSaveState(),ResearchDifficulty.Casual,text,null,null,
            EvaluationAuthority.HostAuthoritative,"alpha5d-save",null,1,Array.Empty<HostCropSeason>());
        Assert.True(detail.Available);
        Assert.Contains(detail.Sections,section=>
            section.Header==text.Text("material.section.continuous-harvest"));
        Assert.Contains(detail.Sections,section=>
            section.Header==text.Text("material.section.bird-resistance"));

        string baseDirectory=B2TestSupport.BaseDirectory();
        foreach(var (file,anchor) in new[]{
                    ("Gameplay/CodexPresentation.cs","CropTraitPresentation.BuildCodexRuleSection"),
                    ("Gameplay/CodexPresentation.cs","CropTraitPresentation.BuildHoverSummary"),
                    ("Gameplay/Varieties/VarietyPresentation.cs","CropTraitPresentation.BuildMaterialSections"),
                    ("Gameplay/EngineeringStructure.cs","CropTraitPresentation.BuildEngineeringSummary"),
                    ("Gameplay/GameteEngineeringViewModel.cs","CropTraitPresentation.BuildEngineeringSummary")
                })
            Assert.Contains(anchor,File.ReadAllText(Path.Combine(
                new[]{baseDirectory}.Concat(file.Split('/')).ToArray())),StringComparison.Ordinal);
    }

    [Fact]
    public void PredictionAndEngineeringExposeContinuousAndBirdProbabilitiesThroughResolvers()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var record=WithGenes(core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId),
            (BaseOfficialContent.ContinuousHarvestLocusId,new[]{"Ch","ch"}),
            (BaseOfficialContent.BirdResistanceLocusId,new[]{"Br","br"}));
        var timing=new CropNativeTiming(-1,8);
        var engine=new BreedingPredictionEngine(core.Query,catalog,BaseBreedingConfig.Default(),text,
            seasonResolver:_=>new[]{HostCropSeason.Spring},timingResolver:_=>timing);
        var parent=new ReproductionParent("parsnip-parent",record);
        var input=new BreedingPredictionInput(B2TestSupport.SelfRule("parsnip"),parent,parent,
            "alpha5d-parent","alpha5d-parent",new CodexSaveState(),ResearchDifficulty.Normal,
            SampleCount:8192,Random:new Random(1234));
        var result=engine.Analyze(input);
        Assert.True(result.Compatible);
        Assert.InRange(Assert.Single(result.ResistanceRows,row=>row.Key=="continuous-harvest-expressed").Probability,
            0.18,0.32);
        Assert.InRange(Assert.Single(result.ResistanceRows,row=>row.Key=="continuous-harvest-carrier").Probability,
            0.38,0.62);
        Assert.InRange(Assert.Single(result.ResistanceRows,row=>row.Key=="bird-resistance-none").Probability,
            0.18,0.32);
        Assert.InRange(Assert.Single(result.ResistanceRows,row=>row.Key=="bird-resistance-partial").Probability,
            0.38,0.62);
        Assert.InRange(Assert.Single(result.ResistanceRows,row=>row.Key=="bird-resistance-immune").Probability,
            0.18,0.32);
        Assert.All(result.ResistanceRows,row=>Assert.Equal("offspring",row.DenominatorKey));
        Assert.Contains(result.ParentSummary,row=>row.Label.Contains("Continuous Harvest",StringComparison.Ordinal));
        Assert.Contains(result.ParentSummary,row=>row.Label.Contains("Bird Resistance",StringComparison.Ordinal));

        var phenotype=new HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus.Known,null,
            new[]{
                new HostEngineeringPhenotypeEffect(BaseOfficialContent.ContinuousHarvestEffectId,
                    new(0,Array.Empty<string>(),false),new(1,Array.Empty<string>(),false),true),
                new HostEngineeringPhenotypeEffect(BaseOfficialContent.RegrowthSpeedEffectId,
                    new(2,Array.Empty<string>(),false),new(2,Array.Empty<string>(),false),false),
                new HostEngineeringPhenotypeEffect(BaseOfficialContent.BirdResistanceEffectId,
                    new(0.6,Array.Empty<string>(),false),new(1,Array.Empty<string>(),false),true)
            });
        var rows=EngineeringStructureBuilder.BuildPredictedTraits(record,phenotype,catalog,
            ResearchDifficulty.Normal,text,new[]{HostCropSeason.Spring},_=>timing);
        string all=string.Join("\n",rows.Select(row=>row.Description));
        Assert.Contains("estimated 6 days",all,StringComparison.Ordinal);
        Assert.Contains("Bird Resistance: 100%: immune to crow damage",all,StringComparison.Ordinal);
    }

    [Fact]
    public void BilingualCropTraitCopyKeepsKeyAndPlaceholderSymmetry()
    {
        string[] files={"default.json","zh.json"};
        var translations=files.Select(file=>
        {
            using var document=JsonDocument.Parse(File.ReadAllText(
                Path.Combine(B2TestSupport.BaseDirectory(),"i18n",file)));
            return document.RootElement.EnumerateObject().ToDictionary(property=>property.Name,
                property=>property.Value.GetString()??string.Empty,StringComparer.Ordinal);
        }).ToArray();
        Assert.Equal(translations[0].Keys.OrderBy(key=>key,StringComparer.Ordinal),
            translations[1].Keys.OrderBy(key=>key,StringComparer.Ordinal));
        string[] keys=
        {
            "tooltip.crop-traits","material.section.continuous-harvest","material.section.bird-resistance",
            "material.continuous.original-label","material.continuous.original-repeat",
            "material.continuous.original-once","material.continuous.original-unknown",
            "material.continuous.ability-label","material.continuous.ability-native",
            "material.continuous.ability-native-inactive",
            "material.continuous.ability-inherited","material.continuous.ability-none",
            "material.continuous.carrier-label","material.continuous.carrier-missing",
            "material.continuous.carrier-expressed","material.continuous.carrier-not-expressed",
            "material.continuous.carrier-unfavorable","material.continuous.period-label",
            "material.continuous.period-native","material.continuous.period-inherited",
            "material.continuous.period-unknown","material.continuous.period-not-applicable",
            "material.continuous.period-unavailable","material.continuous.unavailable-mature",
            "material.continuous.unavailable-period","material.continuous.unavailable-timing",
            "material.continuous.regrowth-label","material.continuous.regrowth-unknown",
            "material.continuous.regrowth-inactive",
            "material.continuous.regrowth-none","material.continuous.regrowth-impact",
            "material.continuous.base-label","material.continuous.base-value",
            "material.continuous.potential-label","material.continuous.potential-native",
            "material.continuous.potential-carrier","material.continuous.potential-unfavorable",
            "material.continuous.potential-engineering","material.continuous.preview-line",
            "material.bird.status-label","material.bird.none","material.bird.partial",
            "material.bird.immune","material.bird.potential-label","material.bird.potential-max",
            "material.bird.potential-partial","material.bird.potential-unfavorable",
            "material.bird.potential-engineering","phenotype.continuous_harvest.active",
            "phenotype.continuous_harvest.inactive","trait.continuous_harvest.rule",
            "trait.bird_resistance.rule","trait.effect.continuous_harvest",
            "trait.effect.continuous_harvest.desc","trait.effect.bird_resistance",
            "trait.effect.bird_resistance.desc","locus.ContinuousHarvest","locus.BirdResistance",
            "breeding.continuous.expressed","breeding.continuous.carrier",
            "workbench.prediction.resistance"
        };
        static string[] Placeholders(string value)=>Regex.Matches(value,@"\{\d+\}")
            .Select(match=>match.Value).Distinct().OrderBy(value=>value,StringComparer.Ordinal).ToArray();
        foreach(var key in keys)
        {
            Assert.True(translations[0].ContainsKey(key),key);
            Assert.True(translations[1].ContainsKey(key),key);
            Assert.False(string.IsNullOrWhiteSpace(translations[0][key]),key);
            Assert.False(string.IsNullOrWhiteSpace(translations[1][key]),key);
            Assert.NotEqual(key,translations[0][key]);
            Assert.NotEqual(key,translations[1][key]);
            Assert.Equal(Placeholders(translations[0][key]),Placeholders(translations[1][key]));
        }
    }

    [Fact]
    public void RuntimeWiringUsesFinalCropDataAndCoordinatesMigrationWrites()
    {
        string baseDirectory=B2TestSupport.BaseDirectory();
        string entry=File.ReadAllText(Path.Combine(baseDirectory,"ModEntry.cs"));
        Assert.Contains("CropTraitSource.Configure",entry,StringComparison.Ordinal);
        Assert.Contains("\"Data/Crops\"",entry,StringComparison.Ordinal);
        Assert.Contains("data.DaysInPhase",entry,StringComparison.Ordinal);
        Assert.Contains("data.RegrowDays",entry,StringComparison.Ordinal);
        Assert.Contains("new CropNativeTiming(data.RegrowDays,mature)",entry,StringComparison.Ordinal);
        Assert.Contains("BaseDefinitionKeyMigrationCoordinator.Begin",entry,StringComparison.Ordinal);
        Assert.Contains("BaseDefinitionKeyMigrationCoordinator.OnHostState",entry,StringComparison.Ordinal);
        Assert.Contains("BaseDefinitionKeyMigrationCoordinator.Reset",entry,StringComparison.Ordinal);
        Assert.Contains("BaseDefinitionKeyMigrationCoordinator.Fail",entry,StringComparison.Ordinal);
        string codex=File.ReadAllText(Path.Combine(baseDirectory,"CodexRuntime.cs"));
        Assert.Contains("DefinitionKeyMigration.MigrateCodex",codex,StringComparison.Ordinal);
        Assert.Contains("BaseDefinitionKeyMigrationCoordinator.ReportCodex",codex,StringComparison.Ordinal);
        Assert.Contains("BaseDefinitionKeyMigrationCoordinator.MigrationFailed",codex,StringComparison.Ordinal);
        string variety=File.ReadAllText(Path.Combine(baseDirectory,"VarietyRuntime.cs"));
        Assert.Contains("DefinitionKeyMigration.MigrateVariety",variety,StringComparison.Ordinal);
        Assert.Contains("BaseDefinitionKeyMigrationCoordinator.ReportVariety",variety,StringComparison.Ordinal);
        Assert.Contains("BaseDefinitionKeyMigrationCoordinator.MigrationFailed",variety,StringComparison.Ordinal);

        string host=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),
            "StardewGenetics.Host","ModEntry.cs"));
        Assert.Contains("DefinitionSaveMigration.Apply",host,StringComparison.Ordinal);
        Assert.Contains("BeginDefinitionMigrationPending",host,StringComparison.Ordinal);
        Assert.Contains("OfficialBaseModId",host,StringComparison.Ordinal);
        Assert.Contains("waitForBase",host,StringComparison.Ordinal);
        Assert.Contains("HostDefinitionMigrationGate.Begin",host,StringComparison.Ordinal);
        Assert.Contains("HostDefinitionMigrationGate.Clear",host,StringComparison.Ordinal);
    }
}
