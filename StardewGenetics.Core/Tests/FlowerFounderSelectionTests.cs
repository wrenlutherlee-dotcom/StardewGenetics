using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class FlowerFounderSelectionTests
{
    private sealed class Journal:IJointInventoryRecoveryStore
    {
        private JointInventoryIntent? pending;
        public JointInventoryIntent? Read()=>pending;
        public bool TryBegin(JointInventoryIntent intent)
        {
            if(pending!=null)return false;
            pending=intent;return true;
        }
        public void Complete(string transactionId)=>pending=null;
    }
    private sealed class Inventory:IRecoverableGeneticInventoryAdapter
    {
        private GeneticInventorySnapshot snapshot;
        private readonly HashSet<string> applied=new();
        public int ApplyCount {get;private set;}
        public FlowerColor? Color {get;private set;}
        public Inventory(GeneticInventorySnapshot snapshot)=>this.snapshot=snapshot;
        public string Id=>snapshot.AdapterId;
        public GeneticInventorySnapshot Read()=>snapshot;
        public InventoryApplyState GetApplyState(string transactionId)=>applied.Contains(transactionId)?InventoryApplyState.Applied:InventoryApplyState.NotApplied;
        public bool TryApply(GeneticInventoryPlan plan)
        {
            if(applied.Contains(plan.TransactionId))return true;
            if(!GeneticInventoryValidation.TryProject(snapshot,plan,out var next))return false;
            snapshot=next!;
            Color=plan.Changes.Single(c=>c.OutputFlowerColor!=null).OutputFlowerColor;
            applied.Add(plan.TransactionId);ApplyCount++;return true;
        }
    }
    private sealed class Handler:ITraitEffectHandler
    {
        public string EffectId=>"pack.color";
        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context)=>
            new[]{new TraitEffectIntent(EffectId,FlowerColorSelection.Action,context.SubjectId,
                System.Text.Json.JsonSerializer.Serialize(context.Effect.DiscreteValues.Single()))};
    }
    [Fact]
    public void MatchesAllDeclaredCandidatesWithExactExpressedColor()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.flower",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}}) {
            InitialPopulation=new[]{
                new InitialPopulationEntry(1,new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"A","A"}}),
                new InitialPopulationEntry(3,new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"A","a"}}),
                new InitialPopulationEntry(6,new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})
            }
        }));
        Assert.True(core.Phenotypes.Register(new("pack.color",EffectAggregation.DiscreteSet)));
        Assert.True(core.Traits.Register(new TraitRule("pack.red",schema,"pack.color",
            new[]{new AlleleCondition("A","A",1)},0,DiscreteValue:"#FF0000")));
        Assert.True(core.Traits.Register(new TraitRule("pack.blue",schema,"pack.color",
            new[]{new AlleleCondition("A","A",0,0)},0,DiscreteValue:"#0000FF")));
        Assert.True(core.Effects.Register(new("pack.color",EffectValueKind.Discrete,new[]{FlowerColorSelection.Trigger})));
        Assert.True(core.EffectHandlers.Register(new Handler()));
        var initial=core.InitialMaterials.Create("pack.flower");
        GeneticRecord Candidate(params string[] alleles)=>initial with {Material=initial.Material with {
            Genes=new Dictionary<string,IReadOnlyList<string>>{["A"]=alleles}}};
        var selection=new FlowerFounderSelection(core.Validation,core.Phenotypes,core.Effects);
        var candidates=new[]{initial,Candidate("A","a"),Candidate("A","A")};
        Assert.Equal(2,selection.Match("pack.flower",new FlowerColor(255,0,0),candidates).Count);
        Assert.Single(selection.Match("pack.flower",new FlowerColor(0,0,255),candidates));
        Assert.Empty(selection.Match("pack.flower",new FlowerColor(0,255,0),candidates));
        Assert.Null(selection.Select(core.InitialMaterials,"pack.flower",new FlowerColor(0,255,0),new Random(1)));
        Assert.Equal(new[]{"a","a"},selection.Select(core.InitialMaterials,"pack.flower",new FlowerColor(0,0,255),new Random(1))!.Material.Genes["A"].ToArray());
        var random=new Random(42);
        for(int i=0;i<100;i++)
            Assert.Contains("A",selection.Select(core.InitialMaterials,"pack.flower",new FlowerColor(255,0,0),random)!.Material.Genes["A"]);
        Assert.Empty(selection.Match("pack.flower",new FlowerColor(0,0,255),new[]{initial with {MaterialId="existing"}}));

        var state=StardewGenetics.Core.Persistence.CoreSaveState.Create(core.Definitions,"save");
        var time=new StardewGenetics.Core.History.GeneticTime("game",1);
        state.Lifecycle.Track(Candidate("A","a"),"plant",1,time,"founder");
        var store=new StardewGenetics.Core.Transactions.InMemoryCoreTransactionStore(state.Export(0));
        StardewGenetics.Core.Persistence.CoreSaveState? Restore(StardewGenetics.Core.Persistence.CoreSaveSnapshot snapshot)=>
            StardewGenetics.Core.Persistence.CoreSaveState.TryRestore(core.Definitions,"save",snapshot,out var restored)?restored:null;
        var bindings=new SpeciesBindings(core.Definitions);
        Assert.True(bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.flower")));
        Assert.True(bindings.Register(new("game","flower",MaterialRoles.Harvest,"pack.flower")));
        var plant=new InventoryAddress("game","farm","0");
        var output=new InventoryAddress("game","player","0");
        var inventory=new GeneticInventorySnapshot("game",0,new[]{new GeneticInventorySlot(plant,"plant",1)});
        var colors=new HarvestFlowerColorPlanning(new PhenotypeEffectPlanning(core.Phenotypes,core.Effects),Restore);
        var harvest=new HarvestPreparation(store,Restore,bindings);
        var intent=harvest.PrepareFlower(colors,"rules",0,inventory,plant,output,"game","plant","flower","output",1,5,999,true,time);
        Assert.NotNull(intent);
        Assert.True(colors.Validate(intent!,"output"));
        var change=Assert.Single(intent!.Inventory.Changes);
        Assert.Equal(new FlowerColor(255,0,0),change.OutputFlowerColor);
        Assert.Equal(5,change.After!.Quantity);
        foreach(var color in new FlowerColor?[]{null,new(0,0,255)})
        {
            var tampered=intent with {Inventory=intent.Inventory with {Changes=new[]{change with {OutputFlowerColor=color}}}};
            Assert.False(colors.Validate(tampered,"output"));
        }
        Assert.Null(Restore(store.Read())!.Lifecycle.Find("output"));
        var adapter=new Inventory(inventory);
        var journal=new Journal();
        var joint=new JointInventoryTransaction(store,adapter,journal,Restore,i=>colors.Validate(i,"output"));
        var missing=intent with {Inventory=intent.Inventory with {Changes=new[]{change with {OutputFlowerColor=null}}}};
        Assert.Equal(JointCommitStatus.Rejected,joint.Begin(missing.Core,missing.Inventory));
        Assert.Equal(0,adapter.ApplyCount);
        Assert.True(journal.TryBegin(intent));
        Assert.True(adapter.TryApply(intent.Inventory));
        Assert.Null(Restore(store.Read())!.Lifecycle.Find("output"));
        Assert.Equal(JointCommitStatus.Committed,joint.Recover());
        Assert.Equal(1,adapter.ApplyCount);
        Assert.Equal(new FlowerColor(255,0,0),adapter.Color);
        Assert.Null(journal.Read());
        var after=Restore(store.Read())!;
        Assert.Equal(5,after.Lifecycle.Find("output")!.Quantity);
        Assert.Equal(new[]{"A","a"},after.Lifecycle.Find("output")!.Record.Material.Genes["A"].ToArray());
        var nextInventory=new GeneticInventorySnapshot("game",1,new[]{
            new GeneticInventorySlot(plant,"plant",1),new GeneticInventorySlot(output,"output",5)});
        var nextOutput=new InventoryAddress("game","player","1");
        Assert.Null(harvest.Prepare("rules",1,nextInventory,plant,nextOutput,"game","plant","flower","second",1,5,999,true,time));
        Assert.Null(harvest.PrepareFlower(colors,"rules",1,nextInventory,plant,nextOutput,"game","plant","flower","second",1,5,999,true,time));
        Assert.NotNull(harvest.PrepareFlower(colors,"rules",1,nextInventory,plant,nextOutput,"game","plant","flower","second",2,5,999,true,time));
    }
}
