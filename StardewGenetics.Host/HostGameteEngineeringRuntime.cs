using System.Globalization;
using System.Text.Json;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>
/// 完整配子工程 Host 权威运行时：在既有联合事务、恢复日志、库存补偿与核心回执上
/// 完成预览、幂等执行、后提交复核；不创建第二事务系统或绕过策略/权限/可见性。
/// </summary>
internal sealed class HostGameteEngineeringRuntime
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointRecoveryJournal journal;
    private readonly HostJointTransactionExecutor executor;
    private readonly byte[] secret;
    private readonly Farmer player;
    private readonly string saveId;
    private readonly string playerContainer;
    private readonly HostGameplayPolicyEngine? policies;
    private readonly Action<string>? log;

    internal HostGameteEngineeringRuntime(GeneticsCore core,HostSaveSession session,HostJointRecoveryJournal journal,
        HostJointTransactionExecutor executor,byte[] secret,Farmer player,
        HostGameplayPolicyEngine? policies=null,Action<string>? log=null)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.journal=journal??throw new ArgumentNullException(nameof(journal));
        this.executor=executor??throw new ArgumentNullException(nameof(executor));
        this.secret=secret??throw new ArgumentNullException(nameof(secret));
        this.player=player??throw new ArgumentNullException(nameof(player));
        this.policies=policies;this.log=log;
        saveId=session.Store.Read().SaveId;
        playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
    }

    private CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
        core.TryRestoreSave(saveId,snapshot,out var state)?state:null;

    private bool LoadCurrent(out CoreSaveSnapshot raw,out CoreSaveState current,out HostGeneBankState bank,
        out string? error)
    {
        raw=session.Store.Read();current=null!;bank=HostGeneBankState.Empty;error=null;
        var restored=Restore(raw);
        if(restored==null){error=HostGameteErrors.InvalidState;return false;}
        if(!HostGeneBankStateCodec.TryReadExtension(restored,out var decoded,out _,out error)||decoded==null)
            return false;
        if(!HostGeneBankInvariant.Validate(decoded,restored,core.Bindings,out error,core.InheritanceDefinitions))
            return false;
        current=restored;bank=decoded;
        return true;
    }

    private static HostEngineeringEnvironment CurrentEnvironment(Farmer player)=>
        new(player.UniqueMultiplayerID,Game1.stats.DaysPlayed,Game1.timeOfDay,Game1.currentSeason,null);

    private bool TryCreateView(CoreSaveSnapshot raw,CoreSaveState current,HostGeneBankState bank,
        HostEngineeringRequest request,out HostEngineeringContainerSet? containers,
        out HostEngineeringInventoryView? view,out string? error)
    {
        containers=null;view=null;error=null;
        if(!HostEngineeringContainerSet.TryCreate(core,player,saveId,request,out containers,out error)||
            containers==null)return false;
        view=containers.ReadView(bank,0,current.Lifecycle.Find,current.Lifecycle.FindCarrier);
        return true;
    }

    private HostGameteEngineeringPlanner Planner()=>
        new(core,saveId,playerContainer,policies,secret);

    internal HostEngineeringPreviewResult Preview(HostEngineeringRequest? request)
    {
        if(request==null||!Enum.IsDefined(typeof(HostEngineeringOperation),request.Operation)||
            !HostEngineeringOperationTaxonomy.IsGameteEngineering(request.Operation))
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.InvalidRequest,
                HostEngineeringErrors.InvalidRequest);
        if(!session.SessionReadable)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,"host.save.unavailable");
        try
        {
            if(!LoadCurrent(out var raw,out var current,out var bank,out string? error))
                return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,
                    error??HostGameteErrors.InvalidState);
            if(!TryCreateView(raw,current,bank,request,out _,out var view,out string? viewError)||view==null)
                return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Blocked,
                    viewError??HostGameteErrors.UnsupportedContainer);
            var plan=Planner().Plan(raw,current,request,view,player.Money,CurrentEnvironment(player));
            return ToPreview(plan,request);
        }
        catch(Exception ex)
        {
            log?.Invoke($"Gamete engineering preview failed: {ex.GetType().Name}: {ex.Message}");
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,
                HostGameteErrors.Internal);
        }
    }

    private static HostEngineeringPreviewResult ToPreview(HostEngineeringPlan plan,HostEngineeringRequest request)
    {
        IReadOnlyList<HostEngineeringResultPreview>? results=plan.Gamete?.Outputs.Count>0
            ?plan.Gamete.Outputs.Select(item=>item.Preview).ToArray():null;
        var viability=plan.Gamete?.Viability;
        if(!plan.Prepared)
        {
            var status=plan.ErrorCode==HostEngineeringErrors.InvalidRequest
                ?HostEngineeringPreviewStatus.InvalidRequest:HostEngineeringPreviewStatus.Blocked;
            return new HostEngineeringPreviewResult(status,plan.ErrorCode,plan.Operation,plan.CoreRevision,
                GoldBaseCost:plan.Fee?.BaseCost??0,ModificationSurcharge:plan.Fee?.ModificationSurchargeTotal??0,
                GoldCost:plan.Fee?.FinalCost??0,GoldMultiplier:plan.Fee?.Multiplier??1m,
                Policies:plan.Fee?.Policies,Unlocked:plan.Unlocked,
                FailedUnlocks:plan.FailedUnlocks.Count==0?null:plan.FailedUnlocks,
                ExpectedResult:null,PlanToken:null)
            {
                Results=results,Viability=viability,FailureReasons=plan.Gamete?.FailureReasons
            };
        }
        return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Available,null,plan.Operation,
            plan.CoreRevision,plan.SourceMaterialCost,plan.BlankCarrierCost,plan.LoadedCarrierCost,
            plan.Fee?.BaseCost??0,plan.Fee?.ModificationSurchargeTotal??0,plan.Fee?.FinalCost??0,
            plan.Fee?.Multiplier??1m,plan.Fee?.Policies,plan.Target,true,null,
            HostEngineeringPreviewProjection.FilterResult(plan.ResultDetails,request.Visibility),plan.PlanToken)
        {
            Results=results,Viability=viability,FailureReasons=plan.Gamete?.FailureReasons,
            PredictedPhenotype=plan.PhenotypePrediction
        };
    }

    private HostEngineeringOperationResult? TryReplay(TransactionReceipt receipt,HostEngineeringRequest request)
    {
        var evt=receipt.Events?.FirstOrDefault(item=>item!=null&&item.Type==HostGameteEvents.Engineering);
        var payload=HostGameteIntentValidation.ReadPayload(evt);
        if(payload==null||evt==null||payload.Outputs==null||payload.Outputs.Count==0||
            payload.Outputs[0].MaterialId!=evt.SubjectId||
            payload.RequestId!=request.RequestId||
            payload.RequestFingerprint!=HostEngineeringRequestFingerprint.Compute(request))
            return new HostEngineeringOperationResult(HostOperationStatus.Rejected,HostGameteErrors.RequestConflict);
        HostEngineeringSlotRef? target=null;
        var primary=payload.Outputs[0];
        var outputChange=payload.Plan.Changes.FirstOrDefault(change=>change?.After?.MaterialId==primary.MaterialId);
        if(outputChange!=null&&HostEngineeringAddress.TryParseSlotIndex(outputChange.Address.SlotId,out int index))
            target=new HostEngineeringSlotRef(HostEngineeringAddress.PlayerPublic,
                index.ToString(CultureInfo.InvariantCulture));
        return new HostEngineeringOperationResult(HostOperationStatus.Reused,null,receipt.Id,
            primary.MaterialId,primary.Kind,primary.SpeciesId,primary.QualifiedItemId,null,
            payload.GoldCost,target,payload.PlanToken)
        {
            Results=payload.Outputs.Select(item=>new HostEngineeringOperationResultItem(item.MaterialId,
                item.Kind,item.SpeciesId,item.QualifiedItemId)).ToArray()
        };
    }

    internal HostEngineeringOperationResult Execute(HostEngineeringRequest? request)
    {
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId)||
            !Enum.IsDefined(typeof(HostEngineeringOperation),request.Operation)||
            !HostEngineeringOperationTaxonomy.IsGameteEngineering(request.Operation))
            return new HostEngineeringOperationResult(HostOperationStatus.InvalidRequest,
                HostEngineeringErrors.InvalidRequest);
        if(!session.CanBeginTransaction)
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable,
                "host.transaction_gate_closed");
        string transactionId;
        try
        {
            transactionId=HostStableIdentity.Derive(secret,"gamete-engineering-transaction",saveId,request.RequestId);
        }
        catch(ArgumentException)
        {
            return new HostEngineeringOperationResult(HostOperationStatus.InvalidRequest,
                HostEngineeringErrors.InvalidRequest);
        }
        var existing=session.Store.Find(transactionId);
        if(existing!=null)return TryReplay(existing,request)!;
        try
        {
            if(!LoadCurrent(out var raw,out var current,out var bank,out string? error))
                return new HostEngineeringOperationResult(HostOperationStatus.Unavailable,
                    error??HostGameteErrors.InvalidState);
            if(!TryCreateView(raw,current,bank,request,out var containers,out var view,out string? viewError)||
                view==null||containers==null)
                return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                    viewError??HostGameteErrors.UnsupportedContainer);
            var plan=Planner().Plan(raw,current,request,view,player.Money,CurrentEnvironment(player));
            if(!plan.Prepared||plan.Fee==null||plan.Inventory==null||plan.Baseline==null||
                plan.Core==null||plan.ApplyCore==null)
                return new HostEngineeringOperationResult(plan.ErrorCode==HostEngineeringErrors.InvalidRequest
                    ?HostOperationStatus.InvalidRequest:HostOperationStatus.Rejected,plan.ErrorCode);
            if(request.ExpectedGoldCost.HasValue&&request.ExpectedGoldCost.Value!=plan.Fee.FinalCost)
                return new HostEngineeringOperationResult(HostOperationStatus.Rejected,HostGameteErrors.PlanChanged);
            if(!string.IsNullOrWhiteSpace(request.ExpectedPlanToken)&&
                request.ExpectedPlanToken!=plan.PlanToken)
                return new HostEngineeringOperationResult(HostOperationStatus.Rejected,HostGameteErrors.PlanChanged);
            var transactions=new CoreTransactions(session.Store,Restore);
            var preparedResult=transactions.Prepare(plan.TransactionId,plan.TransactionFingerprint,
                raw.Revision,state=>plan.ApplyCore(state),out var prepared,plan.Events);
            if(preparedResult.Status==TransactionStatus.Reused)
            {
                var replay=session.Store.Find(plan.TransactionId);
                return replay==null?new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                    HostGameteErrors.RequestConflict):TryReplay(replay,request)!;
            }
            if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null)
                return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                    HostGameteErrors.TransactionRejected);
            var guard=PhysicalInventoryGuard.ForPlan(plan.Baseline,plan.Inventory,view.Observations());
            if(guard==null)
                return new HostEngineeringOperationResult(HostOperationStatus.Rejected,HostGameteErrors.InvalidState);
            var status=executor.Execute(player,prepared,plan.Baseline,plan.Inventory,guard,
                _=>plan.ResultItemId,_=>true,context=>new HostEngineeringRuntimeAdapter(context,plan,containers));
            if(status==JointCommitStatus.Committed)
            {
                if(!VerifyPostCommit(plan,containers))
                {
                    session.BlockTransactions();
                    return new HostEngineeringOperationResult(HostOperationStatus.RecoveryRequired,
                        "host.engineering.post_commit_mismatch");
                }
                var outputs=plan.Gamete!.Outputs.Select(item=>new HostEngineeringOperationResultItem(
                    item.Payload.MaterialId,item.Payload.Kind,item.Payload.SpeciesId,
                    item.Payload.QualifiedItemId)).ToArray();
                return new HostEngineeringOperationResult(HostOperationStatus.Completed,null,plan.TransactionId,
                    plan.ResultId,plan.ResultKind,plan.ResultSpeciesId,plan.ResultItemId,null,
                    plan.Fee.FinalCost,plan.Target,plan.PlanToken)
                {
                    Results=outputs
                };
            }
            if(status==JointCommitStatus.RecoveryRequired)
            {
                session.BlockTransactions();
                return new HostEngineeringOperationResult(HostOperationStatus.RecoveryRequired,
                    "host.transaction.recovery_required");
            }
            return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                HostGameteErrors.TransactionRejected);
        }
        catch(Exception ex)
        {
            session.BlockTransactions();
            log?.Invoke($"Gamete engineering execution failed; Host writes suspended for recovery: {ex.GetType().Name}: {ex.Message}");
            return new HostEngineeringOperationResult(HostOperationStatus.RecoveryRequired,HostGameteErrors.Internal);
        }
    }

    private bool VerifyPostCommit(HostEngineeringPlan plan,HostEngineeringContainerSet containers)
    {
        var raw=session.Store.Read();
        if(raw.Revision!=plan.CoreRevision+1)return false;
        var state=Restore(raw);
        if(state==null||plan.Gamete==null)return false;
        foreach(var output in plan.Gamete.Outputs)
        {
            var tracked=state.Lifecycle.Find(output.Payload.MaterialId);
            if(tracked==null||tracked.Record.MaterialId!=output.Payload.MaterialId||tracked.Quantity!=1||
                tracked.State is not ("core.active" or "core.stored")||
                tracked.Record.Material.Kind.ToString()!=output.Payload.Kind||
                tracked.Record.Material.Identity.SpeciesId!=output.Payload.SpeciesId)
                return false;
        }
        if(!GeneticInventoryValidation.MatchesLifecycle(plan.Projected!,state.Lifecycle)||
            player.Money!=plan.MoneyAfter)return false;
        var view=containers.ReadView(HostGeneBankState.Empty,plan.Projected!.Revision,
            state.Lifecycle.Find,state.Lifecycle.FindCarrier);
        return view.Snapshot().Slots.ToHashSet().SetEquals(plan.Projected.Slots);
    }
}
