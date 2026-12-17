namespace StardewGenetics.Base.Tests;

public sealed class B3PRegressionTests
{
    [Fact]
    public void SaveRetryGateKeepsDirtyStateOnFailureSuppressesRetriesAndClearsOnSuccess()
    {
        var gate=new SaveRetryGate(300);
        Assert.False(gate.Dirty);
        Assert.False(gate.ShouldAttempt(0));

        gate.MarkDirty(10);
        Assert.True(gate.Dirty);
        Assert.True(gate.ShouldAttempt(10));

        Assert.True(gate.MarkFailure(10));
        Assert.True(gate.Dirty);
        Assert.True(gate.FailureLogged);
        Assert.Equal(1,gate.FailureCount);
        Assert.False(gate.ShouldAttempt(10));
        Assert.False(gate.ShouldAttempt(309));
        Assert.True(gate.ShouldAttempt(310));
        Assert.False(gate.MarkFailure(310));
        Assert.Equal(2,gate.FailureCount);
        Assert.False(gate.ShouldAttempt(400));

        gate.ForceAttempt();
        Assert.True(gate.ShouldAttempt(400));
        Assert.True(gate.MarkSuccess());
        Assert.False(gate.Dirty);
        Assert.False(gate.FailureLogged);
        Assert.Equal(0,gate.FailureCount);
        Assert.False(gate.ShouldAttempt(9999));

        gate.MarkDirty(500);
        Assert.True(gate.ShouldAttempt(500));
        Assert.False(gate.MarkSuccess());
        gate.Abandon();
        Assert.False(gate.Dirty);
    }

    [Fact]
    public void HoverTrackerExpiresByGameTicksAndClearsOnClockRollback()
    {
        long now=100;
        var tracker=new HoverTracker(()=>now);
        var item=new object();
        tracker.Set(item);
        Assert.Same(item,tracker.Recent(60));
        now=160;
        Assert.Same(item,tracker.Recent(60));
        now=161;
        Assert.Null(tracker.Recent(60));

        tracker.Set(item);
        now=50;
        Assert.Null(tracker.Recent(60));
        Assert.Null(tracker.Recent(60));

        tracker.Set(item);
        now=100;
        tracker.Set(null);
        Assert.Same(item,tracker.Recent(60));
        tracker.Clear();
        Assert.Null(tracker.Recent(60));
    }

    [Fact]
    public void InspectCacheInvalidatesOnSignatureHostRevisionStateVersionOrReferenceChange()
    {
        var cache=new InspectCache<object>();
        var first=new object();
        var second=new object();
        cache.Set(first,"sig-a",1,1,"Suffix A");
        Assert.True(cache.TryGet(first,"sig-a",1,1,out var value));
        Assert.Equal("Suffix A",value);
        Assert.Equal(1,cache.Count);

        Assert.False(cache.TryGet(first,"sig-b",1,1,out _));
        Assert.Equal(0,cache.Count);

        cache.Set(first,"sig-a",1,1,"Suffix A");
        Assert.False(cache.TryGet(first,"sig-a",2,1,out _));
        Assert.False(cache.TryGet(first,"sig-a",1,2,out _));
        Assert.False(cache.TryGet(second,"sig-a",1,1,out _));
        Assert.Equal(0,cache.Count);

        cache.Set(first,"sig-a",1,1,null);
        Assert.True(cache.TryGet(first,"sig-a",1,1,out value));
        Assert.Null(value);
        cache.Clear();
        Assert.Equal(0,cache.Count);
    }

    [Fact]
    public void LiveInspectTargetRejectsRemovedOrReplacedItems()
    {
        var slotItem=new object();
        var cursor=new object();
        var current=new object();
        var menuItem=new object();
        var removed=new object();
        var slots=new object?[]{slotItem,null};
        IEnumerable<IEnumerable<object?>?> extra=new[]{new object?[]{menuItem}};
        Assert.True(LiveInspectTarget.IsLiveItem(slotItem,slots,cursor,current,extra));
        Assert.True(LiveInspectTarget.IsLiveItem(cursor,slots,cursor,current,extra));
        Assert.True(LiveInspectTarget.IsLiveItem(current,slots,cursor,current,extra));
        Assert.True(LiveInspectTarget.IsLiveItem(menuItem,slots,cursor,current,extra));
        Assert.False(LiveInspectTarget.IsLiveItem(removed,slots,cursor,current,extra));
        Assert.False(LiveInspectTarget.IsLiveItem<object>(null,slots,cursor,current,extra));
        slots[0]=removed;
        Assert.True(LiveInspectTarget.IsLiveItem(removed,slots,cursor,current,extra));
        Assert.False(LiveInspectTarget.IsLiveItem(slotItem,slots,cursor,current,extra));
    }

    [Fact]
    public void InspectItemSignatureChangesWithBindingQuantityQualityColorAndModData()
    {
        var modData=new[]{new KeyValuePair<string,string>("host/material","binding-a")};
        var baseline=InspectItemSignature.Compute("(O)472",1,0,null,modData);
        Assert.Equal(baseline,InspectItemSignature.Compute("(O)472",1,0,null,modData.Reverse()));
        Assert.NotEqual(baseline,InspectItemSignature.Compute("(O)472",2,0,null,modData));
        Assert.NotEqual(baseline,InspectItemSignature.Compute("(O)472",1,1,null,modData));
        Assert.NotEqual(baseline,InspectItemSignature.Compute("(O)472",1,0,0xFF0000FF,modData));
        Assert.NotEqual(baseline,InspectItemSignature.Compute("(O)472",1,0,null,
            new[]{new KeyValuePair<string,string>("host/material","binding-b")}));
        Assert.NotEqual(baseline,InspectItemSignature.Compute("(O)473",1,0,null,modData));
    }
}
