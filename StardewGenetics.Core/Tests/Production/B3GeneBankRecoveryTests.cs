using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B3GeneBankRecoveryTests : IDisposable
{
    private readonly string directory=Path.Combine(Path.GetTempPath(),"sg-b3-recovery-"+Guid.NewGuid().ToString("N"));
    private string JournalPath=>Path.Combine(directory,"journal.json");

    public B3GeneBankRecoveryTests()=>Directory.CreateDirectory(directory);

    public void Dispose()
    {
        try{Directory.Delete(directory,true);}catch{}
    }

    private (GeneBankTestEnv Env,HostGeneBankPlanOutcome Outcome,GeneticInventorySnapshot Baseline,
        string BeforeCheckpoint,string AfterCheckpoint,HostJointRecoveryJournal Journal) PrepareDeposit(
        string name,HostGeneBankTemplate? template=null)
    {
        var templateValue=template??new GeneBankTestEnv().SeedTemplate(1);
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-a",4,GeneBankTestEnv.Time,"e0");
        });
        var slot=new GeneticInventorySlot(env.PlayerSlot(0),"mat-a",4);
        var baseline=env.Snapshot(slot);
        var outcome=env.Planner().PlanDeposit(env.DepositRequest(0,4,"mat-a",4,0,0),
            env.Source(slot,templateValue),baseline,env.Ids(name),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        var before=TransactionCheckpointCodec.Encode(env.Store.Export());
        var journal=new HostJointRecoveryJournal(JournalPath,GeneBankTestEnv.SaveId);
        var intent=new JointInventoryIntent(outcome.Core!,outcome.Inventory!);
        Assert.True(journal.TryBegin(intent,before));
        journal.MarkApplying(outcome.Core!.Id);
        journal.MarkApplied(outcome.Core.Id);
        journal.Complete(outcome.Core.Id);
        env.Commit(outcome);
        var after=TransactionCheckpointCodec.Encode(env.Store.Export());
        return (env,outcome,baseline,before,after,journal);
    }

    [Fact]
    public void GeneBankDepositIntentIsRecognizedAsCanonicalBatchHistory()
    {
        var template=new HostGeneBankTemplate("(O)100",0,null,null);
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-a",4,GeneBankTestEnv.Time,"e0");
        });
        var slot=new GeneticInventorySlot(env.PlayerSlot(0),"mat-a",4);
        var outcome=env.Planner().PlanDeposit(env.DepositRequest(0,4,"mat-a",4,0,0),
            env.Source(slot,template),env.Snapshot(slot),env.Ids("dep"),GeneBankTestEnv.Time);
        var intent=new JointInventoryIntent(outcome.Core!,outcome.Inventory!);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
        var tampered=new GeneticInventoryPlan(intent.Inventory.TransactionId,intent.Inventory.AdapterId,
            intent.Inventory.ExpectedRevision,new[]
            {
                intent.Inventory.Changes[0],
                new InventorySlotChange(HostGeneBankAddress.Create("other"),null,
                    new GeneticInventorySlot(HostGeneBankAddress.Create("other"),"other",4))
            });
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(intent with {Inventory=tampered}));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(intent with {Core=intent.Core with {Id="other"}}));
    }

    [Fact]
    public void CompletedGeneBankDepositCanBeConfirmedOnlyWithJointBankAndPhysicalEvidence()
    {
        var (env,outcome,_,_,after,journal)=PrepareDeposit("confirm");
        Assert.Equal(1,env.Store.Read().Revision);
        var afterInventory=outcome.Projected!;
        Assert.Contains(afterInventory.Slots,slot=>HostGeneBankAddress.IsCanonical(slot.Address));
        Assert.True(journal.TryConfirmCommit(after,afterInventory,address=>
            HostGeneBankAddress.IsCanonical(address)||address.ContainerId==GeneBankTestEnv.PlayerContainer));
        Assert.Equal(HostRecoveryStatus.Clear,journal.Inspect(after));

        var (_,outcome2,_,_,after2,journal2)=PrepareDeposit("mismatch");
        var wrong=outcome2.Projected! with
        {
            Slots=new[]{new GeneticInventorySlot(HostGeneBankAddress.Create("mat-a"),"mat-a",3)}
        };
        Assert.False(journal2.TryConfirmCommit(after2,wrong,_=>true));
        Assert.NotEqual(HostRecoveryStatus.Clear,journal2.Inspect(after2));
    }

    [Fact]
    public void CompletedGeneBankDepositConfirmsJointHistoryWithoutCropPlots()
    {
        var (env,outcome,_,_,after,journal)=PrepareDeposit("joint-confirm");
        var inventory=outcome.Projected!;
        Assert.True(journal.TryConfirmJointCommit(env.Core,after,inventory,address=>
                HostGeneBankAddress.IsCanonical(address)||address.ContainerId==GeneBankTestEnv.PlayerContainer,
            _=>Array.Empty<HostCropHistoryBoundaryEvidence>(),()=>true,clearJournal:true));
        Assert.Equal(HostRecoveryStatus.Clear,journal.Inspect(after));

        var (env2,outcome2,_,_,after2,journal2)=PrepareDeposit("joint-mismatch");
        var wrong=outcome2.Projected! with
        {
            Slots=new[]
            {
                new GeneticInventorySlot(HostGeneBankAddress.Create("mat-a"),"mat-a",5)
            }
        };
        Assert.False(journal2.TryConfirmJointCommit(env2.Core,after2,wrong,address=>
                HostGeneBankAddress.IsCanonical(address)||address.ContainerId==GeneBankTestEnv.PlayerContainer,
            _=>Array.Empty<HostCropHistoryBoundaryEvidence>(),()=>true,clearJournal:true));
        Assert.NotEqual(HostRecoveryStatus.Clear,journal2.Inspect(after2));
    }

    [Fact]
    public void UnappliedGeneBankDepositRollsBackAgainstSavedBeforeCheckpoint()
    {
        var template=new HostGeneBankTemplate("(O)100",0,null,null);
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with {MaterialId=null};
            save.Lifecycle.Track(record,"mat-a",4,GeneBankTestEnv.Time,"e0");
        });
        var slot=new GeneticInventorySlot(env.PlayerSlot(0),"mat-a",4);
        var baseline=env.Snapshot(slot);
        var outcome=env.Planner().PlanDeposit(env.DepositRequest(0,4,"mat-a",4,0,0),
            env.Source(slot,template),baseline,env.Ids("rollback"),GeneBankTestEnv.Time);
        var before=TransactionCheckpointCodec.Encode(env.Store.Export());
        var journal=new HostJointRecoveryJournal(JournalPath,GeneBankTestEnv.SaveId);
        var intent=new JointInventoryIntent(outcome.Core!,outcome.Inventory!);
        Assert.True(journal.TryBegin(intent,TransactionCheckpointCodec.Encode(env.Store.Export())));
        Assert.Equal(HostRecoveryStatus.CheckpointBeforeIntent,journal.Inspect(before));
        Assert.False(journal.TryConfirmRollback(before,baseline,_=>false));
        Assert.True(journal.TryConfirmRollback(before,baseline,address=>
            HostGeneBankAddress.IsCanonical(address)||address.ContainerId==GeneBankTestEnv.PlayerContainer));
        Assert.Equal(HostRecoveryStatus.Clear,journal.Inspect(before));
        Assert.Equal(0,env.Store.Read().Revision);
    }

    [Fact]
    public void WithdrawAndMergeIntentsAreRecognizedAndTamperingIsRejected()
    {
        var template=new HostGeneBankTemplate("(O)100",0,null,null);
        var env=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference("family-a",null,null,LineageStatus.Unknown)
            };
            save.Lifecycle.Track(record,"mat-1",4,GeneBankTestEnv.Time,"e1");
        });
        env.Commit(env.DepositWhole(0,"mat-1",4,template,"dep"));
        var (_,bankRevision)=env.Bank();
        var baseline=env.Snapshot();
        var withdraw=env.Planner().PlanWithdraw(env.WithdrawRequest("mat-1",4,4,1,bankRevision,3),
            new[]{env.EmptyTarget(3)},baseline,env.Ids("withdraw"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,withdraw.Status);
        var withdrawIntent=new JointInventoryIntent(withdraw.Core!,withdraw.Inventory!);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(withdrawIntent));
        var badWithdrawPlan=new GeneticInventoryPlan(withdrawIntent.Inventory.TransactionId,
            withdrawIntent.Inventory.AdapterId,withdrawIntent.Inventory.ExpectedRevision,
            new[]
            {
                withdrawIntent.Inventory.Changes[0],
                withdrawIntent.Inventory.Changes[1] with
                {
                    After=withdrawIntent.Inventory.Changes[1].After! with {Quantity=3}
                }
            });
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(withdrawIntent with
        {
            Inventory=badWithdrawPlan
        }));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(withdrawIntent with
        {
            Core=withdrawIntent.Core with
            {
                Events=new[]
                {
                    withdrawIntent.Core.Events[0] with {SubjectId="other"}
                }
            }
        }));

        var seedEnv=new GeneBankTestEnv(maxStack:10,seed:(core,save)=>
        {
            var record=core.InitialMaterials.Create(GeneBankTestEnv.SpeciesId) with
            {
                MaterialId=null,
                Lineage=new LineageReference("family-a",null,null,LineageStatus.Unknown)
            };
            save.Lifecycle.Track(record,"mat-1",3,GeneBankTestEnv.Time,"e1");
            save.Lifecycle.Track(record,"mat-2",2,GeneBankTestEnv.Time,"e2");
        });
        seedEnv.Commit(seedEnv.DepositWhole(0,"mat-1",3,template,"d1"));
        seedEnv.Commit(seedEnv.DepositWhole(1,"mat-2",2,template,"d2"));
        var (_,mergeBankRevision)=seedEnv.Bank();
        var merge=seedEnv.Planner().PlanMergeRecords(
            seedEnv.MergeRequest("mat-1",3,"mat-2",2,2,mergeBankRevision),
            seedEnv.Snapshot(),seedEnv.Ids("merge"),GeneBankTestEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,merge.Status);
        var mergeIntent=new JointInventoryIntent(merge.Core!,merge.Inventory!);
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(mergeIntent));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(mergeIntent with
        {
            Inventory=mergeIntent.Inventory with
            {
                Changes=new[]{mergeIntent.Inventory.Changes[0],mergeIntent.Inventory.Changes[1]}
            }
        }));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(mergeIntent with
        {
            Core=mergeIntent.Core with
            {
                Events=new[]
                {
                    mergeIntent.Core.Events[0] with
                    {
                        Payload=mergeIntent.Core.Events[0].Payload.Replace(
                            "\"Quantity\":5","\"Quantity\":4",StringComparison.Ordinal)
                    }
                }
            }
        }));
    }

    [Fact]
    public void ProtectionReceiptIsCoreOnlyAndAllowsLaterJournalConfirmation()
    {
        var (env,outcome,_,_,afterDeposit,journal)=PrepareDeposit("with-protect");
        var (_,bankRevision)=env.Bank();
        var protectionIds=env.Ids("prot") with {TransactionId="core.gene_bank.protection:prot"};
        var protection=env.Planner().PlanSetProtection(
            env.ProtectionRequest("mat-a",4,true,1,bankRevision,"prot-1"),protectionIds);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,protection.Status);
        env.Commit(protection);
        var afterProtection=TransactionCheckpointCodec.Encode(env.Store.Export());
        var receipt=env.Store.Export().Receipts.Last();
        Assert.True(HostGeneBankIntentValidation.IsProtectionReceipt(receipt,out _));
        Assert.Equal(2,env.Store.Read().Revision);
        Assert.True(journal.TryRecordCoreOnlyAdvance(afterProtection));
        var inventory=outcome.Projected!;
        Assert.True(journal.TryConfirmCommit(afterProtection,inventory,address=>
            HostGeneBankAddress.IsCanonical(address)||address.ContainerId==GeneBankTestEnv.PlayerContainer));
        Assert.Equal(HostRecoveryStatus.Clear,journal.Inspect(afterProtection));
        Assert.NotEqual(afterDeposit,afterProtection);
    }

    [Fact]
    public void TamperedProtectionReceiptAndNonProtectionPrefixAreRejected()
    {
        var receipt=new TransactionReceipt("core.gene_bank.protection:x","fp",1)
        {
            Events=new[]
            {
                new StardewGenetics.Core.Events.GeneticEvent("tx",0,1,
                    "core.gene_bank.protection","mat-a","{}")
            }
        };
        Assert.True(HostGeneBankIntentValidation.IsProtectionReceipt(receipt,out _));
        Assert.False(HostGeneBankIntentValidation.IsProtectionReceipt(receipt with
        {
            Events=new[]
            {
                new StardewGenetics.Core.Events.GeneticEvent("tx",0,1,
                    "core.maturity","mat-a","{}")
            }
        },out var error));
        Assert.Equal("host.bank.invalid_protection_event",error);
        Assert.False(HostGeneBankIntentValidation.IsProtectionReceipt(receipt with {Id="other"},out _));
    }
}
