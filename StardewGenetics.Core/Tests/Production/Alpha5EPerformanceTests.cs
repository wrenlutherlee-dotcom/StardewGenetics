using System.Diagnostics;
using System.Globalization;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Diagnostics;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;
using Xunit.Abstractions;

namespace StardewGenetics.Tests;

/// <summary>Alpha.5-E 可执行自动化基准：只测纯逻辑热点并输出耗时、分配与诊断计数，不代替真实游戏帧时间。</summary>
public sealed class Alpha5EPerformanceTests
{
    private readonly ITestOutputHelper output;
    public Alpha5EPerformanceTests(ITestOutputHelper output)=>this.output=output;

    private const string Owner="StardewGenetics.Base";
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

    private static PolicySetup Setup(GeneticsCore core)
    {
        var record=core.InitialMaterials.Create(Owner+".species.crop.parsnip");
        record=WithLocus(core,record,"Heat","T");
        record=WithLocus(core,record,"Drought","D");
        record=WithLocus(core,record,"ContinuousHarvest","Ch");
        record=WithLocus(core,record,"BirdResistance","Br");
        var policy=new HostCropEnvironmentPolicyDefinition(ColdEffect,HeatEffect,DroughtEffect,
            new[]{
                new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring,HostCropSeasonMask.Summer,
                    HostCropToleranceKind.Heat,0.50,0.75),
                new HostCropSeasonExtensionRule(HostCropSeasonMask.Spring,HostCropSeasonMask.Winter,
                    HostCropToleranceKind.Cold,0.50,0.75)
            },
            new[]{new HostCropDroughtProtectionRule(0.60,1),new HostCropDroughtProtectionRule(1.00,2)},
            "Alpha5E perf policy");
        return new(record,policy,core.Query.EvaluatePhenotype(record));
    }

    private sealed record PolicySetup(StardewGenetics.Core.Contracts.GeneticRecord Record,
        HostCropEnvironmentPolicyDefinition Policy,
        IReadOnlyList<StardewGenetics.Core.Expression.PhenotypeEffect> Effects);

    private static StardewGenetics.Core.Contracts.GeneticRecord WithLocus(GeneticsCore core,
        StardewGenetics.Core.Contracts.GeneticRecord record,string locusId,string allele)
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
    public void Alpha5CropEnvironmentAndHarvestTraitsScaleAt15_100_1000Crops()
    {
        var core=LoadOfficial();
        var setup=Setup(core);
        var continuousIds=new HashSet<string>(StringComparer.Ordinal){ContinuousEffect};
        var birdIds=new HashSet<string>(StringComparer.Ordinal){BirdEffect};
        int sink=0;
        void DailySweep(int crops)
        {
            for(int index=0;index<crops;index++)
            {
                var readings=HostCropEnvironment.ReadValues(core.Phenotypes,setup.Record,new[]{setup.Policy});
                if(HostCropEnvironment.AllowsSeason(readings,new[]{HostCropSeason.Spring},
                        HostCropSeason.Summer,false,false))sink++;
                sink+=HostCropEnvironment.DroughtProtectionDays(readings);
                var advance=HostCropEnvironment.AdvanceDrought(null,false,"save-perf","crop-"+index,1,true,
                    false,2);
                if(advance.AllowGrowth)sink++;
            }
        }
        void HarvestTraitSweep(int crops)
        {
            for(int index=0;index<crops;index++)
            {
                if(HostHarvestTraits.SelectContinuousHarvest(setup.Effects,continuousIds))sink++;
                if(HostHarvestTraits.SelectBirdResistance(setup.Effects,birdIds) is double resistance&&
                    resistance>0d)sink++;
                int? days=HostHarvestTraits.CalculateContinuousHarvestRegrowthDays(8,2d);
                if(days.HasValue)sink++;
            }
        }
        DailySweep(1);
        HarvestTraitSweep(1);
        foreach(int crops in new[]{15,100,1000})
        {
            bool perf=PerformanceDiagnostics.Enabled;
            if(perf)PerformanceDiagnostics.Reset();
            long before=GC.GetAllocatedBytesForCurrentThread();
            var stopwatch=Stopwatch.StartNew();
            DailySweep(crops);
            stopwatch.Stop();
            long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            string diagnostics=perf?PerformanceDiagnostics.Snapshot(reset:true):"disabled";
            output.WriteLine(FormattableString.Invariant(
                $"daily crops={crops} ms={stopwatch.Elapsed.TotalMilliseconds:0.###} allocatedBytes={allocated} phenotypeEvaluations={crops} diagnostics={diagnostics}"));
            Assert.True(stopwatch.Elapsed<TimeSpan.FromSeconds(30),$"daily {crops} exceeded 30s");
            Assert.True(allocated<512L*1024*1024,$"daily {crops} allocated too much");

            before=GC.GetAllocatedBytesForCurrentThread();
            stopwatch.Restart();
            HarvestTraitSweep(crops);
            stopwatch.Stop();
            allocated=GC.GetAllocatedBytesForCurrentThread()-before;
            output.WriteLine(FormattableString.Invariant(
                $"harvest-traits crops={crops} ms={stopwatch.Elapsed.TotalMilliseconds:0.###} allocatedBytes={allocated} phenotypeEvaluations=0 precomputedEffects=1"));
            Assert.True(stopwatch.Elapsed<TimeSpan.FromSeconds(10),$"trait selectors {crops} exceeded 10s");
        }
        Assert.True(sink>0);
    }
}
