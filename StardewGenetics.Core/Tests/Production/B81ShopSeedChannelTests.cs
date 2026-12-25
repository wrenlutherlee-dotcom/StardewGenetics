using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>B8.1 商店种子渠道生产规划、联合事务、恢复证据与边界回归。</summary>
public sealed class B81ShopSeedChannelTests
{
    private static readonly SchemaReference SchemaId=new("B81.schema",1);
    private const string AdapterId="stardew.inventory";
    private const string PlayerContainer="player:1";
    private const string ItemId="(O)910";
    private const string ShopId="SeedShop";

    private sealed class ColorHandler:ITraitEffectHandler
    {
        public string EffectId=>"B81.color";
        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context)=>
            new[]{new TraitEffectIntent(EffectId,FlowerColorSelection.Action,context.SubjectId,
                JsonSerializer.Serialize(context.Effect.DiscreteValues.Single()))};
    }

    private sealed class Fixture
    {
        internal string SaveId {get;}="save-b81";
        internal string SpeciesId {get;}="B81.Crop";
        internal byte[] Secret {get;}=Enumerable.Range(1,32).Select(i=>(byte)i).ToArray();
        internal GeneticsCore Core {get;}
        internal InMemoryCoreTransactionStore Store {get;set;}
        internal Func<CoreSaveSnapshot,CoreSaveState?> Restore {get;}

        internal Fixture(bool withShopMutations=false)
        {
            Core=new GeneticsCore();
            Assert.Empty(Core.Definitions.RegisterSchema(new GenomeSchema(SchemaId,
                new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)},
                new[]{
                    new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                    new LocusSpec("B",2,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})
                })));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition(SpeciesId,SchemaId,2,
                new Dictionary<string,IReadOnlyList<string>>{
                    ["A"]=new[]{"A","A"},["B"]=new[]{"B","B"}
                })
            {
                InitialPopulation=new[]{
                    new InitialPopulationEntry(1,Pair("A","A","B","B")),
                    new InitialPopulationEntry(1,Pair("A","A","B","b")),
                    new InitialPopulationEntry(1,Pair("A","a","B","b")),
                    new InitialPopulationEntry(1,Pair("a","a","b","b"))
                },
                FounderPopulations=new[]{
                    new FounderPopulationDefinition("stable",WeightedGenotypes:new[]{
                        new InitialPopulationEntry(1,Pair("A","A","B","B"))
                    }),
                    new FounderPopulationDefinition("alt",WeightedGenotypes:new[]{
                        new InitialPopulationEntry(1,Pair("a","a","b","b"))
                    }),
                    new FounderPopulationDefinition("variable",AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                        ["A"]=new[]{new AlleleWeightEntry("A",1),new AlleleWeightEntry("a",1)},
                        ["B"]=new[]{new AlleleWeightEntry("B",1),new AlleleWeightEntry("b",1)}
                    })
                }
            }));
            Assert.True(Core.Development.Register(new(SpeciesId,2,2,2,2,
                Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
            Assert.True(Core.Bindings.Register(new("stardew",ItemId,MaterialRoles.Item,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew",ItemId,MaterialRoles.Seed,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew","910",MaterialRoles.Plant,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew","(O)912",MaterialRoles.Item,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew","(O)912",MaterialRoles.Harvest,SpeciesId)));
            Assert.True(Core.Phenotypes.Register(new("B81.color",EffectAggregation.DiscreteSet)));
            Assert.True(Core.Traits.Register(new TraitRule("B81.red",SchemaId,"B81.color",
                new[]{new AlleleCondition("A","A",1)},0,DiscreteValue:"#FF0000")));
            Assert.True(Core.Traits.Register(new TraitRule("B81.blue",SchemaId,"B81.color",
                new[]{new AlleleCondition("A","A",0,0)},0,DiscreteValue:"#0000FF")));
            Assert.True(Core.Effects.Register(new("B81.color",EffectValueKind.Discrete,
                new[]{FlowerColorSelection.Trigger})));
            Assert.True(Core.EffectHandlers.Register(new ColorHandler()));
            if(withShopMutations)
            {
                Assert.True(Core.Mutations.Register(new MutationDefinition("B81.shop.A",SchemaId,
                    "stardew.maturity","A","A","a",1,Array.Empty<AlleleCondition>())));
                Assert.True(Core.Mutations.Register(new MutationDefinition("B81.shop.B",SchemaId,
                    "stardew.maturity","B","B","b",1,Array.Empty<AlleleCondition>())));
            }
            Core.FreezeRules();
            Store=new InMemoryCoreTransactionStore(Core.CreateSave(SaveId).Export(0));
            Restore=snapshot=>Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;
        }

        internal void ReloadCheckpoint()
        {
            var checkpoint=Store.Export();
            Assert.True(InMemoryCoreTransactionStore.TryRestore(checkpoint,Restore,out var reopened));
            Store=reopened!;
        }

        internal GeneticTime Time(long day)=>new("stardew:"+SaveId,checked(day*10000L+600));
    }

    private sealed class ShopPhysicalState
    {
        internal GeneticInventorySnapshot Snapshot {get;set;}=new(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        internal int Money {get;set;}=500;
        internal Dictionary<string,int> SyncedStock {get;}=new(StringComparer.Ordinal);

        internal int? ReadStock(string key)=>SyncedStock.TryGetValue(key,out var value)?value:null;

        internal ShopPhysicalState Clone()=>new ShopPhysicalState
        {
            Snapshot=Snapshot with {Slots=Array.AsReadOnly(Snapshot.Slots.ToArray())},
            Money=Money
        }.CopySynced(SyncedStock);

        private ShopPhysicalState CopySynced(Dictionary<string,int> source)
        {
            foreach(var pair in source)SyncedStock[pair.Key]=pair.Value;
            return this;
        }
    }

    private sealed record Faults(
        bool FailMoney=false,bool FailStock=false,bool FailInventory=false,bool FailVerify=false,
        bool FailMoneyRollback=false,bool FailStockRollback=false);

    private sealed class ExecuteOutcome
    {
        internal JointCommitStatus Status {get;init;}
        internal JointInventoryIntent? Intent {get;init;}
        internal HostJointRecoveryJournal? Journal {get;init;}
        internal string Checkpoint {get;init;}="";
        internal string JournalPath {get;init;}="";
        internal int ApplyAttempts {get;init;}
    }

    private sealed class ShopHarness : IDisposable
    {
        private readonly string directory;
        private readonly Fixture fixture;
        private int counter;
        internal ShopHarness(Fixture fixture)
        {
            this.fixture=fixture;
            directory=Path.Combine(Path.GetTempPath(),"sg-b81-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        internal string NewJournalPath()=>Path.Combine(directory,($"j{counter++}.json"));

        internal ExecuteOutcome Execute(HostShopSeedPurchasePlan plan,ShopPhysicalState physical,
            Faults? faults=null,IEnumerable<ICoreTransactionStore>? stores=null)
        {
            string journalPath=NewJournalPath();
            var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
            return ExecuteInJournal(plan,physical,journal,faults,stores,journalPath);
        }

        internal ExecuteOutcome ExecuteInJournal(HostShopSeedPurchasePlan plan,ShopPhysicalState physical,
            HostJointRecoveryJournal journal,Faults? faults=null,
            IEnumerable<ICoreTransactionStore>? stores=null,string journalPath="")
        {
            Assert.Equal(HostShopSeedPurchaseStatus.Prepared,plan.Status);
            faults??=new();
            physical.Snapshot=plan.Baseline!;
            string checkpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
            int applyAttempts=0;
            var adapter=new HostJointInventoryAdapter(plan.Baseline!,plan.InventoryPlan!,checkpoint,journal,
                ()=>physical.Snapshot,geneticPlan=>{
                    applyAttempts++;
                    return ApplyPhysical(plan,physical,faults);
                });
            var store=stores==null?fixture.Store:stores.First();
            var coordinator=new JointInventoryTransaction(store,adapter,journal.ForNext(checkpoint),fixture.Restore,
                intent=>intent.Core.Id==plan.TransactionId&&HostShopPurchaseEvidenceCodec.MatchesIntent(plan.Evidence,intent));
            var status=coordinator.Begin(plan.Prepared!,plan.InventoryPlan!);
            return new ExecuteOutcome
            {
                Status=status,Intent=new JointInventoryIntent(plan.Prepared!,plan.InventoryPlan!),
                Journal=journal,Checkpoint=checkpoint,JournalPath=journalPath,ApplyAttempts=applyAttempts
            };
        }

        private static PlayerSlotWriteStatus ApplyPhysical(HostShopSeedPurchasePlan plan,
            ShopPhysicalState physical,Faults faults)
        {
            if(!GeneticInventoryValidation.TryProject(plan.Baseline!,plan.InventoryPlan!,out var projected)||
                projected==null)return PlayerSlotWriteStatus.Rejected;
            var mutations=new List<HostSlotMutation>();
            bool inventoryAttempted=false;
            mutations.Add(new HostSlotMutation(
                ()=>{
                    if(inventoryAttempted||faults.FailInventory||physical.Money!=plan.MoneyBefore||
                        physical.Snapshot.Revision!=plan.Baseline!.Revision||
                        !physical.Snapshot.Slots.ToHashSet().SetEquals(plan.Baseline.Slots))return false;
                    if(plan.FiniteStock&&physical.ReadStock(plan.SyncedStockKey!)!=plan.SyncedStockBefore)return false;
                    inventoryAttempted=true;
                    physical.Snapshot=projected;
                    return true;
                },
                ()=>{
                    if(!inventoryAttempted)return true;
                    if(physical.Snapshot.Revision!=projected.Revision||
                        !physical.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots))return false;
                    physical.Snapshot=plan.Baseline!;
                    return true;
                }));
            if(plan.FiniteStock)
            {
                string key=plan.SyncedStockKey!;
                bool stockAttempted=false;
                mutations.Add(new HostSlotMutation(
                    ()=>{
                        if(stockAttempted||faults.FailStock||physical.ReadStock(key)!=plan.SyncedStockBefore)
                            return false;
                        stockAttempted=true;
                        if(plan.SyncedStockAfter is int after)physical.SyncedStock[key]=after;
                        else physical.SyncedStock.Remove(key);
                        return physical.ReadStock(key)==plan.SyncedStockAfter;
                    },
                    ()=>{
                        if(!stockAttempted)return true;
                        if(faults.FailStockRollback)return false;
                        if(physical.ReadStock(key)!=plan.SyncedStockBefore&&
                            physical.ReadStock(key)!=plan.SyncedStockAfter)return false;
                        if(plan.SyncedStockBefore is int before)physical.SyncedStock[key]=before;
                        else physical.SyncedStock.Remove(key);
                        return physical.ReadStock(key)==plan.SyncedStockBefore;
                    }));
            }
            if(plan.MoneyBefore!=plan.MoneyAfter)
            {
                bool moneyAttempted=false;
                mutations.Add(new HostSlotMutation(
                    ()=>{
                        if(moneyAttempted||faults.FailMoney||physical.Money!=plan.MoneyBefore)return false;
                        moneyAttempted=true;
                        physical.Money=plan.MoneyAfter;
                        return physical.Money==plan.MoneyAfter;
                    },
                    ()=>{
                        if(!moneyAttempted)return true;
                        if(faults.FailMoneyRollback)return false;
                        if(physical.Money==plan.MoneyBefore)return true;
                        if(physical.Money!=plan.MoneyAfter)return false;
                        physical.Money=plan.MoneyBefore;
                        return physical.Money==plan.MoneyBefore;
                    }));
            }
            mutations.Add(new HostSlotMutation(
                ()=>!faults.FailVerify&&physical.Money==plan.MoneyAfter&&
                    physical.Snapshot.Revision==projected.Revision&&
                    physical.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots)&&
                    (!plan.FiniteStock||physical.ReadStock(plan.SyncedStockKey!)==plan.SyncedStockAfter)&&
                    HostShopPurchaseRecovery.Matches(plan.Evidence,true,physical.Money,physical.ReadStock),
                ()=>true));
            return HostSlotMutationBatch.Apply(mutations);
        }

        public void Dispose()
        {
            try{Directory.Delete(directory,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    private static Dictionary<string,IReadOnlyList<string>> Pair(string a1,string a2,string b1,string b2)
        =>new(){["A"]=new[]{a1,a2},["B"]=new[]{b1,b2}};

    private static InventoryAddress Slot(int index)=>new(AdapterId,PlayerContainer,
        index.ToString(CultureInfo.InvariantCulture));

    private static (GeneticInventorySnapshot Baseline,IReadOnlyList<ObservedInventorySlot> Observations)
        ScanPhysical(Fixture fixture,ShopPhysicalState physical)
    {
        var state=fixture.Restore(fixture.Store.Read())!;
        var observations=physical.Snapshot.Slots.Select(slot=>new ObservedInventorySlot(slot.Address,
            MaterialBindingCodec.Encode(new(1,fixture.SaveId,slot.MaterialId)),slot.Quantity,
            SpeciesId:fixture.SpeciesId,Kind:GeneticMaterialKind.Individual,
            PhysicalFingerprint:"phys:"+slot.MaterialId,RequireSpeciesMapping:true)).ToArray();
        var scan=InventoryScan.Scan(AdapterId,0,fixture.SaveId,observations,
            state.Lifecycle.Find,null,state.Lifecycle.FindCarrier);
        Assert.Empty(scan.Issues);
        return (Assert.IsType<GeneticInventorySnapshot>(scan.Snapshot),observations);
    }

    private static HostShopSeedPurchaseRequest Request(Fixture fixture,ShopPhysicalState physical,int slot=0,
        long day=10,string shopId=ShopId)=>new()
    {
        SaveId=fixture.SaveId,AbsoluteDay=day,Time=fixture.Time(day),PlayerContainerId=PlayerContainer,
        PlayerUniqueId=1,TargetSlot=slot,InventorySlotCount=36,TargetSlotEmpty=true,HostReady=true,
        HostMainPlayer=true,CanPurchaseAllowed=true,ShopId=shopId,QualifiedItemId=ItemId,Category=-74,
        ItemStackPerSet=1,RequestedSets=1,MaxStackSize=999,MenuStock=int.MaxValue,ItemInfiniteStock=false,
        GlobalStockMode=true,SyncedKey="offer-1",SyncedStockAvailable=true,UnitPrice=20,
        Money=physical.Money,IsColoredItem=false
    };

    private static HostShopSeedPurchasePlan Plan(Fixture fixture,ShopPhysicalState physical,
        HostShopSeedPurchaseRequest? request=null,Func<int,bool>? canBuy=null,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver=null)
    {
        var req=request??Request(fixture,physical);
        if(!req.ItemInfiniteStock&&req.MenuStock!=int.MaxValue&&req.SyncedStockAvailable&&
            !req.SyncedStockBefore.HasValue)
        {
            string key=HostShopSeedBatch.ComputeSyncedStockKey(req.ShopId,req.GlobalStockMode,
                req.PlayerUniqueId,req.SyncedKey);
            req=req with {SyncedStockBefore=physical.ReadStock(key)};
        }
        var (baseline,observations)=ScanPhysical(fixture,physical);
        return HostShopSeedPurchasePlanner.Prepare(fixture.Core,fixture.Store,baseline,observations,
            fixture.Secret,req,canBuy??(_=>true),resolver);
    }

    private static HostShopSeedInventorySlot EmptySlot(int index,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=true,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
        MaximumStackSize=maximumStackSize
    };

    private static HostShopSeedInventorySlot MaterialSlot(int index,string materialId,int quantity,
        bool runtimeStackCompatible=false,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=false,MaterialId=materialId,Quantity=quantity,
        RuntimeStackCompatible=runtimeStackCompatible,MaximumStackSize=maximumStackSize
    };

    private static HostShopSeedInventorySlot UnmanagedSlot(int index,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=false,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
        MaximumStackSize=maximumStackSize
    };

    private static HostShopSeedPurchaseRequest MultiRequest(Fixture fixture,ShopPhysicalState physical,
        IReadOnlyList<HostShopSeedInventorySlot> slots,long day=10,string shopId=ShopId,
        int requestedSets=1,int itemStackPerSet=1,int unitPrice=20,int money=-1)=>
        Request(fixture,physical,slot:-1,day:day,shopId:shopId) with
        {
            InventorySlots=slots,InventorySlotCount=slots.Count,TargetSlot=-1,TargetSlotEmpty=false,
            ItemStackPerSet=itemStackPerSet,RequestedSets=requestedSets,MaxStackSize=999,
            UnitPrice=unitPrice,Money=money>=0?money:physical.Money
        };

    private static HostShopSeedPurchasePlan PlanMulti(Fixture fixture,ShopPhysicalState physical,
        IReadOnlyList<HostShopSeedInventorySlot> slots,
        Func<HostShopSeedPurchaseRequest,HostShopSeedPurchaseRequest>? configure=null,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver=null)
    {
        var request=MultiRequest(fixture,physical,slots);
        if(configure!=null)request=configure(request);
        return Plan(fixture,physical,request,resolver:resolver);
    }

    private static HostShopSeedPurchasePlan SeedExisting(Fixture fixture,ShopHarness harness,
        ShopPhysicalState physical,int slot,int quantity,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver=null,
        long day=10,int unitPrice=20)
    {
        var existing=Plan(fixture,physical,Request(fixture,physical,slot:slot,day:day) with
        {
            RequestedSets=quantity,ItemStackPerSet=1,UnitPrice=unitPrice,Money=physical.Money
        },resolver:resolver);
        Assert.True(existing.Status==HostShopSeedPurchaseStatus.Prepared,
            $"seed status={existing.Status} error={existing.ErrorCode}");
        Commit(fixture,existing,harness,physical);
        return existing;
    }

    private static Func<HostFounderSourceRequest,HostFounderSourceResolution> Mapped(string population)=>
        _=>HostFounderSourceResolution.Mapped(population);

    private static string[] GenesOf(Fixture fixture,string materialId)
    {
        var record=fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(materialId)!.Record;
        return record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .SelectMany(pair=>pair.Value.Select(allele=>pair.Key+":"+allele)).ToArray();
    }

    private static string GenesKey(Fixture fixture,string materialId)
    {
        var record=fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(materialId)!.Record;
        return string.Join("|",record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>pair.Key+":"+string.Join(",",pair.Value)));
    }

    private static string CandidateGenesKey(Fixture fixture,HostShopSeedPurchasePlan plan)
    {
        Assert.True(CoreSaveCodec.TryDecode(plan.Prepared!.CandidateJson,out var snapshot));
        var record=fixture.Restore(snapshot!)!.Lifecycle.Find(plan.MaterialId!)!.Record;
        return string.Join("|",record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>pair.Key+":"+string.Join(",",pair.Value)));
    }

    private static Func<HostFounderSourceRequest,HostFounderSourceResolution> Resolver(
        string exactShop,string exactPopulation,string genericPopulation)=>
        request=>request.SourceType!="stardew.shop"?HostFounderSourceResolution.Failed:
            request.SourceId==exactShop?HostFounderSourceResolution.Mapped(exactPopulation):
            HostFounderSourceResolution.Mapped(genericPopulation);

    private static void Commit(Fixture fixture,HostShopSeedPurchasePlan plan,ShopHarness harness,
        ShopPhysicalState physical)
    {
        var result=harness.Execute(plan,physical);
        Assert.Equal(JointCommitStatus.Committed,result.Status);
        Assert.Equal(1,result.ApplyAttempts);
    }

    private static void Consume(Fixture fixture,ShopPhysicalState physical,int slot,string materialId)
    {
        var address=Slot(slot);
        var (baseline,_)=ScanPhysical(fixture,physical);
        var current=fixture.Store.Read();
        var intent=new BatchJointPreparation(fixture.Store,fixture.Restore,fixture.Core.Merge)
            .PrepareConsumption("consume-"+materialId,fixture.Core.EffectiveRuleFingerprint!,current.Revision,
                baseline,address,physical.Snapshot.Slots.Single(s=>s.Address==address).Quantity,"sale",
                new GeneticTime("stardew:"+fixture.SaveId,checked(10_000_000L+current.Revision*10000L+600)));
        Assert.NotNull(intent);
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(fixture.Store,fixture.Restore).Commit(intent!.Core).Status);
        physical.Snapshot=new GeneticInventorySnapshot(AdapterId,0,
            Array.AsReadOnly(physical.Snapshot.Slots.Where(s=>s.Address!=address).ToArray()));
    }

    [Fact]
    public void SameDayShopSpeciesBatchIsDeterministicAcrossSlotsBatchesAndReload()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var resolver=Resolver(ShopId,"alt","stable");
        var first=Plan(fixture,physical,Request(fixture,physical,slot:0),resolver:resolver);
        Assert.True(first.Status==HostShopSeedPurchaseStatus.Prepared,$"status={first.Status} error={first.ErrorCode}");
        Commit(fixture,first,harness,physical);
        string genes=GenesKey(fixture,first.MaterialId!);

        var second=Plan(fixture,physical,Request(fixture,physical,slot:1),resolver:resolver);
        Assert.Equal(first.BatchKey,second.BatchKey);
        Assert.NotEqual(first.MaterialId,second.MaterialId);
        Assert.Equal(CandidateGenesKey(fixture,second),genes);
        Commit(fixture,second,harness,physical);
        Assert.Equal(genes,GenesKey(fixture,second.MaterialId!));
        // 已占用目标槽由联合基线精确拒绝，不覆盖或合并已绑定材料。
        var occupied=Plan(fixture,physical,Request(fixture,physical,slot:0),resolver:resolver);
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,occupied.Status);
        Assert.Equal("shop-target-slot-occupied",occupied.ErrorCode);

        var batchRequest=Request(fixture,physical,slot:2) with
        {
            ItemStackPerSet=2,RequestedSets=3,MaxStackSize=999,UnitPrice=30,Money=physical.Money
        };
        var batch=Plan(fixture,physical,batchRequest,resolver:resolver);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,batch.Status);
        Assert.Equal(first.BatchKey,batch.BatchKey);
        Assert.Equal(6,batch.ActualQuantity);
        Assert.Equal(90,batch.TotalCost);
        Assert.Equal(CandidateGenesKey(fixture,batch),genes);
        Commit(fixture,batch,harness,physical);
        Assert.Equal(6,fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(batch.MaterialId!)!.Quantity);
        Assert.Equal(3,new[]{first.MaterialId,second.MaterialId,batch.MaterialId}.Distinct().Count());

        // 重载检查点后同批次键仍确定，重新创建的随机源得到同一基因型。
        fixture.ReloadCheckpoint();
        var reloaded=Plan(fixture,physical,Request(fixture,physical,slot:3),resolver:resolver);
        Assert.Equal(first.BatchKey,reloaded.BatchKey);
        Assert.Equal(genes,CandidateGenesKey(fixture,reloaded));
        Commit(fixture,reloaded,harness,physical);
        Assert.Equal(genes,GenesKey(fixture,reloaded.MaterialId!));
        Assert.Equal(4,fixture.Store.Read().Revision);
    }

    [Fact]
    public void BatchKeyIsolatesDayShopAndSpeciesAndRedrawsAcrossDays()
    {
        var day10=HostShopSeedBatch.ComputeBatchKey("save",10,ShopId,"B81.Crop");
        Assert.Equal(day10,HostShopSeedBatch.ComputeBatchKey("save",10,ShopId,"B81.Crop"));
        Assert.NotEqual(day10,HostShopSeedBatch.ComputeBatchKey("save",11,ShopId,"B81.Crop"));
        Assert.NotEqual(day10,HostShopSeedBatch.ComputeBatchKey("save",10,"Joja","B81.Crop"));
        Assert.NotEqual(day10,HostShopSeedBatch.ComputeBatchKey("save",10,ShopId,"B81.Other"));
        Assert.NotEqual(day10,HostShopSeedBatch.ComputeBatchKey("save-other",10,ShopId,"B81.Crop"));
        Assert.Equal("Festival.Shop-1",HostShopSeedBatch.NormalizeSourceId("Festival.Shop-1"));
        Assert.Equal("SeedShop",HostShopSeedBatch.NormalizeSourceId("SeedShop"));
        foreach(var invalid in new[]{" SeedShop","SeedShop ","SeedShop/Other","SeedShop..Other","bad/id"})
            Assert.Null(HostShopSeedBatch.NormalizeSourceId(invalid));
        var source=HostShopSeedBatch.BuildSourceRequest("B81.Crop"," SeedShop ");
        Assert.Equal("stardew.shop",source.SourceType);
        Assert.Null(source.SourceId);

        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var resolver=Resolver("not-this-shop","alt","stable");
        var seen=new HashSet<string>(StringComparer.Ordinal);
        var keys=new HashSet<string>(StringComparer.Ordinal);
        for(int day=10;day<16;day++)
        {
            long absoluteDay=fixture.Store.Read().Revision+day;
            var request=Request(fixture,physical,slot:0,day:absoluteDay);
            var plan=Plan(fixture,physical,request);
            Assert.Equal(HostShopSeedPurchaseStatus.Prepared,plan.Status);
            keys.Add(plan.BatchKey);
            Commit(fixture,plan,harness,physical);
            seen.Add(GenesKey(fixture,plan.MaterialId!));
            Consume(fixture,physical,0,plan.MaterialId!);
        }
        Assert.Equal(6,keys.Count);
        Assert.True(seen.Count>1,"跨日重新抽取应在至少一个日键产生不同基因型");
    }

    [Fact]
    public void SourceResolutionUsesExactGenericDefaultAndRejectsInvalidConfigBeforeCharge()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var calls=new List<HostFounderSourceRequest>();
        HostFounderSourceResolution Resolve(HostFounderSourceRequest request)
        {
            calls.Add(request);
            if(request.SourceType!="stardew.shop")return HostFounderSourceResolution.Failed;
            if(request.SourceId==ShopId)return HostFounderSourceResolution.Mapped("alt");
            // 精确未命中时通用映射（无 SourceId 键）回退，不区分有效但未映射的 ShopId。
            return HostFounderSourceResolution.Mapped("stable");
        }

        var exact=Plan(fixture,physical,Request(fixture,physical,slot:0,shopId:ShopId),resolver:Resolve);
        Assert.Equal("alt",exact.Population);
        Assert.Equal(ShopId,exact.SourceId);
        Commit(fixture,exact,harness,physical);
        Assert.Equal("A:a,a|B:b,b",GenesKey(fixture,exact.MaterialId!));

        // 非法 ShopId 不做裁剪/大小写折叠，不命中精确映射，仅按通用/默认解析。
        calls.Clear();
        var spaced=Plan(fixture,physical,Request(fixture,physical,slot:1,shopId:" SeedShop "),resolver:Resolve);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,spaced.Status);
        Assert.Null(spaced.SourceId);
        Assert.Equal("stable",spaced.Population);
        Assert.Contains(calls,request=>request.SourceId==null);
        Assert.DoesNotContain(calls,request=>request.SourceId=="SeedShop");
        Commit(fixture,spaced,harness,physical);
        Assert.Equal("A:A,A|B:B,B",GenesKey(fixture,spaced.MaterialId!));

        var generic=Plan(fixture,physical,Request(fixture,physical,slot:2,shopId:"Joja"),resolver:Resolve);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,generic.Status);
        Assert.Equal("Joja",generic.SourceId);
        Assert.Equal("stable",generic.Population);
        Commit(fixture,generic,harness,physical);

        // 缺少映射正常走默认路径。
        var defaultPlan=Plan(fixture,physical,Request(fixture,physical,slot:3,shopId:"Joja"),
            resolver:request=>HostFounderSourceResolution.Default);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,defaultPlan.Status);
        Assert.Null(defaultPlan.Population);
        Commit(fixture,defaultPlan,harness,physical);

        // 非法配置/解析异常必须在任何扣款或写入前拒绝。
        long moneyBefore=physical.Money;
        long revisionBefore=fixture.Store.Read().Revision;
        int receiptsBefore=fixture.Store.Export().Receipts.Count;
        int slotsBefore=physical.Snapshot.Slots.Count;
        var failed=Plan(fixture,physical,Request(fixture,physical,slot:4,shopId:ShopId),
            resolver:_=>HostFounderSourceResolution.Failed);
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,failed.Status);
        Assert.Equal("founder-source-resolution-failed",failed.ErrorCode);
        var thrown=Plan(fixture,physical,Request(fixture,physical,slot:4,shopId:ShopId),
            resolver:_=>throw new InvalidOperationException("resolver failed"));
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,thrown.Status);
        Assert.Equal("founder-source-resolution-failed",thrown.ErrorCode);
        var invalidPopulation=Plan(fixture,physical,Request(fixture,physical,slot:4,shopId:ShopId),
            resolver:_=>HostFounderSourceResolution.Mapped("missing"));
        Assert.Equal("founder-source-population-invalid",invalidPopulation.ErrorCode);
        Assert.Equal(moneyBefore,physical.Money);
        Assert.Equal(revisionBefore,fixture.Store.Read().Revision);
        Assert.Equal(receiptsBefore,fixture.Store.Export().Receipts.Count);
        Assert.Equal(slotsBefore,physical.Snapshot.Slots.Count);
    }

    [Fact]
    public void PreviewIsZeroWriteAndRetryReusesFrozenCandidateWithoutReroll()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var resolver=Resolver(ShopId,"stable","stable");
        var request=Request(fixture,physical,slot:0);
        var preview=HostShopSeedPurchasePlanner.Preview(fixture.Core,fixture.Store,
            ScanPhysical(fixture,physical).Baseline,Array.Empty<ObservedInventorySlot>(),fixture.Secret,request,
            _=>true,resolver);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,preview.Status);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
        Assert.Equal(500,physical.Money);
        Assert.Empty(physical.Snapshot.Slots);

        var failed=harness.Execute(preview,physical,new Faults(FailMoney:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
        Assert.Equal(500,physical.Money);
        Assert.Empty(physical.Snapshot.Slots);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.True(HostShopPurchaseRecovery.Matches(preview.Evidence,false,physical.Money,physical.ReadStock));
        Assert.False(HostShopPurchaseRecovery.Matches(preview.Evidence,true,physical.Money,physical.ReadStock));
        Assert.True(failed.Journal!.TryConfirmRollback(failed.Checkpoint,physical.Snapshot,_=>true));
        Assert.Null(failed.Journal.Read());

        var retry=Plan(fixture,physical,request,resolver:resolver);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,retry.Status);
        Assert.Equal(preview.MaterialId,retry.MaterialId);
        Assert.Equal(preview.TransactionId,retry.TransactionId);
        Assert.Equal(preview.TransactionFingerprint,retry.TransactionFingerprint);
        Assert.Equal(preview.Prepared!.CandidateJson,retry.Prepared!.CandidateJson);
        Assert.Equal(CandidateGenesKey(fixture,preview),CandidateGenesKey(fixture,retry));
        Commit(fixture,retry,harness,physical);
        Assert.Equal(CandidateGenesKey(fixture,preview),GenesKey(fixture,retry.MaterialId!));
        Assert.Equal(480,physical.Money);
        Assert.Single(physical.Snapshot.Slots);
    }

    [Fact]
    public void RejectsBeforeChargeForBalanceStockEligibilityOverflowCursorInventoryAndTarget()
    {
        var fixture=new Fixture();
        var physical=new ShopPhysicalState();
        var baseRequest=Request(fixture,physical,slot:0);
        var cases=new (HostShopSeedPurchaseRequest Request,Func<int,bool>? CanBuy,string Error)[]
        {
            (baseRequest with {Money=19},null,"shop-balance-insufficient"),
            (baseRequest with {MenuStock=0},null,"shop-stock-insufficient"),
            (baseRequest with {MenuStock=1,RequestedSets=2,SyncedStockBefore=null},null,"shop-stock-insufficient"),
            (baseRequest,null!,"shop-purchase-eligibility-failed"),
            (baseRequest with {ItemStackPerSet=2,RequestedSets=600,MaxStackSize=999},null,"shop-quantity-overflow"),
            (baseRequest with {RequestedSets=2,UnitPrice=int.MaxValue},null,"shop-price-overflow"),
            (baseRequest with {HeldOrCursorOccupied=true},null,"shop-cursor-occupied"),
            (baseRequest with {TargetSlot=-1,TargetSlotEmpty=false},null,"shop-inventory-full"),
            (baseRequest with {TargetSlot=36,TargetSlotEmpty=true},null,"shop-inventory-full"),
            (baseRequest with {TargetSlot=0,TargetSlotEmpty=false},null,"shop-target-slot-occupied"),
            (baseRequest with {HostReady=false},null,"shop-host-unavailable"),
            (baseRequest with {HostMainPlayer=false},null,"shop-host-unavailable"),
            (baseRequest with {CanPurchaseAllowed=false},null,"shop-purchase-not-allowed"),
            (baseRequest with {ShopId=" "},null,"shop-source-unavailable"),
            (baseRequest with {UnitPrice=-1},null,"shop-price-invalid"),
            (baseRequest with {ItemStackPerSet=0},null,"shop-quantity-invalid"),
            (baseRequest with {MenuStock=-1},null,"shop-stock-invalid")
        };
        long revision=fixture.Store.Read().Revision;
        int receipts=fixture.Store.Export().Receipts.Count;
        foreach(var item in cases)
        {
            var request=item.Request;
            bool canBuyReject=item.Error=="shop-purchase-eligibility-failed";
            var plan=Plan(fixture,physical,request,canBuyReject?(_=>false):(item.CanBuy??(_=>true)));
            Assert.Equal(HostShopSeedPurchaseStatus.Rejected,plan.Status);
            Assert.Equal(item.Error,plan.ErrorCode);
            Assert.Equal(revision,fixture.Store.Read().Revision);
            Assert.Equal(receipts,fixture.Store.Export().Receipts.Count);
            Assert.Equal(0,physical.Snapshot.Slots.Count);
            Assert.Equal(500,physical.Money);
        }
    }

    [Fact]
    public void FiniteUnlimitedStockDiscountAndActualQuantityPreserveVanillaSemantics()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState{SyncedStock={["SeedShop/Global/offer-1"]=5}};
        var finiteRequest=Request(fixture,physical,slot:0) with
        {
            MenuStock=5,SyncedKey="offer-1",GlobalStockMode=true,SyncedStockAvailable=true,
            SyncedStockBefore=5,ItemStackPerSet=2,RequestedSets=3,MaxStackSize=999,UnitPrice=80,Money=500
        };
        var finite=Plan(fixture,physical,finiteRequest,resolver:Resolver("none", "alt","stable"));
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,finite.Status);
        Assert.True(finite.FiniteStock);
        Assert.Equal(3,finite.Sets);
        Assert.Equal(6,finite.ActualQuantity);
        Assert.Equal(240,finite.TotalCost);
        Assert.Equal(260,finite.MoneyAfter);
        Assert.Equal(2,finite.StockAfter);
        Assert.Equal("SeedShop/Global/offer-1",finite.SyncedStockKey);
        Assert.Equal(2,finite.SyncedStockAfter);
        Assert.True(HostShopPurchaseRecovery.Matches(finite.Evidence,false,500,physical.ReadStock));
        Assert.False(HostShopPurchaseRecovery.Matches(finite.Evidence,true,500,physical.ReadStock));
        Commit(fixture,finite,harness,physical);
        Assert.Equal(260,physical.Money);
        Assert.Equal(2,physical.SyncedStock["SeedShop/Global/offer-1"]);
        Assert.Equal(6,physical.Snapshot.Slots.Single().Quantity);
        Assert.Equal(6,fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(finite.MaterialId!)!.Quantity);
        Assert.True(HostShopPurchaseRecovery.Matches(finite.Evidence,true,physical.Money,physical.ReadStock));
        Assert.True(HostShopPurchaseRecovery.Matches(finite.Evidence,false,500,_=>5));
        Assert.Equal("SeedShop/1/offer-1",HostShopSeedBatch.ComputeSyncedStockKey("SeedShop",false,1,"offer-1"));

        // 无限库存：库存与同步库存均不改变，实际数量与折扣价仍按原版批量语义结算。
        var infiniteRequest=Request(fixture,physical,slot:1) with
        {
            MenuStock=int.MaxValue,ItemStackPerSet=1,RequestedSets=4,MaxStackSize=999,UnitPrice=25,
            Money=physical.Money,SyncedStockBefore=null
        };
        var infinite=Plan(fixture,physical,infiniteRequest);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,infinite.Status);
        Assert.False(infinite.FiniteStock);
        Assert.Null(infinite.SyncedStockKey);
        Assert.Equal(4,infinite.ActualQuantity);
        Assert.Equal(100,infinite.TotalCost);
        Assert.Equal(physical.Money-100,infinite.MoneyAfter);
        var stockBefore=physical.SyncedStock.ToDictionary(pair=>pair.Key,pair=>pair.Value);
        Commit(fixture,infinite,harness,physical);
        Assert.Equal(stockBefore,physical.SyncedStock);
        Assert.Equal(4,physical.Snapshot.Slots.Single(slot=>slot.Address==Slot(1)).Quantity);
        Assert.Equal(physical.Money,260-100);
        Assert.True(HostShopPurchaseRecovery.Matches(infinite.Evidence,true,physical.Money,null));

        // 原版批量上限夹取：sets 超过单叠上限时按 maximumStackSize 截到 999（1 件/组），并保留价格*组数语义。
        var clampedRequest=Request(fixture,physical,slot:2) with
        {
            MenuStock=int.MaxValue,ItemStackPerSet=1,RequestedSets=1500,MaxStackSize=999,UnitPrice=1,Money=2000
        };
        var clamped=Plan(fixture,physical,clampedRequest);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,clamped.Status);
        Assert.Equal(999,clamped.Sets);
        Assert.Equal(999,clamped.ActualQuantity);
        Assert.Equal(999,clamped.TotalCost);
        var perPlayer=Plan(fixture,physical,Request(fixture,physical,slot:2) with
        {
            GlobalStockMode=false,MenuStock=1,SyncedStockBefore=null,UnitPrice=20,Money=physical.Money
        });
        Assert.Equal("SeedShop/1/offer-1",perPlayer.SyncedStockKey);
    }

    [Fact]
    public void SameSlotAfterConsumptionGetsNextGenerationAndDistinctIdentity()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var resolver=Resolver("none","alt","stable");
        var first=Plan(fixture,physical,Request(fixture,physical,slot:0),resolver:resolver);
        Commit(fixture,first,harness,physical);
        string genes=GenesKey(fixture,first.MaterialId!);
        string oldReceipt=fixture.Store.Find(first.TransactionId!)!.Fingerprint;
        Consume(fixture,physical,0,first.MaterialId!);
        Assert.Empty(physical.Snapshot.Slots);

        var second=Plan(fixture,physical,Request(fixture,physical,slot:0),resolver:resolver);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,second.Status);
        Assert.NotEqual(first.MaterialId,second.MaterialId);
        Assert.NotEqual(first.TransactionId,second.TransactionId);
        Assert.Equal(first.BatchKey,second.BatchKey);
        Assert.Equal(genes,CandidateGenesKey(fixture,second));
        Commit(fixture,second,harness,physical);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.consumed",state.Lifecycle.Find(first.MaterialId!)!.State);
        Assert.Equal("core.active",state.Lifecycle.Find(second.MaterialId!)!.State);
        Assert.Equal(oldReceipt,fixture.Store.Find(first.TransactionId!)!.Fingerprint);
        Assert.NotNull(fixture.Store.Find(second.TransactionId!));
        Assert.Equal(genes,GenesKey(fixture,second.MaterialId!));
    }

    [Fact]
    public void FlowerColorConstraintMatchesCandidateOrRejectsBranchBeforeCharge()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var red=new FlowerColor(255,0,0);
        var blue=new FlowerColor(0,0,255);
        var coloredRequest=Request(fixture,physical,slot:0) with {IsColoredItem=true,ObservedFlowerColor=red};
        var matched=Plan(fixture,physical,coloredRequest,resolver:Resolver("none","alt","stable"));
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,matched.Status);
        Assert.Equal(red,matched.OutputFlowerColor);
        Assert.Equal(255,matched.Evidence!.FlowerColorR);
        Assert.Equal(0,matched.Evidence.FlowerColorG);
        Assert.Equal(0,matched.Evidence.FlowerColorB);
        Assert.True(HostShopPurchaseEvidenceCodec.MatchesIntent(matched.Evidence,
            new JointInventoryIntent(matched.Prepared!,matched.InventoryPlan!)));
        Commit(fixture,matched,harness,physical);
        Assert.Equal(red,Assert.Single(matched.InventoryPlan!.Changes).OutputFlowerColor);
        var matchedRecord=fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(matched.MaterialId!)!.Record;
        Assert.True(new FlowerFounderSelection(fixture.Core.Validation,fixture.Core.Phenotypes,
            fixture.Core.Effects).Match(fixture.SpeciesId,red,new[]{
                matchedRecord with {MaterialId=null,Lineage=null}
            }).Count==1);

        long revision=fixture.Store.Read().Revision;
        int receipts=fixture.Store.Export().Receipts.Count;
        int money=physical.Money;
        int slots=physical.Snapshot.Slots.Count;
        var unsatisfied=Plan(fixture,physical,Request(fixture,physical,slot:1) with
        {
            IsColoredItem=true,ObservedFlowerColor=blue
        },resolver:Resolver("none","alt","stable"));
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,unsatisfied.Status);
        Assert.Equal("shop-flower-color-unmatched",unsatisfied.ErrorCode);
        Assert.Equal(revision,fixture.Store.Read().Revision);
        Assert.Equal(receipts,fixture.Store.Export().Receipts.Count);
        Assert.Equal(money,physical.Money);
        Assert.Equal(slots,physical.Snapshot.Slots.Count);
    }

    [Fact]
    public void ConfigChangeAffectsLaterBatchWithoutChangingExistingMaterial()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var stable=Resolver("none","alt","stable");
        var first=Plan(fixture,physical,Request(fixture,physical,slot:0),resolver:stable);
        Commit(fixture,first,harness,physical);
        string firstGenes=GenesKey(fixture,first.MaterialId!);
        string firstReceipt=fixture.Store.Find(first.TransactionId!)!.Fingerprint;

        var alt=Resolver("none","alt","alt");
        var second=Plan(fixture,physical,Request(fixture,physical,slot:1),resolver:alt);
        Assert.Equal(first.BatchKey,second.BatchKey);
        Assert.Equal("alt",second.Population);
        Assert.NotEqual(firstGenes,CandidateGenesKey(fixture,second));
        Commit(fixture,second,harness,physical);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal(firstGenes,GenesKey(fixture,first.MaterialId!));
        Assert.Equal(firstReceipt,fixture.Store.Find(first.TransactionId!)!.Fingerprint);
        Assert.NotEqual(firstGenes,GenesKey(fixture,second.MaterialId!));
        Assert.Equal("alt",second.Population);
        Assert.Equal(1,state.Lifecycle.Find(first.MaterialId!)!.Quantity);
    }

    [Fact]
    public void ClassifierKeepsManagedUnsupportedAndRemoteBranchesOnExistingPaths()
    {
        var fixture=new Fixture();
        var bindings=fixture.Core.Bindings;
        HostShopSeedOfferFacts Base(string item=ItemId,int category=-74)=>new()
        {
            ShopId=ShopId,QualifiedItemId=item,Category=category,BigCraftable=false,PlainSupportedType=true,
            IsRecipe=false,HasSyncBacking=false,IsBuyback=false,Currency=0,ReadOnly=false,HasOnPurchase=false,
            StorageShop=false,HasTradeItem=false,HasActionsOnPurchase=false,HostMainPlayer=true,MenuActive=true
        };
        Assert.Equal(HostShopSeedBranchDecision.Takeover,HostShopSeedPurchasePlanner.ClassifyBranch(bindings,Base()));
        // 非遗传种子与已映射收获物不属于种子购买接管。
        Assert.Equal(HostShopSeedBranchDecision.NotApplicable,
            HostShopSeedPurchasePlanner.ClassifyBranch(bindings,Base("(O)999")));
        Assert.Equal(HostShopSeedBranchDecision.NotApplicable,
            HostShopSeedPurchasePlanner.ClassifyBranch(bindings,Base("(O)912",-80)));
        foreach(var unsupported in new[]{
            Base() with {IsBuyback=true},Base() with {Currency=1},Base() with {ReadOnly=true},
            Base() with {HasOnPurchase=true},Base() with {HasTradeItem=true},Base() with {HasActionsOnPurchase=true},
            Base() with {HasSpecialPurchaseAction=true},
            Base() with {StorageShop=true},Base() with {HasSyncBacking=true},Base() with {IsRecipe=true},
            Base() with {HostMainPlayer=false},Base() with {MenuActive=false},Base() with {PlainSupportedType=false},
            Base() with {BigCraftable=true},Base() with {StandardShopMenu=false}
        })
            Assert.Equal(HostShopSeedBranchDecision.NotApplicable,
                HostShopSeedPurchasePlanner.ClassifyBranch(bindings,unsupported));
        // 已有 seed 映射但分类非种子的遗留物品属于接管后 fail-closed，不静默落回原版。
        Assert.Equal(HostShopSeedBranchDecision.Takeover,
            HostShopSeedPurchasePlanner.ClassifyBranch(bindings,Base() with {Category=-80}));
    }

    [Fact]
    public void InvalidMappingAndColorFlagFailBeforeCharge()
    {
        var fixture=new Fixture();
        var physical=new ShopPhysicalState();
        long revision=fixture.Store.Read().Revision;
        var badCategory=Plan(fixture,physical,Request(fixture,physical) with {Category=-80});
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,badCategory.Status);
        Assert.Equal("shop-seed-mapping-invalid",badCategory.ErrorCode);
        var missingColor=Plan(fixture,physical,Request(fixture,physical) with {IsColoredItem=true});
        Assert.Equal("shop-color-invalid",missingColor.ErrorCode);
        var unknownItem=Plan(fixture,physical,Request(fixture,physical) with {QualifiedItemId="(O)998"});
        Assert.Equal("shop-seed-mapping-invalid",unknownItem.ErrorCode);
        Assert.Equal(revision,fixture.Store.Read().Revision);
        Assert.Equal(500,physical.Money);
    }

    [Fact]
    public void FaultInjectionKeepsMoneyStockInventoryAndCoreConserved()
    {
        foreach(var fault in new[]{
            new Faults(FailMoney:true),new Faults(FailStock:true),new Faults(FailInventory:true),
            new Faults(FailVerify:true)
        })
        {
            var fixture=new Fixture();
            using var harness=new ShopHarness(fixture);
            var physical=new ShopPhysicalState{SyncedStock={["SeedShop/Global/offer-1"]=5}};
            var request=Request(fixture,physical,slot:0) with
            {
                MenuStock=3,SyncedKey="offer-1",SyncedStockBefore=5,UnitPrice=20,Money=500
            };
            var plan=Plan(fixture,physical,request);
            Assert.Equal(HostShopSeedPurchaseStatus.Prepared,plan.Status);
            var baseline=physical.Clone();
            var outcome=harness.Execute(plan,physical,fault);
            Assert.Equal(JointCommitStatus.RecoveryRequired,outcome.Status);
            Assert.Equal(500,physical.Money);
            Assert.Equal(5,physical.SyncedStock["SeedShop/Global/offer-1"]);
            Assert.Empty(physical.Snapshot.Slots);
            Assert.Equal(0L,fixture.Store.Read().Revision);
            Assert.Null(fixture.Store.Find(plan.TransactionId!));
            Assert.True(outcome.Journal!.TryConfirmRollback(outcome.Checkpoint,baseline.Snapshot,_=>true));
            Assert.Null(outcome.Journal.Read());
            var retry=Plan(fixture,physical,request);
            Assert.Equal(plan.MaterialId,retry.MaterialId);
            Assert.Equal(plan.Prepared!.CandidateJson,retry.Prepared!.CandidateJson);
            Commit(fixture,retry,harness,physical);
            Assert.Equal(480,physical.Money);
            Assert.Equal(2,physical.SyncedStock["SeedShop/Global/offer-1"]);
            Assert.Single(physical.Snapshot.Slots);
            Assert.Equal(1,fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(retry.MaterialId!)!.Quantity);
        }
    }

    [Fact]
    public void CoreCommitFailureRecoversFrozenCandidateWithoutDoublePhysicalApply()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState{SyncedStock={["SeedShop/Global/offer-1"]=3}};
        var request=Request(fixture,physical,slot:0) with {MenuStock=3,UnitPrice=20,Money=500};
        var plan=Plan(fixture,physical,request);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,plan.Status);
        var failing=new FaultingStore(fixture.Store){FailCommit=true};
        var checkpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        physical.Snapshot=plan.Baseline!;
        string journalPath=harness.NewJournalPath();
        var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
        int applyCalls=0;
        var adapter=new HostJointInventoryAdapter(plan.Baseline!,plan.InventoryPlan!,checkpoint,journal,
            ()=>physical.Snapshot,_=>{
                applyCalls++;
                // 复用失败注入测试中的真实补偿批次语义：物理写入一次成功。
                physical.Snapshot=GeneticInventoryValidation.TryProject(plan.Baseline!,plan.InventoryPlan!,out var next)
                    ?next!:physical.Snapshot;
                physical.Money=plan.MoneyAfter;
                physical.SyncedStock[plan.SyncedStockKey!]=plan.SyncedStockAfter!.Value;
                return PlayerSlotWriteStatus.Applied;
            });
        var coordinator=new JointInventoryTransaction(failing,adapter,journal.ForNext(checkpoint),fixture.Restore,
            intent=>HostShopPurchaseEvidenceCodec.MatchesIntent(plan.Evidence,intent));
        Assert.Equal(JointCommitStatus.RecoveryRequired,coordinator.Begin(plan.Prepared!,plan.InventoryPlan!));
        Assert.Equal(1,applyCalls);
        Assert.Equal(480,physical.Money);
        Assert.Equal(2,physical.SyncedStock["SeedShop/Global/offer-1"]);
        Assert.Single(physical.Snapshot.Slots);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Null(fixture.Store.Find(plan.TransactionId!));
        Assert.Equal(InventoryApplyState.Applied,journal.GetApplyState(plan.TransactionId!));
        Assert.True(HostShopPurchaseRecovery.Matches(plan.Evidence,true,physical.Money,physical.ReadStock));
        var reopenGate=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,reopenGate.Inspect(checkpoint));
        Assert.True(reopenGate.TryGetUnpersistedShopPurchaseStates(checkpoint,out int gateBoundary,
            out var gateStates));
        Assert.Equal(0,gateBoundary);
        Assert.Equal(InventoryApplyState.Applied,Assert.Single(gateStates).State);
        Assert.True(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.CheckpointBeforeIntent,
            gateStates.Select(item=>item.State).ToArray(),boundaryKnown:true));

        failing.FailCommit=false;
        var recovered=new JointInventoryTransaction(failing,adapter,journal,fixture.Restore,
            intent=>HostShopPurchaseEvidenceCodec.MatchesIntent(plan.Evidence,intent));
        Assert.Equal(JointCommitStatus.Committed,recovered.Recover());
        Assert.Equal(1,applyCalls);
        Assert.Equal(1L,fixture.Store.Read().Revision);
        Assert.NotNull(fixture.Store.Find(plan.TransactionId!));
        Assert.Equal(480,physical.Money);
        Assert.Single(physical.Snapshot.Slots);
        Assert.Equal(plan.MaterialId,fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(plan.MaterialId!)!.Record.MaterialId);
    }

    [Fact]
    public void JournalCompletionInterruptionConfirmsCommittedColoredPurchaseWithoutReplay()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState{SyncedStock={["SeedShop/Global/offer-1"]=2}};
        var red=new FlowerColor(255,0,0);
        var request=Request(fixture,physical,slot:0) with
        {
            MenuStock=2,UnitPrice=20,Money=500,IsColoredItem=true,ObservedFlowerColor=red
        };
        var plan=Plan(fixture,physical,request,resolver:Resolver("none","alt","stable"));
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,plan.Status);
        Assert.NotNull(plan.OutputFlowerColor);
        physical.Snapshot=plan.Baseline!;
        string checkpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        string journalPath=harness.NewJournalPath();
        var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
        var adapter=new HostJointInventoryAdapter(plan.Baseline!,plan.InventoryPlan!,checkpoint,journal,
            ()=>physical.Snapshot,_=>{
                physical.Snapshot=GeneticInventoryValidation.TryProject(plan.Baseline!,plan.InventoryPlan!,out var next)
                    ?next!:physical.Snapshot;
                physical.Money=plan.MoneyAfter;
                physical.SyncedStock[plan.SyncedStockKey!]=plan.SyncedStockAfter!.Value;
                return PlayerSlotWriteStatus.Applied;
            });
        var throwing=new ThrowingAfterCompleteJournal(journal.ForNext(checkpoint));
        var coordinator=new JointInventoryTransaction(fixture.Store,adapter,throwing,fixture.Restore,
            intent=>HostShopPurchaseEvidenceCodec.MatchesIntent(plan.Evidence,intent));
        Assert.Throws<IOException>(()=>coordinator.Begin(plan.Prepared!,plan.InventoryPlan!));
        Assert.NotNull(journal.Read());
        Assert.Equal(1L,fixture.Store.Read().Revision);
        Assert.NotNull(fixture.Store.Find(plan.TransactionId!));
        Assert.True(journal.CurrentShopPurchaseEvidence is not null);
        Assert.True(HostShopPurchaseRecovery.Matches(journal.CurrentShopPurchaseEvidence,true,physical.Money,
            physical.ReadStock));

        string saved=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var reopened=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
        Assert.Equal(HostRecoveryStatus.CheckpointMatches,reopened.Inspect(saved));
        Assert.True(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.CheckpointMatches,null,false));
        Assert.True(reopened.TryConfirmJointCommit(fixture.Core,saved,physical.Snapshot,_=>true,
            history=>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,true),()=>true,
            committedPlayerContainerId:PlayerContainer));
        Assert.Null(reopened.Read());
        Assert.Equal(480,physical.Money);
        Assert.Single(physical.Snapshot.Slots);
        Assert.Equal(red,Assert.Single(plan.InventoryPlan!.Changes).OutputFlowerColor);
    }

    [Fact]
    public void ConsecutivePurchasesKeepDistinctIdentitiesAndBoundaryRecoveryUsesFirstUnpersistedEvidence()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState{SyncedStock={["SeedShop/Global/offer-1"]=10}};
        string journalPath=harness.NewJournalPath();
        var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);

        // 第一笔：库存 10 -> 9，金币 500 -> 480，材料写入 0 号槽。
        var first=Plan(fixture,physical,Request(fixture,physical,slot:0) with
        {
            MenuStock=10,UnitPrice=20,Money=500
        });
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,first.Status);
        string checkpoint0=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        physical.Snapshot=first.Baseline!;
        var scope1=journal.ForNext(checkpoint0);
        var adapter1=new HostJointInventoryAdapter(first.Baseline!,first.InventoryPlan!,checkpoint0,journal,
            ()=>physical.Snapshot,plan=>ApplyCompletePlan(first,physical));
        var coord1=new JointInventoryTransaction(fixture.Store,adapter1,scope1,fixture.Restore,
            intent=>HostShopPurchaseEvidenceCodec.MatchesIntent(first.Evidence,intent));
        Assert.Equal(JointCommitStatus.Committed,coord1.Begin(first.Prepared!,first.InventoryPlan!));
        scope1.Complete(first.TransactionId!);
        var afterFirst=physical.Clone();
        string checkpointAfterFirst=TransactionCheckpointCodec.Encode(fixture.Store.Export());

        // 第二笔追加到同一日志：库存 9 -> 8，金币 480 -> 460，材料写入 1 号槽。
        var secondScan=ScanPhysical(fixture,physical);
        var secondRequest=Request(fixture,physical,slot:1) with
        {
            MenuStock=9,UnitPrice=20,Money=physical.Money,
            SyncedStockBefore=physical.ReadStock("SeedShop/Global/offer-1")
        };
        var second=HostShopSeedPurchasePlanner.Prepare(fixture.Core,fixture.Store,secondScan.Baseline,
            secondScan.Observations,fixture.Secret,secondRequest,_=>true,null);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,second.Status);
        Assert.Equal(480,second.MoneyBefore);
        Assert.Equal(460,second.MoneyAfter);
        Assert.Equal(8,second.StockAfter);
        physical.Snapshot=second.Baseline!;
        var scope2=journal.ForNext(checkpointAfterFirst);
        var adapter2=new HostJointInventoryAdapter(second.Baseline!,second.InventoryPlan!,checkpointAfterFirst,journal,
            ()=>physical.Snapshot,plan=>ApplyCompletePlan(second,physical));
        var coord2=new JointInventoryTransaction(fixture.Store,adapter2,scope2,fixture.Restore,
            intent=>HostShopPurchaseEvidenceCodec.MatchesIntent(second.Evidence,intent));
        Assert.Equal(JointCommitStatus.Committed,coord2.Begin(second.Prepared!,second.InventoryPlan!));
        scope2.Complete(second.TransactionId!);
        Assert.NotEqual(first.MaterialId,second.MaterialId);
        Assert.NotEqual(first.TransactionId,second.TransactionId);
        Assert.Equal(460,physical.Money);
        Assert.Equal(2,physical.Snapshot.Slots.Count);
        Assert.Equal(2,journal.IntentCount);

        // 存档停在第一笔之后：日志尾项证据前态应匹配第一笔后状态，不误用整链路尾项校验。
        Assert.True(journal.TryGetFirstUnpersistedShopPurchaseEvidence(checkpointAfterFirst,out int boundary,
            out var tailEvidence));
        Assert.Equal(1,boundary);
        Assert.NotNull(tailEvidence);
        Assert.Equal(second.TransactionId,tailEvidence!.TransactionId);
        Assert.True(HostShopPurchaseRecovery.Matches(tailEvidence,false,afterFirst.Money,afterFirst.ReadStock));
        Assert.Equal(afterFirst.Money,tailEvidence.MoneyBefore);
        Assert.Equal(9,afterFirst.ReadStock("SeedShop/Global/offer-1"));
        Assert.False(HostShopPurchaseRecovery.Matches(tailEvidence,false,physical.Money,physical.ReadStock));
        Assert.True(journal.TryConfirmSavedBatchBoundary(fixture.Core,()=>checkpointAfterFirst,
            ()=>afterFirst.Snapshot,_=>true,PlayerContainer,()=>true,out int retained));
        Assert.Equal(1,retained);
        Assert.Equal(1,journal.IntentCount);

        // 保留的第一笔历史仍可随第一笔存档边界确认并清理日志。
        var reopened=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
        Assert.True(reopened.TryConfirmJointCommit(fixture.Core,checkpointAfterFirst,afterFirst.Snapshot,_=>true,
            history=>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,true),()=>true,
            committedPlayerContainerId:PlayerContainer));
        Assert.Null(reopened.Read());

        static PlayerSlotWriteStatus ApplyCompletePlan(HostShopSeedPurchasePlan plan,ShopPhysicalState state)
        {
            if(!GeneticInventoryValidation.TryProject(plan.Baseline!,plan.InventoryPlan!,out var next)||next==null)
                return PlayerSlotWriteStatus.Rejected;
            state.Snapshot=next;
            state.Money=plan.MoneyAfter;
            if(plan.FiniteStock)state.SyncedStock[plan.SyncedStockKey!]=plan.SyncedStockAfter!.Value;
            return PlayerSlotWriteStatus.Applied;
        }
    }

    [Fact]
    public void DuplicateCommittedSubmissionDoesNotRepeatChargeAndIndependentPurchaseUsesFreshIdentity()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState{SyncedStock={["SeedShop/Global/offer-1"]=5}};
        var request=Request(fixture,physical,slot:0) with
        {
            MenuStock=5,UnitPrice=20,Money=500
        };
        var first=Plan(fixture,physical,request);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,first.Status);
        var firstResult=harness.Execute(first,physical);
        Assert.Equal(JointCommitStatus.Committed,firstResult.Status);
        Assert.Equal(1,firstResult.ApplyAttempts);
        int receipts=fixture.Store.Export().Receipts.Count;
        long revision=fixture.Store.Read().Revision;
        int money=physical.Money;
        int stock=physical.SyncedStock["SeedShop/Global/offer-1"];

        // 同一已提交事务的重复回调/重放：Core 回执存在，联合入口拒绝且不再触碰物理状态。
        bool duplicateApplied=false;
        string attemptCheckpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var duplicateJournal=new HostJointRecoveryJournal(harness.NewJournalPath(),fixture.SaveId);
        var duplicateAdapter=new HostJointInventoryAdapter(first.Baseline!,first.InventoryPlan!,
            attemptCheckpoint,duplicateJournal,()=>physical.Snapshot,_=>{
                duplicateApplied=true;
                return PlayerSlotWriteStatus.Applied;
            });
        var duplicateCoordinator=new JointInventoryTransaction(fixture.Store,duplicateAdapter,
            duplicateJournal.ForNext(attemptCheckpoint),fixture.Restore,
            intent=>HostShopPurchaseEvidenceCodec.MatchesIntent(first.Evidence,intent));
        Assert.NotEqual(JointCommitStatus.Committed,
            duplicateCoordinator.Begin(first.Prepared!,first.InventoryPlan!));
        Assert.False(duplicateApplied);
        Assert.Null(duplicateJournal.Read());
        Assert.Equal(revision,fixture.Store.Read().Revision);
        Assert.Equal(receipts,fixture.Store.Export().Receipts.Count);
        Assert.Equal(money,physical.Money);
        Assert.Equal(stock,physical.SyncedStock["SeedShop/Global/offer-1"]);
        Assert.Single(physical.Snapshot.Slots);
        var replay=new CoreTransactions(fixture.Store,fixture.Restore).Commit(first.Prepared!);
        Assert.Equal(TransactionStatus.Reused,replay.Status);
        Assert.Equal(first.MaterialId,fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(first.MaterialId!)!.Record.MaterialId);

        // 第二笔独立合法购买不被旧回执误判为 Reused：使用下一空闲槽与新的材料/事务身份。
        var second=Plan(fixture,physical,Request(fixture,physical,slot:1) with
        {
            MenuStock=4,UnitPrice=20,Money=physical.Money,SyncedStockBefore=4
        });
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,second.Status);
        Assert.NotEqual(first.MaterialId,second.MaterialId);
        Assert.NotEqual(first.TransactionId,second.TransactionId);
        Assert.Equal(first.BatchKey,second.BatchKey);
        Commit(fixture,second,harness,physical);
        Assert.Equal(460,physical.Money);
        Assert.Equal(3,physical.SyncedStock["SeedShop/Global/offer-1"]);
        Assert.Equal(2,physical.Snapshot.Slots.Count);
        Assert.Equal(2,fixture.Store.Export().Receipts.Count);
        Assert.NotNull(fixture.Store.Find(first.TransactionId!));
        Assert.NotNull(fixture.Store.Find(second.TransactionId!));
    }

    [Fact]
    public void RecoveryEvidenceRejectsTamperedMoneyStockAndPlan()
    {
        var fixture=new Fixture();
        var physical=new ShopPhysicalState{SyncedStock={["SeedShop/Global/offer-1"]=5}};
        var request=Request(fixture,physical,slot:0) with
        {
            MenuStock=5,SyncedKey="offer-1",SyncedStockBefore=5,UnitPrice=20,Money=500
        };
        var plan=Plan(fixture,physical,request);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,plan.Status);
        var evidence=plan.Evidence!;
        int? Before(string key)=>physical.ReadStock(key);
        int? After(string key)=>physical.SyncedStock.ContainsKey(key)?4:(int?)null;
        Assert.True(HostShopPurchaseRecovery.Matches(evidence,false,500,Before));
        Assert.True(HostShopPurchaseRecovery.Matches(evidence,true,480,After));
        Assert.False(HostShopPurchaseRecovery.Matches(evidence,false,499,Before));
        Assert.False(HostShopPurchaseRecovery.Matches(evidence,true,480,Before));
        Assert.False(HostShopPurchaseRecovery.Matches(evidence,false,500,null));
        Assert.False(HostShopPurchaseRecovery.Matches(evidence with {MoneyAfter=479},true,480,After));
        Assert.False(HostShopPurchaseRecovery.Matches(evidence with {SyncedStockAfter=1},true,480,After));
        var intent=new JointInventoryIntent(plan.Prepared!,plan.InventoryPlan!);
        Assert.True(HostShopPurchaseEvidenceCodec.MatchesIntent(evidence,intent));
        Assert.False(HostShopPurchaseEvidenceCodec.MatchesIntent(evidence with {MoneyAfter=499},intent));
        Assert.False(HostShopPurchaseEvidenceCodec.MatchesIntent(evidence with {TotalCost=21},intent));
        Assert.False(HostShopPurchaseEvidenceCodec.MatchesIntent(evidence with {SyncedStockAfter=1},intent));
        Assert.False(HostShopPurchaseEvidenceCodec.MatchesIntent(evidence with {FlowerColorR=255},intent));
        Assert.False(HostShopPurchaseEvidenceCodec.MatchesIntent(evidence with {BatchKey="bad"},intent));
        // 非受管商品证据/原生始祖事件缺少商店属性时不会被当作商店证据。
        Assert.False(HostShopPurchaseEvidenceCodec.MentionsShopPurchase("core.material.founder.registered",
            JsonSerializer.Serialize(new{
                SpeciesId=fixture.SpeciesId,Address=Slot(0),Quantity=1,PhysicalFingerprint="fp"
            })));
    }

    [Fact]
    public void MoneyAndStockRollbackFailureLeavesUnprovableStateForQuarantine()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState{SyncedStock={["SeedShop/Global/offer-1"]=5}};
        var request=Request(fixture,physical,slot:0) with
        {
            MenuStock=5,SyncedKey="offer-1",UnitPrice=20,Money=500
        };
        var plan=Plan(fixture,physical,request);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,plan.Status);
        // 库存/库存扣减/金币应用后最终核验失败，且金币回滚失败：其余变更被补偿，但金币状态不再可证明为before/after。
        var outcome=harness.Execute(plan,physical,new Faults(FailVerify:true,FailMoneyRollback:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,outcome.Status);
        Assert.Empty(physical.Snapshot.Slots);
        Assert.Equal(480,physical.Money);
        Assert.Equal(5,physical.SyncedStock["SeedShop/Global/offer-1"]);
        Assert.False(HostShopPurchaseRecovery.Matches(plan.Evidence,false,physical.Money,physical.ReadStock));
        Assert.False(HostShopPurchaseRecovery.Matches(plan.Evidence,true,physical.Money,physical.ReadStock));
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Null(fixture.Store.Find(plan.TransactionId!));
    }

    [Fact]
    public void CompatibleBoundStackPurchasePrefersCapacityThenRemainderAndConservesQuantity()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var resolver=Mapped("stable");
        var existing=SeedExisting(fixture,harness,physical,slot:1,quantity:4,resolver:resolver);
        Assert.Equal(420,physical.Money);
        Assert.Equal("A:A,A|B:B,B",GenesKey(fixture,existing.MaterialId!));

        // 0 号空槽更靠前，但兼容堆叠优先；1 号已有堆叠容量 2，剩余 3 进入空槽。
        var slots=new[]{EmptySlot(0),MaterialSlot(1,existing.MaterialId!,4,true,6)};
        var plan=PlanMulti(fixture,physical,slots,
            request=>request with {RequestedSets=5,UnitPrice=20,Money=physical.Money},resolver);
        Assert.True(plan.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={plan.Status} error={plan.ErrorCode}");
        Assert.Equal(5,plan.ActualQuantity);
        Assert.Equal(100,plan.TotalCost);
        Assert.Equal(320,plan.MoneyAfter);
        Assert.Equal(2,plan.Allocations.Count);
        var merge=plan.Allocations[0];
        Assert.True(merge.Merge);
        Assert.Equal(Slot(1),merge.Address);
        Assert.Equal(existing.MaterialId,merge.BaselineMaterialId);
        Assert.Equal(4,merge.BaselineQuantity);
        Assert.Equal(2,merge.TransferredQuantity);
        Assert.Equal(6,merge.OutputQuantity);
        Assert.NotEqual(existing.MaterialId,merge.OutputMaterialId);
        Assert.NotEqual(plan.MaterialId,merge.OutputMaterialId);
        var leftover=plan.Allocations[1];
        Assert.False(leftover.Merge);
        Assert.Equal(Slot(0),leftover.Address);
        Assert.Equal(plan.MaterialId,leftover.OutputMaterialId);
        Assert.Equal(3,leftover.OutputQuantity);
        Assert.Equal(3,leftover.TransferredQuantity);
        Assert.Equal(plan.ActualQuantity,plan.Allocations.Sum(item=>(long)item.TransferredQuantity));
        Assert.Equal(new[]{Slot(1),Slot(0)},plan.InventoryPlan!.Changes.Select(change=>change.Address).ToArray());
        Assert.Null(plan.InventoryPlan.Changes[0].OutputFlowerColor);
        Assert.NotNull(plan.Evidence!.Allocations);
        Assert.Equal(2,plan.Evidence.Allocations!.Length);
        var intent=new JointInventoryIntent(plan.Prepared!,plan.InventoryPlan!);
        Assert.True(HostShopPurchaseEvidenceCodec.MatchesIntent(plan.Evidence,intent));
        Assert.True(HostShopPurchaseEvidenceCodec.TryReadFromIntent(intent,out var parsed));
        Assert.Equal(2,parsed!.Allocations!.Length);

        var outcome=harness.Execute(plan,physical);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        Assert.Equal(1,outcome.ApplyAttempts);
        Assert.Equal(320,physical.Money);
        Assert.Equal(2,physical.Snapshot.Slots.Count);
        Assert.Equal(merge.OutputMaterialId,physical.Snapshot.Slots.Single(slot=>slot.Address==Slot(1)).MaterialId);
        Assert.Equal(6,physical.Snapshot.Slots.Single(slot=>slot.Address==Slot(1)).Quantity);
        Assert.Equal(plan.MaterialId,physical.Snapshot.Slots.Single(slot=>slot.Address==Slot(0)).MaterialId);
        Assert.Equal(3,physical.Snapshot.Slots.Single(slot=>slot.Address==Slot(0)).Quantity);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.consumed",state.Lifecycle.Find(existing.MaterialId!)!.State);
        Assert.Equal(6,state.Lifecycle.Find(merge.OutputMaterialId)!.Quantity);
        Assert.Equal("core.active",state.Lifecycle.Find(merge.OutputMaterialId)!.State);
        Assert.Equal(3,state.Lifecycle.Find(plan.MaterialId!)!.Quantity);
        Assert.Equal("core.active",state.Lifecycle.Find(plan.MaterialId!)!.State);
        // 合并产物保持所有来源基因型且形成独立混合家系身份，数量 4+2 守恒。
        Assert.Equal("A:A,A|B:B,B",GenesKey(fixture,merge.OutputMaterialId));
        Assert.Equal("A:A,A|B:B,B",GenesKey(fixture,plan.MaterialId!));
        Assert.NotEqual(state.Lifecycle.Find(merge.OutputMaterialId)!.Record.Lineage,
            state.Lifecycle.Find(plan.MaterialId!)!.Record.Lineage);
    }

    [Fact]
    public void FullBagAllowsOnlyCompatibleCapacityAndRejectsBeforeChargeWhenInsufficient()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var resolver=Mapped("stable");
        var existing=SeedExisting(fixture,harness,physical,slot:0,quantity:4,resolver:resolver);
        var fullSlots=new[]{MaterialSlot(0,existing.MaterialId!,4,true,6),UnmanagedSlot(1)};
        long revision=fixture.Store.Read().Revision;
        int receipts=fixture.Store.Export().Receipts.Count;
        int money=physical.Money;

        // 满包且兼容容量 2 不足以容纳请求 3：扣款/修订/回执/库存前均拒绝，不静默减量。
        var insufficient=PlanMulti(fixture,physical,fullSlots,
            request=>request with {RequestedSets=3,UnitPrice=20,Money=physical.Money},resolver);
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,insufficient.Status);
        Assert.Equal("shop-inventory-full",insufficient.ErrorCode);
        Assert.Equal(revision,fixture.Store.Read().Revision);
        Assert.Equal(receipts,fixture.Store.Export().Receipts.Count);
        Assert.Equal(money,physical.Money);
        Assert.Single(physical.Snapshot.Slots);

        var purchase=PlanMulti(fixture,physical,fullSlots,
            request=>request with {RequestedSets=2,UnitPrice=20,Money=physical.Money},resolver);
        Assert.True(purchase.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={purchase.Status} error={purchase.ErrorCode}");
        Assert.Single(purchase.Allocations);
        Assert.True(purchase.Allocations[0].Merge);
        Assert.Equal(2,purchase.Allocations[0].TransferredQuantity);
        Assert.Equal(6,purchase.Allocations[0].OutputQuantity);
        Assert.Equal(physical.Money-40,purchase.MoneyAfter);
        var outcome=harness.Execute(purchase,physical);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        Assert.Equal(380,physical.Money);
        Assert.Single(physical.Snapshot.Slots);
        Assert.Equal(purchase.Allocations[0].OutputMaterialId,
            physical.Snapshot.Slots.Single().MaterialId);
        Assert.Equal(6,physical.Snapshot.Slots.Single().Quantity);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.consumed",state.Lifecycle.Find(purchase.MaterialId!)!.State);
        Assert.Equal("core.consumed",state.Lifecycle.Find(existing.MaterialId!)!.State);
        Assert.Equal(6,state.Lifecycle.Find(purchase.Allocations[0].OutputMaterialId)!.Quantity);

        // 兼容堆叠已满且仍无空槽：再次购买必须在扣款前拒绝。
        string outputId=purchase.Allocations[0].OutputMaterialId;
        var fullSlotsAfter=new[]{MaterialSlot(0,outputId,6,true,6),UnmanagedSlot(1)};
        long revisionAfter=fixture.Store.Read().Revision;
        int moneyAfter=physical.Money;
        var rejected=PlanMulti(fixture,physical,fullSlotsAfter,
            request=>request with {RequestedSets=1,UnitPrice=20,Money=physical.Money},resolver);
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,rejected.Status);
        Assert.Equal("shop-inventory-full",rejected.ErrorCode);
        Assert.Equal(revisionAfter,fixture.Store.Read().Revision);
        Assert.Equal(moneyAfter,physical.Money);
    }

    [Fact]
    public void CompatibleMergesAcrossMultipleStacksWhenBagFull()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var resolver=Mapped("stable");
        var first=SeedExisting(fixture,harness,physical,slot:0,quantity:4,resolver:resolver);
        var second=SeedExisting(fixture,harness,physical,slot:1,quantity:3,resolver:resolver);
        var slots=new[]
        {
            MaterialSlot(0,first.MaterialId!,4,true,6),
            MaterialSlot(1,second.MaterialId!,3,true,5)
        };
        long revision=fixture.Store.Read().Revision;
        int money=physical.Money;
        var insufficient=PlanMulti(fixture,physical,slots,
            request=>request with {RequestedSets=5,UnitPrice=20,Money=physical.Money},resolver);
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,insufficient.Status);
        Assert.Equal("shop-inventory-full",insufficient.ErrorCode);
        Assert.Equal(revision,fixture.Store.Read().Revision);
        Assert.Equal(money,physical.Money);

        var plan=PlanMulti(fixture,physical,slots,
            request=>request with {RequestedSets=4,UnitPrice=20,Money=physical.Money},resolver);
        Assert.True(plan.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={plan.Status} error={plan.ErrorCode}");
        Assert.Equal(2,plan.Allocations.Count);
        Assert.All(plan.Allocations,item=>Assert.True(item.Merge));
        Assert.Equal(new[]{2,2},plan.Allocations.Select(item=>item.TransferredQuantity).ToArray());
        Assert.Equal(new[]{6,5},plan.Allocations.Select(item=>item.OutputQuantity).ToArray());
        Assert.Equal(4,plan.Allocations.Sum(item=>item.TransferredQuantity));
        Assert.Equal(physical.Money-80,plan.MoneyAfter);
        var outcome=harness.Execute(plan,physical);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        Assert.Equal(280,physical.Money);
        Assert.Equal(2,physical.Snapshot.Slots.Count);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.consumed",state.Lifecycle.Find(plan.MaterialId!)!.State);
        Assert.Equal("core.consumed",state.Lifecycle.Find(first.MaterialId!)!.State);
        Assert.Equal("core.consumed",state.Lifecycle.Find(second.MaterialId!)!.State);
        foreach(var allocation in plan.Allocations)
        {
            Assert.Equal(allocation.OutputQuantity,state.Lifecycle.Find(allocation.OutputMaterialId)!.Quantity);
            Assert.Equal("core.active",state.Lifecycle.Find(allocation.OutputMaterialId)!.State);
        }
    }

    [Fact]
    public void IncompatibleRuntimeOrCoreStackIsNeverMergedAndHostStackContractMatchesA2Rules()
    {
        // 运行时堆叠条件不满足时，即使基因型相同也不能合并。
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var resolver=Mapped("stable");
        var existing=SeedExisting(fixture,harness,physical,slot:0,quantity:4,resolver:resolver);
        var runtimeIncompatible=PlanMulti(fixture,physical,
            new[]{MaterialSlot(0,existing.MaterialId!,4,false),EmptySlot(1)},
            request=>request with {RequestedSets=2,UnitPrice=20,Money=physical.Money},resolver);
        Assert.True(runtimeIncompatible.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={runtimeIncompatible.Status} error={runtimeIncompatible.ErrorCode}");
        Assert.Single(runtimeIncompatible.Allocations);
        Assert.False(runtimeIncompatible.Allocations[0].Merge);
        Assert.Equal(Slot(1),runtimeIncompatible.Allocations[0].Address);
        Assert.Equal(new[]{Slot(1)},runtimeIncompatible.InventoryPlan!.Changes.Select(change=>change.Address).ToArray());
        Assert.Equal(JointCommitStatus.Committed,harness.Execute(runtimeIncompatible,physical).Status);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.active",state.Lifecycle.Find(existing.MaterialId!)!.State);
        Assert.Equal(4,state.Lifecycle.Find(existing.MaterialId!)!.Quantity);

        // 运行时兼容但遗传记录不满足完整 A2 SameGenotype 合并规则时也不能合并。
        var coreFixture=new Fixture();
        using var coreHarness=new ShopHarness(coreFixture);
        var corePhysical=new ShopPhysicalState();
        var alt=SeedExisting(coreFixture,coreHarness,corePhysical,slot:0,quantity:4,resolver:Mapped("alt"));
        Assert.Equal("A:a,a|B:b,b",GenesKey(coreFixture,alt.MaterialId!));
        var noSpace=PlanMulti(coreFixture,corePhysical,
            new[]{MaterialSlot(0,alt.MaterialId!,4,true),UnmanagedSlot(1)},
            request=>request with {RequestedSets=2,UnitPrice=20,Money=corePhysical.Money},Mapped("stable"));
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,noSpace.Status);
        Assert.Equal("shop-inventory-full",noSpace.ErrorCode);
        var separate=PlanMulti(coreFixture,corePhysical,
            new[]{MaterialSlot(0,alt.MaterialId!,4,true),EmptySlot(1)},
            request=>request with {RequestedSets=2,UnitPrice=20,Money=corePhysical.Money},Mapped("stable"));
        Assert.True(separate.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={separate.Status} error={separate.ErrorCode}");
        Assert.Single(separate.Allocations);
        Assert.False(separate.Allocations[0].Merge);
        Assert.Equal(JointCommitStatus.Committed,coreHarness.Execute(separate,corePhysical).Status);
        var coreState=coreFixture.Restore(coreFixture.Store.Read())!;
        Assert.Equal("core.active",coreState.Lifecycle.Find(alt.MaterialId!)!.State);
        Assert.Equal("A:a,a|B:b,b",GenesKey(coreFixture,alt.MaterialId!));
        Assert.Equal("A:A,A|B:B,B",GenesKey(coreFixture,separate.MaterialId!));

        // 复用完整 A2 兼容规则：忽略材料绑定键，但保留类型、花色、品质、非遗传 ModData、原版堆叠条件。
        var a=new HostStackView(true,"StardewValley.Object",ItemId,"Seed",0,null,"",999,
            new[]{new KeyValuePair<string,string>(HostStackContract.MaterialBindingKey,"binding-a")});
        var b=a with {ModData=new[]{new KeyValuePair<string,string>(HostStackContract.MaterialBindingKey,"binding-b")}};
        Assert.True(HostStackContract.IsMergeCompatible(a,b,true));
        Assert.False(HostStackContract.IsMergeCompatible(a,b,false));
        Assert.False(HostStackContract.IsMergeCompatible(a,a,true,sameReference:true));
        Assert.False(HostStackContract.IsMergeCompatible(a,a with {Color=0xFF0000FF},true));
        Assert.False(HostStackContract.IsMergeCompatible(a,a with {Quality=1},true));
        Assert.False(HostStackContract.IsMergeCompatible(a,a with
        {
            ModData=new[]{
                new KeyValuePair<string,string>(HostStackContract.MaterialBindingKey,"binding-a"),
                new KeyValuePair<string,string>("custom","value")}
        },true));
        Assert.False(HostStackContract.IsMergeCompatible(a,a with {RuntimeType="StardewValley.Objects.ColoredObject"},true));
        Assert.False(HostStackContract.IsMergeCompatible(a with {Supported=false},b,true));
    }

    [Fact]
    public void MultiSlotFailureRollsBackExistingStackAndEvidenceRejectsTampering()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        const string syncKey="SeedShop/Global/offer-1";
        var physical=new ShopPhysicalState{SyncedStock={[syncKey]=7}};
        var resolver=Mapped("stable");
        var existing=SeedExisting(fixture,harness,physical,slot:0,quantity:4,resolver:resolver);
        var slots=new[]{MaterialSlot(0,existing.MaterialId!,4,true,6),EmptySlot(1)};
        HostShopSeedPurchaseRequest Configure(HostShopSeedPurchaseRequest request)=>request with
        {
            RequestedSets=5,UnitPrice=20,Money=physical.Money,MenuStock=10
        };
        var plan=PlanMulti(fixture,physical,slots,Configure,resolver);
        Assert.True(plan.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={plan.Status} error={plan.ErrorCode}");
        Assert.True(plan.FiniteStock);
        Assert.Equal(5,plan.StockAfter);
        Assert.Equal(7,plan.SyncedStockBefore);
        Assert.Equal(5,plan.SyncedStockAfter);
        var baseline=physical.Clone();
        long revision=fixture.Store.Read().Revision;
        int receipts=fixture.Store.Export().Receipts.Count;
        var outcome=harness.Execute(plan,physical,new Faults(FailMoney:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,outcome.Status);
        Assert.Equal(1,outcome.ApplyAttempts);
        Assert.Equal(baseline.Money,physical.Money);
        Assert.Equal(7,physical.SyncedStock[syncKey]);
        Assert.Single(physical.Snapshot.Slots);
        Assert.Equal(existing.MaterialId,physical.Snapshot.Slots.Single().MaterialId);
        Assert.Equal(4,physical.Snapshot.Slots.Single().Quantity);
        Assert.Equal(revision,fixture.Store.Read().Revision);
        Assert.Equal(receipts,fixture.Store.Export().Receipts.Count);
        Assert.Null(fixture.Store.Find(plan.TransactionId!));
        Assert.True(outcome.Journal!.TryConfirmRollback(outcome.Checkpoint,baseline.Snapshot,_=>true));
        Assert.Null(outcome.Journal.Read());

        // 回滚后重试得到同一冻结候选并成功应用多槽合并/新增槽，证据完整对应。
        var retry=PlanMulti(fixture,physical,slots,Configure,resolver);
        Assert.True(retry.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={retry.Status} error={retry.ErrorCode}");
        Assert.Equal(plan.MaterialId,retry.MaterialId);
        Assert.Equal(plan.TransactionId,retry.TransactionId);
        Assert.Equal(plan.TransactionFingerprint,retry.TransactionFingerprint);
        Assert.Equal(plan.Prepared!.CandidateJson,retry.Prepared!.CandidateJson);
        Assert.Equal(plan.Allocations,retry.Allocations);
        var committed=harness.Execute(retry,physical);
        Assert.Equal(JointCommitStatus.Committed,committed.Status);
        Assert.Equal(320,physical.Money);
        Assert.Equal(5,physical.SyncedStock[syncKey]);
        Assert.Equal(5,retry.StockAfter);
        Assert.Equal(2,physical.Snapshot.Slots.Count);
        string saved=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        Assert.True(committed.Journal!.TryConfirmJointCommit(fixture.Core,saved,physical.Snapshot,_=>true,
            history=>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,true),()=>true,
            committedPlayerContainerId:PlayerContainer));
        Assert.Null(committed.Journal.Read());

        // 任意分配证据篡改即使匹配事件载荷与计划结构也必须拒绝。
        var evidence=retry.Evidence!;
        var allocations=evidence.Allocations!;
        var intent=new JointInventoryIntent(retry.Prepared!,retry.InventoryPlan!);
        Assert.True(HostShopPurchaseEvidenceCodec.MatchesIntent(evidence,intent));
        JointInventoryIntent WithPayload(HostShopPurchaseEvidence tampered)
        {
            string payload=HostShopPurchaseEvidenceCodec.SerializeEvent(tampered);
            var core=retry.Prepared! with
            {
                Events=Array.AsReadOnly(new[]{new GeneticEventDraft(
                    HostShopPurchaseEvidenceCodec.EventType,retry.MaterialId!,payload)})
            };
            return new JointInventoryIntent(core,retry.InventoryPlan!);
        }
        var tamperedCases=new[]
        {
            evidence with {Allocations=new[]{allocations[1],allocations[0]}},
            evidence with {Allocations=new[]{allocations[0]}},
            evidence with {Allocations=new[]{allocations[0] with {TransferredQuantity=1}}},
            evidence with {Allocations=new[]{allocations[0],allocations[1] with {OutputQuantity=2}}},
            evidence with {Allocations=new[]{allocations[0] with {BaselineMaterialId="forged"},allocations[1]}},
            evidence with {Allocations=new[]{allocations[0],allocations[1] with {OutputMaterialId="forged"}}}
        };
        foreach(var tampered in tamperedCases)
        {
            var tamperedIntent=WithPayload(tampered);
            Assert.False(HostShopPurchaseEvidenceCodec.MatchesIntent(tampered,tamperedIntent));
            Assert.False(HostShopPurchaseEvidenceCodec.TryReadFromIntent(tamperedIntent,out _));
        }
        // 交换分配与计划变更顺序但保留一致结构：新增槽不在尾部必须拒绝。
        var reorderedEvidence=evidence with
        {
            Address=Slot(1),
            Allocations=new[]{allocations[1],allocations[0]}
        };
        var reorderedChanges=retry.InventoryPlan!.Changes.Reverse().ToArray();
        var reorderedPlan=new GeneticInventoryPlan(retry.InventoryPlan.TransactionId,
            retry.InventoryPlan.AdapterId,retry.InventoryPlan.ExpectedRevision,
            Array.AsReadOnly(reorderedChanges));
        Assert.False(HostShopPurchaseEvidenceCodec.MatchesIntent(reorderedEvidence,
            WithPayload(reorderedEvidence) with {Inventory=reorderedPlan}));
    }

    [Fact]
    public void ConsecutiveCompatiblePurchasesUseIndependentIdentities()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var resolver=Mapped("stable");
        var existing=SeedExisting(fixture,harness,physical,slot:0,quantity:2,resolver:resolver);
        var first=PlanMulti(fixture,physical,new[]{MaterialSlot(0,existing.MaterialId!,2,true,10)},
            request=>request with {RequestedSets=3,UnitPrice=20,Money=physical.Money},resolver);
        Assert.True(first.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={first.Status} error={first.ErrorCode}");
        Assert.Equal(JointCommitStatus.Committed,harness.Execute(first,physical).Status);
        string firstOutput=first.Allocations.Single().OutputMaterialId;
        Assert.Equal(5,physical.Snapshot.Slots.Single().Quantity);
        Assert.Equal(firstOutput,physical.Snapshot.Slots.Single().MaterialId);

        var second=PlanMulti(fixture,physical,new[]{MaterialSlot(0,firstOutput,5,true,10)},
            request=>request with {RequestedSets=4,UnitPrice=20,Money=physical.Money},resolver);
        Assert.True(second.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={second.Status} error={second.ErrorCode}");
        Assert.Equal(JointCommitStatus.Committed,harness.Execute(second,physical).Status);
        string secondOutput=second.Allocations.Single().OutputMaterialId;
        Assert.Equal(9,physical.Snapshot.Slots.Single().Quantity);
        Assert.Equal(secondOutput,physical.Snapshot.Slots.Single().MaterialId);
        Assert.Equal(320,physical.Money);
        Assert.Equal(first.BatchKey,second.BatchKey);
        Assert.NotEqual(first.TransactionId,second.TransactionId);
        Assert.NotEqual(first.MaterialId,second.MaterialId);
        Assert.NotEqual(firstOutput,secondOutput);
        Assert.NotEqual(firstOutput,second.MaterialId);
        Assert.All(new[]{firstOutput,secondOutput,second.MaterialId},id=>Assert.False(string.IsNullOrWhiteSpace(id)));
        Assert.Equal("A:A,A|B:B,B",GenesKey(fixture,secondOutput));
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.consumed",state.Lifecycle.Find(existing.MaterialId!)!.State);
        Assert.Equal("core.consumed",state.Lifecycle.Find(firstOutput)!.State);
        Assert.Equal("core.consumed",state.Lifecycle.Find(first.MaterialId!)!.State);
        Assert.Equal("core.consumed",state.Lifecycle.Find(second.MaterialId!)!.State);
        Assert.Equal("core.active",state.Lifecycle.Find(secondOutput)!.State);
        Assert.Equal(9,state.Lifecycle.Find(secondOutput)!.Quantity);
        Assert.Equal(3,fixture.Store.Export().Receipts.Count);
    }

    [Fact]
    public void MissingSyncedStockKeyFinitePurchaseRollbackAndConsecutiveSoldOut()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        const string key="SeedShop/Global/offer-1";
        Assert.Null(physical.ReadStock(key));
        HostShopSeedPurchaseRequest Configure(HostShopSeedPurchaseRequest request,int sets,int stock,int money)=>
            request with
            {
                RequestedSets=sets,ItemStackPerSet=1,UnitPrice=20,Money=money,MenuStock=stock,
                SyncedKey="offer-1",SyncedStockAvailable=true
            };
        var slots=new[]{EmptySlot(0)};
        var plan=PlanMulti(fixture,physical,slots,request=>Configure(request,2,3,500));
        Assert.True(plan.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={plan.Status} error={plan.ErrorCode}");
        Assert.True(plan.FiniteStock);
        Assert.Null(plan.SyncedStockBefore);
        Assert.Equal(1,plan.SyncedStockAfter);
        Assert.Equal(1,plan.StockAfter);
        Assert.False(plan.Exhausted);
        var evidence=plan.Evidence!;
        Assert.True(HostShopPurchaseEvidenceCodec.MatchesIntent(evidence,
            new JointInventoryIntent(plan.Prepared!,plan.InventoryPlan!)));
        Assert.True(HostShopPurchaseRecovery.Matches(evidence,false,500,physical.ReadStock));
        Assert.False(HostShopPurchaseRecovery.Matches(evidence,true,460,physical.ReadStock));
        var baseline=physical.Clone();

        // 缺失键前态：正向由原版 HandleSynchedItemPurchase 创建键，金币失败补偿后移除键恢复缺失。
        var failed=harness.Execute(plan,physical,new Faults(FailMoney:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
        Assert.Null(physical.ReadStock(key));
        Assert.Equal(500,physical.Money);
        Assert.Empty(physical.Snapshot.Slots);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Null(fixture.Store.Find(plan.TransactionId!));
        Assert.True(failed.Journal!.TryConfirmRollback(failed.Checkpoint,baseline.Snapshot,_=>true));
        Assert.Null(failed.Journal.Read());

        var retry=PlanMulti(fixture,physical,slots,request=>Configure(request,2,3,500));
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,retry.Status);
        Assert.Equal(plan.Prepared!.CandidateJson,retry.Prepared!.CandidateJson);
        Assert.Equal(JointCommitStatus.Committed,harness.Execute(retry,physical).Status);
        Assert.Equal(1,physical.ReadStock(key));
        Assert.Equal(460,physical.Money);
        Assert.True(HostShopPurchaseRecovery.Matches(retry.Evidence,true,460,physical.ReadStock));
        Assert.False(HostShopPurchaseRecovery.Matches(retry.Evidence,false,460,physical.ReadStock));

        // 连续购买：库存 1 -> 0 售罄，证据记录后态 0，计划标记 Exhausted 供原版调用者清理商品行。
        var nextSlots=new[]{MaterialSlot(0,retry.MaterialId!,2,false),EmptySlot(1)};
        var exhausted=PlanMulti(fixture,physical,nextSlots,request=>Configure(request,1,1,460));
        Assert.True(exhausted.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={exhausted.Status} error={exhausted.ErrorCode}");
        Assert.Equal(1,exhausted.SyncedStockBefore);
        Assert.Equal(0,exhausted.SyncedStockAfter);
        Assert.Equal(0,exhausted.StockAfter);
        Assert.True(exhausted.Exhausted);
        Assert.Equal(JointCommitStatus.Committed,harness.Execute(exhausted,physical).Status);
        Assert.Equal(0,physical.ReadStock(key));
        Assert.Equal(440,physical.Money);
        Assert.True(HostShopPurchaseRecovery.Matches(exhausted.Evidence,true,440,physical.ReadStock));

        var zeroStockSlots=new[]
        {
            MaterialSlot(0,retry.MaterialId!,2,false),
            MaterialSlot(1,exhausted.MaterialId!,1,false)
        };
        long revision=fixture.Store.Read().Revision;
        long money=physical.Money;
        var zero=PlanMulti(fixture,physical,zeroStockSlots,request=>Configure(request,1,0,440));
        Assert.Equal(HostShopSeedPurchaseStatus.Rejected,zero.Status);
        Assert.Equal("shop-stock-insufficient",zero.ErrorCode);
        Assert.Equal(revision,fixture.Store.Read().Revision);
        Assert.Equal(money,physical.Money);
        Assert.Equal(0,physical.ReadStock(key));
    }

    [Fact]
    public void PerPlayerStockKeyAndInfiniteStockBranchesMatchVanillaSyncSemantics()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState{SyncedStock={
            ["SeedShop/1/offer-1"]=4,["SeedShop/Global/offer-1"]=9
        }};
        var request=MultiRequest(fixture,physical,new[]{EmptySlot(0)}) with
        {
            GlobalStockMode=false,MenuStock=4,SyncedKey="offer-1",SyncedStockAvailable=true,
            RequestedSets=2,ItemStackPerSet=1,UnitPrice=20,Money=500
        };
        var finite=Plan(fixture,physical,request);
        Assert.True(finite.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={finite.Status} error={finite.ErrorCode}");
        Assert.True(finite.FiniteStock);
        Assert.Equal("SeedShop/1/offer-1",finite.SyncedStockKey);
        Assert.Equal(4,finite.SyncedStockBefore);
        Assert.Equal(2,finite.SyncedStockAfter);
        Assert.Equal(2,finite.StockAfter);
        Assert.Equal(JointCommitStatus.Committed,harness.Execute(finite,physical).Status);
        Assert.Equal(2,physical.SyncedStock["SeedShop/1/offer-1"]);
        Assert.Equal(9,physical.SyncedStock["SeedShop/Global/offer-1"]);
        Assert.Equal(460,physical.Money);

        // item.IsInfiniteStock() 为真时原版不调用 HandleSynchedItemPurchase，不改本地/同步库存。
        var infiniteRequest=MultiRequest(fixture,physical,
            new[]{MaterialSlot(0,finite.MaterialId!,2,false),EmptySlot(1)}) with
        {
            GlobalStockMode=false,MenuStock=4,SyncedKey="offer-1",SyncedStockAvailable=true,
            SyncedStockBefore=2,RequestedSets=2,ItemStackPerSet=1,UnitPrice=20,Money=460,
            ItemInfiniteStock=true
        };
        var infinite=Plan(fixture,physical,infiniteRequest);
        Assert.True(infinite.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={infinite.Status} error={infinite.ErrorCode}");
        Assert.False(infinite.FiniteStock);
        Assert.Null(infinite.SyncedStockKey);
        Assert.Null(infinite.SyncedStockBefore);
        Assert.Null(infinite.SyncedStockAfter);
        Assert.Equal(4,infinite.StockBefore);
        Assert.Equal(4,infinite.StockAfter);
        Assert.Equal(JointCommitStatus.Committed,harness.Execute(infinite,physical).Status);
        Assert.Equal(2,physical.SyncedStock["SeedShop/1/offer-1"]);
        Assert.Equal(9,physical.SyncedStock["SeedShop/Global/offer-1"]);
        Assert.Equal(420,physical.Money);
    }

    [Fact]
    public void NormalSaveReloadAllowsLaterMoneyAndStockChanges()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        const string key="SeedShop/Global/offer-1";
        var physical=new ShopPhysicalState{SyncedStock={[key]=10}};
        var resolver=Mapped("stable");
        string journalPath=harness.NewJournalPath();
        var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
        var plan=PlanMulti(fixture,physical,new[]{EmptySlot(0)},request=>request with
        {
            RequestedSets=2,ItemStackPerSet=1,UnitPrice=20,Money=500,MenuStock=10
        },resolver);
        Assert.True(plan.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={plan.Status} error={plan.ErrorCode}");
        Assert.Equal(JointCommitStatus.Committed,
            harness.ExecuteInJournal(plan,physical,journal).Status);
        Assert.Equal(460,physical.Money);
        Assert.Equal(8,physical.ReadStock(key));
        string saved=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        Assert.Equal(HostRecoveryStatus.CheckpointMatches,journal.Inspect(saved));
        var inventory=physical.Clone();
        Assert.True(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.CheckpointMatches,null,false));

        // 正常存档后角色又发生收入/支出及原版商店消费：不得把历史 MoneyAfter/SyncedStockAfter 当未来约束。
        physical.Money=999;
        physical.SyncedStock[key]=3;
        Assert.False(HostShopPurchaseRecovery.Matches(plan.Evidence,true,physical.Money,physical.ReadStock));
        Assert.True(journal.TryConfirmJointCommit(fixture.Core,saved,inventory.Snapshot,_=>true,
            history=>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,true),()=>true,
            committedPlayerContainerId:PlayerContainer));
        Assert.Null(journal.Read());
    }

    [Fact]
    public void CheckpointBeforeIntentIgnoresLiveMoneyDriftAndTrimsMultiSlotMergeTail()
    {
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        const string key="SeedShop/Global/offer-1";
        var physical=new ShopPhysicalState{SyncedStock={[key]=10}};
        var resolver=Mapped("stable");
        var journal=new HostJointRecoveryJournal(harness.NewJournalPath(),fixture.SaveId);
        var first=PlanMulti(fixture,physical,new[]{EmptySlot(0)},request=>request with
        {
            RequestedSets=2,ItemStackPerSet=1,UnitPrice=20,Money=500,MenuStock=10
        },resolver);
        Assert.True(first.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={first.Status} error={first.ErrorCode}");
        Assert.Equal(JointCommitStatus.Committed,
            harness.ExecuteInJournal(first,physical,journal).Status);
        string savedFirst=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var savedPhysical=physical.Clone();

        // 保存边界后发生普通收入，金币变为 580；随后第二笔兼容合并购买并提交，但尚未再次保存。
        physical.Money=580;
        var second=PlanMulti(fixture,physical,new[]{MaterialSlot(0,first.MaterialId!,2,true,5)},
            request=>request with
            {
                RequestedSets=3,ItemStackPerSet=1,UnitPrice=20,Money=580,MenuStock=8
            },resolver);
        Assert.True(second.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={second.Status} error={second.ErrorCode}");
        Assert.True(second.Evidence!.MoneyBefore==580&&second.Evidence.MoneyAfter==520);
        Assert.Single(second.Allocations);
        Assert.True(second.Allocations[0].Merge);
        Assert.Equal(JointCommitStatus.Committed,
            harness.ExecuteInJournal(second,physical,journal).Status);
        Assert.Equal(520,physical.Money);
        Assert.Equal(2,journal.IntentCount);
        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,journal.Inspect(savedFirst));
        Assert.True(journal.TryGetUnpersistedShopPurchaseStates(savedFirst,out int boundary,out var tail));
        Assert.Equal(1,boundary);
        var entry=Assert.Single(tail);
        Assert.Equal(second.TransactionId,entry.Evidence.TransactionId);
        Assert.Equal(InventoryApplyState.Applied,entry.State);
        Assert.False(HostShopPurchaseRecovery.Matches(entry.Evidence,false,
            savedPhysical.Money,savedPhysical.ReadStock));

        // 旧存档重载金币/同步库存回到 460/8，与新一笔前态 580 不同，但边界与尾项状态可证，门禁允许。
        Assert.Equal(460,savedPhysical.Money);
        Assert.Equal(8,savedPhysical.ReadStock(key));
        Assert.False(HostShopPurchaseRecovery.Matches(entry.Evidence,false,
            savedPhysical.Money,savedPhysical.ReadStock));
        Assert.True(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.CheckpointBeforeIntent,
            tail.Select(item=>item.State).ToArray(),boundaryKnown:true));
        Assert.True(journal.TryConfirmSavedBatchBoundary(fixture.Core,()=>savedFirst,
            ()=>savedPhysical.Snapshot,_=>true,PlayerContainer,()=>true,out int retained));
        Assert.Equal(1,retained);
        Assert.Equal(1,journal.IntentCount);
        Assert.True(journal.TryConfirmJointCommit(fixture.Core,savedFirst,savedPhysical.Snapshot,_=>true,
            history=>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,true),()=>true,
            committedPlayerContainerId:PlayerContainer));
        Assert.Null(journal.Read());
    }

    [Fact]
    public void UnknownShopTailAndInsufficientEvidenceRemainBlocked()
    {
        Assert.True(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.Clear,null,false));
        Assert.True(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.CheckpointMatches,null,false));
        Assert.False(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.CheckpointBeforeIntent,
            new[]{InventoryApplyState.Applied},boundaryKnown:false));
        Assert.False(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.CheckpointBeforeIntent,
            null,boundaryKnown:true));
        Assert.False(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.Uncertain,
            new[]{InventoryApplyState.Applied},boundaryKnown:true));
        Assert.False(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.InvalidEvidence,
            null,boundaryKnown:true));

        // 真不确定尾项（Applying 后中断）必须保持阻断。
        var fixture=new Fixture();
        using var harness=new ShopHarness(fixture);
        var physical=new ShopPhysicalState();
        var resolver=Mapped("stable");
        var journalPath=harness.NewJournalPath();
        var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
        var first=PlanMulti(fixture,physical,new[]{EmptySlot(0)},request=>request with
        {
            RequestedSets=1,ItemStackPerSet=1,UnitPrice=20,Money=500
        },resolver);
        Assert.Equal(JointCommitStatus.Committed,
            harness.ExecuteInJournal(first,physical,journal).Status);
        string savedFirst=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var second=PlanMulti(fixture,physical,
            new[]{MaterialSlot(0,first.MaterialId!,1,false),EmptySlot(1)},request=>request with
        {
            RequestedSets=1,ItemStackPerSet=1,UnitPrice=20,Money=physical.Money
        },resolver);
        Assert.True(second.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={second.Status} error={second.ErrorCode}");
        var scope=journal.ForNext(savedFirst);
        Assert.True(scope.TryBegin(new JointInventoryIntent(second.Prepared!,second.InventoryPlan!)));
        journal.MarkApplying(second.TransactionId!);
        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,journal.Inspect(savedFirst));
        Assert.True(journal.TryGetUnpersistedShopPurchaseStates(savedFirst,out _,out var unknownTail));
        Assert.Equal(InventoryApplyState.Unknown,Assert.Single(unknownTail).State);
        Assert.False(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.CheckpointBeforeIntent,
            unknownTail.Select(item=>item.State).ToArray(),boundaryKnown:true));
        Assert.NotNull(journal.Read());

        // 未应用尾项（保存前异常退出）允许后续通用边界对账但不放宽 Uncertain。
        var notAppliedFixture=new Fixture();
        using var notAppliedHarness=new ShopHarness(notAppliedFixture);
        var notAppliedPhysical=new ShopPhysicalState();
        var notAppliedJournal=new HostJointRecoveryJournal(
            notAppliedHarness.NewJournalPath(),notAppliedFixture.SaveId);
        var p1=PlanMulti(notAppliedFixture,notAppliedPhysical,new[]{EmptySlot(0)},request=>request with
        {
            RequestedSets=1,ItemStackPerSet=1,UnitPrice=20,Money=500
        },resolver);
        Assert.Equal(JointCommitStatus.Committed,
            notAppliedHarness.ExecuteInJournal(p1,notAppliedPhysical,notAppliedJournal).Status);
        string savedP1=TransactionCheckpointCodec.Encode(notAppliedFixture.Store.Export());
        var inventoryP1=notAppliedPhysical.Clone();
        var p2=PlanMulti(notAppliedFixture,notAppliedPhysical,
            new[]{MaterialSlot(0,p1.MaterialId!,1,false),EmptySlot(1)},request=>request with
        {
            RequestedSets=1,ItemStackPerSet=1,UnitPrice=20,Money=notAppliedPhysical.Money
        },resolver);
        Assert.True(p2.Status==HostShopSeedPurchaseStatus.Prepared,
            $"status={p2.Status} error={p2.ErrorCode}");
        Assert.True(notAppliedJournal.ForNext(savedP1).TryBegin(
            new JointInventoryIntent(p2.Prepared!,p2.InventoryPlan!)));
        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,notAppliedJournal.Inspect(savedP1));
        Assert.True(notAppliedJournal.TryGetUnpersistedShopPurchaseStates(savedP1,out _,out var pending));
        Assert.Equal(InventoryApplyState.NotApplied,Assert.Single(pending).State);
        Assert.True(HostShopPurchaseRecovery.AllowsLoadRecovery(HostRecoveryStatus.CheckpointBeforeIntent,
            pending.Select(item=>item.State).ToArray(),boundaryKnown:true));
        Assert.True(notAppliedJournal.TryConfirmSavedBatchBoundary(notAppliedFixture.Core,()=>savedP1,
            ()=>inventoryP1.Snapshot,_=>true,PlayerContainer,()=>true,out int retainedP1));
        Assert.Equal(1,retainedP1);
        Assert.True(notAppliedJournal.TryConfirmJointCommit(notAppliedFixture.Core,savedP1,
            inventoryP1.Snapshot,_=>true,
            history=>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,true),()=>true,
            committedPlayerContainerId:PlayerContainer));
        Assert.Null(notAppliedJournal.Read());
    }

    [Fact]
    public void SameDaySameEffectiveFlowerConstraintIsConsistentWhileColorConstraintsMayDiffer()
    {
        var fixture=new Fixture();
        var physical=new ShopPhysicalState();
        var red=new FlowerColor(255,0,0);
        var blue=new FlowerColor(0,0,255);
        HostShopSeedPurchaseRequest ColoredRequest(FlowerColor color)=>Request(fixture,physical,slot:0) with
        {
            IsColoredItem=true,ObservedFlowerColor=color
        };
        var red1=Plan(fixture,physical,ColoredRequest(red));
        var red2=Plan(fixture,physical,ColoredRequest(red));
        var blue1=Plan(fixture,physical,ColoredRequest(blue));
        var blue2=Plan(fixture,physical,ColoredRequest(blue));
        foreach(var plan in new[]{red1,red2,blue1,blue2})
            Assert.True(plan.Status==HostShopSeedPurchaseStatus.Prepared,
                $"status={plan.Status} error={plan.ErrorCode}");
        Assert.Equal(red1.BatchKey,red2.BatchKey);
        Assert.Equal(red1.BatchKey,blue1.BatchKey);
        Assert.Equal(CandidateGenesKey(fixture,red1),CandidateGenesKey(fixture,red2));
        Assert.Equal(CandidateGenesKey(fixture,blue1),CandidateGenesKey(fixture,blue2));
        Assert.NotEqual(CandidateGenesKey(fixture,red1),CandidateGenesKey(fixture,blue1));

        // 稳定单一群体：跨日批次键重新抽取，但不保证得到不同基因型。
        var resolver=Mapped("stable");
        var day10=Plan(fixture,physical,Request(fixture,physical,slot:0,day:10),resolver:resolver);
        var day11=Plan(fixture,physical,Request(fixture,physical,slot:0,day:11),resolver:resolver);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,day10.Status);
        Assert.Equal(HostShopSeedPurchaseStatus.Prepared,day11.Status);
        Assert.NotEqual(day10.BatchKey,day11.BatchKey);
        Assert.Equal(CandidateGenesKey(fixture,day10),CandidateGenesKey(fixture,day11));
        Assert.Equal("A:A,A|B:B,B",CandidateGenesKey(fixture,day10));
    }

    [Fact]
    public void RightClickGestureRollsShopMutationsAndDropsOverflowInOneFounderTransaction()
    {
        var fixture=new Fixture(withShopMutations:true);
        var request=GestureRequest(fixture,new[]{EmptySlot(0)},quantity:30);
        Func<HostFounderSourceRequest,HostFounderSourceResolution> resolver=
            _=>HostFounderSourceResolution.Mapped("stable") with {ShopVariantChance=1};
        var baseline=new GeneticInventorySnapshot(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        var plan=HostShopSeedGesturePlanner.Prepare(fixture.Core,fixture.Store,baseline,
            Array.Empty<ObservedInventorySlot>(),fixture.Secret,request,resolver);
        Assert.True(plan.Status==HostShopSeedGestureStatus.Prepared,$"error={plan.ErrorCode}");
        Assert.Equal(2,plan.Groups.Count);
        Assert.Equal(30,plan.Groups.Sum(group=>group.Quantity));
        Assert.Equal(1,plan.Groups.Count(group=>!group.Dropped));
        Assert.Equal(1,plan.Groups.Count(group=>group.Dropped));
        Assert.Equal(Slot(0),plan.Groups.Single(group=>!group.Dropped).Address);
        Assert.True(HostGroundSlotAddress.TryParse(plan.Groups.Single(group=>group.Dropped).Address,
            out var droppedLocation,out var droppedMaterial));
        Assert.Equal("TestShop",droppedLocation);
        Assert.Equal(plan.Groups.Single(group=>group.Dropped).MaterialId,droppedMaterial);
        Assert.False(fixture.Core.Equivalence.Equivalent(plan.Groups[0].Record,plan.Groups[1].Record));
        Assert.Equal(2,plan.InventoryPlan!.Changes.Count);
        Assert.True(HostShopDeferredEvidenceCodec.TryReadFromIntent(
            new(plan.Prepared!,plan.InventoryPlan!),out var evidence));
        Assert.Equal(2,evidence!.Count);
        Assert.Equal(30,evidence.Sum(item=>item.Quantity));
        Assert.Equal(600,evidence[0].TotalCost);
        Assert.Contains(evidence,item=>item.Dropped);
        Assert.Contains(evidence,item=>!item.Dropped);

        string directory=Path.Combine(Path.GetTempPath(),"sg-gesture-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var journal=new HostJointRecoveryJournal(Path.Combine(directory,"journal.json"),fixture.SaveId);
            string checkpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
            Assert.True(GeneticInventoryValidation.TryProject(plan.Baseline!,plan.InventoryPlan!,out var projected));
            var physical=plan.Baseline!;
            var adapter=new HostJointInventoryAdapter(plan.Baseline!,plan.InventoryPlan!,checkpoint,journal,
                ()=>physical,geneticPlan=>{physical=projected!;return PlayerSlotWriteStatus.Applied;});
            var coordinator=new JointInventoryTransaction(fixture.Store,adapter,journal.ForNext(checkpoint),
                fixture.Restore,intent=>HostShopDeferredEvidenceCodec.TryReadFromIntent(intent,out _));
            Assert.Equal(JointCommitStatus.Committed,coordinator.Begin(plan.Prepared!,plan.InventoryPlan!));
            Assert.True(journal.ReadHistoryEvidence().Single().InventoryOnlyFounder);
            string saved=TransactionCheckpointCodec.Encode(fixture.Store.Export());
            var reopened=new HostJointRecoveryJournal(Path.Combine(directory,"journal.json"),fixture.SaveId);
            Assert.Equal(HostRecoveryStatus.CheckpointMatches,reopened.Inspect(saved));
            // 已掉落的绑定种子被玩家拾取（或由保存省略证明覆盖）后，地面槽不再是持久库存；
            // 最终确认允许材料在玩家持久槽中换位。
            var persisted=projected! with
            {
                Slots=projected.Slots.Select(slot=>HostGroundSlotAddress.TryParse(slot.Address,out _,out _)
                    ?new GeneticInventorySlot(Slot(1),slot.MaterialId,slot.Quantity):slot).ToArray()
            };
            Assert.True(reopened.TryConfirmJointCommit(fixture.Core,saved,persisted,
                address=>persisted.Slots.Any(slot=>slot.Address==address),
                _=>Array.Empty<HostCropHistoryBoundaryEvidence>(),()=>true,PlayerContainer));
            Assert.Null(reopened.Read());
            var state=fixture.Restore(fixture.Store.Read())!;
            foreach(var group in plan.Groups)
            {
                var tracked=state.Lifecycle.Find(group.MaterialId);
                Assert.NotNull(tracked);
                Assert.Equal("core.active",tracked!.State);
                Assert.Equal(group.Quantity,tracked.Quantity);
                Assert.Equal(fixture.SpeciesId,tracked.Record.Material.Identity.SpeciesId);
            }
        }
        finally
        {
            try{Directory.Delete(directory,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    [Fact]
    public void RightClickGestureCanDropAllGroupsWhenNoInventorySlotIsEmpty()
    {
        var fixture=new Fixture(withShopMutations:true);
        var request=GestureRequest(fixture,new[]{UnmanagedSlot(0)},quantity:12);
        Func<HostFounderSourceRequest,HostFounderSourceResolution> resolver=
            _=>HostFounderSourceResolution.Mapped("stable") with {ShopVariantChance=1};
        var baseline=new GeneticInventorySnapshot(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        var plan=HostShopSeedGesturePlanner.Prepare(fixture.Core,fixture.Store,baseline,
            Array.Empty<ObservedInventorySlot>(),fixture.Secret,request,resolver);
        Assert.True(plan.Status==HostShopSeedGestureStatus.Prepared,$"error={plan.ErrorCode}");
        Assert.NotEmpty(plan.Groups);
        Assert.All(plan.Groups,group=>Assert.True(group.Dropped));
        Assert.All(plan.Groups,group=>Assert.True(HostGroundSlotAddress.TryParse(group.Address,out _,out _)));
        Assert.Equal(12,plan.Groups.Sum(group=>group.Quantity));
        Assert.Equal(plan.Groups.Count,plan.InventoryPlan!.Changes.Count);
        Assert.All(plan.InventoryPlan.Changes,change=>{
            Assert.Null(change.Before);Assert.NotNull(change.After);
            Assert.True(HostGroundSlotAddress.TryParse(change.Address,out _,out _));
        });
    }

    [Fact]
    public void RightClickGestureWithoutVariationKeepsSingleBoundGroup()
    {
        var fixture=new Fixture(withShopMutations:true);
        var request=GestureRequest(fixture,new[]{EmptySlot(0)},quantity:7);
        Func<HostFounderSourceRequest,HostFounderSourceResolution> resolver=
            _=>HostFounderSourceResolution.Mapped("stable") with {ShopVariantChance=0};
        var baseline=new GeneticInventorySnapshot(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        var plan=HostShopSeedGesturePlanner.Prepare(fixture.Core,fixture.Store,baseline,
            Array.Empty<ObservedInventorySlot>(),fixture.Secret,request,resolver);
        Assert.True(plan.Status==HostShopSeedGestureStatus.Prepared,$"error={plan.ErrorCode}");
        var group=Assert.Single(plan.Groups);
        Assert.False(group.Dropped);
        Assert.Equal(7,group.Quantity);
        Assert.Equal(Slot(0),group.Address);
        Assert.True(HostShopDeferredEvidenceCodec.TryReadFromIntent(
            new(plan.Prepared!,plan.InventoryPlan!),out var evidence));
        Assert.Single(evidence!);
        Assert.False(evidence![0].Dropped);
    }

    [Fact]
    public void RightClickGestureEvidenceRejectsAlteredOrMissingGroups()
    {
        var fixture=new Fixture(withShopMutations:true);
        var request=GestureRequest(fixture,new[]{EmptySlot(0)},quantity:20);
        Func<HostFounderSourceRequest,HostFounderSourceResolution> resolver=
            _=>HostFounderSourceResolution.Mapped("stable") with {ShopVariantChance=1};
        var baseline=new GeneticInventorySnapshot(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        var plan=HostShopSeedGesturePlanner.Prepare(fixture.Core,fixture.Store,baseline,
            Array.Empty<ObservedInventorySlot>(),fixture.Secret,request,resolver);
        Assert.True(plan.Status==HostShopSeedGestureStatus.Prepared,$"error={plan.ErrorCode}");
        Assert.True(HostShopDeferredEvidenceCodec.TryReadFromIntent(
            new(plan.Prepared!,plan.InventoryPlan!),out var evidence));
        var altered=new GeneticEventDraft[evidence!.Count];
        for(int i=0;i<altered.Length;i++)
        {
            altered[i]=plan.Prepared!.Events[i];
            if(i==0)
            {
                var changed=evidence[i] with {Quantity=evidence[i].Quantity+1};
                altered[i]=new GeneticEventDraft(HostShopDeferredEvidenceCodec.EventType,
                    changed.MaterialId,HostShopDeferredEvidenceCodec.SerializeEvent(changed));
            }
        }
        Assert.False(HostShopDeferredEvidenceCodec.TryReadFromIntent(
            new(plan.Prepared! with {Events=altered},plan.InventoryPlan!),out _));
        var missingChange=new GeneticInventoryPlan(plan.InventoryPlan!.TransactionId,
            plan.InventoryPlan.AdapterId,plan.InventoryPlan.ExpectedRevision,
            plan.InventoryPlan.Changes.Skip(1).ToArray());
        Assert.False(HostShopDeferredEvidenceCodec.TryReadFromIntent(
            new(plan.Prepared!,missingChange),out _));
        var duplicate=altered.ToArray();
        duplicate[1]=duplicate[0];
        Assert.False(HostShopDeferredEvidenceCodec.TryReadFromIntent(
            new(plan.Prepared! with {Events=duplicate},plan.InventoryPlan!),out _));
    }

    private static HostShopSeedGestureRequest GestureRequest(Fixture fixture,
        IReadOnlyList<HostShopSeedInventorySlot> slots,int quantity,int unitPrice=20)
    {
        return new HostShopSeedGestureRequest
        {
            SaveId=fixture.SaveId,AbsoluteDay=10,Time=fixture.Time(10),
            PlayerContainerId=PlayerContainer,ShopId=ShopId,QualifiedItemId=ItemId,Category=-74,
            ItemStackPerSet=1,Sets=quantity,MaxStackSize=999,UnitPrice=unitPrice,
            TotalCost=checked(unitPrice*quantity),LocationUniqueName="TestShop",
            InventorySlotCount=slots.Count,InventorySlots=slots
        };
    }

    private sealed class FaultingStore : ICoreTransactionStore
    {
        private readonly InMemoryCoreTransactionStore inner;
        internal bool FailCommit {get;set;}
        internal FaultingStore(InMemoryCoreTransactionStore inner)=>this.inner=inner;
        public CoreSaveSnapshot Read()=>inner.Read();
        public TransactionReceipt? Find(string id)=>inner.Find(id);
        public bool TryCommit(long expectedRevision,CoreSaveSnapshot next,TransactionReceipt receipt)=>
            !FailCommit&&inner.TryCommit(expectedRevision,next,receipt);
    }

    private sealed class ThrowingAfterCompleteJournal : IJointInventoryRecoveryStore
    {
        private readonly IJointInventoryRecoveryStore inner;
        internal ThrowingAfterCompleteJournal(IJointInventoryRecoveryStore inner)=>this.inner=inner;
        public JointInventoryIntent? Read()=>inner.Read();
        public bool TryBegin(JointInventoryIntent intent)=>inner.TryBegin(intent);
        public void Complete(string transactionId)
        {
            inner.Complete(transactionId);
            throw new IOException("Injected fault after recovery journal completion.");
        }
    }
}
