using StardewGenetics.Host;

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
