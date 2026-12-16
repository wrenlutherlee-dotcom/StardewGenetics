using StardewGenetics.Host;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Tests;

public sealed class HostInventoryAddressEvidenceTests
{
    [Theory]
    [InlineData(true,false,false,false,true)]
    [InlineData(true,true,true,true,true)]
    [InlineData(false,false,false,false,false)]
    [InlineData(true,true,false,false,false)]
    [InlineData(true,true,true,false,false)]
    [InlineData(true,false,false,true,false)]
    [InlineData(true,false,true,false,false)]
    [InlineData(true,true,false,true,false)]
    public void PhysicalSlotAndObservedGeneticInventoryMustAgree(
        bool containerExists,bool hasPhysicalItem,bool hasBinding,bool isObserved,bool expected)
    {
        Assert.Equal(expected,HostInventoryAddressEvidence.IsConsistent(
            containerExists,hasPhysicalItem,hasBinding,isObserved));
    }

    [Fact]
    public void ChestAddressRoundTripsUniqueMapAndExactSlot()
    {
        var address=HostInventoryAddressEvidence.ChestSlot("Shed:北/1",12,7,3);
        Assert.True(HostInventoryAddressEvidence.TryChestSlot(address,out var map,out int x,out int y,out int slot));
        Assert.Equal("Shed:北/1",map);
        Assert.Equal(12,x);
        Assert.Equal(7,y);
        Assert.Equal(3,slot);
        Assert.NotEqual(address,HostInventoryAddressEvidence.ChestSlot("Shed:北/2",12,7,3));
        Assert.NotEqual(address,HostInventoryAddressEvidence.ChestSlot("Shed:北/1",12,8,3));
        Assert.NotEqual(address,HostInventoryAddressEvidence.ChestSlot("Shed:北/1",12,7,4));
    }

    [Theory]
    [InlineData("stardew.inventory","chest:Farm:01,2","0")]
    [InlineData("stardew.inventory","chest:Farm:1,2","00")]
    [InlineData("stardew.inventory","chest:Farm:1,2","cursor")]
    [InlineData("stardew.inventory","chest:Farm:-1,2","0")]
    [InlineData("stardew.inventory","chest:Farm:1,2:extra","0")]
    [InlineData("stardew.inventory","chest:1","0")]
    [InlineData("stardew.inventory","shipping:Farm:1,2","0")]
    [InlineData("other","chest:Farm:1,2","0")]
    public void ChestAddressRejectsAliasesAndUnsupportedStorage(string adapter,string container,string slot)
    {
        Assert.False(HostInventoryAddressEvidence.TryChestSlot(new InventoryAddress(adapter,container,slot),
            out _,out _,out _,out _));
    }

    [Fact]
    public void OnlyPersistentStockAndMiniShippingAreEligibleForSavedMaterialRelocation()
    {
        var mini=HostInventoryAddressEvidence.ChestSlot("Farm",4,5,1,true);
        Assert.False(HostInventoryAddressEvidence.TryChestSlot(mini,out _,out _,out _,out _));
        Assert.True(HostInventoryAddressEvidence.TryChestSlot(mini,out var map,out int x,out int y,out int slot,true));
        Assert.Equal(("Farm",4,5,1),(map,x,y,slot));
        Assert.True(HostInventoryAddressEvidence.IsPersistentStorage(mini));
        var tomorrow=HostInventoryAddressEvidence.StockSlot("shop-tomorrow","Shop:1",3);
        Assert.True(HostInventoryAddressEvidence.TryStockSlot(tomorrow,out var kind,out var owner,out slot));
        Assert.Equal(("shop-tomorrow","Shop:1",3),(kind,owner,slot));
        Assert.True(HostInventoryAddressEvidence.IsPersistentStorage(tomorrow));
        Assert.True(HostInventoryAddressEvidence.IsPersistentStorage(
            HostInventoryAddressEvidence.StockSlot("shop-today","Shop:1",3)));
        Assert.False(HostInventoryAddressEvidence.IsPersistentStorage(
            HostInventoryAddressEvidence.StockSlot("shipping","42",0)));
        Assert.False(HostInventoryAddressEvidence.IsPersistentStorage(
            HostInventoryAddressEvidence.StockSlot("shop-buyback","0123456789abcdef0123456789abcdef",0)));
    }

    [Theory]
    [InlineData("stock:shipping:042","0")]
    [InlineData("stock:shipping:42","01")]
    [InlineData("stock:shop-buyback:Shop","0")]
    [InlineData("stock:shop-today:Shop","cursor")]
    [InlineData("stock:unknown:Shop","0")]
    [InlineData("stock:shop-today:Shop:1","0")]
    public void StockAddressRejectsMalformedScope(string container,string slot)
        =>Assert.False(HostInventoryAddressEvidence.TryStockSlot(
            new InventoryAddress("stardew.inventory",container,slot),out _,out _,out _));

    [Fact]
    public void UnboundPhysicalCropCannotBeMistakenForEmptyCropSlot()
    {
        // HoeDirt 仍存在，但作物已创建而绑定写入失败；扫描器会忽略未绑定作物。
        Assert.False(HostInventoryAddressEvidence.IsConsistent(
            containerExists:true,hasPhysicalItem:true,hasBinding:false,isObserved:false));
    }

    [Fact]
    public void UnboundPhysicalPlayerItemCannotBeMistakenForConsumedSeed()
    {
        // 背包槽仍有物品，但它不是扫描到的有效遗传材料。
        Assert.False(HostInventoryAddressEvidence.IsConsistent(
            containerExists:true,hasPhysicalItem:true,hasBinding:false,isObserved:false));
    }
}
