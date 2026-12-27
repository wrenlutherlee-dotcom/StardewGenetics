using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>Alpha.5-E：季节抗性、耐旱、持续收获与抗鸟害在真实官方表型上的联合回归。</summary>
public sealed class Alpha5EJointRegressionTests
{
    private const string Owner="StardewGenetics.Base";
    private const string Parsnip=Owner+".species.crop.parsnip";
    private const string ColdEffect=Owner+".effect.cold_resistance";
    private const string HeatEffect=Owner+".effect.heat_resistance";
    private const string DroughtEffect=Owner+".effect.drought_resistance";
    private const string ContinuousEffect=Owner+".effect.continuous_harvest";
    private const string BirdEffect=Owner+".effect.bird_resistance";

    private static GeneticsCore LoadOfficial()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null&&!File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))
            directory=directory.Parent;
        Assert.NotNull(directory);
        var json=File.ReadAllText(Path.Combine(directory!.FullName,"StardewGenetics.Base","assets","genetics.json"));
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(Owner,json)});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        HostEffectContracts.Register(core);
        core.FreezeRules();
        return core;
    }

    private static GeneticRecord WithLocus(GeneticsCore core,GeneticRecord record,
        string locusId,string allele)
    {
        var schema=core.Query.GetCatalog().Schemas.Single(item=>item.Identity==record.Material.Identity.Schema);
        var locus=schema.Loci.Single(item=>item.Id==locusId);
        int copies=record.Material.Chromosomes.TryGetValue(locus.Chromosome,out int explicitCopies)
            ?explicitCopies:record.Material.Ploidy;
        var genes=record.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var indices=record.Material.CopyIndices.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        genes[locusId]=Array.AsReadOnly(Enumerable.Repeat(allele,copies).ToArray());
        indices[locusId]=Array.AsReadOnly(Enumerable.Range(0,copies).ToArray());
        return record with
        {
            Material=record.Material with
            {
                Genes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                CopyIndices=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
            }
        };
    }

    [Fact]
    public void OfficialParsnipCombinesSeasonDroughtContinuousHarvestAndBirdResistanceAcrossGenerations()
    {
        var core=LoadOfficial();
        var species=core.Query.GetCatalog().Species.Single(item=>item.Id==Parsnip);
        var record=core.InitialMaterials.Create(Parsnip);
        record=WithLocus(core,record,"Cold","C");
        record=WithLocus(core,record,"Heat","T");
        record=WithLocus(core,record,"Drought","D");
        record=WithLocus(core,record,"ContinuousHarvest","Ch");
        record=WithLocus(core,record,"BirdResistance","Br");
        Assert.Empty(core.Query.Validate(record));
        var effects=core.Query.EvaluatePhenotype(record);
        double Value(string id)=>effects.Single(effect=>effect.EffectId==id).NumericValue!.Value;
        Assert.Equal(1d,Value(ColdEffect));
        Assert.Equal(1d,Value(HeatEffect));
        Assert.Equal(1d,Value(DroughtEffect));
        Assert.Equal(1d,Value(ContinuousEffect));
        Assert.Equal(1d,Value(BirdEffect));

        var continuousIds=new HashSet<string>(StringComparer.Ordinal){ContinuousEffect};
        var birdIds=new HashSet<string>(StringComparer.Ordinal){BirdEffect};
        Assert.True(HostHarvestTraits.SelectContinuousHarvest(effects,continuousIds));
        Assert.Equal(1d,HostHarvestTraits.SelectBirdResistance(effects,birdIds));
        var resume=HostHarvestTraits.ResolveRegrowthDays(-1,new[]{4,4},
            new HostHarvestTraitValues(null,2d,true),out bool applied,out var reason);
        Assert.True(applied,reason);
        Assert.Equal(6,resume);

        var policy=new HostCropEnvironmentPolicyDefinition(ColdEffect,HeatEffect,DroughtEffect,
            new[]{
                new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring,HostCropSeasonMask.Summer,
                    HostCropToleranceKind.Heat,0.50,0.75),
                new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring,HostCropSeasonMask.Winter,
                    HostCropToleranceKind.Cold,0.50,0.75)
            },
            new[]{new HostCropDroughtProtectionRule(0.60,1),new HostCropDroughtProtectionRule(1.00,2)},
            "Alpha5E official policy");
        Assert.True(HostCropEnvironmentRules.IsValidPolicy(policy));
        var readings=HostCropEnvironment.ReadValues(core.Phenotypes,record,new[]{policy});
        Assert.Single(readings);
        Assert.Equal(1d,readings[0].Values.HeatTolerance);
        Assert.Equal(1d,readings[0].Values.ColdTolerance);
        Assert.Equal(1d,readings[0].Values.DroughtTolerance);
        Assert.True(HostCropEnvironment.AllowsSeason(readings,new[]{HostCropSeason.Spring},
            HostCropSeason.Summer,false,false));
        Assert.True(HostCropEnvironment.AllowsSeason(readings,new[]{HostCropSeason.Spring},
            HostCropSeason.Summer,true,false));
        Assert.True(HostCropEnvironment.AllowsSeason(readings,new[]{HostCropSeason.Spring},
            HostCropSeason.Winter,false,false));
        Assert.True(HostCropEnvironment.AllowsSeason(readings,new[]{HostCropSeason.Spring},
            HostCropSeason.Winter,true,false));
        int protection=HostCropEnvironment.DroughtProtectionDays(readings);
        Assert.Equal(2,protection);
        var day1=HostCropEnvironment.AdvanceDrought(null,false,"save-joint","crop-joint",1,true,false,
            protection);
        Assert.True(day1.AllowGrowth);
        Assert.Equal(1,day1.NextState!.ConsecutiveDryDays);
        var day2=HostCropEnvironment.AdvanceDrought(day1.NextState,false,"save-joint","crop-joint",2,true,false,
            protection);
        Assert.True(day2.AllowGrowth);
        Assert.Equal(2,day2.NextState!.ConsecutiveDryDays);
        var day3=HostCropEnvironment.AdvanceDrought(day2.NextState,false,"save-joint","crop-joint",3,true,false,
            protection);
        Assert.False(day3.AllowGrowth);
        Assert.Equal(3,day3.NextState!.ConsecutiveDryDays);
        var watered=HostCropEnvironment.AdvanceDrought(day3.NextState,false,"save-joint","crop-joint",4,true,true,
            protection);
        Assert.True(watered.AllowGrowth);
        Assert.Null(watered.NextState);

        var self=core.ReproductionRules.ForSpecies(species.Id)
            .Single(rule=>rule.Mode==ReproductionMode.SelfFertilization);
        var current=record;
        for(int generation=0;generation<3;generation++)
        {
            var parent=new ReproductionParent("joint-"+generation,current);
            var offspring=core.Query.SimulateReproduction(self.Id,parent,parent,new Random(100+generation));
            Assert.Equal(ReproductionStatus.Formed,offspring.Status);
            Assert.NotNull(offspring.Offspring);
            current=offspring.Offspring!;
            var inherited=core.Query.EvaluatePhenotype(current);
            Assert.True(HostHarvestTraits.SelectContinuousHarvest(inherited,continuousIds));
            Assert.Equal(1d,HostHarvestTraits.SelectBirdResistance(inherited,birdIds));
            Assert.Equal(1d,inherited.Single(effect=>effect.EffectId==HeatEffect).NumericValue);
            Assert.Equal(1d,inherited.Single(effect=>effect.EffectId==DroughtEffect).NumericValue);
        }
    }
}
