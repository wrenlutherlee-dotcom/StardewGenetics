using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class B1R2GiantCropGateTests
{
    private static bool[,] Range(int width,int height,int managedX=-1,int managedY=-1)
    {
        var grid=new bool[width,height];
        if(managedX>=0&&managedY>=0)grid[managedX,managedY]=true;
        return grid;
    }

    private static bool ShouldBlock(int width,int height,bool[,] grid)=>
        HostGiantCropGate.ShouldBlock(width,height,(x,y)=>grid[x,y]);

    [Fact]
    public void ManagedCandidateRangeBlocksGiantCropFormation()
    {
        for(int x=0;x<3;x++)
            for(int y=0;y<3;y++)
                Assert.True(ShouldBlock(3,3,Range(3,3,x,y)),
                    $"Managed crop at ({x},{y}) must block giant crop formation.");
    }

    [Fact]
    public void UnmanagedCandidateRangeKeepsVanillaGiantCropBehavior()
    {
        Assert.False(ShouldBlock(3,3,Range(3,3)));
        Assert.False(ShouldBlock(1,1,Range(1,1)));
        Assert.False(HostGiantCropGate.ShouldBlock(3,3,(_,_)=>false));
    }

    [Fact]
    public void MixedCandidateRangeWithAnyManagedCropBlocksGiantCropFormation()
    {
        // 候选矩形其余位置未受管理，仅右下角或中心存在受管理作物时仍必须阻止。
        Assert.True(ShouldBlock(3,3,Range(3,3,2,2)));
        Assert.True(ShouldBlock(3,3,Range(3,3,1,1)));
        Assert.True(ShouldBlock(3,3,Range(3,3,0,2)));
        // 候选取景范围外存在受管理作物不应影响未受管理候选（范围检查仅限候选矩形）。
        Assert.False(HostGiantCropGate.ShouldBlock(3,3,(x,y)=>x==3&&y==0));
        // 无效候选定义 fail-closed，避免未知尺寸绕过检查。
        Assert.True(HostGiantCropGate.ShouldBlock(0,3,(_,_)=>false));
        Assert.True(HostGiantCropGate.ShouldBlock(3,0,(_,_)=>false));
        Assert.True(HostGiantCropGate.ShouldBlock(3,3,null));
    }
}
