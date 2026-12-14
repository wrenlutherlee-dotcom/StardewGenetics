using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class GeneticInventoryTests
{
    [Fact]
    public void MovePreservesIdentityAndRejectsStaleOrDuplicatedSlots()
    {
        var a=new InventoryAddress("adapter","bag","1");
        var b=new InventoryAddress("adapter","chest","2");
        var old=new GeneticInventorySlot(a,"material",5);
        var moved=old with {Address=b};
        var snapshot=new GeneticInventorySnapshot("adapter",2,new[]{old});
        var plan=new GeneticInventoryPlan("tx","adapter",2,new[]{
            new InventorySlotChange(a,old,null),new InventorySlotChange(b,null,moved)});
        Assert.True(GeneticInventoryValidation.TryProject(snapshot,plan,out var next));
        Assert.Equal(moved,Assert.Single(next!.Slots));
        Assert.Equal(3,next.Revision);
        Assert.False(GeneticInventoryValidation.TryProject(next,plan,out _));
        Assert.False(GeneticInventoryValidation.TryProject(snapshot,plan with {
            Changes=new[]{new InventorySlotChange(b,null,moved)}},out _));
    }
}
