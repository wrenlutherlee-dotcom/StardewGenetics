using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Tests;

public sealed class B72HostStackContractTests
{
    private static HostStackView View(
        bool supported=true,
        string runtimeType="StardewValley.Object",
        string qualifiedItemId="(O)24",
        string name="Parsnip",
        int quality=1,
        uint? color=null,
        string orderData="",
        int maximumStackSize=999,
        params (string Key,string Value)[] modData)=>
        new(supported,runtimeType,qualifiedItemId,name,quality,color,orderData,maximumStackSize,
            modData.Select(pair=>new KeyValuePair<string,string>(pair.Key,pair.Value)).ToArray());

    [Fact]
    public void StableFingerprintMatchesHistoricalSmapiItemFingerprintByteShape()
    {
        var withBindings=View(modData:new[]{
            ("B","2"),("A","1"),
            (HostStackContract.MaterialBindingKey,"binding"),
            (HostStackContract.CarrierBindingKey,"carrier")});
        Assert.Equal("E70A55834510CC2136CEA7119C80FA43EC16D1EEE68943A71D3675D4731DE73F",
            HostStackContract.ComputeFingerprint(withBindings,excludeBindingKeys:true));
        Assert.Equal("0338DAE76D96073E89B7943E8F9889AF9214B180A41A21A83A16DE5F987DE7FA",
            HostStackContract.ComputeFingerprint(View(modData:("A","1")),excludeBindingKeys:true));

        var colored=View(quality:0,color:0xFFFF0000u,runtimeType:"StardewValley.Objects.ColoredObject");
        Assert.Equal("23A68A73EC206F211EC65B2308212F54C994A1B629DBCA2EACA6DD374EF23D6D",
            HostStackContract.ComputeFingerprint(colored,excludeBindingKeys:true));
        Assert.Equal(HostStackContract.ComputeFingerprint(colored,false),
            HostStackContract.ComputeFingerprint(colored,true));

        var fullWithBindings=HostStackContract.ComputeFingerprint(withBindings,excludeBindingKeys:false);
        Assert.NotEqual("E70A55834510CC2136CEA7119C80FA43EC16D1EEE68943A71D3675D4731DE73F",
            fullWithBindings);
        Assert.Equal("0338DAE76D96073E89B7943E8F9889AF9214B180A41A21A83A16DE5F987DE7FA",
            HostStackContract.ComputeFingerprint(View(modData:new[]{
                ("A","1"),(HostStackContract.MaterialBindingKey,"binding"),
                (HostStackContract.CarrierBindingKey,"carrier")}),excludeBindingKeys:true));
    }

    [Fact]
    public void VanillaStackFieldCompatibilityCoversAllStaticCanStackWithConditions()
    {
        var baseline=View();
        Assert.True(HostStackContract.VanillaStackFieldsCompatible(baseline,baseline));
        var invalid=new[]
        {
            baseline with {Supported=false},
            baseline with {RuntimeType="StardewValley.Objects.ColoredObject",Color=0xFFFF0000u},
            baseline with {MaximumStackSize=1},
            baseline with {OrderData="QI_COOKING"},
            baseline with {Quality=0},
            baseline with {QualifiedItemId="(O)25"},
            baseline with {Name="Other Parsnip"},
            baseline with {Color=0xFFFF0000u}
        };
        foreach(var variant in invalid)
            Assert.False(HostStackContract.VanillaStackFieldsCompatible(baseline,variant));
        var coloredA=View(runtimeType:"StardewValley.Objects.ColoredObject",color:0xFFFF0000u);
        var coloredB=coloredA with {Color=0xFF00FF00u};
        Assert.True(HostStackContract.VanillaStackFieldsCompatible(coloredA,coloredA));
        Assert.False(HostStackContract.VanillaStackFieldsCompatible(coloredA,coloredB));
    }

    [Fact]
    public void MergeCompatibilityCombinesVanillaResultRuntimeTypeAndBindingFreeFingerprint()
    {
        var first=View(modData:new[]{("A","1"),(HostStackContract.MaterialBindingKey,"binding-a")});
        var second=View(modData:new[]{("A","1"),(HostStackContract.MaterialBindingKey,"binding-b")});
        Assert.True(HostStackContract.IsMergeCompatible(first,second,vanillaCanStackWith:true));
        Assert.False(HostStackContract.IsMergeCompatible(first,second,vanillaCanStackWith:false));
        Assert.False(HostStackContract.IsMergeCompatible(first,second,true,sameReference:true));
        Assert.False(HostStackContract.IsMergeCompatible(first,first with {ModData=new[]{
            new KeyValuePair<string,string>("A","2")}},true));
        Assert.False(HostStackContract.IsMergeCompatible(first,first with {
            RuntimeType="StardewValley.Objects.ColoredObject",Color=0xFFFF0000u},true));
        Assert.False(HostStackContract.IsMergeCompatible(first with {Supported=false},second,true));
    }
}
