using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

internal sealed class GeneBankTestEnv
{
    internal const string Owner="Demo.GeneBank";
    internal const string SchemaId=Owner+".schema";
    internal const string SpeciesId=Owner+".species.crop";
    internal const string SaveId="save-gb-1";
    internal const string PlayerContainer="player:42";
    internal const string SeedItemId="(O)100";
    internal const string HarvestItemId="(O)101";
    internal static readonly GeneticTime Time=new("game:gb",10);

    private static readonly JsonSerializerOptions JsonOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    internal GeneticsCore Core {get;}
    internal InMemoryCoreTransactionStore Store {get;}
    internal int MaxStack {get;set;}

    internal GeneBankTestEnv(int maxStack=999,Action<GeneticsCore,CoreSaveState>? seed=null,
        bool includeGameteMapping=false)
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
                    new[]{
                        new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                        new LocusSpec("B",1,40,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})
                    })
            },
            Species=new[]
            {
                new SpeciesDefinition(SpeciesId,schema,2,
                    new Dictionary<string,IReadOnlyList<string>>{
                        ["A"]=new[]{"A","a"},["B"]=new[]{"B","b"}})
            },
            Bindings=(includeGameteMapping?new[]
            {
                new SpeciesBinding("stardew","(O)100",MaterialRoles.Seed,SpeciesId),
                new SpeciesBinding("stardew","(O)100",MaterialRoles.Item,SpeciesId),
                new SpeciesBinding("stardew","100",MaterialRoles.Plant,SpeciesId),
                new SpeciesBinding("stardew","(O)101",MaterialRoles.Harvest,SpeciesId),
                new SpeciesBinding("stardew","(O)101",MaterialRoles.Item,SpeciesId),
                new SpeciesBinding("stardew","(O)100",MaterialRoles.Gamete,SpeciesId)
            }:new[]
            {
                new SpeciesBinding("stardew","(O)100",MaterialRoles.Seed,SpeciesId),
                new SpeciesBinding("stardew","(O)100",MaterialRoles.Item,SpeciesId),
                new SpeciesBinding("stardew","100",MaterialRoles.Plant,SpeciesId),
                new SpeciesBinding("stardew","(O)101",MaterialRoles.Harvest,SpeciesId),
                new SpeciesBinding("stardew","(O)101",MaterialRoles.Item,SpeciesId)
            })
        };
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(Owner,JsonSerializer.Serialize(pack,JsonOptions))});
        if(loaded.Errors.Count!=0||loaded.Core==null)
            throw new InvalidOperationException("Failed to load minimal gene bank content.");
        Core=loaded.Core;
        Core.FreezeRules();
        var save=Core.CreateSave(SaveId);
        seed?.Invoke(Core,save);
        Store=new InMemoryCoreTransactionStore(save.Export(0));
    }

    internal CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
        Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;

    internal CoreSaveState Current()=>Restore(Store.Read())??throw new InvalidOperationException("Current state unavailable.");

    internal (HostGeneBankState State,int Revision) Bank()
    {
        var current=Current();
        if(!HostGeneBankStateCodec.TryReadExtension(current,out var bank,out int revision,out var error)||bank==null)
            throw new InvalidOperationException(error);
        return (bank,revision);
    }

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

    internal HostGeneBankPlanner Planner(int? maxStack=null)=>
        new(Store,Restore,Core.Bindings,Core.Merge,Core.EffectiveRuleFingerprint!,SaveId,PlayerContainer,
            _=>maxStack??MaxStack);

    internal HostGeneBankIds Ids(string prefix,string? mixedFamily="mixed-family")=>
        new(prefix,prefix+":op",prefix+":e0",prefix+":e1",prefix+":e2",prefix+":e3",prefix+":e4",
            prefix+":new",mixedFamily);

    internal HostGeneBankTemplate SeedTemplate(int quality=0,HostGeneBankColor? color=null,
        IEnumerable<KeyValuePair<string,string>>? modData=null,string itemId=SeedItemId)=>
        new(itemId,quality,color,modData);

    internal HostGeneBankSourceSlot Source(GeneticInventorySlot slot,HostGeneBankTemplate template,
        int? maxStack=null)
    {
        var current=Current();
        var binding=MaterialBindingCodec.Encode(new MaterialBinding(1,SaveId,slot.MaterialId));
        return new HostGeneBankSourceSlot(slot.Address,
            int.Parse(slot.Address.SlotId,System.Globalization.CultureInfo.InvariantCulture),
            slot.MaterialId,slot.Quantity,template,maxStack??MaxStack,template.Fingerprint(),binding);
    }

    internal HostGeneBankTargetSlot EmptyTarget(int slot)=>
        new(PlayerSlot(slot),slot,true,null,0,null,0,null,null);

    internal HostGeneBankTargetSlot OccupiedTarget(int slot,GeneticInventorySlot material,
        HostGeneBankTemplate template,int? maxStack=null)
    {
        var binding=MaterialBindingCodec.Encode(new MaterialBinding(1,SaveId,material.MaterialId));
        return new HostGeneBankTargetSlot(PlayerSlot(slot),slot,false,material.MaterialId,material.Quantity,
            template,maxStack??MaxStack,template.Fingerprint(),binding);
    }

    internal void Commit(HostGeneBankPlanOutcome outcome)
    {
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        Assert.NotNull(outcome.Core);
        var result=new CoreTransactions(Store,Restore).Commit(outcome.Core!);
        Assert.True(result.Status is TransactionStatus.Committed or TransactionStatus.Reused,
            $"Unexpected commit status {result.Status}");
    }

    internal GeneticRecord Record(string? family="family-a",int? generation=null)
    {
        var record=Core.InitialMaterials.Create(SpeciesId);
        return family==null?record:record with
        {
            Lineage=new LineageReference(family,null,generation,LineageStatus.Unknown)
        };
    }

    internal GeneticRecord WithGenes(GeneticRecord record,params (string Locus,string[] Alleles)[] overrides)
    {
        var genes=record.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)pair.Value.ToArray(),StringComparer.Ordinal);
        foreach(var pair in overrides)genes[pair.Locus]=pair.Alleles;
        var readonlyGenes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(
            genes.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal));
        return record with {Material=record.Material with {Genes=readonlyGenes}};
    }

    internal HostGeneBankRequest DepositRequest(int sourceSlot,int quantity,string materialId,int expectedQuantity,
        long coreRevision,long bankRevision,string? expectedMaterial=null)=>
        new("deposit-req",HostGeneBankAction.DepositInventory,coreRevision,bankRevision,
            SourceSlot:sourceSlot,Quantity:quantity,ExpectedMaterialId:expectedMaterial??materialId,
            ExpectedQuantity:expectedQuantity);

    internal HostGeneBankRequest WithdrawRequest(string recordId,int quantity,int expectedQuantity,
        long coreRevision,long bankRevision,int targetSlot=-1,string? targetMaterial=null,int expectedTargetQuantity=0,
        string? confirmationToken=null,string requestId="withdraw-req",bool manualOperation=false)=>
        new(requestId,HostGeneBankAction.WithdrawToInventory,coreRevision,bankRevision,
            RecordId:recordId,TargetSlot:targetSlot,Quantity:quantity,ExpectedQuantity:expectedQuantity,
            ExpectedTargetMaterialId:targetMaterial,ExpectedTargetQuantity:expectedTargetQuantity,
            ConfirmationToken:confirmationToken,ManualOperation:manualOperation);

    internal HostGeneBankRequest MergeRequest(string sourceId,int sourceQuantity,string targetId,int targetQuantity,
        long coreRevision,long bankRevision,string? confirmationToken=null,string requestId="merge-req")=>
        new(requestId,HostGeneBankAction.MergeRecords,coreRevision,bankRevision,RecordId:sourceId,
            TargetRecordId:targetId,Quantity:1,ExpectedQuantity:sourceQuantity,
            ExpectedTargetQuantity:targetQuantity,ConfirmationToken:confirmationToken);

    internal HostGeneBankRequest ProtectionRequest(string recordId,int expectedQuantity,bool value,
        long coreRevision,long bankRevision,string requestId="protect-req")=>
        new(requestId,HostGeneBankAction.SetProtection,coreRevision,bankRevision,RecordId:recordId,
            Quantity:1,ExpectedQuantity:expectedQuantity,ProtectionValue:value);

    internal HostGeneBankPlanOutcome DepositWhole(int sourceSlot,string materialId,int quantity,
        HostGeneBankTemplate template,string prefix,long coreRevision=-1,long bankRevision=-1)
    {
        if(coreRevision<0)coreRevision=Store.Read().Revision;
        if(bankRevision<0)bankRevision=Bank().Revision;
        var slot=new GeneticInventorySlot(PlayerSlot(sourceSlot),materialId,quantity);
        var inventory=Snapshot(slot);
        return Planner().PlanDeposit(DepositRequest(sourceSlot,quantity,materialId,quantity,coreRevision,bankRevision),
            Source(slot,template),inventory,Ids(prefix),Time);
    }
}
