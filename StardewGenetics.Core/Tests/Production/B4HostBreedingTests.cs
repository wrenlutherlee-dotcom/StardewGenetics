using System.Collections.ObjectModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

internal sealed class BreedingTestEnv
{
    internal const string Owner="Demo.Breeding";
    internal const string SchemaId=Owner+".schema";
    internal const string SpeciesId=Owner+".species.crop";
    internal const string SaveId="save-b4-1";
    internal const string PlayerContainer="player:42";
    internal const string SeedItemId="(O)100";
    internal const string HarvestItemId="(O)101";
    internal const string SeedlingItemId="(O)DemoSeedling";
    internal const string SelfRule=Owner+".reproduction.self";
    internal const string CrossRule=Owner+".reproduction.cross";
    internal const string CloneRule=Owner+".reproduction.clone";
    internal static readonly GeneticTime Time=new("game:b4",10);
    private static readonly JsonSerializerOptions JsonOptions=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    internal GeneticsCore Core {get;}
    internal InMemoryCoreTransactionStore Store {get;}
    internal HostBreedingBindingIndex Mappings {get;}

    internal BreedingTestEnv(bool sexual=true,bool randomFailure=false,bool dualRole=false,
        Action<GeneticsCore,CoreSaveState>? seed=null)
    {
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
                new SpeciesDefinition(SpeciesId,schema,2,new Dictionary<string,IReadOnlyList<string>>{
                    ["A"]=new[]{"A","A"},["B"]=new[]{"B","B"}})
            },
            Bindings=BuildBindings(dualRole),
            Reproduction=sexual
                ?new[]
                {
                    new ReproductionDefinition(SelfRule,SpeciesId,ReproductionMode.SelfFertilization,
                        TransferMode.Pollination,Array.Empty<string>()),
                    new ReproductionDefinition(CrossRule,SpeciesId,ReproductionMode.CrossFertilization,
                        TransferMode.Pollination,Array.Empty<string>())
                }
                :new[]
                {
                    new ReproductionDefinition(CloneRule,SpeciesId,ReproductionMode.Clonal,
                        TransferMode.Direct,Array.Empty<string>())
                },
            Development=new[]
            {
                new DevelopmentRule(SpeciesId,1,8,1,8,Array.Empty<string>(),Array.Empty<string>(),
                    Array.Empty<string>(),0,0,randomFailure?0.25:0)
            }
        };
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(Owner,JsonSerializer.Serialize(pack,JsonOptions))});
        if(loaded.Errors.Count!=0||loaded.Core==null)
            throw new InvalidOperationException("Failed to load breeding test content: "+
                string.Join("; ",loaded.Errors.Select(error=>error.Code)));
        Core=loaded.Core;
        Core.FreezeRules();
        var save=Core.CreateSave(SaveId);
        seed?.Invoke(Core,save);
        Store=new InMemoryCoreTransactionStore(save.Export(0));
        Mappings=new HostBreedingBindingIndex(Core.Bindings,Core.Query.GetCatalog().Bindings,
            Core.ReproductionRules.Export());
    }

    private static SpeciesBinding[] BuildBindings(bool dualRole)
    {
        var list=new List<SpeciesBinding>
        {
            new("stardew",SeedItemId,MaterialRoles.Seed,SpeciesId),
            new("stardew",SeedItemId,MaterialRoles.Item,SpeciesId),
            new("stardew","100",MaterialRoles.Plant,SpeciesId),
            new("stardew",SeedlingItemId,MaterialRoles.Seed,SpeciesId),
            new("stardew","DemoSeedling",MaterialRoles.Plant,SpeciesId),
            new("stardew",SeedlingItemId,HostBreeding.SeedlingRole,SpeciesId)
        };
        if(dualRole)
            list.Add(new("stardew",SeedItemId,MaterialRoles.Harvest,SpeciesId));
        else
        {
            list.Add(new("stardew",HarvestItemId,MaterialRoles.Harvest,SpeciesId));
            list.Add(new("stardew",HarvestItemId,MaterialRoles.Item,SpeciesId));
        }
        return list.ToArray();
    }

    internal CoreSaveState Current()=>
        Core.TryRestoreSave(SaveId,Store.Read(),out var state)&&state!=null
            ?state:throw new InvalidOperationException("Current state unavailable.");

    internal CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
        Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;

    internal static GeneticRecord Record(GeneticsCore core,string[]? a=null,string[]? b=null)
    {
        var baseRecord=core.InitialMaterials.Create(SpeciesId);
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var pair in baseRecord.Material.Genes)genes[pair.Key]=pair.Value;
        genes["A"]=Array.AsReadOnly(a??new[]{"A","A"});
        genes["B"]=Array.AsReadOnly(b??new[]{"B","B"});
        return baseRecord with {Material=baseRecord.Material with {
            Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes)}};
    }

    internal GeneticInventorySnapshot Snapshot(HostBreedingState breeding,params GeneticInventorySlot[] physical)
    {
        var slots=new List<GeneticInventorySlot>(physical);
        slots.AddRange(HostBreedingObservation.Build(SaveId,breeding,Mappings,Core.Bindings)
            .Select(observed=>new GeneticInventorySlot(observed.Address,
                MaterialBindingCodec.TryDecode(observed.Binding,out var binding)&&binding!=null?binding.MaterialId:"?",
                observed.Quantity)));
        var ordered=slots.OrderBy(slot=>slot.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(slot=>slot.Address.SlotId,StringComparer.Ordinal).ToArray();
        var snapshot=new GeneticInventorySnapshot(HostBreeding.AdapterId,0,ordered);
        Assert.True(GeneticInventoryValidation.Valid(snapshot));
        return snapshot;
    }

    internal InventoryAddress PlayerSlot(int slot)=>
        new(HostBreeding.AdapterId,PlayerContainer,slot.ToString(System.Globalization.CultureInfo.InvariantCulture));

    internal HostBreedingState Breeding()
    {
        var current=Current();
        if(!HostBreedingStateCodec.TryReadExtension(current,out var state,out _,out var error)||state==null)
            throw new InvalidOperationException(error);
        return state;
    }

    internal HostBreedingPlanner Planner()=>
        new(Store,Restore,Core.Bindings,Mappings,Core.EffectiveRuleFingerprint!,SaveId,PlayerContainer);

    internal HostBreedingIds Ids(string prefix,int attempts=0,string? batchId=null)
    {
        var outputs=new string[attempts];
        var nodes=new string[attempts];
        var families=new string[attempts];
        for(int i=0;i<attempts;i++)
        {
            outputs[i]=prefix+"-out"+i;
            nodes[i]=prefix+"-node"+i;
            families[i]=prefix+"-fam"+i;
        }
        return new HostBreedingIds(prefix,prefix+"-op",batchId??prefix+"-batch",
            new[]{prefix+"-p0",prefix+"-p1"},outputs,nodes,families);
    }

    internal HostBreedingSourceItem SourceItem(int slot,string materialId,int quantity,int maxStack,
        string qualifiedItemId,bool harvestEligible=false)=>
        new(PlayerSlot(slot),slot,materialId,quantity,new HostGeneBankTemplate(qualifiedItemId,0,null,null),
            maxStack,"fp-"+materialId,"binding-"+materialId,harvestEligible);

    internal HostBreedingComputedAttempt[] ComputeAttempts(ReproductionParent first,ReproductionParent? second,
        string ruleId,int count,int seed=7)
    {
        var random=new Random(seed);
        var result=new List<HostBreedingComputedAttempt>();
        for(int i=0;i<count;i++)
        {
            var outcome=Core.Query.SimulateReproduction(ruleId,first,second,random);
            var assessment=outcome.Assessment??(outcome.Offspring!=null?Core.Query.AssessDevelopment(outcome.Offspring):null);
            result.Add(new HostBreedingComputedAttempt(outcome.Status,outcome.Fusion,outcome.Offspring,assessment));
        }
        return result.ToArray();
    }

    internal void Commit(HostBreedingPlanOutcome outcome)
    {
        Assert.NotNull(outcome.Core);
        var result=new CoreTransactions(Store,Restore).Commit(outcome.Core!);
        Assert.Equal(TransactionStatus.Committed,result.Status);
    }
}

public sealed class B4HostBreedingTests
{
    [Fact]
    public void BindingIndexFindsCanonicalSeedSeedlingAndRejectsClonalOnlySpecies()
    {
        var env=new BreedingTestEnv();
        Assert.Equal(BreedingTestEnv.SeedItemId,env.Mappings.CanonicalSeedItemId(BreedingTestEnv.SpeciesId));
        Assert.Equal(BreedingTestEnv.SeedlingItemId,env.Mappings.SeedlingItemId(BreedingTestEnv.SpeciesId));
        Assert.True(env.Mappings.IsSeedlingItem(BreedingTestEnv.SeedlingItemId));
        Assert.Equal("DemoSeedling",env.Mappings.SeedlingPlantObjectId(BreedingTestEnv.SpeciesId));
        Assert.True(env.Mappings.SupportsExperimentalPlant(BreedingTestEnv.SpeciesId));
        Assert.Equal(BreedingTestEnv.SpeciesId,
            env.Mappings.UniqueSpeciesForItem(BreedingTestEnv.HarvestItemId));
        Assert.Equal(BreedingTestEnv.SpeciesId,
            env.Mappings.UniqueSpeciesForItem(BreedingTestEnv.SeedlingItemId));

        var asexual=new BreedingTestEnv(sexual:false);
        Assert.False(asexual.Mappings.SupportsExperimentalPlant(BreedingTestEnv.SpeciesId));
    }

    [Fact]
    public void NurseryConsumesHarvestAndCreatesTimedSeedlingBatchPreservingLineage()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-h","family-h");
            save.Lifecycle.Track(found,"harvest-1",2,BreedingTestEnv.Time,"create-harvest");
        });
        var material=env.Current().Lifecycle.Find("harvest-1")!;
        var source=env.SourceItem(0,"harvest-1",2,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"harvest-1",2));
        var ids=env.Ids("nursery",attempts:2);
        var request=new HostBreedingRequest("req-nursery",HostBreedingAction.Nursery,0,0,
            SourceSlot:0,Quantity:2,ExpectedSourceQuantity:2,ExpectedMaterialId:"harvest-1",
            FeePerItem:20,DurationDays:1,TransplantReductionDays:1);
        var outcome=env.Planner().PlanNursery(request,source,
            new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1),new HostBreedingEmptySlot(env.PlayerSlot(2),2)},
            inventory,ids,BreedingTestEnv.Time,100);

        Assert.Equal(HostBreedingPlanStatus.Prepared,outcome.Status);
        Assert.Equal(40,outcome.MoneySpent);
        Assert.Equal(60,outcome.MoneyAfter);
        Assert.Equal(2,outcome.CreatedCount);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(
            new JointInventoryIntent(outcome.Core!,outcome.Inventory!)));
        env.Commit(outcome);

        var after=env.Current();
        Assert.Equal("core.consumed",after.Lifecycle.Find("harvest-1")!.State);
        foreach(var outputId in ids.OutputMaterialIds)
        {
            var child=after.Lifecycle.Find(outputId)!;
            Assert.Equal("core.active",child.State);
            Assert.Equal(1,child.Quantity);
            Assert.Equal(material.Record.Lineage,child.Record.Lineage);
            Assert.Equal(material.Record.Material.Genes["A"],child.Record.Material.Genes["A"]);
        }
        var projected=outcome.Projected!;
        Assert.DoesNotContain(projected.Slots,slot=>slot.Address==env.PlayerSlot(0));
        Assert.All(ids.OutputMaterialIds,id=>Assert.Contains(projected.Slots,
            slot=>slot.Address==HostBreedingAddress.Create(id)&&slot.MaterialId==id));
        Assert.DoesNotContain(projected.Slots,slot=>slot.Address.ContainerId==BreedingTestEnv.PlayerContainer);
        var batch=env.Breeding().Find(ids.BatchId)!;
        Assert.Equal(HostBreedingBatchKind.Nursery,batch.Kind);
        Assert.Equal(batch.SubmittedDay+1,batch.ReadyDay);
        Assert.Empty(batch.Parents);
        Assert.All(batch.Outputs,output=>Assert.Equal(BreedingTestEnv.SeedlingItemId,output.Template.QualifiedItemId));
        Assert.True(HostBreedingStateCodec.TryDecode(HostBreedingStateCodec.Encode(env.Breeding()),
            out var loaded,out _));
        var claimInventory=env.Snapshot(loaded!);
        var claimSlots=new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1),
            new HostBreedingEmptySlot(env.PlayerSlot(2),2)};
        var claimRequest=new HostBreedingRequest("claim-nursery",HostBreedingAction.ClaimBatch,1,1,
            Quantity:1,BatchId:ids.BatchId);
        Assert.Equal("host.breeding.not_ready",env.Planner().PlanClaim(claimRequest,claimSlots,
            claimInventory,env.Ids("nursery-early"),BreedingTestEnv.Time,batch.SubmittedDay).ErrorCode);
        Assert.Equal("host.breeding.no_space",env.Planner().PlanClaim(claimRequest,
            Array.Empty<HostBreedingEmptySlot>(),claimInventory,env.Ids("nursery-full"),
            BreedingTestEnv.Time,batch.ReadyDay).ErrorCode);
        var claim=env.Planner().PlanClaim(claimRequest,claimSlots,claimInventory,env.Ids("nursery-claim"),
            BreedingTestEnv.Time,batch.ReadyDay);
        Assert.Equal(HostBreedingPlanStatus.Prepared,claim.Status);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(new JointInventoryIntent(claim.Core!,claim.Inventory!)));
        env.Commit(claim);
        Assert.Equal(HostBreedingPersistedStatus.Claimed,env.Breeding().Find(ids.BatchId)!.Status);
        Assert.Equal(2,claim.OutputCount);
        Assert.All(ids.OutputMaterialIds,id=>Assert.Contains(claim.Projected!.Slots,
            slot=>slot.Address.ContainerId==BreedingTestEnv.PlayerContainer&&slot.MaterialId==id));
        Assert.DoesNotContain(claim.Projected!.Slots,slot=>HostBreedingAddress.IsCanonical(slot.Address));
        var nurseryEvent=env.Store.Find(outcome.Core!.Id)!.Events.Single();
        Assert.Equal("core.breeding.nursery",nurseryEvent.Type);
    }

    [Fact]
    public void NurseryRejectsInsufficientMoneyQuantityAndUnsuitableItemButDoesNotRequireEmptySlots()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-h","family-h");
            save.Lifecycle.Track(found,"harvest-1",2,BreedingTestEnv.Time,"create-harvest");
        });
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"harvest-1",2));
        var source=env.SourceItem(0,"harvest-1",2,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var request=new HostBreedingRequest("req-nursery",HostBreedingAction.Nursery,0,0,
            SourceSlot:0,Quantity:2,ExpectedSourceQuantity:2,ExpectedMaterialId:"harvest-1",
            FeePerItem:20,DurationDays:1,TransplantReductionDays:1);
        var empty=new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1),new HostBreedingEmptySlot(env.PlayerSlot(2),2)};

        Assert.Equal("host.breeding.insufficient_money",
            env.Planner().PlanNursery(request,source,empty,inventory,env.Ids("n1",2),
                BreedingTestEnv.Time,10).ErrorCode);
        var noSpace=env.Planner().PlanNursery(request,source,Array.Empty<HostBreedingEmptySlot>(),
            inventory,env.Ids("n2",2),BreedingTestEnv.Time,100);
        Assert.Equal(HostBreedingPlanStatus.Prepared,noSpace.Status);
        Assert.Equal(2,noSpace.AfterState!.Find(noSpace.BatchId)!.Outputs.Count);
        Assert.All(noSpace.Inventory!.Changes.Where(change=>change.After!=null),
            change=>Assert.True(HostBreedingAddress.IsCanonical(change.Address)));
        Assert.Equal("host.breeding.invalid_request",env.Planner().PlanNursery(request with{DurationDays=0},
            source,empty,inventory,env.Ids("n-zero-day",2),BreedingTestEnv.Time,100).ErrorCode);
        Assert.Equal("host.breeding.invalid_quantity",
            env.Planner().PlanNursery(request with{Quantity=3},source,empty,inventory,env.Ids("n3",2),
                BreedingTestEnv.Time,100).ErrorCode);
        var unproven=env.SourceItem(0,"harvest-1",2,999,BreedingTestEnv.HarvestItemId,harvestEligible:false);
        Assert.Equal("host.breeding.unsupported_item",
            env.Planner().PlanNursery(request,unproven,empty,inventory,env.Ids("n4",2),
                BreedingTestEnv.Time,100).ErrorCode);
        Assert.Equal(0,env.Store.Read().Revision);
    }

    [Fact]
    public void PartialNurseryKeepsRemainingHarvestAndStaleRevisionRejects()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-h","family-h");
            save.Lifecycle.Track(found,"harvest-1",2,BreedingTestEnv.Time,"create-harvest");
        });
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"harvest-1",2));
        var source=env.SourceItem(0,"harvest-1",2,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var request=new HostBreedingRequest("req-partial",HostBreedingAction.Nursery,0,0,
            SourceSlot:0,Quantity:1,ExpectedSourceQuantity:2,ExpectedMaterialId:"harvest-1",
            FeePerItem:20,DurationDays:1,TransplantReductionDays:1);
        var outcome=env.Planner().PlanNursery(request,source,
            new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1)},inventory,env.Ids("p1",1),
            BreedingTestEnv.Time,100);
        Assert.Equal(HostBreedingPlanStatus.Prepared,outcome.Status);
        env.Commit(outcome);
        var after=env.Current();
        Assert.Equal("core.active",after.Lifecycle.Find("harvest-1")!.State);
        Assert.Equal(1,after.Lifecycle.Find("harvest-1")!.Quantity);
        Assert.Equal("host.breeding.stale",
            env.Planner().PlanNursery(request,source,
                new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1)},
                inventory,env.Ids("p2",1),BreedingTestEnv.Time,100).ErrorCode);
        var stale=request with{ExpectedCoreRevision=0};
        Assert.Equal("host.breeding.stale",
            env.Planner().PlanNursery(stale,source,new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1)},
                env.Snapshot(env.Breeding()),env.Ids("p3",1),BreedingTestEnv.Time,100).ErrorCode);
    }

    [Fact]
    public void StartSelfBatchOccupiesParentsProducesChildrenAndClaimReturnsAll()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core,new[]{"A","a"},new[]{"B","b"}),
                "node-p","family-p");
            save.Lifecycle.Track(found,"parent-1",1,BreedingTestEnv.Time,"create-parent");
        });
        var record=env.Current().Lifecycle.Find("parent-1")!.Record;
        var source=env.SourceItem(0,"parent-1",1,999,BreedingTestEnv.SeedlingItemId);
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"parent-1",1));
        var first=new ReproductionParent("parent-1",record);
        var attempts=env.ComputeAttempts(first,first,BreedingTestEnv.SelfRule,3);
        var ids=env.Ids("start1",attempts.Length);
        var request=new HostBreedingRequest("req-start",HostBreedingAction.StartSelfBatch,0,0,
            SourceSlot:0,Quantity:3,ExpectedSourceQuantity:1,ExpectedMaterialId:"parent-1",
            FeePerItem:0,DurationDays:1,TransplantReductionDays:1,RuleId:BreedingTestEnv.SelfRule);
        var outcome=env.Planner().PlanStart(request,HostBreedingBatchKind.Self,new[]{source},attempts,
            inventory,ids,BreedingTestEnv.Time,currentDay:5);
        Assert.Equal(HostBreedingPlanStatus.Prepared,outcome.Status);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(
            new JointInventoryIntent(outcome.Core!,outcome.Inventory!)));
        env.Commit(outcome);

        var after=env.Current();
        Assert.Equal("core.consumed",after.Lifecycle.Find("parent-1")!.State);
        Assert.Equal(1,after.Lifecycle.Find("parent-1")!.Quantity);
        var breeding=env.Breeding();
        var batch=breeding.Find(ids.BatchId)!;
        Assert.Equal(HostBreedingPersistedStatus.InProgress,batch.Status);
        Assert.Equal(6,batch.ReadyDay);
        Assert.Equal(3,batch.AttemptsList.Count);
        Assert.Single(batch.Parents);
        Assert.Equal("parent-1",batch.Parents[0].MaterialId);
        Assert.NotEmpty(batch.Outputs);
        foreach(var output in batch.Outputs)
        {
            var child=after.Lifecycle.Find(output.MaterialId)!;
            Assert.Equal("core.active",child.State);
            Assert.NotNull(child.Record.Lineage);
            Assert.Equal(1,child.Record.Lineage!.Generation);
        }

        var afterState=env.Breeding();
        var outputCount=afterState.Find(ids.BatchId)!.Outputs.Count;
        var claimSlots=new List<HostBreedingEmptySlot>();
        for(int i=0;i<1+outputCount;i++)claimSlots.Add(new HostBreedingEmptySlot(env.PlayerSlot(1+i),1+i));
        var claimInventory=env.Snapshot(afterState);
        var claimRequest=new HostBreedingRequest("req-claim",HostBreedingAction.ClaimBatch,
            env.Store.Read().Revision,1,Quantity:1,BatchId:ids.BatchId);
        var notReady=env.Planner().PlanClaim(claimRequest,claimSlots,claimInventory,env.Ids("claim0"),
            BreedingTestEnv.Time,5);
        Assert.Equal("host.breeding.not_ready",notReady.ErrorCode);
        var claim=env.Planner().PlanClaim(claimRequest,claimSlots,claimInventory,env.Ids("claim2"),
            BreedingTestEnv.Time,6);
        Assert.Equal(HostBreedingPlanStatus.Prepared,claim.Status);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(
            new JointInventoryIntent(claim.Core!,claim.Inventory!)));
        env.Commit(claim);
        var claimed=env.Current();
        Assert.Equal(HostBreedingPersistedStatus.Claimed,env.Breeding().Find(ids.BatchId)!.Status);
        // 成功育种在开始时消耗亲本：生命周期终结但保留遗传记录，领取阶段不返还任何亲本物品。
        Assert.Equal("core.consumed",claimed.Lifecycle.Find("parent-1")!.State);
        Assert.Equal(1,claimed.Lifecycle.Find("parent-1")!.Quantity);
        Assert.NotNull(claimed.Lifecycle.Find("parent-1")!.Record.Lineage);
        Assert.DoesNotContain(claim.Projected!.Slots,slot=>slot.MaterialId=="parent-1");
        Assert.DoesNotContain(claim.Projected!.Slots,slot=>slot.Address==env.PlayerSlot(1+outputCount));
        Assert.DoesNotContain(claim.Projected!.Slots,slot=>HostBreedingAddress.IsCanonical(slot.Address));
        Assert.Equal(outputCount,claim.CreatedCount);
        Assert.Equal(outputCount,claim.OutputCount);
        Assert.DoesNotContain("parent-1",claim.OutputMaterialIds);
        Assert.Equal(outputCount,claim.OutputMaterialIds.Count);
    }

    [Fact]
    public void StartCrossSameSlotSplitsTwoIndividualsAndProducesTwoParents()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core,new[]{"A","a"},new[]{"B","b"}),
                "node-p","family-p");
            save.Lifecycle.Track(found,"parent-1",2,BreedingTestEnv.Time,"create-parent");
        });
        var record=env.Current().Lifecycle.Find("parent-1")!.Record;
        var source=env.SourceItem(0,"parent-1",2,999,BreedingTestEnv.SeedlingItemId);
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"parent-1",2));
        var ids=env.Ids("cross1",1);
        var first=new ReproductionParent("parent-1",record);
        var second=new ReproductionParent("parent-1:2",record);
        var attempts=env.ComputeAttempts(first,second,BreedingTestEnv.CrossRule,1);
        var request=new HostBreedingRequest("req-cross",HostBreedingAction.StartCrossBatch,0,0,
            SourceSlot:0,SecondSlot:0,Quantity:1,ExpectedSourceQuantity:2,ExpectedSecondQuantity:2,
            ExpectedMaterialId:"parent-1",ExpectedSecondMaterialId:"parent-1",
            DurationDays:1,TransplantReductionDays:1,RuleId:BreedingTestEnv.CrossRule);
        var outcome=env.Planner().PlanStart(request,HostBreedingBatchKind.Cross,new[]{source},attempts,
            inventory,ids,BreedingTestEnv.Time,currentDay:1);
        Assert.Equal(HostBreedingPlanStatus.Prepared,outcome.Status);
        env.Commit(outcome);
        var after=env.Current();
        Assert.Equal("core.consumed",after.Lifecycle.Find("parent-1")!.State);
        Assert.Equal(1,after.Lifecycle.Find("parent-1")!.Quantity);
        var batch=env.Breeding().Find(ids.BatchId)!;
        Assert.Equal(2,batch.Parents.Count);
        Assert.NotEqual(batch.Parents[0].MaterialId,batch.Parents[1].MaterialId);
        Assert.Contains(batch.Parents,parent=>parent.MaterialId=="parent-1");
        Assert.Contains(batch.Parents,parent=>parent.MaterialId==ids.ParentMaterialIds[0]);

        var secondStart=env.Planner().PlanStart(request with{RequestId="req-cross2",ExpectedCoreRevision=1,ExpectedBreedingRevision=1},HostBreedingBatchKind.Cross,new[]{source},attempts,
            env.Snapshot(env.Breeding()),env.Ids("cross2",1),BreedingTestEnv.Time,currentDay:1);
        Assert.Equal("host.breeding.source_changed",secondStart.ErrorCode);
    }

    [Fact]
    public void UprootMovesMaterialToExperimentalPlantWithoutDuplicateOrGenerationChange()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core,new[]{"A","a"},new[]{"B","b"}),
                "node-p","family-p");
            save.Lifecycle.Track(found,"plant-1",1,BreedingTestEnv.Time,"create-plant");
        });
        var cropAddress=HostPlantSlotAddress.Create("Farm",2,3);
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(cropAddress,"plant-1",1));
        var template=new HostGeneBankTemplate(BreedingTestEnv.SeedlingItemId,0,null,new[]
        {
            new KeyValuePair<string,string>(HostBreeding.TransplantDaysKey,"1"),
            new KeyValuePair<string,string>(HostBreeding.TransplantUsedKey,"1")
        });
        var request=new HostBreedingRequest("req-uproot",HostBreedingAction.UprootPlant,0,0,
            ExpectedMaterialId:"plant-1",LocationName:"Farm",TileX:2,TileY:3,Pot:false,
            DurationDays:1,TransplantReductionDays:1);
        var outcome=env.Planner().PlanUproot(request,cropAddress,"plant-1",BreedingTestEnv.SpeciesId,"100",
            new HostBreedingEmptySlot(env.PlayerSlot(5),5),template,inventory,env.Ids("uproot"),BreedingTestEnv.Time);
        Assert.Equal(HostBreedingPlanStatus.Prepared,outcome.Status);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(
            new JointInventoryIntent(outcome.Core!,outcome.Inventory!)));
        env.Commit(outcome);
        var after=env.Current();
        var tracked=after.Lifecycle.Find("plant-1")!;
        Assert.Equal("core.active",tracked.State);
        Assert.Equal(1,tracked.Quantity);
        Assert.Equal("node-p",tracked.Record.Lineage!.NodeId);
        Assert.Equal("family-p",tracked.Record.Lineage!.FamilyId);
        Assert.Equal(0,tracked.Record.Lineage!.Generation);
        Assert.Contains(outcome.Projected!.Slots,slot=>slot.Address==env.PlayerSlot(5)&&slot.MaterialId=="plant-1");
        Assert.DoesNotContain(outcome.Projected.Slots,slot=>slot.Address==cropAddress);
    }

    [Fact]
    public void HarvestEligibilityRequiresProvenanceForDualRoleItems()
    {
        var env=new BreedingTestEnv(dualRole:true,seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-h","family-h");
            save.Lifecycle.Track(found,"harvest-1",1,BreedingTestEnv.Time,"create-harvest");
        });
        var material=env.Current().Lifecycle.Find("harvest-1")!;
        Assert.False(HostBreedingEligibility.IsHarvestItem(BreedingTestEnv.SeedItemId,BreedingTestEnv.SpeciesId,
            env.Mappings,material,Array.Empty<MaterialHistoryEntry>(),_=>null,out var error));
        Assert.Equal("host.breeding.harvest_role_unproven",error);
        var receipt=new TransactionReceipt("core.harvest:abc","fp",1)
        {
            Events=Array.AsReadOnly(new[]{new GeneticEvent("core.harvest:abc",0,1,"core.harvest","mother","{}")})
        };
        Assert.True(HostBreedingEligibility.IsHarvestItem(BreedingTestEnv.SeedItemId,BreedingTestEnv.SpeciesId,
            env.Mappings,material,new[]{new MaterialHistoryEntry(1,"core.harvest:abc:output:harvest-1","harvest-1",
                BreedingTestEnv.Time,"core.lifecycle.created",null,"core.active",1,null)},
            id=>id=="core.harvest:abc"?receipt:null,out error));

        var pure=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-h","family-h");
            save.Lifecycle.Track(found,"harvest-1",1,BreedingTestEnv.Time,"create-harvest");
        });
        var harvest= pure.Current().Lifecycle.Find("harvest-1")!;
        Assert.True(HostBreedingEligibility.IsHarvestItem(BreedingTestEnv.HarvestItemId,BreedingTestEnv.SpeciesId,
            pure.Mappings,harvest,Array.Empty<MaterialHistoryEntry>(),_=>null,out error));
        Assert.False(HostBreedingEligibility.IsHarvestItem(BreedingTestEnv.SeedItemId,BreedingTestEnv.SpeciesId,
            pure.Mappings,harvest,Array.Empty<MaterialHistoryEntry>(),_=>null,out error));
    }

    [Fact]
    public void GrowthRulesUseRealPhaseProgressAndReduceOnlyAllowedDays()
    {
        Assert.Equal(0,HostBreedingGrowthRules.GrowthDays(new[]{2,2,0},0,0,false));
        Assert.Equal(1,HostBreedingGrowthRules.GrowthDays(new[]{2,2,0},0,1,false));
        Assert.Equal(2,HostBreedingGrowthRules.GrowthDays(new[]{2,2,0},1,0,false));
        Assert.Equal(4,HostBreedingGrowthRules.GrowthDays(new[]{2,2,0},3,0,false));
        Assert.Equal(4,HostBreedingGrowthRules.GrowthDays(new[]{2,2},2,5,true));
        Assert.Equal(new[]{1,2,0},HostBreedingGrowthRules.ReduceDays(new[]{2,2,0},1));
        Assert.Equal(new[]{1,0,0},HostBreedingGrowthRules.ReduceDays(new[]{2,2,0},10));
        Assert.True(HostBreedingGrowthRules.CanUproot(0,3,false,false,false,false,false,1));
        Assert.False(HostBreedingGrowthRules.CanUproot(0,3,false,false,false,false,false,0));
        Assert.False(HostBreedingGrowthRules.CanUproot(2,3,false,false,false,false,false,5));
        Assert.False(HostBreedingGrowthRules.CanUproot(0,3,true,false,false,false,false,5));
    }

    [Fact]
    public void StateCodecAndRecoveryWhitelistRejectCorruptPayloadsAndWrongMoneyEvidence()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-h","family-h");
            save.Lifecycle.Track(found,"harvest-1",2,BreedingTestEnv.Time,"create-harvest");
        });
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"harvest-1",2));
        var source=env.SourceItem(0,"harvest-1",2,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var request=new HostBreedingRequest("req-nursery",HostBreedingAction.Nursery,0,0,
            SourceSlot:0,Quantity:2,ExpectedSourceQuantity:2,ExpectedMaterialId:"harvest-1",
            FeePerItem:20,DurationDays:1,TransplantReductionDays:1);
        var outcome=env.Planner().PlanNursery(request,source,
            new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1),new HostBreedingEmptySlot(env.PlayerSlot(2),2)},
            inventory,env.Ids("n",2),BreedingTestEnv.Time,100);
        Assert.Equal(HostBreedingPlanStatus.Prepared,outcome.Status);
        var intent=new JointInventoryIntent(outcome.Core!,outcome.Inventory!);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
        var evidence=new HostBreedingMoneyEvidence(outcome.Core!.Id,100,60);
        Assert.True(HostJointRecoveryJournal.ValidBreedingMoneyEvidence(evidence,intent));
        Assert.False(HostJointRecoveryJournal.ValidBreedingMoneyEvidence(
            new HostBreedingMoneyEvidence(outcome.Core.Id,100,59),intent));
        Assert.False(HostJointRecoveryJournal.ValidBreedingMoneyEvidence(
            new HostBreedingMoneyEvidence("other",100,60),intent));
        var changedPlan=new GeneticInventoryPlan(outcome.Inventory!.TransactionId,
            outcome.Inventory.AdapterId,outcome.Inventory.ExpectedRevision,
            outcome.Inventory.Changes.Take(1).ToArray());
        Assert.False(HostBreedingIntentValidation.IsBreedingInventoryOnly(
            new JointInventoryIntent(outcome.Core,changedPlan)));

        var encoded=HostBreedingStateCodec.Encode(HostBreedingState.Empty);
        Assert.True(HostBreedingStateCodec.TryDecode(encoded,out var empty,out var error));
        Assert.NotNull(empty);
        Assert.Null(error);
        var template=new HostGeneBankTemplate("(O)DemoSeedling",0,new HostGeneBankColor(10,20,30,40),
            new[]{new KeyValuePair<string,string>(HostBreeding.TransplantDaysKey,"1")});
        var sampleState=new HostBreedingState(new[]
        {
            new HostBreedingBatchState("batch-sample",HostBreedingBatchKind.Self,BreedingTestEnv.SpeciesId,
                BreedingTestEnv.SelfRule,HostBreedingPersistedStatus.InProgress,1,2,1,
                new[]{new HostBreedingParentState(0,"parent-x",template)},
                new[]{new HostBreedingAttemptState(0,"Formed",null,false,false,2,null)},
                Array.Empty<HostBreedingOutputState>())
        });
        var roundTrip=HostBreedingStateCodec.Encode(sampleState);
        Assert.True(HostBreedingStateCodec.TryDecode(roundTrip,out var decodedState,out error));
        var decodedTemplate=decodedState!.Find("batch-sample")!.Parents[0].Template;
        Assert.Equal(template.Color,decodedTemplate.Color);
        Assert.Equal("1",decodedTemplate.ModData.Single().Value);
        Assert.False(HostBreedingStateCodec.TryDecode("{}",out _,out _));
        Assert.False(HostBreedingStateCodec.TryDecode(
            encoded.Replace("\"Version\":1","\"Version\":2",StringComparison.Ordinal),out _,out _));
        var address=HostBreedingAddress.Create("slot-a");
        Assert.True(HostBreedingAddress.TryParse(address,out var id));
        Assert.Equal("slot-a",id);
        Assert.False(HostBreedingAddress.TryParse(
            new InventoryAddress(HostBreeding.AdapterId,HostBreeding.ContainerId,"bad id"),out _));
    }

    [Fact]
    public void StartRejectsStaleAndInvalidAttemptsWithoutMutation()
    {
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-p","family-p");
            save.Lifecycle.Track(found,"parent-1",1,BreedingTestEnv.Time,"create-parent");
        });
        var record=env.Current().Lifecycle.Find("parent-1")!.Record;
        var source=env.SourceItem(0,"parent-1",1,999,BreedingTestEnv.SeedlingItemId);
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"parent-1",1));
        var first=new ReproductionParent("parent-1",record);
        var attempts=env.ComputeAttempts(first,first,BreedingTestEnv.SelfRule,1);
        var request=new HostBreedingRequest("req-start",HostBreedingAction.StartSelfBatch,0,0,
            SourceSlot:0,Quantity:1,ExpectedSourceQuantity:1,ExpectedMaterialId:"parent-1",
            DurationDays:1,TransplantReductionDays:1,RuleId:BreedingTestEnv.SelfRule);
        var firstOutcome=env.Planner().PlanStart(request,HostBreedingBatchKind.Self,new[]{source},attempts,
            inventory,env.Ids("ok",1,batchId:"same"),BreedingTestEnv.Time,1);
        Assert.Equal(HostBreedingPlanStatus.Prepared,firstOutcome.Status);
        env.Commit(firstOutcome);
        Assert.Equal("host.breeding.duplicate_batch",
            env.Planner().PlanStart(request with{RequestId="dup",ExpectedCoreRevision=1,ExpectedBreedingRevision=1},HostBreedingBatchKind.Self,new[]{source},attempts,
                env.Snapshot(env.Breeding()),env.Ids("dup2",1,batchId:"same"),BreedingTestEnv.Time,1).ErrorCode);
        var fresh=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-p","family-p");
            save.Lifecycle.Track(found,"parent-1",1,BreedingTestEnv.Time,"create-parent");
        });
        var freshSource=fresh.SourceItem(0,"parent-1",1,999,BreedingTestEnv.SeedlingItemId);
        var freshInventory=fresh.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(fresh.PlayerSlot(0),"parent-1",1));
        var invalidAttempts=new[]{new HostBreedingComputedAttempt(ReproductionStatus.Formed,null,null,null)};
        var invalid=fresh.Planner().PlanStart(request with{RequestId="bad"},HostBreedingBatchKind.Self,
            new[]{freshSource},invalidAttempts,freshInventory,fresh.Ids("bad",1,batchId:"badbatch"),
            BreedingTestEnv.Time,1);
        Assert.Equal("host.breeding.invalid_attempt",invalid.ErrorCode);
    }
}
