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

/// <summary>B8.2 野生种质自然采集渠道：来源解析、确定性身份、数量/堆叠、联合事务与恢复门禁。</summary>
public sealed class B82WildForageChannelTests
{
    private static readonly SchemaReference SchemaId=new("B82.schema",1);
    private const string AdapterId="stardew.inventory";
    private const string PlayerContainer="player:1";
    private const string ItemId="(O)920";

    private sealed class ColorHandler:ITraitEffectHandler
    {
        public string EffectId=>"B82.color";
        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context)=>
            new[]{new TraitEffectIntent(EffectId,FlowerColorSelection.Action,context.SubjectId,
                JsonSerializer.Serialize(context.Effect.DiscreteValues.Single()))};
    }

    private sealed class Fixture
    {
        internal string SaveId {get;}="save-b82";
        internal string SpeciesId {get;}="B82.Crop";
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
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition("B82.Other",SchemaId,2,
                new Dictionary<string,IReadOnlyList<string>>{
                    ["A"]=new[]{"A","A"},["B"]=new[]{"B","B"}
                })));
            Assert.True(Core.Development.Register(new(SpeciesId,2,2,2,2,
                Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
            Assert.True(Core.Bindings.Register(new("stardew",ItemId,MaterialRoles.Item,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew",ItemId,MaterialRoles.Harvest,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew","(O)912",MaterialRoles.Item,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew","(O)912",MaterialRoles.Harvest,SpeciesId)));
            Assert.True(Core.Phenotypes.Register(new("B82.color",EffectAggregation.DiscreteSet)));
            Assert.True(Core.Traits.Register(new TraitRule("B82.red",SchemaId,"B82.color",
                new[]{new AlleleCondition("A","A",1)},0,DiscreteValue:"#FF0000")));
            Assert.True(Core.Traits.Register(new TraitRule("B82.blue",SchemaId,"B82.color",
                new[]{new AlleleCondition("A","A",0,0)},0,DiscreteValue:"#0000FF")));
            Assert.True(Core.Effects.Register(new("B82.color",EffectValueKind.Discrete,
                new[]{FlowerColorSelection.Trigger})));
            Assert.True(Core.EffectHandlers.Register(new ColorHandler()));
            Core.FreezeRules();
            Store=new InMemoryCoreTransactionStore(Core.CreateSave(SaveId).Export(0));
            Restore=snapshot=>Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;
        }

        internal GeneticTime Time(long day)=>new("stardew:"+SaveId,checked(day*10000L+600));
    }

    private sealed class WildPhysicalState
    {
        internal GeneticInventorySnapshot Snapshot {get;set;}=new(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        internal HostWildForageEntityState EntityState {get;set;}=HostWildForageEntityState.PresentOriginal;
        internal bool EntityPresent
        {
            get=>EntityState==HostWildForageEntityState.PresentOriginal;
            set=>EntityState=value?HostWildForageEntityState.PresentOriginal:HostWildForageEntityState.Absent;
        }
        internal long CurrentDay {get;set;}=10;
        internal List<string> Trace {get;}=new();

        internal WildPhysicalState Clone()=>new WildPhysicalState
        {
            Snapshot=Snapshot with {Slots=Array.AsReadOnly(Snapshot.Slots.ToArray())},
            EntityState=EntityState,CurrentDay=CurrentDay
        };
    }

    private sealed record Faults(
        bool FailInventory=false,bool FailEntity=false,bool FailVerify=false,
        bool FailInventoryRollback=false,bool FailEntityRollback=false);

    private sealed class ExecuteOutcome
    {
        internal JointCommitStatus Status {get;init;}
        internal JointInventoryIntent? Intent {get;init;}
        internal HostJointRecoveryJournal? Journal {get;init;}
        internal string Checkpoint {get;init;}="";
        internal string JournalPath {get;init;}="";
        internal int ApplyAttempts {get;init;}
    }

    private sealed class WildHarness : IDisposable
    {
        private readonly string directory;
        private readonly Fixture fixture;
        private int counter;
        internal WildHarness(Fixture fixture)
        {
            this.fixture=fixture;
            directory=Path.Combine(Path.GetTempPath(),"sg-b82-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        internal string NewJournalPath()=>Path.Combine(directory,($"j{counter++}.json"));

        internal ExecuteOutcome Execute(HostWildForagePickupPlan plan,WildPhysicalState physical,
            Faults? faults=null,IEnumerable<ICoreTransactionStore>? stores=null)
        {
            string journalPath=NewJournalPath();
            var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
            return ExecuteInJournal(plan,physical,journal,faults,stores,journalPath,resetPhysical:true);
        }

        internal ExecuteOutcome ExecuteInJournal(HostWildForagePickupPlan plan,WildPhysicalState physical,
            HostJointRecoveryJournal journal,Faults? faults=null,
            IEnumerable<ICoreTransactionStore>? stores=null,string journalPath="",bool resetPhysical=true)
        {
            Assert.Equal(HostWildForagePickupStatus.Prepared,plan.Status);
            faults??=new();
            if(resetPhysical)physical.Snapshot=plan.Baseline!;
            physical.Trace.Clear();
            string checkpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
            int applyAttempts=0;
            var adapter=new HostJointInventoryAdapter(plan.Baseline!,plan.InventoryPlan!,checkpoint,journal,
                ()=>physical.Snapshot,geneticPlan=>{
                    applyAttempts++;
                    return ApplyPhysical(plan,physical,faults);
                });
            var store=stores==null?fixture.Store:stores.First();
            var coordinator=new JointInventoryTransaction(store,adapter,journal.ForNext(checkpoint),fixture.Restore,
                intent=>intent.Core.Id==plan.TransactionId&&HostWildForagePickupEvidenceCodec.MatchesIntent(plan.Evidence,intent));
            var status=coordinator.Begin(plan.Prepared!,plan.InventoryPlan!);
            return new ExecuteOutcome
            {
                Status=status,Intent=new JointInventoryIntent(plan.Prepared!,plan.InventoryPlan!),
                Journal=journal,Checkpoint=checkpoint,JournalPath=journalPath,ApplyAttempts=applyAttempts
            };
        }

        private static PlayerSlotWriteStatus ApplyPhysical(HostWildForagePickupPlan plan,
            WildPhysicalState physical,Faults faults)
        {
            if(!GeneticInventoryValidation.TryProject(plan.Baseline!,plan.InventoryPlan!,out var projected)||
                projected==null)return PlayerSlotWriteStatus.Rejected;
            var mutations=new List<HostSlotMutation>();
            bool inventoryAttempted=false;
            mutations.Add(new HostSlotMutation(
                ()=>{
                    if(inventoryAttempted||physical.Snapshot.Revision!=plan.Baseline!.Revision||
                        !physical.Snapshot.Slots.ToHashSet().SetEquals(plan.Baseline.Slots))return false;
                    inventoryAttempted=true;physical.Trace.Add("inventory.apply");
                    if(faults.FailInventory)return false;
                    physical.Snapshot=projected;return true;
                },
                ()=>{
                    if(!inventoryAttempted)return true;
                    physical.Trace.Add("inventory.rollback");
                    if(faults.FailInventory)
                        return physical.Snapshot.Revision==plan.Baseline!.Revision&&
                            physical.Snapshot.Slots.ToHashSet().SetEquals(plan.Baseline.Slots);
                    if(faults.FailInventoryRollback)return false;
                    if(physical.Snapshot.Revision!=projected.Revision||
                        !physical.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots))return false;
                    physical.Snapshot=plan.Baseline!;return true;
                }));
            bool entityAttempted=false;
            mutations.Add(new HostSlotMutation(
                ()=>{
                    if(entityAttempted||!physical.EntityPresent)return false;
                    entityAttempted=true;physical.Trace.Add("entity.apply");
                    if(faults.FailEntity)return false;
                    physical.EntityPresent=false;return true;
                },
                ()=>{
                    if(!entityAttempted)return true;
                    physical.Trace.Add("entity.rollback");
                    if(faults.FailEntity)return physical.EntityPresent;
                    if(faults.FailEntityRollback)return false;
                    if(physical.EntityPresent)return true;
                    physical.EntityPresent=true;return true;
                }));
            mutations.Add(new HostSlotMutation(
                ()=>!faults.FailVerify&&!physical.EntityPresent&&
                    physical.Snapshot.Revision==projected.Revision&&
                    physical.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots),()=>true));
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

    private static HostStackView SourceView(int quality=0,uint? color=null)=>
        new(true,"StardewValley.Object",ItemId,"B82 Wild Forage",quality,color,"",999,
            Array.Empty<KeyValuePair<string,string>>());

    private static (GeneticInventorySnapshot Baseline,IReadOnlyList<ObservedInventorySlot> Observations)
        ScanPhysical(Fixture fixture,WildPhysicalState physical)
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

    private static HostWildForagePickupRequest Request(Fixture fixture,
        IReadOnlyList<HostWildForageInventorySlot> slots,int quality=0,int desiredQuantity=1,
        string location="Forest",long day=10,HostStackView? itemView=null,FlowerColor? color=null,
        int tileX=12,int tileY=7)=>new()
    {
        SaveId=fixture.SaveId,AbsoluteDay=day,Time=fixture.Time(day),
        PlayerContainerId=PlayerContainer,PlayerUniqueId=1,InventorySlotCount=slots.Count,
        HostReady=true,HostMainPlayer=true,LocationUniqueName=location,TileX=tileX,TileY=tileY,
        QualifiedItemId=ItemId,ItemView=itemView??SourceView(),Quality=quality,
        DesiredQuantity=desiredQuantity,ObservedFlowerColor=color,InventorySlots=slots
    };

    private static HostWildForagePickupPlan Plan(Fixture fixture,WildPhysicalState physical,
        HostWildForagePickupRequest request,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver=null)
    {
        var (baseline,observations)=ScanPhysical(fixture,physical);
        return HostWildForagePickupPlanner.Prepare(fixture.Core,fixture.Store,baseline,observations,
            fixture.Secret,request,resolver);
    }

    private static HostWildForageInventorySlot EmptySlot(int index,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=true,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
        MaximumStackSize=maximumStackSize
    };

    private static HostWildForageInventorySlot MaterialSlot(int index,string materialId,int quantity,
        bool runtimeStackCompatible=false,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=false,MaterialId=materialId,Quantity=quantity,
        RuntimeStackCompatible=runtimeStackCompatible,MaximumStackSize=maximumStackSize
    };

    private static HostWildForageInventorySlot UnmanagedSlot(int index,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=false,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
        MaximumStackSize=maximumStackSize
    };

    private static Func<HostFounderSourceRequest,HostFounderSourceResolution> Mapped(string population)=>
        _=>HostFounderSourceResolution.Mapped(population);

    private static string GenesKeyOfRecord(GeneticRecord record)=>string.Join("|",
        record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>pair.Key+":"+string.Join(",",pair.Value)));

    private static string GenesKey(Fixture fixture,string materialId)
    {
        var record=fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(materialId)!.Record;
        return GenesKeyOfRecord(record);
    }

    private static string CandidateGenesKey(Fixture fixture,HostWildForagePickupPlan plan)
    {
        Assert.True(CoreSaveCodec.TryDecode(plan.Prepared!.CandidateJson,out var snapshot));
        var record=fixture.Restore(snapshot!)!.Lifecycle.Find(plan.MaterialId!)!.Record;
        return GenesKeyOfRecord(record);
    }

    private static ExecuteOutcome Commit(Fixture fixture,HostWildForagePickupPlan plan,WildHarness harness,
        WildPhysicalState physical,bool entityPresent=true)
    {
        physical.EntityPresent=entityPresent;
        var result=harness.Execute(plan,physical);
        Assert.Equal(JointCommitStatus.Committed,result.Status);
        Assert.Equal(1,result.ApplyAttempts);
        Assert.False(physical.EntityPresent);
        return result;
    }

    private static HostWildForagePickupPlan SeedStable(Fixture fixture,WildHarness harness,
        WildPhysicalState physical,string population="stable")
    {
        var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)}),Mapped(population));
        Assert.True(plan.Status==HostWildForagePickupStatus.Prepared,
            $"seed status={plan.Status} error={plan.ErrorCode}");
        Commit(fixture,plan,harness,physical);
        return plan;
    }

    private static IReadOnlyList<HostCropHistoryBoundaryEvidence>? CollectForageHistory(
        HostJointRecoveryJournal journal,IReadOnlyList<HostTransactionHistoryEvidence> history)
    {
        foreach(var item in history)
        {
            if(!journal.TryReadWildForagePickupEvidence(item.Index,out var forage)||forage==null)continue;
            if(!HostCropHistoryAnalyzer.IsCommittedFounder(item)||forage.TransactionId!=item.TransactionId)
                return null;
        }
        return Array.Empty<HostCropHistoryBoundaryEvidence>();
    }

    private static bool FinalConfirm(Fixture fixture,HostJointRecoveryJournal journal,string saved,
        WildPhysicalState physical,bool clearJournal=false)=>
        journal.TryConfirmJointCommit(fixture.Core,saved,physical.Snapshot,_=>true,
            history=>CollectForageHistory(journal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:clearJournal,
            verifyWildForageRemoved:(forage,committed)=>{
                if(!HostWildForagePickupEvidenceCodec.TryGetTransactionDay(committed,fixture.SaveId,
                    forage.MaterialId,out long transactionDay))return false;
                return HostWildForageEntityStateInspector.MatchesCommitted(physical.EntityState,
                    transactionDay,physical.CurrentDay);
            });

    private static HostWildForageFacts PlainFacts()=>new()
    {
        QualifiedItemId=ItemId,ObjectType="Basic",IsSpawnedObject=true,PlainSupportedType=true,
        HostMainPlayer=true,PersistentLocation=true,Stack=1
    };

    [Fact]
    public void ClassifierAcceptsOnlyPlainUnboundNaturalSpawnAndExcludesFarmedForageCrop()
    {
        var fixture=new Fixture();
        Assert.Equal(HostWildForageBranchDecision.Takeover,
            HostWildForagePickupClassifier.ClassifyBranch(fixture.Core.Bindings,PlainFacts()));

        var excluded=new[]
        {
            PlainFacts() with {SpecialVariable=HostWildForagePickupClassifier.FarmedForageCropSpecialVariable},
            PlainFacts() with {IsSpawnedObject=false},
            PlainFacts() with {HasGeneticBinding=true},
            PlainFacts() with {HasSpecialReceiptBehavior=true},
            PlainFacts() with {IsQuestItem=true},
            PlainFacts() with {IsBigCraftable=true},
            PlainFacts() with {IsErrorItem=true},
            PlainFacts() with {PlainSupportedType=false},
            PlainFacts() with {ObjectType="Crafting"},
            PlainFacts() with {ObjectType="interactive"},
            PlainFacts() with {ObjectType=null},
            PlainFacts() with {Stack=2},
            PlainFacts() with {HostMainPlayer=false},
            PlainFacts() with {PersistentLocation=false},
            PlainFacts() with {RidingHorse=true},
            PlainFacts() with {FestivalEventActive=true},
            PlainFacts() with {OtherInteractionPossible=true},
            PlainFacts() with {QualifiedItemId="(O)999"}
        };
        foreach(var facts in excluded)
            Assert.Equal(HostWildForageBranchDecision.NotApplicable,
                HostWildForagePickupClassifier.ClassifyBranch(fixture.Core.Bindings,facts));
        Assert.True(HostWildForagePickupClassifier.HasSpecialReceiptBehavior("(O)73",false,false,false,false));
        Assert.True(HostWildForagePickupClassifier.HasSpecialReceiptBehavior(ItemId,true,false,false,false));
        Assert.True(HostWildForagePickupClassifier.HasSpecialReceiptBehavior(ItemId,false,true,false,false));
        Assert.True(HostWildForagePickupClassifier.HasSpecialReceiptBehavior(ItemId,false,false,true,false));
        Assert.True(HostWildForagePickupClassifier.HasSpecialReceiptBehavior(ItemId,false,false,false,true));
        Assert.False(HostWildForagePickupClassifier.HasSpecialReceiptBehavior(ItemId,false,false,false,false));
        foreach(string specialId in new[]
        {
            "(O)GoldCoin","(O)73","(O)858","(O)930","(O)875","(O)876","(O)897","(BC)256",
            "(O)535","(O)428","(O)102","(O)390","(O)384","(O)380","(O)386","(O)378",
            "(O)74","(O)72","(BC)248","(O)434"
        })
            Assert.True(HostWildForagePickupClassifier.HasSpecialReceiptBehavior(
                specialId,false,false,false,false),specialId);

        // 同一物品角色映射冲突时保持原版行为，避免按不确定物种解析。
        var conflicting=new SpeciesBindings(fixture.Core.Definitions);
        Assert.True(conflicting.Register(new("stardew",ItemId,MaterialRoles.Item,fixture.SpeciesId)));
        Assert.True(conflicting.Register(new("stardew",ItemId,MaterialRoles.Harvest,"B82.Other")));
        Assert.False(HostWildForagePickupClassifier.TryResolveWildForageSpecies(conflicting,ItemId,out _));
        Assert.Equal(HostWildForageBranchDecision.NotApplicable,
            HostWildForagePickupClassifier.ClassifyBranch(conflicting,PlainFacts()));
    }

    [Fact]
    public void SourceResolutionUsesWildExactGenericInvalidLocationAndDefaultFallback()
    {
        var fixture=new Fixture();
        var physical=new WildPhysicalState();
        var resolver=(Func<HostFounderSourceRequest,HostFounderSourceResolution>)(request=>
            request.SourceType!="stardew.wild"?HostFounderSourceResolution.Failed:
            request.SourceId=="Forest"?HostFounderSourceResolution.Mapped("stable"):
            request.SourceId=="Town"?HostFounderSourceResolution.Mapped("alt"):
            HostFounderSourceResolution.Default);

        var exact=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},location:"Forest"),resolver);
        Assert.Equal(HostWildForagePickupStatus.Prepared,exact.Status);
        Assert.Equal("stable",exact.Population);
        Assert.Equal("Forest",exact.SourceId);
        Assert.Equal("stardew.wild",exact.SourceRequest!.SourceType);
        Assert.Equal("A:A,A|B:B,B",CandidateGenesKey(fixture,exact));

        var alt=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},location:"Town"),resolver);
        Assert.Equal(HostWildForagePickupStatus.Prepared,alt.Status);
        Assert.Equal("alt",alt.Population);
        Assert.Equal("A:a,a|B:b,b",CandidateGenesKey(fixture,alt));
        Assert.NotEqual(CandidateGenesKey(fixture,exact),CandidateGenesKey(fixture,alt));

        // 非法地点标识不裁剪/不折叠/不伪造精确映射，仅以 SourceId=null 送解析器。
        var fallback=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},location:"Forest/Deep"),
            resolver);
        Assert.Equal(HostWildForagePickupStatus.Prepared,fallback.Status);
        Assert.Null(fallback.SourceId);
        Assert.Null(fallback.Population);
        Assert.Equal("Forest/Deep",fallback.Evidence!.LocationName);

        // 配置不可信或解析失败在任何写入前拒绝。
        var failed=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},location:"Forest"),
            _=>HostFounderSourceResolution.Failed);
        Assert.Equal(HostWildForagePickupStatus.Rejected,failed.Status);
        Assert.Equal("founder-source-resolution-failed",failed.ErrorCode);
        Assert.Null(failed.Prepared);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
    }

    [Fact]
    public void DeterministicRetryAndDifferentSourcePopulationProduceConsistentIdentityAndAllowedDifference()
    {
        var fixture=new Fixture();
        var physical=new WildPhysicalState();
        var request=Request(fixture,new[]{EmptySlot(0)},quality:2,desiredQuantity:1);
        var first=Plan(fixture,physical,request,Mapped("stable"));
        var second=Plan(fixture,physical,request,Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,first.Status);
        Assert.Equal(first.MaterialId,second.MaterialId);
        Assert.Equal(first.TransactionId,second.TransactionId);
        Assert.Equal(first.BatchKey,second.BatchKey);
        Assert.Equal(first.PhysicalFingerprint,second.PhysicalFingerprint);
        Assert.Equal(first.Prepared!.CandidateJson,second.Prepared!.CandidateJson);
        Assert.Equal(JsonSerializer.Serialize(first.Evidence),JsonSerializer.Serialize(second.Evidence));

        // 不同地点/来源映射允许产生不同遗传结果（不要求必须不同）。
        var other=Plan(fixture,physical,request with {LocationUniqueName="Town"},Mapped("alt"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,other.Status);
        Assert.NotEqual(CandidateGenesKey(fixture,first),CandidateGenesKey(fixture,other));
        Assert.NotEqual(first.MaterialId,other.MaterialId);
    }

    [Fact]
    public void SinglePickupPreservesQualityAndCommitsOneFounderIdentity()
    {
        foreach(int quality in new[]{0,1,2,4})
        {
            var fixture=new Fixture();
            using var harness=new WildHarness(fixture);
            var physical=new WildPhysicalState();
            var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},quality:quality),Mapped("stable"));
            Assert.True(plan.Status==HostWildForagePickupStatus.Prepared,$"quality={quality} error={plan.ErrorCode}");
            Assert.Equal(1,plan.ActualQuantity);
            Assert.False(plan.GathererExtraGranted);
            Assert.Equal(quality,plan.Evidence!.Quality);
            Assert.Equal(1,plan.Evidence.Quantity);
            Assert.Equal(plan.MaterialId,plan.Allocations[0].OutputMaterialId);
            Assert.False(plan.Allocations[0].Merge);
            Assert.Equal(quality,plan.InventoryPlan!.Changes[0].OutputQuality);
            Assert.True(HostWildForagePickupEvidenceCodec.TryReadFromIntent(
                new JointInventoryIntent(plan.Prepared!,plan.InventoryPlan!),out var decoded));
            Assert.Equal(plan.Evidence.TransactionId,decoded!.TransactionId);

            var outcome=Commit(fixture,plan,harness,physical);
            var slot=Assert.Single(physical.Snapshot.Slots);
            Assert.Equal(Slot(0),slot.Address);
            Assert.Equal(plan.MaterialId,slot.MaterialId);
            Assert.Equal(1,slot.Quantity);
            var saved=TransactionCheckpointCodec.Encode(fixture.Store.Export());
            var state=fixture.Restore(fixture.Store.Read())!;
            var material=state.Lifecycle.Find(plan.MaterialId!)!;
            Assert.Equal("core.active",material.State);
            Assert.Equal(quality,plan.InventoryPlan.Changes[0].OutputQuality);
            Assert.Equal(1L,fixture.Store.Read().Revision);
            Assert.NotNull(fixture.Store.Find(plan.TransactionId!));
            Assert.True(FinalConfirm(fixture,outcome.Journal!,saved,physical));
        }
    }

    [Fact]
    public void VanillaGathererQuantityBonusCreatesOneBatchWithoutInflatingFounders()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},desiredQuantity:2),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,plan.Status);
        Assert.Equal(2,plan.ActualQuantity);
        Assert.True(plan.GathererExtraGranted);
        Assert.Equal(2,plan.Evidence!.Quantity);
        Assert.Single(plan.Prepared!.Events);
        Assert.Equal("core.material.founder.registered",plan.Prepared.Events[0].Type);
        Assert.True(CoreSaveCodec.TryDecode(plan.Prepared.CandidateJson,out var snapshot));
        var candidate=fixture.Restore(snapshot!)!;
        Assert.Single(candidate.Lifecycle.Export().Materials.Where(m=>m.Record.MaterialId==plan.MaterialId));
        var founder=candidate.Lifecycle.Find(plan.MaterialId!)!;
        Assert.Equal(2,founder.Quantity);
        Assert.Equal("core.active",founder.State);

        Commit(fixture,plan,harness,physical);
        var slot=Assert.Single(physical.Snapshot.Slots);
        Assert.Equal(2,slot.Quantity);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Single(state.Lifecycle.Export().Materials,
            m=>m.State=="core.active"&&m.Record.Material.Identity.SpeciesId==fixture.SpeciesId);
    }

    [Fact]
    public void GathererQuantityCapsToActualCompatibleCapacityWithoutExtraFounder()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var existing=SeedStable(fixture,harness,physical);
        var slots=new[]{MaterialSlot(0,existing.MaterialId!,1,true,2)};
        var plan=Plan(fixture,physical,Request(fixture,slots,desiredQuantity:2),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,plan.Status);
        Assert.Equal(1,plan.ActualQuantity);
        Assert.False(plan.GathererExtraGranted);
        Assert.Equal(1,plan.Evidence!.Quantity);
        var allocation=Assert.Single(plan.Allocations);
        Assert.True(allocation.Merge);
        Assert.Equal(1,allocation.TransferredQuantity);
        Assert.Equal(2,allocation.OutputQuantity);
        Assert.Single(plan.InventoryPlan!.Changes);
        Assert.Equal(Slot(0),plan.InventoryPlan.Changes[0].Address);
        Assert.Null(plan.InventoryPlan.Changes[0].OutputQuality);

        physical.EntityPresent=true;
        var outcome=harness.Execute(plan,physical);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        var slot=Assert.Single(physical.Snapshot.Slots);
        Assert.Equal(allocation.OutputMaterialId,slot.MaterialId);
        Assert.Equal(2,slot.Quantity);
        var state=fixture.Restore(fixture.Store.Read())!;
        var founder=state.Lifecycle.Find(plan.MaterialId!)!;
        Assert.Equal("core.consumed",founder.State);
        Assert.Equal(1,founder.Quantity);
    }

    [Fact]
    public void FullBackpackWithCompatibleCapacityAcquiresThroughMergeAndCapacityInsufficiencyRejects()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var existing=SeedStable(fixture,harness,physical);
        var fullSlots=new[]{MaterialSlot(0,existing.MaterialId!,1,true,2),UnmanagedSlot(1)};
        var merged=Plan(fixture,physical,Request(fixture,fullSlots,desiredQuantity:1),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,merged.Status);
        Assert.Equal(1,merged.ActualQuantity);
        var allocation=Assert.Single(merged.Allocations);
        Assert.True(allocation.Merge);
        Assert.Equal(2,allocation.OutputQuantity);
        Assert.Single(merged.InventoryPlan!.Changes);
        physical.EntityPresent=true;
        var commit=harness.Execute(merged,physical);
        Assert.Equal(JointCommitStatus.Committed,commit.Status);
        Assert.Equal(2,Assert.Single(physical.Snapshot.Slots).Quantity);

        // 满背包且没有兼容容量：扣物/生成 Core 记录/移除自然实体前拒绝。
        var fixture2=new Fixture();
        using var harness2=new WildHarness(fixture2);
        var physical2=new WildPhysicalState{EntityPresent=true};
        var rejected=Plan(fixture2,physical2,Request(fixture2,new[]{UnmanagedSlot(0)}),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Rejected,rejected.Status);
        Assert.Equal("wild-inventory-full",rejected.ErrorCode);
        Assert.Null(rejected.Prepared);
        Assert.Equal(0L,fixture2.Store.Read().Revision);
        Assert.Empty(fixture2.Store.Export().Receipts);
        Assert.True(physical2.EntityPresent);
        Assert.Empty(physical2.Snapshot.Slots);
    }

    [Fact]
    public void MultiSlotWriteMergesCompatibleCapacityThenAllocatesRemainderToEmptySlot()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var existing=SeedStable(fixture,harness,physical);
        var slots=new[]{MaterialSlot(0,existing.MaterialId!,1,true,2),EmptySlot(1)};
        var plan=Plan(fixture,physical,Request(fixture,slots,desiredQuantity:2),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,plan.Status);
        Assert.Equal(2,plan.ActualQuantity);
        Assert.Equal(2,plan.Allocations.Count);
        Assert.True(plan.Allocations[0].Merge);
        Assert.Equal(1,plan.Allocations[0].TransferredQuantity);
        Assert.False(plan.Allocations[1].Merge);
        Assert.Equal(plan.MaterialId,plan.Allocations[1].OutputMaterialId);
        Assert.Equal(1,plan.Allocations[1].OutputQuantity);
        Assert.Equal(2,plan.InventoryPlan!.Changes.Count);
        Assert.Null(plan.InventoryPlan.Changes[0].OutputQuality);
        Assert.Equal(plan.Quality,plan.InventoryPlan.Changes[1].OutputQuality);

        physical.EntityPresent=true;
        var outcome=harness.Execute(plan,physical);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        var bySlot=physical.Snapshot.Slots.ToDictionary(slot=>slot.Address);
        Assert.Equal(plan.Allocations[0].OutputMaterialId,bySlot[Slot(0)].MaterialId);
        Assert.Equal(2,bySlot[Slot(0)].Quantity);
        Assert.Equal(plan.MaterialId,bySlot[Slot(1)].MaterialId);
        Assert.Equal(1,bySlot[Slot(1)].Quantity);
        Assert.Equal(1,fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(plan.MaterialId!)!.Quantity);
    }

    [Fact]
    public void IncompatibleGeneticMaterialIsNeverMergedAndUsesLegalEmptySlotOrRejects()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var existing=SeedStable(fixture,harness,physical,"stable");
        var stableGenes=GenesKey(fixture,existing.MaterialId!);
        // 相同运行时堆叠标记但 Core 基因型不同：必须跳过不兼容合并。
        var fullSlots=new[]{MaterialSlot(0,existing.MaterialId!,1,true)};
        var rejected=Plan(fixture,physical,Request(fixture,fullSlots,desiredQuantity:1),Mapped("alt"));
        Assert.Equal(HostWildForagePickupStatus.Rejected,rejected.Status);
        Assert.Equal("wild-inventory-full",rejected.ErrorCode);
        Assert.Equal(stableGenes,GenesKey(fixture,existing.MaterialId!));
        Assert.Equal(1,physical.Snapshot.Slots.Count);
        Assert.Equal(existing.MaterialId,physical.Snapshot.Slots[0].MaterialId);

        var withEmpty= new[]{MaterialSlot(0,existing.MaterialId!,1,true),EmptySlot(1)};
        var plan=Plan(fixture,physical,Request(fixture,withEmpty,desiredQuantity:1),Mapped("alt"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,plan.Status);
        var allocation=Assert.Single(plan.Allocations);
        Assert.False(allocation.Merge);
        Assert.Equal(Slot(1),allocation.Address);
        Assert.NotEqual(existing.MaterialId,plan.MaterialId);
        Assert.NotEqual(stableGenes,CandidateGenesKey(fixture,plan));

        // 运行时堆叠字段不兼容（兼容标记为 false）同样不得合并。
        var incompatibleRuntime= new[]{MaterialSlot(0,existing.MaterialId!,1,false)};
        var rejectedRuntime=Plan(fixture,physical,Request(fixture,incompatibleRuntime,desiredQuantity:1),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Rejected,rejectedRuntime.Status);
        Assert.Equal("wild-inventory-full",rejectedRuntime.ErrorCode);
    }

    [Fact]
    public void FlowerColorConstraintMatchesOrRejectsWildPickupAndRejectsColorMismatch()
    {
        var fixture=new Fixture();
        var physical=new WildPhysicalState();
        var redView=new HostStackView(true,"StardewValley.Objects.ColoredObject",ItemId,"B82 Wild Forage",
            0,0xFF0000FFu,"",999,Array.Empty<KeyValuePair<string,string>>());
        var red=new FlowerColor(255,0,0);
        var matched=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},itemView:redView,color:red),
            Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,matched.Status);
        Assert.Equal(red,matched.InventoryPlan!.Changes[0].OutputFlowerColor);
        Assert.Equal(255,matched.Evidence!.ObservedFlowerColorR);
        Assert.Equal(0,matched.Evidence.ObservedFlowerColorG);
        Assert.Equal(0,matched.Evidence.ObservedFlowerColorB);

        var unmatched=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},itemView:redView,color:red),
            Mapped("alt"));
        Assert.Equal(HostWildForagePickupStatus.Rejected,unmatched.Status);
        Assert.Equal("wild-flower-color-unmatched",unmatched.ErrorCode);
        Assert.Null(unmatched.Prepared);

        var invalidFlag=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},itemView:redView,color:null),
            Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Rejected,invalidFlag.Status);
        Assert.Equal("wild-color-invalid",invalidFlag.ErrorCode);

        var wrongColor=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},itemView:redView,
            color:new FlowerColor(0,0,255)),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Rejected,wrongColor.Status);
        Assert.Equal("wild-color-invalid",wrongColor.ErrorCode);
    }

    [Fact]
    public void DuplicateInteractionAndRepeatedTransactionNeverDuplicateMaterialOrQuantity()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)}),Mapped("stable"));
        var outcome=Commit(fixture,plan,harness,physical);
        int materials=fixture.Restore(fixture.Store.Read())!.Lifecycle.Export().Materials.Count;
        var snapshotAfter=physical.Snapshot;

        // 同一日志未清理时重放同一事务：不重复应用、不改动物品/实体。
        var sameJournal=harness.ExecuteInJournal(plan,physical,outcome.Journal!,resetPhysical:false);
        Assert.NotEqual(JointCommitStatus.Committed,sameJournal.Status);
        Assert.Equal(0,sameJournal.ApplyAttempts);
        Assert.False(physical.EntityPresent);
        Assert.Equal(snapshotAfter.Revision,physical.Snapshot.Revision);
        Assert.Equal(snapshotAfter.Slots.ToHashSet(),physical.Snapshot.Slots.ToHashSet());

        // 新会话但 Core 已有同一回执：同样不重复提交。
        var newJournal=new HostJointRecoveryJournal(harness.NewJournalPath(),fixture.SaveId);
        var newSession=harness.ExecuteInJournal(plan,physical,newJournal,resetPhysical:false);
        Assert.Equal(JointCommitStatus.Rejected,newSession.Status);
        Assert.Equal(0,newSession.ApplyAttempts);
        Assert.Equal(materials,fixture.Restore(fixture.Store.Read())!.Lifecycle.Export().Materials.Count);
        Assert.Equal(1,fixture.Store.Export().Receipts.Count);
    }

    [Fact]
    public void SameSlotAfterConsumptionUsesNextGenerationAndDistinctIdentity()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var first=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)}),Mapped("stable"));
        Commit(fixture,first,harness,physical);

        // 终止旧材料并清空槽位，模拟同槽后续合法自然采集。
        var (baseline,observations)=ScanPhysical(fixture,physical);
        var address=Slot(0);
        var time=fixture.Time(11);
        var consume=new BatchJointPreparation(fixture.Store,fixture.Restore,fixture.Core.Merge)
            .PrepareConsumption("consume-b82-"+first.MaterialId,fixture.Core.EffectiveRuleFingerprint!,
                fixture.Store.Read().Revision,baseline,address,1,"sale",time);
        Assert.NotNull(consume);
        Assert.Equal(TransactionStatus.Committed,new CoreTransactions(fixture.Store,fixture.Restore)
            .Commit(consume!.Core).Status);
        physical.Snapshot=new GeneticInventorySnapshot(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        physical.EntityPresent=true;

        var second=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},day:11),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,second.Status);
        Assert.NotEqual(first.MaterialId,second.MaterialId);
        Assert.NotEqual(first.TransactionId,second.TransactionId);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.NotNull(state.Lifecycle.Find(first.MaterialId!));
        Assert.Equal("core.consumed",state.Lifecycle.Find(first.MaterialId!)!.State);
    }

    [Fact]
    public void FailedJointTransactionRollsBackInReverseOrderAndRetryReusesFrozenCandidate()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var request=Request(fixture,new[]{EmptySlot(0)},quality:2);
        var plan=Plan(fixture,physical,request,Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,plan.Status);

        var failed=harness.Execute(plan,physical,new Faults(FailVerify:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
        Assert.Equal(1,failed.ApplyAttempts);
        Assert.Equal(new[]{"inventory.apply","entity.apply","entity.rollback","inventory.rollback"},
            physical.Trace.ToArray());
        Assert.Empty(physical.Snapshot.Slots);
        Assert.True(physical.EntityPresent);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
        var reopened=new HostJointRecoveryJournal(failed.JournalPath,fixture.SaveId);
        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,reopened.Inspect(failed.Checkpoint));
        Assert.True(reopened.TryReadWildForagePickupEvidence(0,out var evidence));
        Assert.Equal(plan.MaterialId,evidence!.MaterialId);
        // 未完成事务不得因实体消失或被替换而误确认提交。
        foreach(var removed in new[]{HostWildForageEntityState.Absent,HostWildForageEntityState.DifferentEntity})
        {
            var unfinished=physical.Clone();unfinished.EntityState=removed;
            Assert.False(FinalConfirm(fixture,reopened,failed.Checkpoint,unfinished));
        }
        Assert.Equal(1,reopened.IntentCount);
        Assert.False(reopened.TryConfirmRollback(failed.Checkpoint,plan.Baseline!,_=>true));
        Assert.True(reopened.TryConfirmRollback(failed.Checkpoint,plan.Baseline!,_=>true,
            _=>true,_=>physical.EntityPresent));
        Assert.Equal(0,reopened.IntentCount);

        var retry=Plan(fixture,physical,request,Mapped("stable"));
        Assert.Equal(plan.MaterialId,retry.MaterialId);
        Assert.Equal(plan.TransactionId,retry.TransactionId);
        Assert.Equal(plan.BatchKey,retry.BatchKey);
        Assert.Equal(plan.Prepared!.CandidateJson,retry.Prepared!.CandidateJson);
        var committed=Commit(fixture,retry,harness,physical);
        Assert.Equal(JointCommitStatus.Committed,committed.Status);
        Assert.Equal(plan.MaterialId,Assert.Single(physical.Snapshot.Slots).MaterialId);
    }

    [Fact]
    public void InventoryAndEntityWriteFailuresCompensateBeforeCoreAndBlockWhenUnprovable()
    {
        // 库存写入失败：未触碰实体，无 Core 记录。
        {
            var fixture=new Fixture();
            using var harness=new WildHarness(fixture);
            var physical=new WildPhysicalState();
            var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)}),Mapped("stable"));
            var failed=harness.Execute(plan,physical,new Faults(FailInventory:true));
            Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
            Assert.Equal(new[]{"inventory.apply","inventory.rollback"},physical.Trace.ToArray());
            Assert.True(physical.EntityPresent);
            Assert.Empty(physical.Snapshot.Slots);
            Assert.Equal(0L,fixture.Store.Read().Revision);
            Assert.Empty(fixture.Store.Export().Receipts);
            Assert.True(failed.Journal!.TryConfirmRollback(failed.Checkpoint,plan.Baseline!,_=>true,
                _=>false,_=>physical.EntityPresent));
        }
        // 实体移除失败：库存已应用后逆序补偿回基线，无孤立 Core 记录。
        {
            var fixture=new Fixture();
            using var harness=new WildHarness(fixture);
            var physical=new WildPhysicalState();
            var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)}),Mapped("stable"));
            var failed=harness.Execute(plan,physical,new Faults(FailEntity:true));
            Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
            Assert.Equal(new[]{"inventory.apply","entity.apply","entity.rollback","inventory.rollback"},
                physical.Trace.ToArray());
            Assert.True(physical.EntityPresent);
            Assert.Empty(physical.Snapshot.Slots);
            Assert.Equal(0L,fixture.Store.Read().Revision);
            Assert.Empty(fixture.Store.Export().Receipts);
        }
        // 逆序补偿失败：状态无法证明，保持日志与阻断，不盲目清理/补发。
        {
            var fixture=new Fixture();
            using var harness=new WildHarness(fixture);
            var physical=new WildPhysicalState();
            var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)}),Mapped("stable"));
            var failed=harness.Execute(plan,physical,new Faults(FailVerify:true,FailEntityRollback:true));
            Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
            Assert.False(physical.EntityPresent);
            Assert.Empty(physical.Snapshot.Slots);
            Assert.False(failed.Journal!.TryConfirmRollback(failed.Checkpoint,plan.Baseline!,_=>true,
                _=>true,_=>physical.EntityPresent));
            Assert.False(failed.Journal.TryConfirmRollback(failed.Checkpoint,plan.Baseline!,_=>true));
            Assert.Equal(1,failed.Journal.IntentCount);
            Assert.Empty(fixture.Store.Export().Receipts);
        }
        // 库存回滚失败：库存保持候选后态而实体仍存在，不能证明回滚。
        {
            var fixture=new Fixture();
            using var harness=new WildHarness(fixture);
            var physical=new WildPhysicalState();
            var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)}),Mapped("stable"));
            var failed=harness.Execute(plan,physical,new Faults(FailVerify:true,FailInventoryRollback:true));
            Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
            Assert.True(physical.EntityPresent);
            Assert.Single(physical.Snapshot.Slots);
            Assert.False(failed.Journal!.TryConfirmRollback(failed.Checkpoint,physical.Snapshot,_=>true,
                _=>true,_=>physical.EntityPresent));
            Assert.Equal(1,failed.Journal.IntentCount);
        }
    }

    [Fact]
    public void SaveReloadAndInterruptedCheckpointRecoveryRequireProvenEntityState()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)}),Mapped("stable"));
        var outcome=Commit(fixture,plan,harness,physical);
        string saved=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var reopened=new HostJointRecoveryJournal(outcome.JournalPath,fixture.SaveId);
        Assert.Equal(HostRecoveryStatus.CheckpointMatches,reopened.Inspect(saved));
        Assert.True(reopened.TryReadWildForagePickupEvidence(0,out var stored));
        Assert.Equal(plan.MaterialId,stored!.MaterialId);
        var history=reopened.ReadHistoryEvidence();
        Assert.Single(history);
        Assert.True(HostCropHistoryAnalyzer.IsCommittedFounder(history[0]));

        // 实体仍在（状态不一致）时最终确认拒绝，日志保留。
        var present=physical.Clone();present.EntityPresent=true;
        Assert.False(FinalConfirm(fixture,reopened,saved,present));
        Assert.Equal(1,reopened.IntentCount);
        // 实体已移除时最终确认通过（先不清日志以便继续验证旧存档回滚路径）。
        Assert.True(FinalConfirm(fixture,reopened,saved,physical));
        Assert.Equal(1,reopened.IntentCount);

        // 旧存档检查点（事务前）且有原实体：回滚日志成功。
        var rollbackJournal=new HostJointRecoveryJournal(outcome.JournalPath,fixture.SaveId);
        var oldPhysical=plan.Baseline!;
        Assert.True(rollbackJournal.TryConfirmRollback(outcome.Checkpoint,oldPhysical,_=>true,
            _=>true,_=>true));
        Assert.Equal(0,rollbackJournal.IntentCount);

        // 新会话正常保存后确认并清理日志。
        var fixture2=new Fixture();
        using var harness2=new WildHarness(fixture2);
        var physical2=new WildPhysicalState();
        var plan2=Plan(fixture2,physical2,Request(fixture2,new[]{EmptySlot(0)}),Mapped("stable"));
        var outcome2=Commit(fixture2,plan2,harness2,physical2);
        string saved2=TransactionCheckpointCodec.Encode(fixture2.Store.Export());
        var reloaded2=new HostJointRecoveryJournal(outcome2.JournalPath,fixture2.SaveId);
        Assert.True(FinalConfirm(fixture2,reloaded2,saved2,physical2,clearJournal:true));
        Assert.Equal(0,reloaded2.IntentCount);
    }

    [Fact]
    public void RollbackAndBatchBoundaryFailClosedWhenNaturalEntityStateIsNotOriginal()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)}),Mapped("stable"));
        var outcome=Commit(fixture,plan,harness,physical);
        string savedBefore=outcome.Checkpoint;
        var reopened=new HostJointRecoveryJournal(outcome.JournalPath,fixture.SaveId);

        // 当前待回滚野生事务的原实体不存在：不能把日志当作可安全回滚。
        Assert.False(reopened.TryConfirmRollback(savedBefore,plan.Baseline!,_=>true,
            _=>true,_=>false));
        Assert.Equal(1,reopened.IntentCount);

        var reopenedBatch=new HostJointRecoveryJournal(outcome.JournalPath,fixture.SaveId);
        int retained=0;
        Assert.False(reopenedBatch.TryConfirmSavedBatchBoundary(fixture.Core,()=>savedBefore,
            ()=>plan.Baseline!,_=>true,PlayerContainer,()=>true,ev=>false,out retained));
        Assert.Equal(0,retained);
        Assert.Equal(1,reopenedBatch.IntentCount);
        Assert.True(reopenedBatch.TryConfirmSavedBatchBoundary(fixture.Core,()=>savedBefore,
            ()=>plan.Baseline!,_=>true,PlayerContainer,()=>true,ev=>true,out retained));
        Assert.Equal(0,retained);
        Assert.Equal(0,reopenedBatch.IntentCount);
    }

    [Fact]
    public void EvidenceCodecRejectsTamperedPlanPayloadAndEntityFingerprint()
    {
        var fixture=new Fixture();
        var physical=new WildPhysicalState();
        var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},desiredQuantity:2),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,plan.Status);
        var evidence=plan.Evidence!;
        var intent=new JointInventoryIntent(plan.Prepared!,plan.InventoryPlan!);
        Assert.True(HostWildForagePickupEvidenceCodec.MatchesIntent(evidence,intent));
        var allocations=evidence.Allocations!;

        JointInventoryIntent WithPayload(HostWildForagePickupEvidence tampered)
        {
            string payload=HostWildForagePickupEvidenceCodec.SerializeEvent(tampered);
            var core=plan.Prepared! with
            {
                Events=Array.AsReadOnly(new[]{new GeneticEventDraft(
                    HostWildForagePickupEvidenceCodec.EventType,plan.MaterialId!,payload)})
            };
            return new JointInventoryIntent(core,plan.InventoryPlan!);
        }
        var tamperedCases=new[]
        {
            evidence with {EntityFingerprint=new string('A',64)},
            evidence with {PhysicalFingerprint=new string('B',64)},
            evidence with {SourceItemFingerprint=new string('C',64)},
            evidence with {Quality=1},
            evidence with {Quantity=1},
            evidence with {TileX=13},
            evidence with {LocationName="Town"},
            evidence with {Allocations=new[]{allocations[0] with {TransferredQuantity=1}}},
            evidence with {Allocations=new[]{allocations[0] with {OutputQuantity=1}}},
            evidence with {Allocations=new[]{allocations[0],allocations[0]}},
            evidence with {Allocations=Array.Empty<HostWildForageAllocationEvidence>()}
        };
        foreach(var tampered in tamperedCases)
        {
            var tamperedIntent=WithPayload(tampered);
            Assert.False(HostWildForagePickupEvidenceCodec.MatchesIntent(tampered,tamperedIntent));
            Assert.False(HostWildForagePickupEvidenceCodec.TryReadFromIntent(tamperedIntent,out _));
        }

        // 载荷同时声明两种渠道或损坏 JSON 均按可疑野生证据 fail-closed。
        string mixed="{\"SpeciesId\":\""+evidence.SpeciesId+"\",\"Address\":{\"AdapterId\":\"stardew.inventory\",\"ContainerId\":\"player:1\",\"SlotId\":\"0\"},\"Quantity\":2,\"PhysicalFingerprint\":\""+evidence.PhysicalFingerprint+"\",\"ShopPurchase\":{},\"ForagePickup\":{}}";
        Assert.True(HostWildForagePickupEvidenceCodec.MentionsForagePickup(
            HostWildForagePickupEvidenceCodec.EventType,mixed));
        Assert.False(HostWildForagePickupEvidenceCodec.TryParsePayload(mixed,out _));
        Assert.False(HostWildForagePickupEvidenceCodec.TryParsePayload("{",out _));
    }

    [Fact]
    public void EntityStateInspectorSeparatesBeforeAppliedAndAmbiguousStates()
    {
        string expected=HostWildForageIdentity.ComputeEntityFingerprint(new string('A',64),"Forest",12,7);
        string other=HostWildForageIdentity.ComputeEntityFingerprint(new string('B',64),"Forest",12,7);
        Assert.Equal(HostWildForageEntityState.PresentOriginal,
            HostWildForageEntityStateInspector.Classify(true,true,expected,expected));
        Assert.Equal(HostWildForageEntityState.Absent,
            HostWildForageEntityStateInspector.Classify(true,false,null,expected));
        Assert.Equal(HostWildForageEntityState.DifferentEntity,
            HostWildForageEntityStateInspector.Classify(true,true,other,expected));
        Assert.Equal(HostWildForageEntityState.DifferentEntity,
            HostWildForageEntityStateInspector.Classify(true,true,null,expected));
        Assert.Equal(HostWildForageEntityState.Unknown,
            HostWildForageEntityStateInspector.Classify(false,false,null,expected));
        Assert.Equal(HostWildForageEntityState.Unknown,
            HostWildForageEntityStateInspector.Classify(true,false,null,"not-hex"));
        Assert.NotEqual(
            HostWildForageIdentity.ComputeEntityFingerprint(new string('A',64),"Forest",12,7),
            HostWildForageIdentity.ComputeEntityFingerprint(new string('A',64),"Forest",13,7));
        Assert.True(HostWildForageEntityStateInspector.MatchesBefore(HostWildForageEntityState.PresentOriginal));
        Assert.False(HostWildForageEntityStateInspector.MatchesBefore(HostWildForageEntityState.Absent));
        Assert.True(HostWildForageEntityStateInspector.MatchesRemoved(HostWildForageEntityState.Absent));
        Assert.True(HostWildForageEntityStateInspector.MatchesRemoved(HostWildForageEntityState.DifferentEntity));
        Assert.False(HostWildForageEntityStateInspector.MatchesRemoved(HostWildForageEntityState.PresentOriginal));
        Assert.False(HostWildForageEntityStateInspector.MatchesRemoved(HostWildForageEntityState.Unknown));
        Assert.True(HostWildForageEntityStateInspector.MatchesCommitted(
            HostWildForageEntityState.Absent,10,10));
        Assert.True(HostWildForageEntityStateInspector.MatchesCommitted(
            HostWildForageEntityState.DifferentEntity,10,9));
        Assert.False(HostWildForageEntityStateInspector.MatchesCommitted(
            HostWildForageEntityState.PresentOriginal,10,10));
        Assert.True(HostWildForageEntityStateInspector.MatchesCommitted(
            HostWildForageEntityState.PresentOriginal,10,11));
        Assert.False(HostWildForageEntityStateInspector.MatchesCommitted(
            HostWildForageEntityState.PresentOriginal,10,9));
        Assert.False(HostWildForageEntityStateInspector.MatchesCommitted(
            HostWildForageEntityState.Unknown,10,11));
        Assert.False(HostWildForageEntityStateInspector.MatchesCommitted(
            HostWildForageEntityState.Absent,-1,10));
    }

    [Fact]
    public void PreviewIsZeroWriteAndRejectsInvalidRequestColorAndUnsupportedItem()
    {
        var fixture=new Fixture();
        var physical=new WildPhysicalState();
        var valid=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)}),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,valid.Status);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
        Assert.Empty(physical.Snapshot.Slots);
        Assert.True(physical.EntityPresent);

        Assert.Equal("wild-inventory-plan-rejected",
            Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0),EmptySlot(0)}) with
            {
                InventorySlotCount=2
            },Mapped("stable")).ErrorCode);

        var bindingView=new HostStackView(true,"StardewValley.Object",ItemId,"B82",0,null,"",999,
            new[]{new KeyValuePair<string,string>("StardewGenetics.Host/material","forged")});
        var existingBinding=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},itemView:bindingView),
            Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Rejected,existingBinding.Status);
        Assert.Equal("wild-item-unsupported",existingBinding.ErrorCode);

        var unmappedView=new HostStackView(true,"StardewValley.Object","(O)999","Unknown",
            0,null,"",999,Array.Empty<KeyValuePair<string,string>>());
        var unmapped=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},
            itemView:unmappedView) with {QualifiedItemId="(O)999"},Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Rejected,unmapped.Status);
        Assert.Equal("wild-item-mapping-invalid",unmapped.ErrorCode);

        var maxStackOne=new HostStackView(true,"StardewValley.Object",ItemId,"B82",0,null,"",1,
            Array.Empty<KeyValuePair<string,string>>());
        var unsupportedStack=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},itemView:maxStackOne),
            Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Rejected,unsupportedStack.Status);
        Assert.Equal("wild-item-unsupported",unsupportedStack.ErrorCode);

        var badQuantity=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},desiredQuantity:3),
            Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Rejected,badQuantity.Status);
        Assert.Equal("wild-quantity-invalid",badQuantity.ErrorCode);
    }

    [Fact]
    public void ConsecutiveWildPickupsKeepIndependentIdentitiesAndRecoveryHistory()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        string journalPath=harness.NewJournalPath();
        var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
        var first=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0),EmptySlot(1)},quality:0),Mapped("stable"));
        physical.EntityPresent=true;
        var firstOutcome=harness.ExecuteInJournal(first,physical,journal,journalPath:journalPath);
        Assert.Equal(JointCommitStatus.Committed,firstOutcome.Status);

        // 第二次在同一自然实体位置模拟新采集物；第一笔已提交日志保留为历史。
        var slots=new[]{MaterialSlot(0,first.MaterialId!,1,true),EmptySlot(1)};
        var second=Plan(fixture,physical,Request(fixture,slots,quality:1,day:11),Mapped("alt"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,second.Status);
        Assert.NotEqual(first.MaterialId,second.MaterialId);
        Assert.NotEqual(first.TransactionId,second.TransactionId);
        physical.EntityPresent=true;
        var secondOutcome=harness.ExecuteInJournal(second,physical,journal,journalPath:journalPath);
        Assert.Equal(JointCommitStatus.Committed,secondOutcome.Status);
        var history=journal.ReadHistoryEvidence();
        Assert.Equal(2,history.Count);
        Assert.All(history,item=>Assert.True(HostCropHistoryAnalyzer.IsCommittedFounder(item)));
        Assert.True(journal.TryReadWildForagePickupEvidence(0,out var firstEvidence));
        Assert.True(journal.TryReadWildForagePickupEvidence(1,out var secondEvidence));
        Assert.Equal(first.MaterialId,firstEvidence!.MaterialId);
        Assert.Equal(second.MaterialId,secondEvidence!.MaterialId);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.active",state.Lifecycle.Find(first.MaterialId!)!.State);
        Assert.Equal("core.active",state.Lifecycle.Find(second.MaterialId!)!.State);
    }

    [Fact]
    public void CompatibleMergesAcrossMultipleStacksWhenBagFull()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var first=SeedStable(fixture,harness,physical);
        // 第二个同基因型兼容堆叠写入槽 1（槽 0 标记不兼容以强制新槽）。
        var seedSlots=new[]{MaterialSlot(0,first.MaterialId!,1,false),EmptySlot(1)};
        var secondSeed=Plan(fixture,physical,Request(fixture,seedSlots),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,secondSeed.Status);
        Assert.Equal(Slot(1),Assert.Single(secondSeed.Allocations).Address);
        physical.EntityPresent=true;
        Assert.Equal(JointCommitStatus.Committed,harness.Execute(secondSeed,physical).Status);
        var bySlot=physical.Snapshot.Slots.ToDictionary(slot=>slot.Address);
        string firstId=bySlot[Slot(0)].MaterialId;
        string secondId=bySlot[Slot(1)].MaterialId;
        Assert.NotEqual(firstId,secondId);

        var fullSlots=new[]
        {
            MaterialSlot(0,firstId,1,true,2),
            MaterialSlot(1,secondId,1,true,2)
        };
        var plan=Plan(fixture,physical,Request(fixture,fullSlots,desiredQuantity:2),Mapped("stable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,plan.Status);
        Assert.Equal(2,plan.ActualQuantity);
        Assert.Equal(2,plan.Allocations.Count);
        Assert.All(plan.Allocations,item=>Assert.True(item.Merge));
        Assert.Equal(new[]{Slot(0),Slot(1)},plan.Allocations.Select(item=>item.Address).ToArray());
        Assert.All(plan.Allocations,item=>Assert.Equal(2,item.OutputQuantity));
        physical.EntityPresent=true;
        var outcome=harness.Execute(plan,physical);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        bySlot=physical.Snapshot.Slots.ToDictionary(slot=>slot.Address);
        Assert.Equal(2,bySlot[Slot(0)].Quantity);
        Assert.Equal(2,bySlot[Slot(1)].Quantity);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.consumed",state.Lifecycle.Find(plan.MaterialId!)!.State);
        Assert.Equal(1,state.Lifecycle.Find(firstId)!.Quantity);
        Assert.Equal("core.consumed",state.Lifecycle.Find(firstId)!.State);
    }

    private sealed class FailingCommitStore:ICoreTransactionStore
    {
        private readonly ICoreTransactionStore inner;
        internal FailingCommitStore(ICoreTransactionStore inner)=>this.inner=inner;
        public CoreSaveSnapshot Read()=>inner.Read();
        public TransactionReceipt? Find(string id)=>inner.Find(id);
        public bool TryCommit(long expectedRevision,CoreSaveSnapshot next,TransactionReceipt receipt)=>false;
    }

    [Fact]
    public void CoreCommitFailureAfterPhysicalApplyKeepsUnprovableStateBlocked()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState();
        var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},quality:2),Mapped("stable"));
        var store=new FailingCommitStore(fixture.Store);
        var failed=harness.Execute(plan,physical,stores:new[]{(ICoreTransactionStore)store});
        Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
        Assert.Equal(1,failed.ApplyAttempts);
        Assert.Equal(new[]{"inventory.apply","entity.apply"},physical.Trace.ToArray());
        Assert.False(physical.EntityPresent);
        Assert.Equal(plan.MaterialId,Assert.Single(physical.Snapshot.Slots).MaterialId);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
        var journal=failed.Journal!;
        Assert.Equal(InventoryApplyState.Applied,journal.GetApplyState(plan.TransactionId!));
        Assert.Equal(1,journal.IntentCount);
        Assert.False(journal.TryConfirmRollback(failed.Checkpoint,physical.Snapshot,_=>true,
            _=>true,_=>true));
        Assert.Equal(1,journal.IntentCount);
    }

    [Fact]
    public void R1ACommittedConfirmationRequiresCombinedProofAndFutureRefreshRule()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState{CurrentDay=10};
        var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},day:10),Mapped("stable"));
        var outcome=Commit(fixture,plan,harness,physical);
        string saved=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var journal=new HostJointRecoveryJournal(outcome.JournalPath,fixture.SaveId);
        var bySlot=physical.Snapshot.Slots.ToDictionary(slot=>slot.Address);
        var material=fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(plan.MaterialId!)!;
        Assert.Equal(10L,material.CreatedAt.Tick/10000);
        Assert.True(HostWildForagePickupEvidenceCodec.TryGetTransactionDay(
            fixture.Restore(fixture.Store.Read()),fixture.SaveId,plan.MaterialId!,out long txDay));
        Assert.Equal(10L,txDay);

        // 同日同指纹实体仍在：无法区分未移除/同指纹替换，必须保守阻断。
        physical.EntityState=HostWildForageEntityState.PresentOriginal;physical.CurrentDay=10;
        Assert.False(FinalConfirm(fixture,journal,saved,physical));
        Assert.Equal(1,journal.IntentCount);

        // 未来自然日刷新可解释同指纹新实体：正常完成的历史事务不被错误阻断。
        physical.CurrentDay=11;
        Assert.True(FinalConfirm(fixture,journal,saved,physical));

        // Absent/DifferentEntity 不是单独充分证据：库存/Core 证明不一致时仍拒绝。
        physical.CurrentDay=10;
        foreach(var removedState in new[]
        {
            HostWildForageEntityState.Absent,HostWildForageEntityState.DifferentEntity
        })
        {
            physical.EntityState=removedState;
            physical.Snapshot=new GeneticInventorySnapshot(AdapterId,1,Array.Empty<GeneticInventorySlot>());
            Assert.False(FinalConfirm(fixture,journal,saved,physical));
            physical.Snapshot=new GeneticInventorySnapshot(AdapterId,1,
                new[]{new GeneticInventorySlot(Slot(0),plan.MaterialId!,2)});
            Assert.False(FinalConfirm(fixture,journal,saved,physical));
            physical.Snapshot=new GeneticInventorySnapshot(AdapterId,
                plan.Baseline!.Revision+1,Array.AsReadOnly(bySlot.Values.ToArray()));
            Assert.True(FinalConfirm(fixture,journal,saved,physical));
        }

        // 未知/地点不可用状态始终阻断。
        physical.EntityState=HostWildForageEntityState.Unknown;
        physical.Snapshot=new GeneticInventorySnapshot(AdapterId,
            plan.Baseline!.Revision+1,Array.AsReadOnly(bySlot.Values.ToArray()));
        Assert.False(FinalConfirm(fixture,journal,saved,physical));

        // 缺少实体证明回调时 journal 自身 fail-closed（不因 Absent 单独放行）。
        physical.EntityState=HostWildForageEntityState.Absent;
        Assert.False(journal.TryConfirmJointCommit(fixture.Core,saved,physical.Snapshot,_=>true,
            history=>CollectForageHistory(journal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false));
    }

    [Fact]
    public void R1AInconsistentEntityInventoryAndUnfinishedRefreshStatesStayBlocked()
    {
        var fixture=new Fixture();
        using var harness=new WildHarness(fixture);
        var physical=new WildPhysicalState{CurrentDay=10};
        var plan=Plan(fixture,physical,Request(fixture,new[]{EmptySlot(0)},day:10),Mapped("stable"));
        var outcome=Commit(fixture,plan,harness,physical);
        string savedBefore=outcome.Checkpoint;
        var afterSnapshot=physical.Clone().Snapshot;
        var journal=new HostJointRecoveryJournal(outcome.JournalPath,fixture.SaveId);

        // 原实体存在但库存已写入：不能回滚或批量截断。
        physical.EntityState=HostWildForageEntityState.PresentOriginal;
        physical.Snapshot=afterSnapshot;
        Assert.False(journal.TryConfirmRollback(savedBefore,physical.Snapshot,_=>true,
            _=>true,ev=>HostWildForageEntityStateInspector.MatchesBefore(physical.EntityState)));
        int retained=0;
        Assert.False(journal.TryConfirmSavedBatchBoundary(fixture.Core,()=>savedBefore,
            ()=>physical.Snapshot,_=>true,PlayerContainer,()=>true,
            ev=>HostWildForageEntityStateInspector.MatchesBefore(physical.EntityState),out retained));
        Assert.Equal(1,journal.IntentCount);

        // 原实体已被日更新/其他模组移除但库存未写入：未完成事务不能被错误确认或回滚清理。
        physical.EntityState=HostWildForageEntityState.Absent;
        physical.Snapshot=plan.Baseline!;
        Assert.False(journal.TryConfirmRollback(savedBefore,plan.Baseline!,_=>true,
            _=>true,ev=>HostWildForageEntityStateInspector.MatchesBefore(physical.EntityState)));
        Assert.False(journal.TryConfirmSavedBatchBoundary(fixture.Core,()=>savedBefore,
            ()=>plan.Baseline!,_=>true,PlayerContainer,()=>true,
            ev=>HostWildForageEntityStateInspector.MatchesBefore(physical.EntityState),out retained));
        Assert.Equal(1,journal.IntentCount);

        // 未持久化原始状态完整（实体仍在、库存基线）时回滚/批量截断才可证明。
        physical.EntityState=HostWildForageEntityState.PresentOriginal;
        var rollbackJournal=new HostJointRecoveryJournal(outcome.JournalPath,fixture.SaveId);
        Assert.True(rollbackJournal.TryConfirmRollback(savedBefore,plan.Baseline!,_=>true,
            _=>true,ev=>HostWildForageEntityStateInspector.MatchesBefore(physical.EntityState)));
        Assert.Equal(0,rollbackJournal.IntentCount);
    }

    [Fact]
    public void R1CDifferentNaturalEntitiesUseIndependentDeterministicSampling()
    {
        var fixture=new Fixture();
        var physical=new WildPhysicalState();
        var request=Request(fixture,new[]{EmptySlot(0)},location:"Forest",day:10,
            desiredQuantity:1);
        var sameA=Plan(fixture,physical,request,Mapped("variable"));
        var sameB=Plan(fixture,physical,request,Mapped("variable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,sameA.Status);
        Assert.Equal(sameA.BatchKey,sameB.BatchKey);
        Assert.Equal(sameA.MaterialId,sameB.MaterialId);
        Assert.Equal(sameA.Prepared!.CandidateJson,sameB.Prepared!.CandidateJson);

        // 同日同地点同物种同品质不同自然实体瓦片：抽样域不同；允许出现不同基因型，也允许相同。
        var tiles=new[]{(12,7),(13,7),(14,7),(15,7),(12,8),(13,8)};
        var plans=tiles.Select(tile=>Plan(fixture,physical,
            request with {TileX=tile.Item1,TileY=tile.Item2},Mapped("variable"))).ToArray();
        Assert.All(plans,item=>Assert.Equal(HostWildForagePickupStatus.Prepared,item.Status));
        Assert.Equal(tiles.Length,plans.Select(item=>item.BatchKey).Distinct(StringComparer.Ordinal).Count());
        Assert.True(plans.Select(item=>CandidateGenesKey(fixture,item)).Distinct(StringComparer.Ordinal).Count()>1);
        // 瓦片只区分自然实体抽样域，不进入物理指纹/材料身份输入；同一实体重试保持同一抽样。
        Assert.Single(plans.Select(item=>item.PhysicalFingerprint).Distinct(StringComparer.Ordinal));
        Assert.Single(plans.Select(item=>item.MaterialId).Distinct(StringComparer.Ordinal));
        var retryTile=Plan(fixture,physical,request with {TileX=14,TileY=7},Mapped("variable"));
        var firstTile=plans.Single(item=>item.TileX==14&&item.TileY==7);
        Assert.Equal(firstTile.BatchKey,retryTile.BatchKey);
        Assert.Equal(firstTile.Prepared!.CandidateJson,retryTile.Prepared!.CandidateJson);

        // 固定单一基因型群体下不同实体 BatchKey 不同但允许相同基因型。
        var stableA=Plan(fixture,physical,request with {TileX=12,TileY=7},Mapped("stable"));
        var stableB=Plan(fixture,physical,request with {TileX=13,TileY=7},Mapped("stable"));
        Assert.NotEqual(stableA.BatchKey,stableB.BatchKey);
        Assert.Equal(CandidateGenesKey(fixture,stableA),CandidateGenesKey(fixture,stableB));

        // 同一次采集的职业额外产物（数量 2）仍共享同一次抽样与同一始祖批次。
        var bonus=Plan(fixture,physical,request with {DesiredQuantity=2},Mapped("variable"));
        Assert.Equal(HostWildForagePickupStatus.Prepared,bonus.Status);
        Assert.Equal(2,bonus.ActualQuantity);
        Assert.Single(bonus.Allocations);
        Assert.Single(bonus.Prepared!.Events);
        Assert.Equal(sameA.BatchKey,bonus.BatchKey);
        Assert.Equal(CandidateGenesKey(fixture,sameA),CandidateGenesKey(fixture,bonus));

        // 商店种子批次算法未改变（独立于野生采样域，仍为同日同店同物种确定性）。
        string shopKeyA=HostShopSeedBatch.ComputeBatchKey(fixture.SaveId,10,"SeedShop",fixture.SpeciesId);
        string shopKeyB=HostShopSeedBatch.ComputeBatchKey(fixture.SaveId,10,"SeedShop",fixture.SpeciesId);
        string shopKeyOtherDay=HostShopSeedBatch.ComputeBatchKey(fixture.SaveId,11,"SeedShop",fixture.SpeciesId);
        Assert.Equal(shopKeyA,shopKeyB);
        Assert.NotEqual(shopKeyA,shopKeyOtherDay);
    }
}
