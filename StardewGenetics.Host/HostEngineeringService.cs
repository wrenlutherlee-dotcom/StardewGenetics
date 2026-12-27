using System.Globalization;
using System.Text.Json;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>
/// B6.2 Host 基因工程权威运行时：校验主机/存档/权限/解锁/费用/容器，调用纯规划器，
/// 在既有 CoreTransactions 候选与 HostJointTransactionExecutor/恢复日志中即时完成提取或编辑；
/// 不创建任务、队列、托管暂存容器或工程时钟。
/// </summary>
internal sealed class HostEngineeringService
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
    private readonly HostGameteEngineeringRuntime gamete;
    private bool blocked;

    internal HostEngineeringService(GeneticsCore core,HostSaveSession session,HostJointRecoveryJournal journal,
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
        gamete=new HostGameteEngineeringRuntime(core,session,journal,executor,secret,player,policies,log);
        if(secret.Length<32||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            string.IsNullOrWhiteSpace(saveId))blocked=true;
    }

    private CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
        core.TryRestoreSave(saveId,snapshot,out var state)?state:null;

    private bool LoadCurrent(out CoreSaveSnapshot raw,out CoreSaveState current,out HostGeneBankState bank,
        out int bankRevision,out string? error)
    {
        raw=session.Store.Read();current=null!;bank=HostGeneBankState.Empty;bankRevision=0;error=null;
        var restored=Restore(raw);
        if(restored==null){error=HostEngineeringErrors.InvalidState;return false;}
        if(!HostGeneBankStateCodec.TryReadExtension(restored,out var decoded,out int revision,out error)||
            decoded==null)return false;
        if(!HostGeneBankInvariant.Validate(decoded,restored,core.Bindings,out error,
            core.InheritanceDefinitions))return false;
        current=restored;bank=decoded;bankRevision=revision;
        return true;
    }

    private HostEngineeringEnvironment CurrentEnvironment()=>
        new(player.UniqueMultiplayerID,Game1.stats.DaysPlayed,Game1.timeOfDay,Game1.currentSeason,null);

    private HostEngineeringPlanner Planner()=>
        new(core,saveId,playerContainer,policies,secret);

    private static HostEngineeringResultPreview? FilterResult(HostEngineeringResultDetails? details,
        HostEngineeringInfoVisibility visibility)=>HostEngineeringPreviewProjection.FilterResult(details,visibility);

    private static HostEngineeringPreviewResult ToPreview(HostEngineeringPlan plan,HostEngineeringRequest request)
    {
        if(!plan.Prepared)
        {
            var status=plan.ErrorCode==HostEngineeringErrors.InvalidRequest
                ?HostEngineeringPreviewStatus.InvalidRequest:HostEngineeringPreviewStatus.Blocked;
            return new HostEngineeringPreviewResult(
                Status:status,ErrorCode:plan.ErrorCode,Operation:plan.Operation,
                CoreRevision:plan.CoreRevision,GoldBaseCost:plan.Fee?.BaseCost??0,
                ModificationSurcharge:plan.Fee?.ModificationSurchargeTotal??0,
                GoldCost:plan.Fee?.FinalCost??0,GoldMultiplier:plan.Fee?.Multiplier??1m,
                Policies:plan.Fee?.Policies,Unlocked:plan.Unlocked,
                FailedUnlocks:plan.FailedUnlocks.Count==0?null:plan.FailedUnlocks,
                ExpectedResult:null,PlanToken:null);
        }
        return new HostEngineeringPreviewResult(
            HostEngineeringPreviewStatus.Available,null,plan.Operation,plan.CoreRevision,
            plan.SourceMaterialCost,plan.BlankCarrierCost,plan.LoadedCarrierCost,
            plan.Fee?.BaseCost??0,plan.Fee?.ModificationSurchargeTotal??0,plan.Fee?.FinalCost??0,
            plan.Fee?.Multiplier??1m,plan.Fee?.Policies,plan.Target,true,null,
            FilterResult(plan.ResultDetails,request.Visibility),plan.PlanToken)
        {
            PredictedPhenotype=plan.PhenotypePrediction
        };
    }

    /// <summary>
    /// B6.5 只读查询当前主机玩家背包已装载载体：仅观察真实物品/绑定并回到当前权威 Core 记录解析，
    /// 按四档可见性遮蔽并拒绝隐藏字段筛选；不修改实体、Core、存储或回执。
    /// </summary>
    internal HostEngineeringCarrierQueryResult QueryPlayerCarriers(HostEngineeringCarrierFilter? filter)
    {
        if(blocked||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
            return new HostEngineeringCarrierQueryResult(HostEngineeringCarrierQueryStatus.Unauthorized,
                "host.main_player_required");
        if(!session.SessionReadable)
            return new HostEngineeringCarrierQueryResult(HostEngineeringCarrierQueryStatus.Unavailable,
                "host.save.unavailable");
        try
        {
            var raw=session.Store.Read();
            var state=Restore(raw);
            if(state==null)
                return new HostEngineeringCarrierQueryResult(HostEngineeringCarrierQueryStatus.Unavailable,
                    HostEngineeringCarrierProjection.Unavailable,raw.Revision);
            var observations=BuildBackpackCarrierObservations();
            var entries=HostEngineeringCarrierProjection.Build(state,saveId,observations,
                core.InheritanceDefinitions,filter,out string? error);
            if(entries==null)
            {
                var status=error is HostEngineeringCarrierProjection.InvalidRequest or
                        HostEngineeringCarrierProjection.FilterRestricted
                    ?HostEngineeringCarrierQueryStatus.InvalidRequest
                    :error==HostEngineeringCarrierProjection.InvalidState
                        ?HostEngineeringCarrierQueryStatus.Corrupt
                        :HostEngineeringCarrierQueryStatus.Unavailable;
                return new HostEngineeringCarrierQueryResult(status,
                    error??HostEngineeringCarrierProjection.Unavailable,raw.Revision);
            }
            return new HostEngineeringCarrierQueryResult(HostEngineeringCarrierQueryStatus.Available,
                null,raw.Revision,entries);
        }
        catch(Exception ex)
        {
            log?.Invoke($"Engineering player carrier query failed: {ex.GetType().Name}: {ex.Message}");
            return new HostEngineeringCarrierQueryResult(HostEngineeringCarrierQueryStatus.Unavailable,
                HostEngineeringCarrierProjection.Unavailable);
        }
    }

    private IReadOnlyList<HostEngineeringCarrierObservation> BuildBackpackCarrierObservations()
    {
        var resourceIds=new HashSet<string>(core.InheritanceDefinitions.ExportCarriers()
            .Select(definition=>definition.ResourceId),StringComparer.Ordinal);
        var observations=new List<HostEngineeringCarrierObservation>();
        for(int slot=0;slot<player.Items.Count;slot++)
        {
            var item=player.Items[slot];
            if(item==null)continue;
            bool hasCarrierBinding=item.modData.TryGetValue(HostEngineeringKeys.CarrierBinding,out var carrierRaw)&&
                !string.IsNullOrWhiteSpace(carrierRaw);
            bool hasMaterialBinding=item.modData.TryGetValue(HostEngineeringKeys.MaterialBinding,out var materialRaw)&&
                !string.IsNullOrWhiteSpace(materialRaw);
            if(!hasCarrierBinding&&!resourceIds.Contains(item.QualifiedItemId))continue;
            bool decoded=false;
            int version=0;
            string? bindingSaveId=null;
            string? bindingCarrierId=null;
            if(hasCarrierBinding&&InheritanceCarrierBindingCodec.TryDecode(carrierRaw,out var binding)&&binding!=null)
            {
                decoded=true;
                version=binding.Version;
                bindingSaveId=binding.SaveId;
                bindingCarrierId=binding.CarrierMaterialId;
            }
            observations.Add(new HostEngineeringCarrierObservation(slot,item.QualifiedItemId,item.Stack,
                hasCarrierBinding,hasMaterialBinding,decoded,version,bindingSaveId,bindingCarrierId));
        }
        return observations.AsReadOnly();
    }

    /// <summary>权威无副作用预览；不扣资源、不推进修订、不登记结果或写入日志/回执</summary>
    internal HostEngineeringPreviewResult Preview(HostEngineeringRequest? request)
    {
        if(blocked||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unauthorized,
                "host.main_player_required");
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId)||
            !Enum.IsDefined(typeof(HostEngineeringOperation),request.Operation))
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.InvalidRequest,
                HostEngineeringErrors.InvalidRequest);
        if(!session.SessionReadable)
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,
                "host.save.unavailable");
        if(HostEngineeringOperationTaxonomy.IsGameteEngineering(request.Operation))
            return gamete.Preview(request);
        if(HostEngineeringOperationTaxonomy.IsLegacy(request.Operation))
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Blocked,
                HostGameteErrors.LegacyClosed,request.Operation);
        try
        {
            if(!LoadCurrent(out var raw,out var current,out var bank,out int bankRevision,out string? error))
                return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,
                    error??HostEngineeringErrors.InvalidState);
            if(!HostEngineeringContainerSet.TryCreate(core,player,saveId,request,out var containers,
                out string? containerError)||containers==null)
                return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Blocked,
                    containerError??HostEngineeringErrors.ContainerUnsupported);
            var view=containers.ReadView(bank,0,current.Lifecycle.Find,current.Lifecycle.FindCarrier);
            var plan=Planner().Plan(raw,current,request,view,bank,bankRevision,player.Money,CurrentEnvironment());
            return ToPreview(plan,request);
        }
        catch(Exception ex)
        {
            log?.Invoke($"Engineering preview failed: {ex.GetType().Name}: {ex.Message}");
            return new HostEngineeringPreviewResult(HostEngineeringPreviewStatus.Unavailable,
                HostEngineeringErrors.Internal);
        }
    }

    private static long? TryParsePlayerId(string container)
    {
        if(!container.StartsWith("player:",StringComparison.Ordinal))return null;
        string text=container["player:".Length..];
        return long.TryParse(text,NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out long id)&&
            id.ToString(CultureInfo.InvariantCulture)==text?id:null;
    }

    private static HostEngineeringOperationResult? TryReplayReceipt(TransactionReceipt receipt,
        HostEngineeringRequest request)
    {
        var evt=receipt.Events?.FirstOrDefault(e=>e!=null&&
            e.Type is "core.engineering.extract" or "core.engineering.edit");
        if(evt==null)return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
            HostEngineeringErrors.RequestConflict);
        HostEngineeringEventPayload? payload;
        try{payload=JsonSerializer.Deserialize<HostEngineeringEventPayload>(evt.Payload);}
        catch(JsonException){return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
            HostEngineeringErrors.RequestConflict);}
        if(payload==null||string.IsNullOrWhiteSpace(payload.RequestId)||
            string.IsNullOrWhiteSpace(payload.RequestFingerprint)||
            payload.ResultId!=evt.SubjectId||payload.Plan==null)
            return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                HostEngineeringErrors.RequestConflict);
        string fingerprint=HostEngineeringRequestFingerprint.Compute(request);
        if(payload.RequestId!=request.RequestId||payload.RequestFingerprint!=fingerprint)
            return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                HostEngineeringErrors.RequestConflict);
        HostEngineeringSlotRef? target=null;
        var outputChange=payload.Plan.Changes?.FirstOrDefault(c=>c?.After?.MaterialId==payload.ResultId);
        if(outputChange?.Address!=null)
        {
            if(HostGeneBankAddress.TryParse(outputChange.Address,out _))
                target=new HostEngineeringSlotRef(HostEngineeringAddress.GeneBankPublic,string.Empty);
            else if(outputChange.Address.AdapterId==HostEngineeringAddress.AdapterId)
            {
                string? container=outputChange.Address.ContainerId.StartsWith("player:",StringComparison.Ordinal)
                    ?HostEngineeringAddress.PlayerPublic:
                    outputChange.Address.ContainerId.StartsWith("chest:",StringComparison.Ordinal)
                        ?outputChange.Address.ContainerId:null;
                if(container!=null)
                    target=new HostEngineeringSlotRef(container,outputChange.Address.SlotId);
            }
        }
        return new HostEngineeringOperationResult(HostOperationStatus.Reused,null,receipt.Id,
            payload.ResultId,payload.ResultKind,payload.ResultSpeciesId,payload.ResultItemId,
            payload.TraceId,payload.GoldCost,target,payload.PlanToken);
    }

    /// <summary>重新规划并校验后即时执行；重复请求由持久 Core 回执按请求指纹幂等重放</summary>
    internal HostEngineeringOperationResult Execute(HostEngineeringRequest? request)
    {
        if(blocked||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
            return new HostEngineeringOperationResult(HostOperationStatus.Unauthorized,
                "host.main_player_required");
        if(!session.CanBeginTransaction)
            return new HostEngineeringOperationResult(HostOperationStatus.Unavailable,
                "host.transaction_gate_closed");
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId)||
            request.RequestId.Length>200||request.RequestId.Trim()!=request.RequestId||
            request.RequestId.Any(char.IsControl)||
            !Enum.IsDefined(typeof(HostEngineeringOperation),request.Operation)||
            !Enum.IsDefined(typeof(HostEngineeringInfoVisibility),request.Visibility))
            return new HostEngineeringOperationResult(HostOperationStatus.InvalidRequest,
                HostEngineeringErrors.InvalidRequest);
        if(HostEngineeringOperationTaxonomy.IsGameteEngineering(request.Operation))
            return gamete.Execute(request);
        string transactionId;
        try
        {
            transactionId="core.engineering."+HostStableIdentity.Derive(secret,
                "engineering-transaction",saveId,request.RequestId);
        }
        catch(ArgumentException)
        {
            return new HostEngineeringOperationResult(HostOperationStatus.InvalidRequest,
                HostEngineeringErrors.InvalidRequest);
        }
        var existing=session.Store.Find(transactionId);
        if(existing!=null)return TryReplayReceipt(existing,request)!;
        if(HostEngineeringOperationTaxonomy.IsLegacy(request.Operation))
            return new HostEngineeringOperationResult(HostOperationStatus.Unsupported,
                HostGameteErrors.LegacyClosed);
        try
        {
            if(!LoadCurrent(out var raw,out var current,out var bank,out int bankRevision,out string? error))
                return new HostEngineeringOperationResult(HostOperationStatus.Unavailable,
                    error??HostEngineeringErrors.InvalidState);
            if(request.ExpectedCoreRevision!=raw.Revision)
                return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                    HostEngineeringErrors.StaleRevision);
            if(!HostEngineeringContainerSet.TryCreate(core,player,saveId,request,out var containers,
                out string? containerError)||containers==null)
                return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                    containerError??HostEngineeringErrors.ContainerUnsupported);
            var view=containers.ReadView(bank,0,current.Lifecycle.Find,current.Lifecycle.FindCarrier);
            var plan=Planner().Plan(raw,current,request,view,bank,bankRevision,player.Money,CurrentEnvironment());
            if(!plan.Prepared||plan.Fee==null||plan.Inventory==null||plan.Baseline==null||
                plan.Core==null||plan.ApplyCore==null)
                return new HostEngineeringOperationResult(plan.ErrorCode==HostEngineeringErrors.InvalidRequest
                    ?HostOperationStatus.InvalidRequest:HostOperationStatus.Rejected,plan.ErrorCode);
            if(HostEngineeringExpectations.Check(plan,request) is { } expectationError)
                return new HostEngineeringOperationResult(HostOperationStatus.Rejected,expectationError);
            var transactions=new CoreTransactions(session.Store,Restore);
            var preparedResult=transactions.Prepare(plan.TransactionId,plan.TransactionFingerprint,
                raw.Revision,state=>plan.ApplyCore(state),out var prepared,plan.Events);
            if(preparedResult.Status==TransactionStatus.Reused)
            {
                var replay=session.Store.Find(plan.TransactionId);
                return replay==null?new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                    HostEngineeringErrors.RequestConflict):TryReplayReceipt(replay,request)!;
            }
            if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null)
                return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                    HostEngineeringErrors.TransactionRejected);
            var guard=PhysicalInventoryGuard.ForPlan(plan.Baseline,plan.Inventory,view.Observations());
            if(guard==null)
                return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                    HostEngineeringErrors.InvalidState);
            var status=executor.Execute(player,prepared,plan.Baseline,plan.Inventory,guard,
                _=>plan.ResultItemId,_=>true,
                context=>new HostEngineeringRuntimeAdapter(context,plan,containers));
            if(status==JointCommitStatus.Committed)
            {
                if(!VerifyPostCommit(plan,containers))
                {
                    session.BlockTransactions();
                    return new HostEngineeringOperationResult(HostOperationStatus.RecoveryRequired,
                        "host.engineering.post_commit_mismatch");
                }
                return new HostEngineeringOperationResult(HostOperationStatus.Completed,null,
                    plan.TransactionId,plan.ResultId,plan.ResultKind,plan.ResultSpeciesId,
                    plan.ResultItemId,plan.TraceId,plan.Fee.FinalCost,plan.Target,plan.PlanToken);
            }
            if(status==JointCommitStatus.RecoveryRequired)
            {
                session.BlockTransactions();
                return new HostEngineeringOperationResult(HostOperationStatus.RecoveryRequired,
                    "host.transaction.recovery_required");
            }
            return new HostEngineeringOperationResult(HostOperationStatus.Rejected,
                HostEngineeringErrors.TransactionRejected);
        }
        catch(Exception ex)
        {
            session.BlockTransactions();
            log?.Invoke($"Engineering execution failed; Host writes suspended for recovery: {ex.GetType().Name}: {ex.Message}");
            return new HostEngineeringOperationResult(HostOperationStatus.RecoveryRequired,
                HostEngineeringErrors.Internal);
        }
    }

    private bool VerifyPostCommit(HostEngineeringPlan plan,HostEngineeringContainerSet containers)
    {
        var raw=session.Store.Read();
        if(raw.Revision!=plan.CoreRevision+1)return false;
        var state=Restore(raw);
        if(state==null)return false;
        if(plan.BankChanged)
        {
            if(!HostGeneBankStateCodec.TryReadExtension(state,out var bank,out int revision,out _)||
                bank==null||revision!=plan.AfterBankRevision||
                HostGeneBankStateCodec.Encode(bank)!=HostGeneBankStateCodec.Encode(plan.AfterBank!)||
                !HostGeneBankInvariant.Validate(bank,state,core.Bindings,out _,
                    core.InheritanceDefinitions))return false;
        }
        if(plan.ResultKind==HostEngineeringTrackerKindCarrier)
        {
            var carrier=state.Lifecycle.FindCarrier(plan.ResultId!);
            if(carrier?.Carrier==null||carrier.Quantity!=1||
                carrier.State is not ("core.active" or "core.stored"))return false;
        }
        else
        {
            var material=state.Lifecycle.Find(plan.ResultId!);
            if(material==null||material.Record.MaterialId!=plan.ResultId||material.Quantity!=1||
                material.State is not ("core.active" or "core.stored"))return false;
        }
        if(state.EngineeringTraces.Find(plan.TraceId!)==null)return false;
        if(!GeneticInventoryValidation.MatchesLifecycle(plan.Projected!,state.Lifecycle))return false;
        if(player.Money!=plan.MoneyAfter)return false;
        var view=containers.ReadView(plan.AfterBank??plan.BeforeBank??HostGeneBankState.Empty,
            plan.Projected!.Revision,state.Lifecycle.Find,state.Lifecycle.FindCarrier);
        return view.Snapshot().Slots.ToHashSet().SetEquals(plan.Projected.Slots);
    }

    private const string HostEngineeringTrackerKindCarrier="InheritanceCarrier";
}

/// <summary>工程联合库存适配器：精确写入玩家/普通箱子槽位与金币并验证候选快照、绑定、普通空白载体与恢复证据</summary>
internal sealed class HostEngineeringRuntimeAdapter : IRecoverableGeneticInventoryAdapter
{
    private readonly HostJointInventoryAdapter joint;
    private readonly HostJointInventoryContext context;
    private readonly HostEngineeringPlan plan;
    private readonly HostEngineeringContainerSet containers;
    private readonly GeneticInventorySnapshot projected;
    private readonly SmapiPhysicalItemSlot[] slots;
    private readonly Item?[] oldItems;
    private readonly Item?[] replacements;
    private IReadOnlyList<HostSlotMutation>? preparedMutations;
    private bool physicalApplied;

    internal HostEngineeringRuntimeAdapter(HostJointInventoryContext context,HostEngineeringPlan plan,
        HostEngineeringContainerSet containers)
    {
        this.context=context??throw new ArgumentNullException(nameof(context));
        this.plan=plan??throw new ArgumentNullException(nameof(plan));
        this.containers=containers??throw new ArgumentNullException(nameof(containers));
        if(!GeneticInventoryValidation.TryProject(context.Baseline,context.Plan,out var projected)||
            projected==null)throw new ArgumentException("Invalid engineering joint inventory plan.");
        this.projected=projected;
        slots=new SmapiPhysicalItemSlot[plan.PhysicalWrites.Count];
        oldItems=new Item?[plan.PhysicalWrites.Count];
        replacements=new Item?[plan.PhysicalWrites.Count];

        GeneticInventorySnapshot ReadPhysical()
        {
            if(!Context.IsMainPlayer||!ReferenceEquals(context.Player,Game1.player)||
                !ReferenceEquals(Game1.player,context.Player))
                throw new InvalidOperationException("Engineering inventory session unavailable.");
            var revision=physicalApplied?projected.Revision:context.Baseline.Revision;
            var findMaterial=physicalApplied?context.Candidate:context.Current;
            var findCarrier=physicalApplied?context.CandidateCarrier:context.CurrentCarrier;
            var bank=physicalApplied?(plan.AfterBank??HostGeneBankState.Empty):
                (plan.BeforeBank??HostGeneBankState.Empty);
            var view=containers.ReadView(bank,revision,findMaterial,findCarrier);
            var snapshot=view.Snapshot();
            var expected=physicalApplied?projected:context.Baseline;
            if(!GeneticInventoryValidation.Valid(snapshot)||
                !snapshot.Slots.ToHashSet().SetEquals(expected.Slots))
                throw new InvalidOperationException("Engineering physical inventory mismatch.");
            return snapshot;
        }

        bool PreparePhysical(GeneticInventoryPlan inventoryPlan)
        {
            if(inventoryPlan==null||!GeneticInventoryValidation.TryProject(context.Baseline,inventoryPlan,out var expected)||
                expected==null||!expected.Slots.ToHashSet().SetEquals(projected.Slots))return false;
            for(int i=0;i<plan.PhysicalWrites.Count;i++)
            {
                var write=plan.PhysicalWrites[i];
                var slot=containers.GetPhysicalSlot(write);
                if(slot==null||!slot.Available()||slot.Address!=write.Address)return false;
                var old=slot.Read();
                slots[i]=slot;oldItems[i]=old;
                if(!MatchesBefore(write,old))return false;
                Item? replacement=null;
                if(write.Kind==HostEngineeringPhysicalWriteKind.CreateResult)
                {
                    replacement=CreateResultItem(write);
                    if(replacement==null)return false;
                }
                else if(write.Kind==HostEngineeringPhysicalWriteKind.ReduceQuantity)
                {
                    if(old==null||write.AfterQuantity<=0||write.AfterQuantity>=old.Stack||
                        write.AfterQuantity>old.maximumStackSize())return false;
                }
                replacements[i]=replacement;
            }
            preparedMutations=BuildMutations();
            return preparedMutations!=null;
        }

        PlayerSlotWriteStatus ApplyPhysical(GeneticInventoryPlan inventoryPlan)
        {
            if(preparedMutations==null)return PlayerSlotWriteStatus.Rejected;
            if(plan.PlainChanges.Count>0||plan.MoneyBefore!=plan.MoneyAfter)
            {
                if(!context.Journal.RecordEngineeringResourceEvidence(inventoryPlan.TransactionId,
                    plan.MoneyBefore,plan.MoneyAfter,plan.PlainChanges))
                    return PlayerSlotWriteStatus.Rejected;
            }
            var status=HostSlotMutationBatch.Apply(preparedMutations);
            if(status==PlayerSlotWriteStatus.Applied)physicalApplied=true;
            return status;
        }

        try
        {
            joint=new HostJointInventoryAdapter(context.Baseline,context.Plan,context.Checkpoint,context.Journal,
                ReadPhysical,ApplyPhysical,PreparePhysical);
        }
        catch(ArgumentException)
        {
            throw;
        }
    }

    private bool MatchesBefore(HostEngineeringPhysicalWrite write,Item? old)
    {
        if(write.ExpectedItemId==null)
            return old==null&&write.ExpectedQuantity==0&&write.ExpectedFingerprint==null;
        if(old==null||old.QualifiedItemId!=write.ExpectedItemId||old.Stack!=write.ExpectedQuantity||
            SmapiItemFingerprint.Compute(old)!=write.ExpectedFingerprint)return false;
        string? materialRaw=old.modData.TryGetValue(SmapiMaterialBinding.Key,out var mv)?mv:null;
        string? carrierRaw=old.modData.TryGetValue(SmapiInheritanceCarrierBinding.Key,out var cv)?cv:null;
        return materialRaw==write.ExpectedBindingRaw&&carrierRaw==write.ExpectedCarrierBindingRaw;
    }

    private Item? CreateResultItem(HostEngineeringPhysicalWrite write)
    {
        if(write.AfterTemplate==null||write.AfterTrackedId==null||
            string.IsNullOrWhiteSpace(write.AfterTemplate.QualifiedItemId))return null;
        if(write.AfterCarrier)
        {
            if(write.AfterCarrierResourceId==null||
                !string.Equals(write.AfterTemplate.QualifiedItemId,write.AfterCarrierResourceId,StringComparison.Ordinal))
                return null;
            Item? item;
            try{item=ItemRegistry.Create(write.AfterTemplate.QualifiedItemId,1,0);}
            catch(Exception){return null;}
            if(item==null||item.Stack!=1||!SmapiGeneticItemFactory.SupportsBatchItem(item)||
                item.modData.ContainsKey(SmapiMaterialBinding.Key)||
                item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key))return null;
            string fingerprint=SmapiItemFingerprint.Compute(item);
            if(!SmapiInheritanceCarrierBinding.TryBind(item,saveId:context.SaveId,write.AfterTrackedId,1,
                fingerprint,null,context.CandidateCarrier,write.AfterCarrierResourceId,context.Inheritance))
                return null;
            return item;
        }
        var template=write.AfterTemplate;
        var output=new GeneticInventorySlot(write.Address,write.AfterTrackedId,1);
        return SmapiGeneticItemFactory.CreateFromTemplate(template,context.SaveId,output,
            context.Bindings,context.Candidate,write.AfterKind);
    }

    private IReadOnlyList<HostSlotMutation>? BuildMutations()
    {
        var list=new List<HostSlotMutation>();
        for(int i=0;i<plan.PhysicalWrites.Count;i++)
        {
            var write=plan.PhysicalWrites[i];
            var slot=slots[i];
            var old=oldItems[i];
            if(!slot.Available())return null;
            if(write.Kind==HostEngineeringPhysicalWriteKind.ReduceQuantity)
            {
                var item=old!;
                int beforeQuantity=write.ExpectedQuantity,afterQuantity=write.AfterQuantity;
                string fingerprint=write.ExpectedFingerprint!;
                string? expectedMaterial=write.ExpectedBindingRaw;
                string? expectedCarrier=write.ExpectedCarrierBindingRaw;
                bool Available()=>slot.Available()&&ReferenceEquals(slot.Read(),item);
                bool MatchesCurrent()
                {
                    if(!Available()||item.Stack!=beforeQuantity||
                        SmapiItemFingerprint.Compute(item)!=fingerprint)return false;
                    string? material=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var mv)?mv:null;
                    string? carrier=item.modData.TryGetValue(SmapiInheritanceCarrierBinding.Key,out var cv)?cv:null;
                    return material==expectedMaterial&&carrier==expectedCarrier;
                }
                var mutation=new HostSlotMutation(
                    ()=>{
                        if(!MatchesCurrent())return false;
                        item.Stack=afterQuantity;
                        return Available()&&item.Stack==afterQuantity;
                    },
                    ()=>{
                        if(!Available())return false;
                        if(item.Stack==beforeQuantity)return MatchesCurrent();
                        if(item.Stack!=afterQuantity)return false;
                        item.Stack=beforeQuantity;
                        return MatchesCurrent();
                    });
                list.Add(mutation);
                continue;
            }
            var replacement=write.Kind==HostEngineeringPhysicalWriteKind.CreateResult?replacements[i]:null;
            if(write.Kind==HostEngineeringPhysicalWriteKind.CreateResult&&replacement==null)return null;
            string? beforeFingerprint=write.ExpectedFingerprint;
            string? Raw(Item? item,string key)=>
                item!=null&&item.modData.TryGetValue(key,out var value)?value:null;
            string? materialRaw=Raw(old,SmapiMaterialBinding.Key);
            string? carrierRaw=Raw(old,SmapiInheritanceCarrierBinding.Key);
            string? afterFingerprint=replacement==null?null:SmapiItemFingerprint.Compute(replacement);
            bool MatchesBeforeItem(Item? item)
            {
                if(item==null)return write.ExpectedItemId==null&&write.ExpectedQuantity==0;
                if(item.QualifiedItemId!=write.ExpectedItemId||item.Stack!=write.ExpectedQuantity||
                    SmapiItemFingerprint.Compute(item)!=beforeFingerprint)return false;
                string? actualMaterial=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var mv)?mv:null;
                string? actualCarrier=item.modData.TryGetValue(SmapiInheritanceCarrierBinding.Key,out var cv)?cv:null;
                return actualMaterial==materialRaw&&actualCarrier==carrierRaw&&
                    materialRaw==write.ExpectedBindingRaw&&carrierRaw==write.ExpectedCarrierBindingRaw;
            }
            bool MatchesAfterItem(Item? item)=>replacement==null?item==null:
                ReferenceEquals(item,replacement)&&SmapiItemFingerprint.Compute(item)==afterFingerprint;
            list.Add(HostSlotMutationBatch.CreateExactReplacement<Item>(slot.Available,slot.Read,slot.Write,
                old,replacement,MatchesBeforeItem,MatchesAfterItem));
        }
        if(plan.MoneyBefore!=plan.MoneyAfter)
        {
            int before=plan.MoneyBefore,after=plan.MoneyAfter;
            bool attempted=false;
            bool Matches(int value)=>Context.IsMainPlayer&&ReferenceEquals(context.Player,Game1.player)&&
                context.Player.Money==value;
            list.Add(new HostSlotMutation(
                ()=>{if(!Matches(before))return false;attempted=true;context.Player.Money=after;return Matches(after);},
                ()=>{if(!attempted)return true;if(Matches(before))return true;if(!Matches(after))return false;
                    context.Player.Money=before;return Matches(before);}));
        }
        list.Add(new HostSlotMutation(()=>VerifyFinalState(),()=>true));
        return list.AsReadOnly();
    }

    private bool VerifyFinalState()
    {
        if(context.Player.Money!=plan.MoneyAfter)return false;
        for(int i=0;i<plan.PhysicalWrites.Count;i++)
        {
            var write=plan.PhysicalWrites[i];
            var slot=slots[i];
            if(!slot.Available())return false;
            var actual=slot.Read();
            switch(write.Kind)
            {
                case HostEngineeringPhysicalWriteKind.Remove:
                    if(actual!=null)return false;
                    break;
                case HostEngineeringPhysicalWriteKind.ReduceQuantity:
                    if(actual==null||!ReferenceEquals(actual,oldItems[i])||actual.Stack!=write.AfterQuantity)
                        return false;
                    break;
                case HostEngineeringPhysicalWriteKind.CreateResult:
                    if(actual==null||!ReferenceEquals(actual,replacements[i]))return false;
                    break;
            }
        }
        return true;
    }

    public string Id=>joint.Id;
    public GeneticInventorySnapshot Read()=>joint.Read();
    public InventoryApplyState GetApplyState(string transactionId)=>joint.GetApplyState(transactionId);
    public bool TryApply(GeneticInventoryPlan plan)=>joint.TryApply(plan);
    public bool WasRejectedCleanly(string transactionId)=>joint.WasRejectedCleanly(transactionId);
}

/// <summary>恢复加载前对工程普通资源证据的只读核对；不进行实体写入，不确定时阻断会话</summary>
internal static class HostEngineeringRecovery
{
    internal static bool MatchesPlainChanges(IReadOnlyList<HostEngineeringPlainChange>? changes,
        bool after,int playerMoney)
    {
        if(changes==null)return false;
        var player=Game1.player;
        if(player==null||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return false;
        string playerContainer="player:"+player.UniqueMultiplayerID.ToString(
            System.Globalization.CultureInfo.InvariantCulture);
        foreach(var change in changes)
        {
            if(change==null||change.Address==null)return false;
            int expectedQuantity=after?change.AfterQuantity:change.BeforeQuantity;
            string? expectedFingerprint=after?change.AfterFingerprint:change.BeforeFingerprint;
            Item? item=null;
            if(change.Address.AdapterId!=SmapiInventoryScanner.AdapterId)return false;
            if(change.Address.ContainerId==playerContainer)
            {
                if(!SmapiItemContainer.TryPlayerIndex(player,change.Address.SlotId,out int index))
                    return false;
                item=SmapiItemContainer.ReadPlayerSlot(player,index);
            }
            else if(HostInventoryAddressEvidence.TryChestSlot(change.Address,out string location,
                out int x,out int y,out int slot))
            {
                var maps=new List<GameLocation>();
                Utility.ForEachLocation(map=>{if(map.NameOrUniqueName==location)maps.Add(map);return true;},
                    includeInteriors:true,includeGenerated:false);
                if(maps.Count!=1||!maps[0].Objects.TryGetValue(new Microsoft.Xna.Framework.Vector2(x,y),
                    out var obj)||obj is not StardewValley.Objects.Chest chest)return false;
                item=slot<chest.Items.Count?chest.Items[slot]:null;
            }
            else return false;
            if(expectedQuantity<=0)
            {
                // 事务前该槽必须为空；事务后允许为空，或已被同槽位新结果替换为不同物品。
                if(item!=null&&(!after||item.QualifiedItemId==change.ItemId))return false;
                continue;
            }
            if(item==null||item.QualifiedItemId!=change.ItemId||item.Stack!=expectedQuantity)
                return false;
            if(!string.IsNullOrWhiteSpace(expectedFingerprint)&&
                SmapiItemFingerprint.Compute(item)!=expectedFingerprint)return false;
        }
        return true;
    }

    internal static bool Matches(HostEngineeringResourceEvidence evidence,bool after,int playerMoney)
    {
        if(evidence==null||playerMoney<0)return false;
        int expectedMoney=after?evidence.MoneyAfter:evidence.MoneyBefore;
        if(playerMoney!=expectedMoney)return false;
        return MatchesPlainChanges(evidence.PlainChanges,after,playerMoney);
    }
}
