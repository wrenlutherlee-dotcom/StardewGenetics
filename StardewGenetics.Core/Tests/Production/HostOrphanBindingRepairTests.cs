using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostOrphanBindingRepairTests
{
    [Fact]
    public void RebuildsMissingPlantAndItemRecordsWithoutChangingBindingsOrOverwritingExistingIdentities()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        core.FreezeRules();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        using var session=HostSaveSession.Open(core,"save",null);
        byte[] secret=Enumerable.Range(1,32).Select(index=>(byte)index).ToArray();
        string plantTransaction=HostStableIdentity.Derive(secret,"unified-binding-transaction","orphan-test");
        var plantAddress=HostPlantSlotAddress.Create("Farm",2,3);
        string plantMaterial=HostFounderCandidateSelection.DeriveAdoptedPlantIdentity(
            secret,plantTransaction,plantAddress);
        var secondPlantAddress=HostPlantSlotAddress.Create("Farm",4,5);
        string secondPlantMaterial=HostFounderCandidateSelection.DeriveAdoptedPlantIdentity(
            secret,plantTransaction,secondPlantAddress);
        string itemMaterial="host.founder-material."+new string('A',64);
        var itemAddress=new InventoryAddress("stardew.inventory","player:1","0");
        string plantRaw=MaterialBindingCodec.Encode(new(1,"save",plantMaterial));
        string secondPlantRaw=MaterialBindingCodec.Encode(new(1,"save",secondPlantMaterial));
        string itemRaw=MaterialBindingCodec.Encode(new(1,"save",itemMaterial));
        var plantObserved=new ObservedInventorySlot(plantAddress,plantRaw,1,"pack.plant",
            GeneticMaterialKind.Individual,"plant-fingerprint",true);
        var secondPlantObserved=new ObservedInventorySlot(secondPlantAddress,secondPlantRaw,1,"pack.plant",
            GeneticMaterialKind.Individual,"second-plant-fingerprint",true);
        var itemObserved=new ObservedInventorySlot(itemAddress,itemRaw,3,"pack.plant",
            PhysicalFingerprint:"item-fingerprint",RequireSpeciesMapping:true);
        var candidates=new[]{
            new HostOrphanBindingRepairCandidate(plantObserved,plantMaterial,true,"100"),
            new HostOrphanBindingRepairCandidate(secondPlantObserved,secondPlantMaterial,true,"101"),
            new HostOrphanBindingRepairCandidate(itemObserved,itemMaterial,false,"(O)201")
        };
        var report=HostOrphanBindingRepair.Commit(core,session,secret,
            new GeneticTime("stardew:save",1),candidates);
        Assert.Null(report.ErrorCode);
        Assert.Equal(3,report.Repaired);
        Assert.Empty(report.Issues);
        var state=Restore(session.Store.Read());
        Assert.NotNull(state);
        var plant=state!.Lifecycle.Find(plantMaterial);
        var secondPlant=state.Lifecycle.Find(secondPlantMaterial);
        var item=state.Lifecycle.Find(itemMaterial);
        Assert.NotNull(plant);
        Assert.NotNull(secondPlant);
        Assert.NotNull(item);
        Assert.Equal("core.active",plant!.State);
        Assert.Equal(1,plant.Quantity);
        Assert.Equal("core.active",secondPlant!.State);
        Assert.Equal(1,secondPlant.Quantity);
        Assert.Equal(GeneticMaterialKind.Individual,plant.Record.Material.Kind);
        Assert.Equal("pack.plant",plant.Record.Material.Identity.SpeciesId);
        Assert.Equal("core.active",item!.State);
        Assert.Equal(3,item.Quantity);
        var receipt=session.Store.Find(plantTransaction);
        Assert.NotNull(receipt);
        var evt=Assert.Single(receipt!.Events.Where(itemEvent=>itemEvent.SubjectId==plantMaterial));
        Assert.Equal("core.material.founder.registered",evt.Type);
        using(var payload=JsonDocument.Parse(evt.Payload))
        {
            Assert.True(payload.RootElement.GetProperty("UnifiedBinding").GetBoolean());
            Assert.True(payload.RootElement.GetProperty("OrphanBindingRepair").GetBoolean());
            Assert.False(payload.RootElement.GetProperty("Inherited").GetBoolean());
        }
        Assert.True(HostJointRecoveryJournal.HasAdoptedPlantReceipt(session.Store,"save",plantMaterial,
            plantAddress,"pack.plant","100"));
        Assert.True(HostJointRecoveryJournal.HasAdoptedPlantReceipt(session.Store,"save",secondPlantMaterial,
            secondPlantAddress,"pack.plant","101"));
        Assert.Equal(plantRaw,plantObserved.Binding);
        Assert.Equal(itemRaw,itemObserved.Binding);
        long revision=session.CoreRevision;
        var repeated=HostOrphanBindingRepair.Commit(core,session,secret,
            new GeneticTime("stardew:save",2),candidates);
        Assert.Equal(0,repeated.Repaired);
        Assert.NotNull(repeated.ErrorCode);
        Assert.Equal(revision,session.CoreRevision);
    }

    [Fact]
    public void FindsExistingActiveMaterialFromCommittedUnifiedReceiptBeforeCreatingAnything()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        core.FreezeRules();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        using var session=HostSaveSession.Open(core,"save",null);
        byte[] secret=Enumerable.Range(1,32).Select(index=>(byte)index).ToArray();
        string transactionId=HostStableIdentity.Derive(secret,"unified-binding-transaction","rebind-test");
        var address=HostPlantSlotAddress.Create("Farm",2,3);
        string materialId=HostFounderCandidateSelection.DeriveAdoptedPlantIdentity(secret,transactionId,address);
        string raw=MaterialBindingCodec.Encode(new(1,"save",materialId));
        var observed=new ObservedInventorySlot(address,raw,1,"pack.plant",
            GeneticMaterialKind.Individual,"plant-fingerprint",true);
        var candidate=new HostOrphanBindingRepairCandidate(observed,materialId,true,"100");
        var creation=HostOrphanBindingRepair.Commit(core,session,secret,new GeneticTime("stardew:save",1),
            new[]{candidate});
        Assert.Null(creation.ErrorCode);
        Assert.Equal(1,creation.Repaired);
        var state=Restore(session.Store.Read());
        Assert.NotNull(state);
        Assert.True(HostBindingRecovery.TryFindProvenMaterial(new ObservedInventorySlot(address,null,1,"pack.plant",
                GeneticMaterialKind.Individual,"plant-fingerprint",true),"100",true,"save",
            state!,session.Receipts,new HashSet<string>(StringComparer.Ordinal),out var match));
        Assert.NotNull(match);
        Assert.Equal(materialId,match!.MaterialId);
        Assert.Equal(transactionId,match.SourceReceiptId);
        Assert.False(HostBindingRecovery.TryFindProvenMaterial(observed,"100",true,"save",
            state!,session.Receipts,new HashSet<string>(StringComparer.Ordinal){materialId},out _));
        Assert.False(HostBindingRecovery.TryFindProvenMaterial(new ObservedInventorySlot(address,null,1,"pack.plant",
                GeneticMaterialKind.Individual,"other-fingerprint",true),"100",true,"save",
            state!,session.Receipts,new HashSet<string>(StringComparer.Ordinal),out _));
    }

    [Fact]
    public void BindingRecoveryIntentRequiresExactReceiptBackedPlan()
    {
        const string transactionId="host.binding-recovery-transaction."+ "0000000000000000000000000000000000000000000000000000000000000001";
        var address=HostPlantSlotAddress.Create("Farm",2,3);
        string materialId="host.planting-material."+new string('B',64);
        var observed=new ObservedInventorySlot(address,null,1,"pack.plant",
            GeneticMaterialKind.Individual,"plant-fingerprint",true);
        var baseline=new GeneticInventorySnapshot("stardew.inventory",0,Array.Empty<GeneticInventorySlot>());
        var plan=FounderInventoryPlan.RegisterMany(transactionId,baseline,new[]{(observed,materialId)});
        Assert.NotNull(plan);
        string payload=JsonSerializer.Serialize(new {
            BindingRecovered=true,SaveId="save",BindingKind="plant",SpeciesId="pack.plant",Address=address,
            Quantity=1,PhysicalFingerprint="plant-fingerprint",QualifiedItemId="100",
            SourceReceiptId="host.unified-binding-transaction."+new string('C',64)
        });
        var intent=new JointInventoryIntent(new PreparedTransaction(transactionId,"fingerprint",0,"candidate")
        {
            Events=new[]{new GeneticEventDraft("core.material.binding.recovered",materialId,payload)}
        },plan!);
        Assert.True(HostJointRecoveryJournal.IsBindingRecoveryInventoryOnly(intent));
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
        var wrongQuantity=intent with
        {
            Core=intent.Core with
            {
                Events=new[]{new GeneticEventDraft("core.material.binding.recovered",materialId,
                    payload.Replace("\"Quantity\":1","\"Quantity\":2"))}
            }
        };
        Assert.False(HostJointRecoveryJournal.IsBindingRecoveryInventoryOnly(wrongQuantity));
    }

    [Fact]
    public void BindingRecoveryUsesAnyCommittedReceiptWithExactBindingEvidence()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        core.FreezeRules();
        var state=core.CreateSave("save");
        state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"material",1,
            new GeneticTime("stardew:save",1),"created-material");
        var address=HostPlantSlotAddress.Create("Farm",2,3);
        var observed=new ObservedInventorySlot(address,null,1,"pack.plant",
            GeneticMaterialKind.Individual,"plant-fingerprint",true);
        string payload=JsonSerializer.Serialize(new {
            BindingRecovered=true,SaveId="save",BindingKind="plant",SpeciesId="pack.plant",
            Address=address,Quantity=1,PhysicalFingerprint="plant-fingerprint",
            QualifiedItemId="100",SourceReceiptId="host.unified-binding-transaction.source"
        });
        string receiptId="host.binding-recovery-transaction."+new string('F',64);
        var receipt=new TransactionReceipt(receiptId,"fingerprint",1){
            Events=new[]{new GeneticEvent(receiptId,0,1,"core.material.binding.recovered",
                "material",payload)}
        };
        Assert.True(HostBindingRecovery.TryFindProvenMaterial(observed,"100",true,"save",state,
            new[]{receipt},new HashSet<string>(StringComparer.Ordinal),out var match));
        Assert.NotNull(match);
        Assert.Equal("material",match!.MaterialId);
        Assert.Equal(receiptId,match.SourceReceiptId);
    }
}
