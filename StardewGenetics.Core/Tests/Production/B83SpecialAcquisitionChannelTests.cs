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

/// <summary>B8.3 特殊获取渠道：特殊订单对象奖励与确定性单物品邮件附件的来源、身份、堆叠、事务与恢复回归。</summary>
public sealed class B83SpecialAcquisitionChannelTests
{
    private static readonly SchemaReference SchemaId=new("B83.schema",1);
    private const string AdapterId="stardew.inventory";
    private const string PlayerContainer="player:1";
    private const string ItemId="(O)920";
    private const string SecondItemId="(O)921";
    private const string UnmappedItemId="(O)999";
    private const string ItemOnlyId="(O)922";

    private sealed class Fixture
    {
        internal string SaveId {get;}="save-b83";
        internal string SpeciesId {get;}="B83.Crop";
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
                    new InitialPopulationEntry(1,Pair("A","A","B","B"))
                },
                FounderPopulations=new[]{
                    new FounderPopulationDefinition("stable",WeightedGenotypes:new[]{
                        new InitialPopulationEntry(1,Pair("A","A","B","B"))
                    }),
                    new FounderPopulationDefinition("alt",WeightedGenotypes:new[]{
                        new InitialPopulationEntry(1,Pair("a","a","b","b"))
                    }),
                    new FounderPopulationDefinition("variable",
                        AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                        ["A"]=new[]{new AlleleWeightEntry("A",1),new AlleleWeightEntry("a",1)},
                        ["B"]=new[]{new AlleleWeightEntry("B",1),new AlleleWeightEntry("b",1)}
                    })
                }
            }));
            Assert.True(Core.Development.Register(new(SpeciesId,2,2,2,2,
                Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
            Assert.True(Core.Bindings.Register(new("stardew",ItemId,MaterialRoles.Item,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew",ItemId,MaterialRoles.Seed,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew",SecondItemId,MaterialRoles.Item,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew",SecondItemId,MaterialRoles.Seed,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew",ItemOnlyId,MaterialRoles.Item,SpeciesId)));
            Core.FreezeRules();
            Store=new InMemoryCoreTransactionStore(Core.CreateSave(SaveId).Export(0));
            Restore=snapshot=>Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;
        }

        internal GeneticTime Time(long day)=>new("stardew:"+SaveId,checked(day*10000L+600));
    }

    private sealed class ChannelState
    {
        internal GeneticInventorySnapshot Snapshot {get;set;}=new(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        internal bool ClaimPending {get;set;}=true;
        internal bool ClaimConsumed {get;set;}
        internal long CurrentDay {get;set;}=10;
        internal List<string> Trace {get;}=new();

        internal ChannelState Clone()=>new ChannelState
        {
            Snapshot=Snapshot with {Slots=Array.AsReadOnly(Snapshot.Slots.ToArray())},
            ClaimPending=ClaimPending,ClaimConsumed=ClaimConsumed,CurrentDay=CurrentDay
        };
    }

    private sealed record Faults(
        bool FailInventory=false,bool FailClaim=false,bool FailVerify=false,
        bool FailInventoryRollback=false,bool FailClaimRollback=false);

    private sealed class ExecuteOutcome
    {
        internal JointCommitStatus Status {get;init;}
        internal JointInventoryIntent? Intent {get;init;}
        internal HostJointRecoveryJournal? Journal {get;init;}
        internal string Checkpoint {get;init;}="";
        internal string JournalPath {get;init;}="";
        internal int ApplyAttempts {get;init;}
    }

    private sealed class ChannelHarness : IDisposable
    {
        private readonly string directory;
        private readonly Fixture fixture;
        private int counter;
        internal ChannelHarness(Fixture fixture)
        {
            this.fixture=fixture;
            directory=Path.Combine(Path.GetTempPath(),"sg-b83-"+Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        internal string NewJournalPath()=>Path.Combine(directory,($"j{counter++}.json"));

        internal ExecuteOutcome ExecuteQuest(HostSpecialOrderRewardPlan plan,ChannelState state,
            Faults? faults=null,IEnumerable<ICoreTransactionStore>? stores=null)
        {
            Assert.Equal(HostSpecialOrderRewardStatus.Prepared,plan.Status);
            string journalPath=NewJournalPath();
            var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
            return ExecuteInJournal(plan.Prepared!,plan.Baseline!,plan.InventoryPlan!,journal,
                intent=>intent.Core.Id==plan.TransactionId&&
                    HostSpecialOrderRewardEvidenceCodec.MatchesIntent(plan.Evidence,intent),
                state,faults,stores,journalPath,resetPhysical:true);
        }

        internal ExecuteOutcome ExecuteMail(HostMailAttachmentPlan plan,ChannelState state,
            Faults? faults=null,IEnumerable<ICoreTransactionStore>? stores=null)
        {
            Assert.Equal(HostMailAttachmentStatus.Prepared,plan.Status);
            string journalPath=NewJournalPath();
            var journal=new HostJointRecoveryJournal(journalPath,fixture.SaveId);
            return ExecuteInJournal(plan.Prepared!,plan.Baseline!,plan.InventoryPlan!,journal,
                intent=>intent.Core.Id==plan.TransactionId&&
                    HostMailAttachmentEvidenceCodec.MatchesIntent(plan.Evidence,intent),
                state,faults,stores,journalPath,resetPhysical:true);
        }

        internal ExecuteOutcome ExecuteInJournal(PreparedTransaction prepared,GeneticInventorySnapshot baseline,
            GeneticInventoryPlan plan,HostJointRecoveryJournal journal,
            Func<JointInventoryIntent,bool> validate,ChannelState state,Faults? faults=null,
            IEnumerable<ICoreTransactionStore>? stores=null,string journalPath="",bool resetPhysical=true)
        {
            faults??=new();
            if(resetPhysical)state.Snapshot=baseline;
            state.Trace.Clear();
            string checkpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
            int applyAttempts=0;
            var adapter=new HostJointInventoryAdapter(baseline,plan,checkpoint,journal,
                ()=>state.Snapshot,geneticPlan=>{
                    applyAttempts++;
                    return ApplyPhysical(baseline,geneticPlan,state,faults);
                });
            var store=stores==null?fixture.Store:stores.First();
            var coordinator=new JointInventoryTransaction(store,adapter,journal.ForNext(checkpoint),
                fixture.Restore,validate);
            var status=coordinator.Begin(prepared,plan);
            return new ExecuteOutcome
            {
                Status=status,Intent=new JointInventoryIntent(prepared,plan),Journal=journal,
                Checkpoint=checkpoint,JournalPath=journalPath,ApplyAttempts=applyAttempts
            };
        }

        private static PlayerSlotWriteStatus ApplyPhysical(GeneticInventorySnapshot baseline,
            GeneticInventoryPlan plan,ChannelState state,Faults faults)
        {
            if(!GeneticInventoryValidation.TryProject(baseline,plan,out var projected)||projected==null)
                return PlayerSlotWriteStatus.Rejected;
            var mutations=new List<HostSlotMutation>();
            bool inventoryAttempted=false;
            mutations.Add(new HostSlotMutation(
                ()=>{
                    if(inventoryAttempted||state.Snapshot.Revision!=baseline.Revision||
                        !state.Snapshot.Slots.ToHashSet().SetEquals(baseline.Slots))return false;
                    inventoryAttempted=true;state.Trace.Add("inventory.apply");
                    if(faults.FailInventory)return false;
                    state.Snapshot=projected;return true;
                },
                ()=>{
                    if(!inventoryAttempted)return true;
                    state.Trace.Add("inventory.rollback");
                    if(faults.FailInventory)
                        return state.Snapshot.Revision==baseline.Revision&&
                            state.Snapshot.Slots.ToHashSet().SetEquals(baseline.Slots);
                    if(faults.FailInventoryRollback)return false;
                    if(state.Snapshot.Revision!=projected.Revision||
                        !state.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots))return false;
                    state.Snapshot=baseline;return true;
                }));
            bool claimAttempted=false;
            mutations.Add(new HostSlotMutation(
                ()=>{
                    if(claimAttempted||!state.ClaimPending||state.ClaimConsumed)return false;
                    claimAttempted=true;state.Trace.Add("claim.apply");
                    if(faults.FailClaim)return false;
                    state.ClaimPending=false;state.ClaimConsumed=true;return true;
                },
                ()=>{
                    if(!claimAttempted)return true;
                    state.Trace.Add("claim.rollback");
                    if(faults.FailClaim)
                        return state.ClaimPending&&!state.ClaimConsumed;
                    if(faults.FailClaimRollback)return false;
                    if(state.ClaimPending&&!state.ClaimConsumed)return true;
                    state.ClaimPending=true;state.ClaimConsumed=false;return true;
                }));
            mutations.Add(new HostSlotMutation(
                ()=>!faults.FailVerify&&state.ClaimConsumed&&!state.ClaimPending&&
                    state.Snapshot.Revision==projected.Revision&&
                    state.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots),()=>true));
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

    private static HostStackView View(string itemId=ItemId,string runtimeType="StardewValley.Object",
        int quality=0,uint? color=null,int maximumStackSize=999,IReadOnlyList<KeyValuePair<string,string>>? modData=null)=>
        new(true,runtimeType,itemId,"B83 Seed",quality,color,"",maximumStackSize,
            modData??Array.Empty<KeyValuePair<string,string>>());

    private static (GeneticInventorySnapshot Baseline,IReadOnlyList<ObservedInventorySlot> Observations)
        ScanPhysical(Fixture fixture,ChannelState state)
    {
        var coreState=fixture.Restore(fixture.Store.Read())!;
        var observations=state.Snapshot.Slots.Select(slot=>new ObservedInventorySlot(slot.Address,
            MaterialBindingCodec.Encode(new(1,fixture.SaveId,slot.MaterialId)),slot.Quantity,
            SpeciesId:fixture.SpeciesId,Kind:GeneticMaterialKind.Individual,
            PhysicalFingerprint:"phys:"+slot.MaterialId,RequireSpeciesMapping:true)).ToArray();
        var scan=InventoryScan.Scan(AdapterId,0,fixture.SaveId,observations,
            coreState.Lifecycle.Find,null,coreState.Lifecycle.FindCarrier);
        Assert.Empty(scan.Issues);
        return (Assert.IsType<GeneticInventorySnapshot>(scan.Snapshot),observations);
    }

    private static HostSpecialOrderRewardRequest QuestRequest(Fixture fixture,
        IReadOnlyList<HostSpecialOrderRewardInventorySlot> slots,string orderKey="OrderA",
        int generationSeed=123,int rewardIndex=0,int quantity=1,long day=10,
        string itemId=ItemId,int category=-74,HostStackView? itemView=null,
        bool hostReady=true,bool hostMain=true,string? playerContainer=null)=>
        new()
        {
            SaveId=fixture.SaveId,AbsoluteDay=day,Time=fixture.Time(day),
            PlayerContainerId=playerContainer??PlayerContainer,PlayerUniqueId=1,
            InventorySlotCount=slots.Count,HostReady=hostReady,HostMainPlayer=hostMain,
            OrderKey=orderKey,GenerationSeed=generationSeed,RewardIndex=rewardIndex,
            QualifiedItemId=itemId,Category=category,Quantity=quantity,
            ItemView=itemView??View(itemId),InventorySlots=slots
        };

    private static HostMailAttachmentRequest MailRequest(Fixture fixture,
        IReadOnlyList<HostMailAttachmentInventorySlot> slots,string mailId="MailA",int quantity=1,
        long day=10,string itemId=ItemId,int category=-74,HostStackView? itemView=null,
        bool hostReady=true,bool hostMain=true,string? playerContainer=null)=>
        new()
        {
            SaveId=fixture.SaveId,AbsoluteDay=day,Time=fixture.Time(day),
            PlayerContainerId=playerContainer??PlayerContainer,PlayerUniqueId=1,
            InventorySlotCount=slots.Count,HostReady=hostReady,HostMainPlayer=hostMain,
            MailId=mailId,QualifiedItemId=itemId,Category=category,Quantity=quantity,
            ItemView=itemView??View(itemId),InventorySlots=slots
        };

    private static HostSpecialOrderRewardPlan PlanQuest(Fixture fixture,ChannelState state,
        HostSpecialOrderRewardRequest request,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver=null)
    {
        var (baseline,observations)=ScanPhysical(fixture,state);
        return HostSpecialOrderRewardPlanner.Prepare(fixture.Core,fixture.Store,baseline,observations,
            fixture.Secret,request,resolver);
    }

    private static HostMailAttachmentPlan PlanMail(Fixture fixture,ChannelState state,
        HostMailAttachmentRequest request,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver=null)
    {
        var (baseline,observations)=ScanPhysical(fixture,state);
        return HostMailAttachmentPlanner.Prepare(fixture.Core,fixture.Store,baseline,observations,
            fixture.Secret,request,resolver);
    }

    private static HostSpecialOrderRewardInventorySlot QuestEmpty(int index,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=true,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
        MaximumStackSize=maximumStackSize
    };

    private static HostSpecialOrderRewardInventorySlot QuestMaterial(int index,string materialId,int quantity,
        bool runtimeStackCompatible=false,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=false,MaterialId=materialId,Quantity=quantity,
        RuntimeStackCompatible=runtimeStackCompatible,MaximumStackSize=maximumStackSize
    };

    private static HostSpecialOrderRewardInventorySlot QuestUnmanaged(int index,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=false,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
        MaximumStackSize=maximumStackSize
    };

    private static HostMailAttachmentInventorySlot MailEmpty(int index,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=true,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
        MaximumStackSize=maximumStackSize
    };

    private static HostMailAttachmentInventorySlot MailMaterial(int index,string materialId,int quantity,
        bool runtimeStackCompatible=false,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=false,MaterialId=materialId,Quantity=quantity,
        RuntimeStackCompatible=runtimeStackCompatible,MaximumStackSize=maximumStackSize
    };

    private static HostMailAttachmentInventorySlot MailUnmanaged(int index,int maximumStackSize=999)=>new()
    {
        Address=Slot(index),Empty=false,MaterialId=null,Quantity=0,RuntimeStackCompatible=false,
        MaximumStackSize=maximumStackSize
    };

    private static Func<HostFounderSourceRequest,HostFounderSourceResolution> Mapped(string population)=>
        _=>HostFounderSourceResolution.Mapped(population);

    private static string GenesKeyOfRecord(GeneticRecord record)=>string.Join("|",
        record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>pair.Key+":"+string.Join(",",pair.Value)));

    private static string QuestCandidateGenes(Fixture fixture,HostSpecialOrderRewardPlan plan)
    {
        Assert.True(CoreSaveCodec.TryDecode(plan.Prepared!.CandidateJson,out var snapshot));
        var record=fixture.Restore(snapshot!)!.Lifecycle.Find(plan.MaterialId!)!.Record;
        return GenesKeyOfRecord(record);
    }

    private static string MailCandidateGenes(Fixture fixture,HostMailAttachmentPlan plan)
    {
        Assert.True(CoreSaveCodec.TryDecode(plan.Prepared!.CandidateJson,out var snapshot));
        var record=fixture.Restore(snapshot!)!.Lifecycle.Find(plan.MaterialId!)!.Record;
        return GenesKeyOfRecord(record);
    }

    private static string[] MaterialGenes(Fixture fixture,string materialId)
    {
        var record=fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(materialId)!.Record;
        return record.Material.Genes["A"].ToArray();
    }

    private static ExecuteOutcome CommitQuest(Fixture fixture,ChannelHarness harness,ChannelState state,
        HostSpecialOrderRewardRequest request,string population="stable",bool resetPhysical=true)
    {
        var plan=PlanQuest(fixture,state,request,Mapped(population));
        Assert.True(plan.Status==HostSpecialOrderRewardStatus.Prepared,
            $"quest plan status={plan.Status} error={plan.ErrorCode}");
        var outcome=harness.ExecuteQuest(plan,state);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        return outcome;
    }

    private static ExecuteOutcome CommitMail(Fixture fixture,ChannelHarness harness,ChannelState state,
        HostMailAttachmentRequest request,string population="stable")
    {
        var plan=PlanMail(fixture,state,request,Mapped(population));
        Assert.True(plan.Status==HostMailAttachmentStatus.Prepared,
            $"mail plan status={plan.Status} error={plan.ErrorCode}");
        var outcome=harness.ExecuteMail(plan,state);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        return outcome;
    }

    private static HostSpecialOrderRewardPlan SeedQuestStable(Fixture fixture,ChannelHarness harness,
        ChannelState state,string population="stable")
    {
        var plan=PlanQuest(fixture,state,QuestRequest(fixture,new[]{QuestEmpty(0)}),Mapped(population));
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,plan.Status);
        var outcome=harness.ExecuteQuest(plan,state);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        return plan;
    }

    private static HostMailAttachmentPlan SeedMailStable(Fixture fixture,ChannelHarness harness,
        ChannelState state,string population="stable")
    {
        var plan=PlanMail(fixture,state,MailRequest(fixture,new[]{MailEmpty(0)}),Mapped(population));
        Assert.Equal(HostMailAttachmentStatus.Prepared,plan.Status);
        var outcome=harness.ExecuteMail(plan,state);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        return plan;
    }

    private static IReadOnlyList<HostCropHistoryBoundaryEvidence>? CollectSpecialHistory(
        HostJointRecoveryJournal journal,IReadOnlyList<HostTransactionHistoryEvidence> history)
    {
        foreach(var item in history)
        {
            if(journal.TryReadSpecialOrderRewardEvidence(item.Index,out var quest)&&quest!=null)
            {
                if(!HostCropHistoryAnalyzer.IsCommittedFounder(item)||quest.TransactionId!=item.TransactionId)
                    return null;
            }
            if(journal.TryReadMailAttachmentEvidence(item.Index,out var mail)&&mail!=null)
            {
                if(!HostCropHistoryAnalyzer.IsCommittedFounder(item)||mail.TransactionId!=item.TransactionId)
                    return null;
            }
        }
        return Array.Empty<HostCropHistoryBoundaryEvidence>();
    }

    [Fact]
    public void QuestAndMailSourceResolutionUseExactGenericInvalidAndDefaultFallback()
    {
        var fixture=new Fixture();
        var state=new ChannelState();
        var slots=new[]{QuestEmpty(0)};
        var exactResolver=new Func<HostFounderSourceRequest,HostFounderSourceResolution>(request=>
            request.SourceType=="stardew.quest"&&request.SourceId=="OrderA"
                ?HostFounderSourceResolution.Mapped("stable"):HostFounderSourceResolution.Default);
        var exact=PlanQuest(fixture,state,QuestRequest(fixture,slots),exactResolver);
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,exact.Status);
        Assert.Equal("stable",exact.Population);
        Assert.Equal("OrderA",exact.SourceId);
        Assert.Equal("stardew.quest",exact.SourceRequest!.SourceType);
        Assert.Equal("A:A,A|B:B,B",QuestCandidateGenes(fixture,exact));

        // 非法订单键不裁剪/不折叠，以 SourceId=null 仅命中通用/默认解析。
        HostFounderSourceRequest? observed=null;
        var genericResolver=new Func<HostFounderSourceRequest,HostFounderSourceResolution>(request=>{
            observed=request;
            return request.SourceId==null?HostFounderSourceResolution.Mapped("alt"):HostFounderSourceResolution.Default;
        });
        var generic=PlanQuest(fixture,state,QuestRequest(fixture,slots,orderKey:"Order/Bad"),genericResolver);
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,generic.Status);
        Assert.Null(generic.SourceId);
        Assert.Null(observed!.SourceId);
        Assert.Equal("stardew.quest",observed.SourceType);
        Assert.Equal("alt",generic.Population);
        Assert.Equal("A:a,a|B:b,b",QuestCandidateGenes(fixture,generic));

        var fallback=PlanQuest(fixture,state,QuestRequest(fixture,slots,orderKey:"OrderB"),null);
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,fallback.Status);
        Assert.Null(fallback.Population);
        Assert.Equal("A:A,A|B:B,B",QuestCandidateGenes(fixture,fallback));

        foreach(var failing in new Func<HostFounderSourceRequest,HostFounderSourceResolution>[]{
            _=>HostFounderSourceResolution.Failed,
            _=>throw new InvalidOperationException("resolver failed")
        })
        {
            var rejected=PlanQuest(fixture,state,QuestRequest(fixture,slots),failing);
            Assert.Equal(HostSpecialOrderRewardStatus.Rejected,rejected.Status);
            Assert.Equal("founder-source-resolution-failed",rejected.ErrorCode);
            Assert.Null(rejected.Prepared);
            Assert.Equal(0L,fixture.Store.Read().Revision);
            Assert.Empty(fixture.Store.Export().Receipts);
        }
        var invalidQuestPopulation=PlanQuest(fixture,state,QuestRequest(fixture,slots),
            _=>HostFounderSourceResolution.Mapped("missing"));
        Assert.Equal(HostSpecialOrderRewardStatus.Rejected,invalidQuestPopulation.Status);
        Assert.Equal("founder-source-population-invalid",invalidQuestPopulation.ErrorCode);
        Assert.Null(invalidQuestPopulation.Prepared);

        var mailSlots=new[]{MailEmpty(0)};
        var mailExactResolver=new Func<HostFounderSourceRequest,HostFounderSourceResolution>(request=>
            request.SourceType=="stardew.mail"&&request.SourceId=="MailA"
                ?HostFounderSourceResolution.Mapped("stable"):HostFounderSourceResolution.Default);
        var mailExact=PlanMail(fixture,state,MailRequest(fixture,mailSlots),mailExactResolver);
        Assert.Equal(HostMailAttachmentStatus.Prepared,mailExact.Status);
        Assert.Equal("stable",mailExact.Population);
        Assert.Equal("MailA",mailExact.SourceId);
        Assert.Equal("stardew.mail",mailExact.SourceRequest!.SourceType);
        Assert.Equal("A:A,A|B:B,B",MailCandidateGenes(fixture,mailExact));

        HostFounderSourceRequest? mailObserved=null;
        var mailGenericResolver=new Func<HostFounderSourceRequest,HostFounderSourceResolution>(request=>{
            mailObserved=request;
            return request.SourceId==null?HostFounderSourceResolution.Mapped("alt"):HostFounderSourceResolution.Default;
        });
        var mailGeneric=PlanMail(fixture,state,MailRequest(fixture,mailSlots,mailId:"Mail/Bad"),
            mailGenericResolver);
        Assert.Equal(HostMailAttachmentStatus.Prepared,mailGeneric.Status);
        Assert.Null(mailGeneric.SourceId);
        Assert.Null(mailObserved!.SourceId);
        Assert.Equal("stardew.mail",mailObserved.SourceType);
        Assert.Equal("alt",mailGeneric.Population);

        var mailFallback=PlanMail(fixture,state,MailRequest(fixture,mailSlots,mailId:"MailB"),null);
        Assert.Equal(HostMailAttachmentStatus.Prepared,mailFallback.Status);
        Assert.Null(mailFallback.Population);
        Assert.Equal("A:A,A|B:B,B",MailCandidateGenes(fixture,mailFallback));

        foreach(var failing in new Func<HostFounderSourceRequest,HostFounderSourceResolution>[]{
            _=>HostFounderSourceResolution.Failed,
            _=>throw new InvalidOperationException("resolver failed")
        })
        {
            var rejected=PlanMail(fixture,state,MailRequest(fixture,mailSlots),failing);
            Assert.Equal(HostMailAttachmentStatus.Rejected,rejected.Status);
            Assert.Equal("founder-source-resolution-failed",rejected.ErrorCode);
            Assert.Null(rejected.Prepared);
            Assert.Equal(0L,fixture.Store.Read().Revision);
            Assert.Empty(fixture.Store.Export().Receipts);
        }
        var invalidMailPopulation=PlanMail(fixture,state,MailRequest(fixture,mailSlots),
            _=>HostFounderSourceResolution.Mapped("missing"));
        Assert.Equal(HostMailAttachmentStatus.Rejected,invalidMailPopulation.Status);
        Assert.Equal("founder-source-population-invalid",invalidMailPopulation.ErrorCode);
        Assert.Null(invalidMailPopulation.Prepared);
    }

    [Fact]
    public void PlannersRejectNonGeneticUnsupportedAndHostDisabledRequestsBeforeWrites()
    {
        var fixture=new Fixture();
        var state=new ChannelState();
        var questSlots=new[]{QuestEmpty(0)};
        var mailSlots=new[]{MailEmpty(0)};
        var questCases=new[]
        {
            QuestRequest(fixture,questSlots,itemId:UnmappedItemId,itemView:View(UnmappedItemId)),
            QuestRequest(fixture,questSlots,itemId:ItemOnlyId,itemView:View(ItemOnlyId)),
            QuestRequest(fixture,questSlots,category:0),
            QuestRequest(fixture,questSlots,itemView:View(runtimeType:"StardewValley.Objects.ColoredObject")),
            QuestRequest(fixture,questSlots,itemView:View(quality:1)),
            QuestRequest(fixture,questSlots,itemView:View(color:0xFF0000FF)),
            QuestRequest(fixture,questSlots,itemView:View(modData:new[]{
                new KeyValuePair<string,string>("Other","1")})),
            QuestRequest(fixture,questSlots,quantity:0),
            QuestRequest(fixture,questSlots,quantity:1000),
            QuestRequest(fixture,questSlots,rewardIndex:-1),
            QuestRequest(fixture,questSlots,hostMain:false),
            QuestRequest(fixture,questSlots,hostReady:false),
            QuestRequest(fixture,questSlots,playerContainer:"player:2")
        };
        foreach(var request in questCases)
        {
            var plan=PlanQuest(fixture,state,request);
            Assert.Equal(HostSpecialOrderRewardStatus.Rejected,plan.Status);
            Assert.Null(plan.Prepared);
            Assert.Null(plan.MaterialId);
            Assert.Equal(0L,fixture.Store.Read().Revision);
            Assert.Empty(fixture.Store.Export().Receipts);
        }
        var mailCases=new[]
        {
            MailRequest(fixture,mailSlots,itemId:UnmappedItemId,itemView:View(UnmappedItemId)),
            MailRequest(fixture,mailSlots,itemId:ItemOnlyId,itemView:View(ItemOnlyId)),
            MailRequest(fixture,mailSlots,category:0),
            MailRequest(fixture,mailSlots,itemView:View(runtimeType:"StardewValley.Objects.ColoredObject")),
            MailRequest(fixture,mailSlots,itemView:View(quality:1)),
            MailRequest(fixture,mailSlots,itemView:View(color:0xFF0000FF)),
            MailRequest(fixture,mailSlots,itemView:View(modData:new[]{
                new KeyValuePair<string,string>("Other","1")})),
            MailRequest(fixture,mailSlots,quantity:0),
            MailRequest(fixture,mailSlots,quantity:1000),
            MailRequest(fixture,mailSlots,hostMain:false),
            MailRequest(fixture,mailSlots,hostReady:false),
            MailRequest(fixture,mailSlots,playerContainer:"player:2")
        };
        foreach(var request in mailCases)
        {
            var plan=PlanMail(fixture,state,request);
            Assert.Equal(HostMailAttachmentStatus.Rejected,plan.Status);
            Assert.Null(plan.Prepared);
            Assert.Null(plan.MaterialId);
            Assert.Equal(0L,fixture.Store.Read().Revision);
            Assert.Empty(fixture.Store.Export().Receipts);
        }
        Assert.Equal("quest-seed-mapping-invalid",
            PlanQuest(fixture,state,QuestRequest(fixture,questSlots,itemId:UnmappedItemId,
                itemView:View(UnmappedItemId))).ErrorCode);
        Assert.Equal("mail-seed-mapping-invalid",
            PlanMail(fixture,state,MailRequest(fixture,mailSlots,itemId:UnmappedItemId,
                itemView:View(UnmappedItemId))).ErrorCode);
    }

    [Fact]
    public void MailTextParserAcceptsOnlySingleDeterministicIdAttachment()
    {
        Assert.True(HostMailAttachmentTextParser.TryParseSingleItemAttachment(
            "Hello @,%item id (O)920 5%% Bye[#]Title",out string id,out int amount,
            out string stripped,out bool rng));
        Assert.Equal("(O)920",id);
        Assert.Equal(5,amount);
        Assert.True(rng);
        Assert.DoesNotContain("%item",stripped);
        Assert.Equal("Hello @, Bye[#]Title",stripped);

        Assert.True(HostMailAttachmentTextParser.TryParseSingleItemAttachment(
            "Body %item id (O)920%%",out id,out amount,out stripped,out rng));
        Assert.Equal("(O)920",id);
        Assert.Equal(1,amount);
        Assert.False(rng);
        Assert.Equal("Body ",stripped);

        Assert.True(HostMailAttachmentTextParser.TryParseSingleItemAttachment(
            "Body %item ID (O)920 3%%",out id,out amount,out stripped,out rng));
        Assert.Equal("(O)920",id);
        Assert.Equal(3,amount);
        Assert.True(HostMailAttachmentTextParser.TryParseSingleItemAttachment(
            "Body %item id (O)920   4%%",out id,out amount,out stripped,out rng));
        Assert.Equal("(O)920",id);
        Assert.Equal(4,amount);
        Assert.True(rng);
        Assert.Equal("Body ",stripped);
        Assert.False(HostMailAttachmentTextParser.TryParseSingleItemAttachment(
            "Body %ITEM ID (O)920 3%%",out _,out _,out _,out _));
        // 原版只按普通空格分词；制表符/换行不能被当作指令关键字或参数分隔。
        Assert.False(HostMailAttachmentTextParser.TryParseSingleItemAttachment(
            "Body %item\tid (O)920 2%%",out _,out _,out _,out _));
        Assert.False(HostMailAttachmentTextParser.TryParseSingleItemAttachment(
            "Body %item id\t(O)920 2%%",out _,out _,out _,out _));
        Assert.False(HostMailAttachmentTextParser.TryParseSingleItemAttachment(
            "Body %item id\n(O)920 2%%",out _,out _,out _,out _));

        foreach(string raw in new[]{
            "No attachment[#]Title",
            "Multi %item id (O)920 1 (O)921 2%%",
            "Object %item object (O)920 1 (O)921 1%%",
            "Money %item money 500%%",
            "Recipe %item craftingRecipe Tea_Sapling%%",
            "Quest %item quest 101%%",
            "Action %action addMail X%% %item id (O)920 1%%",
            "Two %item id (O)920 1%% %item id (O)921 1%%",
            "Unclosed %item id (O)920 1",
            "Zero %item id (O)920 0%%",
            "BadAmount %item id (O)920 abc%%",
            "BadPair %item id (O)920 1 2%%"
        })
            Assert.False(HostMailAttachmentTextParser.TryParseSingleItemAttachment(raw,out _,out _,out _,out _),raw);
        Assert.False(HostMailAttachmentTextParser.TryParseSingleItemAttachment("%item id (O)920 1%% %item id (O)921 1%%",
            out _,out _,out _,out _));
    }

    [Fact]
    public void NewFounderPreservesExistingMaterialAndNeverInitializesUnboundSlots()
    {
        var fixture=new Fixture();
        using var harness=new ChannelHarness(fixture);
        var state=new ChannelState();
        var first=PlanQuest(fixture,state,QuestRequest(fixture,new[]{QuestEmpty(0)}),Mapped("stable"));
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,first.Status);
        var firstRetry=PlanQuest(fixture,state,QuestRequest(fixture,new[]{QuestEmpty(0)}),Mapped("stable"));
        Assert.Equal(first.MaterialId,firstRetry.MaterialId);
        Assert.Equal(first.TransactionId,firstRetry.TransactionId);
        Assert.Equal(first.Prepared!.CandidateJson,firstRetry.Prepared!.CandidateJson);

        // 未绑定占用槽不是合法始祖来源：只允许写入空槽，原未绑定槽保持不变。
        var unboundState=new ChannelState();
        var unboundPlan=PlanQuest(fixture,unboundState,
            QuestRequest(fixture,new[]{QuestUnmanaged(0),QuestEmpty(1)}),Mapped("stable"));
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,unboundPlan.Status);
        var allocation=Assert.Single(unboundPlan.Allocations);
        Assert.Equal(Slot(1),allocation.Address);
        Assert.False(allocation.Merge);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        var fullUnbound=PlanQuest(fixture,unboundState,
            QuestRequest(fixture,new[]{QuestUnmanaged(0)}),Mapped("stable"));
        Assert.Equal(HostSpecialOrderRewardStatus.Rejected,fullUnbound.Status);
        Assert.Equal("quest-inventory-full",fullUnbound.ErrorCode);
        Assert.Null(fullUnbound.Prepared);

        var stable=SeedQuestStable(fixture,harness,state);
        var stableState=state.Clone();
        var stableSlots=new[]{QuestMaterial(0,stable.MaterialId!,1,true,3)};
        var mergePlan=PlanQuest(fixture,state,
            QuestRequest(fixture,stableSlots,quantity:1,generationSeed:999,orderKey:"OrderMerge"),Mapped("stable"));
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,mergePlan.Status);
        var merge=Assert.Single(mergePlan.Allocations);
        Assert.True(merge.Merge);
        Assert.Equal(stable.MaterialId,merge.BaselineMaterialId);
        Assert.Equal(2,merge.OutputQuantity);
        Assert.NotEqual(stable.MaterialId,merge.OutputMaterialId);
        Assert.False(mergePlan.Prepared!.CandidateJson==null);

        // 不同基因型材料不得合并；满包时拒绝且不创建新始祖。
        var altState=new ChannelState();
        using var altHarness=new ChannelHarness(fixture);
        var altPlan=PlanQuest(fixture,altState,QuestRequest(fixture,new[]{QuestEmpty(0)},orderKey:"AltSeed",
            generationSeed:55),Mapped("alt"));
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,altPlan.Status);
        Assert.Equal(JointCommitStatus.Committed,altHarness.ExecuteQuest(altPlan,altState).Status);
        var incompatible=PlanQuest(fixture,altState,
            QuestRequest(fixture,new[]{QuestMaterial(0,altPlan.MaterialId!,1,true)},quantity:1,
                orderKey:"OtherSeed",generationSeed:77),Mapped("stable"));
        Assert.Equal(HostSpecialOrderRewardStatus.Rejected,incompatible.Status);
        Assert.Equal("quest-inventory-full",incompatible.ErrorCode);
        Assert.Null(incompatible.Prepared);
        Assert.Equal(1,altState.Snapshot.Slots.Count);
        Assert.Equal(altPlan.MaterialId,altState.Snapshot.Slots[0].MaterialId);
    }

    [Fact]
    public void RewardBatchSamplingIsDeterministicPerEventAndIndependentAcrossEvents()
    {
        var fixture=new Fixture();
        var state=new ChannelState();
        var slots=new[]{QuestEmpty(0)};
        var questA=QuestRequest(fixture,slots,orderKey:"OrderA",generationSeed:123,day:10);
        var questARepeat=PlanQuest(fixture,state,questA,Mapped("variable"));
        var questAAgain=PlanQuest(fixture,state,questA,Mapped("variable"));
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,questARepeat.Status);
        Assert.Equal(questARepeat.BatchKey,questAAgain.BatchKey);
        Assert.Equal(questARepeat.MaterialId,questAAgain.MaterialId);
        Assert.Equal(questARepeat.Prepared!.CandidateJson,questAAgain.Prepared!.CandidateJson);

        // 同一合法订单实例跨日领取仍保持同一批次与基因型。
        var questNextDay=PlanQuest(fixture,state,questA with {
            AbsoluteDay=11,Time=fixture.Time(11)},Mapped("variable"));
        Assert.Equal(questARepeat.BatchKey,questNextDay.BatchKey);
        Assert.Equal(questARepeat.MaterialId,questNextDay.MaterialId);
        Assert.Equal(QuestCandidateGenes(fixture,questARepeat),QuestCandidateGenes(fixture,questNextDay));

        var questEvents=Enumerable.Range(0,8).Select(seed=>PlanQuest(fixture,state,
            questA with {GenerationSeed=200+seed},Mapped("variable"))).ToArray();
        Assert.All(questEvents,plan=>Assert.Equal(HostSpecialOrderRewardStatus.Prepared,plan.Status));
        Assert.Equal(8,questEvents.Select(plan=>plan.BatchKey).Distinct(StringComparer.Ordinal).Count());
        Assert.True(questEvents.Select(plan=>QuestCandidateGenes(fixture,plan))
            .Distinct(StringComparer.Ordinal).Count()>1);
        Assert.NotEqual(questARepeat.BatchKey,
            PlanQuest(fixture,state,questA with {OrderKey="OrderB"},Mapped("variable")).BatchKey);

        var mailSlots=new[]{MailEmpty(0)};
        var mailA=MailRequest(fixture,mailSlots,mailId:"MailA",day:10);
        var mailRepeat=PlanMail(fixture,state,mailA,Mapped("variable"));
        var mailAgain=PlanMail(fixture,state,mailA,Mapped("variable"));
        Assert.Equal(HostMailAttachmentStatus.Prepared,mailRepeat.Status);
        Assert.Equal(mailRepeat.BatchKey,mailAgain.BatchKey);
        Assert.Equal(mailRepeat.Prepared!.CandidateJson,mailAgain.Prepared!.CandidateJson);
        // R1-C：原版没有可靠投递实例 ID，同一邮件/附件内容不因领取日变化而重新抽样。
        var mailOtherDay=PlanMail(fixture,state,mailA with {
            AbsoluteDay=11,Time=fixture.Time(11)},Mapped("variable"));
        Assert.Equal(mailRepeat.BatchKey,mailOtherDay.BatchKey);
        Assert.Equal(mailRepeat.MaterialId,mailOtherDay.MaterialId);
        Assert.Equal(mailRepeat.TransactionId,mailOtherDay.TransactionId);
        Assert.Equal(mailRepeat.PhysicalFingerprint,mailOtherDay.PhysicalFingerprint);
        Assert.Equal(MailCandidateGenes(fixture,mailRepeat),MailCandidateGenes(fixture,mailOtherDay));
        var mailDays=Enumerable.Range(10,8).Select(day=>PlanMail(fixture,state,
            mailA with {AbsoluteDay=day,Time=fixture.Time(day)},Mapped("variable"))).ToArray();
        Assert.All(mailDays,plan=>Assert.Equal(mailRepeat.BatchKey,plan.BatchKey));
        Assert.All(mailDays,plan=>Assert.Equal(MailCandidateGenes(fixture,mailRepeat),
            MailCandidateGenes(fixture,plan)));
        Assert.NotEqual(mailRepeat.BatchKey,
            PlanMail(fixture,state,mailA with {MailId="MailB"},Mapped("variable")).BatchKey);
        var mailOtherAmount=PlanMail(fixture,state,mailA with {Quantity=2},Mapped("variable"));
        Assert.Equal(HostMailAttachmentStatus.Prepared,mailOtherAmount.Status);
        Assert.NotEqual(mailRepeat.BatchKey,mailOtherAmount.BatchKey);
        Assert.NotEqual(mailRepeat.PhysicalFingerprint,mailOtherAmount.PhysicalFingerprint);
        var mailOtherItem=PlanMail(fixture,state,
            MailRequest(fixture,mailSlots,mailId:"MailA",day:10,itemId:SecondItemId,
                itemView:View(SecondItemId)),Mapped("variable"));
        Assert.Equal(HostMailAttachmentStatus.Prepared,mailOtherItem.Status);
        Assert.NotEqual(mailRepeat.BatchKey,mailOtherItem.BatchKey);
    }

    [Fact]
    public void R1CMailSamplingIgnoresClaimDayRetryAndFutureRepeatRedeliveryKeepsIdentityDistinct()
    {
        var fixture=new Fixture();
        using var harness=new ChannelHarness(fixture);
        var state=new ChannelState();
        var request=MailRequest(fixture,new[]{MailEmpty(0)},mailId:"MailR1C",day:10);
        var plan=PlanMail(fixture,state,request,Mapped("variable"));
        Assert.Equal(HostMailAttachmentStatus.Prepared,plan.Status);
        var genes=MailCandidateGenes(fixture,plan);

        // 规划阶段失败/重试确定性（同一输入重复规划与跨日规划一致）。
        var repeat=PlanMail(fixture,state,request,Mapped("variable"));
        Assert.Equal(plan.BatchKey,repeat.BatchKey);
        Assert.Equal(plan.MaterialId,repeat.MaterialId);
        Assert.Equal(plan.TransactionId,repeat.TransactionId);
        Assert.Equal(genes,MailCandidateGenes(fixture,repeat));
        var nextDay=PlanMail(fixture,state,request with {
            AbsoluteDay=12,Time=fixture.Time(12)},Mapped("variable"));
        Assert.Equal(plan.BatchKey,nextDay.BatchKey);
        Assert.Equal(plan.MaterialId,nextDay.MaterialId);
        Assert.Equal(plan.TransactionId,nextDay.TransactionId);
        Assert.Equal(plan.PhysicalFingerprint,nextDay.PhysicalFingerprint);
        Assert.Equal(genes,MailCandidateGenes(fixture,nextDay));

        // 失败事务回滚后重试复用同批次/始祖身份，不重抽基因型。
        var failed=harness.ExecuteMail(plan,state,new Faults(FailVerify:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
        Assert.Equal(new[]{"inventory.apply","claim.apply","claim.rollback","inventory.rollback"},
            state.Trace.ToArray());
        Assert.True(state.ClaimPending);
        Assert.False(state.ClaimConsumed);
        Assert.Equal(0L,state.Snapshot.Revision);
        var failedJournal=new HostJointRecoveryJournal(failed.JournalPath,fixture.SaveId);
        Assert.True(failedJournal.TryConfirmRollback(failed.Checkpoint,plan.Baseline!,_=>true,
            null,null,_=>true,_=>true));
        Assert.Equal(0,failedJournal.IntentCount);
        var retry=PlanMail(fixture,state,request,Mapped("variable"));
        Assert.Equal(plan.BatchKey,retry.BatchKey);
        Assert.Equal(plan.MaterialId,retry.MaterialId);
        Assert.Equal(plan.TransactionId,retry.TransactionId);
        Assert.Equal(plan.Prepared!.CandidateJson,retry.Prepared!.CandidateJson);
        Assert.Equal(genes,MailCandidateGenes(fixture,retry));

        // 跨日实际领取成功：日期推进后的规划仍使用同一批次/材料身份/事务身份/基因型。
        var crossDay=PlanMail(fixture,state,request with {
            AbsoluteDay=12,Time=fixture.Time(12)},Mapped("variable"));
        Assert.Equal(plan.BatchKey,crossDay.BatchKey);
        Assert.Equal(plan.MaterialId,crossDay.MaterialId);
        Assert.Equal(plan.TransactionId,crossDay.TransactionId);
        Assert.Equal(plan.PhysicalFingerprint,crossDay.PhysicalFingerprint);
        Assert.Equal(genes,MailCandidateGenes(fixture,crossDay));
        var committed=harness.ExecuteMail(crossDay,state);
        Assert.Equal(JointCommitStatus.Committed,committed.Status);
        Assert.Equal(1,committed.ApplyAttempts);
        Assert.True(state.ClaimConsumed);
        var firstMaterial=state.Snapshot.Slots[0].MaterialId;
        Assert.Equal(plan.MaterialId,firstMaterial);

        // 未来合法重复投递（同存档/同邮件 ID/同附件内容）：保守沿用同批次与同基因型，
        // 但材料/事务身份由 B8.0-R 代次探测区分，不产生身份冲突；兼容堆叠合并保持数量守恒。
        var redeliveryState=state.Clone();
        redeliveryState.ClaimPending=true;
        redeliveryState.ClaimConsumed=false;
        redeliveryState.CurrentDay=25;
        var redeliveryRequest=MailRequest(fixture,
            new[]{MailMaterial(0,firstMaterial,1,true)},mailId:"MailR1C",day:25);
        var redelivery=PlanMail(fixture,redeliveryState,redeliveryRequest,Mapped("variable"));
        Assert.Equal(HostMailAttachmentStatus.Prepared,redelivery.Status);
        Assert.Equal(plan.BatchKey,redelivery.BatchKey);
        Assert.Equal(genes,MailCandidateGenes(fixture,redelivery));
        Assert.NotEqual(firstMaterial,redelivery.MaterialId);
        Assert.NotEqual(plan.TransactionId,redelivery.TransactionId);
        var redeliveryOutcome=harness.ExecuteMail(redelivery,redeliveryState);
        Assert.Equal(JointCommitStatus.Committed,redeliveryOutcome.Status);
        var slot=Assert.Single(redeliveryState.Snapshot.Slots);
        Assert.Equal(Slot(0),slot.Address);
        Assert.Equal(2,slot.Quantity);
        Assert.NotEqual(firstMaterial,slot.MaterialId);
        var merged=redelivery.Allocations.Single();
        Assert.True(merged.Merge);
        Assert.Equal(redelivery.MaterialId,redelivery.Evidence!.MaterialId);
        Assert.Equal(2,merged.OutputQuantity);
        Assert.Equal(1,merged.BaselineQuantity);
        Assert.Equal(1,merged.TransferredQuantity);
        Assert.Equal(merged.OutputMaterialId,slot.MaterialId);
    }

    [Fact]
    public void R1ARecoveryProofsRequireJointStateAndEligibilityAndAllowHistoricalFutureState()
    {
        var fixture=new Fixture();
        using var harness=new ChannelHarness(fixture);
        var questState=new ChannelState{CurrentDay=10};
        var questRequest=QuestRequest(fixture,new[]{QuestEmpty(0)},day:10);
        var questOutcome=CommitQuest(fixture,harness,questState,questRequest);
        string questSaved=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var questJournal=new HostJointRecoveryJournal(questOutcome.JournalPath,fixture.SaveId);
        var emptyInventory=new GeneticInventorySnapshot(AdapterId,0,Array.Empty<GeneticInventorySlot>());
        // 订单消失/实例替换回调即使返回真，也不能弥补库存/联合证明未成立。
        Assert.False(questJournal.TryConfirmJointCommit(fixture.Core,questSaved,emptyInventory,_=>true,
            history=>CollectSpecialHistory(questJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false,
            verifyQuestRewardClaimed:(_,_)=>true));
        Assert.Equal(1,questJournal.IntentCount);
        // 缺少回调/未知领取状态均 fail-closed。
        Assert.False(questJournal.TryConfirmJointCommit(fixture.Core,questSaved,questState.Snapshot,_=>true,
            history=>CollectSpecialHistory(questJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false));
        Assert.False(questJournal.TryConfirmJointCommit(fixture.Core,questSaved,questState.Snapshot,_=>true,
            history=>CollectSpecialHistory(questJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false,
            verifyQuestRewardClaimed:(_,_)=>false));
        Assert.Equal(1,questJournal.IntentCount);
        // 联合证明成立后，历史订单已移除/被新实例替换允许作为已领取证明。
        Assert.True(questJournal.TryConfirmJointCommit(fixture.Core,questSaved,questState.Snapshot,_=>true,
            history=>CollectSpecialHistory(questJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:true,
            verifyQuestRewardClaimed:(_,_)=>HostSpecialOrderRewardIdentity.MatchesCommittedClaim(false,false,false)));
        Assert.Equal(0,questJournal.IntentCount);

        var mailState=new ChannelState{CurrentDay=10};
        var mailRequest=MailRequest(fixture,new[]{MailEmpty(0)},mailId:"MailProof",day:10);
        var mailOutcome=CommitMail(fixture,harness,mailState,mailRequest);
        string mailSaved=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var mailJournal=new HostJointRecoveryJournal(mailOutcome.JournalPath,fixture.SaveId);
        var committedMail=fixture.Restore(fixture.Store.Read())!;
        Assert.True(mailJournal.TryReadMailAttachmentEvidence(0,out var mailEvidence));
        Assert.True(HostMailAttachmentEvidenceCodec.TryGetTransactionDay(committedMail,fixture.SaveId,
            mailEvidence!.MaterialId,out long transactionDay));
        Assert.Equal(10L,transactionDay);
        // 邮件消失/已读/跨日回调即使返回真，也不能弥补库存/联合证明未成立。
        Assert.False(mailJournal.TryConfirmJointCommit(fixture.Core,mailSaved,emptyInventory,_=>true,
            history=>CollectSpecialHistory(mailJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false,
            verifyMailClaimed:(_,_)=>HostMailAttachmentIdentity.MatchesCommittedClaim(false,false,
                transactionDay,10)));
        Assert.Equal(1,mailJournal.IntentCount);
        Assert.False(mailJournal.TryConfirmJointCommit(fixture.Core,mailSaved,emptyInventory,_=>true,
            history=>CollectSpecialHistory(mailJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false,
            verifyMailClaimed:(_,_)=>HostMailAttachmentIdentity.MatchesCommittedClaim(false,true,
                transactionDay,11)));
        Assert.Equal(1,mailJournal.IntentCount);
        Assert.False(mailJournal.TryConfirmJointCommit(fixture.Core,mailSaved,mailState.Snapshot,_=>true,
            history=>CollectSpecialHistory(mailJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false));
        Assert.False(mailJournal.TryConfirmJointCommit(fixture.Core,mailSaved,mailState.Snapshot,_=>true,
            history=>CollectSpecialHistory(mailJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false,
            verifyMailClaimed:(_,_)=>false));
        Assert.Equal(1,mailJournal.IntentCount);
        Assert.True(mailJournal.TryConfirmJointCommit(fixture.Core,mailSaved,mailState.Snapshot,_=>true,
            history=>CollectSpecialHistory(mailJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:true,
            verifyMailClaimed:(_,_)=>HostMailAttachmentIdentity.MatchesCommittedClaim(false,true,
                transactionDay,11)));
        Assert.Equal(0,mailJournal.IntentCount);

        // 未持久化邮件尾项：失败补偿恢复领取前态；资格缺失/未知回调/跨日未完成均不能确认回滚或提交。
        var pendingState=new ChannelState{CurrentDay=99};
        var pendingRequest=MailRequest(fixture,new[]{MailEmpty(0)},mailId:"MailRollback",day:10);
        var pendingPlan=PlanMail(fixture,pendingState,pendingRequest,Mapped("stable"));
        Assert.Equal(HostMailAttachmentStatus.Prepared,pendingPlan.Status);
        var failed=harness.ExecuteMail(pendingPlan,pendingState,new Faults(FailVerify:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
        Assert.Equal(new[]{"inventory.apply","claim.apply","claim.rollback","inventory.rollback"},
            pendingState.Trace.ToArray());
        Assert.True(pendingState.ClaimPending);
        Assert.False(pendingState.ClaimConsumed);
        Assert.Equal(0L,pendingState.Snapshot.Revision);
        var pendingJournal=new HostJointRecoveryJournal(failed.JournalPath,fixture.SaveId);
        Assert.False(pendingJournal.TryConfirmRollback(failed.Checkpoint,pendingPlan.Baseline!,_=>true,
            null,null,_=>true,_=>false));
        Assert.Equal(1,pendingJournal.IntentCount);
        Assert.False(pendingJournal.TryConfirmJointCommit(fixture.Core,failed.Checkpoint,
            pendingState.Snapshot,_=>true,history=>CollectSpecialHistory(pendingJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false,
            verifyMailClaimed:(_,_)=>true));
        Assert.Equal(1,pendingJournal.IntentCount);
        int retained=0;
        Assert.False(pendingJournal.TryConfirmSavedBatchBoundary(fixture.Core,()=>failed.Checkpoint,
            ()=>pendingPlan.Baseline!,_=>true,PlayerContainer,()=>true,null,null,_=>false,out retained));
        Assert.Equal(1,pendingJournal.IntentCount);
        Assert.True(pendingJournal.TryConfirmSavedBatchBoundary(fixture.Core,()=>failed.Checkpoint,
            ()=>pendingPlan.Baseline!,_=>true,PlayerContainer,()=>true,null,null,_=>true,out retained));
        Assert.Equal(0,retained);
        Assert.Equal(0,pendingJournal.IntentCount);

        // 严格的回滚前态判定：订单必须原实例存在/完成/仍待领取；邮件必须唯一未读首条。
        Assert.True(HostSpecialOrderRewardIdentity.MatchesBeforeClaim(true,true,true));
        Assert.False(HostSpecialOrderRewardIdentity.MatchesBeforeClaim(false,false,false));
        Assert.False(HostSpecialOrderRewardIdentity.MatchesBeforeClaim(true,false,false));
        Assert.False(HostSpecialOrderRewardIdentity.MatchesBeforeClaim(true,true,false));
        Assert.True(HostMailAttachmentIdentity.MatchesBeforeClaim(false,true));
        Assert.False(HostMailAttachmentIdentity.MatchesBeforeClaim(false,false));
        Assert.False(HostMailAttachmentIdentity.MatchesBeforeClaim(true,true));
        Assert.False(HostMailAttachmentIdentity.MatchesBeforeClaim(true,false));
    }

    [Fact]
    public void R1DMailStatePolicyRejectsDuplicateOrReadSeedMailBeforeClaim()
    {
        Assert.True(HostMailAttachmentIdentity.CanClaim(true,true,false));
        Assert.False(HostMailAttachmentIdentity.CanClaim(false,true,false));
        Assert.False(HostMailAttachmentIdentity.CanClaim(true,false,false));
        Assert.False(HostMailAttachmentIdentity.CanClaim(true,true,true));
        Assert.True(HostMailAttachmentIdentity.MatchesBeforeClaim(false,true));
        Assert.False(HostMailAttachmentIdentity.MatchesBeforeClaim(false,false));
        Assert.False(HostMailAttachmentIdentity.MatchesBeforeClaim(true,true));
        Assert.False(HostMailAttachmentIdentity.MatchesBeforeClaim(true,false));
        // 复杂邮件/非单指令文本仍由解析器拒绝并保留原版路径。
        foreach(string raw in new[]{
            "No attachment[#]Title",
            "Action %action addMail X%% %item id (O)920 1%%",
            "Multi %item id (O)920 1%% %item id (O)921 1%%"})
            Assert.False(HostMailAttachmentTextParser.TryParseSingleItemAttachment(raw,out _,out _,out _,out _));
    }

    [Fact]
    public void QuestTransactionCommitsClaimAndInventoryTogetherAndRejectsDuplicateClaim()
    {
        var fixture=new Fixture();
        using var harness=new ChannelHarness(fixture);
        var state=new ChannelState();
        var plan=PlanQuest(fixture,state,QuestRequest(fixture,new[]{QuestEmpty(0)}),Mapped("stable"));
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,plan.Status);
        var outcome=harness.ExecuteQuest(plan,state);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        Assert.Equal(1,outcome.ApplyAttempts);
        Assert.True(state.ClaimConsumed);
        Assert.False(state.ClaimPending);
        var slot=Assert.Single(state.Snapshot.Slots);
        Assert.Equal(Slot(0),slot.Address);
        Assert.Equal(plan.MaterialId,slot.MaterialId);
        Assert.Equal(1,slot.Quantity);
        Assert.True(fixture.Store.Find(plan.TransactionId!)!=null);
        Assert.True(outcome.Journal!.TryReadSpecialOrderRewardEvidence(0,out var evidence));
        Assert.Equal(plan.Evidence!.TransactionId,evidence!.TransactionId);
        Assert.Equal("OrderA",evidence.OrderKey);
        Assert.Equal(123,evidence.GenerationSeed);

        // 重复执行同一冻结事务或已消费领取状态均不会重复发放。
        var duplicate=harness.ExecuteInJournal(plan.Prepared!,plan.Baseline!,plan.InventoryPlan!,
            outcome.Journal,intent=>intent.Core.Id==plan.TransactionId&&
                HostSpecialOrderRewardEvidenceCodec.MatchesIntent(plan.Evidence,intent),
            state,resetPhysical:false);
        Assert.Equal(JointCommitStatus.Rejected,duplicate.Status);
        Assert.Equal(0,duplicate.ApplyAttempts);
        Assert.Single(state.Snapshot.Slots);
        Assert.Equal(1,state.Snapshot.Slots[0].Quantity);
        Assert.Equal(1,fixture.Store.Export().Receipts.Count);
    }

    [Fact]
    public void MailTransactionCommitsClaimAndInventoryTogetherAndRejectsDuplicateClaim()
    {
        var fixture=new Fixture();
        using var harness=new ChannelHarness(fixture);
        var state=new ChannelState();
        var plan=PlanMail(fixture,state,MailRequest(fixture,new[]{MailEmpty(0)}),Mapped("stable"));
        Assert.Equal(HostMailAttachmentStatus.Prepared,plan.Status);
        var outcome=harness.ExecuteMail(plan,state);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        Assert.True(state.ClaimConsumed);
        Assert.False(state.ClaimPending);
        var slot=Assert.Single(state.Snapshot.Slots);
        Assert.Equal(plan.MaterialId,slot.MaterialId);
        Assert.True(fixture.Store.Find(plan.TransactionId!)!=null);
        Assert.True(outcome.Journal!.TryReadMailAttachmentEvidence(0,out var evidence));
        Assert.Equal("MailA",evidence!.MailId);
        Assert.Equal(0,evidence.MailboxIndex);

        var duplicate=harness.ExecuteInJournal(plan.Prepared!,plan.Baseline!,plan.InventoryPlan!,
            outcome.Journal,intent=>intent.Core.Id==plan.TransactionId&&
                HostMailAttachmentEvidenceCodec.MatchesIntent(plan.Evidence,intent),
            state,resetPhysical:false);
        Assert.Equal(JointCommitStatus.Rejected,duplicate.Status);
        Assert.Equal(0,duplicate.ApplyAttempts);
        Assert.Single(state.Snapshot.Slots);
        Assert.Equal(1,fixture.Store.Export().Receipts.Count);
    }

    [Fact]
    public void CompatibleStackingAndMultiSlotAllocationCoverQuantityConservation()
    {
        var fixture=new Fixture();
        using var harness=new ChannelHarness(fixture);
        var state=new ChannelState();
        var first=SeedQuestStable(fixture,harness,state);
        var seedSlots=new[]{QuestMaterial(0,first.MaterialId!,1,true,3),QuestEmpty(1,999)};
        var mergePlan=PlanQuest(fixture,state,
            QuestRequest(fixture,seedSlots,orderKey:"OrderMerge",generationSeed:88,quantity:3),Mapped("stable"));
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,mergePlan.Status);
        Assert.Equal(3,mergePlan.Quantity);
        Assert.Equal(2,mergePlan.Allocations.Count);
        var firstAllocation=mergePlan.Allocations[0];
        Assert.True(firstAllocation.Merge);
        Assert.Equal(Slot(0),firstAllocation.Address);
        Assert.Equal(3,firstAllocation.OutputQuantity);
        var newAllocation=mergePlan.Allocations[1];
        Assert.False(newAllocation.Merge);
        Assert.Equal(Slot(1),newAllocation.Address);
        Assert.Equal(1,newAllocation.OutputQuantity);
        Assert.Equal(mergePlan.MaterialId,newAllocation.OutputMaterialId);
        state.ClaimPending=true;state.ClaimConsumed=false;
        var outcome=harness.ExecuteQuest(mergePlan,state);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        var bySlot=state.Snapshot.Slots.ToDictionary(slot=>slot.Address);
        Assert.Equal(3,bySlot[Slot(0)].Quantity);
        Assert.Equal(1,bySlot[Slot(1)].Quantity);
        Assert.Equal(firstAllocation.OutputMaterialId,bySlot[Slot(0)].MaterialId);
        Assert.Equal(mergePlan.MaterialId,bySlot[Slot(1)].MaterialId);
        var coreState=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.consumed",coreState.Lifecycle.Find(first.MaterialId!)!.State);
        Assert.Equal("core.active",coreState.Lifecycle.Find(mergePlan.MaterialId!)!.State);
        Assert.Equal(1,coreState.Lifecycle.Find(mergePlan.MaterialId!)!.Quantity);
        Assert.Equal("core.active",coreState.Lifecycle.Find(firstAllocation.OutputMaterialId)!.State);
        Assert.Equal(3,coreState.Lifecycle.Find(firstAllocation.OutputMaterialId)!.Quantity);
        Assert.Equal("core.active",coreState.Lifecycle.Find(newAllocation.OutputMaterialId)!.State);

        // 满包但兼容堆叠容量足够时允许全部合并，不新增槽位。
        var fullState=new ChannelState();
        using var fullHarness=new ChannelHarness(fixture);
        _=SeedMailStable(fixture,fullHarness,fullState);
        var fullSlots=new[]{MailMaterial(0,fullState.Snapshot.Slots[0].MaterialId,1,true,3)};
        fullState.ClaimPending=true;fullState.ClaimConsumed=false;
        var fullPlan=PlanMail(fixture,fullState,
            MailRequest(fixture,fullSlots,mailId:"MailMerge",quantity:2,day:12),Mapped("stable"));
        Assert.Equal(HostMailAttachmentStatus.Prepared,fullPlan.Status);
        var fullAllocation=Assert.Single(fullPlan.Allocations);
        Assert.True(fullAllocation.Merge);
        Assert.Equal(3,fullAllocation.OutputQuantity);
        Assert.Equal(JointCommitStatus.Committed,fullHarness.ExecuteMail(fullPlan,fullState).Status);
        Assert.Single(fullState.Snapshot.Slots);
        Assert.Equal(3,fullState.Snapshot.Slots[0].Quantity);

        // 容量不足时整笔拒绝且不减少数量、不提前消耗领取状态。
        var insufficientState=fullState.Clone();
        insufficientState.ClaimPending=true;insufficientState.ClaimConsumed=false;
        var insufficientSlot=new[]{MailMaterial(0,fullState.Snapshot.Slots[0].MaterialId,3,true,4)};
        var insufficient=PlanMail(fixture,insufficientState,
            MailRequest(fixture,insufficientSlot,mailId:"MailMerge2",quantity:2,day:12),Mapped("stable"));
        Assert.Equal(HostMailAttachmentStatus.Rejected,insufficient.Status);
        Assert.Equal("mail-inventory-full",insufficient.ErrorCode);
        Assert.True(insufficientState.ClaimPending);
        Assert.Equal(3,fullState.Snapshot.Slots[0].Quantity);
    }

    [Fact]
    public void TransactionFailuresCompensateInReverseWithoutOrphanCoreOrDuplicateReward()
    {
        var fixture=new Fixture();
        using var harness=new ChannelHarness(fixture);
        var request=QuestRequest(fixture,new[]{QuestEmpty(0)});
        var plan=PlanQuest(fixture,new ChannelState(),request,Mapped("stable"));
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,plan.Status);

        // 领取状态写入失败：已写库存逆序回滚，Core 未变更；事务因物理写入失败要求恢复确认。
        var claimFailState=new ChannelState();
        var claimFail=harness.ExecuteQuest(plan,claimFailState,new Faults(FailClaim:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,claimFail.Status);
        Assert.Equal(new[]{"inventory.apply","claim.apply","claim.rollback","inventory.rollback"},
            claimFailState.Trace.ToArray());
        Assert.True(claimFailState.ClaimPending);
        Assert.False(claimFailState.ClaimConsumed);
        Assert.Equal(0L,claimFailState.Snapshot.Revision);
        Assert.Empty(claimFailState.Snapshot.Slots);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
        var claimRecovery=new HostJointRecoveryJournal(claimFail.JournalPath,fixture.SaveId);
        Assert.True(claimRecovery.TryConfirmRollback(claimFail.Checkpoint,plan.Baseline!,_=>true,
            null,null,_=>true,_=>true));
        Assert.Equal(0,claimRecovery.IntentCount);

        // 验证失败：领取状态与库存按逆序补偿。
        var verifyFailState=new ChannelState();
        var verifyFail=harness.ExecuteQuest(plan,verifyFailState,new Faults(FailVerify:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,verifyFail.Status);
        Assert.Equal(new[]{"inventory.apply","claim.apply","claim.rollback","inventory.rollback"},
            verifyFailState.Trace.ToArray());
        Assert.True(verifyFailState.ClaimPending);
        Assert.False(verifyFailState.ClaimConsumed);
        Assert.Equal(0L,verifyFailState.Snapshot.Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
        var verifyRecovery=new HostJointRecoveryJournal(verifyFail.JournalPath,fixture.SaveId);
        Assert.True(verifyRecovery.TryConfirmRollback(verifyFail.Checkpoint,plan.Baseline!,_=>true,
            null,null,_=>true,_=>true));

        // 库存写入失败：未触碰领取状态。
        var inventoryFailState=new ChannelState();
        var inventoryFail=harness.ExecuteQuest(plan,inventoryFailState,new Faults(FailInventory:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,inventoryFail.Status);
        Assert.Equal(new[]{"inventory.apply","inventory.rollback"},inventoryFailState.Trace.ToArray());
        Assert.True(inventoryFailState.ClaimPending);
        Assert.False(inventoryFailState.ClaimConsumed);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
        var inventoryRecovery=new HostJointRecoveryJournal(inventoryFail.JournalPath,fixture.SaveId);
        Assert.True(inventoryRecovery.TryConfirmRollback(inventoryFail.Checkpoint,plan.Baseline!,_=>true,
            null,null,_=>true,_=>true));

        // 补偿无法证明完整恢复：状态隔离且日志保留。
        var rollbackFailState=new ChannelState();
        var rollbackFail=harness.ExecuteQuest(plan,rollbackFailState,
            new Faults(FailVerify:true,FailInventoryRollback:true));
        Assert.Equal(JointCommitStatus.RecoveryRequired,rollbackFail.Status);
        Assert.Equal(new[]{"inventory.apply","claim.apply","claim.rollback","inventory.rollback"},
            rollbackFailState.Trace.ToArray());
        Assert.True(rollbackFailState.ClaimPending);
        Assert.False(rollbackFailState.ClaimConsumed);
        Assert.Single(rollbackFailState.Snapshot.Slots);
        Assert.Equal(1,rollbackFail.Journal!.IntentCount);
        Assert.Empty(fixture.Store.Export().Receipts);
        Assert.False(rollbackFail.Journal.TryConfirmRollback(rollbackFail.Checkpoint,
            rollbackFailState.Snapshot,_=>true,null,null,_=>true,_=>true));

        // 失败回滚后重试仍复用同一确定性批次、始祖身份与冻结候选。
        var retryState=new ChannelState();
        var retry=PlanQuest(fixture,retryState,request,Mapped("stable"));
        Assert.Equal(HostSpecialOrderRewardStatus.Prepared,retry.Status);
        Assert.Equal(plan.BatchKey,retry.BatchKey);
        Assert.Equal(plan.MaterialId,retry.MaterialId);
        Assert.Equal(plan.TransactionId,retry.TransactionId);
        Assert.Equal(plan.Prepared!.CandidateJson,retry.Prepared!.CandidateJson);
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
        using var harness=new ChannelHarness(fixture);
        var state=new ChannelState();
        var plan=PlanMail(fixture,state,MailRequest(fixture,new[]{MailEmpty(0)}),Mapped("stable"));
        Assert.Equal(HostMailAttachmentStatus.Prepared,plan.Status);
        var failingStore=new FailingCommitStore(fixture.Store);
        var failed=harness.ExecuteMail(plan,state,stores:new[]{(ICoreTransactionStore)failingStore});
        Assert.Equal(JointCommitStatus.RecoveryRequired,failed.Status);
        Assert.Equal(1,failed.ApplyAttempts);
        Assert.True(state.ClaimConsumed);
        Assert.False(state.ClaimPending);
        Assert.Equal(plan.MaterialId,Assert.Single(state.Snapshot.Slots).MaterialId);
        Assert.Equal(0L,fixture.Store.Read().Revision);
        Assert.Empty(fixture.Store.Export().Receipts);
        var journal=failed.Journal!;
        Assert.Equal(InventoryApplyState.Applied,journal.GetApplyState(plan.TransactionId!));
        Assert.Equal(1,journal.IntentCount);
        // 物理写入已应用且领取状态已消费：未持久化回滚缺少来源前态证明时阻断。
        Assert.False(journal.TryConfirmRollback(failed.Checkpoint,plan.Baseline!,_=>true,
            null,null,_=>true,_=>false));
        Assert.Equal(1,journal.IntentCount);
    }

    [Fact]
    public void CommittedConfirmationRequiresClaimStateAndAllowsFutureRewardEvents()
    {
        var fixture=new Fixture();
        using var harness=new ChannelHarness(fixture);
        var state=new ChannelState{CurrentDay=10};
        var outcome=CommitQuest(fixture,harness,state,
            QuestRequest(fixture,new[]{QuestEmpty(0)},day:10));
        string saved=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var journal=new HostJointRecoveryJournal(outcome.JournalPath,fixture.SaveId);
        Assert.True(journal.TryReadSpecialOrderRewardEvidence(0,out var questEvidence));

        // 缺少来源领取状态回调时 fail-closed。
        Assert.False(journal.TryConfirmJointCommit(fixture.Core,saved,state.Snapshot,_=>true,
            history=>CollectSpecialHistory(journal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false));
        Assert.Equal(1,journal.IntentCount);

        bool claimPending=true;bool orderFound=true;bool orderComplete=true;
        bool VerifyQuest(HostSpecialOrderRewardEvidence evidence,CoreSaveState _)=>
            HostSpecialOrderRewardIdentity.MatchesCommittedClaim(orderFound,orderComplete,claimPending);
        Assert.False(journal.TryConfirmJointCommit(fixture.Core,saved,state.Snapshot,_=>true,
            history=>CollectSpecialHistory(journal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false,
            verifyQuestRewardClaimed:VerifyQuest));
        Assert.Equal(1,journal.IntentCount);
        claimPending=false;
        Assert.True(journal.TryConfirmJointCommit(fixture.Core,saved,state.Snapshot,_=>true,
            history=>CollectSpecialHistory(journal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:true,
            verifyQuestRewardClaimed:VerifyQuest));
        Assert.Equal(0,journal.IntentCount);
        // 订单已移除（正常领取清理）同样证明已领取；不同 generationSeed 的新订单不受历史约束。
        Assert.True(HostSpecialOrderRewardIdentity.MatchesCommittedClaim(false,false,false));
        Assert.False(HostSpecialOrderRewardIdentity.MatchesCommittedClaim(true,true,true));
        Assert.False(HostSpecialOrderRewardIdentity.MatchesCommittedClaim(true,false,false));
        Assert.True(HostSpecialOrderRewardIdentity.MatchesBeforeClaim(true,true,true));
        Assert.False(HostSpecialOrderRewardIdentity.MatchesBeforeClaim(false,false,false));
        Assert.False(HostSpecialOrderRewardIdentity.MatchesBeforeClaim(true,false,false));
        Assert.False(HostSpecialOrderRewardIdentity.MatchesBeforeClaim(true,true,false));

        var mailState=new ChannelState{CurrentDay=10};
        var mailOutcome=CommitMail(fixture,harness,mailState,
            MailRequest(fixture,new[]{MailEmpty(0)},day:10));
        var mailCheckpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var mailJournal=new HostJointRecoveryJournal(mailOutcome.JournalPath,fixture.SaveId);
        var mailCommitted=fixture.Restore(fixture.Store.Read())!;
        Assert.True(mailJournal.TryReadMailAttachmentEvidence(0,out var mailEvidence));
        Assert.True(HostMailAttachmentEvidenceCodec.TryGetTransactionDay(mailCommitted,fixture.SaveId,
            mailEvidence!.MaterialId,out long transactionDay));
        Assert.Equal(10L,transactionDay);
        Assert.True(mailJournal.TryConfirmJointCommit(fixture.Core,mailCheckpoint,mailState.Snapshot,_=>true,
            history=>CollectSpecialHistory(mailJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false,
            verifyMailClaimed:(evidence,state)=>HostMailAttachmentIdentity.MatchesCommittedClaim(
                true,true,transactionDay,10)));
        Assert.True(HostMailAttachmentIdentity.MatchesCommittedClaim(false,false,transactionDay,10));
        Assert.False(HostMailAttachmentIdentity.MatchesCommittedClaim(false,true,transactionDay,10));
        // 更晚游戏日的重新投递属于未来合法事件，不将历史领取状态作为永久约束。
        Assert.True(HostMailAttachmentIdentity.MatchesCommittedClaim(false,true,transactionDay,11));
        Assert.True(HostMailAttachmentIdentity.MatchesBeforeClaim(false,true));
        Assert.False(HostMailAttachmentIdentity.MatchesBeforeClaim(false,false));
        Assert.False(HostMailAttachmentIdentity.MatchesBeforeClaim(true,false));
        Assert.False(HostMailAttachmentIdentity.MatchesBeforeClaim(true,true));

        var mailCommitState=mailState.Clone();
        mailCommitState.CurrentDay=11;
        Assert.False(mailJournal.TryConfirmJointCommit(fixture.Core,mailCheckpoint,mailCommitState.Snapshot,
            _=>true,history=>CollectSpecialHistory(mailJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:false,
            verifyMailClaimed:(_,__)=>false));
        Assert.Equal(1,mailJournal.IntentCount);
        Assert.True(mailJournal.TryConfirmJointCommit(fixture.Core,mailCheckpoint,mailCommitState.Snapshot,
            _=>true,history=>CollectSpecialHistory(mailJournal,history),()=>true,
            committedPlayerContainerId:PlayerContainer,clearJournal:true,
            verifyMailClaimed:(evidence,state)=>HostMailAttachmentIdentity.MatchesCommittedClaim(
                false,true,transactionDay,11)));
        Assert.Equal(0,mailJournal.IntentCount);
    }

    [Fact]
    public void UnpersistedTailRollbackAndEvidenceTamperingStayFailClosed()
    {
        var fixture=new Fixture();
        using var harness=new ChannelHarness(fixture);
        var state=new ChannelState();
        var plan=PlanQuest(fixture,state,QuestRequest(fixture,new[]{QuestEmpty(0)}),Mapped("stable"));
        var outcome=harness.ExecuteQuest(plan,state);
        Assert.Equal(JointCommitStatus.Committed,outcome.Status);
        string savedBefore=outcome.Checkpoint;

        // 未持久化尾项在读取旧存档边界时可按前态回滚并清理日志。
        var rollbackJournal=new HostJointRecoveryJournal(outcome.JournalPath,fixture.SaveId);
        Assert.False(rollbackJournal.TryConfirmRollback(savedBefore,state.Snapshot,_=>true,
            null,null,_=>true,_=>true));
        Assert.False(rollbackJournal.TryConfirmRollback(savedBefore,plan.Baseline!,_=>true,
            null,null,_=>false,_=>true));
        Assert.Equal(1,rollbackJournal.IntentCount);
        Assert.True(rollbackJournal.TryConfirmRollback(savedBefore,plan.Baseline!,_=>true,
            null,null,_=>true,_=>true));
        Assert.Equal(0,rollbackJournal.IntentCount);

        var mailState=new ChannelState();
        var mailPlan=PlanMail(fixture,mailState,MailRequest(fixture,new[]{MailEmpty(0)}),Mapped("stable"));
        using var tailHarness=new ChannelHarness(fixture);
        var mailOutcome=tailHarness.ExecuteMail(mailPlan,mailState);
        Assert.Equal(JointCommitStatus.Committed,mailOutcome.Status);
        string mailSavedBefore=mailOutcome.Checkpoint;
        var reopened=new HostJointRecoveryJournal(mailOutcome.JournalPath,fixture.SaveId);
        int retained=0;
        Assert.False(reopened.TryConfirmSavedBatchBoundary(fixture.Core,()=>mailSavedBefore,
            ()=>mailPlan.Baseline!,_=>true,PlayerContainer,()=>true,null,null,_=>false,out retained));
        Assert.Equal(1,reopened.IntentCount);
        Assert.True(reopened.TryConfirmSavedBatchBoundary(fixture.Core,()=>mailSavedBefore,
            ()=>mailPlan.Baseline!,_=>true,PlayerContainer,()=>true,null,null,_=>true,out retained));
        Assert.Equal(0,retained);
        Assert.Equal(0,reopened.IntentCount);

        // 证据字段篡改或跨渠道混用时解析/意图匹配失败。
        var intent=new JointInventoryIntent(plan.Prepared!,plan.InventoryPlan!);
        Assert.True(HostSpecialOrderRewardEvidenceCodec.MatchesIntent(plan.Evidence,intent));
        Assert.False(HostSpecialOrderRewardEvidenceCodec.MatchesIntent(
            plan.Evidence! with {Quantity=plan.Evidence.Quantity+1},intent));
        Assert.False(HostSpecialOrderRewardEvidenceCodec.MatchesIntent(
            plan.Evidence with {OrderKey="OrderB"},intent));
        Assert.False(HostSpecialOrderRewardEvidenceCodec.MatchesIntent(
            plan.Evidence with {PhysicalFingerprint=new string('0',64)},intent));
        var tamperedAllocations=plan.Evidence.Allocations!.Select((allocation,index)=>index==0
            ?new HostSpecialOrderRewardAllocationEvidence
            {
                Address=allocation.Address,Merge=allocation.Merge,
                BaselineMaterialId=allocation.BaselineMaterialId,BaselineQuantity=allocation.BaselineQuantity,
                OutputMaterialId=allocation.OutputMaterialId,OutputQuantity=allocation.OutputQuantity,
                TransferredQuantity=allocation.TransferredQuantity+1
            }:allocation).ToArray();
        Assert.False(HostSpecialOrderRewardEvidenceCodec.MatchesIntent(
            plan.Evidence with {Allocations=tamperedAllocations},intent));
        Assert.False(HostSpecialOrderRewardEvidenceCodec.TryParsePayload(JsonSerializer.Serialize(new {
            SpeciesId=plan.Evidence.SpeciesId,Address=plan.Evidence.Address,Quantity=plan.Evidence.Quantity,
            PhysicalFingerprint=plan.Evidence.PhysicalFingerprint,
            MailAttachment=plan.Evidence
        }),out _));
        Assert.True(HostSpecialOrderRewardEvidenceCodec.MentionsQuestReward(
            HostSpecialOrderRewardEvidenceCodec.EventType,"{bad json"));
        var mailIntent=new JointInventoryIntent(mailPlan.Prepared!,mailPlan.InventoryPlan!);
        Assert.True(HostMailAttachmentEvidenceCodec.MatchesIntent(mailPlan.Evidence,mailIntent));
        Assert.False(HostMailAttachmentEvidenceCodec.MatchesIntent(
            mailPlan.Evidence! with {MailId="MailB"},mailIntent));
        Assert.False(HostMailAttachmentEvidenceCodec.MatchesIntent(
            mailPlan.Evidence with {MailboxIndex=1},mailIntent));
        Assert.False(HostMailAttachmentEvidenceCodec.TryParsePayload(JsonSerializer.Serialize(new {
            SpeciesId=mailPlan.Evidence.SpeciesId,Address=mailPlan.Evidence.Address,
            Quantity=mailPlan.Evidence.Quantity,PhysicalFingerprint=mailPlan.Evidence.PhysicalFingerprint,
            QuestReward=mailPlan.Evidence
        }),out _));
        Assert.True(HostMailAttachmentEvidenceCodec.MentionsMailAttachment(
            HostMailAttachmentEvidenceCodec.EventType,"{bad json"));
    }

    [Fact]
    public void ExistingShopAndWildSourceSemanticsRemainUnchanged()
    {
        Assert.Equal("stardew.shop",HostShopSeedBatch.SourceType);
        Assert.Equal("stardew.wild",HostWildForageIdentity.SourceType);
        Assert.Equal("stardew.quest",HostSpecialOrderRewardIdentity.SourceType);
        Assert.Equal("stardew.mail",HostMailAttachmentIdentity.SourceType);
        Assert.Equal("SeedShop",HostShopSeedBatch.NormalizeSourceId("SeedShop"));
        Assert.Null(HostShopSeedBatch.NormalizeSourceId("Shop/Bad"));
        Assert.Equal("Forest",HostWildForageIdentity.NormalizeSourceId("Forest"));
        Assert.Null(HostWildForageIdentity.NormalizeSourceId("Forest/Bad"));
        Assert.Equal("OrderA",HostSpecialOrderRewardIdentity.NormalizeSourceId("OrderA"));
        Assert.Null(HostSpecialOrderRewardIdentity.NormalizeSourceId("Order/Bad"));
        Assert.Equal("MailA",HostMailAttachmentIdentity.NormalizeSourceId("MailA"));
        Assert.Null(HostMailAttachmentIdentity.NormalizeSourceId("Mail/Bad"));
        string shopKey=HostShopSeedBatch.ComputeBatchKey("save",10,"SeedShop","species");
        Assert.Equal(shopKey,HostShopSeedBatch.ComputeBatchKey("save",10,"SeedShop","species"));
        Assert.NotEqual(shopKey,HostShopSeedBatch.ComputeBatchKey("save",11,"SeedShop","species"));
        string hex=new('A',64);
        string wildKey=HostWildForageIdentity.ComputeBatchKey("save",10,"species",ItemId,0,hex,hex,"Forest",1,2);
        Assert.Equal(wildKey,HostWildForageIdentity.ComputeBatchKey("save",10,"species",ItemId,0,hex,hex,"Forest",1,2));
        Assert.NotEqual(wildKey,
            HostWildForageIdentity.ComputeBatchKey("save",11,"species",ItemId,0,hex,hex,"Forest",1,2));
    }
}
