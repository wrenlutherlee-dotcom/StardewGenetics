using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class MaterialBindingTests
{
    [Fact]
    public void BindingRequiresCurrentSaveAndMatchingTrackedMaterial()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"batch",3,new GeneticTime("game",1),"created");
        var raw=MaterialBindingCodec.Encode(new(1,"save","batch"));
        MaterialBindingResult Read(string? value,string id="save",int quantity=3,string? species=null,GeneticMaterialKind? kind=null)
            =>MaterialBindingCodec.Resolve(value,id,quantity,save.Lifecycle.Find,species,kind);
        Assert.Equal(MaterialBindingStatus.Unbound,Read(null).Status);
        Assert.Equal(MaterialBindingStatus.Invalid,Read("").Status);
        Assert.Equal(MaterialBindingStatus.ForeignSave,Read(raw,"other").Status);
        Assert.Equal(MaterialBindingStatus.Missing,Read(MaterialBindingCodec.Encode(new(1,"save","missing"))).Status);
        Assert.Equal(MaterialBindingStatus.QuantityMismatch,Read(raw,quantity:2).Status);
        Assert.Equal(MaterialBindingStatus.SpeciesMismatch,Read(raw,species:"other").Status);
        Assert.Equal(MaterialBindingStatus.KindMismatch,Read(raw,kind:GeneticMaterialKind.Gamete).Status);
        Assert.Equal(MaterialBindingStatus.Resolved,Read(raw).Status);
        Assert.True(save.Lifecycle.ChangeState("batch","core.consumed",new GeneticTime("game",2),"consume","test"));
        Assert.Equal(MaterialBindingStatus.Inactive,Read(raw).Status);
    }
}
