using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

internal sealed class HostEngineeringTestEnv
{
    internal const string Owner="Demo.Engineering";
    internal const string SchemaId=Owner+".schema";
    internal const string SpeciesId=Owner+".species.crop";
    internal const string SpeciesAlt=Owner+".species.alt";
    internal const string CarrierId=Owner+".carrier.standard";
    internal const string SaveId="save-b62";
    internal const string PlayerContainer="player:42";
    internal const string SeedItem="(O)100";
    internal const string HarvestItem="(O)101";
    internal const string VegItem="(O)102";
    internal const string LoadedCarrierItem="(O)200";
    internal const string BlankCarrierItem="(O)201";
    internal const string GameteItem="(O)301";
    internal const string GameteAltItem="(O)302";
    internal const string UnrelatedItem="(O)999";
    internal static readonly GeneticTime Time=new("stardew:"+SaveId,100);
    private static readonly JsonSerializerOptions JsonOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    internal GeneticsCore Core {get;}
    internal InMemoryCoreTransactionStore Store {get;}
    internal HostGameplayPolicyRegistry PolicyRegistry {get;}=new();
    internal IGeneticsHostPolicyRegistry Policies {get;}
    internal byte[] Secret {get;}=Enumerable.Repeat((byte)7,32).ToArray();
    internal static readonly HostEngineeringEnvironment Environment=new(42,1,600,"spring");

    private readonly int extractionFee;
    private readonly int editingFee;
    private readonly int surcharge;

    internal HostEngineeringTestEnv(Action<GeneticsCore,CoreSaveState>? seed=null,
        Action<IGeneticsHostPolicyRegistry>? configurePolicies=null,int extractionFee=200,
        int editingFee=500,int surcharge=100,bool includeHeat=false,bool includeGameteItems=false,
        bool includeAutoCrop=false)
    {
        this.extractionFee=extractionFee;
        this.editingFee=editingFee;
        this.surcharge=surcharge;
        var schema=new SchemaReference(SchemaId,1);
        var loci=new List<LocusSpec>
        {
            new("Growth",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
            new("Color",1,40,new[]{new AlleleSpec("R",1),new AlleleSpec("r",0)}),
            new("Flavor",2,20,new[]{new AlleleSpec("F",1),new AlleleSpec("f",0)})
        };
        if(includeHeat)loci.Add(new LocusSpec("Heat",1,70,new[]{new AlleleSpec("T",1),new AlleleSpec("t",0)}));
        var bindings=new List<SpeciesBinding>
        {
            new("stardew",SeedItem,MaterialRoles.Seed,SpeciesId),
            new("stardew",SeedItem,MaterialRoles.Item,SpeciesId),
            new("stardew",HarvestItem,MaterialRoles.Harvest,SpeciesId),
            new("stardew",HarvestItem,MaterialRoles.Item,SpeciesId),
            new("stardew",VegItem,MaterialRoles.Vegetative,SpeciesId),
            new("stardew",VegItem,MaterialRoles.Item,SpeciesId)
        };
        if(includeGameteItems)
        {
            bindings.Add(new("stardew",GameteItem,MaterialRoles.Gamete,SpeciesId));
            bindings.Add(new("stardew",GameteAltItem,MaterialRoles.Gamete,SpeciesAlt));
        }
        var pack=new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId=Owner,
            Version="1.0.0",
            Schemas=new[]
            {
                new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)},
                    loci.ToArray())
            },
            Species=new[]
            {
                new SpeciesDefinition(SpeciesId,schema,2,new Dictionary<string,IReadOnlyList<string>>{
                    ["Growth"]=new[]{"A","a"},["Color"]=new[]{"R","r"},["Flavor"]=new[]{"F","f"}}),
                new SpeciesDefinition(SpeciesAlt,schema,2,new Dictionary<string,IReadOnlyList<string>>{
                    ["Growth"]=new[]{"A","a"},["Color"]=new[]{"R","r"},["Flavor"]=new[]{"F","f"}})
            },
            Bindings=bindings.ToArray(),
            Effects=new[]
            {
                new EffectDefinition(Owner+".effect.growth",EffectAggregation.Sum,0,100),
                new EffectDefinition(Owner+".effect.color",EffectAggregation.DiscreteSet)
            },
            Traits=new[]
            {
                new TraitRule(Owner+".trait.growth.A",schema,Owner+".effect.growth",
                    new[]{new AlleleCondition("Growth","A",1)},10,NumericValue:1.5),
                new TraitRule(Owner+".trait.growth.noA",schema,Owner+".effect.growth",
                    new[]{new AlleleCondition("Growth","A",0,0)},10,NumericValue:1.0),
                new TraitRule(Owner+".trait.color.R",schema,Owner+".effect.color",
                    new[]{new AlleleCondition("Color","R",1)},10,DiscreteValue:"Red"),
                new TraitRule(Owner+".trait.color.noR",schema,Owner+".effect.color",
                    new[]{new AlleleCondition("Color","R",0,0)},10,DiscreteValue:"White")
            },
            InheritanceCarriers=new[]{new InheritanceCarrierDefinition(CarrierId,LoadedCarrierItem,BlankCarrierItem)},
            Development=includeGameteItems?new[]
            {
                new DevelopmentRule(SpeciesId,2,2,2,2,Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>()),
                new DevelopmentRule(SpeciesAlt,2,2,2,2,Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())
            }:Array.Empty<DevelopmentRule>(),
            Reproduction=includeAutoCrop?new[]
            {
                new ReproductionDefinition(Owner+".reproduction.auto.self",SpeciesId,
                    ReproductionMode.SelfFertilization,TransferMode.Pollination,Array.Empty<string>()),
                new ReproductionDefinition(Owner+".reproduction.auto.cross",SpeciesId,
                    ReproductionMode.CrossFertilization,TransferMode.Pollination,Array.Empty<string>()),
                new ReproductionDefinition(Owner+".reproduction.auto.clone",SpeciesId,
                    ReproductionMode.Clonal,TransferMode.Direct,Array.Empty<string>())
            }:Array.Empty<ReproductionDefinition>(),
            InheritanceCapabilities=new[]
            {
                new SpeciesInheritanceCapability(SpeciesId,
                    new[]{MaterialRoles.Seed,MaterialRoles.Harvest,MaterialRoles.Vegetative},
                    new[]{MaterialRoles.Seed,MaterialRoles.Vegetative}),
                new SpeciesInheritanceCapability(SpeciesAlt,
                    new[]{MaterialRoles.Seed,MaterialRoles.Harvest,MaterialRoles.Vegetative},
                    new[]{MaterialRoles.Seed,MaterialRoles.Vegetative})
            }
        };
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(Owner,JsonSerializer.Serialize(pack,JsonOptions))});
        if(loaded.Errors.Count!=0||loaded.Core==null)
            throw new InvalidOperationException("Failed to load engineering test content: "+
                string.Join("; ",loaded.Errors.Select(e=>e.Code)));
        Core=loaded.Core;
        if(includeAutoCrop)
        {
            var session=new RegistrationSession(Core);
            Assert.Equal(1,HostDefaultCropRegistration.Register(Core,session.ForOwner(Owner),Owner,SpeciesId,
                new[]{new HostDefaultCropCandidate("R1AutoSeed","R1AutoHarvest",true)},_=>{}));
            session.Close();
        }
        Core.FreezeRules();
        var save=Core.CreateSave(SaveId);
        seed?.Invoke(Core,save);
        Store=new InMemoryCoreTransactionStore(save.Export(0));
        Policies=PolicyRegistry.ForOwner(Owner);
        RegisterDefaultPolicies();
        configurePolicies?.Invoke(Policies);
    }

    private void RegisterDefaultPolicies()
    {
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,Policies.RegisterBaseRule(
            new HostGameplayBaseRuleDefinition(Owner+".rule.extract.fee",HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),extractionFee,"Extraction",1)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,Policies.RegisterBaseRule(
            new HostGameplayBaseRuleDefinition(Owner+".rule.edit.fee",HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.GeneEditing),editingFee,"Edit",1)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,Policies.RegisterBaseRule(
            new HostGameplayBaseRuleDefinition(Owner+".rule.edit.surcharge",
                HostGameplayPolicyKind.ModificationSurcharge,
                new HostGameplayPolicyScope(HostGameplayOperationKind.GeneEditing),surcharge,"Surcharge",1)));
    }

    internal HostGameplayPolicyEngine Engine()=>PolicyRegistry.TryFreeze()!;

    internal CoreSaveSnapshot Raw()=>Store.Read();

    internal CoreSaveState Current()=>
        Core.TryRestoreSave(SaveId,Store.Read(),out var state)&&state!=null
            ?state:throw new InvalidOperationException("State unavailable.");

    internal CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
        Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;

    internal static GeneticRecord Record(GeneticsCore core,string[]? growth=null,string[]? color=null,
        string[]? flavor=null,string species=SpeciesId)
    {
        var created=core.InitialMaterials.Create(species);
        var genes=created.Material.Genes.ToDictionary(p=>p.Key,
            p=>(IReadOnlyList<string>)p.Value.ToArray(),StringComparer.Ordinal);
        genes["Growth"]=Array.AsReadOnly(growth??new[]{"A","a"});
        genes["Color"]=Array.AsReadOnly(color??new[]{"R","r"});
        genes["Flavor"]=Array.AsReadOnly(flavor??new[]{"F","f"});
        return created with {Material=created.Material with {
            Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes)}};
    }

    internal void MutateSeed(Action<CoreSaveState> mutate)
    {
        var snapshot=Store.Read();
        var state=Restore(snapshot)!;
        mutate(state);
        Store.TryCommit(snapshot.Revision,state.Export(snapshot.Revision+1),
            new TransactionReceipt("seed-"+snapshot.Revision,"seed",snapshot.Revision+1));
    }

    internal static string TrackCarrier(CoreSaveState state,string carrierId,string locus,int copy,string allele,
        string sourceMaterialId,string definitionId=CarrierId,int quantity=1)
    {
        var payload=new InheritanceCarrierPayload(definitionId,LoadedCarrierItem,SpeciesId,
            new SchemaReference(SchemaId,1),locus,copy,allele,sourceMaterialId,Time,"source-"+sourceMaterialId);
        var carrier=new InheritanceCarrier(1,payload){MaterialId=carrierId};
        var tracked=state.Lifecycle.TrackCarrier(carrier,carrierId,quantity,Time,"track-"+carrierId);
        Assert.NotNull(tracked);
        return carrierId;
    }

    internal HostEngineeringPlan Plan(HostEngineeringRequest request,HostEngineeringInventoryView view,
        int money=10000,HostGeneBankState? bank=null,int bankRevision=0,
        HostGameplayPolicyEngine? engine=null,HostEngineeringEnvironment? environment=null)
    {
        var raw=Raw();
        var state=Restore(raw)!;
        var planner=new HostEngineeringPlanner(Core,SaveId,PlayerContainer,engine??Engine(),Secret);
        return planner.Plan(raw,state,request,view,bank??HostGeneBankState.Empty,bankRevision,money,
            environment??Environment);
    }

    internal HostEngineeringPlan GametePlan(HostEngineeringRequest request,HostEngineeringInventoryView view,
        int money=10000,HostGameplayPolicyEngine? engine=null,HostEngineeringEnvironment? environment=null)
    {
        var raw=Raw();
        var state=Restore(raw)!;
        var planner=new HostGameteEngineeringPlanner(Core,SaveId,PlayerContainer,engine??Engine(),Secret);
        return planner.Plan(raw,state,request,view,money,environment??Environment);
    }

    internal PreparedTransaction CommitCore(HostEngineeringPlan plan)
    {
        Assert.True(plan.Prepared,plan.ErrorCode);
        var raw=Raw();
        var transactions=new CoreTransactions(Store,Restore);
        var prepared=transactions.Prepare(plan.TransactionId,plan.TransactionFingerprint,raw.Revision,
            state=>plan.ApplyCore!(state),out var tx,plan.Events);
        Assert.Equal(TransactionStatus.Prepared,prepared.Status);
        Assert.NotNull(tx);
        var result=transactions.Commit(tx!);
        Assert.Equal(TransactionStatus.Committed,result.Status);
        return tx!;
    }

    internal HostEngineeringInventoryView View(params ContainerSpec[] containers)
    {
        var state=Current();
        var metas=new List<HostEngineeringContainerMeta>
        {
            new("player",PlayerContainer,HostEngineeringContainerKind.Player,12)
        };
        var slots=new List<HostEngineeringSlotData>();
        foreach(var container in containers)
        {
            if(container.Kind==HostEngineeringContainerKind.Player)
            {
                // replace default player capacity
                metas[0]=new HostEngineeringContainerMeta("player",PlayerContainer,
                    HostEngineeringContainerKind.Player,container.Capacity);
                AddPhysicalSlots(slots,container,"player",PlayerContainer);
            }
            else if(container.Kind==HostEngineeringContainerKind.Chest)
            {
                var meta=new HostEngineeringContainerMeta(container.PublicId,container.PublicId,
                    HostEngineeringContainerKind.Chest,container.Capacity,"Farm",12,7);
                metas.Add(meta);
                AddPhysicalSlots(slots,container,meta.PublicId,meta.InternalContainerId);
            }
            else
            {
                metas.Add(new HostEngineeringContainerMeta("gene-bank","gene-bank",
                    HostEngineeringContainerKind.GeneBank,HostGeneBank.MaximumRecords));
            }
        }
        if(!containers.Any(c=>c.Kind==HostEngineeringContainerKind.Player))
        {
            // default empty player inventory
            for(int i=0;i<12;i++)slots.Add(EmptySlot(new InventoryAddress("stardew.inventory",PlayerContainer,i.ToString())));
        }
        foreach(var container in containers.Where(c=>c.Kind==HostEngineeringContainerKind.GeneBank))
        {
            var bank=container.Bank??HostGeneBankState.Empty;
            foreach(var record in bank.Records)
            {
                var address=HostGeneBankAddress.Create(record.RecordId);
                if(record.Carrier)
                {
                    var carrier=state.Lifecycle.FindCarrier(record.MaterialId);
                    slots.Add(new HostEngineeringSlotData(address,true,false,record.Template.QualifiedItemId,
                        record.Quantity,999,record.Template.Quality,record.Template.Color,
                        record.Template.ModData,record.Template.Fingerprint(),null,
                        InheritanceCarrierBindingCodec.Encode(new(1,SaveId,record.MaterialId)),
                        record.MaterialId,HostEngineeringTrackedKind.Carrier,
                        carrier?.Carrier?.Payload?.SourceSpeciesId,null,
                        carrier?.Carrier?.Payload?.DefinitionId));
                }
                else
                {
                    var material=state.Lifecycle.Find(record.MaterialId);
                    slots.Add(new HostEngineeringSlotData(address,true,false,record.Template.QualifiedItemId,
                        record.Quantity,999,record.Template.Quality,record.Template.Color,
                        record.Template.ModData,record.Template.Fingerprint(),
                        MaterialBindingCodec.Encode(new(1,SaveId,record.MaterialId)),null,
                        record.MaterialId,HostEngineeringTrackedKind.Material,
                        material?.Record.Material.Identity.SpeciesId,material?.Record.Material.Kind));
                }
            }
        }
        var ordered=slots.OrderBy(s=>s.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(s=>s.Address.SlotId,StringComparer.Ordinal).ToArray();
        return new HostEngineeringInventoryView(0,metas,ordered);
    }

    private void AddPhysicalSlots(List<HostEngineeringSlotData> slots,ContainerSpec container,
        string publicId,string internalId)
    {
        var state=Current();
        var byIndex=container.Slots.ToDictionary(s=>s.Index);
        for(int i=0;i<container.Capacity;i++)
        {
            var address=new InventoryAddress("stardew.inventory",internalId,i.ToString());
            if(!byIndex.TryGetValue(i,out var spec)||spec.Kind==SlotKind.Empty)
            {
                slots.Add(EmptySlot(address));
                continue;
            }
            slots.Add(BuildSlot(address,spec,state));
        }
    }

    private HostEngineeringSlotData BuildSlot(InventoryAddress address,SlotSpec spec,CoreSaveState state)
    {
        var modData=new List<KeyValuePair<string,string>>();
        if(spec.ModData!=null)modData.AddRange(spec.ModData);
        if(spec.Kind==SlotKind.Material)
        {
            var material=state.Lifecycle.Find(spec.TrackedId!)!;
            string binding=MaterialBindingCodec.Encode(new(1,SaveId,spec.TrackedId!));
            modData.Add(new(HostEngineeringKeys.MaterialBinding,binding));
            return new HostEngineeringSlotData(address,true,false,spec.ItemId??SeedItem,spec.Quantity,999,
                spec.Quality,null,modData,"fp:"+spec.TrackedId+":"+spec.Quantity,binding,null,
                spec.TrackedId,HostEngineeringTrackedKind.Material,
                material.Record.Material.Identity.SpeciesId,material.Record.Material.Kind);
        }
        if(spec.Kind==SlotKind.Carrier)
        {
            var carrier=state.Lifecycle.FindCarrier(spec.TrackedId!)!;
            string binding=InheritanceCarrierBindingCodec.Encode(new(1,SaveId,spec.TrackedId!));
            modData.Add(new(HostEngineeringKeys.CarrierBinding,binding));
            return new HostEngineeringSlotData(address,true,false,spec.ItemId??LoadedCarrierItem,
                spec.Quantity,999,spec.Quality,null,modData,"fp:"+spec.TrackedId+":"+spec.Quantity,
                null,binding,spec.TrackedId,HostEngineeringTrackedKind.Carrier,
                carrier.Carrier.Payload!.SourceSpeciesId,null,carrier.Carrier.Payload.DefinitionId);
        }
        bool blank=string.Equals(spec.ItemId,BlankCarrierItem,StringComparison.Ordinal);
        return new HostEngineeringSlotData(address,true,false,spec.ItemId??UnrelatedItem,spec.Quantity,999,
            spec.Quality,null,modData,"fp:plain:"+spec.ItemId+":"+spec.Quantity,null,null,null,null,
            null,null,null,blank,spec.Invalid);
    }

    private static HostEngineeringSlotData EmptySlot(InventoryAddress address)=>
        new(address,true,true);

    internal HostGeneBankState BankWith(params HostGeneBankRecordState[] records)=>new(records);

    internal HostEngineeringRequest ExtractRequest(string requestId="req-extract",string sourceSlot="0",
        string sourceContainer="player",string locus="Growth",int copy=0,
        string? blankContainer=null,string? blankSlot=null,
        HostEngineeringSlotRef? output=null,int? expectedGold=null,string? planToken=null,
        HostEngineeringInfoVisibility visibility=HostEngineeringInfoVisibility.Full,
        string role=MaterialRoles.Harvest)
        =>new(requestId,HostEngineeringOperation.Extraction,CurrentRawRevision,new(sourceContainer,sourceSlot),
            role,locus,copy,CarrierId,null,
            blankContainer==null?null:new(blankContainer,blankSlot??string.Empty),output,visibility,
            expectedGold,planToken);

    internal long CurrentRawRevision=>Store.Read().Revision;

    internal HostEngineeringRequest EditRequest(IReadOnlyList<HostEngineeringReplacement> replacements,
        string requestId="req-edit",string targetContainer="player",string targetSlot="0",
        string role=MaterialRoles.Seed,HostEngineeringSlotRef? output=null,int? expectedGold=null,
        string? planToken=null,HostEngineeringInfoVisibility visibility=HostEngineeringInfoVisibility.Full)
        =>new(requestId,HostEngineeringOperation.GeneEditing,CurrentRawRevision,
            new(targetContainer,targetSlot),role,null,-1,null,replacements,null,output,visibility,
            expectedGold,planToken);
}

internal enum SlotKind { Empty, Material, Carrier, Plain }

internal sealed record SlotSpec(int Index,SlotKind Kind,string? TrackedId=null,string? ItemId=null,
    int Quantity=1,int Quality=0,bool IsBlank=false,bool Invalid=false,string? CarrierBinding=null,
    IReadOnlyList<KeyValuePair<string,string>>? ModData=null)
{
    internal static SlotSpec Empty(int index)=>new(index,SlotKind.Empty);
    internal static SlotSpec Material(int index,string trackedId,string itemId=HostEngineeringTestEnv.SeedItem,
        int quantity=1,int quality=0,IReadOnlyList<KeyValuePair<string,string>>? modData=null)=>
        new(index,SlotKind.Material,trackedId,itemId,quantity,quality,ModData:modData);
    internal static SlotSpec Carrier(int index,string trackedId,int quantity=1,
        string itemId=HostEngineeringTestEnv.LoadedCarrierItem)=>
        new(index,SlotKind.Carrier,trackedId,itemId,quantity);
    internal static SlotSpec Plain(int index,string itemId,int quantity=1,bool invalid=false)=>
        new(index,SlotKind.Plain,null,itemId,quantity,0,itemId.Equals("(O)201",StringComparison.Ordinal),
            invalid);
}

internal sealed record ContainerSpec(HostEngineeringContainerKind Kind,string PublicId,int Capacity,
    IReadOnlyList<SlotSpec> Slots,HostGeneBankState? Bank=null)
{
    internal static ContainerSpec Player(params SlotSpec[] slots)=>new(
        HostEngineeringContainerKind.Player,"player",Math.Max(12,slots.Select(s=>s.Index).DefaultIfEmpty(-1).Max()+1),slots);
    internal static ContainerSpec Chest(string location,int x,int y,params SlotSpec[] slots)=>
        new(HostEngineeringContainerKind.Chest,
            HostInventoryAddressEvidence.ChestSlot(location,x,y,0).ContainerId,
            Math.Max(27,slots.Select(s=>s.Index).DefaultIfEmpty(-1).Max()+1),slots);
    internal static ContainerSpec GeneBank(HostGeneBankState bank,int capacity=HostGeneBank.MaximumRecords)=>
        new(HostEngineeringContainerKind.GeneBank,"gene-bank",capacity,Array.Empty<SlotSpec>(),bank);
}
