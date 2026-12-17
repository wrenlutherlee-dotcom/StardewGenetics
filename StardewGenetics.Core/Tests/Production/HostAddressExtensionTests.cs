using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostAddressExtensionTests
{
    [Fact]
    public void PotAndFieldCropAddressesAreDistinctCanonicalIdentities()
    {
        var field=HostPlantSlotAddress.Create("FarmHouse",3,4);
        var pot=HostPlantSlotAddress.CreatePot("FarmHouse",3,4);
        Assert.NotEqual(field,pot);
        Assert.True(HostPlantSlotAddress.TryParse(field,out var fieldLocation,out int fx,out int fy,out bool fieldPot));
        Assert.Equal("FarmHouse",fieldLocation);
        Assert.Equal(3,fx);
        Assert.Equal(4,fy);
        Assert.False(fieldPot);
        Assert.True(HostPlantSlotAddress.TryParse(pot,out var potLocation,out int px,out int py,out bool potFlag));
        Assert.Equal("FarmHouse",potLocation);
        Assert.Equal(3,px);
        Assert.Equal(4,py);
        Assert.True(potFlag);
        Assert.False(HostPlantSlotAddress.TryParse(
            new InventoryAddress("stardew.inventory","location:FarmHouse","crop:03,4"),out _,out _,out _));
        Assert.False(HostPlantSlotAddress.TryParse(
            new InventoryAddress("stardew.inventory","location:FarmHouse","pot-crop:-1,4"),out _,out _,out _));
    }

    [Fact]
    public void MachineAndJunimoHutOutputAddressesAreRecognizedPersistentSlots()
    {
        var machine=HostInventoryAddressEvidence.MachineSlot("Farm",5,6);
        Assert.True(HostInventoryAddressEvidence.TryMachineSlot(machine,out var location,out int x,out int y));
        Assert.Equal("Farm",location);
        Assert.Equal(5,x);
        Assert.Equal(6,y);
        Assert.True(HostInventoryAddressEvidence.IsPersistentStorage(machine));
        Assert.False(HostInventoryAddressEvidence.TryMachineSlot(
            new InventoryAddress("stardew.inventory","machine:Farm:5,6","0"),out _,out _,out _));

        const string owner="0123456789abcdef0123456789abcdef";
        var hut=HostInventoryAddressEvidence.StockSlot("junimo-hut",owner,2);
        Assert.True(HostInventoryAddressEvidence.TryStockSlot(hut,out var kind,out var stockOwner,out int slot));
        Assert.Equal("junimo-hut",kind);
        Assert.Equal(owner,stockOwner);
        Assert.Equal(2,slot);
        Assert.True(HostInventoryAddressEvidence.IsPersistentStorage(hut));
        Assert.Throws<ArgumentException>(()=>
            HostInventoryAddressEvidence.StockSlot("junimo-hut","not-a-guid",0));
        Assert.Throws<ArgumentException>(()=>
            HostInventoryAddressEvidence.StockSlot("unknown","owner",0));
    }
}
