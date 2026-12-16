using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostVanillaHarvestSideProductsTests
{
    [Theory]
    [InlineData("262",0.399,"(O)178")]
    [InlineData("262",0.4,null)]
    [InlineData("771",0.099,"(O)770")]
    [InlineData("771",0.1,null)]
    public void KnownSideProductsConsumeExactlyOneDraw(string id,double roll,string? expected)
    {
        int calls=0;
        Assert.Equal(expected,HostVanillaHarvestSideProducts.Roll(id,()=>{calls++;return roll;}));
        Assert.Equal(1,calls);
    }

    [Theory]
    [InlineData(false,0.09,true,1)]
    [InlineData(false,0.1,false,1)]
    [InlineData(true,0.0,false,0)]
    public void GrabLuckDrawIsSkippedOnScytheRoute(bool scythe,double roll,bool expected,int expectedCalls)
    {
        int calls=0;
        Assert.Equal(expected,HostVanillaHarvestLuck.ShouldDouble(scythe,0.1,()=>{calls++;return roll;}));
        Assert.Equal(expectedCalls,calls);
    }

    [Fact]
    public void ScytheSideProductUsesNextDrawWithoutGrabLuck()
    {
        var rolls=new Queue<double>(new[]{0.3,0.9});
        Assert.False(HostVanillaHarvestLuck.ShouldDouble(true,0.1,()=>rolls.Dequeue()));
        Assert.Equal("(O)178",HostVanillaHarvestSideProducts.Roll("262",()=>rolls.Dequeue()));
        Assert.Single(rolls);
    }

    [Theory]
    [InlineData("421",1,1)]
    [InlineData("421",2,1)]
    [InlineData("421",4,1)]
    [InlineData("262",2,2)]
    [InlineData("771",4,4)]
    [InlineData("258",5,5)]
    public void PrimaryQuantityDoesNotTurnVanillaSunflowerSeedsIntoFlowers(string id,int rolled,int expected)
        =>Assert.Equal(expected,HostVanillaHarvestSideProducts.PrimaryQuantity(id,rolled));

    [Theory]
    [InlineData("421")]
    [InlineData("24")]
    public void OtherCropsDoNotConsumeSideProductDraw(string id)
        =>Assert.Null(HostVanillaHarvestSideProducts.Roll(id,
            ()=>throw new InvalidOperationException("Unexpected draw")));
}
