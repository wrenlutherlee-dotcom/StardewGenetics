using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class PlantBindingTests
{
    [Fact]
    public void RequiresExplicitPlantMappingAndActiveIndividual()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("stardew","seed",MaterialRoles.Plant,"pack.plant")));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"plant",1,new GeneticTime("game",1),"created");
        var raw=MaterialBindingCodec.Encode(new(1,"save","plant"));
        PlantBindingResult Resolve(string? binding,string objectId="seed",string saveId="save")=>
            PlantBinding.Resolve(binding,saveId,"stardew",objectId,core.Bindings,save.Lifecycle.Find);
        Assert.Equal(PlantBindingStatus.Resolved,Resolve(raw).Status);
        Assert.Equal(PlantBindingStatus.Unbound,Resolve(null).Status);
        Assert.Equal(PlantBindingStatus.UnmappedSpecies,Resolve(raw,"other").Status);
        Assert.Equal(MaterialBindingStatus.ForeignSave,Resolve(raw,"seed","other").Binding!.Status);
        Assert.True(save.Lifecycle.ChangeState("plant","core.stored",new GeneticTime("game",2),"stored","test"));
        Assert.Equal(PlantBindingStatus.Inactive,Resolve(raw).Status);
        // 终态死亡目前不能作为仍占据普通库存槽的合法材料。
        Assert.True(save.Lifecycle.ChangeState("plant","core.dead",new GeneticTime("game",3),"dead","test"));
        Assert.NotEqual(PlantBindingStatus.Resolved,Resolve(raw).Status);
        var address=new InventoryAddress("stardew.inventory","location:Farm","crop:0,0");
        var inventory=new GeneticInventorySnapshot("stardew.inventory",0,
            new[]{new GeneticInventorySlot(address,"plant",1)});
        Assert.False(GeneticInventoryValidation.MatchesLifecycle(inventory,save.Lifecycle));
        Assert.False(save.Lifecycle.ChangeState("plant","core.active",new GeneticTime("game",4),"revive","test"));
    }
}
