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

        internal Fixture()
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
            Assert.Equal(HostShopSeedPurchaseStatus.Prepared,plan.Status);
            faults??=new();
            physical.Snapshot=plan.Baseline!;
            string checkpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
            string journalPath=NewJournalPath();
            var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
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
