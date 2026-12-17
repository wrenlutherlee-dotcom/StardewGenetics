using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HarvestFlowerJointTransactionTests
{
    private sealed class Journal:IJointInventoryRecoveryStore
    {
        private JointInventoryIntent? pending;
        public JointInventoryIntent? Read()=>pending;
        public bool TryBegin(JointInventoryIntent intent)
        {
            if(pending!=null)return false;
            pending=intent;
            return true;
        }
        public void Complete(string transactionId)=>pending=null;
        public void Replace(JointInventoryIntent? intent)=>pending=intent;
    }

    private sealed class Inventory:IRecoverableGeneticInventoryAdapter
    {
        private GeneticInventorySnapshot snapshot;
        private readonly HashSet<string> applied=new(StringComparer.Ordinal);
        public int ApplyCount {get;private set;}
        public bool FailApply {get;set;}
        public IReadOnlyList<FlowerColor?> Colors {get;private set;}=Array.Empty<FlowerColor?>();
        public Inventory(GeneticInventorySnapshot snapshot)=>this.snapshot=snapshot;
        public string Id=>snapshot.AdapterId;
        public GeneticInventorySnapshot Read()=>snapshot;
        public InventoryApplyState GetApplyState(string transactionId)=>
            applied.Contains(transactionId)?InventoryApplyState.Applied:InventoryApplyState.NotApplied;
        public bool TryApply(GeneticInventoryPlan plan)
        {
            if(FailApply)return false;
            if(applied.Contains(plan.TransactionId))return true;
            if(!GeneticInventoryValidation.TryProject(snapshot,plan,out var next)||next==null)return false;
            snapshot=next;
            Colors=plan.Changes.Where(change=>change.Before==null&&change.After!=null)
                .Select(change=>change.OutputFlowerColor).ToArray();
            applied.Add(plan.TransactionId);
            ApplyCount++;
            return true;
        }
    }

    private sealed class Handler:ITraitEffectHandler
    {
        public string EffectId=>"pack.color";
        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context)=>
            new[]{new TraitEffectIntent(EffectId,FlowerColorSelection.Action,context.SubjectId,
                JsonSerializer.Serialize(context.Effect.DiscreteValues.Single()))};
    }

    private sealed class Fixture
    {
        internal readonly GeneticsCore Core=new();
        internal readonly InMemoryCoreTransactionStore Store;
        internal readonly HarvestPreparation Harvest;
        internal readonly HarvestFlowerColorPlanning Colors;
        internal readonly Inventory Inventory;
        internal readonly Journal Journal=new();
        internal readonly JointInventoryTransaction Joint;
        internal readonly Func<CoreSaveSnapshot,CoreSaveState?> Restore;
        internal readonly InventoryAddress Plant;
        private readonly string bindingAdapter;
        internal readonly long Revision;
        internal int RestoreCount;
        internal Fixture(bool withOffspring,bool extraChromosome=false,
            bool motherWithoutRuleFingerprint=false,string? motherRuleFingerprint=null,
            bool hostAdapters=false)
        {
            bindingAdapter=hostAdapters?"stardew":"game";
            Plant=hostAdapters?HostPlantSlotAddress.Create("Farm",4,7):new("game","field","0");
            var schema=new SchemaReference("pack.schema",1);
            var chromosomes=extraChromosome
                ?new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)}
                :new[]{new ChromosomeSpec(1,100)};
            Assert.Empty(Core.Definitions.RegisterSchema(new GenomeSchema(schema,
                chromosomes,
                new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.flower",schema,2,
                new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"a","a"}})));
            Assert.True(Core.Bindings.Register(new(bindingAdapter,"plant",MaterialRoles.Plant,"pack.flower")));
            Assert.True(Core.Bindings.Register(new(bindingAdapter,"plant",MaterialRoles.Seed,"pack.flower")));
            Assert.True(Core.Bindings.Register(new(bindingAdapter,"seed-object",MaterialRoles.Seed,"pack.flower")));
            Assert.True(Core.Bindings.Register(new(bindingAdapter,"flower",MaterialRoles.Harvest,"pack.flower")));
            Assert.Empty(Core.ReproductionRules.Register(new("pack.cross","pack.flower",
                ReproductionMode.CrossFertilization,TransferMode.Pollination,Array.Empty<string>())));
            Assert.True(Core.Development.Register(new("pack.flower",2,4,2,4,new[]{"Color"},
                Array.Empty<string>(),Array.Empty<string>())));
            Assert.True(Core.Phenotypes.Register(new("pack.color",EffectAggregation.DiscreteSet)));
            Assert.True(Core.Traits.Register(new TraitRule("pack.red",schema,"pack.color",
                new[]{new AlleleCondition("Color","A",1)},0,DiscreteValue:"#FF0000")));
            Assert.True(Core.Traits.Register(new TraitRule("pack.blue",schema,"pack.color",
                new[]{new AlleleCondition("Color","A",0,0)},0,DiscreteValue:"#0000FF")));
            Assert.True(Core.Effects.Register(new("pack.color",EffectValueKind.Discrete,
                new[]{FlowerColorSelection.Trigger})));
            Assert.True(Core.EffectHandlers.Register(new Handler()));
            Core.FreezeRules();

            var save=Core.CreateSave("save");
            var time=new GeneticTime("game",1);
            var motherRecord=Core.InitialMaterials.Create("pack.flower");
            var motherMaterial=motherRecord.Material with
            {
                Genes=new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}}
            };
            if(motherWithoutRuleFingerprint||motherRuleFingerprint!=null)
                motherMaterial=motherMaterial with
                {
                    Identity=motherMaterial.Identity with
                    {
                        RuleFingerprint=motherWithoutRuleFingerprint?null:motherRuleFingerprint
                    }
                };
            var donorRecord=Core.InitialMaterials.Create("pack.flower") with {Material=
                Core.InitialMaterials.Create("pack.flower").Material with {
                    Genes=new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}}}};
            var mother=save.Lineage.Found(motherRecord with {Material=motherMaterial},
                "mother-node","mother-family");
            var donor=save.Lineage.Found(donorRecord,"donor-node","donor-family");
            save.Lifecycle.Track(mother,"mother",1,time,"mother-created");
            save.Lifecycle.Track(donor,"donor",1,time,"donor-created");
            Store=new InMemoryCoreTransactionStore(save.Export(0));
            Restore=snapshot=>{RestoreCount++;return Core.TryRestoreSave("save",snapshot,out var state)?state:null;};

            if(withOffspring)
            {
                var transfer=new PollinationPreparation(Store,Restore);
                var candidates=new[]{new PollenCandidate(new ReproductionParent("donor",donor),1)};
                Assert.Equal(TransactionStatus.Prepared,transfer.Prepare("mother",0,"pack.cross",
                    Store.Read().Revision,candidates,10,20,out var preparedTransfer).Status);
                Assert.Equal(TransactionStatus.Committed,transfer.Commit(preparedTransfer!).Status);
                var fertilize=new PollinationFertilizationPreparation(Store,Restore);
                Assert.Equal(TransactionStatus.Prepared,fertilize.Prepare("mother",0,
                    Store.Read().Revision,11,out var preparedFertilize).Status);
                Assert.Equal(TransactionStatus.Committed,fertilize.Commit(preparedFertilize!).Status);
                Assert.True(PollinationOffspringReceipt.TryRead(Store,"mother",0,out var outcome));
                Assert.Equal(ReproductionStatus.Formed,outcome!.Status);
            }
            Revision=Store.Read().Revision;
            Harvest=new HarvestPreparation(Store,Restore,Core.Bindings);
            Colors=new HarvestFlowerColorPlanning(
                new PhenotypeEffectPlanning(Core.Phenotypes,Core.Effects),Restore);
            var inventorySnapshot=new GeneticInventorySnapshot(Plant.AdapterId,Revision,
                new[]{new GeneticInventorySlot(Plant,"mother",1)});
            Inventory=new Inventory(inventorySnapshot);
            Joint=new JointInventoryTransaction(Store,Inventory,Journal,Restore,
                intent=>ValidateFor(intent));
        }

        internal IReadOnlyList<string> ActiveOutputIds {get;set;}=Array.Empty<string>();
        internal bool ValidateFor(JointInventoryIntent intent)=>ActiveOutputIds.Count>1
            ?Colors.ValidateMany(intent,ActiveOutputIds)
            :Colors.Validate(intent,ActiveOutputIds[0]);

        internal (JointInventoryIntent Intent,JointInventoryTransaction Joint) Prepare(
            bool regrows,int outputCount,bool withOffspring,bool multiOutput=false)
        {
            var outputs=new List<HarvestOutputRequest>();
            for(int index=0;index<outputCount;index++)
                outputs.Add(new HarvestOutputRequest(
                    new InventoryAddress(Plant.AdapterId,"player",index.ToString()),
                    "flower-"+(index+1),1,999,index==0?2:0));
            InventoryAddress? offspring=withOffspring?new(Plant.AdapterId,"player","9"):null;
            var current=Store.Read();
            var inventorySnapshot=new GeneticInventorySnapshot(Plant.AdapterId,current.Revision,
                new[]{new GeneticInventorySlot(Plant,"mother",1)});
            JointInventoryIntent? intent;
            var outputIds=outputs.Select(output=>output.MaterialId).ToArray();
            if(outputs.Count>1||offspring!=null)
            {
                intent=Harvest.PrepareMany("rules",current.Revision,inventorySnapshot,Plant,
                    bindingAdapter,"plant","flower",outputs,0,regrows,new GeneticTime("game",2),
                    requiresFlowerColor:true,offspringOutput:offspring,
                    offspringObjectId:offspring==null?null:"seed-object");
                if(intent!=null)
                    intent=outputs.Count>1?Colors.BindMany(intent,outputIds):Colors.Bind(intent,outputIds[0]);
            }
            else
            {
                intent=Harvest.PrepareFlower(Colors,"rules",current.Revision,inventorySnapshot,Plant,
                    outputs[0].Address,bindingAdapter,"plant","flower",outputs[0].MaterialId,0,
                    outputs[0].Quantity,outputs[0].MaximumStackSize,regrows,new GeneticTime("game",2),
                    outputs[0].Quality);
            }
            Assert.NotNull(intent);
            ActiveOutputIds=intent!.Inventory.Changes.Where(change=>
                change.Before==null&&change.After!=null&&
                change.After.MaterialId!=PollinationOffspringRegistration.MaterialId("mother",0))
                .Select(change=>change.After!.MaterialId).ToArray();
            return (intent,Joint);
        }

        internal static JointInventoryIntent TamperChange(JointInventoryIntent intent,
            Func<InventorySlotChange,bool> predicate,Func<InventorySlotChange,InventorySlotChange> change)
        {
            var changes=intent.Inventory.Changes.Select(item=>predicate(item)?change(item):item).ToArray();
            return intent with {Inventory=intent.Inventory with {Changes=Array.AsReadOnly(changes)}};
        }

        internal TrackedMaterial? CandidateMaterial(JointInventoryIntent intent,string materialId)
        {
            if(!CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var snapshot)||snapshot==null)return null;
            return Restore(snapshot)?.Lifecycle.Find(materialId);
        }

        internal JointInventoryIntent TamperCandidate(JointInventoryIntent intent,string materialId,
            Func<GeneticMaterial,GeneticMaterial> change)
        {
            Assert.True(CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var snapshot));
            Assert.NotNull(snapshot);
            var materials=snapshot!.Lifecycle.Materials.Select(material=>
                material.Record.MaterialId==materialId
                    ?material with {Record=material.Record with {Material=change(material.Record.Material)}}
                    :material).ToArray();
            var next=snapshot with
            {
                Lifecycle=snapshot.Lifecycle with {Materials=Array.AsReadOnly(materials)}
            };
            Assert.NotNull(Restore(next));
            return intent with {Core=intent.Core with {CandidateJson=CoreSaveCodec.Encode(next)}};
        }

        internal JointInventoryIntent RewritePayload(JointInventoryIntent intent,
            Action<System.Text.Json.Nodes.JsonObject> rewrite,bool updateFingerprint)
        {
            var harvest=Assert.Single(intent.Core.Events);
            var root=System.Text.Json.Nodes.JsonNode.Parse(harvest.Payload)!.AsObject();
            rewrite(root);
            string payload=root.ToJsonString();
            var events=new[]{harvest with {Payload=payload}};
            var core=intent.Core with
            {
                Events=Array.AsReadOnly(events),
                Fingerprint=updateFingerprint?HarvestPreparation.ComputePayloadFingerprint(payload)
                    :intent.Core.Fingerprint
            };
            return intent with {Core=core};
        }
    }

    private static (Fixture Fixture,JointInventoryIntent Intent,JointInventoryTransaction Joint)
        PrepareHostFlower(int outputCount,bool regrows,bool withOffspring)
    {
        var f=new Fixture(withOffspring,hostAdapters:true);
        var outputs=Enumerable.Range(1,outputCount).Select(index=>
        {
            string id="flower-"+index;
            var address=index==1?new InventoryAddress("stardew.inventory","player:123","0")
                :HostGroundSlotAddress.Create("Farm",id);
            return new HarvestOutputRequest(address,id,1,999,2);
        }).ToArray();
        var seedId=PollinationOffspringRegistration.MaterialId("mother",0);
        var prepared=HostHarvestPlanPreparation.Prepare(f.Core,f.Store,f.Restore,
            f.Core.EffectiveRuleFingerprint!,f.Revision,f.Inventory.Read(),f.Plant,
            HostHarvestPlanPreparation.BindingAdapterId,"plant","flower",outputs,0,regrows,
            new GeneticTime("game",2),requiresFlowerColor:true,
            offspringOutput:withOffspring?HostGroundSlotAddress.Create("Farm",seedId):null,
            offspringObjectId:withOffspring?"seed-object":null);
        Assert.NotNull(prepared);
        return (f,prepared!.Intent,new JointInventoryTransaction(f.Store,f.Inventory,f.Journal,
            f.Restore,prepared.ValidateEffects));
    }

    /// <summary>用主机的物种映射和库存地址验证单花、多花及授粉后中断恢复。</summary>
    [Theory]
    [InlineData(1,false,false)]
    [InlineData(1,true,true)]
    [InlineData(2,true,false)]
    [InlineData(2,false,true)]
    public void HostFlowerHarvestUsesDistinctBindingAndInventoryAdapters(
        int outputCount,bool regrows,bool withOffspring)
    {
        var (f,intent,joint)=PrepareHostFlower(outputCount,regrows,withOffspring);
        using var document=JsonDocument.Parse(Assert.Single(intent.Core.Events).Payload);
        var root=document.RootElement;
        Assert.Equal("stardew",root.GetProperty("adapterId").GetString());
        Assert.Equal("stardew.inventory",root.GetProperty("plan").GetProperty("AdapterId").GetString());
        Assert.Equal(f.Inventory.Id,intent.Inventory.AdapterId);

        f.Inventory.FailApply=withOffspring;
        var status=joint.Begin(intent.Core,intent.Inventory);
        if(withOffspring)
        {
            Assert.Equal(JointCommitStatus.RecoveryRequired,status);
            Assert.NotNull(f.Journal.Read());
            Assert.Equal(0,f.Inventory.ApplyCount);
            Assert.Equal(f.Revision,f.Store.Read().Revision);
            f.Inventory.FailApply=false;
            status=joint.Recover();
        }
        Assert.Equal(JointCommitStatus.Committed,status);
        Assert.Null(f.Journal.Read());
        Assert.Equal(outputCount,f.Inventory.Colors.Count(color=>color!=null));
        Assert.Equal(withOffspring?1:0,f.Inventory.Colors.Count(color=>color==null));
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(intent.Core,intent.Inventory));
        Assert.Equal(1,f.Inventory.ApplyCount);
        Assert.Equal(f.Revision+1,f.Store.Read().Revision);
    }

    /// <summary>即使库存标识合法，替换预检的物种映射并重算指纹也不能提交或恢复。</summary>
    [Fact]
    public void HostFlowerHarvestRejectsRehashedBindingSubstitution()
    {
        var (f,intent,joint)=PrepareHostFlower(1,false,false);
        var tampered=f.RewritePayload(intent,root=>root["adapterId"]="stardew.inventory",
            updateFingerprint:true);
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(tampered.Core,tampered.Inventory));
        Assert.Null(f.Journal.Read());
        Assert.True(f.Journal.TryBegin(tampered));
        Assert.Equal(JointCommitStatus.RecoveryRequired,joint.Recover());
        Assert.NotNull(f.Journal.Read());
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Equal(f.Revision,f.Store.Read().Revision);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SingleFlowerWithoutOffspringCommitsThroughJointTransaction(bool regrows)
    {
        var f=new Fixture(withOffspring:false);
        var (intent,joint)=f.Prepare(regrows,1,false);
        Assert.Equal(JointCommitStatus.Committed,joint.Begin(intent.Core,intent.Inventory));
        Assert.Equal(1,f.Inventory.ApplyCount);
        Assert.Equal(new FlowerColor(255,0,0),Assert.Single(f.Inventory.Colors));
        var after=f.Restore(f.Store.Read())!;
        Assert.Equal(regrows?"core.active":"core.consumed",after.Lifecycle.Find("mother")!.State);
        var output=after.Lifecycle.Find("flower-1")!;
        Assert.Equal("core.active",output.State);
        Assert.Null(f.Journal.Read());
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(intent.Core,intent.Inventory));
        Assert.Equal(1,f.Inventory.ApplyCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SingleFlowerWithOffspringCommitsThroughJointTransaction(bool regrows)
    {
        var f=new Fixture(withOffspring:true);
        var (intent,joint)=f.Prepare(regrows,1,true);
        var seedId=PollinationOffspringRegistration.MaterialId("mother",0);
        var seedChange=Assert.Single(intent.Inventory.Changes.Where(change=>
            change.Before==null&&change.After?.MaterialId==seedId));
        Assert.Equal(1,seedChange.After!.Quantity);
        Assert.Equal(0,seedChange.OutputQuality);
        Assert.Null(seedChange.OutputFlowerColor);
        Assert.Equal(JointCommitStatus.Committed,joint.Begin(intent.Core,intent.Inventory));
        var after=f.Restore(f.Store.Read())!;
        var seed=after.Lifecycle.Find(seedId)!;
        Assert.Equal("core.active",seed.State);
        Assert.Equal(1,seed.Quantity);
        Assert.Equal(regrows?"core.active":"core.consumed",after.Lifecycle.Find("mother")!.State);
        Assert.Equal(1,f.Inventory.ApplyCount);
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(intent.Core,intent.Inventory));
        Assert.Equal(1,f.Inventory.ApplyCount);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void MultiFlowersWithOffspringCommitThroughJointTransaction(bool regrows)
    {
        var f=new Fixture(withOffspring:true);
        var (intent,joint)=f.Prepare(regrows,2,true,multiOutput:true);
        var seedId=PollinationOffspringRegistration.MaterialId("mother",0);
        Assert.Equal(3,intent.Inventory.Changes.Count(change=>change.Before==null&&change.After!=null));
        Assert.Equal(JointCommitStatus.Committed,joint.Begin(intent.Core,intent.Inventory));
        var after=f.Restore(f.Store.Read())!;
        Assert.NotNull(after.Lifecycle.Find("flower-1"));
        Assert.NotNull(after.Lifecycle.Find("flower-2"));
        Assert.Equal(1,after.Lifecycle.Find(seedId)!.Quantity);
        Assert.Equal(regrows?"core.active":"core.consumed",after.Lifecycle.Find("mother")!.State);
        var seedChange=Assert.Single(intent.Inventory.Changes.Where(change=>
            change.Before==null&&change.After?.MaterialId==seedId));
        Assert.Null(seedChange.OutputFlowerColor);
        var flowerChanges=intent.Inventory.Changes.Where(change=>
            change.Before==null&&change.After!=null&&change.After.MaterialId!=seedId).ToArray();
        Assert.All(flowerChanges,change=>Assert.NotNull(change.OutputFlowerColor));
    }

    [Fact]
    public void MissingFlowerColorIsRejectedByJointTransaction()
    {
        var f=new Fixture(withOffspring:false);
        var (intent,joint)=f.Prepare(false,1,false);
        var tampered=Fixture.TamperChange(intent,
            change=>change.Before==null&&change.After?.MaterialId=="flower-1",
            change=>change with {OutputFlowerColor=null});
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(tampered.Core,tampered.Inventory));
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Null(f.Journal.Read());
        Assert.Equal(0L,f.Store.Read().Revision);
    }

    [Fact]
    public void OffspringWithFlowerColorIsRejectedByJointTransaction()
    {
        var f=new Fixture(withOffspring:true);
        var (intent,joint)=f.Prepare(false,1,true);
        var seedId=PollinationOffspringRegistration.MaterialId("mother",0);
        var tampered=Fixture.TamperChange(intent,
            change=>change.Before==null&&change.After?.MaterialId==seedId,
            change=>change with {OutputFlowerColor=new FlowerColor(255,0,0)});
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(tampered.Core,tampered.Inventory));
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Null(f.Journal.Read());
    }

    [Theory]
    [InlineData("forged")]
    [InlineData("quantity")]
    [InlineData("quality")]
    [InlineData("missing-color")]
    public void InvalidOffspringOrUncoloredOutputIsRejected(string mode)
    {
        var f=new Fixture(withOffspring:true);
        var (intent,joint)=f.Prepare(false,1,true);
        var seedId=PollinationOffspringRegistration.MaterialId("mother",0);
        var tampered=mode switch
        {
            "forged"=>Fixture.TamperChange(intent,
                change=>change.Before==null&&change.After?.MaterialId==seedId,
                change=>change with {After=change.After! with {MaterialId="forged:seed"}}),
            "quantity"=>Fixture.TamperChange(intent,
                change=>change.Before==null&&change.After?.MaterialId==seedId,
                change=>change with {After=change.After! with {Quantity=2}}),
            "quality"=>Fixture.TamperChange(intent,
                change=>change.Before==null&&change.After?.MaterialId==seedId,
                change=>change with {OutputQuality=1}),
            _=>Fixture.TamperChange(intent,
                change=>change.Before==null&&change.After?.MaterialId=="flower-1",
                change=>change with {OutputFlowerColor=null})
        };
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(tampered.Core,tampered.Inventory));
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Null(f.Journal.Read());
        Assert.Equal(f.Revision,f.Store.Read().Revision);
    }

    [Fact]
    public void OffspringRecoveryRequiresValidEffectsAndSkipsDoubleConsumption()
    {
        var f=new Fixture(withOffspring:true);
        var (intent,joint)=f.Prepare(false,1,true);
        var seedId=PollinationOffspringRegistration.MaterialId("mother",0);
        f.Inventory.FailApply=true;
        Assert.Equal(JointCommitStatus.RecoveryRequired,joint.Begin(intent.Core,intent.Inventory));
        Assert.NotNull(f.Journal.Read());
        Assert.Equal(f.Revision,f.Store.Read().Revision);
        Assert.Equal(0,f.Inventory.ApplyCount);
        // 恢复时篡改子代颜色必须拒绝收敛，不提交 Core 或库存。
        var pending=f.Journal.Read()!;
        var tampered=Fixture.TamperChange(pending,
            change=>change.Before==null&&change.After?.MaterialId==seedId,
            change=>change with {OutputFlowerColor=new FlowerColor(255,0,0)});
        f.Journal.Replace(tampered);
        Assert.Equal(JointCommitStatus.RecoveryRequired,joint.Recover());
        Assert.Equal(f.Revision,f.Store.Read().Revision);
        Assert.Equal(0,f.Inventory.ApplyCount);
        // 恢复原有效意图后仍可按日志收敛一次。
        f.Journal.Replace(intent);
        f.Inventory.FailApply=false;
        Assert.Equal(JointCommitStatus.Committed,joint.Recover());
        Assert.Null(f.Journal.Read());
        Assert.Equal(1,f.Inventory.ApplyCount);
        Assert.Equal(f.Revision+1,f.Store.Read().Revision);
        var after=f.Restore(f.Store.Read())!;
        Assert.Equal(1,after.Lifecycle.Find(seedId)!.Quantity);
        Assert.Equal("core.consumed",after.Lifecycle.Find("mother")!.State);
    }

    [Fact]
    public void BatchFlowerColorPlanningRestoresCandidateOncePerBatch()
    {
        var f=new Fixture(withOffspring:false);
        var outputs=new[]
        {
            new HarvestOutputRequest(new("game","player","0"),"flower-1",1,999,2),
            new HarvestOutputRequest(new("game","player","1"),"flower-2",1,999,0),
            new HarvestOutputRequest(new("game","player","2"),"flower-3",1,999,0)
        };
        var inventory=new GeneticInventorySnapshot("game",f.Revision,
            new[]{new GeneticInventorySlot(f.Plant,"mother",1)});
        var intent=f.Harvest.PrepareMany("rules",f.Revision,inventory,f.Plant,"game","plant",
            "flower",outputs,0,true,new GeneticTime("game",2),requiresFlowerColor:true);
        Assert.NotNull(intent);
        var ids=outputs.Select(output=>output.MaterialId).ToArray();
        f.RestoreCount=0;
        var bound=f.Colors.BindMany(intent!,ids);
        Assert.NotNull(bound);
        Assert.Equal(1,f.RestoreCount);
        f.RestoreCount=0;
        Assert.True(f.Colors.ValidateMany(bound!,ids));
        Assert.Equal(1,f.RestoreCount);
    }

    [Fact]
    public void GeneratedFlowerHarvestUsesCanonicalIdentityFingerprintAndPayload()
    {
        var f=new Fixture(withOffspring:true);
        var (intent,_)=f.Prepare(false,1,true);
        var harvest=Assert.Single(intent.Core.Events);
        Assert.Equal("core.harvest",harvest.Type);
        Assert.Equal("mother",harvest.SubjectId);
        Assert.Equal(HarvestPreparation.CreateTransactionId("mother",0,true),intent.Core.Id);
        Assert.Equal(HarvestPreparation.ComputePayloadFingerprint(harvest.Payload),
            intent.Core.Fingerprint);
        using var document=JsonDocument.Parse(harvest.Payload);
        var root=document.RootElement;
        Assert.Equal(0,root.GetProperty("cycle").GetInt64());
        Assert.False(root.GetProperty("regrows").GetBoolean());
        Assert.True(root.GetProperty("requiresFlowerColor").GetBoolean());
        Assert.Equal(intent.Inventory.TransactionId,
            root.GetProperty("plan").GetProperty("TransactionId").GetString());
    }

    [Theory]
    [InlineData("subject")]
    [InlineData("cycle")]
    [InlineData("transaction-id")]
    [InlineData("fingerprint")]
    [InlineData("blank-binding-id")]
    [InlineData("wrong-inventory-id")]
    [InlineData("multiple-events")]
    public void TamperedFlowerHarvestEventIdentityOrPayloadIsRejectedByBeginAndRecover(string mode)
    {
        var f=new Fixture(withOffspring:false);
        var (intent,joint)=f.Prepare(false,1,false);
        var harvest=Assert.Single(intent.Core.Events);
        JointInventoryIntent ForgedTransactionId()
        {
            string forged="core.harvest.flower:FORGED";
            var rewritten=f.RewritePayload(intent,root=>
            {
                root["plan"]!["TransactionId"]=forged;
            },updateFingerprint:true);
            return rewritten with
            {
                Core=rewritten.Core with {Id=forged},
                Inventory=intent.Inventory with {TransactionId=forged}
            };
        }
        JointInventoryIntent tampered=mode switch
        {
            "subject"=>intent with
            {
                Core=intent.Core with
                {
                    Events=Array.AsReadOnly(new[]{harvest with {SubjectId="other"}})
                }
            },
            "cycle"=>f.RewritePayload(intent,root=>root["cycle"]=1,updateFingerprint:true),
            "blank-binding-id"=>f.RewritePayload(intent,root=>root["adapterId"]=" ",
                updateFingerprint:true),
            "wrong-inventory-id"=>f.RewritePayload(intent,root=>root["plan"]!["AdapterId"]="other",
                updateFingerprint:true),
            "transaction-id"=>ForgedTransactionId(),
            "fingerprint"=>f.RewritePayload(intent,root=>root["rulesRevision"]="tampered",
                updateFingerprint:false),
            _=>intent with
            {
                Core=intent.Core with
                {
                    Events=Array.AsReadOnly(new[]{harvest,harvest})
                }
            }
        };
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(tampered.Core,tampered.Inventory));
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Null(f.Journal.Read());
        Assert.Equal(f.Revision,f.Store.Read().Revision);
        Assert.True(f.Journal.TryBegin(tampered));
        Assert.Equal(JointCommitStatus.RecoveryRequired,joint.Recover());
        Assert.NotNull(f.Journal.Read());
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Equal(f.Revision,f.Store.Read().Revision);
    }

    [Fact]
    public void NonRegrowingHarvestLevelRemovalMustMatchMotherIdentity()
    {
        var f=new Fixture(withOffspring:false);
        var (intent,joint)=f.Prepare(false,1,false);
        var removal=intent.Inventory.Changes.Single(change=>change.Before!=null);
        var tamperedChanges=intent.Inventory.Changes.Select(change=>change==removal
            ?change with {Before=change.Before! with {MaterialId="other"}}
            :change).ToArray();
        var tampered=f.RewritePayload(intent,root=>
        {
            var changes=root["plan"]!["Changes"]!.AsArray();
            foreach(var node in changes)
            {
                var item=node!.AsObject();
                if(item["Before"] is System.Text.Json.Nodes.JsonObject before)
                    before["MaterialId"]="other";
            }
        },updateFingerprint:true);
        tampered=tampered with
        {
            Inventory=intent.Inventory with {Changes=Array.AsReadOnly(tamperedChanges)}
        };
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(tampered.Core,tampered.Inventory));
        Assert.True(f.Journal.TryBegin(tampered));
        Assert.Equal(JointCommitStatus.RecoveryRequired,joint.Recover());
        Assert.NotNull(f.Journal.Read());
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Equal(f.Revision,f.Store.Read().Revision);
    }

    [Fact]
    public void ExtraUnauthorizedInventoryChangeIsRejectedByRecover()
    {
        var f=new Fixture(withOffspring:false);
        var (intent,joint)=f.Prepare(false,1,false);
        var extra=new InventorySlotChange(new("game","player","5"),null,
            new(new("game","player","5"),"flower-extra",1))
        {OutputFlowerColor=new FlowerColor(255,0,0)};
        var changes=intent.Inventory.Changes.Append(extra).ToArray();
        var tampered=f.RewritePayload(intent,root=>
        {
            root["plan"]!["Changes"]!.AsArray().Add(new System.Text.Json.Nodes.JsonObject
            {
                ["Address"]=System.Text.Json.JsonSerializer.SerializeToNode(extra.Address),
                ["Before"]=null,
                ["After"]=System.Text.Json.JsonSerializer.SerializeToNode(extra.After),
                ["OutputQuality"]=null,
                ["OutputFlowerColor"]=null
            });
        },updateFingerprint:true);
        tampered=tampered with
        {
            Inventory=intent.Inventory with {Changes=Array.AsReadOnly(changes)}
        };
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(tampered.Core,tampered.Inventory));
        Assert.True(f.Journal.TryBegin(tampered));
        Assert.Equal(JointCommitStatus.RecoveryRequired,joint.Recover());
        Assert.True(HostRecoveryStillPending(f));
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Equal(f.Revision,f.Store.Read().Revision);
    }

    private static bool HostRecoveryStillPending(Fixture f)=>f.Journal.Read()!=null;

    [Fact]
    public void IncompletePollinationReceiptCannotDowngradeToNoOffspringHarvest()
    {
        var f=new Fixture(withOffspring:false);
        var (intent,joint)=f.Prepare(false,1,false);
        Assert.True(f.Journal.TryBegin(intent));
        // 在已登记收获意图后出现未完成授粉记录（仅有传粉、无受精回执）。
        var candidates=new[]{new PollenCandidate(new ReproductionParent("donor",
            f.Core.InitialMaterials.Create("pack.flower")),1)};
        var transfer=new PollinationPreparation(f.Store,f.Restore);
        Assert.Equal(TransactionStatus.Prepared,transfer.Prepare("mother",0,"pack.cross",
            f.Store.Read().Revision,candidates,10,20,out var preparedTransfer).Status);
        Assert.Equal(TransactionStatus.Committed,transfer.Commit(preparedTransfer!).Status);
        Assert.Equal(JointCommitStatus.RecoveryRequired,joint.Recover());
        Assert.NotNull(f.Journal.Read());
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Equal(f.Revision+1,f.Store.Read().Revision);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TamperedOffspringChromosomesAreRejectedWhenBaseMaterialValidationStillPasses(
        bool removeExtraChromosome)
    {
        var f=new Fixture(withOffspring:true,extraChromosome:true);
        var (intent,joint)=f.Prepare(false,1,true);
        var seedId=PollinationOffspringRegistration.MaterialId("mother",0);
        var seedMaterial=f.CandidateMaterial(intent,seedId)!.Record.Material;
        Assert.Equal(2,seedMaterial.Chromosomes.Count);
        var changed=seedMaterial with
        {
            Chromosomes=removeExtraChromosome
                ?new Dictionary<int,int>{[1]=seedMaterial.Chromosomes[1]}
                :new Dictionary<int,int>{[1]=seedMaterial.Chromosomes[1],[2]=1}
        };
        Assert.Empty(f.Core.Validation.Validate(new GeneticRecord(1,changed)));
        var tampered=f.TamperCandidate(intent,seedId,_=>changed);
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(tampered.Core,tampered.Inventory));
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Null(f.Journal.Read());
        Assert.Equal(f.Revision,f.Store.Read().Revision);
        // Recover 同类篡改必须拒绝并保留日志；恢复原合法候选后只收敛一次。
        Assert.True(f.Journal.TryBegin(tampered));
        Assert.Equal(JointCommitStatus.RecoveryRequired,joint.Recover());
        Assert.NotNull(f.Journal.Read());
        Assert.Equal(0,f.Inventory.ApplyCount);
        Assert.Equal(f.Revision,f.Store.Read().Revision);
        f.Journal.Replace(intent);
        Assert.Equal(JointCommitStatus.Committed,joint.Recover());
        Assert.Null(f.Journal.Read());
        Assert.Equal(1,f.Inventory.ApplyCount);
        Assert.Equal(f.Revision+1,f.Store.Read().Revision);
        Assert.Equal(JointCommitStatus.Rejected,joint.Recover());
        Assert.Equal(1,f.Inventory.ApplyCount);
        var after=f.Restore(f.Store.Read())!;
        Assert.Equal(1,after.Lifecycle.Find(seedId)!.Quantity);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void CompatibleMotherRuleFingerprintDoesNotBlockOffspringHarvest(bool missingFingerprint)
    {
        var f=new Fixture(withOffspring:true,
            motherWithoutRuleFingerprint:missingFingerprint,
            motherRuleFingerprint:missingFingerprint?null:"legacy-compatible-rules");
        var (intent,joint)=f.Prepare(false,1,true);
        var seedId=PollinationOffspringRegistration.MaterialId("mother",0);
        var receiptMaterial=f.CandidateMaterial(intent,seedId)!.Record.Material;
        var mother=f.Restore(f.Store.Read())!.Lifecycle.Find("mother")!;
        Assert.Equal(missingFingerprint?null:"legacy-compatible-rules",
            mother.Record.Material.Identity.RuleFingerprint);
        Assert.NotEqual(mother.Record.Material.Identity,receiptMaterial.Identity);
        Assert.Equal(JointCommitStatus.Committed,joint.Begin(intent.Core,intent.Inventory));
        Assert.Equal(1,f.Inventory.ApplyCount);
        Assert.Equal(1,f.Restore(f.Store.Read())!.Lifecycle.Find(seedId)!.Quantity);
    }

    [Fact]
    public void CandidateOffspringExactIdentityMismatchAgainstReceiptIsStillRejected()
    {
        var f=new Fixture(withOffspring:true);
        var (intent,joint)=f.Prepare(false,1,true);
        var seedId=PollinationOffspringRegistration.MaterialId("mother",0);
        var tampered=f.TamperCandidate(intent,seedId,material=>
            material with
            {
                Identity=material.Identity with {RuleFingerprint="tampered-fingerprint"}
            });
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(tampered.Core,tampered.Inventory));
        Assert.True(f.Journal.TryBegin(tampered));
        Assert.Equal(JointCommitStatus.RecoveryRequired,joint.Recover());
        Assert.NotNull(f.Journal.Read());
        Assert.Equal(0,f.Inventory.ApplyCount);
    }
}
