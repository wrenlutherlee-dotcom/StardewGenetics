using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class Alpha5R1GameteManagementTests
{
    private static (GeneBankTestEnv Env,GeneticRecord Gamete) GameteEnv(int quantity=5)
    {
        GeneticRecord? gamete=null;
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var parent=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId);
            gamete=core.Segregation.Split(parent,new(SegregationMode.SingleGamete,OddSplit.LowerFirst),
                new Random(17)).Products.Single();
            save.Lifecycle.Track(gamete with {MaterialId=null},"gamete-a",quantity,GeneBankTestEnv.Time,
                "seed-gamete");
        },includeGameteMapping:true);
        return (env,gamete!);
    }

    private static void AssertSameMaterial(GeneticRecord expected,TrackedMaterial actual)
    {
        Assert.Equal(expected.Material.Identity,actual.Record.Material.Identity);
        Assert.Equal(expected.Material.Kind,actual.Record.Material.Kind);
        Assert.Equal(expected.Material.Ploidy,actual.Record.Material.Ploidy);
        Assert.Equal(expected.Material.Chromosomes.OrderBy(pair=>pair.Key),
            actual.Record.Material.Chromosomes.OrderBy(pair=>pair.Key));
        Assert.Equal(expected.Material.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal),
            actual.Record.Material.Genes.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        foreach(var pair in expected.Material.Genes)
            Assert.Equal(pair.Value,actual.Record.Material.Genes[pair.Key]);
        Assert.Equal(expected.Material.CopyIndices.Keys.OrderBy(key=>key,StringComparer.Ordinal),
            actual.Record.Material.CopyIndices.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        foreach(var pair in expected.Material.CopyIndices)
            Assert.Equal(pair.Value,actual.Record.Material.CopyIndices[pair.Key]);
        Assert.Equal(expected.Annotations.Permissions,actual.Record.Annotations.Permissions);
    }

    [Fact]
    public void GeneBankDepositAcceptsGametePreservesItsRecordAndRoundTripsSave()
    {
        var (env,original)=GameteEnv();
        var template=env.SeedTemplate();
        var outcome=env.DepositWhole(0,"gamete-a",5,template,"g-deposit");
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(
            new JointInventoryIntent(outcome.Core!,outcome.Inventory!)));
        env.Commit(outcome);

        var state=env.Current();
        var stored=state.Lifecycle.Find("gamete-a")!;
        Assert.Equal("core.stored",stored.State);
        Assert.Equal(5,stored.Quantity);
        AssertSameMaterial(original,stored);
        var (bank,_)=env.Bank();
        var record=Assert.Single(bank.Records);
        Assert.Equal("gamete-a",record.MaterialId);
        Assert.Equal(5,record.Quantity);
        Assert.Equal(template,record.Template);
        Assert.True(HostGeneBankInvariant.Validate(bank,state,env.Core.Bindings,out var invariantError));
        Assert.Null(invariantError);
        var observation=Assert.Single(HostGeneBankObservation.Build(GeneBankTestEnv.SaveId,bank,
            env.Core.Bindings,state.Lifecycle.Find));
        Assert.Equal(GeneticMaterialKind.Gamete,observation.Kind);
        Assert.Equal(GeneBankTestEnv.SpeciesId,observation.SpeciesId);
        Assert.Equal("gamete-a",MaterialBindingCodec.TryDecode(observation.Binding,out var decoded)?decoded!.MaterialId:"");

        var json=CoreSaveCodec.Encode(env.Store.Read());
        Assert.True(CoreSaveCodec.TryDecode(json,out var decodedSnapshot));
        var restored=env.Restore(decodedSnapshot!)!;
        AssertSameMaterial(original,restored.Lifecycle.Find("gamete-a")!);
        Assert.True(HostGeneBankStateCodec.TryReadExtension(restored,out var restoredBank,out _,out var bankError));
        Assert.Null(bankError);
        Assert.True(HostGeneBankInvariant.Validate(restoredBank!,restored,env.Core.Bindings,out var restoredError));
        Assert.Null(restoredError);
        Assert.Equal(template,Assert.Single(restoredBank!.Records).Template);

        GeneticRecord? noMapping=null;
        var envWithoutGameteMapping=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var parent=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId);
            noMapping=core.Segregation.Split(parent,new(SegregationMode.SingleGamete,OddSplit.LowerFirst),
                new Random(17)).Products.Single();
            save.Lifecycle.Track(noMapping with {MaterialId=null},"gamete-a",5,GeneBankTestEnv.Time,"seed");
        });
        Assert.Equal("host.bank.unsupported_item",
            envWithoutGameteMapping.DepositWhole(0,"gamete-a",5,envWithoutGameteMapping.SeedTemplate(),
                "g-no-map").ErrorCode);
    }

    [Fact]
    public void GeneBankGameteWithdrawMergesIntoCompatibleStackWithoutMixingKinds()
    {
        var (env,original)=GameteEnv();
        var template=env.SeedTemplate();
        var (_,bankRevision)=env.Bank();
        var baseline=env.Snapshot(new GeneticInventorySlot(env.PlayerSlot(0),"gamete-a",5));
        var ids=env.Ids("g-part");
        var deposit=env.Planner().PlanDeposit(env.DepositRequest(0,3,"gamete-a",5,
            env.Store.Read().Revision,bankRevision),env.Source(new GeneticInventorySlot(env.PlayerSlot(0),
                "gamete-a",5),template),baseline,ids,GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,deposit.Status);
        env.Commit(deposit);
        var record=Assert.Single(env.Bank().State.Records);
        Assert.Equal(ids.NewMaterialId,record.MaterialId);
        var state=env.Current();
        var active=state.Lifecycle.Find("gamete-a")!;
        Assert.Equal(2,active.Quantity);
        AssertSameMaterial(original,active);
        AssertSameMaterial(original,state.Lifecycle.Find(record.MaterialId)!);

        var physical=new GeneticInventorySlot(env.PlayerSlot(0),"gamete-a",2);
        var mergeIds=env.Ids("g-merge");
        var merge=env.Planner().PlanWithdraw(env.WithdrawRequest(record.RecordId,2,3,
            env.Store.Read().Revision,env.Bank().Revision,targetSlot:0,targetMaterial:"gamete-a",
            expectedTargetQuantity:2,requestId:"g-withdraw-merge"),new[]{env.OccupiedTarget(0,physical,template)},
            env.Snapshot(physical),mergeIds,GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,merge.Status);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(
            new JointInventoryIntent(merge.Core!,merge.Inventory!)));
        env.Commit(merge);
        var after=env.Current();
        Assert.Equal(1,after.Lifecycle.Find(record.MaterialId)!.Quantity);
        Assert.Equal("core.stored",after.Lifecycle.Find(record.MaterialId)!.State);
        var merged=after.Lifecycle.Find(mergeIds.NewMaterialId)!;
        Assert.Equal(4,merged.Quantity);
        Assert.Equal("core.active",merged.State);
        AssertSameMaterial(original,merged);
    }

    [Fact]
    public void GeneBankGametePartialWithdrawSplitsWhileKeepingCompleteIdentity()
    {
        var (env,original)=GameteEnv();
        var template=env.SeedTemplate();
        env.Commit(env.DepositWhole(0,"gamete-a",5,template,"g-whole"));
        var (_,bankRevision)=env.Bank();
        var ids=env.Ids("g-withdraw");
        var outcome=env.Planner().PlanWithdraw(env.WithdrawRequest("gamete-a",2,5,
            env.Store.Read().Revision,bankRevision,targetSlot:1,requestId:"g-withdraw-partial"),
            new[]{env.EmptyTarget(1)},env.Snapshot(),ids,GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        env.Commit(outcome);
        var state=env.Current();
        var bankRecord=Assert.Single(env.Bank().State.Records);
        Assert.Equal(3,bankRecord.Quantity);
        Assert.Equal("core.stored",state.Lifecycle.Find("gamete-a")!.State);
        var active=state.Lifecycle.Find(ids.NewMaterialId)!;
        Assert.Equal(2,active.Quantity);
        Assert.Equal("core.active",active.State);
        AssertSameMaterial(original,active);
        Assert.Equal(original.Material.Identity,active.Record.Material.Identity);
        Assert.NotNull(state.Lifecycle.FindBatchOrigin(ids.NewMaterialId));
    }

    [Fact]
    public void GeneBankGameteRecordsMergeWithoutLosingKindOrAlleles()
    {
        var env=new GeneBankTestEnv(maxStack:10,includeGameteMapping:true,seed:(core,save)=>
        {
            var parent=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId);
            var gamete=core.Segregation.Split(parent,new(SegregationMode.SingleGamete,OddSplit.LowerFirst),
                new Random(17)).Products.Single();
            save.Lifecycle.Track(gamete with {MaterialId=null},"gamete-a",5,GeneBankTestEnv.Time,"seed-gamete");
            Assert.NotNull(save.Lifecycle.SplitBatch("gamete-a","gamete-b",2,GeneBankTestEnv.Time,
                "split-src","split-child"));
        });
        var original=env.Current().Lifecycle.Find("gamete-b")!.Record;
        var template=env.SeedTemplate();
        env.Commit(env.DepositWhole(0,"gamete-a",3,template,"g-merge-a"));
        env.Commit(env.DepositWhole(1,"gamete-b",2,template,"g-merge-b"));
        var (_,bankRevision)=env.Bank();
        var ids=env.Ids("g-bank-merge");
        var merge=env.Planner().PlanMergeRecords(env.MergeRequest("gamete-b",2,"gamete-a",3,
            env.Store.Read().Revision,bankRevision,requestId:"g-bank-merge"),env.Snapshot(),ids,
            GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,merge.Status);
        env.Commit(merge);
        var state=env.Current();
        var merged=state.Lifecycle.Find(ids.NewMaterialId)!;
        Assert.Equal(5,merged.Quantity);
        Assert.Equal("core.stored",merged.State);
        AssertSameMaterial(original,merged);
        Assert.Single(env.Bank().State.Records);
        Assert.Equal(ids.NewMaterialId,env.Bank().State.Records[0].MaterialId);
    }
}
