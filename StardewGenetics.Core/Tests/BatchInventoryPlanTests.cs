using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class BatchInventoryPlanTests
{
    [Fact]
    public void SplitAndMergePreserveQuantityAndUniqueIdentity()
    {
        var a=new InventoryAddress("game","player","0");
        var b=new InventoryAddress("game","player","1");
        var snapshot=new GeneticInventorySnapshot("game",1,new[]{new GeneticInventorySlot(a,"old",10)});
        Assert.Null(BatchInventoryPlan.Split("tx",snapshot,a,b,"old",3));
        Assert.Null(BatchInventoryPlan.Split("tx",snapshot,a,b,"new",10));
        var split=BatchInventoryPlan.Split("tx",snapshot,a,b,"new",3);
        Assert.NotNull(split);
        Assert.True(GeneticInventoryValidation.TryProject(snapshot,split!,out var divided));
        Assert.Equal(10,divided!.Slots.Sum(x=>x.Quantity));
        Assert.Equal(7,divided.Slots.Single(x=>x.Address==a).Quantity);
        Assert.Equal(3,divided.Slots.Single(x=>x.Address==b).Quantity);
        Assert.Null(BatchInventoryPlan.Merge("merge",divided,a,b,"merged",9));
        var merge=BatchInventoryPlan.Merge("merge",divided,a,b,"merged",10);
        Assert.NotNull(merge);
        Assert.True(GeneticInventoryValidation.TryProject(divided,merge!,out var combined));
        Assert.Equal(new GeneticInventorySlot(b,"merged",10),Assert.Single(combined!.Slots));
        Assert.False(GeneticInventoryValidation.TryProject(snapshot,merge!,out _));
    }
}
