using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class GeneticsCoreTests
{
    [Fact]
    public void SharedDefinitionsAndIndependentSaveServices()
    {
        var core=new GeneticsCore(()=>new Random(1));
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var a=core.CreateSave("a");
        var b=core.CreateSave("b");
        var founder=core.InitialMaterials.CreateFounder("Pack.Plant",a.Lineage,"n","f");
        a.Lifecycle.Track(founder,"m",1,new GeneticTime("game",1),"e");
        Assert.Null(b.Lifecycle.Find("m"));
        Assert.NotSame(a.Pollination,b.Pollination);
        Assert.NotSame(a.Operations,b.Operations);
        Assert.NotSame(a.Reproduction,b.Reproduction);
        var restored=core.LoadSave("a",CoreSaveCodec.Encode(a.Export(1)));
        Assert.Equal(ProtectedLoadStatus.Ready,restored.Status);
        Assert.NotNull(restored.State!.Lifecycle.Find("m"));
    }
}
