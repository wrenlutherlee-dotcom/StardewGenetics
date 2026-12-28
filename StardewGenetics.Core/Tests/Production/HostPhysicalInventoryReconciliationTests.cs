using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostPhysicalInventoryReconciliationTests
{
    [Fact]
    public void LoadReconciliationAlignsQuantitiesRebuildsMissingAndRetiresUnreferencedActiveRecords()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        core.FreezeRules();
        using var session=HostSaveSession.Open(core,"save",null);
        var created=new GeneticTime("stardew:save",1);
        var transactions=new CoreTransactions(session.Store,session.Restore);
        var seeded=transactions.Prepare("seed-materials","seed-proof",0,state=>
        {
            var record=core.InitialMaterials.Create("pack.plant");
            return state.Lifecycle.Track(record,"seed",3,created,"created-seed")!=null&&
                state.Lifecycle.Track(record,"growing",1,created,"created-growing")!=null&&
                state.Lifecycle.Track(record,"stale",1,created,"created-stale")!=null;
        },out var prepared);
        Assert.Equal(TransactionStatus.Prepared,seeded.Status);
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(prepared!).Status);
        var state=session.Restore(session.Store.Read())!;
        Assert.NotNull(HostPhysicalInventoryReconciliation.ReadVirtualSlots(core,state,"save"));

        const string player="player:1";
        var seedAddress=new InventoryAddress("stardew.inventory",player,"0");
        var growingAddress=new InventoryAddress("stardew.inventory",player,"1");
        var missingId="host.batch-material."+new string('D',64);
        var plantAddress=HostPlantSlotAddress.Create("Farm",2,3);
        var observations=new[]{
            new ObservedInventorySlot(seedAddress,MaterialBindingCodec.Encode(new(1,"save","seed")),2,
                "pack.plant",GeneticMaterialKind.Individual,"seed-fingerprint",true),
            new ObservedInventorySlot(growingAddress,MaterialBindingCodec.Encode(new(1,"save","growing")),3,
                "pack.plant",GeneticMaterialKind.Individual,"growing-fingerprint",true),
            new ObservedInventorySlot(plantAddress,MaterialBindingCodec.Encode(new(1,"save",missingId)),1,
                "pack.plant",GeneticMaterialKind.Individual,"missing-fingerprint",true)
        };
        var issues=new[]{
            new InventoryScanIssue(seedAddress,MaterialBindingStatus.QuantityMismatch.ToString()),
            new InventoryScanIssue(growingAddress,MaterialBindingStatus.QuantityMismatch.ToString()),
            new InventoryScanIssue(plantAddress,MaterialBindingStatus.Missing.ToString())
        };
        var analysis=HostPhysicalInventoryReconciliation.Analyze(core,state,"save",observations,issues);
        Assert.Null(analysis.ErrorCode);
        Assert.NotNull(analysis.Plan);
        Assert.Equal(2,analysis.Plan!.Quantities.Count);
        Assert.Single(analysis.Plan.Missing);
        var extra=Assert.Single(analysis.Plan.Extras);
        Assert.Equal("stale",extra.MaterialId);
        var report=HostPhysicalInventoryReconciliation.Commit(core,session,
            Enumerable.Range(1,32).Select(index=>(byte)index).ToArray(),
            new GeneticTime("stardew:save",10),analysis.Plan);
        Assert.Null(report.ErrorCode);
        Assert.Equal(4,report.Repaired);

        var after=session.Restore(session.Store.Read())!;
        Assert.Equal(2,after.Lifecycle.Find("seed")!.Quantity);
        Assert.Equal(3,after.Lifecycle.Find("growing")!.Quantity);
        var rebuilt=after.Lifecycle.Find(missingId);
        Assert.NotNull(rebuilt);
        Assert.Equal("core.active",rebuilt!.State);
        Assert.Equal(1,rebuilt.Quantity);
        Assert.Equal("pack.plant",rebuilt.Record.Material.Identity.SpeciesId);
        Assert.Equal("core.lost",after.Lifecycle.Find("stale")!.State);
        var receipt=Assert.Single(session.Receipts.Where(item=>
            item.Id.StartsWith("host.physical-reconciliation-transaction.",StringComparison.Ordinal)));
        Assert.Equal(4,receipt.Events.Count);
        Assert.Contains(receipt.Events,evt=>evt.Type=="core.material.founder.registered"&&evt.SubjectId==missingId);
        Assert.All(receipt.Events,evt=>Assert.Contains("\"PhysicalReconciliation\":true",evt.Payload,StringComparison.Ordinal));
        Assert.Equal(2,after.Lifecycle.History("seed").Count);
        Assert.Equal(2,after.Lifecycle.History("growing").Count);
        Assert.Null(HostPhysicalInventoryReconciliation.Analyze(core,after,"save",observations,
            Array.Empty<InventoryScanIssue>()).Plan);
        Assert.Null(HostPhysicalInventoryReconciliation.Analyze(core,after,"save",observations,
            Array.Empty<InventoryScanIssue>()).ErrorCode);
    }

    [Fact]
    public void ReconciliationRejectsVirtualAndUnsupportedAnomalies()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        core.FreezeRules();
        var state=core.CreateSave("save");
        state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"material",2,
            new GeneticTime("stardew:save",1),"created");
        var virtualAddress=HostBreedingAddress.Create("material");
        var observed=new ObservedInventorySlot(virtualAddress,
            MaterialBindingCodec.Encode(new(1,"save","material")),1,"pack.plant",
            GeneticMaterialKind.Individual,"fingerprint",true);
        var virtualResult=HostPhysicalInventoryReconciliation.Analyze(core,state,"save",new[]{observed},
            new[]{new InventoryScanIssue(virtualAddress,MaterialBindingStatus.QuantityMismatch.ToString())});
        Assert.Null(virtualResult.Plan);
        Assert.Contains("virtual",virtualResult.ErrorCode,StringComparison.Ordinal);
        var physicalAddress=new InventoryAddress("stardew.inventory","player:1","0");
        var physicalObserved=new ObservedInventorySlot(physicalAddress,
            MaterialBindingCodec.Encode(new(1,"save","material")),2,"pack.plant",
            GeneticMaterialKind.Individual,"fingerprint",true);
        var unknown=HostPhysicalInventoryReconciliation.Analyze(core,state,"save",new[]{physicalObserved},
            new[]{new InventoryScanIssue(physicalAddress,"unsupported-code")});
        Assert.Null(unknown.Plan);
        Assert.Contains("unsupported",unknown.ErrorCode,StringComparison.Ordinal);
    }
}
