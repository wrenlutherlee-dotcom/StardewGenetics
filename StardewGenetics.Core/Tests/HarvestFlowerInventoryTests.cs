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
    public void OutputQualitySurvivesPlanSerializationAndIsRestrictedToNewOutput()
    {
        var address=new InventoryAddress("game","player","0");
        var snapshot=new GeneticInventorySnapshot("game",1,Array.Empty<GeneticInventorySlot>());
        var change=new InventorySlotChange(address,null,new(address,"fruit",2))
            {OutputQuality=2};
        var plan=new GeneticInventoryPlan("core.harvest:multi","game",1,new[]{change});
        var restored=JsonSerializer.Deserialize<GeneticInventoryPlan>(
            JsonSerializer.Serialize(plan))!;
        Assert.Equal(2,Assert.Single(restored.Changes).OutputQuality);
        Assert.True(GeneticInventoryValidation.TryProject(snapshot,restored,out _));

        foreach(int invalidQuality in new[]{-1,3,5})
        {
            var invalid=plan with {Changes=new[]{change with {OutputQuality=invalidQuality}}};
            Assert.False(GeneticInventoryValidation.TryProject(snapshot,invalid,out _));
        }
        var modified=plan with {Changes=new[]{change with
        {
            Before=new(address,"old",1),After=new(address,"fruit",1)
        }}};
        Assert.False(GeneticInventoryValidation.TryProject(
            new GeneticInventorySnapshot("game",1,new[]{new GeneticInventorySlot(address,"old",1)}),
            modified,out _));
        var increased=plan with {Changes=new[]{change with
        {
            Before=new(address,"old",1),After=new(address,"old",2)
        }}};
        Assert.True(GeneticInventoryValidation.TryProject(
            new GeneticInventorySnapshot("game",1,new[]{new GeneticInventorySlot(address,"old",1)}),
            increased,out _));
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
