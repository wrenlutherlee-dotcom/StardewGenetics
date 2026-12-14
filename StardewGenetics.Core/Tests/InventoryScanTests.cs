using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class InventoryScanTests
{
    [Fact]
    public void DuplicateAndInvalidBindingsBlockSnapshot()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"batch",3,new GeneticTime("game",1),"created");
        var raw=MaterialBindingCodec.Encode(new(1,"save","batch"));
        var a=new ObservedInventorySlot(new("game","player","0"),raw,3);
        var b=new ObservedInventorySlot(new("game","chest","0"),raw,3);
        InventoryScanResult Scan(params ObservedInventorySlot[] slots)=>InventoryScan.Scan("game",0,"save",slots,save.Lifecycle.Find);
        Assert.Single(Scan(a).Snapshot!.Slots);
        Assert.Empty(Scan(a with {Binding=null}).Snapshot!.Slots);
        var duplicate=Scan(a,b);
        Assert.Null(duplicate.Snapshot);
        Assert.Equal(2,duplicate.Issues.Count);
        Assert.All(duplicate.Issues,i=>Assert.Equal("duplicate-material",i.Code));
        Assert.Null(Scan(a,a).Snapshot);
        Assert.Null(Scan(a with {Quantity=2}).Snapshot);
        Assert.Null(Scan(a with {Binding="broken"}).Snapshot);
    } 
    [Fact]
    public void UnboundDiscoveryReturnsOnlyExplicitlyMappedValidCandidates()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));

        var mapped=new ObservedInventorySlot(
            new("game","player","0"),null,4,SpeciesId:"pack.plant",
            PhysicalFingerprint:"fingerprint-1",RequireSpeciesMapping:true);
        var ordinary=new ObservedInventorySlot(
            new("game","player","1"),null,2,
            PhysicalFingerprint:"fingerprint-2",RequireSpeciesMapping:true);
        var carrier=new ObservedInventorySlot(
            new("game","player","2"),null,1,
            PhysicalFingerprint:"fingerprint-3",RequireSpeciesMapping:true,
            CarrierDefinitionId:"pack.carrier");

        var result=InventoryScan.DiscoverUnbound("game",new[]{mapped,ordinary,carrier},
            id=>core.Definitions.TryGetSpecies(id,out _));

        var candidate=Assert.Single(result.Candidates);
        Assert.Equal(mapped.Address,candidate.Address);
        Assert.Equal("pack.plant",candidate.SpeciesId);
        Assert.Equal(4,candidate.Quantity);
        Assert.Equal("fingerprint-1",candidate.PhysicalFingerprint);
        Assert.Empty(result.Issues);
    }

    [Fact]
    public void UnboundDiscoveryRejectsUnknownSpeciesAndMissingFingerprint()
    {
        var unknown=new ObservedInventorySlot(
            new("game","player","0"),null,1,SpeciesId:"missing.species",
            PhysicalFingerprint:"fingerprint",RequireSpeciesMapping:true);
        var noFingerprint=new ObservedInventorySlot(
            new("game","player","1"),null,1,SpeciesId:"pack.plant",
            PhysicalFingerprint:null,RequireSpeciesMapping:true);

        var result=InventoryScan.DiscoverUnbound("game",new[]{unknown,noFingerprint},
            id=>id=="pack.plant");

        Assert.Empty(result.Candidates);
        Assert.Equal(new[]{"unknown-species","missing-physical-fingerprint"},
            result.Issues.Select(issue=>issue.Code).ToArray());
    }

    [Fact]
    public void UnboundDiscoveryRejectsDuplicateAddresses()
    {
        var slot=new ObservedInventorySlot(
            new("game","player","0"),null,1,SpeciesId:"pack.plant",
            PhysicalFingerprint:"fingerprint",RequireSpeciesMapping:true);

        var result=InventoryScan.DiscoverUnbound("game",new[]{slot,slot},_=>true);

        Assert.Empty(result.Candidates);
        Assert.Equal("invalid-address",Assert.Single(result.Issues).Code);
    }

    [Fact]
    public void UnboundDiscoveryRejectsNonPositiveQuantity()
    {
        var slot=new ObservedInventorySlot(
            new("game","player","0"),null,0,SpeciesId:"pack.plant",
            PhysicalFingerprint:"fingerprint",RequireSpeciesMapping:true);

        var result=InventoryScan.DiscoverUnbound("game",new[]{slot},_=>true);

        Assert.Empty(result.Candidates);
        Assert.Equal("invalid-quantity",Assert.Single(result.Issues).Code);
    }

}
