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
    [InlineData("421")]
    [InlineData("24")]
    public void OtherCropsDoNotConsumeSideProductDraw(string id)
        =>Assert.Null(HostVanillaHarvestSideProducts.Roll(id,
            ()=>throw new InvalidOperationException("Unexpected draw")));
}
