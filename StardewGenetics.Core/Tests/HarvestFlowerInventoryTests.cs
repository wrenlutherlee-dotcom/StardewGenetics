using StardewGenetics.Core.Integration;
using System.Text.Json;

namespace StardewGenetics.Tests;
public sealed class HarvestFlowerInventoryTests
{
    [Fact]
    public void ColorSurvivesPlanSerializationAndProjectsBatch()
    {
        var address=new InventoryAddress("game","player","0");
        var snapshot=new GeneticInventorySnapshot("game",1,Array.Empty<GeneticInventorySlot>());
        var color=new FlowerColor(255,12,34);
        var change=new InventorySlotChange(address,null,new(address,"flower",5)){OutputFlowerColor=color};
        var plan=new GeneticInventoryPlan("core.harvest.flower:test","game",1,new[]{change});
        var restored=JsonSerializer.Deserialize<GeneticInventoryPlan>(JsonSerializer.Serialize(plan))!;
        Assert.Equal(color,Assert.Single(restored.Changes).OutputFlowerColor);
        Assert.True(GeneticInventoryValidation.TryProject(snapshot,restored,out var projected));
        Assert.Equal(5,Assert.Single(projected!.Slots).Quantity);
    }

    [Fact]
    public void ColorCannotBeAttachedToExistingOrRemovedSlot()
    {
        var address=new InventoryAddress("game","player","0");
        var slot=new GeneticInventorySlot(address,"flower",5);
        var snapshot=new GeneticInventorySnapshot("game",1,new[]{slot});
        var color=new FlowerColor(255,0,0);
        foreach(var after in new GeneticInventorySlot?[]{null,slot with {Quantity=4}})
        {
            var change=new InventorySlotChange(address,slot,after){OutputFlowerColor=color};
            var plan=new GeneticInventoryPlan("tx","game",1,new[]{change});
            Assert.False(GeneticInventoryValidation.TryProject(snapshot,plan,out _));
        }
    }
}
