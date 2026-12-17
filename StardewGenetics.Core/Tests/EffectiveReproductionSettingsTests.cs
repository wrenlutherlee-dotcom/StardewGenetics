using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;
public sealed class EffectiveReproductionSettingsTests
{
    [Fact]
    public void FreezeCapturesExternalSettingsOnce()
    {
        double chance=.2;
        string trigger="birth";
        var core=new GeneticsCore(segregationOptions:_=>new(SegregationMode.SingleGamete,NondisjunctionChance:chance),
            birthMutationTrigger:_=>trigger);
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.Empty(core.ReproductionRules.Register(new("pack.clone","pack.plant",ReproductionMode.Clonal,TransferMode.Direct,Array.Empty<string>())));
        core.FreezeRules();
        chance=.8;trigger="changed";
        core.FreezeRules();
        Assert.Equal(.2,core.FrozenReproductionSettings!.GetSegregation("pack.plant").NondisjunctionChance);
        Assert.Equal("birth",core.FrozenReproductionSettings.GetBirthTrigger("pack.clone"));
    }

    [Fact]
    public void FreezeCapturesRecombinationRateBeforeExternalChanges()
    {
        double rate=1;
        var core=new GeneticsCore(segregationOptions:_=>new(SegregationMode.SingleGamete,
            RecombinationPer100:rate));
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        core.FreezeRules();
        rate=0;
        Assert.Equal(1,core.FrozenReproductionSettings!.GetSegregation("pack.plant").RecombinationPer100);
    }
}
