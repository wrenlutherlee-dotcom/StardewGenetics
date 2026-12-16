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

    [Fact]
    public void SplitSourceRequiresExactCanonicalPlan()
    {
        var a=new InventoryAddress("game","player","0");
        var b=new InventoryAddress("game","player","1");
        var snapshot=new GeneticInventorySnapshot("game",1,new[]{new GeneticInventorySlot(a,"source",10)});
        var plan=BatchInventoryPlan.Split("split",snapshot,a,b,"child",3)!;
        Assert.Equal(plan.Changes[0],BatchInventoryPlan.FindSplitSource(snapshot,plan));
        var reversed=new GeneticInventoryPlan(plan.TransactionId,plan.AdapterId,plan.ExpectedRevision,
            plan.Changes.Reverse().ToArray());
        Assert.Null(BatchInventoryPlan.FindSplitSource(snapshot,reversed));
        var changed=new GeneticInventoryPlan(plan.TransactionId,plan.AdapterId,plan.ExpectedRevision,
            new[]{plan.Changes[0],new InventorySlotChange(b,null,new(b,"child",4))});
        Assert.Null(BatchInventoryPlan.FindSplitSource(snapshot,changed));
        var stale=new GeneticInventorySnapshot("game",2,snapshot.Slots);
        Assert.Null(BatchInventoryPlan.FindSplitSource(stale,plan));
    }

    [Fact]
    public void PartialMergeProjectsOnlyTransferredQuantity()
    {
        var a=new InventoryAddress("game","player","0");
        var b=new InventoryAddress("game","player","1");
        var snapshot=new GeneticInventorySnapshot("game",1,new[]{
            new GeneticInventorySlot(a,"source",10),new GeneticInventorySlot(b,"target",8)});
        Assert.Null(BatchInventoryPlan.Merge("tx",snapshot,a,b,"merged",10,0));
        Assert.Null(BatchInventoryPlan.Merge("tx",snapshot,a,b,"merged",10,3));
        Assert.Null(BatchInventoryPlan.Merge("tx",snapshot,a,b,"source",10,2));
        var merge=BatchInventoryPlan.Merge("tx",snapshot,a,b,"merged",10,2);
        Assert.NotNull(merge);
        Assert.True(GeneticInventoryValidation.TryProject(snapshot,merge!,out var result));
        Assert.Equal(new GeneticInventorySlot(a,"source",8),result!.Slots.Single(x=>x.Address==a));
        Assert.Equal(new GeneticInventorySlot(b,"merged",10),result.Slots.Single(x=>x.Address==b));
        Assert.Equal(18,result.Slots.Sum(x=>x.Quantity));
    }
}
