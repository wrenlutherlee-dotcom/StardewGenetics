using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class B1R1NaturalPollinationTests
{
    private const string SaveId="pollination-save";
    private const string PlantSpecies="pack.plant";
    private const string OtherSpecies="pack.other";
    private const string SelfRule="pack.self";
    private const string CrossRule="pack.cross";

    private sealed class Fixture
    {
        internal readonly GeneticsCore Core;
        internal readonly CoreSaveState Save;
        internal readonly InMemoryCoreTransactionStore Store;
        internal readonly Func<CoreSaveSnapshot,CoreSaveState?> Restore;

        internal Fixture(params (string Id,string Species,string[] Alleles)[] materials)
        {
            Core=new GeneticsCore();
            var schema=new SchemaReference("pack.schema",1);
            Assert.Empty(Core.Definitions.RegisterSchema(new GenomeSchema(schema,
                new[]{new ChromosomeSpec(1,100)},
                new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition(PlantSpecies,schema,2,
                new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition(OtherSpecies,schema,2,
                new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})));
            Assert.Empty(Core.ReproductionRules.Register(new(SelfRule,PlantSpecies,
                ReproductionMode.SelfFertilization,TransferMode.Pollination,Array.Empty<string>())));
            Assert.Empty(Core.ReproductionRules.Register(new(CrossRule,PlantSpecies,
                ReproductionMode.CrossFertilization,TransferMode.Pollination,Array.Empty<string>())));
            Assert.True(Core.Development.Register(new(PlantSpecies,2,2,2,2,new[]{"Color"},
                Array.Empty<string>(),Array.Empty<string>())));
            Assert.True(Core.Development.Register(new(OtherSpecies,2,2,2,2,new[]{"Color"},
                Array.Empty<string>(),Array.Empty<string>())));
            Core.FreezeRules();
            Save=Core.CreateSave(SaveId);
            var time=new GeneticTime("game",1);
            foreach(var material in materials)
            {
                var record=Core.InitialMaterials.Create(material.Species);
                record=record with
                {
                    Material=record.Material with
                    {
                        Genes=new Dictionary<string,IReadOnlyList<string>>{["Color"]=material.Alleles}
                    }
                };
                var node=Save.Lineage.Found(record,material.Id+"-node",material.Id+"-family");
                Save.Lifecycle.Track(node,material.Id,1,time,"create-"+material.Id);
            }
            Store=new InMemoryCoreTransactionStore(Save.Export(0));
            Restore=snapshot=>Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;
        }

        internal ReproductionParent Parent(string id)=>
            new(id,Save.Lifecycle.Find(id)!.Record);

        internal PollenCandidate Candidate(string id,double weight=1)=>
            new(Parent(id),weight);

        internal NaturalPollinationRuleSelection? Select(string recipientId,
            IReadOnlyList<PollenCandidate> candidates,int seed)=>
            NaturalPollinationRuleSelector.Select(Core.ReproductionRules,Core.Validation,
                record=>Core.Development.Evaluate(record).Viable,
                record=>Core.Development.Evaluate(record).Fertile,
                Parent(recipientId),candidates,new Random(seed));
    }

    private static ReproductionOutcome RunPollination(Fixture fixture,string recipientId,
        IReadOnlyList<PollenCandidate> candidates,int seed,string expectedRule)
    {
        var selection=fixture.Select(recipientId,candidates,seed);
        Assert.NotNull(selection);
        Assert.Equal(expectedRule,selection!.RuleId);
        var transfer=new PollinationPreparation(fixture.Store,fixture.Restore);
        var preparedTransfer=transfer.Prepare(recipientId,0,selection.RuleId,
            fixture.Store.Read().Revision,candidates,10,20,out var prepared);
        Assert.Equal(TransactionStatus.Prepared,preparedTransfer.Status);
        Assert.NotNull(prepared);
        Assert.Equal(TransactionStatus.Committed,transfer.Commit(prepared!).Status);

        // 传粉凭证可恢复，重复请求复用原结果，不重抽花粉或创建第二份待处理凭证。
        var restoredAfterTransfer=fixture.Restore(fixture.Store.Read());
        Assert.NotNull(restoredAfterTransfer?.Pollination);
        var pending=Assert.Single(restoredAfterTransfer!.Pollination!.Export().Pending);
        Assert.Equal(selection.RuleId,pending.RuleId);
        Assert.Equal(recipientId,pending.RecipientId);
        var repeatedTransfer=transfer.Prepare(recipientId,0,selection.RuleId,
            fixture.Store.Read().Revision,candidates,10,20,out var repeated);
        Assert.Equal(TransactionStatus.Reused,repeatedTransfer.Status);
        Assert.Null(repeated);

        var fertilization=new PollinationFertilizationPreparation(fixture.Store,fixture.Restore);
        var preparedFertilization=fertilization.Prepare(recipientId,0,
            fixture.Store.Read().Revision,11,out var preparedFertilize);
        Assert.Equal(TransactionStatus.Prepared,preparedFertilization.Status);
        Assert.NotNull(preparedFertilize);
        Assert.Equal(TransactionStatus.Committed,fertilization.Commit(preparedFertilize!).Status);

        Assert.True(PollinationOffspringReceipt.TryRead(fixture.Store,recipientId,0,out var outcome));
        Assert.NotNull(outcome);
        Assert.Equal(ReproductionStatus.Formed,outcome!.Status);
        Assert.NotNull(outcome.Offspring);
        var repeatedFertilization=fertilization.Prepare(recipientId,0,
            fixture.Store.Read().Revision,11,out var repeatedFertilize);
        Assert.NotEqual(TransactionStatus.Prepared,repeatedFertilization.Status);
        Assert.Null(repeatedFertilize);
        return outcome;
    }

    [Fact]
    public void OnlySelfCandidateUsesSelfFertilizationAndValidCredentials()
    {
        var fixture=new Fixture(("mother",PlantSpecies,new[]{"A","A"}));
        var self=fixture.Candidate("mother");
        var selection=fixture.Select("mother",new[]{self},1);
        Assert.NotNull(selection);
        Assert.Equal(SelfRule,selection!.RuleId);
        Assert.Equal(ReproductionMode.SelfFertilization,selection.Mode);
        Assert.True(selection.EligibleWeight>0);

        var outcome=RunPollination(fixture,"mother",new[]{self},1,SelfRule);
        Assert.Equal(new[]{"A","A"},outcome.Offspring!.Material.Genes["Color"].ToArray());
        var restored=fixture.Restore(fixture.Store.Read());
        Assert.NotNull(restored);
        Assert.True(PollinationOffspringRegistration.TryRegister(fixture.Store,
            restored!,"mother",0,new GeneticTime("game",2)));
        Assert.False(PollinationOffspringRegistration.TryRegister(fixture.Store,
            restored!,"mother",0,new GeneticTime("game",3)));
        Assert.NotNull(restored!.Lifecycle.Find(PollinationOffspringRegistration.MaterialId("mother",0)));
    }

    [Fact]
    public void AdjacentCandidateCanSupplyRealDonorGeneticsThroughCrossRule()
    {
        var fixture=new Fixture(("mother",PlantSpecies,new[]{"A","A"}),
            ("donor",PlantSpecies,new[]{"a","a"}));
        var candidates=new[]{fixture.Candidate("mother"),fixture.Candidate("donor")};
        var crossSeed=Enumerable.Range(0,64)
            .FirstOrDefault(seed=>fixture.Select("mother",candidates,seed)?.Mode==
                ReproductionMode.CrossFertilization,-1);
        Assert.True(crossSeed>=0);
        Assert.Contains(true,Enumerable.Range(0,32).Select(seed=>
            fixture.Select("mother",candidates,seed)?.Mode==ReproductionMode.SelfFertilization));

        var outcome=RunPollination(fixture,"mother",candidates,crossSeed,CrossRule);
        Assert.Equal(new[]{"A","a"},outcome.Offspring!.Material.Genes["Color"].ToArray());
        var restored=fixture.Restore(fixture.Store.Read());
        Assert.NotNull(restored);
        Assert.True(PollinationOffspringRegistration.TryRegister(fixture.Store,
            restored!,"mother",0,new GeneticTime("game",2)));
        var seed=restored!.Lifecycle.Find(PollinationOffspringRegistration.MaterialId("mother",0));
        Assert.NotNull(seed);
        Assert.Equal(new[]{"A","a"},seed!.Record.Material.Genes["Color"].ToArray());
        Assert.True(fixture.Core.TryRestoreSave(SaveId,fixture.Store.Read(),out var reloaded));
        Assert.Single(reloaded!.Pollination!.Export().Consumed);
    }

    [Fact]
    public void IncompatibleParentsDoNotParticipateInPollination()
    {
        var fixture=new Fixture(("mother",PlantSpecies,new[]{"A","A"}),
            ("other",OtherSpecies,new[]{"a","a"}));
        var incompatible=fixture.Candidate("other");
        var check=fixture.Core.Query.CheckReproduction(CrossRule,fixture.Parent("mother"),fixture.Parent("other"));
        Assert.False(check.Compatible);
        Assert.Contains(ReproductionError.IncompatibleSpecies,check.Errors);

        var withSelf=fixture.Select("mother",new[]{fixture.Candidate("mother"),incompatible},0);
        Assert.NotNull(withSelf);
        Assert.Equal(SelfRule,withSelf!.RuleId);
        Assert.Equal(1.0,withSelf.EligibleWeight,6);

        var onlyIncompatible=fixture.Select("mother",new[]{incompatible},0);
        Assert.NotNull(onlyIncompatible);
        Assert.Equal(0.0,onlyIncompatible!.EligibleWeight,6);
        var transfer=new PollinationPreparation(fixture.Store,fixture.Restore);
        var result=transfer.Prepare("mother",0,onlyIncompatible.RuleId,fixture.Store.Read().Revision,
            new[]{incompatible},10,20,out var prepared);
        Assert.Equal(TransactionStatus.Prepared,result.Status);
        Assert.NotNull(prepared);
        Assert.Equal(TransactionStatus.Committed,transfer.Commit(prepared!).Status);
        var restored=fixture.Restore(fixture.Store.Read());
        Assert.NotNull(restored?.Pollination);
        Assert.Empty(restored!.Pollination!.Export().Pending);
        Assert.True(PollinationOffspringReceipt.IsTerminalWithoutTransfer(fixture.Store,"mother",0));

        var selfWithIncompatible=new Fixture(("mother",PlantSpecies,new[]{"A","A"}),
            ("other",OtherSpecies,new[]{"a","a"}));
        var selfSelection=selfWithIncompatible.Select("mother",
            new[]{selfWithIncompatible.Candidate("mother"),selfWithIncompatible.Candidate("other")},0);
        Assert.NotNull(selfSelection);
        Assert.Equal(SelfRule,selfSelection!.RuleId);
        var outcome=RunPollination(selfWithIncompatible,"mother",
            new[]{selfWithIncompatible.Candidate("mother"),selfWithIncompatible.Candidate("other")},0,SelfRule);
        Assert.Equal(new[]{"A","A"},outcome.Offspring!.Material.Genes["Color"].ToArray());
    }
}
