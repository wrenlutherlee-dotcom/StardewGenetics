using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Tests;

public sealed class HostRecoveryJournalTests : IDisposable
{
    private readonly string directory=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N"));
    private string JournalPath=>Path.Combine(directory,"journal.json");
    public HostRecoveryJournalTests()=>Directory.CreateDirectory(directory);
    private HostJointRecoveryJournal Open(string save="save")=>new(JournalPath,save);
    private static JointInventoryIntent Intent()=>new(
        new PreparedTransaction("tx","fingerprint",0,"candidate"),
        new GeneticInventoryPlan("tx","adapter",0,Array.Empty<InventorySlotChange>()));
    private static JointInventoryIntent HarvestIntent(string transactionId,
        string materialId,long cycle,bool regrows)
    {
        string payload=System.Text.Json.JsonSerializer.Serialize(new {cycle,regrows});
        var prepared=new PreparedTransaction(transactionId,"fingerprint",0,"candidate")
        {
            Events=new[]{new GeneticEventDraft("core.harvest",materialId,payload)}
        };
        return new(prepared,new GeneticInventoryPlan(transactionId,"adapter",0,
            Array.Empty<InventorySlotChange>()));
    }

    [Theory]
    [InlineData("valid",true)]
    [InlineData("quantity",false)]
    [InlineData("missing-entry",false)]
    [InlineData("duplicate",false)]
    [InlineData("foreign-player",false)]
    [InlineData("missing-source",false)]
    [InlineData("negative-cycle",false)]
    [InlineData("wrong-slot",false)]
    [InlineData("wrong-event",false)]
    public void SupplementHistoryRequiresExactBatchAndSourceEvidence(string scenario,bool accepted)
    {
        const string tx="host.harvest-supplement-transaction.test";
        const string adapter="stardew.inventory";
        var a=new InventoryAddress(adapter,"player:42","0");
        var b=new InventoryAddress(adapter,scenario=="foreign-player"?"player:43":"player:42","1");
        var materialA="host.harvest-supplement-material.a";
        var materialB=scenario=="duplicate"?materialA:"host.harvest-supplement-material.b";
        var plan=new GeneticInventoryPlan(tx,adapter,0,new[]{
            new InventorySlotChange(a,null,new GeneticInventorySlot(a,materialA,1)),
            new InventorySlotChange(b,null,new GeneticInventorySlot(b,materialB,2))
        });
        object Entry(InventoryAddress address,string material,int quantity,bool inherited)=>new
        {
            Address=address,MaterialId=material,Quantity=quantity,PhysicalFingerprint="fingerprint",
            SaveId="save",ParentId=scenario=="missing-source"?"":"parent",Cycle=scenario=="negative-cycle"?-1L:0L,
            SpeciesId=inherited?"parsnip":"cauliflower",QualifiedItemId=inherited?"(O)24":"(O)190",
            Inherited=inherited
        };
        var entries=new List<object>{Entry(a,materialA,1,true)};
        if(scenario!="missing-entry")
            entries.Add(Entry(scenario=="wrong-slot"?a:b,materialB,scenario=="quantity"?3:2,false));
        string payload=System.Text.Json.JsonSerializer.Serialize(new {Plan=plan,Entries=entries});
        var intent=new JointInventoryIntent(new PreparedTransaction(tx,"fingerprint",0,"candidate")
        {
            Events=new[]{new GeneticEventDraft(scenario=="wrong-event"?"core.harvest":
                "core.material.harvest.supplement.registered",tx,payload)}
        },plan);
        Assert.Equal(accepted,HostJointRecoveryJournal.IsHarvestSupplementInventoryOnly(intent));
        Assert.Equal(accepted,HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
    }

    [Theory]
    [InlineData("valid",true)]
    [InlineData("quantity",false)]
    [InlineData("missing-event",false)]
    [InlineData("duplicate-id",false)]
    [InlineData("wrong-plant-address",false)]
    [InlineData("unknown-kind",false)]
    [InlineData("missing-parent",false)]
    [InlineData("foreign-save",false)]
    public void UnifiedRegistrationRequiresOneExactProofPerExistingEntity(string scenario,bool accepted)
    {
        string tx=HostStableIdentity.Derive(new byte[32],"unified-binding-transaction","save","1");
        var a=new InventoryAddress("stardew.inventory","player:42","0");
        var b=HostPlantSlotAddress.Create("Farm",1,2);
        var d=new InventoryAddress("stardew.inventory","player:42","1");
        string item="host.founder-material.test";
        string plant=HostFounderCandidateSelection.DeriveAdoptedPlantIdentity(new byte[32],tx,b);
        string inherited=scenario=="duplicate-id"?item:"host.harvest-supplement-material.test";
        var plan=new GeneticInventoryPlan(tx,a.AdapterId,0,new[]{
            new InventorySlotChange(a,null,new GeneticInventorySlot(a,item,2)),
            new InventorySlotChange(b,null,new GeneticInventorySlot(b,plant,1)),
            new InventorySlotChange(d,null,new GeneticInventorySlot(d,inherited,1))
        });
        GeneticEventDraft Event(string id,InventoryAddress address,int quantity,string kind,bool parent,string save="save")=>
            new(parent?"core.material.harvest.supplement.registered":"core.material.founder.registered",id,
                System.Text.Json.JsonSerializer.Serialize(new
                {
                    UnifiedBinding=true,SaveId=save,BindingKind=kind,SpeciesId="crop",Address=address,
                    Quantity=quantity,PhysicalFingerprint="fingerprint",QualifiedItemId=kind=="plant"?"472":"(O)24",
                    Inherited=parent,ParentId=parent?(scenario=="missing-parent"?null:"parent"):null,
                    Cycle=parent?(long?)0:null
                }));
        var events=new List<GeneticEventDraft>{
            Event(item,a,scenario=="quantity"?3:2,"item",false),
            Event(plant,scenario=="wrong-plant-address"?a:b,1,scenario=="unknown-kind"?"unknown":"plant",false)
        };
        if(scenario!="missing-event")events.Add(Event(inherited,d,1,"item",true,scenario=="foreign-save"?"other":"save"));
        var intent=new JointInventoryIntent(new PreparedTransaction(tx,"fingerprint",0,"candidate"){Events=events},plan);
        Assert.Equal(accepted,HostJointRecoveryJournal.IsUnifiedBindingInventoryOnly(intent));
        Assert.Equal(accepted,HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
    }

    [Theory]
    [InlineData("food",1,true)]
    [InlineData("gift",1,true)]
    [InlineData("quest",1,true)]
    [InlineData("sale",10,true)]
    [InlineData("food",2,false)]
    [InlineData("quest",2,false)]
    [InlineData("transfer",1,false)]
    public void PlayerConsumptionHistoryRequiresExactQuantityAndExplicitReason(string reason,int quantity,bool accepted)
    {
        var a=new InventoryAddress("stardew.inventory","player:42","0");
        var before=new GeneticInventorySnapshot(a.AdapterId,0,new[]{new GeneticInventorySlot(a,"old",10)});
        int planned=reason=="sale"?10:1;
        var plan=BatchInventoryPlan.Consume("tx",before,a,planned)!;
        var payload=System.Text.Json.JsonSerializer.Serialize(new {plan,quantity,reason});
        var intent=new JointInventoryIntent(new PreparedTransaction("tx","fingerprint",0,"candidate"){
            Events=new[]{new GeneticEventDraft("core.batch.consume","old",payload)}},plan);
        Assert.Equal(accepted,HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
        var source=plan.Changes[0].Before!;
        var ground=HostGroundSlotAddress.Create("Farm",source.MaterialId);
        var foreign=new GeneticInventoryPlan("tx",a.AdapterId,0,new[]{
            new InventorySlotChange(ground,source with {Address=ground},null)});
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(intent with {Inventory=foreign}));
    }

    [Fact]
    public void ProcessingConsumptionIsCanonicalBatchHistoryOnlyForExactQuantity()
    {
        var address=new InventoryAddress("stardew.inventory","player:42","0");
        var before=new GeneticInventorySnapshot(address.AdapterId,0,
            new[]{new GeneticInventorySlot(address,"old",5)});
        var plan=BatchInventoryPlan.Consume("tx",before,address,1)!;
        var payload=System.Text.Json.JsonSerializer.Serialize(new {plan,quantity=1,reason="processing"});
        var intent=new JointInventoryIntent(new PreparedTransaction("tx","fingerprint",0,"candidate"){
            Events=new[]{new GeneticEventDraft("core.batch.consume","old",payload)}},plan);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(new JointInventoryIntent(
            new PreparedTransaction("tx","fingerprint",0,"candidate"){
                Events=new[]{new GeneticEventDraft("core.batch.consume","old",
                    System.Text.Json.JsonSerializer.Serialize(new {plan,quantity=2,reason="processing"}))}},
            plan)));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(new JointInventoryIntent(
            new PreparedTransaction("tx","fingerprint",0,"candidate"){
                Events=new[]{new GeneticEventDraft("core.batch.consume","old",
                    System.Text.Json.JsonSerializer.Serialize(new {plan,quantity=1,reason="processing"},
                        new System.Text.Json.JsonSerializerOptions()))}},
            plan with {Changes=new[]{new InventorySlotChange(
                HostInventoryAddressEvidence.MachineSlot("Farm",1,2),
                new GeneticInventorySlot(HostInventoryAddressEvidence.MachineSlot("Farm",1,2),"old",1),null)}})));
    }

    [Fact]
    public void ClonalProductionHistoryRequiresCanonicalMachineOutputAndPayload()
    {
        var source=new InventoryAddress("stardew.inventory","player:42","0");
        var output=HostInventoryAddressEvidence.MachineSlot("Farm",2,3);
        var baseline=new GeneticInventorySnapshot(source.AdapterId,0,
            new[]{new GeneticInventorySlot(source,"parent",5)});
        var plan=new GeneticInventoryPlan("tx",source.AdapterId,0,new[]{
            new InventorySlotChange(source,baseline.Slots[0],
                baseline.Slots[0] with {Quantity=4}),
            new InventorySlotChange(output,null,new GeneticInventorySlot(output,"clone",3))
                {OutputQuality=0}
        });
        string Payload(GeneticInventoryPlan recorded,int consumed,int produced,int quality)=>
            System.Text.Json.JsonSerializer.Serialize(new {
                rulesRevision="rules",plan=recorded,adapterId="stardew",
                inputObjectId="(O)400",inputRole=MaterialRoles.Harvest,
                outputObjectId="(O)472",outputRole=MaterialRoles.Seed,
                ruleId="pack.clone",time=new GeneticTime("game",1),consumedQuantity=consumed,
                outputQuantity=produced,quality});
        JointInventoryIntent Intent(GeneticInventoryPlan actual,GeneticInventoryPlan recorded,
            string subject,int consumed,int produced,int quality)=>
            new(new PreparedTransaction("tx","fingerprint",0,"candidate"){
                Events=new[]{new GeneticEventDraft("core.propagation.clonal",subject,
                    Payload(recorded,consumed,produced,quality))}},actual);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(
            Intent(plan,plan,"clone",1,3,0)));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(
            Intent(plan,plan,"clone",2,3,0)));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(
            Intent(plan,plan,"other",1,3,0)));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(
            Intent(plan,plan,"clone",1,3,1)));
        var nonCanonical=new InventoryAddress("stardew.inventory","mystery","0");
        var badPlan=plan with {Changes=new[]{
            plan.Changes[0],
            new InventorySlotChange(nonCanonical,null,new GeneticInventorySlot(nonCanonical,"clone",3))}};
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(
            Intent(badPlan,badPlan,"clone",1,3,0)));
    }

    [Theory]
    [InlineData("shipping","shipping",5,true)]
    [InlineData("shipping","mini",5,true)]
    [InlineData("shipping","shipping",1,false)]
    [InlineData("shipping","chest",5,false)]
    [InlineData("shipping","shop-today",5,false)]
    [InlineData("buyback-expired","shop-buyback",5,true)]
    [InlineData("buyback-expired","shop-buyback",1,false)]
    [InlineData("buyback-expired","shop-tomorrow",5,false)]
    [InlineData("sale","shop-today",5,false)]
    public void SettlementHistoryRequiresExplicitTerminalQuantityAndAuthorizedContainer(
        string reason,string kind,int quantity,bool accepted)
    {
        var address=kind switch
        {
            "mini"=>HostInventoryAddressEvidence.ChestSlot("Farm",3,4,0,true),
            "chest"=>HostInventoryAddressEvidence.ChestSlot("Farm",3,4,0),
            _=>HostInventoryAddressEvidence.StockSlot(kind,kind=="shipping"?"42":
                kind=="shop-buyback"?"0123456789abcdef0123456789abcdef":"Shop",0)
        };
        var before=new GeneticInventorySnapshot(address.AdapterId,0,new[]{new GeneticInventorySlot(address,"old",5)});
        var plan=BatchInventoryPlan.Consume("tx",before,address,quantity)!;
        var payload=System.Text.Json.JsonSerializer.Serialize(new {plan,quantity,reason});
        var intent=new JointInventoryIntent(new PreparedTransaction("tx","fingerprint",0,"candidate"){
            Events=new[]{new GeneticEventDraft("core.batch.consume","old",payload)}},plan);
        Assert.Equal(accepted,HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
    }

    [Theory]
    [InlineData("chest",true)]
    [InlineData("mini",true)]
    [InlineData("shop-tomorrow",true)]
    [InlineData("shop-buyback",true)]
    [InlineData("shipping",true)]
    [InlineData("other-player",false)]
    [InlineData("unknown",false)]
    public void CrossContainerSplitRequiresCanonicalDestination(string kind,bool accepted)
    {
        var a=new InventoryAddress("stardew.inventory","player:42","0");
        var b=kind switch
        {
            "chest"=>HostInventoryAddressEvidence.ChestSlot("Farm",3,4,0),
            "mini"=>HostInventoryAddressEvidence.ChestSlot("Farm",3,4,0,true),
            "other-player"=>new InventoryAddress(a.AdapterId,"player:43","0"),
            "unknown"=>new InventoryAddress(a.AdapterId,"mystery","0"),
            _=>HostInventoryAddressEvidence.StockSlot(kind,kind=="shipping"?"42":
                kind=="shop-buyback"?"0123456789abcdef0123456789abcdef":"Shop",0)
        };
        var baseline=new GeneticInventorySnapshot(a.AdapterId,0,new[]{new GeneticInventorySlot(a,"old",10)});
        var plan=BatchInventoryPlan.Split("tx",baseline,a,b,"new",3)!;
        var intent=new JointInventoryIntent(new PreparedTransaction("tx","fingerprint",0,"candidate"){
            Events=new[]{new GeneticEventDraft("core.batch.split","new",System.Text.Json.JsonSerializer.Serialize(
                new {plan,splitQuantity=3,maximumStack=999}))}},plan);
        Assert.Equal(accepted,HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
    }

    [Fact]
    public void CrossContainerPartialMergeHistoryConservesExactTransferredQuantity()
    {
        var source=new InventoryAddress("stardew.inventory","player:42","0");
        var target=HostInventoryAddressEvidence.ChestSlot("Farm",2,3,0);
        var before=new GeneticInventorySnapshot(source.AdapterId,0,new[]{
            new GeneticInventorySlot(source,"a",10),new GeneticInventorySlot(target,"b",7)});
        var plan=BatchInventoryPlan.Merge("tx",before,source,target,"merged",999,3)!;
        JointInventoryIntent Intent(int quantity)=>new(new PreparedTransaction("tx","fingerprint",0,"candidate"){
            Events=new[]{new GeneticEventDraft("core.batch.merge","merged",System.Text.Json.JsonSerializer.Serialize(
                new {plan,splitQuantity=(int?)null,maximumStack=999,mergeQuantity=quantity}))}},plan);
        Assert.Equal(7,plan.Changes[0].After!.Quantity);
        Assert.Equal(10,plan.Changes[1].After!.Quantity);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(Intent(3)));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(Intent(4)));
    }

    [Fact]
    public void CommittedBatchAllowsNoCropProofOnlyForExactCanonicalPlan()
    {
        var a=new InventoryAddress("stardew.inventory","player:42","0");
        var b=new InventoryAddress("stardew.inventory","player:42","cursor");
        var baseline=new GeneticInventorySnapshot(a.AdapterId,0,new[]{new GeneticInventorySlot(a,"old",10)});
        var plan=BatchInventoryPlan.Split("tx",baseline,a,b,"new",3)!;
        JointInventoryIntent IntentFor(GeneticInventoryPlan actual,GeneticInventoryPlan recorded,string type)
            =>new(new PreparedTransaction("tx","fingerprint",0,"candidate"){
                Events=new[]{new GeneticEventDraft(type,"new",System.Text.Json.JsonSerializer.Serialize(
                    new {plan=recorded,splitQuantity=3,maximumStack=999}))}},actual);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(IntentFor(plan,plan,"core.batch.split")));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(IntentFor(plan,plan,"core.harvest")));
        var changed=new GeneticInventoryPlan("tx",a.AdapterId,0,new[]{
            plan.Changes[0],new InventorySlotChange(b,null,new(b,"new",4))});
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(IntentFor(changed,changed,"core.batch.split")));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(IntentFor(plan,changed,"core.batch.split")));
        var entry=new HostTransactionHistoryEvidence(0,"tx",0,InventoryApplyState.Applied,true,null,null,
            InventoryOnlyBatch:true);
        Assert.True(HostCropHistoryAnalyzer.IsCommittedBatch(entry));
        Assert.False(HostCropHistoryAnalyzer.IsCommittedBatch(entry with {CoreCompleted=false}));
        Assert.Empty(HostCropHistoryAnalyzer.CollectBoundaries(new[]{entry},_=>throw new InvalidOperationException(),true)!);
        Assert.Null(HostCropHistoryAnalyzer.CollectBoundaries(new[]{entry},_=>throw new InvalidOperationException(),false));
    }

    [Theory]
    [InlineData(false,false,false)]
    [InlineData(true,false,false)]
    [InlineData(false,true,false)]
    [InlineData(true,true,false)]
    [InlineData(false,false,true)]
    [InlineData(true,false,true)]
    [InlineData(false,true,true)]
    [InlineData(true,true,true)]
    public void BatchHistoryUsesSavedMaterialsRatherThanTransientCursorAddresses(bool savedPrefix,bool completedTail,bool inChest)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var initial=core.CreateSave("save");
        initial.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"original",10,
            new GeneticTime("game",1),"created");
        CoreSaveState? Restore(CoreSaveSnapshot value)
            =>core.TryRestoreSave("save",value,out var restored)?restored:null;
        var session=SaveBoundCheckpoint.Open(initial.Export(0),null,Restore);
        var prepare=new BatchJointPreparation(session.Store,Restore,core.Merge);
        var journal=Open();
        const string adapter="stardew.inventory",player="player:1";
        var source=new InventoryAddress(adapter,player,"0");
        var cursor=new InventoryAddress(adapter,player,"cursor");
        var moved=new InventoryAddress(adapter,player,"7");
        var another=inChest?HostInventoryAddressEvidence.ChestSlot("Farm",4,7,1):new InventoryAddress(adapter,player,"8");
        var baseline=new GeneticInventorySnapshot(adapter,0,new[]{new GeneticInventorySlot(source,"original",10)});
        string originalCheckpoint=session.Capture();
        var split=prepare.Prepare("split","rules",0,baseline,source,cursor,"child",
            new GeneticTime("game",2),3,999)!;
        Assert.NotNull(split);
        void Begin(JointInventoryIntent intent,GeneticInventorySnapshot before,bool completed)
        {
            var checkpoint=session.Capture();
            var physical=before;
            int writes=0;
            var inventory=new HostJointInventoryAdapter(before,intent.Inventory,checkpoint,journal,
                ()=>physical,plan=>
                {
                    writes++;
                    if(!completed)return PlayerSlotWriteStatus.RecoveryRequired;
                    if(!GeneticInventoryValidation.TryProject(physical,plan,out var projected)||projected==null)
                        return PlayerSlotWriteStatus.Rejected;
                    physical=projected;
                    return PlayerSlotWriteStatus.Applied;
                });
            var coordinator=new JointInventoryTransaction(session.Store,inventory,journal.ForNext(checkpoint),Restore);
            Assert.Equal(completed?JointCommitStatus.Committed:JointCommitStatus.RecoveryRequired,
                coordinator.Begin(intent.Core,intent.Inventory));
            Assert.Equal(1,writes);
            Assert.Equal(completed?InventoryApplyState.Applied:InventoryApplyState.Unknown,
                inventory.GetApplyState(intent.Core.Id));
            Assert.Equal(intent.Core.ExpectedRevision+(completed?1L:0L),session.Store.Read().Revision);
            Assert.Equal(10,physical.Slots.Sum(slot=>slot.Quantity));
            Assert.True(GeneticInventoryValidation.MatchesLifecycle(physical,Restore(session.Store.Read())!.Lifecycle));
            if(!completed)
            {
                Assert.False(inventory.TryApply(intent.Inventory));
                Assert.Equal(1,writes);
            }
        }
        Begin(split,baseline,true);
        string prefix=session.Capture();
        var mergeSource=inChest?another:moved;
        var movedSplit=new GeneticInventorySnapshot(adapter,1,new[]{
            new GeneticInventorySlot(mergeSource,"original",7),new GeneticInventorySlot(cursor,"child",3)});
        var merge=prepare.Prepare("merge","rules",1,movedSplit,mergeSource,cursor,"combined",
            new GeneticTime("game",3),null,999,mergeQuantity:2)!;
        Assert.NotNull(merge);
        Begin(merge,movedSplit,completedTail);
        var saved=savedPrefix?prefix:originalCheckpoint;
        var actual=new GeneticInventorySnapshot(adapter,0,savedPrefix?new[]{
            new GeneticInventorySlot(another,"original",7),new GeneticInventorySlot(moved,"child",3)}
            :new[]{new GeneticInventorySlot(another,"original",10)});
        bool Reconcile(GeneticInventorySnapshot view,bool markers=true,string container=player)
            =>journal.TryConfirmSavedBatchBoundary(core,()=>saved,()=>view,_=>true,container,
                ()=>markers,out _);
        string raw=File.ReadAllText(JournalPath);
        Assert.False(Reconcile(actual,markers:false));
        Assert.False(Reconcile(actual,container:"player:2"));
        Assert.False(Reconcile(actual with {Slots=Array.Empty<GeneticInventorySlot>()}));
        Assert.False(Reconcile(actual with {Slots=actual.Slots.Select(s=>s with {Quantity=s.Quantity+1}).ToArray()}));
        Assert.False(Reconcile(actual with {Slots=actual.Slots.Select(s=>s.MaterialId=="original"
            ?s with {Address=cursor}:s).ToArray()}));
        Assert.Equal(raw,File.ReadAllText(JournalPath));
        Assert.True(journal.TryConfirmSavedBatchBoundary(core,()=>saved,()=>actual,_=>true,player,
            ()=>true,out int retained));
        Assert.Equal(savedPrefix?1:0,retained);
        if(savedPrefix)
        {
            Assert.True(Open().TryConfirmJointCommit(core,saved,actual,_=>true,
                entries=>HostCropHistoryAnalyzer.CollectBoundaries(entries,_=>null,true),
                ()=>true,committedPlayerContainerId:player));
        }
        Assert.False(File.Exists(JournalPath));
    }

    [Theory]
    [InlineData(false,false)]
    [InlineData(true,false)]
    [InlineData(false,true)]
    [InlineData(true,true)]
    public void ShopResalePurchaseAndOvernightShippingShareTheSameCheckpointChain(bool savedSettlement,bool temporaryBuyback)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var initial=core.CreateSave("save");
        initial.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"original",10,
            new GeneticTime("game",1),"created");
        CoreSaveState? Restore(CoreSaveSnapshot value)
            =>core.TryRestoreSave("save",value,out var restored)?restored:null;
        var session=SaveBoundCheckpoint.Open(initial.Export(0),null,Restore);
        var prepare=new BatchJointPreparation(session.Store,Restore,core.Merge);
        var journal=Open();
        const string adapter="stardew.inventory",player="player:1";
        var backpack=new InventoryAddress(adapter,player,"0");
        var purchased=new InventoryAddress(adapter,player,"1");
        var tomorrow=temporaryBuyback
            ?HostInventoryAddressEvidence.StockSlot("shop-buyback","0123456789abcdef0123456789abcdef",0)
            :HostInventoryAddressEvidence.StockSlot("shop-tomorrow","Shop",0);
        var today=temporaryBuyback?tomorrow:HostInventoryAddressEvidence.StockSlot("shop-today","Shop",4);
        var shipping=temporaryBuyback?HostInventoryAddressEvidence.ChestSlot("Farm",2,3,0,true):
            HostInventoryAddressEvidence.StockSlot("shipping","1",0);
        GeneticInventorySnapshot View(long revision,params GeneticInventorySlot[] slots)=>new(adapter,revision,slots);
        var original=new GeneticInventorySlot(backpack,"original",10);
        var physical=View(0,original);
        void Move(InventoryAddress source,InventoryAddress target)
        {
            Assert.DoesNotContain(physical.Slots,slot=>slot.Address==target);
            var item=Assert.Single(physical.Slots.Where(slot=>slot.Address==source));
            physical=physical with {Slots=physical.Slots.Select(slot=>slot==item
                ?item with {Address=target}:slot).ToArray()};
            Assert.True(GeneticInventoryValidation.MatchesLifecycle(physical,Restore(session.Store.Read())!.Lifecycle));
        }
        void Commit(JointInventoryIntent intent)
        {
            Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
            var before=physical;
            Assert.True(GeneticInventoryValidation.TryProject(before,intent.Inventory,out var expected));
            var checkpoint=session.Capture();
            int writes=0;
            var inventory=new HostJointInventoryAdapter(before,intent.Inventory,checkpoint,journal,
                ()=>physical,plan=>
                {
                    writes++;
                    if(!GeneticInventoryValidation.TryProject(physical,plan,out var next)||next==null)
                        return PlayerSlotWriteStatus.Rejected;
                    physical=next;
                    return PlayerSlotWriteStatus.Applied;
                });
            var coordinator=new JointInventoryTransaction(session.Store,inventory,journal.ForNext(checkpoint),Restore);
            Assert.Equal(JointCommitStatus.Committed,coordinator.Begin(intent.Core,intent.Inventory));
            Assert.Equal(1,writes);
            Assert.Equal(InventoryApplyState.Applied,inventory.GetApplyState(intent.Core.Id));
            Assert.Equal(expected!.Revision,physical.Revision);
            Assert.True(expected.Slots.ToHashSet().SetEquals(physical.Slots));
            Assert.True(GeneticInventoryValidation.MatchesLifecycle(physical,Restore(session.Store.Read())!.Lifecycle));
            Assert.Equal(intent.Core.ExpectedRevision+1,session.Store.Read().Revision);
        }
        Commit(prepare.Prepare("sale","rules",0,physical,backpack,tomorrow,"sold",
            new GeneticTime("game",2),3,999)!);
        var retained=original with {Quantity=7};
        Assert.Equal(10,physical.Slots.Sum(slot=>slot.Quantity));
        // 白天转售队列进入次日商店：只改变地址，不改变 Core。
        if(!temporaryBuyback)Move(tomorrow,today);
        var stock=new GeneticInventorySlot(today,"sold",3);
        Commit(prepare.Prepare("purchase","rules",1,physical,
            today,purchased,"returned",new GeneticTime("game",3),1,999)!);
        var remaining=stock with {Quantity=2};
        var returned=new GeneticInventorySlot(purchased,"returned",1);
        Assert.Equal(10,physical.Slots.Sum(slot=>slot.Quantity));
        if(temporaryBuyback)
        {
            // 仅会话回购库存关闭时，剩余两件才明确终止，不能随存档保留。
            Commit(prepare.PrepareConsumption("expiry","rules",2,physical,today,2,
                "buyback-expired",new GeneticTime("game",4))!);
            Assert.Equal(8,physical.Slots.Sum(slot=>slot.Quantity));
            Assert.DoesNotContain(physical.Slots,slot=>slot.Address==today);
            Assert.Equal("core.consumed",Restore(session.Store.Read())!.Lifecycle.Find("sold")!.State);
        }
        long settlementRevision=session.Store.Read().Revision;
        var beforeSettlement=session.Capture();
        var savedView=physical;
        Move(purchased,shipping);
        Commit(prepare.PrepareConsumption("shipment","rules",settlementRevision,physical,
            shipping,1,"shipping",new GeneticTime("game",5))!);
        var settled=session.Capture();
        var finalView=physical;
        Assert.Equal(temporaryBuyback?7:9,finalView.Slots.Sum(slot=>slot.Quantity));
        Assert.True(finalView.Slots.ToHashSet().SetEquals(temporaryBuyback?new[]{retained}:new[]{retained,remaining}));
        Assert.Equal("core.consumed",Restore(session.Store.Read())!.Lifecycle.Find("returned")!.State);
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> entries)
            =>HostCropHistoryAnalyzer.CollectBoundaries(entries,_=>null,true);
        if(savedSettlement)
        {
            var unsettled=finalView with {Slots=finalView.Slots.Append(returned with {Address=shipping}).ToArray()};
            Assert.False(Open().TryConfirmJointCommit(core,settled,unsettled,_=>true,Crops,()=>true,
                committedPlayerContainerId:player));
            Assert.True(Open().TryConfirmJointCommit(core,settled,finalView,_=>true,Crops,()=>true,
                committedPlayerContainerId:player));
        }
        else
        {
            Assert.True(Open().TryConfirmSavedBatchBoundary(core,()=>beforeSettlement,()=>savedView,_=>true,
                player,()=>true,out int retainedCount));
            Assert.Equal(temporaryBuyback?3:2,retainedCount);
            Assert.True(Open().TryConfirmJointCommit(core,beforeSettlement,savedView,_=>true,Crops,()=>true,
                committedPlayerContainerId:player));
        }
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void PlantingEntityClassificationDoesNotConfuseUnboundOrForeignCropWithBefore()
    {
        var address=HostPlantSlotAddress.Create("Farm",4,7);
        var proof=new HostPlantingMutationEvidence("tx",address,"plant","24",1,null,-1,5);
        HostPlantingEntityState Inspect(bool crop,string? id,string? raw,int dirt=1,bool marker=false)
            =>HostPlantingEntityInspector.Classify(proof,address,dirt,null,-1,crop,id,raw,"expected",marker);
        Assert.Equal(HostPlantingEntityState.Before,Inspect(false,null,null));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(false,null,null,2));
        Assert.Equal(HostPlantingEntityState.UnboundCandidate,Inspect(true,"24",null));
        Assert.Equal(HostPlantingEntityState.BoundCandidate,Inspect(true,"24","expected"));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(true,"25","expected"));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(true,"24","foreign"));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(true,"24","expected",marker:true));
    }

    [Fact]
    public void CropHistoryPreservesRepeatedEmptyBoundariesAndRejectsConflictingAdjacentEvidence()
    {
        var empty=new[]{new HostCropHistoryObservation(0,true,false),
            new HostCropHistoryObservation(2,false,true),new HostCropHistoryObservation(4,true,false)};
        Assert.Equal(new[]{0,3,4},HostCropHistoryAnalyzer.MatchingBoundaries(empty,5)!.ToArray());
        var planted=new[]{new HostCropHistoryObservation(0,false,true),
            new HostCropHistoryObservation(2,true,false),new HostCropHistoryObservation(4,false,false)};
        Assert.Equal(new[]{1,2},HostCropHistoryAnalyzer.MatchingBoundaries(planted,5)!.ToArray());
        Assert.Empty(HostCropHistoryAnalyzer.MatchingBoundaries(new[]{
            new HostCropHistoryObservation(0,false,true),new HostCropHistoryObservation(1,false,false)},2)!);
        Assert.Null(HostCropHistoryAnalyzer.MatchingBoundaries(new[]{empty[0],empty[0]},5));
        Assert.Null(HostCropHistoryAnalyzer.MatchingBoundaries(empty,4));
    }

    [Fact]
    public void HarvestHistoryDistinguishesBeforeAfterRemovalAndAmbiguity()
    {
        var before=HarvestCropMutationMarkerCodec.Capture(false,0,4,
            new[]{new KeyValuePair<string,string>("binding","plant")});
        var marker=new HarvestCropMutationMarker(1,"save","tx","plant",1,before,true,3,4,"prepared");
        var after=before with {FullyGrown=true,DayOfCurrentPhase=3};
        Assert.Equal(HostHarvestEntityState.Before,HostHarvestEntityInspector.Classify(marker,true,true,before));
        Assert.Equal(HostHarvestEntityState.RegrowthAfter,HostHarvestEntityInspector.Classify(marker,true,true,after));
        Assert.Equal(HostHarvestEntityState.RemovedCandidate,HostHarvestEntityInspector.Classify(marker,false,false,null));
        Assert.Equal(HostHarvestEntityState.Unknown,HostHarvestEntityInspector.Classify(marker,true,false,null));
        Assert.Equal(HostHarvestEntityState.Unknown,HostHarvestEntityInspector.Classify(marker,true,true,
            after with {ModData=Array.Empty<HarvestCropModDataEntry>()}));
        Assert.Equal(HostHarvestEntityState.Ambiguous,HostHarvestEntityInspector.Classify(
            marker with {TargetFullyGrown=false,TargetDayOfCurrentPhase=0},true,true,before));
    }

    [Fact]
    public void PlantingAfterSnapshotRequiresAllRecordedLocalFields()
    {
        var address=HostPlantSlotAddress.Create("Farm",4,7);
        var snapshot=HarvestCropMutationMarkerCodec.Capture(false,0,0,
            new[]{new KeyValuePair<string,string>("StardewGenetics.Host/material","expected")});
        var proof=new HostPlantingMutationEvidence("tx",address,"plant","24",1,null,-1,5,
            new HostPlantingAfterState(2,"fertilizer",1,6,snapshot));
        HostPlantingEntityState Inspect(HarvestCropStateSnapshot? actual,int dirt=2,
            string fertilizer="fertilizer",int paddy=1)
            =>HostPlantingEntityInspector.Classify(proof,address,dirt,fertilizer,paddy,
                true,"24","expected","expected",false,actual);
        Assert.Equal(HostPlantingEntityState.AfterSnapshotMatches,Inspect(snapshot));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(null));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(snapshot,1));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(snapshot,fertilizer:"other"));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(snapshot,paddy:0));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(snapshot with {CurrentPhase=1}));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(snapshot with {DayOfCurrentPhase=1}));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(snapshot with {FullyGrown=true}));
        Assert.Equal(HostPlantingEntityState.Unknown,Inspect(snapshot with {
            ModData=Array.Empty<HarvestCropModDataEntry>()}));
    }

    [Fact]
    public void PlantingProofRequiresApplyingStateAndMatchingEventAndSurvivesReload()
    {
        var journal=Open();
        var crop=HostPlantSlotAddress.Create("Farm",4,7);
        var seed=new InventoryAddress(crop.AdapterId,"player:1","0");
        var prepared=new PreparedTransaction("tx","fingerprint",0,"candidate")
        {
            Events=new[]{new GeneticEventDraft("core.planting","plant",
                System.Text.Json.JsonSerializer.Serialize(new {plantObjectId="24"}))}
        };
        Assert.True(journal.TryBegin(new(prepared,new GeneticInventoryPlan("tx",crop.AdapterId,0,
            new[]{new InventorySlotChange(seed,new GeneticInventorySlot(seed,"plant",1),null),
                new InventorySlotChange(crop,null,new GeneticInventorySlot(crop,"plant",1))}))));
        var proof=new HostPlantingMutationEvidence("tx",crop,"plant","24",1,null,-1,5);
        Assert.False(journal.RecordPlantingMutationEvidence(proof));
        journal.MarkApplying("tx");
        Assert.False(journal.RecordPlantingMutationEvidence(proof with {PlantObjectId="25"}));
        Assert.False(journal.RecordPlantingMutationEvidence(proof with {PlantMaterialId="other"}));
        Assert.True(journal.RecordPlantingMutationEvidence(proof));
        Assert.False(journal.RecordPlantingMutationEvidence(proof));
        Assert.Equal(proof,Assert.Single(Open().ReadHistoryEvidence()).PlantingMutation);
        var invalid=new HostPlantingAfterState(1,null,-1,6,
            HarvestCropMutationMarkerCodec.Capture(false,0,0,Array.Empty<KeyValuePair<string,string>>()));
        Assert.False(journal.RecordPlantingAfterState("tx",invalid));
        var after=invalid with {Crop=HarvestCropMutationMarkerCodec.Capture(false,0,0,
            new[]{new KeyValuePair<string,string>("StardewGenetics.Host/material",
                MaterialBindingCodec.Encode(new(1,"save","plant")))})};
        Assert.False(journal.RecordPlantingAfterState("other",after));
        Assert.True(journal.RecordPlantingAfterState("tx",after));
        Assert.False(journal.RecordPlantingAfterState("tx",after));
        journal.MarkApplied("tx");
        journal.Complete("tx");
        var persisted=Assert.Single(Open().ReadHistoryEvidence()).PlantingMutation;
        Assert.NotNull(persisted?.After);
        Assert.Equal(after.Crop.ModData.ToArray(),persisted!.After!.Crop.ModData.ToArray());
        Assert.Equal(after.SeedsSown,persisted.After.SeedsSown);
    }

    private sealed class CountingSnapshotFileSystem : IHostRecoveryFileSystem
    {
        private readonly PhysicalHostRecoveryFileSystem inner=new();
        internal readonly List<(string Path,int Bytes)> Writes=new();
        internal readonly List<(long Prefix,int Bytes)> Appends=new();
        internal bool FailNextArchiveAppend;
        public bool Exists(string path)=>inner.Exists(path);
        public string ReadAllText(string path)=>inner.ReadAllText(path);
        public void WriteTemporaryAndFlush(string path,string contents)
        {
            Writes.Add((path,System.Text.Encoding.UTF8.GetByteCount(contents)));
            inner.WriteTemporaryAndFlush(path,contents);
        }
        public void ReplaceTemporary(string path)=>inner.ReplaceTemporary(path);
        public void Delete(string path)=>inner.Delete(path);
        public IReadOnlyList<string> EnumerateSnapshotFiles(string path)=>inner.EnumerateSnapshotFiles(path);
        public byte[] ReadHistoryPrefix(string path,long length)=>inner.ReadHistoryPrefix(path,length);
        public void AppendHistoryAndFlush(string path,long prefixLength,byte[] suffix)
        {
            Appends.Add((prefixLength,suffix.Length));
            if(FailNextArchiveAppend)
            {
                FailNextArchiveAppend=false;
                inner.AppendHistoryAndFlush(path,prefixLength,suffix[..Math.Max(1,suffix.Length/2)]);
                throw new IOException("Injected interrupted archive append.");
            }
            inner.AppendHistoryAndFlush(path,prefixLength,suffix);
        }
    }

    [Fact]
    public void ArchivedHistoryAppendsOncePerIntentAndSurvivesInterruptedAppendAndRollback()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot value)
            =>core.TryRestoreSave("save",value,out var restored)?restored:null;
        var initialState=core.CreateSave("save").Export(0);
        var session=SaveBoundCheckpoint.Open(initialState,null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var files=new CountingSnapshotFileSystem();
        var journal=new HostJointRecoveryJournal(JournalPath,"save",files);
        var address=new InventoryAddress("adapter","bag","0");
        string archivePath=JournalPath+".history";
        var checkpoints=new List<string>{session.Capture()};
        string saved=checkpoints[0];
        JointInventoryIntent Prepare(string id,int revision)
        {
            Assert.Equal(TransactionStatus.Prepared,tx.Prepare(id,id,revision,_=>true,out var prepared).Status);
            var before=new GeneticInventorySlot(address,"material",50-revision);
            return new(prepared!,new GeneticInventoryPlan(id,"adapter",revision,
                new[]{new InventorySlotChange(address,before,before with {Quantity=before.Quantity-1})}));
        }
        void Commit(JointInventoryIntent intent)
        {
            var scope=journal.ForNext(saved);
            Assert.True(scope.TryBegin(intent));
            journal.MarkApplying(intent.Core.Id);
            journal.MarkApplied(intent.Core.Id);
            Assert.Equal(TransactionStatus.Committed,tx.Commit(intent.Core).Status);
            scope.Complete(intent.Core.Id);
            saved=session.Capture();
        }
        long CursorBytes()=>System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(JournalPath))!
            ["ArchivedHistory"]!["Bytes"]!.GetValue<long>();
        int CursorCount()=>System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(JournalPath))!
            ["ArchivedHistory"]!["Count"]!.GetValue<int>();

        for(int i=0;i<9;i++)
        {
            Commit(Prepare("tx"+i,i));
            checkpoints.Add(saved);
        }
        Assert.Single(files.Appends); // 第九笔只把前八笔归档一次，状态更新不追加。
        Assert.Equal(8,CursorCount());
        Assert.Null(System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(JournalPath))!["History"]);
        long prefix=CursorBytes();
        Assert.Equal(prefix,new FileInfo(archivePath).Length);
        string manifest=File.ReadAllText(JournalPath);
        var archived=File.ReadAllBytes(archivePath);
        Assert.True(manifest.Length<archived.Length);
        Assert.Equal(9,Open().IntentCount);
        Assert.True(Open().TryReadHistoricalCoreBoundary(checkpoints[0],6,out var historical));
        Assert.Equal(6,historical!.Revision);

        // 相同磁盘前缀复用只读历史对象，不将可变的反序列化列表交给确认回调。
        IReadOnlyList<InventorySlotChange> ReadFirstChanges(HostJointRecoveryJournal owner)
        {
            IReadOnlyList<InventorySlotChange>? result=null;
            Assert.True(owner.TryConfirmJournal(saved,intents=>
            {
                result=intents[0].Inventory.Changes;
                var list=Assert.IsAssignableFrom<IList<InventorySlotChange>>(result);
                Assert.Throws<NotSupportedException>(()=>{list[0]=list[0] with {After=null};});
                return true;
            },clearJournal:false));
            return result!;
        }
        var firstChanges=ReadFirstChanges(journal);
        Assert.Same(firstChanges,ReadFirstChanges(journal));
        var independentReader=Open();
        var independentChanges=ReadFirstChanges(independentReader);
        Assert.NotSame(firstChanges,independentChanges);

        // 只要主日志还未引用新尾部，部分追加失败不得破坏已提交历史。
        var next=Prepare("tx9",9);
        files.FailNextArchiveAppend=true;
        Assert.Throws<IOException>(()=>journal.ForNext(saved).TryBegin(next));
        Assert.Equal(manifest,File.ReadAllText(JournalPath));
        Assert.True(new FileInfo(archivePath).Length>prefix);
        Assert.Equal(9,Open().IntentCount);
        Assert.True(Open().MatchesCheckpoint(saved));
        Assert.Same(independentChanges,ReadFirstChanges(independentReader)); // 孤立尾部不使已授权前缀失效。
        journal=new HostJointRecoveryJournal(JournalPath,"save",files);
        var retainedChanges=ReadFirstChanges(journal);
        Commit(next);
        checkpoints.Add(saved);
        Assert.Same(retainedChanges,ReadFirstChanges(journal)); // 只解析新增的已授权历史帧。
        Assert.Equal(3,files.Appends.Count); // 初次归档、失败追加、成功重试。
        Assert.Equal(prefix,files.Appends[^1].Prefix);
        Assert.Equal(9,CursorCount());
        Assert.Equal(CursorBytes(),new FileInfo(archivePath).Length);

        // 已引用前缀被篡改必须拒绝，而不是将损坏当未引用尾部忽略。
        archived=File.ReadAllBytes(archivePath);
        var changed=archived.ToArray();
        changed[5]^=1;
        Assert.Throws<InvalidDataException>(()=>journal.TryConfirmJournal(saved,_=>
        {
            File.WriteAllBytes(archivePath,changed);
            return true; // 即使回调确认，授权前缀变化也不允许删除证据。
        }));
        Assert.Equal(HostRecoveryStatus.InvalidEvidence,journal.Inspect(saved));
        Assert.Equal(HostRecoveryStatus.InvalidEvidence,Open().Inspect(saved));
        Assert.True(File.Exists(JournalPath));
        File.WriteAllBytes(archivePath,archived);
        var truncatedReader=Open();
        Assert.Equal(10,truncatedReader.IntentCount);
        File.WriteAllBytes(archivePath,archived[..^1]);
        Assert.Equal(HostRecoveryStatus.InvalidEvidence,truncatedReader.Inspect(saved));
        File.WriteAllBytes(archivePath,archived);

        // 仅先原子切换主日志游标；下一笔新事务追加时才丢弃旧尾部。
        var middle=new GeneticInventorySnapshot("adapter",0,new[]{new GeneticInventorySlot(address,"material",45)});
        long previousLength=new FileInfo(archivePath).Length;
        journal=new HostJointRecoveryJournal(JournalPath,"save",files);
        Assert.Equal(10,journal.IntentCount); // 缓存较长历史后，在同一读取器回滚。
        Assert.True(journal.TryConfirmRollbackToBoundary(checkpoints[5],middle,_=>true,out int retained));
        Assert.Equal(5,retained);
        Assert.Equal(4,CursorCount());
        long retainedPrefix=CursorBytes();
        Assert.Equal(previousLength,new FileInfo(archivePath).Length);
        Assert.Equal(5,journal.IntentCount);
        saved=checkpoints[5];
        session=SaveBoundCheckpoint.Open(initialState,saved,Restore);
        tx=new CoreTransactions(session.Store,Restore);
        var shortenedChanges=ReadFirstChanges(journal);
        Commit(Prepare("replacement",5));
        Assert.Same(shortenedChanges,ReadFirstChanges(journal));
        Assert.Equal(retainedPrefix,files.Appends[^1].Prefix);
        Assert.Equal(5,CursorCount());
        Assert.Equal(CursorBytes(),new FileInfo(archivePath).Length);
        Assert.Equal(new[]{"tx0","tx1","tx2","tx3","tx4","replacement"},
            Open().ReadHistoryEvidence().Select(item=>item.TransactionId).ToArray());
        Assert.True(Open().TryConfirmCommit(saved,
            new GeneticInventorySnapshot("adapter",0,new[]{new GeneticInventorySlot(address,"material",44)}),
            _=>true));
        Assert.False(File.Exists(JournalPath));
        Assert.False(File.Exists(archivePath));
    }

    [Fact]
    public void LargeSnapshotIsWrittenOnceAndStateUpdatesOnlyReplaceLightweightManifest()
    {
        var files=new CountingSnapshotFileSystem();
        string payload=new string('x',24000);
        var original=Intent() with {Core=Intent().Core with {CandidateJson=payload}};
        var journal=new HostJointRecoveryJournal(JournalPath,"save",files);
        Assert.True(journal.TryBegin(original));
        string snapshot=Assert.Single(files.EnumerateSnapshotFiles(JournalPath));
        string compressed=File.ReadAllText(snapshot);
        Assert.Contains("sg.snapshot.v1:",File.ReadAllText(JournalPath));
        Assert.DoesNotContain(payload,File.ReadAllText(JournalPath));
        journal.MarkApplying("tx");journal.MarkApplied("tx");journal.Complete("tx");
        Assert.Single(files.Writes.Where(x=>x.Path==snapshot));
        Assert.Equal(4,files.Writes.Count(x=>x.Path==JournalPath));
        Assert.True(files.Writes.Where(x=>x.Path==JournalPath).Sum(x=>x.Bytes)<payload.Length);
        Assert.True(new FileInfo(snapshot).Length<payload.Length);
        Assert.Equal(payload,Open().Read()!.Core.CandidateJson);

        // 损坏的不可变载荷、回调期间替换载荷均不允许删除恢复证据。
        File.WriteAllText(snapshot,"invalid");
        Assert.False(Open().TryConfirmCheckpoint("tx",_=>true));
        Assert.True(File.Exists(JournalPath));
        File.WriteAllText(snapshot,compressed);
        Assert.False(Open().TryConfirmCheckpoint("tx",intent=>{
            Assert.Equal(payload,intent.Core.CandidateJson);
            File.WriteAllText(snapshot,"invalid");
            return true;
        }));
        Assert.True(File.Exists(JournalPath));
        File.WriteAllText(snapshot,compressed);
        Assert.True(Open().TryConfirmCheckpoint("tx",intent=>intent.Core.CandidateJson==payload));
        Assert.False(File.Exists(JournalPath));
        Assert.Empty(files.EnumerateSnapshotFiles(JournalPath));
    }

    [Fact]
    public void SnapshotDeltaPreservesExactBytesBoundsDependenciesAndFallsBackToFull()
    {
        var files=new CountingSnapshotFileSystem();
        var store=new HostRecoverySnapshotStore(JournalPath,files);
        string RandomPayload(int seed)
        {
            var bytes=new byte[16000];
            new Random(seed).NextBytes(bytes);
            return Convert.ToBase64String(bytes);
        }
        string basis=RandomPayload(17);
        string first="新增🌱"+basis[..6200]+"changed"+basis[6250..];
        string second=basis[..4000]+"another"+basis[4010..18000]+"结束";
        string fullRef=store.Pack(basis);
        string firstRef=store.Pack(first,fullRef);
        string secondRef=store.Pack(second,firstRef);
        string PathFor(string reference)=>JournalPath+".snapshot-"+reference.Split(':')[1];
        Assert.StartsWith("sg.snapshot.v1:",fullRef);
        Assert.StartsWith("sg.snapshot.delta.v1:",firstRef);
        Assert.StartsWith("sg.snapshot.delta.v1:",secondRef);
        Assert.Equal(fullRef.Split(':')[1],firstRef.Split(':')[3]);
        Assert.Equal(fullRef.Split(':')[1],secondRef.Split(':')[3]); // 始终只依赖同一完整基准。
        Assert.True(new FileInfo(PathFor(firstRef)).Length<new FileInfo(PathFor(fullRef)).Length/4);
        var reopened=new HostRecoverySnapshotStore(JournalPath,files);
        Assert.True(reopened.TryRead(firstRef,out var raw));
        Assert.Equal(first,raw);
        Assert.True(reopened.TryRead(secondRef,out raw));
        Assert.Equal(second,raw);
        Assert.Equal(firstRef,reopened.Pack(first)); // 内容寻址复用已有差分，即使调用者没有提供基准。
        Assert.Equal(3,files.Writes.Count);

        string unrelated=RandomPayload(19);
        string fallback=reopened.Pack(unrelated,secondRef);
        Assert.StartsWith("sg.snapshot.v1:",fallback);
        string newAnchorDelta=reopened.Pack(unrelated+"尾部",fallback);
        Assert.StartsWith("sg.snapshot.delta.v1:",newAnchorDelta);
        Assert.Equal(fallback.Split(':')[1],newAnchorDelta.Split(':')[3]);
        Assert.True(reopened.TryRead(newAnchorDelta,out raw));
        Assert.Equal(unrelated+"尾部",raw);

        // 文件头与差分指令均不可信；不允许越界复制、错误原文或缺失基准。
        string deltaPath=PathFor(firstRef);
        string original=File.ReadAllText(deltaPath);
        using(var compressed=new MemoryStream())
        {
            using(var gzip=new System.IO.Compression.GZipStream(compressed,
                System.IO.Compression.CompressionLevel.Fastest,leaveOpen:true))
            using(var writer=new BinaryWriter(gzip))
            {
                writer.Write(256);
                writer.Write(int.MaxValue);
            }
            File.WriteAllText(deltaPath,firstRef+"\n"+Convert.ToBase64String(compressed.ToArray()));
        }
        Assert.False(reopened.TryRead(firstRef,out _));
        File.WriteAllText(deltaPath,original);
        string fullPath=PathFor(fullRef),fullContents=File.ReadAllText(fullPath);
        File.Delete(fullPath);
        Assert.False(reopened.ReferenceExists(firstRef));
        Assert.False(reopened.TryRead(firstRef,out _));
        File.WriteAllText(fullPath,"bad payload");
        Assert.False(reopened.TryRead(secondRef,out _));
        File.WriteAllText(fullPath,fullContents);
        Assert.True(reopened.TryRead(secondRef,out raw));
        Assert.Equal(second,raw);
        reopened.Cleanup(new[]{firstRef,secondRef,newAnchorDelta});
        Assert.Empty(files.EnumerateSnapshotFiles(JournalPath));
    }

    [Fact]
    public void LargeHistoricalCandidatesRemainExactAcrossAppendReloadAndLegacyInlineRead()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var state=core.CreateSave("save");
        for(int i=0;i<30;i++)
        {
            string id=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes("material-"+i)));
            state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),id,1,
                new GeneticTime("game",1),"created-"+i);
        }
        CoreSaveState? Restore(CoreSaveSnapshot value)
            =>core.TryRestoreSave("save",value,out var restored)?restored:null;
        var session=SaveBoundCheckpoint.Open(state.Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var files=new CountingSnapshotFileSystem();
        var journal=new HostJointRecoveryJournal(JournalPath,"save",files);
        string initial=session.Capture(),saved=initial;
        var checkpoints=new List<string>{initial};
        var candidates=new List<string>();
        var address=new InventoryAddress("adapter","bag","0");
        for(int i=0;i<3;i++)
        {
            string id="tx"+i;
            Assert.Equal(TransactionStatus.Prepared,tx.Prepare(id,id,i,_=>true,out var prepared).Status);
            Assert.True(System.Text.Encoding.UTF8.GetByteCount(prepared!.CandidateJson)>4096);
            candidates.Add(prepared.CandidateJson);
            var before=new GeneticInventorySlot(address,"material",5-i);
            var after=before with {Quantity=before.Quantity-1};
            var scope=journal.ForNext(saved);
            Assert.True(scope.TryBegin(new(prepared,new GeneticInventoryPlan(id,"adapter",i,
                new[]{new InventorySlotChange(address,before,after)}))));
            journal.MarkApplying(id);journal.MarkApplied(id);
            Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared).Status);
            scope.Complete(id);
            saved=session.Capture();
            checkpoints.Add(saved);
        }
        Assert.Equal(3,files.Writes.Count(x=>x.Path!=JournalPath));
        Assert.Equal(3,files.EnumerateSnapshotFiles(JournalPath).Count);
        Assert.True(Open().TryReadHistoricalCoreBoundary(initial,2,out var restoredCandidate));
        Assert.Equal(candidates[1],CoreSaveCodec.Encode(restoredCandidate!));
        Assert.Equal(candidates[2],Open().Read()!.Core.CandidateJson);
        var packed=File.ReadAllText(JournalPath);
        Assert.True(packed.Length<candidates.Sum(x=>x.Length));
        var manifest=System.Text.Json.Nodes.JsonNode.Parse(packed)!;
        string baseRef=manifest["History"]![0]!["Intent"]!["Core"]!["CandidateJson"]!.GetValue<string>();
        string secondRef=manifest["History"]![1]!["Intent"]!["Core"]!["CandidateJson"]!.GetValue<string>();
        string thirdRef=manifest["Intent"]!["Core"]!["CandidateJson"]!.GetValue<string>();
        Assert.StartsWith("sg.snapshot.v1:",baseRef);
        Assert.StartsWith("sg.snapshot.delta.v1:",secondRef);
        Assert.StartsWith("sg.snapshot.delta.v1:",thirdRef);
        Assert.Equal(baseRef.Split(':')[1],secondRef.Split(':')[3]);
        Assert.Equal(baseRef.Split(':')[1],thirdRef.Split(':')[3]);

        // 基准仍是全部候选的必要磁盘证据；缺失或损坏均不得清理主日志。
        string basePath=JournalPath+".snapshot-"+baseRef.Split(':')[1];
        string originalBase=File.ReadAllText(basePath);
        File.Delete(basePath);
        Assert.Equal(HostRecoveryStatus.InvalidEvidence,Open().Inspect(saved));
        File.WriteAllText(basePath,"wrong");
        Assert.False(Open().TryConfirmJournal(saved,_=>true));
        Assert.True(File.Exists(JournalPath));
        File.WriteAllText(basePath,originalBase);
        Assert.True(Open().TryConfirmJournal(saved,items=>
            items.Select(item=>item.Core.CandidateJson).SequenceEqual(candidates),clearJournal:false));

        // 综合分析从首个持久化边界开始只读取每个候选一次。
        var countingFiles=new ReadCountingFileSystem();
        var bulk=new HostJointRecoveryJournal(JournalPath,"save",countingFiles);
        var finalInventory=new GeneticInventorySnapshot("adapter",0,
            new[]{new GeneticInventorySlot(address,"material",2)});
        Assert.True(bulk.TryCollectJointHistory(core,initial,finalInventory,_=>true,
            out int persistedBoundary,out var boundaries,out var inventoryAnalysis));
        Assert.Equal(0,persistedBoundary);
        Assert.Equal(new[]{0,1,2,3},boundaries.ToArray());
        Assert.Equal(new[]{3},inventoryAnalysis!.CommonBoundaries.ToArray());
        Assert.Equal(2,countingFiles.ReadCount); // 回调前后各读一次主日志。
        Assert.Equal(5,countingFiles.SnapshotReadCount); // 完整候选一次，两个差分各读取自身及基准一次。

        // 不允许只验证末项，损坏中间候选时不能返回前缀或任何恢复授权。
        string middlePath=JournalPath+".snapshot-"+secondRef.Split(':')[1];
        string originalMiddle=File.ReadAllText(middlePath);
        File.WriteAllText(middlePath,"bad delta");
        Assert.False(Open().TryCollectJointHistory(core,initial,finalInventory,_=>true,
            out _,out boundaries,out inventoryAnalysis));
        Assert.Empty(boundaries);
        Assert.Null(inventoryAnalysis);
        File.WriteAllText(middlePath,originalMiddle);

        // 库存地址回调替换主日志后，禁止基于旧视图继续分析。
        bool changed=false;
        Assert.False(Open().TryCollectJointHistory(core,initial,finalInventory,_=>
        {
            if(!changed)
            {
                changed=true;
                var modified=System.Text.Json.Nodes.JsonNode.Parse(packed)!.AsObject();
                modified["CoreCompleted"]=false;
                File.WriteAllText(JournalPath,modified.ToJsonString());
            }
            return true;
        },out _,out boundaries,out inventoryAnalysis));
        Assert.True(changed);
        Assert.Empty(boundaries);
        Assert.Null(inventoryAnalysis);
        File.WriteAllText(JournalPath,packed);

        // 截断后仍保留基准，重试同一候选只复用已落盘的差分，不重新写入。
        Assert.True(journal.TryConfirmRollbackToBoundary(checkpoints[2],
            new GeneticInventorySnapshot("adapter",0,new[]{new GeneticInventorySlot(address,"material",3)}),
            _=>true,out int retained));
        Assert.Equal(2,retained);
        Assert.Equal(candidates[1],Open().Read()!.Core.CandidateJson);
        Assert.True(File.Exists(basePath));
        session=SaveBoundCheckpoint.Open(state.Export(0),checkpoints[2],Restore);
        tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx2","tx2",2,_=>true,out var retried).Status);
        Assert.Equal(candidates[2],retried!.CandidateJson);
        var retry=journal.ForNext(checkpoints[2]);
        var retryBefore=new GeneticInventorySlot(address,"material",3);
        Assert.True(retry.TryBegin(new(retried,new GeneticInventoryPlan("tx2","adapter",2,
            new[]{new InventorySlotChange(address,retryBefore,retryBefore with {Quantity=2})}))));
        journal.MarkApplying("tx2");journal.MarkApplied("tx2");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(retried).Status);
        retry.Complete("tx2");
        saved=session.Capture();
        Assert.Equal(3,files.Writes.Count(x=>x.Path!=JournalPath));
        packed=File.ReadAllText(JournalPath);

        // 既有内联格式保持可读，正常确认仍以原有准确候选及回执为依据。
        var legacy=System.Text.Json.Nodes.JsonNode.Parse(packed)!.AsObject();
        legacy["History"]![0]!["Intent"]!["Core"]!["CandidateJson"]=candidates[0];
        legacy["History"]![1]!["Intent"]!["Core"]!["CandidateJson"]=candidates[1];
        legacy["Intent"]!["Core"]!["CandidateJson"]=candidates[2];
        File.WriteAllText(JournalPath,legacy.ToJsonString());
        Assert.True(Open().TryReadHistoricalCoreBoundary(initial,2,out restoredCandidate));
        Assert.Equal(candidates[1],CoreSaveCodec.Encode(restoredCandidate!));
        // 只读预检不得改变旧日志或回收文件。
        Assert.True(Open().TryConfirmJournal(saved,items=>
            items.Select(item=>item.Core.CandidateJson).SequenceEqual(candidates),clearJournal:false));
        Assert.Equal(3,files.EnumerateSnapshotFiles(JournalPath).Count);
        Assert.True(Open().TryConfirmJournal(saved,items=>
            items.Select(item=>item.Core.CandidateJson).SequenceEqual(candidates)));
        Assert.False(File.Exists(JournalPath));
        Assert.Empty(files.EnumerateSnapshotFiles(JournalPath));
    }

    [Fact]
    public void CompletionSurvivesReloadUntilExplicitConfirmation()
    {
        var journal=Open();
        Assert.True(journal.TryBegin(Intent()));
        Assert.False(journal.TryBegin(Intent()));
        Assert.Equal(InventoryApplyState.NotApplied,Open().GetApplyState("tx"));
        journal.MarkApplying("tx");
        Assert.Equal(InventoryApplyState.Unknown,Open().GetApplyState("tx"));
        journal.MarkApplied("tx");
        journal.Complete("tx");
        journal=Open();
        Assert.NotNull(journal.Read());
        Assert.False(journal.TryConfirmCheckpoint("tx",_=>false));
        Assert.False(journal.TryConfirmCheckpoint("other",_=>true));
        Assert.True(journal.TryConfirmCheckpoint("tx",intent=>intent.Core.Fingerprint=="fingerprint"));
        Assert.Null(Open().Read());
        Assert.True(Open().TryBegin(Intent()));
    }

    [Fact]
    public void OrdinaryHarvestOutputEvidenceRequiresApplyingAndSurvivesReload()
    {
        var journal=Open();
        var intent=HarvestIntent("tx","plant",3,regrows:false);
        var genetic=new InventoryAddress("stardew.inventory","player:1","0");
        intent=intent with {Inventory=new GeneticInventoryPlan("tx","stardew.inventory",0,
            new[]{new InventorySlotChange(genetic,null,new GeneticInventorySlot(genetic,"fruit",1))})};
        var ordinary=new HostOrdinaryHarvestOutputEvidence(
            new InventoryAddress("stardew.inventory","player:1","1"),"(O)178",2,new string('A',64));
        var before=new HarvestCropStateSnapshot(1,false,0,0,Array.Empty<HarvestCropModDataEntry>());
        var marker=new HarvestCropMutationMarker(1,"save","tx","plant",3,before,false,0,0,"prepared");
        var cropEvidence=new HostHarvestMutationEvidence("tx",HarvestCropMutationMarkerCodec.Encode(marker),
            "Farm",4,7,false);
        Assert.True(journal.TryBegin(intent));
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary},cropEvidence));
        journal.MarkApplying("tx");
        Assert.False(journal.RecordOrdinaryHarvestOutputs("other",new[]{ordinary},cropEvidence));
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary,ordinary},cropEvidence));
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary with {Address=genetic}},cropEvidence));
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary with {Quantity=0}},cropEvidence));
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary with {Fingerprint="invalid"}},cropEvidence));
        Assert.True(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary},cropEvidence));
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary},cropEvidence));
        var loaded=Open();
        Assert.True(loaded.HasOrdinaryHarvestOutputs);
        Assert.False(loaded.TryGetCheckpointBoundary("not-a-checkpoint",out _,out var boundaryHasOrdinary));
        Assert.True(boundaryHasOrdinary);
        Assert.Equal(ordinary,Assert.Single(loaded.ReadOrdinaryHarvestOutputs("tx")));
        Assert.Equal(cropEvidence,loaded.GetHarvestMutationEvidence("tx"));
        Assert.Empty(loaded.ReadOrdinaryHarvestOutputs("other"));
        Assert.False(loaded.MatchesOrdinarySaveConfirmation("checkpoint",null));
        loaded.MarkApplied("tx");
        loaded.Complete("tx");
        Assert.Equal(ordinary,Assert.Single(Open().ReadOrdinaryHarvestOutputs("tx")));
    }

    [Fact]
    public void OrdinaryGroundEvidenceMatchesHarvestIdentityAndKeepsNoGeneticSlot()
    {
        var journal=Open();
        var intent=HarvestIntent("tx","plant",3,regrows:false);
        var genetic=HostGroundSlotAddress.Create("Farm","fruit");
        intent=intent with {Inventory=new GeneticInventoryPlan("tx","stardew.inventory",0,
            new[]{new InventorySlotChange(genetic,null,new GeneticInventorySlot(genetic,"fruit",1))})};
        var address=HostOrdinaryHarvestOutputEvidence.CreateGroundAddress("Farm","plant",3,"(O)178");
        var ordinary=new HostOrdinaryHarvestOutputEvidence(address,"(O)178",1,new string('A',64));
        var before=new HarvestCropStateSnapshot(1,false,0,0,Array.Empty<HarvestCropModDataEntry>());
        var marker=new HarvestCropMutationMarker(1,"save","tx","plant",3,before,false,0,0,"prepared");
        var cropEvidence=new HostHarvestMutationEvidence("tx",HarvestCropMutationMarkerCodec.Encode(marker),
            "Farm",4,7,false);
        Assert.True(HostOrdinaryHarvestOutputEvidence.IsGroundAddress(address));
        Assert.False(HostGroundSlotAddress.TryParse(address,out _,out _));
        Assert.True(journal.TryBegin(intent));
        journal.MarkApplying("tx");
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary with {Address=
            HostOrdinaryHarvestOutputEvidence.CreateGroundAddress("Farm","plant",4,"(O)178")}},cropEvidence));
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary with {Address=
            HostOrdinaryHarvestOutputEvidence.CreateGroundAddress("Other","plant",3,"(O)178")}},cropEvidence));
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary with {Quantity=2}},cropEvidence));
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary with {QualifiedItemId="(O)770"}},cropEvidence));
        Assert.True(journal.RecordOrdinaryHarvestOutputs("tx",new[]{ordinary},cropEvidence));
        Assert.Equal(ordinary,Assert.Single(Open().ReadOrdinaryHarvestOutputs("tx")));
        Assert.Equal(genetic,Assert.Single(Open().Read()!.Inventory.Changes).Address);
    }

    [Fact]
    public void OrdinaryHarvestEvidenceRejectsNonHarvestIntent()
    {
        var journal=Open();
        Assert.True(journal.TryBegin(Intent()));
        journal.MarkApplying("tx");
        Assert.False(journal.RecordOrdinaryHarvestOutputs("tx",new[]{
            new HostOrdinaryHarvestOutputEvidence(new("stardew.inventory","player:1","0"),
                "(O)178",1,new string('A',64))},null!));
        Assert.False(journal.HasOrdinaryHarvestOutputs);
    }

    [Fact]
    public void HarvestCropMutationEvidenceIsDurableBeforePhysicalMarkerCleanup()
    {
        var journal=Open();
        var intent=HarvestIntent("tx","plant",3,regrows:false);
        Assert.True(journal.TryBegin(intent));
        journal.MarkApplying("tx");

        var before=new HarvestCropStateSnapshot(1,false,0,0,
            Array.Empty<HarvestCropModDataEntry>());
        var marker=new HarvestCropMutationMarker(1,"save","tx","plant",3,
            before,false,0,0,"prepared");
        string raw=HarvestCropMutationMarkerCodec.Encode(marker);

        Assert.True(journal.RecordHarvestMutationEvidence("tx",raw,"Farm",4,7,
            regrows:false));
        var reloaded=Open();
        var evidence=reloaded.GetHarvestMutationEvidence("tx");
        Assert.NotNull(evidence);
        Assert.Equal("Farm",evidence!.LocationName);
        Assert.Equal(4,evidence.TileX);
        Assert.Equal(7,evidence.TileY);
        Assert.False(evidence.Regrows);
        Assert.True(HarvestCropMutationMarkerCodec.TryDecode(evidence.MarkerRaw,
            "save","tx","plant",3,out var decoded));
        Assert.NotNull(decoded);
        Assert.True(HarvestCropMutationMarkerCodec.MatchesBefore(marker,decoded!.Before));
        Assert.Equal(marker.TargetDayOfCurrentPhase,decoded.TargetDayOfCurrentPhase);

        reloaded.MarkApplied("tx");
        reloaded.Complete("tx");
        var completed=Open().GetHarvestMutationEvidence("tx");
        Assert.Equal(evidence,completed);
    }

    [Fact]
    public void HarvestCropMutationEvidenceRejectsWrongTransactionAndDuplicateProof()
    {
        var journal=Open();
        Assert.True(journal.TryBegin(HarvestIntent("tx","plant",3,regrows:false)));
        journal.MarkApplying("tx");
        var before=new HarvestCropStateSnapshot(1,false,0,0,
            Array.Empty<HarvestCropModDataEntry>());
        var marker=new HarvestCropMutationMarker(1,"save","tx","plant",3,
            before,false,0,0,"prepared");
        string raw=HarvestCropMutationMarkerCodec.Encode(marker);

        Assert.False(journal.RecordHarvestMutationEvidence("other",raw,"Farm",4,7,false));
        Assert.False(journal.RecordHarvestMutationEvidence("tx",raw,"Farm",4,7,true));
        Assert.True(journal.RecordHarvestMutationEvidence("tx",raw,"Farm",4,7,false));
        Assert.False(journal.RecordHarvestMutationEvidence("tx",raw,"Farm",4,7,false));
        Assert.NotNull(Open().GetHarvestMutationEvidence("tx"));
    }

    [Fact]
    public void UncompletedIntentCannotBeCleared()
    {
        var journal=Open();
        Assert.True(journal.TryBegin(Intent()));
        journal.MarkApplying("tx");
        journal.MarkApplied("tx");
        Assert.False(journal.TryConfirmCheckpoint("tx",_=>true));
        Assert.NotNull(Open().Read());
    }

    [Fact]
    public void WrongSaveAndInterruptedReplacementPreserveEvidence()
    {
        Assert.True(Open().TryBegin(Intent()));
        Assert.Throws<InvalidDataException>(()=>Open("other").Read());
        File.WriteAllText(JournalPath+".tmp","interrupted");
        var journal=Open();
        Assert.Throws<InvalidDataException>(()=>journal.Read());
        Assert.Throws<InvalidOperationException>(()=>journal.Read());
        Assert.Equal(HostRecoveryStatus.InvalidEvidence,Open().Inspect(null));
        Assert.True(File.Exists(JournalPath));
        Assert.True(File.Exists(JournalPath+".tmp"));
    }

    [Theory]
    [InlineData("different-receipt",true,true)]
    [InlineData("older-save",true,false)]
    [InlineData("different-receipt",false,false)]
    [InlineData("same-id-wrong-fingerprint",true,false)]
    [InlineData("incomplete",true,false)]
    public void DetachedCompletedHistoryRequiresIndependentSelectedSaveProof(
        string scenario,bool physicalProof,bool accepted)
    {
        var core=new GeneticsCore();
        var initial=core.CreateSave("save").Export(0);
        CoreSaveState? Restore(CoreSaveSnapshot state)=>core.TryRestoreSave("save",state,out var value)?value:null;
        var abandoned=SaveBoundCheckpoint.Open(initial,null,Restore);
        var selected=SaveBoundCheckpoint.Open(initial,null,Restore);
        var originalTx=new CoreTransactions(abandoned.Store,Restore);
        var selectedTx=new CoreTransactions(selected.Store,Restore);
        var journal=Open();
        Assert.Equal(TransactionStatus.Prepared,originalTx.Prepare("tx","original",0,_=>true,out var prepared).Status);
        // The previous history and the selected save have different receipts at the same revision.
        Assert.True(journal.TryBegin(new(prepared!,Intent().Inventory),abandoned.Capture()));
        journal.MarkApplying("tx");
        journal.MarkApplied("tx");
        Assert.Equal(TransactionStatus.Committed,originalTx.Commit(prepared!).Status);
        if(scenario!="incomplete")journal.Complete("tx");
        if(scenario!="older-save")
        {
            string id=scenario=="same-id-wrong-fingerprint"?"tx":"other";
            Assert.Equal(TransactionStatus.Prepared,selectedTx.Prepare(id,"different",0,_=>true,out var other).Status);
            Assert.Equal(TransactionStatus.Committed,selectedTx.Commit(other!).Status);
        }
        string checkpoint=selected.Capture();
        if(scenario=="older-save")
        {
            // A known exact pre-intent boundary remains on the existing rollback path.
            Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,journal.Inspect(checkpoint));
            Assert.False(journal.TryArchiveDetachedCheckpoint(checkpoint,()=>true));
            Assert.True(File.Exists(JournalPath));
            return;
        }
        Assert.Equal(HostRecoveryStatus.Uncertain,journal.Inspect(checkpoint));
        Assert.Equal(accepted,journal.TryArchiveDetachedCheckpoint(checkpoint,()=>physicalProof));
        Assert.Equal(!accepted,File.Exists(JournalPath));
        if(accepted)
        {
            Assert.Equal(HostRecoveryStatus.Clear,Open().Inspect(checkpoint));
            string archived=Assert.Single(Directory.GetFiles(directory,"journal.json.detached-*")
                .Where(path=>!path.Contains(".snapshot-")&&!path.EndsWith(".history")));
            Assert.True(new HostJointRecoveryJournal(archived,"save").MatchesCheckpoint(abandoned.Capture()));
        }
        else Assert.NotNull(Open().Read());
        Assert.Equal(checkpoint,selected.Capture());
    }

    [Fact]
    public void OlderVerifiedCheckpointCanArchiveCompletedHistoryWithoutReplay()
    {
        var core=new GeneticsCore();
        var initial=core.CreateSave("save").Export(0);
        CoreSaveState? Restore(CoreSaveSnapshot state)=>core.TryRestoreSave("save",state,out var value)?value:null;
        var abandoned=SaveBoundCheckpoint.Open(initial,null,Restore);
        var selected=SaveBoundCheckpoint.Open(initial,null,Restore);
        var tx=new CoreTransactions(abandoned.Store,Restore);
        var journal=Open();
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("prior","prior",0,_=>true,out var prior).Status);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prior!).Status);
        string baseCheckpoint=abandoned.Capture();
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("pending","pending",1,_=>true,out var pending).Status);
        var plan=new GeneticInventoryPlan("pending","adapter",1,Array.Empty<InventorySlotChange>());
        var scope=journal.ForNext(baseCheckpoint);
        Assert.True(scope.TryBegin(new(pending!,plan)));
        journal.MarkApplying("pending");
        journal.MarkApplied("pending");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(pending!).Status);
        scope.Complete("pending");
        string older=selected.Capture();
        Assert.Equal(HostRecoveryStatus.Uncertain,journal.Inspect(older));
        Assert.False(journal.TryArchiveDetachedCheckpoint(older,()=>false));
        Assert.True(File.Exists(JournalPath));
        Assert.NotNull(Open().Read());
        Assert.True(journal.TryArchiveDetachedCheckpoint(older,()=>true));
        Assert.False(File.Exists(JournalPath));
        Assert.Equal(HostRecoveryStatus.Clear,Open().Inspect(older));
        string archived=Assert.Single(Directory.GetFiles(directory,"journal.json.detached-*")
            .Where(path=>!path.Contains(".snapshot-")&&!path.EndsWith(".history")));
        Assert.True(new HostJointRecoveryJournal(archived,"save").MatchesCheckpoint(abandoned.Capture()));
        Assert.Equal(older,selected.Capture());
    }

    [Fact]
    public void SessionRecoveryIsMemoryOnlyUntilSaveAndPreservesPublishedHistoryPrefix()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot value)=>core.TryRestoreSave("save",value,out var restored)?restored:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        journal.EnableSessionBuffering();
        var address=new InventoryAddress("adapter","bag","0");
        for(int index=0;index<10;index++)
        {
            string id="tx"+index;
            var checkpoint=session.Capture();
            Assert.Equal(TransactionStatus.Prepared,tx.Prepare(id,id,index,_=>true,out var prepared).Status);
            var before=new GeneticInventorySlot(address,"material",50-index);
            var intent=new JointInventoryIntent(prepared!,new GeneticInventoryPlan(id,"adapter",index,
                new[]{new InventorySlotChange(address,before,before with {Quantity=before.Quantity-1})}));
            var next=journal.ForNext(checkpoint);
            Assert.True(next.TryBegin(intent));
            journal.MarkApplying(id);
            journal.MarkApplied(id);
            Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
            next.Complete(id);
            Assert.True(journal.MatchesCheckpoint(session.Capture()));
            if(index==8)
            {
                Assert.Empty(Directory.GetFiles(directory));
                journal.FlushSessionEvidence();
                Assert.Equal(9,Open().IntentCount);
                Assert.True(Open().MatchesCheckpoint(session.Capture()));
            }
        }
        // Transaction ten has not changed durable evidence before the next save.
        Assert.Equal(9,Open().IntentCount);
        Assert.Equal(10,journal.IntentCount);
        string prefix=File.ReadAllText(JournalPath+".history");
        journal.FlushSessionEvidence();
        Assert.StartsWith(prefix,File.ReadAllText(JournalPath+".history"));
        Assert.True(Open().MatchesCheckpoint(session.Capture()));
        Assert.True(journal.TryConfirmJournal(session.Capture(),_=>true,clearJournal:true));
        Assert.True(File.Exists(JournalPath));
        journal.FlushSessionEvidence();
        Assert.Equal(HostRecoveryStatus.Clear,Open().Inspect(session.Capture()));
    }

    [Fact]
    public void CompleteSelectedSaveProofRejectsMissingAndDuplicateMaterials()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("test.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var state=core.CreateSave("save");
        state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"original",10,
            new GeneticTime("game",1),"created");
        var snapshot=state.Export(0);
        var slot=new GeneticInventorySlot(new("adapter","bag","0"),"original",10);
        GeneticInventorySnapshot Inventory(params GeneticInventorySlot[] slots)=>new("adapter",0,slots);
        Assert.True(HostJointRecoveryJournal.MatchesCompleteSavedInventory(snapshot,state,Inventory(slot)));
        Assert.False(HostJointRecoveryJournal.MatchesCompleteSavedInventory(snapshot,state,Inventory()));
        Assert.False(HostJointRecoveryJournal.MatchesCompleteSavedInventory(snapshot,state,Inventory(slot with {Quantity=9})));
        Assert.False(HostJointRecoveryJournal.MatchesCompleteSavedInventory(snapshot,state,
            Inventory(slot,slot with {Address=new("adapter","bag","1")})));
    }

    [Fact]
    public void CheckpointMustMatchCommittedIntentExactly()
    {
        var core=new GeneticsCore();
        var initial=core.CreateSave("save").Export(0);
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(initial,null,Restore);
        var before=session.Capture();
        Assert.Equal(HostRecoveryStatus.Clear,Open().Inspect(before));
        var tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,_=>true,out var prepared).Status);
        var journal=Open();
        Assert.True(journal.TryBegin(new(prepared!,Intent().Inventory)));
        journal.MarkApplying("tx");
        journal.MarkApplied("tx");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        var saved=session.Capture();
        Assert.False(journal.MatchesCheckpoint(saved));
        journal.Complete("tx");
        Assert.True(Open().MatchesCheckpoint(saved));
        Assert.Equal(HostRecoveryStatus.CheckpointMatches,Open().Inspect(saved));
        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,Open().Inspect(before));
        Assert.Equal(HostRecoveryStatus.Uncertain,Open().Inspect(null));
        Assert.Equal(HostRecoveryStatus.InvalidEvidence,Open().Inspect("broken"));
        Assert.False(journal.MatchesCheckpoint(before));
        Assert.False(journal.MatchesCheckpoint("broken"));
        Assert.True(TransactionCheckpointCodec.TryDecode(saved,out var checkpoint));
        var wrong=checkpoint! with {Receipts=new[]{new TransactionReceipt("tx","wrong",1)}};
        Assert.False(journal.MatchesCheckpoint(TransactionCheckpointCodec.Encode(wrong)));
        Assert.Equal(HostRecoveryStatus.Uncertain,Open().Inspect(TransactionCheckpointCodec.Encode(wrong)));
        Assert.NotNull(journal.Read());
    }

    [Fact]
    public void InventoryEvidenceDistinguishesBeforeAfterAndPartialChanges()
    {
        var a=new InventoryAddress("adapter","bag","0");
        var b=new InventoryAddress("adapter","bag","1");
        var input=new GeneticInventorySlot(a,"input",10);
        var remaining=input with {Quantity=6};
        var output=new GeneticInventorySlot(b,"output",1);
        var plan=new GeneticInventoryPlan("tx","adapter",0,new[]{
            new InventorySlotChange(a,input,remaining),new InventorySlotChange(b,null,output)});
        var journal=Open();
        Assert.True(journal.TryBegin(new(Intent().Core,plan)));
        GeneticInventorySnapshot View(params GeneticInventorySlot[] slots)=>new("adapter",0,slots);
        Assert.Equal(HostInventoryEvidence.Before,Open().InspectInventory(View(input)));
        Assert.Equal(HostInventoryEvidence.After,Open().InspectInventory(View(remaining,output)));
        Assert.Equal(HostInventoryEvidence.MixedOrDifferent,Open().InspectInventory(View(remaining)));
        Assert.Equal(HostInventoryEvidence.MixedOrDifferent,Open().InspectInventory(View(input,output)));
        Assert.Equal(HostInventoryEvidence.MixedOrDifferent,Open().InspectInventory(View()));
        Assert.Equal(HostInventoryEvidence.Invalid,Open().InspectInventory(View(input,input)));
        Assert.NotNull(Open().Read());
    }

    [Fact]
    public void CurrentIntentEvidenceClassifiesEachOutputDuringPartialMultiSlotApplication()
    {
        var firstAddress=new InventoryAddress("adapter","bag","0");
        var secondAddress=new InventoryAddress("adapter","bag","1");
        var thirdAddress=new InventoryAddress("adapter","bag","2");
        var cropAddress=new InventoryAddress("adapter","Farm:4,7","crop");
        var first=new GeneticInventorySlot(firstAddress,"output-a",1);
        var second=new GeneticInventorySlot(secondAddress,"output-b",1);
        var third=new GeneticInventorySlot(thirdAddress,"output-c",1);
        var crop=new GeneticInventorySlot(cropAddress,"plant",1);
        var plan=new GeneticInventoryPlan("multi-harvest","adapter",0,new[]
        {
            new InventorySlotChange(firstAddress,null,first),
            new InventorySlotChange(secondAddress,null,second),
            new InventorySlotChange(thirdAddress,null,third),
            new InventorySlotChange(cropAddress,crop,null)
        });
        var journal=Open();
        Assert.True(journal.TryBegin(new(Intent().Core with {Id="multi-harvest"},
            plan)));
        journal.MarkApplying("multi-harvest");

        var partiallyApplied=new GeneticInventorySnapshot("adapter",0,
            new[]{first,crop});
        bool AddressExists(InventoryAddress address)
            =>address==firstAddress||address==secondAddress||
              address==thirdAddress||address==cropAddress;

        var evidence=Open().InspectCurrentIntentChanges(partiallyApplied,AddressExists);
        Assert.NotNull(evidence);
        Assert.Equal(new[]
        {
            HostInventoryEvidence.After,
            HostInventoryEvidence.Before,
            HostInventoryEvidence.Before,
            HostInventoryEvidence.Before
        },evidence!.Select(item=>item.State));

        // 现有整体恢复入口仍拒绝部分状态，逐槽证据不能被误当成完整回滚证明。
        Assert.Equal(HostInventoryEvidence.MixedOrDifferent,
            Open().InspectCurrentIntentInventory(partiallyApplied,AddressExists));
        Assert.False(Open().TryConfirmRollback("checkpoint-before",
            partiallyApplied,AddressExists));
        Assert.NotNull(Open().Read());

        var unexpected=new GeneticInventorySnapshot("adapter",0,
            new[]{first,second with {MaterialId="unexpected"},crop});
        var changed=Open().InspectCurrentIntentChanges(unexpected,AddressExists);
        Assert.NotNull(changed);
        Assert.Equal(HostInventoryEvidence.MixedOrDifferent,changed![1].State);
        Assert.Null(Open().InspectCurrentIntentChanges(partiallyApplied,_=>false));
    }

    [Fact]
    public void PartialHarvestRecoveryPlannerAcceptsOnlyExactOutputPartialStateWithCropIntact()
    {
        var cropAddress=HostPlantSlotAddress.Create("Farm",4,7);
        var crop=new GeneticInventorySlot(cropAddress,"source-plant",1);
        var player="player:123";
        var addresses=Enumerable.Range(0,3).Select(index=>
            new InventoryAddress("stardew.inventory",player,index.ToString())).ToArray();
        var outputs=addresses.Select((address,index)=>
            new GeneticInventorySlot(address,"output-"+index,1)).ToArray();
        var changes=new List<InventorySlotChange>
        {
            new InventorySlotChange(addresses[0],null,outputs[0]) {OutputQuality=0},
            new InventorySlotChange(addresses[1],null,outputs[1]) {OutputQuality=0},
            new InventorySlotChange(addresses[2],null,outputs[2]) {OutputQuality=0},
            new(cropAddress,crop,null)
        };
        var transactionId=HarvestPreparation.CreateTransactionId("source-plant",1,false);
        var inventoryPlan=new GeneticInventoryPlan(transactionId,
            "stardew.inventory",0,changes);
        var payload=System.Text.Json.JsonSerializer.Serialize(new
        {
            rulesRevision="test",plan=inventoryPlan,adapterId="stardew",
            plantObjectId="O123",harvestObjectId="(O)24",cycle=1L,
            regrows=false,requiresFlowerColor=false
        });
        var core=new PreparedTransaction(inventoryPlan.TransactionId,
            HarvestPreparation.ComputePayloadFingerprint(payload),0,"candidate")
        {
            Events=new[]{new GeneticEventDraft("core.harvest","source-plant",payload)}
        };
        var intent=new JointInventoryIntent(core,inventoryPlan);
        var snapshot=new GeneticInventorySnapshot("stardew.inventory",0,
            new[]{outputs[0],crop});
        var evidence=new[]
        {
            new HostInventoryChangeEvidence(addresses[0],HostInventoryEvidence.After),
            new HostInventoryChangeEvidence(addresses[1],HostInventoryEvidence.Before),
            new HostInventoryChangeEvidence(addresses[2],HostInventoryEvidence.Before),
            new HostInventoryChangeEvidence(cropAddress,HostInventoryEvidence.Before)
        };
        bool Exists(InventoryAddress address)=>changes.Any(change=>change.Address==address);

        Assert.True(HostPartialHarvestRecoveryPlanner.TryCreate(intent,snapshot,
            evidence,player,Exists,out var plan));
        Assert.NotNull(plan);
        Assert.Equal("source-plant",plan!.SourceMaterialId);
        Assert.Equal("O123",plan.PlantObjectId);
        Assert.Equal("(O)24",plan.HarvestObjectId);
        Assert.Equal(1L,plan.MaturityCycle);
        Assert.False(plan.Regrows);
        Assert.Equal(3,plan.Outputs.Count);
        Assert.Equal(HostInventoryEvidence.After,plan.Outputs[0].Evidence);
        Assert.Equal(new[]{1,2},plan.Outputs.Where(output=>
            output.Evidence==HostInventoryEvidence.Before)
            .Select(output=>output.PlayerSlot));

        var wrongBinding=System.Text.Json.Nodes.JsonNode.Parse(payload)!.AsObject();
        wrongBinding["adapterId"]=inventoryPlan.AdapterId;
        var wrongPayload=wrongBinding.ToJsonString();
        var wrongCore=core with
        {
            Fingerprint=HarvestPreparation.ComputePayloadFingerprint(wrongPayload),
            Events=new[]{new GeneticEventDraft("core.harvest","source-plant",wrongPayload)}
        };
        Assert.False(HostPartialHarvestRecoveryPlanner.TryCreate(intent with {Core=wrongCore},
            snapshot,evidence,player,Exists,out _));

        var cropChanged=evidence.Select(item=>item.Address==cropAddress
            ?item with {State=HostInventoryEvidence.After}:item).ToArray();
        Assert.False(HostPartialHarvestRecoveryPlanner.TryCreate(intent,snapshot,
            cropChanged,player,Exists,out _));
        var uncertain=evidence.Select(item=>item.Address==addresses[1]
            ?item with {State=HostInventoryEvidence.MixedOrDifferent}:item).ToArray();
        Assert.False(HostPartialHarvestRecoveryPlanner.TryCreate(intent,snapshot,
            uncertain,player,Exists,out _));
        Assert.False(HostPartialHarvestRecoveryPlanner.TryCreate(intent,
            new GeneticInventorySnapshot("stardew.inventory",0,new[]{outputs[0]}),
            evidence,player,Exists,out _));
    }

    [Fact]
    public void PartialRegrowingHarvestRecoveryRequiresTheSourceCropToRemainObserved()
    {
        var cropAddress=HostPlantSlotAddress.Create("Farm",4,7);
        var crop=new GeneticInventorySlot(cropAddress,"source-plant",1);
        var player="player:123";
        var firstAddress=new InventoryAddress("stardew.inventory",player,"0");
        var secondAddress=new InventoryAddress("stardew.inventory",player,"1");
        var first=new GeneticInventorySlot(firstAddress,"output-a",1);
        var second=new GeneticInventorySlot(secondAddress,"output-b",1);
        var transactionId=HarvestPreparation.CreateTransactionId("source-plant",1,false);
        var inventoryPlan=new GeneticInventoryPlan(transactionId,
            "stardew.inventory",0,new[]
            {
                new InventorySlotChange(firstAddress,null,first) {OutputQuality=0},
                new InventorySlotChange(secondAddress,null,second) {OutputQuality=0}
            });
        var payload=System.Text.Json.JsonSerializer.Serialize(new
        {
            rulesRevision="test",plan=inventoryPlan,adapterId="stardew",
            plantObjectId="O123",harvestObjectId="(O)24",cycle=1L,
            regrows=true,requiresFlowerColor=false
        });
        var core=new PreparedTransaction(inventoryPlan.TransactionId,
            HarvestPreparation.ComputePayloadFingerprint(payload),0,"candidate")
        {
            Events=new[]{new GeneticEventDraft("core.harvest","source-plant",payload)}
        };
        var intent=new JointInventoryIntent(core,inventoryPlan);
        var snapshot=new GeneticInventorySnapshot("stardew.inventory",0,new[]{first,crop});
        var evidence=new[]
        {
            new HostInventoryChangeEvidence(firstAddress,HostInventoryEvidence.After),
            new HostInventoryChangeEvidence(secondAddress,HostInventoryEvidence.Before)
        };
        bool Exists(InventoryAddress address)=>address==firstAddress||
            address==secondAddress||address==cropAddress;

        Assert.True(HostPartialHarvestRecoveryPlanner.TryCreate(intent,snapshot,
            evidence,player,Exists,out var plan));
        Assert.True(plan!.Regrows);
        Assert.False(HostPartialHarvestRecoveryPlanner.TryCreate(intent,
            new GeneticInventorySnapshot("stardew.inventory",0,new[]{first}),
            evidence,player,Exists,out _));
    }

    [Fact]
    public void PartialHarvestOutputRollbackUsesReverseOrderAndCanResumeAfterFailure()
    {
        var calls=new List<string>();
        bool thirdPresent=true;
        bool secondPresent=true;
        bool firstPresent=true;
        var first=new HostPartialHarvestOutputRollback(
            ()=>{calls.Add("first.validate");return firstPresent;},
            ()=>{calls.Add("first.remove");firstPresent=false;return true;});
        var second=new HostPartialHarvestOutputRollback(
            ()=>{calls.Add("second.validate");return secondPresent;},
            ()=>{calls.Add("second.remove");return false;});
        var third=new HostPartialHarvestOutputRollback(
            ()=>{calls.Add("third.validate");return thirdPresent;},
            ()=>{calls.Add("third.remove");thirdPresent=false;return true;});

        Assert.False(HostPartialHarvestOutputRollbackBatch.Apply(new[]{first,second,third}));
        Assert.False(thirdPresent);
        Assert.True(secondPresent);
        Assert.True(firstPresent);
        Assert.Equal(new[]{
            "third.validate","third.remove","second.validate","second.remove"
        },calls);

        calls.Clear();
        var retrySecond=new HostPartialHarvestOutputRollback(
            ()=>{calls.Add("second.validate");return secondPresent;},
            ()=>{calls.Add("second.remove");secondPresent=false;return true;});
        Assert.True(HostPartialHarvestOutputRollbackBatch.Apply(new[]{first,retrySecond}));
        Assert.False(firstPresent);
        Assert.False(secondPresent);
        Assert.Equal(new[]{
            "second.validate","second.remove","first.validate","first.remove"
        },calls);
    }

    [Fact]
    public void PartialHarvestOutputRollbackRefusesChangedItemBeforeRemoval()
    {
        var calls=new List<string>();
        var output=new HostPartialHarvestOutputRollback(
            ()=>{calls.Add("validate");return false;},
            ()=>{calls.Add("remove");return true;});
        Assert.False(HostPartialHarvestOutputRollbackBatch.Apply(new[]{output}));
        Assert.Equal(new[]{"validate"},calls);
    }

    [Fact]
    public void CropSlotRecoveryRequiresCanonicalAddressAndMatchingObservedCrop()
    {
        var address=HostPlantSlotAddress.Create("Farm",4,7);
        var crop=new GeneticInventorySlot(address,"planted-material",1);
        var plan=new GeneticInventoryPlan("plant-tx","stardew.inventory",0,
            new[]{new InventorySlotChange(address,null,crop)});
        var journal=Open();
        Assert.True(journal.TryBegin(new(
            new PreparedTransaction("plant-tx","plant-fingerprint",0,"candidate"),plan)));

        var before=new GeneticInventorySnapshot("stardew.inventory",0,Array.Empty<GeneticInventorySlot>());
        var after=new GeneticInventorySnapshot("stardew.inventory",1,new[]{crop});
        bool IsCanonicalCropAddress(InventoryAddress candidate)
            =>HostPlantSlotAddress.TryParse(candidate,out _,out _,out _);

        Assert.Equal(HostInventoryEvidence.Before,
            Open().InspectInventory(before,IsCanonicalCropAddress));
        Assert.Equal(HostInventoryEvidence.After,
            Open().InspectInventory(after,IsCanonicalCropAddress));
        Assert.Equal(HostInventoryEvidence.Invalid,
            Open().InspectInventory(after,_=>false));
        Assert.Equal(HostInventoryEvidence.Invalid,
            Open().InspectInventory(after,candidate=>
                candidate==address&&HostPlantSlotAddress.TryParse(candidate with {SlotId="crop:04,7"},out _,out _,out _)));
    }

    [Fact]
    public void UnboundPhysicalCropCannotConfirmRollbackOfEmptyCropSlot()
    {
        var address=HostPlantSlotAddress.Create("Farm",4,7);
        var crop=new GeneticInventorySlot(address,"planted-material",1);
        var plan=new GeneticInventoryPlan("plant-tx","stardew.inventory",0,
            new[]{new InventorySlotChange(address,null,crop)});
        var journal=Open();
        const string beforeCheckpoint="checkpoint-before";
        Assert.True(journal.TryBegin(new(
            new PreparedTransaction("plant-tx","plant-fingerprint",0,"candidate"),plan),
            beforeCheckpoint));

        var geneticInventoryBefore=new GeneticInventorySnapshot(
            "stardew.inventory",0,Array.Empty<GeneticInventorySlot>());
        bool AddressEvidence(InventoryAddress candidate)
            =>candidate==address&&HostInventoryAddressEvidence.IsConsistent(
                containerExists:true,hasPhysicalItem:true,hasBinding:false,isObserved:false);

        Assert.Equal(HostInventoryEvidence.Invalid,
            Open().InspectCurrentIntentInventory(geneticInventoryBefore,AddressEvidence));
        Assert.False(Open().TryConfirmRollback(
            beforeCheckpoint,geneticInventoryBefore,AddressEvidence));
        Assert.NotNull(Open().Read());
    }

    [Fact]
    public void RecoveryDecisionMatrixNeverAuthorizesUnprovenWrites()
    {
        foreach(var checkpoint in Enum.GetValues<HostRecoveryStatus>())
        foreach(var inventory in Enum.GetValues<HostInventoryEvidence>())
        {
            var expected=checkpoint==HostRecoveryStatus.Clear?HostRecoveryDecision.OpenSession:
                checkpoint==HostRecoveryStatus.CheckpointMatches&&inventory==HostInventoryEvidence.After?HostRecoveryDecision.AwaitCommitProof:
                checkpoint==HostRecoveryStatus.CheckpointBeforeIntent&&inventory==HostInventoryEvidence.Before?HostRecoveryDecision.AwaitRollbackProof:
                HostRecoveryDecision.Quarantine;
            Assert.Equal(expected,HostJointRecoveryJournal.Decide(checkpoint,inventory));
        }
    }

    [Fact]
    public void CompletedIntentCanAppendWithoutDiscardingEarlierReceipt()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,_=>true,out var first).Status);
        var journal=Open();
        var a=new InventoryAddress("adapter","bag","0");
        var input=new GeneticInventorySlot(a,"input",10);
        var middle=input with {Quantity=6};
        var output=input with {Quantity=2};
        var firstPlan=Intent().Inventory with {Changes=new[]{new InventorySlotChange(a,input,middle)}};
        Assert.True(journal.TryBegin(new(first!,firstPlan)));
        journal.MarkApplying("tx");journal.MarkApplied("tx");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(first!).Status);
        journal.Complete("tx");
        var checkpoint=session.Capture();
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("next","fp2",1,_=>true,out var second).Status);
        var next=new JointInventoryIntent(second!,Intent().Inventory with {TransactionId="next",Changes=new[]{new InventorySlotChange(a,middle,output)}});
        Assert.False(journal.TryAppend(next,"broken"));
        var scoped=journal.ForNext(checkpoint);
        Assert.Null(scoped.Read());
        Assert.NotNull(journal.ForNext("broken").Read());
        Assert.Equal(InventoryApplyState.NotApplied,journal.GetApplyStateForNext("next",checkpoint));
        Assert.Equal(InventoryApplyState.Applied,journal.GetApplyStateForNext("tx",checkpoint));
        Assert.True(scoped.TryBegin(next));
        Assert.NotNull(scoped.Read());
        Assert.False(scoped.TryBegin(next));
        Assert.False(Open().TryAppend(next,checkpoint));
        journal.MarkApplying("next");journal.MarkApplied("next");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(second!).Status);
        scoped.Complete("next");
        var final=session.Capture();
        Assert.True(Open().MatchesCheckpoint(final));
        Assert.Equal(HostInventoryEvidence.Before,Open().InspectInventory(new("adapter",0,new[]{input})));
        Assert.Equal(HostInventoryEvidence.After,Open().InspectInventory(new("adapter",0,new[]{output})));
        Assert.Equal(HostInventoryEvidence.MixedOrDifferent,Open().InspectInventory(new("adapter",0,new[]{middle})));
        Assert.False(Open().TryConfirmCheckpoint("next",_=>true));
        Assert.True(TransactionCheckpointCodec.TryDecode(final,out var decoded));
        var missing=decoded! with {Receipts=decoded!.Receipts.Where(x=>x.Id!="tx").ToArray()};
        Assert.False(Open().MatchesCheckpoint(TransactionCheckpointCodec.Encode(missing)));
        Assert.False(Open().TryConfirmJournal("broken",_=>true));
        Assert.False(Open().TryConfirmJournal(final,_=>false));
        // The durable verifier can yield to other journal activity. A changed journal
        // snapshot must not be deleted using proof gathered for the previous snapshot.
        var persistedJournal=File.ReadAllText(JournalPath);
        Assert.Contains("\"CoreCompleted\":true",persistedJournal);
        Assert.True(Open().TryConfirmJournal(final,intents=>intents.Count==2,clearJournal:false));
        Assert.Equal(persistedJournal,File.ReadAllText(JournalPath));
        Assert.False(Open().TryConfirmJournal(final,intents=>
        {
            // Simulate another valid writer replacing the durable journal while the
            // evidence callback is running. The confirmation must reject the old snapshot.
            var changed=System.Text.Json.Nodes.JsonNode.Parse(persistedJournal)!.AsObject();
            // Only the current entry may be incomplete; historical entries must stay completed.
            changed["CoreCompleted"]=false;
            File.WriteAllText(JournalPath,changed.ToJsonString());
            return intents.Count==2;
        }));
        Assert.NotNull(Open().Read());
        File.WriteAllText(JournalPath,persistedJournal);
        Assert.True(Open().MatchesCheckpoint(final));
        Assert.True(Open().TryConfirmJournal(final,intents=>
            intents.Count==2&&intents[0].Core.Id=="tx"&&intents[1].Core.Id=="next"));
        Assert.Null(Open().Read());
    }

    [Fact]
    public void CommittedGrowthUsesIdentityAndMonotonicStateWithoutRelaxingRollbackSnapshots()
    {
        var binding=new KeyValuePair<string,string>("StardewGenetics.Host/material","bound-plant");
        HarvestCropStateSnapshot Crop(bool grown,int day,int phase,string raw)
            =>HarvestCropMutationMarkerCodec.Capture(grown,day,phase,
                new[]{new KeyValuePair<string,string>(binding.Key,raw)});
        var initial=Crop(false,0,0,binding.Value);
        var address=HostPlantSlotAddress.Create("Farm",4,7);
        var planting=new HostPlantingMutationEvidence("plant",address,"plant","24",0,null,-1,5,
            new HostPlantingAfterState(0,null,-1,6,initial));
        var advanced=Crop(false,2,3,binding.Value);
        Assert.True(HostCommittedCropGrowth.MatchesPlanting(planting,advanced));
        Assert.False(HostCommittedCropGrowth.MatchesPlanting(planting,Crop(false,2,3,"another")));
        Assert.False(HostCommittedCropGrowth.MatchesPlanting(planting,Crop(true,2,3,binding.Value)));
        Assert.False(HostCommittedCropGrowth.MatchesPlanting(planting with {After=null},advanced));
        // 严格的种植回滚检查仍然拒绝已生长或地块状态已变化的实体。
        Assert.Equal(HostPlantingEntityState.Unknown,HostPlantingEntityInspector.Classify(planting,address,
            1,null,0,true,"24",binding.Value,binding.Value,false,advanced));

        var before=Crop(true,0,4,binding.Value);
        var marker=new HarvestCropMutationMarker(1,"save","harvest","plant",2,before,true,5,4,"prepared");
        Assert.True(HostCommittedCropGrowth.MatchesRegrowth(marker,Crop(true,5,4,binding.Value),2));
        Assert.True(HostCommittedCropGrowth.MatchesRegrowth(marker,Crop(true,3,4,binding.Value),2));
        Assert.True(HostCommittedCropGrowth.MatchesRegrowth(marker,before,3));
        Assert.False(HostCommittedCropGrowth.MatchesRegrowth(marker,before,2));
        Assert.False(HostCommittedCropGrowth.MatchesRegrowth(marker,before,4));
        Assert.False(HostCommittedCropGrowth.MatchesRegrowth(marker,Crop(true,3,4,"another"),2));
        Assert.False(HostCommittedCropGrowth.MatchesRegrowth(marker,Crop(true,6,4,binding.Value),2));
        Assert.False(HostCommittedCropGrowth.MatchesRegrowth(marker,Crop(true,3,5,binding.Value),2));
        Assert.Equal(HostHarvestEntityState.Unknown,HostHarvestEntityInspector.Classify(marker,true,true,
            Crop(true,3,4,binding.Value)));
        Assert.Equal(HostHarvestEntityState.Before,HostHarvestEntityInspector.Classify(marker,true,true,before));
    }

    [Fact]
    public void CommittedGrowthRequiresExactlyTheLatestMaturityReceiptForThatPlant()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        TransactionCheckpoint Capture()
        {
            Assert.True(TransactionCheckpointCodec.TryDecode(session.Capture(),out var checkpoint));
            return checkpoint!;
        }
        void Mature(string id,string plant,long cycle)
        {
            Assert.Equal(TransactionStatus.Prepared,tx.Prepare("core.maturity:"+id,id,
                session.Store.Read().Revision,_=>true,out var prepared,new[]{
                    new GeneticEventDraft("core.maturity",plant,System.Text.Json.JsonSerializer.Serialize(new {cycle}))
                }).Status);
            Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        }
        Assert.True(HostCommittedCropGrowth.MatchesMaturity(Capture(),"plant",null));
        Assert.False(HostCommittedCropGrowth.MatchesMaturity(Capture(),"plant",0));
        Mature("a","plant",0);
        Mature("b","other",0);
        Assert.True(HostCommittedCropGrowth.MatchesMaturity(Capture(),"plant",0));
        Mature("c","plant",1);
        Assert.True(HostCommittedCropGrowth.MatchesMaturity(Capture(),"plant",1));
        Assert.False(HostCommittedCropGrowth.MatchesMaturity(Capture(),"plant",0));
        Assert.False(HostCommittedCropGrowth.MatchesMaturity(Capture(),"plant",null));
        Assert.False(HostCommittedCropGrowth.MatchesMaturity(Capture(),"plant",2));
        Assert.True(HostCommittedCropGrowth.MatchesMaturity(Capture(),"other",0));
    }

    [Fact]
    public void KnownCoreOnlyAdvancesRequireExactRecordedCheckpointAcrossJointIntents()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        var address=new InventoryAddress("adapter","bag","0");
        var input=new GeneticInventorySlot(address,"material",3);
        var middle=input with {Quantity=2};
        var output=input with {Quantity=1};
        string initial=session.Capture();
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx0","fp0",0,_=>true,out var first).Status);
        var scope=journal.ForNext(initial);
        Assert.True(scope.TryBegin(new(first!,new GeneticInventoryPlan("tx0","adapter",0,
            new[]{new InventorySlotChange(address,input,middle)}))));
        journal.MarkApplying("tx0");journal.MarkApplied("tx0");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(first!).Status);
        scope.Complete("tx0");
        string firstCheckpoint=session.Capture();

        // Core-only events use real production event contracts; no inventory journal entry is created.
        string Advance(string id,params GeneticEventDraft[] events)
        {
            Assert.Equal(TransactionStatus.Prepared,
                tx.Prepare(id,id,session.Store.Read().Revision,_=>true,out var prepared,events).Status);
            Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
            return session.Capture();
        }
        string maturity=Advance("core.maturity:test",new GeneticEventDraft("core.maturity","plant","{}"));
        Assert.False(Open().MatchesCheckpoint(maturity));
        Assert.True(journal.TryRecordCoreOnlyAdvance(maturity));
        Assert.True(Open().MatchesCheckpoint(maturity));
        string transfer=Advance("core.pollination:test",new GeneticEventDraft("core.pollination","plant","{}"));
        Assert.False(Open().MatchesCheckpoint(transfer));
        string offspring=Advance("core.pollination:test:fertilize",
            new GeneticEventDraft("core.pollination.fertilized","plant","{}"),
            new GeneticEventDraft("core.pollination.maternal","plant","{}"));
        Assert.True(journal.TryRecordCoreOnlyAdvance(offspring));
        Assert.False(Open().MatchesCheckpoint(transfer));
        Assert.True(Open().MatchesCheckpoint(offspring));
        Assert.True(TransactionCheckpointCodec.TryDecode(offspring,out var decoded));
        var missing=decoded! with {Receipts=decoded!.Receipts.Where(r=>r.Id!="core.pollination:test").ToArray()};
        Assert.False(Open().TryRecordCoreOnlyAdvance(TransactionCheckpointCodec.Encode(missing)));

        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx1","fp1",4,_=>true,out var second).Status);
        var secondIntent=new JointInventoryIntent(second!,new GeneticInventoryPlan("tx1","adapter",1,
            new[]{new InventorySlotChange(address,middle,output)}));
        var next=journal.ForNext(offspring);
        Assert.True(next.TryBegin(secondIntent));
        journal.MarkApplying("tx1");journal.MarkApplied("tx1");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(second!).Status);
        next.Complete("tx1");
        string final=session.Capture();
        Assert.True(Open().MatchesCheckpoint(final));
        foreach(string checkpoint in new[]{firstCheckpoint,maturity,offspring})
        {
            Assert.True(Open().TryGetCheckpointBoundary(checkpoint,out var boundary,out var hasOrdinary));
            Assert.Equal(1,boundary);
            Assert.False(hasOrdinary);
        }
        Assert.False(Open().TryGetCheckpointBoundary(transfer,out _));

        // 恢复较早的已保存后继时，截断物理事务尾项，并仅丢弃未保存的后继指纹。
        Assert.True(Open().TryConfirmRollbackToBoundary(maturity,
            new GeneticInventorySnapshot("adapter",0,new[]{middle}),_=>true,out int retained));
        Assert.Equal(1,retained);
        Open().TrimUnpersistedCoreOnlyAdvances(maturity);
        Assert.True(Open().MatchesCheckpoint(maturity));
        Assert.False(Open().MatchesCheckpoint(offspring));
        Assert.True(Open().TryConfirmCommit(maturity,
            new GeneticInventorySnapshot("adapter",0,new[]{middle}),_=>true));
        Assert.Null(Open().Read());
    }

    [Fact]
    public void UnknownCoreRevisionCannotBeRegisteredAsAnInventoryFreeAdvance()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        var address=new InventoryAddress("adapter","bag","0");
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,_=>true,out var first).Status);
        Assert.True(journal.ForNext(session.Capture()).TryBegin(new(first!,new GeneticInventoryPlan("tx","adapter",0,
            new[]{new InventorySlotChange(address,null,new GeneticInventorySlot(address,"material",1))}))));
        journal.MarkApplying("tx");journal.MarkApplied("tx");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(first!).Status);
        journal.Complete("tx");
        string checkpoint=session.Capture(),raw=File.ReadAllText(JournalPath);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("unknown","unknown",1,_=>true,out var unknown,
            new[]{new GeneticEventDraft("core.planting","plant","{}")}).Status);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(unknown!).Status);
        Assert.False(journal.TryRecordCoreOnlyAdvance(session.Capture()));
        Assert.False(Open().MatchesCheckpoint(session.Capture()));
        Assert.Equal(raw,File.ReadAllText(JournalPath));
        Assert.True(Open().MatchesCheckpoint(checkpoint));
    }

    [Fact]
    public void LoadedAfterCheckpointAndInventoryConfirmCommitAndClearJournal()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var beforeCheckpoint=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("durable","durable-fp",0,_=>true,out var prepared).Status);

        var address=new InventoryAddress("adapter","bag","0");
        var beforeSlot=new GeneticInventorySlot(address,"before-material",4);
        var afterSlot=new GeneticInventorySlot(address,"after-material",3);
        var beforeInventory=new GeneticInventorySnapshot("adapter",0,new[]{beforeSlot});
        var afterInventory=new GeneticInventorySnapshot("adapter",1,new[]{afterSlot});
        var plan=new GeneticInventoryPlan("durable","adapter",0,
            new[]{new InventorySlotChange(address,beforeSlot,afterSlot)});
        var journal=Open();
        var scoped=journal.ForNext(beforeCheckpoint);
        Assert.True(scoped.TryBegin(new(prepared!,plan)));
        journal.MarkApplying("durable");
        journal.MarkApplied("durable");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        scoped.Complete("durable");
        var afterCheckpoint=session.Capture();

        Assert.False(Open().TryConfirmCommit(afterCheckpoint,beforeInventory,_=>true));
        Assert.False(Open().TryConfirmCommit(afterCheckpoint,afterInventory,_=>false));
        Assert.True(Open().TryConfirmCommit(afterCheckpoint,afterInventory,_=>true));
        Assert.Null(Open().Read());
    }

    [Fact]
    public void LoadedBeforeCheckpointAndInventoryRollBackOnlyPendingJournalTail()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var beforeCheckpoint=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("unpersisted","unpersisted-fp",0,_=>true,out var prepared).Status);

        var address=new InventoryAddress("adapter","bag","0");
        var beforeSlot=new GeneticInventorySlot(address,"before-material",4);
        var afterSlot=new GeneticInventorySlot(address,"after-material",3);
        var beforeInventory=new GeneticInventorySnapshot("adapter",0,new[]{beforeSlot});
        var afterInventory=new GeneticInventorySnapshot("adapter",1,new[]{afterSlot});
        var plan=new GeneticInventoryPlan("unpersisted","adapter",0,
            new[]{new InventorySlotChange(address,beforeSlot,afterSlot)});
        var journal=Open();
        var scoped=journal.ForNext(beforeCheckpoint);
        Assert.True(scoped.TryBegin(new(prepared!,plan)));
        journal.MarkApplying("unpersisted");
        journal.MarkApplied("unpersisted");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        scoped.Complete("unpersisted");

        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,Open().Inspect(beforeCheckpoint));
        Assert.Equal(HostInventoryEvidence.Before,Open().InspectCurrentIntentInventory(beforeInventory,_=>true));
        Assert.False(Open().TryConfirmRollback("wrong-checkpoint",beforeInventory,_=>true));
        Assert.False(Open().TryConfirmRollback(beforeCheckpoint,afterInventory,_=>true));
        Assert.False(Open().TryConfirmRollback(beforeCheckpoint,beforeInventory,_=>false));
        Assert.True(Open().TryConfirmRollback(beforeCheckpoint,beforeInventory,_=>true));
        Assert.Null(Open().Read());
    }

    [Fact]
    public void RollingBackPendingTailPreservesAndConfirmsEarlierCommittedHistory()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot s)=>core.TryRestoreSave("save",s,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var initialCheckpoint=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        var address=new InventoryAddress("adapter","bag","0");
        var firstBefore=new GeneticInventorySlot(address,"material-a",10);
        var firstAfter=new GeneticInventorySlot(address,"material-b",6);
        var pendingAfter=new GeneticInventorySlot(address,"material-c",2);
        var journal=Open();

        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("first","first-fp",0,_=>true,out var first).Status);
        var firstPlan=new GeneticInventoryPlan("first","adapter",0,
            new[]{new InventorySlotChange(address,firstBefore,firstAfter)});
        var firstScope=journal.ForNext(initialCheckpoint);
        Assert.True(firstScope.TryBegin(new(first!,firstPlan)));
        journal.MarkApplying("first");journal.MarkApplied("first");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(first!).Status);
        firstScope.Complete("first");
        var firstCheckpoint=session.Capture();

        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("pending","pending-fp",1,_=>true,out var pending).Status);
        var pendingPlan=new GeneticInventoryPlan("pending","adapter",1,
            new[]{new InventorySlotChange(address,firstAfter,pendingAfter)});
        var pendingScope=journal.ForNext(firstCheckpoint);
        Assert.True(pendingScope.TryBegin(new(pending!,pendingPlan)));
        journal.MarkApplying("pending");journal.MarkApplied("pending");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(pending!).Status);
        pendingScope.Complete("pending");

        var loadedInventory=new GeneticInventorySnapshot("adapter",0,new[]{firstAfter});
        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,Open().Inspect(firstCheckpoint));
        Assert.Equal(HostInventoryEvidence.Before,
            Open().InspectCurrentIntentInventory(loadedInventory,_=>true));
        Assert.True(Open().TryConfirmRollback(firstCheckpoint,loadedInventory,_=>true));
        Assert.True(Open().MatchesCheckpoint(firstCheckpoint));
        Assert.Equal(HostInventoryEvidence.After,Open().InspectInventory(loadedInventory));
        Assert.True(Open().TryConfirmCommit(firstCheckpoint,loadedInventory,_=>true));
        Assert.Null(Open().Read());
    }

    [Fact]
    public void RollingBackPendingTailRejectsTamperedPreviousCoreCandidate()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var initialCheckpoint=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        var address=new InventoryAddress("adapter","bag","0");
        var firstBefore=new GeneticInventorySlot(address,"material-a",10);
        var firstAfter=new GeneticInventorySlot(address,"material-b",6);
        var pendingAfter=new GeneticInventorySlot(address,"material-c",2);
        var journal=Open();

        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("first","first-fp",0,_=>true,out var first).Status);
        var firstPlan=new GeneticInventoryPlan("first","adapter",0,
            new[]{new InventorySlotChange(address,firstBefore,firstAfter)});
        var firstScope=journal.ForNext(initialCheckpoint);
        Assert.True(firstScope.TryBegin(new(first!,firstPlan)));
        journal.MarkApplying("first");journal.MarkApplied("first");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(first!).Status);
        firstScope.Complete("first");
        var firstCheckpoint=session.Capture();

        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("pending","pending-fp",1,_=>true,out var pending).Status);
        var pendingPlan=new GeneticInventoryPlan("pending","adapter",1,
            new[]{new InventorySlotChange(address,firstAfter,pendingAfter)});
        var pendingScope=journal.ForNext(firstCheckpoint);
        Assert.True(pendingScope.TryBegin(new(pending!,pendingPlan)));
        journal.MarkApplying("pending");journal.MarkApplied("pending");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(pending!).Status);
        pendingScope.Complete("pending");

        var document=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(JournalPath))!;
        document["History"]![0]!["Intent"]!["Core"]!["CandidateJson"]="tampered-candidate";
        File.WriteAllText(JournalPath,document.ToJsonString());

        var reopened=Open();
        var loadedInventory=new GeneticInventorySnapshot("adapter",0,new[]{firstAfter});
        Assert.False(reopened.TryConfirmRollback(firstCheckpoint,loadedInventory,_=>true));
        Assert.NotNull(reopened.Read());
    }

    [Fact]
    public void MultipleUnpersistedIntentsAreTrimmedToTheExactLoadedCheckpointBoundary()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var initialCheckpoint=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        var address=new InventoryAddress("adapter","bag","0");
        var slots=new[]
        {
            new GeneticInventorySlot(address,"material-0",8),
            new GeneticInventorySlot(address,"material-1",7),
            new GeneticInventorySlot(address,"material-2",6),
            new GeneticInventorySlot(address,"material-3",5)
        };
        var journal=Open();

        Assert.Equal(TransactionStatus.Prepared,
            tx.Prepare("chain-a","chain-a-fp",0,_=>true,out var first).Status);
        var firstWithEvent=first! with
        {
            Events=new[]{new GeneticEventDraft("core.harvest","plant-a",
                System.Text.Json.JsonSerializer.Serialize(new {cycle=3L,regrows=true}))}
        };
        var firstPlan=new GeneticInventoryPlan("chain-a","adapter",0,
            new[]{new InventorySlotChange(address,slots[0],slots[1])});
        var firstScope=journal.ForNext(initialCheckpoint);
        Assert.True(firstScope.TryBegin(new(firstWithEvent,firstPlan)));
        journal.MarkApplying("chain-a");
        var cropBefore=new HarvestCropStateSnapshot(1,false,0,0,
            Array.Empty<HarvestCropModDataEntry>());
        var cropMarker=new HarvestCropMutationMarker(1,"save","chain-a",
            "plant-a",3,cropBefore,true,0,0,"prepared");
        Assert.True(journal.RecordHarvestMutationEvidence("chain-a",
            HarvestCropMutationMarkerCodec.Encode(cropMarker),"Farm",4,7,true));
        journal.MarkApplied("chain-a");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(firstWithEvent).Status);
        firstScope.Complete("chain-a");
        var checkpointAfterFirst=session.Capture();

        Assert.Equal(TransactionStatus.Prepared,
            tx.Prepare("chain-b","chain-b-fp",1,_=>true,out var second).Status);
        var secondPlan=new GeneticInventoryPlan("chain-b","adapter",1,
            new[]{new InventorySlotChange(address,slots[1],slots[2])});
        var secondWithEvent=second! with
        {
            Events=new[]{new GeneticEventDraft("core.harvest","plant-b",
                System.Text.Json.JsonSerializer.Serialize(new {cycle=3L,regrows=true}))}
        };
        var secondScope=journal.ForNext(checkpointAfterFirst);
        Assert.True(secondScope.TryBegin(new(secondWithEvent,secondPlan)));
        journal.MarkApplying("chain-b");
        Assert.True(journal.RecordHarvestMutationEvidence("chain-b",
            HarvestCropMutationMarkerCodec.Encode(cropMarker with {TransactionId="chain-b",MaterialId="plant-b"}),
            "Farm",5,7,true));
        journal.MarkApplied("chain-b");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(secondWithEvent).Status);
        secondScope.Complete("chain-b");
        var checkpointAfterSecond=session.Capture();

        Assert.Equal(TransactionStatus.Prepared,
            tx.Prepare("chain-c","chain-c-fp",2,_=>true,out var third).Status);
        var thirdPlan=new GeneticInventoryPlan("chain-c","adapter",2,
            new[]{new InventorySlotChange(address,slots[2],slots[3])});
        var thirdScope=journal.ForNext(checkpointAfterSecond);
        Assert.True(thirdScope.TryBegin(new(third!,thirdPlan)));
        journal.MarkApplying("chain-c");journal.MarkApplied("chain-c");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(third!).Status);
        thirdScope.Complete("chain-c");

        var loadedInventory=new GeneticInventorySnapshot("adapter",0,new[]{slots[1]});
        var reopened=Open();
        Assert.Equal(3,reopened.IntentCount);
        Assert.NotNull(reopened.GetHarvestMutationEvidence("chain-a"));
        Assert.Equal("Farm",reopened.GetHarvestMutationEvidence("chain-a")!.LocationName);
        // 首笔收获的前态只保存一次：当前存档位于中间持久化边界或最终边界均可只读查询。
        foreach(string checkpoint in new[]{checkpointAfterFirst,checkpointAfterSecond,session.Capture()})
        {
            Assert.False(reopened.TryReadHistoricalCoreBoundary(checkpoint,0,out _));
            Assert.False(reopened.TryOpenHistoricalLifecycle(core,checkpoint,0,out _,out _));
            Assert.True(reopened.TryOpenHistoricalEntity(core,checkpoint,0,"chain-a",
                out var harvestEvidence,out var harvestIntent,out var find));
            Assert.Equal("plant-a",harvestIntent!.Core.Events!.Single().SubjectId);
            Assert.Equal("Farm",harvestEvidence!.HarvestMutation!.LocationName);
            Assert.NotNull(find);
        }
        Assert.False(reopened.TryOpenHistoricalEntity(core,"invalid",0,"chain-a",out _,out _,out _));
        Assert.False(reopened.TryReadHistoricalCoreBoundary(checkpointAfterSecond,1,out _));
        Assert.True(reopened.TryOpenHistoricalEntity(core,checkpointAfterSecond,1,"chain-b",
            out var secondHarvest,out _,out var secondLookup));
        Assert.Equal("chain-b",secondHarvest!.TransactionId);
        Assert.NotNull(secondLookup);
        string persistedJournal=File.ReadAllText(JournalPath);
        var root=System.Text.Json.Nodes.JsonNode.Parse(persistedJournal)!.AsObject();
        Assert.Null(root["InitialHarvestCheckpoint"]);
        Assert.Null(root["History"]![1]!["InitialHarvestCheckpoint"]);
        string storedBefore=root["History"]![0]!["InitialHarvestCheckpoint"]!.GetValue<string>();
        if(storedBefore.StartsWith("sg.snapshot.v1:",StringComparison.Ordinal))
            Assert.StartsWith("sg.snapshot.v1:"+Convert.ToHexString(
                System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(initialCheckpoint)))+":",
                storedBefore);
        else Assert.Equal(initialCheckpoint,storedBefore);
        // 旧日志没有首笔前态，或前态被替换，一律不得合成前态。
        foreach(string? invalid in new string?[]{null,checkpointAfterFirst,"broken"})
        {
            var changed=System.Text.Json.Nodes.JsonNode.Parse(persistedJournal)!.AsObject();
            changed["History"]![0]!["InitialHarvestCheckpoint"]=invalid;
            File.WriteAllText(JournalPath,changed.ToJsonString());
            Assert.False(Open().TryOpenHistoricalEntity(core,checkpointAfterFirst,0,"chain-a",
                out _,out _,out _));
        }
        // 即使原文指纹与替换内容一致，错误修订或已存在事务回执也不能成为首笔前态。
        var wrongRevision=System.Text.Json.Nodes.JsonNode.Parse(persistedJournal)!.AsObject();
        wrongRevision["History"]![0]!["InitialHarvestCheckpoint"]=checkpointAfterFirst;
        wrongRevision["History"]![0]!["BeforeCheckpointFingerprint"]=Convert.ToHexString(
            System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(checkpointAfterFirst)));
        File.WriteAllText(JournalPath,wrongRevision.ToJsonString());
        Assert.False(Open().TryOpenHistoricalEntity(core,session.Capture(),0,"chain-a",out _,out _,out _));
        File.WriteAllText(JournalPath,persistedJournal);
        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,
            reopened.Inspect(checkpointAfterFirst));
        Assert.True(reopened.TryGetCheckpointBoundary(checkpointAfterFirst,
            out var persistedCount));
        Assert.Equal(1,persistedCount);
        Assert.False(reopened.MatchesInventoryAtBoundary(
            new GeneticInventorySnapshot("adapter",0,new[]{slots[3]}),
            persistedCount,_=>true));
        Assert.False(reopened.TryConfirmRollbackToBoundary(checkpointAfterFirst,
            new GeneticInventorySnapshot("adapter",0,new[]{slots[3]}),_=>true,out _));

        Assert.True(reopened.MatchesInventoryAtBoundary(loadedInventory,
            persistedCount,_=>true));
        Assert.True(reopened.TryConfirmRollbackToBoundary(checkpointAfterFirst,
            loadedInventory,_=>true,out var retained));
        Assert.Equal(1,retained);
        Assert.Equal(1,Open().IntentCount);
        Assert.True(Open().MatchesCheckpoint(checkpointAfterFirst));
        Assert.True(Open().TryOpenHistoricalEntity(core,checkpointAfterFirst,0,"chain-a",
            out var retainedHarvest,out _,out var retainedLookup));
        Assert.NotNull(retainedHarvest!.HarvestMutation);
        Assert.NotNull(retainedLookup);
        Assert.Equal(HostInventoryEvidence.After,Open().InspectInventory(loadedInventory));
        Assert.True(Open().TryConfirmCommit(checkpointAfterFirst,loadedInventory,_=>true));
        Assert.Null(Open().Read());
    }

    [Fact]
    public void EntireUnpersistedIntentChainCanBeDiscardedOnlyAtItsExactInitialBoundary()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var initialCheckpoint=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        var address=new InventoryAddress("adapter","bag","0");
        var before=new GeneticInventorySlot(address,"before",4);
        var afterFirst=new GeneticInventorySlot(address,"after-first",3);
        var afterSecond=new GeneticInventorySlot(address,"after-second",2);
        var journal=Open();

        Assert.Equal(TransactionStatus.Prepared,
            tx.Prepare("tail-a","tail-a-fp",0,_=>true,out var first).Status);
        var firstPlan=new GeneticInventoryPlan("tail-a","adapter",0,
            new[]{new InventorySlotChange(address,before,afterFirst)});
        var firstScope=journal.ForNext(initialCheckpoint);
        Assert.True(firstScope.TryBegin(new(first!,firstPlan)));
        journal.MarkApplying("tail-a");journal.MarkApplied("tail-a");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(first!).Status);
        firstScope.Complete("tail-a");
        var checkpointAfterFirst=session.Capture();

        Assert.Equal(TransactionStatus.Prepared,
            tx.Prepare("tail-b","tail-b-fp",1,_=>true,out var second).Status);
        var secondPlan=new GeneticInventoryPlan("tail-b","adapter",1,
            new[]{new InventorySlotChange(address,afterFirst,afterSecond)});
        var secondScope=journal.ForNext(checkpointAfterFirst);
        Assert.True(secondScope.TryBegin(new(second!,secondPlan)));
        journal.MarkApplying("tail-b");journal.MarkApplied("tail-b");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(second!).Status);
        secondScope.Complete("tail-b");

        var loadedInventory=new GeneticInventorySnapshot("adapter",0,new[]{before});
        var reopened=Open();
        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,
            reopened.Inspect(initialCheckpoint));
        Assert.True(reopened.TryGetCheckpointBoundary(initialCheckpoint,
            out var persistedCount));
        Assert.Equal(0,persistedCount);
        Assert.True(reopened.MatchesInventoryAtBoundary(loadedInventory,
            persistedCount,_=>true));
        Assert.True(reopened.TryConfirmRollbackToBoundary(initialCheckpoint,
            loadedInventory,_=>true,out var retained));
        Assert.Equal(0,retained);
        Assert.Null(Open().Read());
    }

    [Fact]
    public void NetZeroInventoryChainIsAmbiguousWithoutEntityProof()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var initialCheckpoint=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        var address=new InventoryAddress("adapter","bag","0");
        var before=new GeneticInventorySlot(address,"before",4);
        var afterFirst=new GeneticInventorySlot(address,"after-first",3);
        var afterSecond=before;
        var journal=Open();

        Assert.Equal(TransactionStatus.Prepared,
            tx.Prepare("tail-a","tail-a-fp",0,_=>true,out var first).Status);
        var firstPlan=new GeneticInventoryPlan("tail-a","adapter",0,
            new[]{new InventorySlotChange(address,before,afterFirst)});
        var firstScope=journal.ForNext(initialCheckpoint);
        Assert.True(firstScope.TryBegin(new(first!,firstPlan)));
        journal.MarkApplying("tail-a");journal.MarkApplied("tail-a");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(first!).Status);
        firstScope.Complete("tail-a");
        var checkpointAfterFirst=session.Capture();

        Assert.Equal(TransactionStatus.Prepared,
            tx.Prepare("tail-b","tail-b-fp",1,_=>true,out var second).Status);
        var secondPlan=new GeneticInventoryPlan("tail-b","adapter",1,
            new[]{new InventorySlotChange(address,afterFirst,afterSecond)});
        var secondScope=journal.ForNext(checkpointAfterFirst);
        Assert.True(secondScope.TryBegin(new(second!,secondPlan)));
        journal.MarkApplying("tail-b");journal.MarkApplied("tail-b");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(second!).Status);
        secondScope.Complete("tail-b");

        var loadedInventory=new GeneticInventorySnapshot("adapter",0,new[]{before});
        var reopened=Open();
        Assert.Equal(HostInventoryEvidence.MixedOrDifferent,
            reopened.InspectInventory(loadedInventory,_=>true));
        Assert.False(reopened.TryConfirmCommit(session.Capture(),loadedInventory,_=>true));
        Assert.Equal(2,reopened.IntentCount);
        for(int boundary=0;boundary<=2;boundary++)
        {
            Assert.True(reopened.TryReadHistoricalCoreBoundary(initialCheckpoint,boundary,out var state));
            Assert.Equal(boundary,state!.Revision);
        }
        Assert.True(reopened.TryReadHistoricalCoreBoundary(checkpointAfterFirst,2,out var latest));
        Assert.Equal(2,latest!.Revision);
        Assert.False(reopened.TryReadHistoricalCoreBoundary(checkpointAfterFirst,0,out _));
        Assert.False(reopened.TryReadHistoricalCoreBoundary(initialCheckpoint,3,out _));
        Assert.False(reopened.TryReadHistoricalCoreBoundary("invalid",1,out _));
        // 单次历史查询只允许读取一个日志视图。
        var countingFiles=new ReadCountingFileSystem();
        var singleRead=new HostJointRecoveryJournal(JournalPath,"save",countingFiles);
        Assert.True(singleRead.TryReadHistoricalCoreBoundary(initialCheckpoint,2,out var isolated));
        Assert.Equal(2,isolated!.Revision);
        Assert.Equal(1,countingFiles.ReadCount);
        Assert.True(reopened.TryOpenHistoricalLifecycle(core,initialCheckpoint,0,
            out var persistedLookup,out var persistedBoundary));
        Assert.True(persistedBoundary);
        Assert.Null(persistedLookup!("missing"));
        Assert.True(reopened.TryOpenHistoricalLifecycle(core,initialCheckpoint,2,
            out var candidateLookup,out persistedBoundary));
        Assert.False(persistedBoundary);
        Assert.Null(candidateLookup!("missing"));
        Assert.False(reopened.TryOpenHistoricalLifecycle(core,initialCheckpoint,3,
            out var invalidLookup,out persistedBoundary));
        Assert.Null(invalidLookup);
        Assert.False(persistedBoundary);

        // 末项候选损坏时不得泄露已成功解码的中间快照。
        var raw=File.ReadAllText(JournalPath);
        var damaged=System.Text.Json.Nodes.JsonNode.Parse(raw)!;
        damaged["Intent"]!["Core"]!["CandidateJson"]="invalid";
        try
        {
            File.WriteAllText(JournalPath,damaged.ToJsonString());
            Assert.False(Open().TryReadHistoricalCoreBoundary(initialCheckpoint,2,out var rejected));
            Assert.Null(rejected);
        }
        finally {File.WriteAllText(JournalPath,raw);}
        var entries=reopened.ReadHistoryEvidence();
        Assert.Equal(new[]{"tail-a","tail-b"},entries.Select(x=>x.TransactionId).ToArray());
        Assert.Equal(new[]{0,1},entries.Select(x=>x.Index).ToArray());
        Assert.Equal(new long[]{0,1},entries.Select(x=>x.ExpectedRevision).ToArray());
        Assert.All(entries,x=>{
            Assert.True(x.CoreCompleted);
            Assert.Equal(InventoryApplyState.Applied,x.ApplyState);
            Assert.Null(x.HarvestMutation);
        });
        var history=Assert.Single(reopened.InspectInventoryHistory(loadedInventory,_=>true)!);
        Assert.Equal(address,history.Address);
        Assert.Equal(new[]{0,2},history.MatchingBoundaries.ToArray());
        Assert.Equal(new[]{1},Assert.Single(reopened.InspectInventoryHistory(
            new GeneticInventorySnapshot("adapter",0,new[]{afterFirst}),_=>true)!).MatchingBoundaries.ToArray());
        Assert.Empty(Assert.Single(reopened.InspectInventoryHistory(
            new GeneticInventorySnapshot("adapter",0,new[]{before with {Quantity=99}}),_=>true)!).MatchingBoundaries);
        Assert.Null(reopened.InspectInventoryHistory(loadedInventory,_=>false));
        Assert.True(reopened.MatchesInventoryAtBoundary(loadedInventory,0,_=>true));
        Assert.False(reopened.MatchesInventoryAtBoundary(loadedInventory,1,_=>true));
        // 缺少实体证明的净零库存链不能获得授权，即使回调声称边界唯一。
        IReadOnlyList<HostCropHistoryBoundaryEvidence> Crops(IReadOnlyList<HostTransactionHistoryEvidence> _)
            =>Array.Empty<HostCropHistoryBoundaryEvidence>();
        Assert.False(reopened.TryAuthorizeJointRollback(core,initialCheckpoint,loadedInventory,
            _=>true,Crops,_=>true,out var authorization));
        Assert.Null(authorization);
        var forged=new HostJointRecoveryJournal.JointRollbackAuthorization("save","fake","fake",0);
        Assert.False(reopened.TryExecuteJointRollback(forged,core,()=>initialCheckpoint,
            ()=>loadedInventory,_=>true,Crops,_=>true,()=>true,out int retained));
        Assert.Equal(0,retained);
        Assert.Equal(raw,File.ReadAllText(JournalPath));
        Assert.False(reopened.TryExecuteJointRollback(forged,core,()=>throw new InvalidOperationException(),
            ()=>throw new InvalidOperationException(),_=>true,Crops,_=>true,()=>false,out retained));
        Assert.Equal(2,reopened.IntentCount);
    }

    [Theory]
    [InlineData("0,2","0,2",(int)HostInventoryHistoryKind.MultipleBoundaries)]
    [InlineData("0,1","1,2",(int)HostInventoryHistoryKind.UniqueBoundary)]
    [InlineData("0","1",(int)HostInventoryHistoryKind.PartialCandidate)]
    [InlineData("0","2",(int)HostInventoryHistoryKind.Mixed)]
    [InlineData("","2",(int)HostInventoryHistoryKind.Unknown)]
    [InlineData("3","2",(int)HostInventoryHistoryKind.Invalid)]
    public void HistoryAnalysisClassifiesEvidence(string first,string second,int expectedValue)
    {
        var expected=(HostInventoryHistoryKind)expectedValue;
        int[] Parse(string value)=>value.Length==0?Array.Empty<int>():
            value.Split(',').Select(int.Parse).ToArray();
        var evidence=new[]{
            new HostInventoryHistoryEvidence(new InventoryAddress("adapter","bag","0"),Parse(first)),
            new HostInventoryHistoryEvidence(new InventoryAddress("adapter","bag","1"),Parse(second))
        };
        var result=HostInventoryHistoryAnalyzer.Analyze(evidence,2);
        Assert.Equal(expected,result.Kind);
        if(expected==HostInventoryHistoryKind.PartialCandidate)
            Assert.Equal(new[]{0},result.PartialTransactionIndices.ToArray());
        if(expected==HostInventoryHistoryKind.UniqueBoundary)
            Assert.Equal(new[]{1},result.CommonBoundaries.ToArray());
    }

    private sealed class ReadCountingFileSystem : IHostRecoveryFileSystem
    {
        internal int ReadCount {get;private set;}
        internal int SnapshotReadCount {get;private set;}
        public bool Exists(string path)=>File.Exists(path);
        public string ReadAllText(string path)
        {
            if(path.Contains(".snapshot-",StringComparison.Ordinal))SnapshotReadCount++;
            else ReadCount++;
            return File.ReadAllText(path);
        }
        public void WriteTemporaryAndFlush(string path,string contents)=>throw new NotSupportedException();
        public void ReplaceTemporary(string path)=>throw new NotSupportedException();
        public void Delete(string path)=>throw new NotSupportedException();
    }

    [Theory]
    [InlineData(0,true,1,(int)HostJointHistoryKind.UniqueBoundary)]
    [InlineData(0,true,2,(int)HostJointHistoryKind.Ambiguous)]
    [InlineData(2,true,1,(int)HostJointHistoryKind.Conflict)]
    [InlineData(0,false,1,(int)HostJointHistoryKind.Unknown)]
    public void JointHistoryRequiresCommonValidatedBoundary(int persisted,bool markers,
        int cropMode,int expectedValue)
    {
        var expected=(HostJointHistoryKind)expectedValue;
        var inventory=new HostInventoryHistoryAnalysis(HostInventoryHistoryKind.MultipleBoundaries,
            new[]{0,1},Array.Empty<int>());
        HostCropHistoryBoundaryEvidence[] crops = {
            new("Farm",4,7,cropMode==1?new[]{1}:new[]{0,1})};
        var result=HostJointHistoryAnalyzer.Analyze(2,persisted,new[]{0,1,2},
            inventory,crops,1,markers);
        Assert.Equal(expected,result.Kind);
        if(expected==HostJointHistoryKind.UniqueBoundary)
            Assert.Equal(new[]{1},result.CommonBoundaries.ToArray());
    }

    [Fact]
    public void JointHistoryRejectsMissingCropAndPartialInventory()
    {
        var inventory=new HostInventoryHistoryAnalysis(HostInventoryHistoryKind.PartialCandidate,
            Array.Empty<int>(),new[]{0});
        HostCropHistoryBoundaryEvidence[] crops = {
            new("Farm",4,7,new[]{0,1})};
        Assert.Equal(HostJointHistoryKind.Invalid,HostJointHistoryAnalyzer.Analyze(
            2,0,new[]{0,1},inventory,crops,2,true).Kind);
        Assert.Equal(HostJointHistoryKind.Conflict,HostJointHistoryAnalyzer.Analyze(
            2,0,new[]{0,1},inventory,crops,1,true).Kind);
    }

    [Theory]
    [InlineData(129)]
    [InlineData(1024)]
    [InlineData(1025)]
    [InlineData(100000)]
    public void AllHistoryAnalyzersAcceptRepresentableBoundariesBeyondFormerQuota(int count)
    {
        Assert.True(HostBoundarySet.ValidIntentCount(count));
        var address=HostPlantSlotAddress.Create("Farm",4,7);
        var inventory=HostInventoryHistoryAnalyzer.Analyze(
            new[]{new HostInventoryHistoryEvidence(address,new[]{count})},count);
        Assert.Equal(HostInventoryHistoryKind.UniqueBoundary,inventory.Kind);
        var observations=new[]{new HostCropHistoryObservation(count-1,false,true)};
        var boundaries=HostCropHistoryAnalyzer.MatchingBoundaries(observations,count);
        Assert.Equal(new[]{count},boundaries!.ToArray());
        var crops=new[]{new HostCropHistoryBoundaryEvidence("Farm",4,7,boundaries)};
        var result=HostJointHistoryAnalyzer.Analyze(count,count,new[]{count},inventory,crops,1,true);
        Assert.Equal(HostJointHistoryKind.UniqueBoundary,result.Kind);
        Assert.Equal(new[]{count},result.CommonBoundaries.ToArray());
        int overflow=int.MaxValue;
        Assert.Equal(HostInventoryHistoryKind.Invalid,HostInventoryHistoryAnalyzer.Analyze(
            new[]{new HostInventoryHistoryEvidence(address,new[]{overflow})},overflow).Kind);
        Assert.Null(HostCropHistoryAnalyzer.MatchingBoundaries(observations,overflow));
    }

    [Fact]
    public void CompactHistoryIntervalsMatchEnumeratedReferenceAndAvoidDensePlotEvidence()
    {
        var random=new Random(71);
        // 与逐边界旧算法比较，确保区间求交与部分应用语义完全一致。
        for(int trial=0;trial<100;trial++)
        {
            int count=random.Next(1,40);
            var evidence=Enumerable.Range(0,random.Next(1,8)).Select(i=>
                new HostInventoryHistoryEvidence(new InventoryAddress("adapter","bag",i.ToString()),
                    Enumerable.Range(0,count+1).Where(_=>random.Next(2)==0).ToArray())).ToArray();
            var result=HostInventoryHistoryAnalyzer.Analyze(evidence,count);
            if(evidence.Any(e=>e.MatchingBoundaries.Count==0))
            {Assert.Equal(HostInventoryHistoryKind.Unknown,result.Kind);continue;}
            var common=Enumerable.Range(0,count+1).Where(b=>evidence.All(e=>e.MatchingBoundaries.Contains(b))).ToArray();
            Assert.Equal(common,result.CommonBoundaries.ToArray());
            if(common.Length>0)
                Assert.Equal(common.Length==1?HostInventoryHistoryKind.UniqueBoundary:HostInventoryHistoryKind.MultipleBoundaries,result.Kind);
            else
            {
                var partial=Enumerable.Range(0,count).Where(b=>
                    evidence.All(e=>e.MatchingBoundaries.Contains(b)||e.MatchingBoundaries.Contains(b+1))&&
                    evidence.Any(e=>e.MatchingBoundaries.Contains(b)&&!e.MatchingBoundaries.Contains(b+1))&&
                    evidence.Any(e=>!e.MatchingBoundaries.Contains(b)&&e.MatchingBoundaries.Contains(b+1))).ToArray();
                Assert.Equal(partial,result.PartialTransactionIndices.ToArray());
                Assert.Equal(partial.Length>0?HostInventoryHistoryKind.PartialCandidate:HostInventoryHistoryKind.Mixed,result.Kind);
            }
        }

        const int large=1000000,plots=4096;
        var crops=Enumerable.Range(0,plots).Select(i=>
        {
            var boundaries=HostCropHistoryAnalyzer.MatchingBoundaries(
                new[]{new HostCropHistoryObservation(i,false,true)},large)!;
            Assert.IsType<HostBoundarySet>(boundaries);
            Assert.Equal(large-i,boundaries.Count);
            Assert.Equal(i+1,boundaries[0]);
            Assert.Equal(large,boundaries[boundaries.Count-1]);
            return new HostCropHistoryBoundaryEvidence("Farm",i,0,boundaries);
        }).ToArray();
        var stock=HostInventoryHistoryAnalyzer.Analyze(new[]{
            new HostInventoryHistoryEvidence(new InventoryAddress("adapter","bag","0"),
                HostBoundarySet.FromRanges(new[]{(0,large)}))},large);
        var combined=HostJointHistoryAnalyzer.Analyze(large,large,
            HostBoundarySet.FromRanges(new[]{(0,large)}),stock,crops,plots,true);
        Assert.Equal(HostJointHistoryKind.UniqueBoundary,combined.Kind);
        Assert.Equal(new[]{large},combined.CommonBoundaries.ToArray());
        // 大范围的部分应用候选也无需创建百万个索引。
        var partialLarge=HostInventoryHistoryAnalyzer.Analyze(new[]{
            new HostInventoryHistoryEvidence(new InventoryAddress("adapter","bag","0"),
                HostBoundarySet.FromRanges(new[]{(0,large-1)})),
            new HostInventoryHistoryEvidence(new InventoryAddress("adapter","bag","1"),
                HostBoundarySet.FromRanges(new[]{(large,large)}))},large);
        Assert.Equal(HostInventoryHistoryKind.PartialCandidate,partialLarge.Kind);
        Assert.Equal(new[]{large-1},partialLarge.PartialTransactionIndices.ToArray());
        Assert.Equal(HostInventoryHistoryKind.Invalid,HostInventoryHistoryAnalyzer.Analyze(new[]{
            new HostInventoryHistoryEvidence(new InventoryAddress("adapter","bag","0"),new[]{1,1})},large).Kind);
    }

    [Fact]
    public void JournalAppendsBeyondFormer1024QuotaAndConfirmsPersistedHistory()
    {
        const int formerLimit=1024;
        var core=new GeneticsCore();
        var initial=core.CreateSave("save").Export(0);
        string initialCheckpoint=TransactionCheckpointCodec.Encode(new(1,initial,Array.Empty<TransactionReceipt>()));
        string initialFingerprint=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(initialCheckpoint)));
        var address=new InventoryAddress("adapter","bag","0");
        JointInventoryIntent Prepare(int index)
        {
            string id="tx"+index;
            var prepared=new PreparedTransaction(id,id,index,CoreSaveCodec.Encode(initial with {Revision=index+1}));
            var before=new GeneticInventorySlot(address,"material",2000-index);
            return new(prepared,new GeneticInventoryPlan(id,"adapter",index,
                new[]{new InventorySlotChange(address,before,before with {Quantity=before.Quantity-1})}));
        }
        // 构造旧上限恰好已满的内联日志；追加与确认仍走真实文件、归档和事务入口。
        var history=Enumerable.Range(0,formerLimit-1).Select(index=>new
        {
            SaveId="save",Intent=Prepare(index),State=InventoryApplyState.Applied,CoreCompleted=true,
            BeforeCheckpointFingerprint=index==0?initialFingerprint:null
        }).ToArray();
        File.WriteAllText(JournalPath,System.Text.Json.JsonSerializer.Serialize(new
        {
            SaveId="save",Intent=Prepare(formerLimit-1),State=InventoryApplyState.Applied,CoreCompleted=true,
            History=history
        }));
        string saved=TransactionCheckpointCodec.Encode(new(1,initial with {Revision=formerLimit},
            Enumerable.Range(0,formerLimit).Select(i=>new TransactionReceipt("tx"+i,"tx"+i,i+1)).ToArray()));
        CoreSaveState? Restore(CoreSaveSnapshot value)
            =>core.TryRestoreSave("save",value,out var restored)?restored:null;
        var session=SaveBoundCheckpoint.Open(initial,saved,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        Assert.Equal(formerLimit,journal.IntentCount);
        Assert.True(journal.CanAppendIntent());
        var next=Prepare(formerLimit);
        var scope=journal.ForNext(saved);
        Assert.True(scope.TryBegin(next));
        Assert.Equal(formerLimit+1,Open().IntentCount);
        journal.MarkApplying(next.Core.Id);journal.MarkApplied(next.Core.Id);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(next.Core).Status);
        scope.Complete(next.Core.Id);
        string final=session.Capture();
        var after=new GeneticInventorySnapshot("adapter",0,
            new[]{new GeneticInventorySlot(address,"material",2000-formerLimit-1)});
        var manifest=System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(JournalPath))!;
        Assert.Equal(formerLimit,manifest["ArchivedHistory"]!["Count"]!.GetValue<int>());
        var reopened=Open();
        Assert.True(reopened.CanAppendIntent());
        Assert.True(reopened.MatchesCheckpoint(final));
        var evidence=reopened.InspectInventoryHistory(after,_=>true);
        Assert.Equal(new[]{formerLimit+1},Assert.Single(evidence!).MatchingBoundaries.ToArray());
        // 从旧存档起点顺序验证完整长链，而非仅测试最终边界或小规模模拟。
        Assert.True(reopened.TryCollectJointHistory(core,initialCheckpoint,after,_=>true,
            out int persisted,out var boundaries,out var inventory));
        Assert.Equal(0,persisted);
        Assert.Equal(formerLimit+2,boundaries.Count);
        Assert.Equal(formerLimit+1,boundaries[boundaries.Count-1]);
        Assert.Equal(new[]{formerLimit+1},inventory!.CommonBoundaries.ToArray());
        Assert.True(reopened.TryConfirmCommit(final,after,_=>true));
        Assert.False(File.Exists(JournalPath));
        Assert.False(File.Exists(JournalPath+".history"));
    }

    [Fact]
    public void CropHistoryGroupsRepeatedPlotsAndRejectsIncompleteEvidence()
    {
        HostTransactionHistoryEvidence Entry(int index,int x)
        {
            string id="tx"+index;
            var proof=new HostPlantingMutationEvidence(id,HostPlantSlotAddress.Create("Farm",x,7),
                "plant"+index,"24",1,null,-1,5);
            return new(index,id,index,InventoryApplyState.Applied,true,null,proof);
        }
        var history=new[]{Entry(0,4),Entry(1,5),Entry(2,4)};
        Assert.Equal(2,HostCropHistoryAnalyzer.CountExpectedPlots(history));
        Assert.Equal(0,HostCropHistoryAnalyzer.CountExpectedPlots(new[]{history[0],history[0]}));
        Assert.Equal(0,HostCropHistoryAnalyzer.CountExpectedPlots(new[]{
            history[0] with { PlantingMutation=null }}));
        HostCropHistoryObservation Inspect(HostTransactionHistoryEvidence item)
            =>new(item.Index,item.Index==2,item.Index!=2);
        var result=HostCropHistoryAnalyzer.CollectBoundaries(history,Inspect);
        Assert.NotNull(result);
        Assert.Equal(2,result!.Count);
        Assert.Contains(result,x=>x.Location=="Farm"&&x.X==4&&x.Y==7&&
            x.MatchingBoundaries.SequenceEqual(new[]{1,2}));
        Assert.Contains(result,x=>x.Location=="Farm"&&x.X==5&&x.Y==7&&
            x.MatchingBoundaries.SequenceEqual(new[]{2,3}));
        Assert.Null(HostCropHistoryAnalyzer.CollectBoundaries(history,
            item=>item.Index==1?null:Inspect(item)));
        Assert.Null(HostCropHistoryAnalyzer.CollectBoundaries(
            new[]{history[0],history[0]},Inspect));
        Assert.Null(HostCropHistoryAnalyzer.CollectBoundaries(history,
            item=>new HostCropHistoryObservation(99,true,true)));
    }

    [Fact]
    public void CommittedJointHistoryRequiresFinalCropInventoryAndMarkerProofBeforeDeletion()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        string initial=session.Capture(),saved=initial;
        var slots=new List<GeneticInventorySlot>();
        for(int i=0;i<2;i++)
        {
            string id="tx"+i,material="plant"+i;
            var crop=HostPlantSlotAddress.Create("Farm",4+i,7);
            var seed=new InventoryAddress(crop.AdapterId,"player:1",i.ToString());
            var before=new GeneticInventorySlot(seed,material,1);
            var after=new GeneticInventorySlot(crop,material,1);
            Assert.Equal(TransactionStatus.Prepared,tx.Prepare(id,id,i,_=>true,out var prepared).Status);
            var intent=new JointInventoryIntent(prepared! with {
                Events=new[]{new GeneticEventDraft("core.planting",material,
                    System.Text.Json.JsonSerializer.Serialize(new {plantObjectId="24"}))}
            },new GeneticInventoryPlan(id,crop.AdapterId,i,new[]{
                new InventorySlotChange(seed,before,null),new InventorySlotChange(crop,null,after)}));
            var scope=journal.ForNext(saved);
            Assert.True(scope.TryBegin(intent));
            journal.MarkApplying(id);
            Assert.True(journal.RecordPlantingMutationEvidence(
                new HostPlantingMutationEvidence(id,crop,material,"24",1,null,-1,5)));
            var actual=HarvestCropMutationMarkerCodec.Capture(false,0,0,
                new[]{new KeyValuePair<string,string>("StardewGenetics.Host/material",
                    MaterialBindingCodec.Encode(new(1,"save",material)))});
            Assert.True(journal.RecordPlantingAfterState(id,new(1,null,-1,6,actual)));
            journal.MarkApplied(id);
            Assert.Equal(TransactionStatus.Committed,tx.Commit(intent.Core).Status);
            scope.Complete(id);
            saved=session.Capture();
            slots.Add(after);
        }
        var inventory=new GeneticInventorySnapshot(slots[0].Address.AdapterId,0,slots.ToArray());
        string persisted=File.ReadAllText(JournalPath);
        // 已提交历史不能写回较早候选，但允许通过回执链读取植株证明及独立查询。
        Assert.False(journal.TryReadHistoricalCoreBoundary(saved,1,out _));
        Assert.True(journal.TryOpenHistoricalEntity(core,saved,0,"tx0",
            out var first,out var intentBefore,out var find));
        Assert.Equal("plant0",first!.PlantingMutation!.PlantMaterialId);
        Assert.Equal("tx0",intentBefore!.Core.Id);
        Assert.NotNull(find);
        Assert.False(journal.TryOpenHistoricalEntity(core,saved,0,"tx1",out _,out _,out _));

        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,item=>new(item.Index,false,true));
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Conflict(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,item=>new(item.Index,item.Index==0,item.Index==1));
        Assert.False(journal.TryConfirmJointCommit(core,initial,inventory,_=>true,Crops,()=>true));
        Assert.False(journal.TryConfirmJointCommit(core,saved,inventory,_=>false,Crops,()=>true));
        Assert.False(journal.TryConfirmJointCommit(core,saved,
            new GeneticInventorySnapshot(inventory.AdapterId,0,new[]{slots[0]}),_=>true,Crops,()=>true));
        Assert.False(journal.TryConfirmJointCommit(core,saved,inventory,_=>true,Conflict,()=>true));
        Assert.False(journal.TryConfirmJointCommit(core,saved,inventory,_=>true,
            history=>Crops(history)!.Take(1).ToArray(),()=>true));
        int markerChecks=0;
        Assert.False(journal.TryConfirmJointCommit(core,saved,inventory,_=>true,
            Crops,()=>++markerChecks==1));
        Assert.Equal(2,markerChecks);
        Assert.Equal(persisted,File.ReadAllText(JournalPath));

        // 在最终证明回调期间替换日志，不能删除替换后的文件。
        markerChecks=0;
        Assert.False(journal.TryConfirmJointCommit(core,saved,inventory,_=>true,Crops,()=>{
            if(++markerChecks==2)
            {
                var changed=System.Text.Json.Nodes.JsonNode.Parse(persisted)!.AsObject();
                changed["CoreCompleted"]=false;
                File.WriteAllText(JournalPath,changed.ToJsonString());
            }
            return true;
        }));
        Assert.NotNull(Open().Read());
        File.WriteAllText(JournalPath,persisted);
        Assert.True(Open().TryConfirmJointCommit(core,saved,inventory,_=>true,Crops,()=>true));
        Assert.False(File.Exists(JournalPath));
        Assert.Equal(saved,session.Capture());
        Assert.False(Open().TryConfirmJointCommit(core,saved,inventory,_=>true,Crops,()=>true));
    }

    [Theory]
    [InlineData("player")]
    [InlineData("chest")]
    [InlineData("shop-tomorrow")]
    [InlineData("shop-today")]
    public void FinalCommittedPlayerRelocationKeepsMaterialIdentityQuantityAndCropAddress(string destination)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        const string adapter="stardew.inventory",player="player:1";
        var old=new InventoryAddress(adapter,player,"0");
        var moved=destination switch
        {
            "chest"=>HostInventoryAddressEvidence.ChestSlot("Farm",8,9,6),
            "player"=>new InventoryAddress(adapter,player,"6"),
            _=>HostInventoryAddressEvidence.StockSlot(destination,"Shop",6)
        };
        var crop=HostPlantSlotAddress.Create("Farm",4,7);
        string initial=session.Capture(),saved=initial;
        void Founder(string material,int quantity,long revision)
        {
            string id="register:"+material;
            var output=new GeneticInventorySlot(old,material,quantity);
            var evt=new GeneticEventDraft("core.material.founder.registered",material,
                System.Text.Json.JsonSerializer.Serialize(new {
                    SpeciesId="pack.plant",Address=old,Quantity=quantity,PhysicalFingerprint="fingerprint"}));
            Assert.Equal(TransactionStatus.Prepared,tx.Prepare(id,id,revision,state=>{
                state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),material,quantity,
                    new GeneticTime("game",revision+1),"created:"+material);
                return true;
            },out var prepared,new[]{evt}).Status);
            var scope=journal.ForNext(saved);
            Assert.True(scope.TryBegin(new(prepared!,new GeneticInventoryPlan(id,adapter,revision,
                new[]{new InventorySlotChange(old,null,output)}))));
            journal.MarkApplying(id);journal.MarkApplied(id);
            Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
            scope.Complete(id);
            saved=session.Capture();
        }
        Founder("seed-a",2,0);
        // seed-a 已移动，旧槽位后来用于另一笔真实登记；严格槽位历史因此不连续。
        Founder("seed-b",1,1);
        string prefix=saved;
        const string plantId="plant";
        var plantEvent=new GeneticEventDraft("core.planting",plantId,
            System.Text.Json.JsonSerializer.Serialize(new {plantObjectId="24"}));
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("planting","planting",2,state=>{
            var time=new GeneticTime("game",3);
            if(!state.Lifecycle.ChangeState("seed-b","core.consumed",time,"consume-b","planting"))return false;
            state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),plantId,1,time,"created-plant");
            return true;
        },out var planting,new[]{plantEvent}).Status);
        var planted=new GeneticInventorySlot(crop,plantId,1);
        var plantingScope=journal.ForNext(saved);
        Assert.True(plantingScope.TryBegin(new(planting!,new GeneticInventoryPlan("planting",adapter,2,
            new[]{new InventorySlotChange(old,new GeneticInventorySlot(old,"seed-b",1),null),
                new InventorySlotChange(crop,null,planted)}))));
        journal.MarkApplying("planting");
        Assert.True(journal.RecordPlantingMutationEvidence(new("planting",crop,plantId,"24",0,null,-1,0)));
        var cropState=HarvestCropMutationMarkerCodec.Capture(false,0,0,
            new[]{new KeyValuePair<string,string>("StardewGenetics.Host/material",
                MaterialBindingCodec.Encode(new(1,"save",plantId)))});
        Assert.True(journal.RecordPlantingAfterState("planting",new(0,null,-1,1,cropState)));
        journal.MarkApplied("planting");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(planting!).Status);
        plantingScope.Complete("planting");
        saved=session.Capture();

        var seed=new GeneticInventorySlot(moved,"seed-a",2);
        GeneticInventorySnapshot View(params GeneticInventorySlot[] slots)=>new(adapter,3,slots);
        bool AddressExists(InventoryAddress address)=>address==moved||address==crop;
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,item=>new(item.Index,false,true),
                allowCommittedFinalEntries:true);
        bool Confirm(GeneticInventorySnapshot view,string checkpoint,Func<InventoryAddress,bool>? exists=null,
            bool markersClear=true,string container=player)
            =>Open().TryConfirmJointCommit(core,checkpoint,view,exists??AddressExists,Crops,
                ()=>markersClear,committedPlayerContainerId:container);
        string raw=File.ReadAllText(JournalPath);
        var actual=View(seed,planted);
        Assert.Null(journal.InspectInventoryHistory(actual,AddressExists));
        Assert.False(journal.TryConfirmJointCommit(core,saved,actual,AddressExists,Crops,()=>true));
        Assert.False(Confirm(actual,initial));
        Assert.False(Confirm(actual,prefix));
        Assert.False(Confirm(actual,saved,markersClear:false));
        Assert.False(Confirm(actual,saved,container:"player:2"));
        Assert.False(Confirm(actual,saved,_=>false));
        Assert.False(Confirm(View(planted),saved));
        Assert.False(Confirm(View(seed with {Quantity=1},planted),saved));
        Assert.False(Confirm(View(seed,seed with {Address=old},planted),saved,_=>true));
        Assert.False(Confirm(View(seed with {Address=new(adapter,"player:2","6")},planted),saved,_=>true));
        Assert.False(Confirm(View(seed with {Address=new(adapter,"chest:1","6")},planted),saved,_=>true));
        Assert.False(Confirm(View(seed,planted with {Address=HostPlantSlotAddress.Create("Farm",5,7)}),saved,_=>true));
        Assert.False(Confirm(View(seed,planted,new GeneticInventorySlot(old,"seed-b",1)),saved,_=>true));
        Assert.Equal(raw,File.ReadAllText(JournalPath));
        Assert.True(Confirm(actual,saved));
        Assert.False(File.Exists(JournalPath));
        Assert.Equal(saved,session.Capture());
    }

    [Theory]
    [InlineData("founders",true)]
    [InlineData("mixed",true)]
    [InlineData("unknown-event",false)]
    [InlineData("wrong-quantity",false)]
    [InlineData("crop-address",false)]
    public void FinalJointConfirmationAllowsOnlyVerifiedCommittedFounderInventoryEntries(string mode,bool confirm)
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        string saved=session.Capture(),initial=saved;
        const string adapter="stardew.inventory";
        var slots=new List<GeneticInventorySlot>();
        for(int i=0;i<2;i++)
        {
            string id="tx"+i,material="material"+i;
            bool planting=mode=="mixed"&&i==1;
            var address=i==0&&mode=="crop-address"
                ?HostPlantSlotAddress.Create("Farm",4,7)
                :new InventoryAddress(adapter,"player:1",i.ToString());
            var crop=HostPlantSlotAddress.Create("Farm",5,7);
            var slot=new GeneticInventorySlot(address,material,1);
            var evt=planting
                ?new GeneticEventDraft("core.planting",material,
                    System.Text.Json.JsonSerializer.Serialize(new {plantObjectId="24"}))
                :new GeneticEventDraft(i==0&&mode=="unknown-event"?"core.unknown":"core.material.founder.registered",
                    material,System.Text.Json.JsonSerializer.Serialize(new {
                        SpeciesId="species",Address=address,Quantity=i==0&&mode=="wrong-quantity"?2:1,
                        PhysicalFingerprint="fingerprint"}));
            var planted=new GeneticInventorySlot(crop,material,1);
            InventorySlotChange[] changes=planting
                ?new[]{new InventorySlotChange(slots[0].Address,slots[0],null),
                    new InventorySlotChange(crop,null,planted)}
                :new[]{new InventorySlotChange(address,null,slot)};
            Assert.Equal(TransactionStatus.Prepared,tx.Prepare(id,id,i,_=>true,out var prepared).Status);
            var intent=new JointInventoryIntent(prepared! with {Events=new[]{evt}},
                new GeneticInventoryPlan(id,adapter,i,changes));
            var scope=journal.ForNext(saved);
            Assert.True(scope.TryBegin(intent));
            journal.MarkApplying(id);
            if(planting)
            {
                Assert.True(journal.RecordPlantingMutationEvidence(
                    new HostPlantingMutationEvidence(id,crop,material,"24",1,null,-1,5)));
                slots.Clear();
                slots.Add(planted);
            }
            else slots.Add(slot);
            journal.MarkApplied(id);
            Assert.Equal(TransactionStatus.Committed,tx.Commit(intent.Core).Status);
            scope.Complete(id);
            saved=session.Capture();
        }
        var history=journal.ReadHistoryEvidence();
        Assert.Equal(confirm,history[0].InventoryOnlyFounder);
        Assert.Equal(mode!="mixed",history[1].InventoryOnlyFounder);
        var inventory=new GeneticInventorySnapshot(adapter,0,slots.ToArray());
        HostCropHistoryObservation Inspect(HostTransactionHistoryEvidence item)
        {
            Assert.NotNull(item.PlantingMutation);
            return new(item.Index,false,true);
        }
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> entries)
            =>HostCropHistoryAnalyzer.CollectBoundaries(entries,Inspect,allowCommittedFinalEntries:true);
        // 部分回滚路径仍不能跳过无 Crop 证明的登记事务。
        Assert.Null(HostCropHistoryAnalyzer.CollectBoundaries(history,Inspect));
        Assert.False(journal.TryAuthorizeJointRollback(core,initial,inventory,_=>true,Crops,_=>true,out _));
        Assert.False(journal.TryConfirmJointCommit(core,saved,inventory,_=>true,Crops,()=>false));
        Assert.False(journal.TryConfirmJointCommit(core,saved,inventory,_=>false,Crops,()=>true));
        Assert.False(journal.TryConfirmJointCommit(core,saved,
            new GeneticInventorySnapshot(adapter,0,Array.Empty<GeneticInventorySlot>()),_=>true,Crops,()=>true));
        if(mode=="mixed")
        {
            Assert.Equal(1,HostCropHistoryAnalyzer.CountExpectedPlots(history,allowCommittedFinalEntries:true));
            Assert.Equal(new[]{2},Assert.Single(Crops(history)!).MatchingBoundaries.ToArray());
            Assert.False(journal.TryConfirmJointCommit(core,saved,inventory,_=>true,
                _=>Array.Empty<HostCropHistoryBoundaryEvidence>(),()=>true));
        }
        Assert.Equal(confirm,journal.TryConfirmJointCommit(core,saved,inventory,_=>true,Crops,()=>true));
        Assert.Equal(!confirm,File.Exists(JournalPath));
    }

    [Theory]
    [InlineData(PlantRemovalReason.Death,false,true)]
    [InlineData(PlantRemovalReason.Destruction,false,true)]
    [InlineData(PlantRemovalReason.ConfirmedMissing,false,false)]
    [InlineData(PlantRemovalReason.Destruction,true,false)]
    public void CommittedRemovalRequiresExactEventPlanTerminalMaterialAndEmptyPlot(
        PlantRemovalReason reason,bool wrongPlan,bool confirm)
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("stardew","24",MaterialRoles.Plant,"pack.plant")));
        var save=core.CreateSave("save");
        const string adapter="stardew.inventory";
        var slots=new List<GeneticInventorySlot>();
        for(int i=0;i<2;i++)
        {
            string material="plant"+i;
            save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),material,1,
                new GeneticTime("game",1),"created"+i);
            slots.Add(new(HostPlantSlotAddress.Create("Farm",4+i,7),material,1));
        }
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(save.Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        var removalService=new PlantRemovalPreparation(session.Store,Restore,core.Bindings);
        string saved=session.Capture();
        for(int i=0;i<2;i++)
        {
            var inventory=new GeneticInventorySnapshot(adapter,i,slots.ToArray());
            var intent=removalService.Prepare("event"+i,"rules",i,inventory,slots[0].Address,
                "stardew","24",reason,new GeneticTime("game",2+i));
            Assert.NotNull(intent);
            if(wrongPlan&&i==0)
            {
                var evt=Assert.Single(intent!.Core.Events!);
                var payload=System.Text.Json.Nodes.JsonNode.Parse(evt.Payload)!.AsObject();
                payload["plan"]!["ExpectedRevision"]=999;
                intent=intent with {Core=intent.Core with {Events=new[]{evt with {Payload=payload.ToJsonString()}}}};
            }
            var scope=journal.ForNext(saved);
            Assert.True(scope.TryBegin(intent!));
            Assert.Null(journal.ReadHistoryEvidence()[i].CommittedRemoval);
            journal.MarkApplying(intent!.Core.Id);journal.MarkApplied(intent.Core.Id);
            Assert.Equal(TransactionStatus.Committed,tx.Commit(intent.Core).Status);
            scope.Complete(intent.Core.Id);
            saved=session.Capture();
            slots.RemoveAt(0);
        }
        var history=journal.ReadHistoryEvidence();
        Assert.Equal(confirm,history[0].CommittedRemoval!=null);
        var terminal=Restore(session.Store.Read())!;
        if(confirm)
        {
            Assert.All(history,item=>{
                Assert.NotNull(item.CommittedRemoval);
                Assert.True(item.CommittedRemoval!.MatchesTerminalMaterial(core.Bindings,terminal.Lifecycle.Find));
                Assert.False(item.CommittedRemoval.MatchesTerminalMaterial(core.Bindings,save.Lifecycle.Find));
            });
        }
        var loaded=new GeneticInventorySnapshot(adapter,2,Array.Empty<GeneticInventorySlot>());
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(
            IReadOnlyList<HostTransactionHistoryEvidence> entries,bool empty)
            =>HostCropHistoryAnalyzer.CollectBoundaries(entries,item=>
                item.CommittedRemoval!.MatchesTerminalMaterial(core.Bindings,terminal.Lifecycle.Find)
                    ?new HostCropHistoryObservation(item.Index,false,empty):null,
                allowCommittedFinalEntries:true);
        Assert.Null(HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null));
        Assert.False(journal.TryConfirmJointCommit(core,saved,loaded,_=>true,e=>Crops(e,false),()=>true));
        Assert.False(journal.TryConfirmJointCommit(core,saved,loaded,_=>true,e=>Crops(e,true),()=>false));
        Assert.Equal(confirm,journal.TryConfirmJointCommit(core,saved,loaded,_=>true,e=>Crops(e,true),()=>true));
        Assert.Equal(!confirm,File.Exists(JournalPath));
    }

    [Fact]
    public void CommittedGroundHarvestConfirmsPickedUpOrExplicitlyOmittedOutput()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("stardew","24",MaterialRoles.Plant,"pack.plant")));
        Assert.True(core.Bindings.Register(new("stardew","(O)24",MaterialRoles.Harvest,"pack.plant")));
        var state=core.CreateSave("save");
        state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"plant",1,
            new GeneticTime("stardew:save",1),"created-plant");
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var restored)?restored:null;
        var session=SaveBoundCheckpoint.Open(state.Export(0),null,Restore);
        var journal=Open();
        const string adapter="stardew.inventory",player="player:1";
        var crop=HostPlantSlotAddress.Create("Farm",4,7);
        var groundAddress=HostGroundSlotAddress.Create("Farm","fruit");
        var initial=new GeneticInventorySnapshot(adapter,0,new[]{new GeneticInventorySlot(crop,"plant",1)});
        var prep=new HarvestPreparation(session.Store,Restore,core.Bindings);
        var time=new GeneticTime("stardew:save",2);
        Assert.Null(prep.Prepare("rules",0,initial,crop,groundAddress,adapter,
            "24","(O)24","fruit",1,1,999,false,time));
        var intent=Assert.IsType<JointInventoryIntent>(prep.Prepare("rules",0,initial,crop,groundAddress,
            "stardew","24","(O)24","fruit",1,1,999,false,time,quality:2));
        var scope=journal.ForNext(session.Capture());
        Assert.True(scope.TryBegin(intent));
        journal.MarkApplying(intent.Core.Id);
        var before=HarvestCropMutationMarkerCodec.Capture(false,0,4,
            new[]{new KeyValuePair<string,string>("StardewGenetics.Host/material",
                MaterialBindingCodec.Encode(new(1,"save","plant")))});
        var marker=new HarvestCropMutationMarker(1,"save",intent.Core.Id,"plant",1,before,
            false,0,4,"prepared");
        Assert.True(journal.RecordHarvestMutationEvidence(intent.Core.Id,
            HarvestCropMutationMarkerCodec.Encode(marker),"Farm",4,7,false));
        journal.MarkApplied(intent.Core.Id);
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(session.Store,Restore).Commit(intent.Core).Status);
        scope.Complete(intent.Core.Id);
        string saved=session.Capture();
        var ground=new GeneticInventorySlot(groundAddress,"fruit",1);
        var live=new GeneticInventorySnapshot(adapter,1,new[]{ground});
        var loaded=live with {Slots=Array.Empty<GeneticInventorySlot>()};
        var picked=live with {Slots=new[]{ground with {Address=new(adapter,player,"6")}}};
        var proof=HostGroundSaveOmissions.Create("save",saved,Restore(session.Store.Read())!,
            new GeneticTime("stardew:save",3),live);
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,item=>new(item.Index,false,true),
                allowCommittedFinalEntries:true);
        bool Confirm(GeneticInventorySnapshot snapshot,HostGroundSaveOmissions? omissions=null,bool fromLoad=false)
            =>Open().TryConfirmJointCommit(core,saved,snapshot,_=>true,Crops,()=>true,
                committedPlayerContainerId:player,clearJournal:false,omissions:omissions,loadedOmissions:fromLoad);
        Assert.True(Confirm(picked));
        Assert.False(Confirm(picked with {Slots=new[]{picked.Slots[0] with {Quantity=2}}}));
        Assert.False(Confirm(loaded));
        Assert.False(Confirm(live));
        Assert.True(Confirm(live,proof));
        Assert.True(Confirm(loaded,proof,true));
        Assert.False(Confirm(picked,proof,true));
        Assert.True(Open().TryConfirmJointCommit(core,saved,picked,_=>true,Crops,()=>true,
            committedPlayerContainerId:player));
        Assert.False(File.Exists(JournalPath));
    }

    [Theory]
    [InlineData("exact",true)]
    [InlineData("missing",false)]
    [InlineData("wrong-quantity",false)]
    [InlineData("uncommitted",false)]
    public void LegacyQuickSaveFounderRecoveryRequiresExactCommittedPhysicalEvidence(string mode,bool expected)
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
        using var original=HostSaveSession.Open(core,"save",null);
        var tx=new CoreTransactions(original.Store,Restore);
        var journal=Open();
        string initial=original.Capture();
        const string adapter="stardew.inventory",player="player:1";
        var address=new InventoryAddress(adapter,player,"0");
        var output=new GeneticInventorySlot(address,"founder",2);
        var evt=new GeneticEventDraft("core.material.founder.registered","founder",
            System.Text.Json.JsonSerializer.Serialize(new {
                SpeciesId="pack.plant",Address=address,Quantity=2,PhysicalFingerprint="fingerprint"}));
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("register","register",0,state=>{
            state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"founder",2,
                new GeneticTime("stardew:save",1),"created-founder");
            return true;
        },out var prepared,new[]{evt}).Status);
        var scope=journal.ForNext(initial);
        Assert.True(scope.TryBegin(new(prepared!,new GeneticInventoryPlan("register",adapter,0,
            new[]{new InventorySlotChange(address,null,output)}))));
        journal.MarkApplying("register");journal.MarkApplied("register");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        if(mode!="uncommitted")scope.Complete("register");
        var inventory=new GeneticInventorySnapshot(adapter,1,mode=="missing"
            ?Array.Empty<GeneticInventorySlot>()
            :new[]{mode=="wrong-quantity"?output with {Quantity=1}:output});
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,allowCommittedFinalEntries:true);
        string raw=File.ReadAllText(JournalPath);
        bool result=journal.TryRestoreCommittedInventoryTail(core,initial,
            candidate=>journal.TryConfirmJointCommit(core,candidate.Capture(),inventory,_=>true,
                Crops,()=>true,committedPlayerContainerId:player,clearJournal:false),out var recovered);
        Assert.Equal(expected,result);
        if(expected)
        {
            Assert.NotNull(recovered);
            Assert.Equal(original.Capture(),recovered!.Capture());
            recovered!.Dispose();
        }
        else Assert.Null(recovered);
        Assert.Equal(raw,File.ReadAllText(JournalPath));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void UnifiedBindingSuffixRecoveryHandlesPlayerChestAndPlantSlots(bool includeWorldSlots)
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
        using var original=HostSaveSession.Open(core,"save",null);
        var tx=new CoreTransactions(original.Store,Restore);
        var journal=Open();
        string initial=original.Capture();
        const string adapter="stardew.inventory";
        byte[] secret=new byte[32];
        string transactionId=HostStableIdentity.Derive(secret,"unified-binding-transaction","save","0");
        var addresses=new List<InventoryAddress>{new(adapter,"player:1","0")};
        if(includeWorldSlots)
        {
            addresses.Add(HostInventoryAddressEvidence.ChestSlot("Farm",10,20,0));
            addresses.Add(HostPlantSlotAddress.Create("Farm",2,3));
        }
        var changes=new List<InventorySlotChange>();
        var events=new List<GeneticEventDraft>();
        var materialIds=new List<string>();
        for(int i=0;i<addresses.Count;i++)
        {
            var address=addresses[i];
            bool plant=HostPlantSlotAddress.TryParse(address,out _,out _,out _);
            string materialId=plant
                ?HostFounderCandidateSelection.DeriveAdoptedPlantIdentity(secret,transactionId,address)
                :"host.founder-material.unified-"+i;
            int quantity=i==0?2:1;
            var slot=new GeneticInventorySlot(address,materialId,quantity);
            changes.Add(new(address,null,slot));
            materialIds.Add(materialId);
            events.Add(new GeneticEventDraft("core.material.founder.registered",materialId,
                System.Text.Json.JsonSerializer.Serialize(new {
                    UnifiedBinding=true,SaveId="save",BindingKind=plant?"plant":"item",SpeciesId="pack.plant",
                    Address=address,Quantity=quantity,PhysicalFingerprint="unified-fingerprint-"+i,
                    QualifiedItemId=plant?"472":"(O)24",Inherited=false,ParentId=(string?)null,Cycle=(long?)null
                })));
        }
        var preparedResult=tx.Prepare(transactionId,"unified-fingerprint",0,state=>{
            for(int i=0;i<materialIds.Count;i++)
                state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),materialIds[i],
                    i==0?2:1,new GeneticTime("stardew:save",1),"unified-created-"+i);
            return true;
        },out var prepared,events.ToArray());
        Assert.Equal(TransactionStatus.Prepared,preparedResult.Status);
        Assert.NotNull(prepared);
        var plan=new GeneticInventoryPlan(transactionId,adapter,0,changes.ToArray());
        var intent=new JointInventoryIntent(prepared!,plan);
        Assert.True(HostJointRecoveryJournal.IsUnifiedBindingInventoryOnly(intent));
        var scope=journal.ForNext(initial);
        Assert.True(scope.TryBegin(intent));
        journal.MarkApplying(transactionId);
        journal.MarkApplied(transactionId);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        scope.Complete(transactionId);
        var evidence=Assert.Single(journal.ReadHistoryEvidence());
        Assert.True(evidence.InventoryOnlyBatch);
        Assert.False(evidence.InventoryOnlyFounder);
        var snapshot=new GeneticInventorySnapshot(adapter,1,changes.Select(change=>change.After!).ToArray());
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,allowCommittedFinalEntries:true);
        HostSaveSession? recovered=null;
        try
        {
            bool result=journal.TryRestoreCommittedInventoryTail(core,initial,session=>
                session.CoreRevision==1&&journal.TryConfirmJointCommit(core,session.Capture(),snapshot,_=>true,
                    Crops,()=>true,committedPlayerContainerId:"player:1",clearJournal:false),out recovered);
            Assert.True(result);
            Assert.NotNull(recovered);
            Assert.Equal(1,recovered!.CoreRevision);
            Assert.NotNull(recovered.Store.Find(transactionId));
            var restored=Restore(recovered.Store.Read());
            Assert.NotNull(restored);
            foreach(string materialId in materialIds)Assert.NotNull(restored!.Lifecycle.Find(materialId));
            Assert.True(File.Exists(JournalPath));
        }
        finally{recovered?.Dispose();}
    }

    [Fact]
    public void FinalConfirmationAllowsOnlyExplicitSavedGroundOmissionOfMovedFounder()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        const string adapter="stardew.inventory",player="player:1";
        var address=new InventoryAddress(adapter,player,"0");
        var output=new GeneticInventorySlot(address,"material",2);
        var evt=new GeneticEventDraft("core.material.founder.registered","material",
            System.Text.Json.JsonSerializer.Serialize(new {
                SpeciesId="pack.plant",Address=address,Quantity=2,PhysicalFingerprint="fingerprint"}));
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("register","register",0,state=>{
            state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"material",2,
                new GeneticTime("stardew:save",1),"created-material");
            return true;
        },out var prepared,new[]{evt}).Status);
        var scope=journal.ForNext(session.Capture());
        Assert.True(scope.TryBegin(new(prepared!,new GeneticInventoryPlan("register",adapter,0,
            new[]{new InventorySlotChange(address,null,output)}))));
        journal.MarkApplying("register");journal.MarkApplied("register");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        scope.Complete("register");
        string saved=session.Capture();
        var ground=output with {Address=HostGroundSlotAddress.Create("Farm","material")};
        var live=new GeneticInventorySnapshot(adapter,1,new[]{ground});
        var loaded=live with {Slots=Array.Empty<GeneticInventorySlot>()};
        var proof=HostGroundSaveOmissions.Create("save",saved,Restore(session.Store.Read())!,
            new GeneticTime("stardew:save",2),live);
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,allowCommittedFinalEntries:true);
        bool Confirm(GeneticInventorySnapshot view,HostGroundSaveOmissions? omissions,bool fromLoad)
            =>Open().TryConfirmJointCommit(core,saved,view,_=>true,Crops,()=>true,
                committedPlayerContainerId:player,clearJournal:false,omissions:omissions,loadedOmissions:fromLoad);
        Assert.False(Confirm(live,null,false));
        Assert.False(Confirm(loaded,null,true));
        Assert.False(Confirm(live,proof,true));
        Assert.False(Confirm(loaded,proof,false));
        Assert.False(Confirm(live,proof with {CheckpointFingerprint="wrong"},false));
        Assert.False(Confirm(loaded with {Slots=new[]{output}},proof,true));
        Assert.True(Confirm(live,proof,false));
        Assert.True(Confirm(loaded,proof,true));
        Assert.True(File.Exists(JournalPath));
        Assert.True(Open().TryConfirmJointCommit(core,saved,loaded,_=>true,Crops,()=>true,
            committedPlayerContainerId:player,omissions:proof,loadedOmissions:true));
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void FinalConfirmationCombinesMovedPlayerMaterialWithProvenGroundDestruction()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("stardew","(O)24",MaterialRoles.Item,"pack.plant")));
        var save=core.CreateSave("save");
        save.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"ground",2,
            new GeneticTime("game",1),"created-ground");
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(save.Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        const string adapter="stardew.inventory",player="player:1";
        var old=new InventoryAddress(adapter,player,"0");
        var moved=new InventoryAddress(adapter,player,"6");
        var groundAddress=HostGroundSlotAddress.Create("Farm","ground");
        var ground=new GeneticInventorySlot(groundAddress,"ground",2);
        string initial=session.Capture();
        var founder=new GeneticInventorySlot(old,"seed",1);
        var evt=new GeneticEventDraft("core.material.founder.registered","seed",
            System.Text.Json.JsonSerializer.Serialize(new {
                SpeciesId="pack.plant",Address=old,Quantity=1,PhysicalFingerprint="fingerprint"}));
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("register","register",0,state=>{
            state.Lifecycle.Track(core.InitialMaterials.Create("pack.plant"),"seed",1,
                new GeneticTime("game",2),"created-seed");
            return true;
        },out var prepared,new[]{evt}).Status);
        var registration=journal.ForNext(initial);
        Assert.True(registration.TryBegin(new(prepared!,new GeneticInventoryPlan("register",adapter,0,
            new[]{new InventorySlotChange(old,null,founder)}))));
        journal.MarkApplying("register");journal.MarkApplied("register");
        Assert.Equal(TransactionStatus.Committed,tx.Commit(prepared!).Status);
        registration.Complete("register");

        var seed=founder with {Address=moved};
        var baseline=new GeneticInventorySnapshot(adapter,1,new[]{seed,ground});
        var intent=Assert.IsType<JointInventoryIntent>(new MaterialDestructionPreparation(
            session.Store,Restore,core.Bindings).Prepare("rules",1,baseline,groundAddress,
                "stardew","(O)24","ground-expired",new GeneticTime("game",3)));
        var removal=journal.ForNext(session.Capture());
        Assert.True(removal.TryBegin(intent));
        Assert.Null(journal.ReadHistoryEvidence()[1].GroundRemoval);
        journal.MarkApplying(intent.Core.Id);journal.MarkApplied(intent.Core.Id);
        Assert.Equal(TransactionStatus.Committed,tx.Commit(intent.Core).Status);
        removal.Complete(intent.Core.Id);
        string saved=session.Capture();
        var terminal=Restore(session.Store.Read())!;
        Assert.True(journal.ReadHistoryEvidence()[1].GroundRemoval!
            .MatchesTerminalMaterial(core.Bindings,terminal.Lifecycle.Find));
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,allowCommittedFinalEntries:true);
        bool Exists(InventoryAddress address)=>address==moved||address==groundAddress;
        var loaded=new GeneticInventorySnapshot(adapter,2,new[]{seed});
        bool Confirm(GeneticInventorySnapshot view,Func<InventoryAddress,bool> exists)
            =>Open().TryConfirmJointCommit(core,saved,view,exists,Crops,()=>true,
                committedPlayerContainerId:player,clearJournal:false);
        Assert.False(Confirm(loaded,address=>address==moved));
        Assert.False(Confirm(loaded with {Slots=new[]{seed,ground}},Exists));
        Assert.False(Confirm(loaded with {Slots=new[]{seed with {Quantity=2}}},Exists));
        Assert.False(Confirm(loaded with {Slots=Array.Empty<GeneticInventorySlot>()},Exists));
        Assert.True(Confirm(loaded,Exists));
        Assert.True(File.Exists(JournalPath));
        Assert.True(Open().TryConfirmJointCommit(core,saved,loaded,Exists,Crops,()=>true,
            committedPlayerContainerId:player));
        Assert.False(File.Exists(JournalPath));
    }

    [Fact]
    public void JointRollbackRequiresFreshInventoryAndTruncatesOnlyProvenSuffix()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        string saved=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,_=>true,out var prepared).Status);
        var crop=HostPlantSlotAddress.Create("Farm",4,7);
        var seed=new InventoryAddress(crop.AdapterId,"player:1","0");
        var before=new GeneticInventorySlot(seed,"plant",1);
        var intent=new JointInventoryIntent(prepared! with {
            Events=new[]{new GeneticEventDraft("core.planting","plant",
                System.Text.Json.JsonSerializer.Serialize(new {plantObjectId="24"}))}
        },new GeneticInventoryPlan("tx",crop.AdapterId,0,new[]{
            new InventorySlotChange(seed,before,null),
            new InventorySlotChange(crop,null,new GeneticInventorySlot(crop,"plant",1))}));
        var journal=Open();
        Assert.True(journal.ForNext(saved).TryBegin(intent));
        journal.MarkApplying("tx");
        Assert.True(journal.RecordPlantingMutationEvidence(
            new HostPlantingMutationEvidence("tx",crop,"plant","24",1,null,-1,5)));
        var inventory=new GeneticInventorySnapshot(crop.AdapterId,0,new[]{before});
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,item=>new(item.Index,true,false));
        Assert.True(journal.TryAuthorizeJointRollback(core,saved,inventory,_=>true,Crops,_=>true,
            out var authorization));
        Assert.NotNull(authorization);
        string raw=File.ReadAllText(JournalPath);
        var changed=new GeneticInventorySnapshot(crop.AdapterId,0,new[]{
            before with {Quantity=2}});
        Assert.False(journal.TryExecuteJointRollback(authorization!,core,()=>saved,
            ()=>changed,_=>true,Crops,_=>true,()=>true,out _));
        Assert.Equal(raw,File.ReadAllText(JournalPath));
        Assert.False(journal.TryExecuteJointRollback(authorization! with {JournalFingerprint="stale"},
            core,()=>saved,()=>inventory,_=>true,Crops,_=>true,()=>true,out _));
        Assert.Equal(raw,File.ReadAllText(JournalPath));
        var failing=new HostJointRecoveryJournal(JournalPath,"save",new ReadCountingFileSystem());
        Assert.Throws<NotSupportedException>(()=>failing.TryExecuteJointRollback(
            authorization!,core,()=>saved,()=>inventory,_=>true,Crops,_=>true,()=>true,out _));
        Assert.Equal(raw,File.ReadAllText(JournalPath));
        Assert.True(journal.TryExecuteJointRollback(authorization!,core,()=>saved,
            ()=>inventory,_=>true,Crops,_=>true,()=>true,out int retained));
        Assert.Equal(0,retained);
        Assert.False(File.Exists(JournalPath));
        Assert.Equal(saved,session.Capture());
    }

    [Fact]
    public void JointRollbackRetainsPersistedPrefixAndRejectsReplacementFailure()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        var tx=new CoreTransactions(session.Store,Restore);
        var journal=Open();
        var slots=new List<GeneticInventorySlot>();
        string saved=session.Capture();
        for(int i=0;i<2;i++)
        {
            string id="tx"+i,material="plant"+i;
            var crop=HostPlantSlotAddress.Create("Farm",4+i,7);
            var seed=new InventoryAddress(crop.AdapterId,"player:1",i.ToString());
            var before=new GeneticInventorySlot(seed,material,1);
            var after=new GeneticInventorySlot(crop,material,1);
            Assert.Equal(TransactionStatus.Prepared,tx.Prepare(id,id,i,_=>true,out var prepared).Status);
            var intent=new JointInventoryIntent(prepared! with {
                Events=new[]{new GeneticEventDraft("core.planting",material,
                    System.Text.Json.JsonSerializer.Serialize(new {plantObjectId="24"}))}
            },new GeneticInventoryPlan(id,crop.AdapterId,i,new[]{
                new InventorySlotChange(seed,before,null),new InventorySlotChange(crop,null,after)}));
            var scope=journal.ForNext(saved);
            Assert.True(scope.TryBegin(intent));
            journal.MarkApplying(id);
            Assert.True(journal.RecordPlantingMutationEvidence(
                new HostPlantingMutationEvidence(id,crop,material,"24",1,null,-1,5)));
            if(i==0)
            {
                journal.MarkApplied(id);
                Assert.Equal(TransactionStatus.Committed,tx.Commit(intent.Core).Status);
                scope.Complete(id);
                saved=session.Capture();
                slots.Add(after);
            }
            else slots.Add(before);
        }
        var inventory=new GeneticInventorySnapshot(slots[0].Address.AdapterId,0,slots.ToArray());
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,item=>new(item.Index,item.Index==1,item.Index==0));
        Assert.True(journal.TryAuthorizeJointRollback(core,saved,inventory,_=>true,Crops,_=>true,out var authorization));
        Assert.Equal(1,authorization!.Boundary);
        string raw=File.ReadAllText(JournalPath);
        var failing=new HostJointRecoveryJournal(JournalPath,"save",new ReplaceFailingFileSystem());
        Assert.Throws<NotSupportedException>(()=>failing.TryExecuteJointRollback(authorization,
            core,()=>saved,()=>inventory,_=>true,Crops,_=>true,()=>true,out _));
        Assert.Equal(raw,File.ReadAllText(JournalPath));
        Assert.True(journal.TryExecuteJointRollback(authorization,core,()=>saved,()=>inventory,
            _=>true,Crops,_=>true,()=>true,out int retained));
        Assert.Equal(1,retained);
        Assert.Equal("tx0",Assert.Single(Open().ReadHistoryEvidence()).TransactionId);
        Assert.Equal(saved,session.Capture());
        Assert.False(Open().TryConfirmJointCommit(core,saved,inventory,_=>true,Crops,()=>false));
        Assert.True(Open().TryConfirmJointCommit(core,saved,inventory,_=>true,Crops,()=>true));
        Assert.False(File.Exists(JournalPath));
    }

    private sealed class ReplaceFailingFileSystem : IHostRecoveryFileSystem
    {
        public bool Exists(string path)=>File.Exists(path);
        public string ReadAllText(string path)=>File.ReadAllText(path);
        public void WriteTemporaryAndFlush(string path,string contents)
            =>File.WriteAllText(path+".test-temp",contents);
        public void ReplaceTemporary(string path)=>throw new NotSupportedException();
        public void Delete(string path)=>throw new NotSupportedException();
    }

    public void Dispose()=>Directory.Delete(directory,true);

    [Theory]
    [InlineData(1,true,1,true)]
    [InlineData(0,true,1,false)]
    [InlineData(1,false,1,false)]
    [InlineData(1,true,0,false)]
    public void PartialCandidateRequiresPersistedBoundaryAndCompleteCropEvidence(
        int persisted,bool markers,int cropBoundary,bool accepted)
    {
        var inventory=new HostInventoryHistoryAnalysis(HostInventoryHistoryKind.PartialCandidate,
            Array.Empty<int>(),new[]{1});
        HostCropHistoryBoundaryEvidence[] crops = {
            new("Farm",4,7,new[]{cropBoundary})};
        var evidence=new HostTransactionHistoryEvidence(1,"tx1",1,
            InventoryApplyState.Unknown,false,
            new HostHarvestMutationEvidence("tx1","marker","Farm",4,7,true),null);
        var candidate=HostJointHistoryAnalyzer.FindPartialCandidate(
            3,persisted,new[]{0,1,2,3},inventory,crops,1,evidence,markers);
        Assert.Equal(accepted?(int?)1:null,candidate);
    }

    [Fact]
    public void PartialCandidateAllowsOnlyItsOwnCropToAdvancePastPersistedBoundary()
    {
        var inventory=new HostInventoryHistoryAnalysis(HostInventoryHistoryKind.PartialCandidate,
            Array.Empty<int>(),new[]{1});
        var coreBoundaries=new[]{0,1,2,3};
        var evidence=new HostTransactionHistoryEvidence(1,"tx1",1,
            InventoryApplyState.Unknown,false,
            new HostHarvestMutationEvidence("tx1","marker","Farm",4,7,true),null);
        HostCropHistoryBoundaryEvidence[] candidateAndUntouched = {
            new("Farm",4,7,new[]{2}),new("Farm",5,7,new[]{1})};
        HostCropHistoryBoundaryEvidence[] unrelatedAdvanced = {
            new("Farm",4,7,new[]{1}),new("Farm",5,7,new[]{2})};
        HostCropHistoryBoundaryEvidence[] allAtBoundary = {
            new("Farm",4,7,new[]{1,2}),new("Farm",5,7,new[]{1})};

        Assert.Equal(1,HostJointHistoryAnalyzer.FindPartialCandidate(
            3,1,coreBoundaries,inventory,candidateAndUntouched,2,evidence,true));
        Assert.Null(HostJointHistoryAnalyzer.FindPartialCandidate(
            3,1,coreBoundaries,inventory,unrelatedAdvanced,2,evidence,true));
        Assert.Equal(1,HostJointHistoryAnalyzer.FindPartialCandidate(
            3,1,coreBoundaries,inventory,allAtBoundary,2,evidence,true));

        // 跨加载重试：库存已全部恢复到持久化边界，但候选 Crop 仍处于事务后态。
        var restoredInventory=new HostInventoryHistoryAnalysis(
            HostInventoryHistoryKind.UniqueBoundary,new[]{1},Array.Empty<int>());
        HostCropHistoryBoundaryEvidence[] cropStillApplied = {
            new("Farm",4,7,new[]{2}),new("Farm",5,7,new[]{1})};
        Assert.Equal(1,HostJointHistoryAnalyzer.FindPartialCandidate(
            3,1,coreBoundaries,restoredInventory,cropStillApplied,2,evidence,true));
        Assert.Null(HostJointHistoryAnalyzer.FindPartialCandidate(
            3,1,coreBoundaries,restoredInventory,unrelatedAdvanced,2,evidence,true));
        Assert.Null(HostJointHistoryAnalyzer.FindPartialCandidate(
            3,1,coreBoundaries,restoredInventory,cropStillApplied,2,
            evidence with {ApplyState=InventoryApplyState.Applied},true));
        Assert.Null(HostJointHistoryAnalyzer.FindPartialCandidate(
            3,1,coreBoundaries,restoredInventory,cropStillApplied,2,
            evidence with {CoreCompleted=true},true));
    }

    [Fact]
    public void PartialInventoryRollbackOnlyReversesAppliedSlots()
    {
        var a=new InventoryAddress("adapter","bag","0");
        var b=new InventoryAddress("adapter","bag","1");
        var input=new GeneticInventorySlot(a,"input",2);
        var remaining=new GeneticInventorySlot(a,"input",1);
        var output=new GeneticInventorySlot(b,"output",1);
        var plan=new GeneticInventoryPlan("tx","adapter",0,new[]{
            new InventorySlotChange(a,input,remaining),
            new InventorySlotChange(b,null,output)});
        var snapshot=new GeneticInventorySnapshot("adapter",0,new[]{remaining});
        var rollback=HostJointHistoryAnalyzer.PlanPartialInventoryRollback(plan,snapshot,_=>true);
        Assert.NotNull(rollback);
        Assert.Equal(new InventorySlotChange(a,remaining,input),Assert.Single(rollback!));
        Assert.Null(HostJointHistoryAnalyzer.PlanPartialInventoryRollback(plan,snapshot,x=>x!=b));
        Assert.Null(HostJointHistoryAnalyzer.PlanPartialInventoryRollback(plan,
            new GeneticInventorySnapshot("adapter",0,new[]{remaining,output}),_=>true));
        Assert.Null(HostJointHistoryAnalyzer.PlanPartialInventoryRollback(plan,
            new GeneticInventorySnapshot("adapter",0,new[]{new GeneticInventorySlot(a,"other",1)}),_=>true));
    }

    [Fact]
    public void CandidateCompensationResumesAfterInventoryIsRestoredButCropRollbackWasInterrupted()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        string saved=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,_=>true,out var prepared).Status);

        var crop=HostPlantSlotAddress.Create("Farm",4,7);
        var seed=new InventoryAddress(crop.AdapterId,"player:1","0");
        var before=new GeneticInventorySlot(seed,"plant",1);
        var planted=new GeneticInventorySlot(crop,"plant",1);
        var intent=new JointInventoryIntent(prepared! with {
            Events=new[]{new GeneticEventDraft("core.planting","plant",
                System.Text.Json.JsonSerializer.Serialize(new {plantObjectId="24"}))}
        },new GeneticInventoryPlan("tx",crop.AdapterId,0,new[]{
            new InventorySlotChange(seed,before,null),
            new InventorySlotChange(crop,null,planted)}));

        var journal=Open();
        Assert.True(journal.ForNext(saved).TryBegin(intent));
        journal.MarkApplying("tx");
        Assert.True(journal.RecordPlantingMutationEvidence(
            new HostPlantingMutationEvidence("tx",crop,"plant","24",1,null,-1,5)));
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(
            IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,item=>new(item.Index,true,false));
        var partialInventory=new GeneticInventorySnapshot(crop.AdapterId,0,Array.Empty<GeneticInventorySlot>());
        Assert.True(journal.TryIdentifyPartialRollback(core,saved,partialInventory,_=>true,
            Crops,_=>true,out var candidate));
        Assert.NotNull(candidate);

        var physicalInventory=new Dictionary<InventoryAddress,GeneticInventorySlot>();
        bool cropStillPlanted=true;
        bool interruptCropRollback=true;
        bool quarantined=false;
        HostJointCompensationBatch.Step? InventoryStep(InventorySlotChange change)
            =>HostJointCompensationBatch.CreateInventoryStep(change,
                address=>physicalInventory.GetValueOrDefault(address),
                (address,value)=>{
                    if(value==null)physicalInventory.Remove(address);
                    else physicalInventory[address]=value;
                    return true;
                },_=>true);
        HostJointCompensationBatch.Step? InterruptedCropStep(HostTransactionHistoryEvidence _)
            =>new(()=>cropStillPlanted,()=>{
                if(interruptCropRollback){interruptCropRollback=false;return false;}
                cropStillPlanted=false;
                return true;
            });

        Assert.False(journal.TryExecuteCandidateCompensation(candidate!,()=>saved,
            partialInventory,_=>true,InventoryStep,InterruptedCropStep,()=>true,
            ()=>physicalInventory.GetValueOrDefault(seed)==before&&!cropStillPlanted,
            ()=>quarantined=true));
        Assert.True(quarantined);
        Assert.Equal(before,physicalInventory.GetValueOrDefault(seed));
        Assert.True(cropStillPlanted);

        // 重新加载后，库存已完全处于前态；计划必须返回空库存步骤，继续补偿 Crop。
        quarantined=false;
        int inventorySteps=0;
        var restoredInventory=new GeneticInventorySnapshot(crop.AdapterId,0,new[]{before});
        Assert.True(journal.TryExecuteCandidateCompensation(candidate!,()=>saved,
            restoredInventory,_=>true,change=>{
                inventorySteps++;
                return InventoryStep(change);
            },evidence=>new(()=>true,()=>{
                cropStillPlanted=false;
                return true;
            }),()=>true,
            ()=>physicalInventory.GetValueOrDefault(seed)==before&&!cropStillPlanted,
            ()=>quarantined=true));
        Assert.Equal(0,inventorySteps);
        Assert.False(cropStillPlanted);
        Assert.False(quarantined);

        // 重复执行同一恢复候选必须成为无副作用的确认，而不是再次改写库存或 Crop。
        int repeatedInventorySteps=0,repeatedCropWrites=0;
        Assert.True(journal.TryExecuteCandidateCompensation(candidate!,()=>saved,
            restoredInventory,_=>true,change=>{
                repeatedInventorySteps++;
                return InventoryStep(change);
            },_=>new(()=>true,()=>{
                repeatedCropWrites++;
                return !cropStillPlanted;
            }),()=>true,
            ()=>physicalInventory.GetValueOrDefault(seed)==before&&!cropStillPlanted,
            ()=>quarantined=true));
        Assert.Equal(0,repeatedInventorySteps);
        Assert.Equal(1,repeatedCropWrites);
        Assert.False(quarantined);
    }

    [Fact]
    public void PlantingRollbackRejectsUnprovenCropAndLeavesBeforeStateUntouched()
    {
        var proof=new HostPlantingMutationEvidence("tx",HostPlantSlotAddress.Create("Farm",4,7),
            "plant","24",1,null,-1,5);
        Assert.True(HostJointHistoryAnalyzer.TryPlanPlantingRollback(proof,
            HostPlantingEntityState.Before,out var remove));
        Assert.False(remove);
        foreach(var state in new[]{HostPlantingEntityState.Unknown,
            HostPlantingEntityState.UnboundCandidate,HostPlantingEntityState.BoundCandidate,
            HostPlantingEntityState.AfterSnapshotMatches})
        {
            Assert.False(HostJointHistoryAnalyzer.TryPlanPlantingRollback(proof,state,out remove));
            Assert.False(remove);
        }
    }

    [Fact]
    public void RegrowingRollbackPlanRequiresExactMarkerAndNeverRecreatesRemovedCrop()
    {
        var data=new Dictionary<string,string>{{"other","value"}};
        var before=HarvestCropMutationMarkerCodec.Capture(false,0,3,data);
        var marker=new HarvestCropMutationMarker(1,"save","core.harvest:tx","plant",4,before,true,7,3,"applied");
        var raw=HarvestCropMutationMarkerCodec.Encode(marker);
        var proof=new HostHarvestMutationEvidence("core.harvest:tx",raw,"Farm",4,7,true);
        var actual=HarvestCropMutationMarkerCodec.Capture(true,7,3,data);
        var marked=new Dictionary<string,string>(data){{HarvestCropMutationMarkerCodec.Key,raw}};
        var target=HarvestCropMutationRecovery.PlanRegrowingRollback(proof,"save","plant",4,actual,marked);
        Assert.NotNull(target);
        Assert.Equal(before.DayOfCurrentPhase,target!.DayOfCurrentPhase);
        Assert.Equal(before.ModData.ToArray(),target.ModData.ToArray());
        Assert.Null(HarvestCropMutationRecovery.PlanRegrowingRollback(proof with {Regrows=false},"save","plant",4,actual,marked));
        Assert.Null(HarvestCropMutationRecovery.PlanRegrowingRollback(proof,"save","plant",5,actual,marked));
        Assert.Null(HarvestCropMutationRecovery.PlanRegrowingRollback(proof,"save","plant",4,actual,data));
    }

    [Theory]
    [InlineData(false,true,true,0,false)]
    [InlineData(true,false,true,1,true)]
    [InlineData(true,true,false,2,true)]
    [InlineData(true,true,true,2,false)]
    public void JointCompensationRequiresAuthorizationAndFinalProof(bool authorized,
        bool firstSucceeds,bool finalProof,int expectedWrites,bool expectedQuarantine)
    {
        int writes=0;
        bool quarantined=false;
        var steps=new[]{
            new HostJointCompensationBatch.Step(()=>true,()=>{writes++;return firstSucceeds;}),
            new HostJointCompensationBatch.Step(()=>true,()=>{writes++;return true;})};
        Assert.Equal(authorized&&firstSucceeds&&finalProof,
            HostJointCompensationBatch.Apply(steps,()=>authorized,()=>finalProof,()=>quarantined=true));
        Assert.Equal(expectedWrites,writes);
        Assert.Equal(expectedQuarantine,quarantined);
    }

    [Fact]
    public void JointCompensationStopsWhenAuthorizationChangesAfterFirstWrite()
    {
        bool authorized=true;
        int writes=0,quarantines=0;
        var steps=new[]{
            new HostJointCompensationBatch.Step(()=>true,()=>{writes++;authorized=false;return true;}),
            new HostJointCompensationBatch.Step(()=>true,()=>{writes++;return true;})};
        Assert.False(HostJointCompensationBatch.Apply(steps,()=>authorized,()=>true,()=>quarantines++));
        Assert.Equal(1,writes);
        Assert.Equal(1,quarantines);
    }

    [Fact]
    public void JointCompensationFreezesActionCollectionAndQuarantinesThrownWrite()
    {
        int writes=0,quarantines=0;
        var steps=new List<HostJointCompensationBatch.Step>();
        steps.Add(new(()=>true,()=>{writes++;steps.Clear();return true;}));
        steps.Add(new(()=>true,()=>{writes++;throw new InvalidOperationException("injected");}));
        Assert.Throws<InvalidOperationException>(()=>HostJointCompensationBatch.Apply(
            steps,()=>true,()=>true,()=>quarantines++));
        Assert.Equal(2,writes);
        Assert.Equal(1,quarantines);
    }

    [Theory]
    [InlineData("success",2,false)]
    [InlineData("checkpoint",1,true)]
    [InlineData("journal",1,true)]
    [InlineData("physical",1,true)]
    [InlineData("final",2,true)]
    public void PartialCompensationRechecksIdentityAndRetainsEvidence(
        string failure,int expectedWrites,bool expectedQuarantine)
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        string saved=session.Capture();
        string current=saved;
        var tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,_=>true,out var prepared).Status);
        var crop=HostPlantSlotAddress.Create("Farm",4,7);
        var seed=new InventoryAddress(crop.AdapterId,"player:1","0");
        var before=new GeneticInventorySlot(seed,"plant",1);
        var intent=new JointInventoryIntent(prepared! with {
            Events=new[]{new GeneticEventDraft("core.planting","plant",
                System.Text.Json.JsonSerializer.Serialize(new {plantObjectId="24"}))}
        },new GeneticInventoryPlan("tx",crop.AdapterId,0,new[]{
            new InventorySlotChange(seed,before,null),
            new InventorySlotChange(crop,null,new GeneticInventorySlot(crop,"plant",1))}));
        var journal=Open();
        Assert.True(journal.ForNext(saved).TryBegin(intent));
        journal.MarkApplying("tx");
        Assert.True(journal.RecordPlantingMutationEvidence(
            new HostPlantingMutationEvidence("tx",crop,"plant","24",1,null,-1,5)));
        var inventory=new GeneticInventorySnapshot(crop.AdapterId,0,Array.Empty<GeneticInventorySlot>());
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,item=>new(item.Index,true,false));
        Assert.True(journal.TryIdentifyPartialRollback(core,saved,inventory,_=>true,Crops,_=>true,
            out var candidate));
        Assert.NotNull(candidate);
        Assert.True(journal.MatchesPartialRollbackIdentity(candidate!,saved));
        string raw=File.ReadAllText(JournalPath);
        int writes=0;
        bool quarantined=false,physical=true;
        var steps=new[]{
            new HostJointCompensationBatch.Step(()=>true,()=>{
                writes++;
                if(failure=="checkpoint")current=saved+" ";
                if(failure=="journal")File.WriteAllText(JournalPath,"invalid");
                if(failure=="physical")physical=false;
                return true;
            }),
            new HostJointCompensationBatch.Step(()=>true,()=>{writes++;return true;})};
        bool Execute()=>journal.TryExecutePartialCompensation(candidate!,
            ()=>current,steps,()=>physical,()=>failure!="final",()=>quarantined=true);
        // 损坏日志必须隔离并传播解析异常，而非将异常伪装成普通授权拒绝。
        if(failure=="journal")
        {
            Assert.Throws<System.Text.Json.JsonException>(()=>{Execute();});
            Assert.Throws<InvalidOperationException>(()=>{journal.MatchesPartialRollbackIdentity(candidate!,saved);});
        }
        else Assert.Equal(failure=="success",Execute());
        Assert.Equal(expectedWrites,writes);
        Assert.Equal(expectedQuarantine,quarantined);
        Assert.Equal(failure=="journal"?"invalid":raw,File.ReadAllText(JournalPath));
        Assert.Equal(saved,session.Capture());
    }

    [Fact]
    public void CandidateInventoryRollbackUsesOriginalIntentAndRejectsStaleEvidence()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        string saved=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,_=>true,out var prepared).Status);
        var crop=HostPlantSlotAddress.Create("Farm",4,7);
        var seed=new InventoryAddress(crop.AdapterId,"player:1","0");
        var before=new GeneticInventorySlot(seed,"plant",1);
        var intent=new JointInventoryIntent(prepared! with {
            Events=new[]{new GeneticEventDraft("core.planting","plant",
                System.Text.Json.JsonSerializer.Serialize(new {plantObjectId="24"}))}
        },new GeneticInventoryPlan("tx",crop.AdapterId,0,new[]{
            new InventorySlotChange(seed,before,null),
            new InventorySlotChange(crop,null,new GeneticInventorySlot(crop,"plant",1))}));
        var journal=Open();
        Assert.True(journal.ForNext(saved).TryBegin(intent));
        journal.MarkApplying("tx");
        Assert.True(journal.RecordPlantingMutationEvidence(
            new HostPlantingMutationEvidence("tx",crop,"plant","24",1,null,-1,5)));
        var inventory=new GeneticInventorySnapshot(crop.AdapterId,0,Array.Empty<GeneticInventorySlot>());
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,item=>new(item.Index,true,false));
        Assert.True(journal.TryIdentifyPartialRollback(core,saved,inventory,_=>true,Crops,_=>true,
            out var candidate));
        Assert.NotNull(candidate);
        Assert.True(journal.MatchesPartialRollbackIdentity(candidate!,saved));
        var changes=journal.PlanCandidateInventoryRollback(candidate!,saved,inventory,_=>true);
        Assert.NotNull(changes);
        Assert.Equal(new InventorySlotChange(seed,null,before),Assert.Single(changes!));
        Assert.Null(journal.PlanCandidateInventoryRollback(candidate! with {TransactionId="other"},
            saved,inventory,_=>true));
        Assert.Null(journal.PlanCandidateInventoryRollback(candidate!,saved,inventory,_=>false));
        Assert.Null(journal.PlanCandidateInventoryRollback(candidate!,saved,inventory,_=>{
            File.Delete(JournalPath);
            return true;
        }));
        Assert.Equal(saved,session.Capture());
    }

    [Fact]
    public void JointHistoryRejectsJournalRemovedDuringFinalMarkerValidation()
    {
        var core=new GeneticsCore();
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)
            =>core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var session=SaveBoundCheckpoint.Open(core.CreateSave("save").Export(0),null,Restore);
        string saved=session.Capture();
        var tx=new CoreTransactions(session.Store,Restore);
        Assert.Equal(TransactionStatus.Prepared,tx.Prepare("tx","fp",0,_=>true,out var prepared).Status);
        var crop=HostPlantSlotAddress.Create("Farm",4,7);
        var seed=new InventoryAddress(crop.AdapterId,"player:1","0");
        var before=new GeneticInventorySlot(seed,"plant",1);
        var intent=new JointInventoryIntent(prepared! with {
            Events=new[]{new GeneticEventDraft("core.planting","plant",
                System.Text.Json.JsonSerializer.Serialize(new {plantObjectId="24"}))}
        },new GeneticInventoryPlan("tx",crop.AdapterId,0,new[]{
            new InventorySlotChange(seed,before,null),
            new InventorySlotChange(crop,null,new GeneticInventorySlot(crop,"plant",1))}));
        var journal=Open();
        Assert.True(journal.ForNext(saved).TryBegin(intent));
        journal.MarkApplying("tx");
        Assert.True(journal.RecordPlantingMutationEvidence(
            new HostPlantingMutationEvidence("tx",crop,"plant","24",1,null,-1,5)));
        var inventory=new GeneticInventorySnapshot(crop.AdapterId,0,Array.Empty<GeneticInventorySlot>());
        IReadOnlyList<HostCropHistoryBoundaryEvidence>? Crops(IReadOnlyList<HostTransactionHistoryEvidence> history)
            =>HostCropHistoryAnalyzer.CollectBoundaries(history,item=>new(item.Index,true,false));
        int checks=0;
        var result=journal.AnalyzeJointHistory(core,saved,inventory,_=>true,Crops,_=>{
            if(++checks==2)File.Delete(JournalPath);
            return true;
        });
        Assert.Equal(2,checks);
        Assert.Equal(HostJointHistoryKind.Unknown,result.Kind);
        Assert.False(File.Exists(JournalPath));
        Assert.Equal(saved,session.Capture());
    }

    [Fact]
    public void PartialCompensationRejectsMissingJournalBeforeWriting()
    {
        var journal=Open();
        var candidate=new HostJointRecoveryJournal.PartialRollbackCandidate(
            "save","checkpoint","journal",0,"tx");
        int writes=0,physicalChecks=0;
        var steps=new[]{new HostJointCompensationBatch.Step(()=>true,
            ()=>{writes++;return true;})};
        Assert.False(journal.TryExecutePartialCompensation(candidate,()=>"saved",steps,
            ()=>{physicalChecks++;return true;},()=>true,()=>{}));
        Assert.Equal(0,writes);
        Assert.Equal(0,physicalChecks);
    }

    [Fact]
    public void JointCompensationRejectsAuthorizationLostDuringStepRevalidation()
    {
        bool authorized=true;
        int checks=0,writes=0;
        var steps=new[]{new HostJointCompensationBatch.Step(
            ()=>{if(++checks==2)authorized=false;return true;},
            ()=>{writes++;return true;})};
        Assert.False(HostJointCompensationBatch.Apply(steps,()=>authorized,()=>true,()=>{}));
        Assert.Equal(0,writes);
    }

    [Fact]
    public void JointCompensationQuarantinesAuthorizationLostDuringFinalProof()
    {
        bool authorized=true;
        int quarantines=0;
        var steps=new[]{new HostJointCompensationBatch.Step(()=>true,()=>true)};
        Assert.False(HostJointCompensationBatch.Apply(steps,()=>authorized,
            ()=>{authorized=false;return true;},()=>quarantines++));
        Assert.Equal(1,quarantines);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void JointCompensationStopsAfterInterruptedRestore(bool throws)
    {
        int first=0,second=0,third=0,finalChecks=0,quarantines=0;
        var steps=new[]{
            new HostJointCompensationBatch.Step(()=>true,()=>{first++;return true;}),
            new HostJointCompensationBatch.Step(()=>true,()=>{
                second++;
                if(throws)throw new InvalidOperationException("Injected restore interruption.");
                return false;
            }),
            new HostJointCompensationBatch.Step(()=>true,()=>{third++;return true;})};
        bool Execute()=>HostJointCompensationBatch.Apply(steps,()=>true,
            ()=>{finalChecks++;return true;},()=>quarantines++);
        if(throws)Assert.Throws<InvalidOperationException>(()=>{Execute();});
        else Assert.False(Execute());
        Assert.Equal(1,first);
        Assert.Equal(1,second);
        Assert.Equal(0,third);
        Assert.Equal(0,finalChecks);
        Assert.Equal(1,quarantines);
    }

    [Fact]
    public void JointCompensationQuarantinesStateChangedAfterFirstRestore()
    {
        bool secondValid=true;
        int writes=0,quarantines=0,finalChecks=0;
        var steps=new[]{
            new HostJointCompensationBatch.Step(()=>true,()=>{
                writes++;secondValid=false;return true;
            }),
            new HostJointCompensationBatch.Step(()=>secondValid,()=>{writes++;return true;})};
        Assert.False(HostJointCompensationBatch.Apply(steps,()=>true,
            ()=>{finalChecks++;return true;},()=>quarantines++));
        Assert.Equal(1,writes);
        Assert.Equal(0,finalChecks);
        Assert.Equal(1,quarantines);
    }

    [Fact]
    public void JointCompensationRejectsFailedPreflightWithoutWrites()
    {
        int writes=0;
        var steps=new[]{
            new HostJointCompensationBatch.Step(()=>true,()=>{writes++;return true;}),
            new HostJointCompensationBatch.Step(()=>false,()=>{writes++;return true;})};
        Assert.False(HostJointCompensationBatch.Apply(steps,()=>true,()=>true,()=>{}));
        Assert.Equal(0,writes);
    }
}
