using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

internal sealed class B63GeneBankEnv
{
    internal const string Owner="Demo.B63";
    internal const string SchemaId=Owner+".schema";
    internal const string SpeciesId=Owner+".species.crop";
    internal const string SaveId="save-b63-gb";
    internal const string PlayerContainer="player:42";
    internal const string SeedItem="(O)100";
    internal const string HarvestItem="(O)101";
    internal const string LoadedItem="(O)200";
    internal const string BlankItem="(O)201";
    internal const string CarrierDefinitionId=Owner+".carrier.standard";
    internal static readonly GeneticTime Time=new("game:b63",10);

    private static readonly JsonSerializerOptions JsonOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    internal GeneticsCore Core {get;}
    internal InMemoryCoreTransactionStore Store {get;}
    internal int MaxStack {get;set;}=999;

    internal B63GeneBankEnv(Action<GeneticsCore,CoreSaveState>? seed=null,int maxStack=999)
    {
        MaxStack=maxStack;
        var schema=new SchemaReference(SchemaId,1);
        var pack=new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId=Owner,
            Version="1.0.0",
            Schemas=new[]
            {
                new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
                    new[]
                    {
                        new LocusSpec("Growth",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                        new LocusSpec("Color",1,40,new[]{new AlleleSpec("R",1),new AlleleSpec("r",0)})
                    })
            },
            Species=new[]
            {
                new SpeciesDefinition(SpeciesId,schema,2,new Dictionary<string,IReadOnlyList<string>>{
                    ["Growth"]=new[]{"A","a"},["Color"]=new[]{"R","r"}})
            },
            Bindings=new[]
            {
                new SpeciesBinding("stardew",SeedItem,MaterialRoles.Seed,SpeciesId),
                new SpeciesBinding("stardew",SeedItem,MaterialRoles.Item,SpeciesId),
                new SpeciesBinding("stardew","100",MaterialRoles.Plant,SpeciesId),
                new SpeciesBinding("stardew",HarvestItem,MaterialRoles.Harvest,SpeciesId),
                new SpeciesBinding("stardew",HarvestItem,MaterialRoles.Item,SpeciesId)
            },
            InheritanceCarriers=new[]{new InheritanceCarrierDefinition(CarrierDefinitionId,LoadedItem,BlankItem)},
            InheritanceCapabilities=new[]
            {
                new SpeciesInheritanceCapability(SpeciesId,new[]{MaterialRoles.Harvest,MaterialRoles.Seed},
                    new[]{MaterialRoles.Seed})
            }
        };
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(Owner,JsonSerializer.Serialize(pack,JsonOptions))});
        if(loaded.Errors.Count!=0||loaded.Core==null)
            throw new InvalidOperationException("Failed to load B6.3 gene bank test content: "+
                string.Join("; ",loaded.Errors.Select(error=>error.Code)));
        Core=loaded.Core;
        Core.FreezeRules();
        var save=Core.CreateSave(SaveId);
        var sourceRecord=Core.InitialMaterials.Create(SpeciesId);
        save.Lifecycle.Track(sourceRecord,"source-1",1,Time,"seed-source-material");
        seed?.Invoke(Core,save);
        Store=new InMemoryCoreTransactionStore(save.Export(0));
    }

    internal CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
        Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;

    internal CoreSaveState Current()=>Restore(Store.Read())??throw new InvalidOperationException("Current state unavailable.");

    internal CoreSaveSnapshot Raw()=>Store.Read();

    internal (HostGeneBankState State,int Revision) Bank()
    {
        var current=Current();
        if(!HostGeneBankStateCodec.TryReadExtension(current,out var bank,out int revision,out var error)||bank==null)
            throw new InvalidOperationException(error);
        return (bank,revision);
    }

    internal void WriteBank(CoreSaveState state,HostGeneBankState bank,int expectedRevision=0)
    {
        Assert.True(HostGeneBankStateCodec.TryWriteExtension(state,bank,expectedRevision));
    }

    internal static TrackedCarrier TrackCarrier(CoreSaveState state,string id,int quantity=1,
        string locus="Growth",int copy=0,string allele="a",string sourceMaterial="source-1",
        string trace="trace-1",string? definitionId=null,string? resourceId=null,GeneticTime? time=null)
    {
        var at=time??Time;
        var payload=new InheritanceCarrierPayload(definitionId??CarrierDefinitionId,resourceId??LoadedItem,
            SpeciesId,new SchemaReference(SchemaId,1),locus,copy,allele,sourceMaterial,at,trace);
        var carrier=new InheritanceCarrier(1,payload){MaterialId=id};
        var tracked=state.Lifecycle.TrackCarrier(carrier,id,quantity,at,"track-"+id+":"+Guid.NewGuid().ToString("N"),
            HistoryLevel.Detailed,InheritanceOperations.CarrierCreated,trace);
        Assert.NotNull(tracked);
        return state.Lifecycle.FindCarrier(id)!;
    }

    internal static void StoreCarrier(CoreSaveState state,string id,GeneticTime? time=null)
    {
        var at=time??Time;
        Assert.True(state.Lifecycle.ChangeCarrierState(id,"core.stored",at,"store-"+id+":"+Guid.NewGuid().ToString("N"),
            "seed.store","seed-store"));
    }

    internal static HostGeneBankRecordState BankCarrier(string recordId,int quantity,HostGeneBankTemplate template,
        bool protectedFlag=false)=>new(recordId,recordId,quantity,template,protectedFlag){Carrier=true};

    internal static HostGeneBankRecordState BankMaterial(string recordId,int quantity,HostGeneBankTemplate template,
        bool protectedFlag=false)=>new(recordId,recordId,quantity,template,protectedFlag);

    internal GeneticInventorySnapshot Snapshot(params GeneticInventorySlot[] physical)
    {
        var (bank,_)=Bank();
        var slots=physical.ToList();
        foreach(var record in bank.Records)
            slots.Add(new GeneticInventorySlot(HostGeneBankAddress.Create(record.RecordId),record.MaterialId,
                record.Quantity));
        var ordered=slots.OrderBy(slot=>slot.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(slot=>slot.Address.SlotId,StringComparer.Ordinal).ToArray();
        var snapshot=new GeneticInventorySnapshot(HostGeneBank.AdapterId,0,ordered);
        Assert.True(GeneticInventoryValidation.Valid(snapshot));
        return snapshot;
    }

    internal InventoryAddress PlayerSlot(int slot)=>
        new(HostGeneBank.AdapterId,PlayerContainer,slot.ToString(System.Globalization.CultureInfo.InvariantCulture));

    internal HostGeneBankPlanner Planner()=>
        new(Store,Restore,Core.Bindings,Core.Merge,Core.EffectiveRuleFingerprint!,SaveId,PlayerContainer,
            _=>MaxStack,Core.InheritanceDefinitions);

    internal HostGeneBankIds Ids(string prefix,string? mixedFamily=null)=>new(prefix,prefix+":op",
        prefix+":e0",prefix+":e1",prefix+":e2",prefix+":e3",prefix+":e4",prefix+":new",mixedFamily);

    internal HostGeneBankTemplate Template(int quality=0,HostGeneBankColor? color=null,
        IEnumerable<KeyValuePair<string,string>>? modData=null,string itemId=LoadedItem)=>
        new(itemId,quality,color,modData);

    internal HostGeneBankSourceSlot SourceSlot(int slot,string carrierId,int quantity,HostGeneBankTemplate template)
    {
        string binding=InheritanceCarrierBindingCodec.Encode(new(1,SaveId,carrierId));
        return new HostGeneBankSourceSlot(PlayerSlot(slot),slot,carrierId,quantity,template,MaxStack,
            template.Fingerprint(),string.Empty)
        {
            IsCarrier=true,
            CarrierBindingRaw=binding
        };
    }

    internal HostGeneBankTargetSlot EmptyTarget(int slot)=>
        new(PlayerSlot(slot),slot,true,null,0,null,0,null,null);

    internal HostGeneBankTargetSlot OccupiedCarrierTarget(int slot,string carrierId,int quantity,
        HostGeneBankTemplate template)
    {
        string binding=InheritanceCarrierBindingCodec.Encode(new(1,SaveId,carrierId));
        return new HostGeneBankTargetSlot(PlayerSlot(slot),slot,false,carrierId,quantity,template,MaxStack,
            template.Fingerprint(),string.Empty)
        {
            IsCarrier=true,
            CarrierBindingRaw=binding
        };
    }

    internal HostGeneBankRequest DepositRequest(int sourceSlot,int quantity,string materialId,int expectedQuantity,
        long coreRevision,long bankRevision,string requestId="deposit-req")=>
        new(requestId,HostGeneBankAction.DepositInventory,coreRevision,bankRevision,SourceSlot:sourceSlot,
            Quantity:quantity,ExpectedMaterialId:materialId,ExpectedQuantity:expectedQuantity);

    internal HostGeneBankRequest WithdrawRequest(string recordId,int quantity,int expectedQuantity,
        long coreRevision,long bankRevision,int targetSlot=-1,string? targetMaterial=null,
        int expectedTargetQuantity=0,string? confirmationToken=null,string requestId="withdraw-req",
        bool manualOperation=false)=>
        new(requestId,HostGeneBankAction.WithdrawToInventory,coreRevision,bankRevision,
            RecordId:recordId,TargetSlot:targetSlot,Quantity:quantity,ExpectedQuantity:expectedQuantity,
            ExpectedTargetMaterialId:targetMaterial,ExpectedTargetQuantity:expectedTargetQuantity,
            ConfirmationToken:confirmationToken,ManualOperation:manualOperation);

    internal HostGeneBankRequest MergeRequest(string sourceId,int sourceQuantity,string targetId,int targetQuantity,
        long coreRevision,long bankRevision,string? confirmationToken=null,string requestId="merge-req")=>
        new(requestId,HostGeneBankAction.MergeRecords,coreRevision,bankRevision,RecordId:sourceId,
            TargetRecordId:targetId,Quantity:1,ExpectedQuantity:sourceQuantity,
            ExpectedTargetQuantity:targetQuantity,ConfirmationToken:confirmationToken);

    internal void Commit(HostGeneBankPlanOutcome outcome)
    {
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        Assert.NotNull(outcome.Core);
        var result=new CoreTransactions(Store,Restore).Commit(outcome.Core!);
        Assert.True(result.Status is TransactionStatus.Committed or TransactionStatus.Reused,
            $"Unexpected commit status {result.Status}");
    }

    internal ObservedInventorySlot ObserveCarrier(int slot,string carrierId,int quantity,
        HostGeneBankTemplate template)=>
        new(PlayerSlot(slot),null,quantity,PhysicalFingerprint:template.Fingerprint(),
            RequireSpeciesMapping:false)
        {
            InheritanceCarrierBinding=InheritanceCarrierBindingCodec.Encode(new(1,SaveId,carrierId)),
            CarrierResourceId=LoadedItem
        };
}

internal sealed record B63SlotGrid(int Count)
{
    internal HostGeneBankPhysicalSlotState? Read(int index)=>index>=0&&index<Count
        ?new HostGeneBankPhysicalSlotState(index,true,false,null,0,0,null,null,null,false)
        :null;
}
