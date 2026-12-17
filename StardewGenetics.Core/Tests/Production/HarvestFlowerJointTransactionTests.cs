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
        internal readonly InventoryAddress Plant=new("game","field","0");
        internal readonly long Revision;
        internal int RestoreCount;
        internal Fixture(bool withOffspring)
        {
            var schema=new SchemaReference("pack.schema",1);
            Assert.Empty(Core.Definitions.RegisterSchema(new GenomeSchema(schema,
                new[]{new ChromosomeSpec(1,100)},
                new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.flower",schema,2,
                new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"a","a"}})));
            Assert.True(Core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.flower")));
            Assert.True(Core.Bindings.Register(new("game","plant",MaterialRoles.Seed,"pack.flower")));
            Assert.True(Core.Bindings.Register(new("game","seed-object",MaterialRoles.Seed,"pack.flower")));
            Assert.True(Core.Bindings.Register(new("game","flower",MaterialRoles.Harvest,"pack.flower")));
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
            var motherRecord=Core.InitialMaterials.Create("pack.flower") with {Material=
                Core.InitialMaterials.Create("pack.flower").Material with {
                    Genes=new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}}}};
            var donorRecord=Core.InitialMaterials.Create("pack.flower") with {Material=
                Core.InitialMaterials.Create("pack.flower").Material with {
                    Genes=new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}}}};
            var mother=save.Lineage.Found(motherRecord,"mother-node","mother-family");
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
            var inventorySnapshot=new GeneticInventorySnapshot("game",Revision,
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
                    new InventoryAddress("game","player",index.ToString()),
                    "flower-"+(index+1),1,999,index==0?2:0));
            InventoryAddress? offspring=withOffspring?new("game","player","9"):null;
            var current=Store.Read();
            var inventorySnapshot=new GeneticInventorySnapshot("game",current.Revision,
                new[]{new GeneticInventorySlot(Plant,"mother",1)});
            JointInventoryIntent? intent;
            var outputIds=outputs.Select(output=>output.MaterialId).ToArray();
            if(outputs.Count>1||offspring!=null)
            {
                intent=Harvest.PrepareMany("rules",current.Revision,inventorySnapshot,Plant,
                    "game","plant","flower",outputs,0,regrows,new GeneticTime("game",2),
                    requiresFlowerColor:true,offspringOutput:offspring,
                    offspringObjectId:offspring==null?null:"seed-object");
                if(intent!=null)
                    intent=outputs.Count>1?Colors.BindMany(intent,outputIds):Colors.Bind(intent,outputIds[0]);
            }
            else
            {
                intent=Harvest.PrepareFlower(Colors,"rules",current.Revision,inventorySnapshot,Plant,
                    outputs[0].Address,"game","plant","flower",outputs[0].MaterialId,0,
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
}
