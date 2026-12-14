using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostCropBindingGuardTests
{
    private static (GeneticsCore Core,LifecycleService Save) Create()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("test.crop.binding",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,1)},
            new[]{new LocusSpec("L",1,0,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("Test.Crop",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("Test.Crop"),"crop-material",1,
            new GeneticTime("game",1),"created");
        return (core,save.Lifecycle);
    }

    [Fact]
    public void PreparesBindingOnlyForActiveSingleIndividualOfMappedSpecies()
    {
        var (_,save)=Create();
        Assert.True(HostCropBindingGuard.TryPrepareNewBinding(null,"save","crop-material",
            "Test.Crop",save.Find,out var encoded));
        Assert.Equal(MaterialBindingStatus.Resolved,
            MaterialBindingCodec.Resolve(encoded,"save",1,save.Find,"Test.Crop",
                GeneticMaterialKind.Individual).Status);
        Assert.False(HostCropBindingGuard.TryPrepareNewBinding("existing","save","crop-material",
            "Test.Crop",save.Find,out _));
        Assert.False(HostCropBindingGuard.TryPrepareNewBinding(null,"save","crop-material",
            "Other.Crop",save.Find,out _));
        Assert.False(HostCropBindingGuard.TryPrepareNewBinding(null,"save","missing-material",
            "Test.Crop",save.Find,out _));
    }

    [Fact]
    public void RejectsBatchOrInactiveMaterialForCropBinding()
    {
        var (core,save)=Create();
        save.Track(core.InitialMaterials.Create("Test.Crop"),"batch",2,
            new GeneticTime("game",2),"batch-created");
        Assert.False(HostCropBindingGuard.TryPrepareNewBinding(null,"save","batch",
            "Test.Crop",save.Find,out _));
        Assert.True(save.ChangeState("crop-material","core.consumed",
            new GeneticTime("game",3),"consumed","test"));
        Assert.False(HostCropBindingGuard.TryPrepareNewBinding(null,"save","crop-material",
            "Test.Crop",save.Find,out _));
    }

    [Fact]
    public void RollbackRequiresExactOriginalModDataPlusNewBinding()
    {
        var original=new Dictionary<string,string>(StringComparer.Ordinal)
            {["other/key"]="preserve-me"};
        const string key="StardewGenetics.Host/material";
        const string encoded="{\"Version\":1,\"SaveId\":\"save\",\"MaterialId\":\"crop\"}";
        var after=HostCropBindingGuard.AddBinding(original,key,encoded);
        Assert.True(HostCropBindingGuard.MatchesNewBinding(original,after,key,encoded));
        Assert.True(HostCropBindingGuard.MatchesOriginal(original,original));
        var changed=after.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        changed["other/key"]="changed";
        Assert.False(HostCropBindingGuard.MatchesNewBinding(original,changed,key,encoded));
        changed=after.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);changed["unexpected"]="mutation";
        Assert.False(HostCropBindingGuard.MatchesNewBinding(original,changed,key,encoded));
        Assert.False(HostCropBindingGuard.MatchesNewBinding(original,original,key,encoded));
    }
}
