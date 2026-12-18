using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B4PredictionTests
{
    private static (B4PredictionEnv Env, GeneticRecord Record, ReproductionParent Parent) Setup(
        int ploidy=2,bool randomFailure=false,double recombination=0,int maxCombinations=4096,
        int defaultSamples=2048,int highSamples=8192)
    {
        var env=new B4PredictionEnv(ploidy,randomFailure,recombination,true,maxCombinations,defaultSamples,highSamples);
        string[] a=ploidy==2?new[]{"A","a"}:ploidy==3?new[]{"A","a","a"}:new[]{"A","A","a","a"};
        string[] b=ploidy==2?new[]{"B","b"}:ploidy==3?new[]{"B","b","b"}:new[]{"B","b","b","b"};
        var record=env.Record(("A",a),("B",b));
        return (env,record,new ReproductionParent("parent-1",record));
    }

    [Fact]
    public void ExactSelfingProducesCompleteGenotypePhenotypePloidyAndTargetProbabilities()
    {
        var (env,record,parent)=Setup();
        var state=env.MasterState(ResearchDifficulty.Normal,("mat-1",record));
        var input=env.Input(B4PredictionEnv.SelfRule,parent,parent,state,ResearchDifficulty.Normal,"mat-1",
            targets:new[]{B4PredictionEnv.EffectA,B4PredictionEnv.EffectB});
        var result=env.Engine().Analyze(input);

        Assert.Equal(BreedingPredictionMode.Exact,result.Mode);
        Assert.False(result.IsEstimate);
        Assert.True(result.IsComplete);
        Assert.True(result.Compatible);
        Assert.Equal("1",result.ViableRate?.ToString("0",System.Globalization.CultureInfo.InvariantCulture));
        Assert.Equal(1,result.FertilityRate!.Value,6);
        Assert.Equal(3,result.GenotypeRows.Count);
        Assert.Equal(new[]{0.25,0.25,0.5},result.GenotypeRows.Select(row=>row.Probability)
            .OrderBy(value=>value).ToArray());
        Assert.All(result.GenotypeRows,row=>Assert.Equal("offspring",row.DenominatorKey));
        Assert.Equal(1d,result.GenotypeRows.Sum(row=>row.Probability),6);
        Assert.Equal("2",result.PloidyRows.Single().Key);
        Assert.Equal(1d,result.PloidyRows.Single().Probability,6);
        Assert.Equal(2,result.PhenotypeRows.Count);
        Assert.All(result.PhenotypeRows,row=>Assert.Equal(0.75,row.Probability,6));
        Assert.Equal(0.75,result.TargetCombinationProbability!.Value,6);
        Assert.Single(result.TargetRows);
        Assert.Equal("offspring",result.TargetRows[0].DenominatorKey);
        Assert.Equal(1d,result.OutcomeRows.Sum(row=>row.Probability),6);
        Assert.Equal("attempts",result.OutcomeRows.Single(row=>row.Key=="formed_viable_fertile").DenominatorKey);
        Assert.True(result.ShowGenotype);
        Assert.False(result.ShowChromosome);
        Assert.Empty(result.ChromosomeRows);
        Assert.Empty(result.LinkageRows);

        // Normal hides chromosome structure; Casual shows chromosome/linkage rows.
        var casual=env.MasterState(ResearchDifficulty.Casual,("mat-1",record));
        var visible=env.Engine().Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,casual,
            ResearchDifficulty.Casual,"mat-1"));
        Assert.Equal(BreedingPredictionMode.Exact,visible.Mode);
        Assert.True(visible.ShowChromosome);
        Assert.NotEmpty(visible.ChromosomeRows);
        Assert.NotEmpty(visible.LinkageRows);
        Assert.Equal(1d,visible.ChromosomeRows.Sum(row=>row.Probability),6);
    }

    [Fact]
    public void PredictionUsesAllowedInformationWithoutDetectionAndRestrictedDifficultiesExposeNoHiddenProbabilities()
    {
        var (env,record,parent)=Setup();
        var untestedState=new CodexSaveState();
        string beforeUntested=CodexSaveStateCodec.Encode(untestedState);
        var normalUntested=env.Engine().Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,
            untestedState,ResearchDifficulty.Normal,"mat-1",
            targets:new[]{B4PredictionEnv.EffectA}));
        Assert.Equal(BreedingPredictionMode.Exact,normalUntested.Mode);
        Assert.True(normalUntested.IsComplete);
        Assert.True(normalUntested.Compatible);
        Assert.Equal(3,normalUntested.GenotypeRows.Count);
        Assert.NotEmpty(normalUntested.PhenotypeRows);
        Assert.Single(normalUntested.PloidyRows);
        Assert.Single(normalUntested.TargetRows);
        Assert.Equal(1d,normalUntested.ViableRate!.Value,6);
        Assert.Equal(0.75,normalUntested.TargetCombinationProbability!.Value,6);
        Assert.True(normalUntested.ShowGenotype);
        Assert.False(normalUntested.ShowChromosome);
        Assert.Empty(normalUntested.ChromosomeRows);
        Assert.Equal(beforeUntested,CodexSaveStateCodec.Encode(untestedState));
        Assert.Empty(untestedState.Detections);
        Assert.Empty(untestedState.Genotypes);
        Assert.Empty(untestedState.Contributions);

        var state=env.MasterState(ResearchDifficulty.Hard,("mat-1",record));
        var hard=env.Engine().Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Hard,"mat-1",targets:new[]{B4PredictionEnv.EffectA}));
        Assert.Equal(BreedingPredictionMode.Restricted,hard.Mode);
        Assert.Equal("difficulty_hard",hard.ReasonCode);
        Assert.True(hard.Compatible);
        Assert.NotEmpty(hard.ParentSummary);
        Assert.Empty(hard.OutcomeRows);
        Assert.Empty(hard.GenotypeRows);
        Assert.Empty(hard.PhenotypeRows);
        Assert.Empty(hard.PloidyRows);
        Assert.Empty(hard.TargetRows);
        Assert.Null(hard.ViableRate);
        Assert.Null(hard.TargetCombinationProbability);
        Assert.False(hard.IsComplete);
        Assert.DoesNotContain(hard.ParentSummary,row=>row.Value.Contains("A / a",StringComparison.Ordinal));

        var hardcoreState=env.MasterState(ResearchDifficulty.Hardcore,("mat-1",record));
        var hardcore=env.Engine().Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,hardcoreState,
            ResearchDifficulty.Hardcore,"mat-1",targets:new[]{B4PredictionEnv.EffectA}));
        Assert.Equal(BreedingPredictionMode.Restricted,hardcore.Mode);
        Assert.Equal("difficulty_hardcore",hardcore.ReasonCode);
        Assert.NotEmpty(hardcore.ParentSummary);
        Assert.Empty(hardcore.OutcomeRows);
        Assert.Empty(hardcore.GenotypeRows);
        Assert.Empty(hardcore.PhenotypeRows);
        Assert.Empty(hardcore.TargetRows);
        Assert.Null(hardcore.ViableRate);
        Assert.Null(hardcore.TargetCombinationProbability);
        Assert.DoesNotContain(hardcore.ParentSummary,row=>row.Value.Contains("%",StringComparison.Ordinal));
    }

    [Fact]
    public void RecombinationFallsBackToMonteCarloWithBoundedIndependentSamples()
    {
        var (env,record,parent)=Setup(recombination:0.2,defaultSamples:4096);
        var state=env.MasterState(ResearchDifficulty.Casual,("mat-1",record));
        string before=CodexSaveStateCodec.Encode(state);
        var input=env.Input(B4PredictionEnv.SelfRule,parent,parent,state,ResearchDifficulty.Casual,"mat-1",
            targets:new[]{B4PredictionEnv.EffectA,B4PredictionEnv.EffectB},samples:4096,random:new Random(42));
        var result=env.Engine().Analyze(input);

        Assert.Equal(BreedingPredictionMode.Approximate,result.Mode);
        Assert.True(result.IsEstimate);
        Assert.True(result.IsComplete);
        Assert.Equal("core.prediction.interaction_rule",result.ReasonCode);
        Assert.Equal(4096,result.RequestedSamples);
        Assert.Equal(4096,result.ValidSamples);
        Assert.Contains("4096",result.UncertaintyNote);
        Assert.NotEmpty(result.GenotypeRows);
        Assert.NotEmpty(result.PhenotypeRows);
        Assert.NotEmpty(result.ChromosomeRows);
        Assert.InRange(result.TargetCombinationProbability!.Value,0.45,0.85);
        Assert.Equal(1d,result.OutcomeRows.Sum(row=>row.Probability),6);
        Assert.Equal(1d,result.GenotypeRows.Sum(row=>row.Probability),6);
        Assert.Equal(result.TargetCombinationProbability.Value,result.TargetRows.Single().Probability,6);
        Assert.Equal(before,CodexSaveStateCodec.Encode(state));
        Assert.Equal(record.Material.Genes["A"],parent.Record.Material.Genes["A"]);

        var repeat=env.Engine().Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Casual,"mat-1",targets:new[]{B4PredictionEnv.EffectA,B4PredictionEnv.EffectB},
            samples:4096,random:new Random(42)));
        Assert.Equal(result.TargetCombinationProbability,repeat.TargetCombinationProbability);
        Assert.Equal(result.GenotypeRows.Select(row=>row.Key),repeat.GenotypeRows.Select(row=>row.Key));
    }

    [Fact]
    public void LimitExceededFallsBackToMonteCarloDefaultAndHighPrecisionBudgets()
    {
        var (env,record,parent)=Setup(maxCombinations:1,defaultSamples:2048,highSamples:8192);
        var state=env.MasterState(ResearchDifficulty.Normal,("mat-1",record));
        var defaultResult=env.Engine().Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Normal,"mat-1",random:new Random(7)));
        Assert.Equal(BreedingPredictionMode.Approximate,defaultResult.Mode);
        Assert.Equal("core.prediction.combination_limit",defaultResult.ReasonCode);
        Assert.Equal(2048,defaultResult.RequestedSamples);
        Assert.Equal(2048,defaultResult.ValidSamples);
        Assert.Equal(1,defaultResult.MaxCombinations);
        Assert.Equal(1d,defaultResult.OutcomeRows.Sum(row=>row.Probability),6);

        var high=env.Engine().Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Normal,"mat-1",samples:8192,random:new Random(8)));
        Assert.Equal(BreedingPredictionMode.Approximate,high.Mode);
        Assert.Equal(8192,high.ValidSamples);
        Assert.Contains("8192",high.UncertaintyNote);
    }

    [Fact]
    public void RandomDevelopmentFailureReportsViabilityDenominatorsAndStatisticalNumerics()
    {
        var (env,record,parent)=Setup(randomFailure:true);
        var state=env.MasterState(ResearchDifficulty.Casual,("mat-1",record));
        var result=env.Engine().Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Casual,"mat-1",samples:8192,random:new Random(99)));
        Assert.Equal(BreedingPredictionMode.Approximate,result.Mode);
        Assert.Equal("core.prediction.random_development",result.ReasonCode);
        Assert.InRange(result.ViableRate!.Value,0.68,0.82);
        Assert.Equal(1d,result.OutcomeRows.Sum(row=>row.Probability),6);
        Assert.Contains(result.OutcomeRows,row=>row.Key=="formed_nonviable");
        Assert.Contains(result.OutcomeRows,row=>row.Key=="formed_viable_fertile");
        Assert.Equal(1d,result.GenotypeRows.Sum(row=>row.Probability),6);
        Assert.Equal(3,result.GenotypeRows.Count);
        var genotypeProbabilities=result.GenotypeRows.Select(row=>row.Probability).OrderBy(value=>value).ToArray();
        Assert.InRange(genotypeProbabilities[0],0.20,0.30);
        Assert.InRange(genotypeProbabilities[1],0.20,0.30);
        Assert.InRange(genotypeProbabilities[2],0.44,0.56);
        Assert.Equal(1d,result.FertilityRate!.Value,2);
    }

    [Fact]
    public void PolyploidStrawberryAndTriploidGrapeShapesAreHandledByExactOrSimulationPath()
    {
        var (tetra,record4,parent4)=Setup(ploidy:4);
        var state4=tetra.MasterState(ResearchDifficulty.Normal,("mat-4",record4));
        var exact=tetra.Engine().Analyze(tetra.Input(B4PredictionEnv.SelfRule,parent4,parent4,state4,
            ResearchDifficulty.Normal,"mat-4"));
        Assert.Equal(BreedingPredictionMode.Exact,exact.Mode);
        Assert.Equal("4",exact.PloidyRows.Single().Key);
        Assert.Equal(1d,exact.PloidyRows.Single().Probability,6);
        Assert.Equal(1d,exact.GenotypeRows.Sum(row=>row.Probability),6);

        var (tri,record3,parent3)=Setup(ploidy:3);
        var state3=tri.MasterState(ResearchDifficulty.Normal,("mat-3",record3));
        var estimated=tri.Engine().Analyze(tri.Input(B4PredictionEnv.SelfRule,parent3,parent3,state3,
            ResearchDifficulty.Normal,"mat-3",samples:2048,random:new Random(17)));
        Assert.Equal(BreedingPredictionMode.Approximate,estimated.Mode);
        Assert.Equal("core.prediction.segregation_rule",estimated.ReasonCode);
        Assert.NotEmpty(estimated.PloidyRows);
        Assert.Equal(1d,estimated.PloidyRows.Sum(row=>row.Probability),6);
        Assert.Equal(2048,estimated.ValidSamples);
    }

    [Fact]
    public void ZeroSampleAndIncompatibleParentsNeverDivideByZeroOrFakeDistributions()
    {
        var (env,record,parent)=Setup(recombination:0.1);
        var state=env.MasterState(ResearchDifficulty.Normal,("mat-1",record));
        var zero=env.Engine().Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Normal,"mat-1",samples:0,random:new Random(3)));
        Assert.Equal(BreedingPredictionMode.Approximate,zero.Mode);
        Assert.Equal(1,zero.RequestedSamples);
        Assert.Equal(1,zero.ValidSamples);
        Assert.True(double.IsFinite(zero.ViableRate!.Value));
        Assert.True(zero.FertilityRate==null||double.IsFinite(zero.FertilityRate.Value));

        var unknownRule=env.Engine().Analyze(env.Input("missing-rule",parent,parent,state,
            ResearchDifficulty.Normal,"mat-1"));
        Assert.Equal(BreedingPredictionMode.Restricted,unknownRule.Mode);
        Assert.False(unknownRule.Compatible);
        Assert.Empty(unknownRule.GenotypeRows);
        Assert.Null(unknownRule.ViableRate);
    }

    [Fact]
    public void CacheKeyCoversParentKnowledgeDifficultyRulesAndIsBounded()
    {
        var (env,record,parent)=Setup();
        var state=env.MasterState(ResearchDifficulty.Normal,("mat-1",record));
        var baseline=env.Input(B4PredictionEnv.SelfRule,parent,parent,state,ResearchDifficulty.Normal,"mat-1",
            targets:new[]{B4PredictionEnv.EffectA},samples:2048,saveGeneration:1,codexRevision:2);
        string key=BreedingPredictionEngine.CacheKey(baseline,env.Catalog,env.Config);
        Assert.Equal(key,BreedingPredictionEngine.CacheKey(baseline,env.Catalog,env.Config));
        Assert.NotEqual(key,BreedingPredictionEngine.CacheKey(baseline with{SampleCount=8192},env.Catalog,env.Config));
        Assert.NotEqual(key,BreedingPredictionEngine.CacheKey(baseline with{Difficulty=ResearchDifficulty.Hard},env.Catalog,env.Config));
        Assert.NotEqual(key,BreedingPredictionEngine.CacheKey(baseline with{CodexRevision=3},env.Catalog,env.Config));
        Assert.NotEqual(key,BreedingPredictionEngine.CacheKey(baseline with{SaveGeneration=2},env.Catalog,env.Config));
        Assert.NotEqual(key,BreedingPredictionEngine.CacheKey(baseline with{TargetEffectIds=new[]{B4PredictionEnv.EffectB}},
            env.Catalog,env.Config));
        Assert.NotEqual(key,BreedingPredictionEngine.CacheKey(baseline with{FirstMaterialId="mat-2"},env.Catalog,env.Config));
        var changed=env.Record(("A",new[]{"A","A"}),("B",new[]{"B","b"}));
        var changedParent=new ReproductionParent("parent-1",changed);
        Assert.False(key==BreedingPredictionEngine.CacheKey(baseline with{First=changedParent,Second=changedParent},env.Catalog,env.Config));

        var cache=new BreedingPredictionCache(2);
        var result=new BreedingPredictionResult {Mode=BreedingPredictionMode.Restricted};
        cache.Set("a",result);cache.Set("b",result);cache.Set("c",result);
        Assert.Equal(2,cache.Count);
        Assert.False(cache.TryGet("a",out _));
        Assert.True(cache.TryGet("c",out _));
    }

    [Fact]
    public void PredictionDoesNotMutateProductionStateOrUseProductionRandom()
    {
        var (env,record,parent)=Setup(recombination:0.15);
        var state=env.MasterState(ResearchDifficulty.Normal,("mat-1",record));
        var productionRandom=new Random(12345);
        int expected=productionRandom.Next();
        var productionRandomAgain=new Random(12345);
        Assert.Equal(expected,productionRandomAgain.Next());
        int expectedSecond=productionRandomAgain.Next();
        string before=CodexSaveStateCodec.Encode(state);
        var result=env.Engine().Analyze(env.Input(B4PredictionEnv.SelfRule,parent,parent,state,
            ResearchDifficulty.Normal,"mat-1",samples:128,random:new Random(1)));
        Assert.Equal(BreedingPredictionMode.Approximate,result.Mode);
        Assert.Equal(before,CodexSaveStateCodec.Encode(state));
        Assert.Equal(expectedSecond,productionRandom.Next());
        Assert.Equal(record.Lineage,parent.Record.Lineage);
        Assert.Equal(record.Material.Genes["A"],parent.Record.Material.Genes["A"]);
    }
}
