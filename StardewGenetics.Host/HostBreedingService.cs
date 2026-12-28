using System.Globalization;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>
/// 传统育种与实验植株权威运行时：读取扩展批次状态、校验真实库存/地块与 Core 规则，
/// 经既有联合事务执行育苗、人工繁殖、领取与田间取苗，并在提交后核对联合状态。
/// </summary>
internal sealed class HostBreedingService
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointRecoveryJournal journal;
    private readonly HostJointTransactionExecutor executor;
    private readonly byte[] secret;
    private readonly Farmer player;
    private readonly string saveId;
    private readonly string playerContainer;
    private readonly HostBreedingBindingIndex mappings;
    private readonly CalculationRandom calculationRandom;
    private readonly HostGameplayPolicyEngine? gameplayPolicies;
    private readonly Action<string>? log;
    private readonly Dictionary<string,string> displayNameCache=new(StringComparer.Ordinal);
    private bool blocked;

    internal HostBreedingService(GeneticsCore core,HostSaveSession session,HostJointRecoveryJournal journal,
        HostJointTransactionExecutor executor,byte[] secret,Farmer player,
        HostGameplayPolicyEngine? gameplayPolicies=null,Action<string>? log=null)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.journal=journal??throw new ArgumentNullException(nameof(journal));
        this.executor=executor??throw new ArgumentNullException(nameof(executor));
        this.secret=secret??throw new ArgumentNullException(nameof(secret));
        this.player=player??throw new ArgumentNullException(nameof(player));
        this.gameplayPolicies=gameplayPolicies;
        this.log=log;
        saveId=session.Store.Read().SaveId;
        playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        calculationRandom=new CalculationRandom(secret);
        var catalog=core.Query.GetCatalog();
        mappings=new HostBreedingBindingIndex(core.Bindings,catalog.Bindings,core.ReproductionRules.Export());
        if(secret.Length<32||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            string.IsNullOrWhiteSpace(saveId))blocked=true;
    }

    private CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
        core.TryRestoreSave(saveId,snapshot,out var state)?state:null;

    private string ResolveDisplayName(HostGeneBankTemplate template)
    {
        if(displayNameCache.TryGetValue(template.QualifiedItemId,out var cached))return cached;
        string name=template.QualifiedItemId;
        try
        {
            var item=ItemRegistry.Create(template.QualifiedItemId,1,template.Quality);
            if(!string.IsNullOrWhiteSpace(item?.DisplayName))name=item.DisplayName;
        }
        catch(Exception)
        {
        }
        displayNameCache[template.QualifiedItemId]=name;
        return name;
    }

    private InventoryAddress PlayerAddress(int slot)=>
        new(HostBreeding.AdapterId,playerContainer,slot.ToString(CultureInfo.InvariantCulture));

    private static int UnlockedSlotCount(Farmer player)
    {
        if(player?.Items==null)return 0;
        int maxItems=player.maxItems?.Value??player.Items.Count;
        return Math.Clamp(Math.Min(player.Items.Count,maxItems),0,player.Items.Count);
    }

    private static bool IsUnlockedSlot(Farmer player,int slot)=>
        slot>=0&&slot<UnlockedSlotCount(player);

    private static int ResolveOutputStackLimit(HostGeneBankTemplate template)
    {
        try
        {
            if(template==null||!template.Valid())return 0;
            var item=ItemRegistry.Create(template.QualifiedItemId,1,template.Quality);
            if(item==null||item.QualifiedItemId!=template.QualifiedItemId)return 0;
            int maximum=item.maximumStackSize();
            return maximum>0?maximum:0;
        }
        catch(Exception)
        {
            return 0;
        }
    }

    private static bool TryRestore(CoreSaveSnapshot snapshot,Func<CoreSaveSnapshot,CoreSaveState?> restore,
        out CoreSaveState? state)=>
        (state=restore(snapshot))!=null;

    private bool TryReadBankSlots(CoreSaveState state,out IReadOnlyList<ObservedInventorySlot> slots,
        out string? error)
    {
        slots=Array.Empty<ObservedInventorySlot>();
        error=null;
        if(!HostGeneBankStateCodec.TryReadExtension(state,out var bank,out _,out error)||bank==null)
            return false;
        if(!HostGeneBankInvariant.Validate(bank,state,core.Bindings,out error,core.InheritanceDefinitions))
        {
            error??="host.bank.corrupt";
            return false;
        }
        slots=HostGeneBankObservation.Build(saveId,bank,core.Bindings,state.Lifecycle.Find);
        return true;
    }

    private bool TryBuildSlots(CoreSaveState current,HostBreedingState before,HostBreedingState? after,
        out IReadOnlyList<ObservedInventorySlot> beforeSlots,out IReadOnlyList<ObservedInventorySlot> afterSlots,
        out string? error)
    {
        beforeSlots=Array.Empty<ObservedInventorySlot>();
        afterSlots=Array.Empty<ObservedInventorySlot>();
        if(!TryReadBankSlots(current,out var bankSlots,out error))return false;
        var first=HostBreedingObservation.Build(saveId,before,mappings,core.Bindings);
        var second=HostBreedingObservation.Build(saveId,after??before,mappings,core.Bindings);
        var beforeList=new List<ObservedInventorySlot>(bankSlots.Count+first.Count);
        beforeList.AddRange(bankSlots);
        beforeList.AddRange(first);
        var afterList=new List<ObservedInventorySlot>(bankSlots.Count+second.Count);
        afterList.AddRange(bankSlots);
        afterList.AddRange(second);
        beforeSlots=beforeList.AsReadOnly();
        afterSlots=afterList.AsReadOnly();
        return true;
    }

    private bool LoadCurrent(out CoreSaveSnapshot raw,out CoreSaveState current,out HostBreedingState state,
        out int stateRevision,out string? error)
    {
        raw=session.Store.Read();
        current=null!;
        state=HostBreedingState.Empty;
        stateRevision=0;
        error=null;
        var restored=Restore(raw);
        if(restored==null){error="host.breeding.unavailable";return false;}
        if(!HostBreedingStateCodec.TryReadExtension(restored,out var decoded,out int revision,out error)||
            decoded==null)return false;
        if(!HostBreedingInvariant.Validate(decoded,restored,mappings,out error))return false;
        current=restored;
        state=decoded;
        stateRevision=revision;
        return true;
    }

    private bool TryScan(IReadOnlyList<ObservedInventorySlot> extraSlots,CoreSaveState state,
        bool includeWorld,
        out GeneticInventorySnapshot snapshot,out IReadOnlyList<ObservedInventorySlot> observations)
    {
        var scan=includeWorld
            ?SmapiJointInventoryScanner.Scan(player,saveId,0,core.Bindings,state.Lifecycle.Find,
                out observations,extraSlots,state.Lifecycle.FindCarrier,core.InheritanceDefinitions)
            :SmapiJointInventoryScanner.ScanPlayerInventory(player,saveId,0,core.Bindings,state.Lifecycle.Find,
                out observations,extraSlots,state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
        if(scan.Snapshot==null||scan.Issues.Count!=0)
        {
            snapshot=null!;
            return false;
        }
        snapshot=scan.Snapshot;
        return true;
    }

    private IReadOnlyList<HostBreedingEmptySlot> BuildOutputTargets(CoreSaveState current)
    {
        var result=new List<HostBreedingEmptySlot>();
        int slotCount=UnlockedSlotCount(player);
        for(int slot=0;slot<slotCount;slot++)
        {
            var address=PlayerAddress(slot);
            var item=player.Items[slot];
            if(item==null)
            {
                result.Add(new HostBreedingEmptySlot(address,slot));
                continue;
            }
            if(!SmapiGeneticItemFactory.SupportsBatchItem(item)||
                item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
                !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
                !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null||
                binding.SaveId!=saveId||item.Stack>=item.maximumStackSize())continue;
            var tracked=current.Lifecycle.Find(binding.MaterialId);
            if(tracked==null||tracked.State!="core.active"||tracked.Quantity!=item.Stack||
                tracked.Record.MaterialId!=binding.MaterialId||
                tracked.Record.Material.Kind!=GeneticMaterialKind.Individual)continue;
            var template=HostGeneBankService.ExtractTemplate(item);
            if(!template.Valid())continue;
            result.Add(new HostBreedingEmptySlot(address,slot)
            {
                Merge=true,
                MaterialId=binding.MaterialId,
                Quantity=item.Stack,
                Template=template,
                PhysicalFingerprint=SmapiItemFingerprint.Compute(item),
                BindingRaw=raw,
                View=SmapiItemFingerprint.View(item)
            });
        }
        return result.AsReadOnly();
    }

    private bool TryBuildSource(int slot,Item? item,CoreSaveState state,bool parent,bool nursery,
        out HostBreedingSourceItem? source,out string? error)
    {
        source=null;
        error=null;
        if(item is not StardewValley.Object obj||obj.bigCraftable.Value||!SmapiGeneticItemFactory.SupportsBatchItem(item)||
            item.Stack<=0)
        {
            error="host.breeding.unsupported_item";
            return false;
        }
        if(!item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||string.IsNullOrWhiteSpace(raw))
        {
            error="host.breeding.unsupported_item";
            return false;
        }
        var template=HostGeneBankService.ExtractTemplate(item);
        if(!template.Valid())
        {
            error="host.breeding.unsupported_item";
            return false;
        }
        string? species=mappings.UniqueSpeciesForItem(item.QualifiedItemId);
        if(string.IsNullOrWhiteSpace(species)||!mappings.SupportsExperimentalPlant(species))
        {
            error="host.breeding.unsupported_item";
            return false;
        }
        var resolved=SmapiMaterialBinding.Resolve(item,saveId,state.Lifecycle.Find,species,
            GeneticMaterialKind.Individual);
        if(resolved.Status!=MaterialBindingStatus.Resolved||resolved.Material==null||
            resolved.Material.State!="core.active"||
            string.IsNullOrWhiteSpace(resolved.Material.Record.MaterialId))
        {
            error="host.breeding.source_changed";
            return false;
        }
        string materialId=resolved.Material.Record.MaterialId;
        bool harvestEligible=false;
        if(parent)
        {
            if(!mappings.IsSeedlingItem(item.QualifiedItemId))
            {
                error="host.breeding.seedling_required";
                return false;
            }
        }
        else if(nursery)
        {
            if(!HostBreedingEligibility.IsHarvestItem(item.QualifiedItemId,species,mappings,
                resolved.Material,state.Lifecycle.History(materialId),session.Store.Find,out error,
                state.Lifecycle.History,state.Lifecycle.FindBatchOrigin))
                return false;
            if(core.Query.Validate(resolved.Material.Record).Count!=0||
                !core.Development.Evaluate(resolved.Material.Record).Viable)
            {
                error="host.breeding.harvest_not_viable";
                return false;
            }
            harvestEligible=true;
        }
        else
        {
            error="host.breeding.unsupported_item";
            return false;
        }
        if(template.QualifiedItemId!=item.QualifiedItemId)
        {
            error="host.breeding.unsupported_item";
            return false;
        }
        source=new HostBreedingSourceItem(PlayerAddress(slot),slot,materialId,item.Stack,template,
            item.maximumStackSize(),SmapiItemFingerprint.Compute(item),raw,harvestEligible);
        return true;
    }

    private HostBreedingIds DeriveIds(HostBreedingRequest request,long coreRevision,int stateRevision,
        string? seedOverride=null)
    {
        string seed=seedOverride??HostStableIdentity.Derive(secret,"breeding-transaction",
            saveId,coreRevision.ToString(CultureInfo.InvariantCulture),
            stateRevision.ToString(CultureInfo.InvariantCulture),request.RequestId,request.Action.ToString());
        string transactionPrefix=request.Action switch
        {
            HostBreedingAction.Nursery=>"core.breeding.nursery:",
            HostBreedingAction.StartSelfBatch or HostBreedingAction.StartCrossBatch=>"core.breeding.start:",
            HostBreedingAction.ClaimBatch=>"core.breeding.claim:",
            HostBreedingAction.UprootPlant=>"core.breeding.uproot:",
            _=>"core.breeding.unknown:"
        };
        int count=request.Action==HostBreedingAction.ClaimBatch?0:
            request.Action==HostBreedingAction.Nursery
                ?HostBreeding.MaximumAttemptsPerBatch
                :Math.Clamp(request.Quantity,0,HostBreeding.MaximumAttemptsPerBatch);
        var outputs=new string[count];
        var nodes=new string[count];
        var families=new string[count];
        for(int i=0;i<count;i++)
        {
            string index=i.ToString(CultureInfo.InvariantCulture);
            outputs[i]=HostStableIdentity.Derive(secret,"breeding-output",seed,index);
            nodes[i]=HostStableIdentity.Derive(secret,"breeding-node",seed,index);
            families[i]=HostStableIdentity.Derive(secret,"breeding-family",seed,index);
        }
        return new HostBreedingIds(
            transactionPrefix+seed,
            HostStableIdentity.Derive(secret,"breeding-operation",seed),
            HostStableIdentity.Derive(secret,"breeding-batch",seed),
            new[]
            {
                HostStableIdentity.Derive(secret,"breeding-parent",seed,"0"),
                HostStableIdentity.Derive(secret,"breeding-parent",seed,"1")
            },
            outputs,nodes,families);
    }

    private HostBreedingOperationResult ExecuteOutcome(HostBreedingPlanOutcome? outcome,
        CoreSaveState current,GeneticInventorySnapshot baseline,IReadOnlyList<ObservedInventorySlot> observations,
        HostBreedingState beforeState,IReadOnlyList<ObservedInventorySlot> beforeSlots,
        Func<HostJointInventoryContext,HostBreedingPlanOutcome,IReadOnlyList<ObservedInventorySlot>,
            IRecoverableGeneticInventoryAdapter?>? customFactory=null,bool includeWorld=true)
    {
        if(outcome==null)return new(HostOperationStatus.Rejected,"host.breeding.plan_invalid");
        if(outcome.Status!=HostBreedingPlanStatus.Prepared||outcome.Core==null||outcome.Inventory==null||
            outcome.Projected==null)
        {
            if(!string.IsNullOrWhiteSpace(outcome.ErrorCode))
                log?.Invoke($"Breeding operation rejected: {outcome.ErrorCode}.");
            return new(outcome.OperationStatus,outcome.ErrorCode);
        }
        var guard=PhysicalInventoryGuard.ForPlan(baseline,outcome.Inventory,observations);
        if(guard==null)return new(HostOperationStatus.Rejected,"host.breeding.plan_invalid");
        var afterState=outcome.AfterState??beforeState;
        if(!TryBuildSlots(current,beforeState,afterState,out _,out var afterSlots,out var slotError))
            return new(HostOperationStatus.Rejected,slotError??"host.breeding.unavailable");
        int moneyBefore=outcome.MoneyBefore;
        int moneyAfter=outcome.MoneyAfter;
        var status=executor.Execute(player,outcome.Core,baseline,outcome.Inventory,guard,_=>null,_=>true,
            context=>customFactory!=null?customFactory(context,outcome,afterSlots):
                new HostBreedingRuntimeAdapter(context,beforeState,afterState,mappings,beforeSlots,afterSlots,
                    outcome.OutputTemplates,moneyBefore,moneyAfter));
        if(status==JointCommitStatus.Committed)
        {
            if(!TryVerifyPostCommit(outcome,afterState,afterSlots,moneyBefore,moneyAfter,includeWorld,out _))
            {
                session.BlockTransactions();
                return new(HostOperationStatus.RecoveryRequired,"host.breeding.post_commit_mismatch");
            }
            return new(HostOperationStatus.Completed,null,outcome.BatchId,outcome.CreatedCount,
                outcome.OutputCount,outcome.FailedCount,outcome.MoneySpent,outcome.TargetSlot,
                outcome.OutputMaterialIds);
        }
        if(status==JointCommitStatus.RecoveryRequired)
        {
            session.BlockTransactions();
            return new(HostOperationStatus.RecoveryRequired,"host.transaction.recovery_required");
        }
        return new(HostOperationStatus.Rejected,"host.breeding.transaction_rejected");
    }

    private bool TryVerifyPostCommit(HostBreedingPlanOutcome outcome,HostBreedingState afterState,
        IReadOnlyList<ObservedInventorySlot> afterSlots,int moneyBefore,int moneyAfter,bool includeWorld,
        out string? error)
    {
        error=null;
        var raw=session.Store.Read();
        if(raw.Revision!=outcome.AfterCoreRevision)
        {
            error="host.breeding.post_commit_revision";
            return false;
        }
        var state=Restore(raw);
        if(state==null)
        {
            error="host.breeding.post_commit_state";
            return false;
        }
        if(!HostBreedingStateCodec.TryReadExtension(state,out var written,out int revision,out error)||
            written==null||revision!=outcome.AfterStateRevision||
            HostBreedingStateCodec.Encode(written)!=HostBreedingStateCodec.Encode(afterState)||
            !HostBreedingInvariant.Validate(written,state,mappings,out error)||
            !TryReadBankSlots(state,out _,out error))
            return false;
        if(!HostGameplayRemainderCodec.TryReadExtension(state,out var remainders,out int remainderRevision,out error)||
            remainders==null||remainderRevision!=outcome.AfterRemainderRevision||
            HostGameplayRemainderCodec.Encode(remainders)!=HostGameplayRemainderCodec.Encode(
                outcome.AfterRemainders??HostGameplayRemainderState.Empty))
            return false;
        if(moneyBefore!=moneyAfter&&player.Money!=moneyAfter)
        {
            error="host.breeding.post_commit_money";
            return false;
        }
        var scan=includeWorld
            ?SmapiJointInventoryScanner.Scan(player,saveId,outcome.Projected!.Revision,core.Bindings,
                state.Lifecycle.Find,out _,afterSlots,state.Lifecycle.FindCarrier,core.InheritanceDefinitions)
            :SmapiJointInventoryScanner.ScanPlayerInventory(player,saveId,outcome.Projected!.Revision,core.Bindings,
                state.Lifecycle.Find,out _,afterSlots,state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
        if(scan.Snapshot==null||!scan.Snapshot.Slots.ToHashSet().SetEquals(outcome.Projected.Slots))
        {
            error="host.breeding.post_commit_inventory";
            return false;
        }
        return true;
    }

    private bool CheckRevisions(HostBreedingRequest request,CoreSaveSnapshot raw,int stateRevision,
        out HostBreedingOperationResult? failure)
    {
        failure=null;
        if(request.ExpectedCoreRevision!=raw.Revision||request.ExpectedBreedingRevision!=stateRevision)
        {
            failure=new HostBreedingOperationResult(HostOperationStatus.Rejected,"host.breeding.stale");
            return false;
        }
        return true;
    }

    /// <summary>读取权威批次/亲本/产出快照；损坏或未知版本拒绝而不重置。</summary>
    internal HostBreedingSnapshot GetSnapshot()
    {
        if(blocked||!Context.IsMainPlayer||!ReferenceEquals(Game1.player,player))
            return new(HostBreedingReadStatus.Unauthorized,"host.main_player_required");
        if(!session.SessionReadable)
            return new(HostBreedingReadStatus.Unavailable,"host.save.unavailable");
        try
        {
            var raw=session.Store.Read();
            var state=Restore(raw);
            if(state==null)
                return new(HostBreedingReadStatus.Unavailable,"host.breeding.unavailable",raw.Revision,0);
            if(!HostBreedingStateCodec.TryReadExtension(state,out var breeding,out int revision,out var error)||
                breeding==null)
                return new(HostBreedingReadStatus.Corrupt,error??"host.breeding.corrupt",raw.Revision,0);
            if(!HostBreedingInvariant.Validate(breeding,state,mappings,out error)||
                !TryReadBankSlots(state,out _,out error))
                return new(HostBreedingReadStatus.Corrupt,error??"host.breeding.corrupt",raw.Revision,revision);
            long currentDay=Game1.stats.DaysPlayed;
            var batches=new List<HostBreedingBatchView>(breeding.Batches.Count);
            foreach(var batch in breeding.Batches)
            {
                // 已终结（全部领取完成/已取消结算）批次保留后台家系与恢复记录，但不再参与活动列表查询。
                if(batch.Status is HostBreedingPersistedStatus.Claimed or HostBreedingPersistedStatus.Failed)continue;
                // 新契约下亲本已在开始时消耗；无存活子代种子的批次到期后无可领取产物，自动退出活动列表。
                if(batch.ParentsConsumed&&currentDay>=batch.ReadyDay&&batch.Outputs.All(output=>output.Claimed))continue;
                var effective=currentDay>=batch.ReadyDay
                    ?HostBreedingBatchStatus.Ready:HostBreedingBatchStatus.InProgress;
                var parents=batch.Parents.Select(parent=>new HostBreedingParentView(parent.Index,
                    parent.MaterialId,parent.Template.QualifiedItemId,ResolveDisplayName(parent.Template),
                    parent.Template.Quality,parent.Template.Color,
                    ResolveLookup(parent.MaterialId,parent.Template,batch.SpeciesId,state))).ToArray();
                var attempts=batch.AttemptsList.Select(attempt=>new HostBreedingAttemptView(attempt.Index,
                    attempt.Status,attempt.FusionStatus,attempt.Viable,attempt.Fertile,attempt.Ploidy,
                    attempt.OutputMaterialId)).ToArray();
                var outputs=batch.Outputs.Select(output=>new HostBreedingOutputView(output.Index,
                    output.AttemptIndex,output.MaterialId,output.Template.QualifiedItemId,
                    ResolveDisplayName(output.Template),
                    ResolveLookup(output.MaterialId,output.Template,batch.SpeciesId,state))).ToArray();
                batches.Add(new HostBreedingBatchView(batch.BatchId,batch.Kind.ToString(),batch.RuleId,
                    batch.SpeciesId,effective,batch.SubmittedDay,batch.ReadyDay,batch.Attempts,
                    batch.Outputs.Count,parents,attempts,outputs)
                {
                    ClaimedOutputCount=batch.Outputs.Count(output=>output.Claimed)
                });
            }
            return new HostBreedingSnapshot(HostBreedingReadStatus.Available,null,raw.Revision,revision,
                currentDay,batches.AsReadOnly());
        }
        catch(Exception)
        {
            return new HostBreedingSnapshot(HostBreedingReadStatus.Unavailable,"host.breeding.unavailable");
        }
    }

    private HostMaterialEntityLookup ResolveLookup(string materialId,HostGeneBankTemplate template,
        string speciesId,CoreSaveState state)
    {
        string binding=MaterialBindingCodec.Encode(new MaterialBinding(1,saveId,materialId));
        return HostMaterialEntityLookupLogic.ResolveItem(binding,template.QualifiedItemId,1,saveId,
            core.Bindings,state.Lifecycle.Find);
    }

    private HostBreedingOperationResult Reject(string code,
        HostOperationStatus status=HostOperationStatus.Rejected)=>
        new(status,code);

    /// <summary>通过正式受限请求提交育种操作；重新校验真实库存、地块、材料与修订。</summary>
    internal HostBreedingOperationResult Submit(HostBreedingRequest? request)
    {
        if(blocked||!Context.IsMainPlayer||!ReferenceEquals(Game1.player,player))
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId)||
            !Enum.IsDefined(typeof(HostBreedingAction),request.Action))
            return Reject("host.request.invalid",HostOperationStatus.InvalidRequest);
        if(!session.CanBeginTransaction)
            return Reject("host.transaction_gate_closed",HostOperationStatus.Unavailable);
        if(request.FeePerItem<0||request.FeePerItem>HostBreeding.MaximumFee||
            request.DurationDays<1||request.DurationDays>HostBreeding.MaximumDurationDays||
            request.TransplantReductionDays<0||
            request.TransplantReductionDays>HostBreeding.MaximumTransplantReductionDays)
            return Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        try
        {
            return request.Action switch
            {
                HostBreedingAction.Nursery=>SubmitNursery(request),
                HostBreedingAction.StartSelfBatch=>SubmitStart(request,HostBreedingBatchKind.Self),
                HostBreedingAction.StartCrossBatch=>SubmitStart(request,HostBreedingBatchKind.Cross),
                HostBreedingAction.ClaimBatch=>SubmitClaim(request),
                HostBreedingAction.UprootPlant=>SubmitUproot(request),
                _=>Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest)
            };
        }
        catch(Exception ex)
        {
            log?.Invoke($"Breeding operation failed: {ex.GetType().Name}.");
            if(executor.TransactionGateBlocked)
            {
                session.BlockTransactions();
                return new(HostOperationStatus.RecoveryRequired,"host.operation.failed");
            }
            return new(HostOperationStatus.Rejected,"host.operation.failed");
        }
    }

    /// <summary>
    /// Alpha.2 评估已注册的通用玩法解锁规则（如 Base 科研技术）：仅使用 Host 权威上下文；
    /// 未注册规则时保持默认开放，规则拒绝/异常/上下文无效时安全拒绝。
    /// </summary>
    private bool EvaluateGameplayUnlock(HostGameplayOperationKind operation,string? variant,string? species,
        string? materialId,string? itemId,int quantity,out HostBreedingOperationResult? failure)
    {
        failure=null;
        if(gameplayPolicies==null)return true;
        if(!TryParsePlayerId(playerContainer,out long playerId))
        {
            failure=Reject(HostGameplayPolicyErrors.InvalidContext);
            return false;
        }
        var context=CreateGameplayPolicyContext(playerId,operation,variant,species,materialId,itemId,
            quantity,CurrentEnvironment());
        if(!gameplayPolicies.EvaluateGameplayUnlocks(context,out _,out string? error))
        {
            failure=Reject(error??"host.breeding.locked");
            log?.Invoke($"Breeding operation blocked by gameplay unlock rules: {operation} ({error??"denied"}).");
            return false;
        }
        return true;
    }

    /// <summary>育苗和人工繁殖的预览、提交共用权威解锁上下文；数量和产出从相同的宿主信息推导。</summary>
    private HostGameplayPolicyContext CreateGameplayPolicyContext(long playerId,
        HostGameplayOperationKind operation,string? variant,string? species,string? materialId,
        string? itemId,int quantity,HostGameplayPolicyEnvironment environment)
    {
        int units=Math.Max(1,quantity);
        int baseConsumption=operation==HostGameplayOperationKind.Nursery?units:
            operation==HostGameplayOperationKind.ArtificialHybridization&&variant=="cross"?2:1;
        int baseOutput=(operation is HostGameplayOperationKind.Nursery or
            HostGameplayOperationKind.ArtificialHybridization)?units:1;
        string? outputItemId=operation==HostGameplayOperationKind.Nursery&&species!=null
            ?mappings.SeedlingItemId(species):null;
        return new HostGameplayPolicyContext(playerId,saveId,operation,units,species,materialId,itemId,
            null,environment.GameDay,environment.TimeOfDay,environment.Season,variant,
            baseConsumption,baseOutput,outputItemId);
    }

    private string? EvaluateGameplayUnlockCode(HostGameplayPolicyContext context)
    {
        if(gameplayPolicies==null)return null;
        if(!gameplayPolicies.EvaluateGameplayUnlocks(context,out _,out string? error))
            return error??"host.breeding.locked";
        return null;
    }

    private HostBreedingOperationResult SubmitNursery(HostBreedingRequest request)
    {
        if(!IsUnlockedSlot(player,request.SourceSlot)||
            request.SecondSlot!=-1||request.Quantity<1||
            request.Quantity>HostBreeding.MaximumAttemptsPerBatch||
            string.IsNullOrWhiteSpace(request.ExpectedMaterialId)||request.ExpectedSourceQuantity<=0)
            return Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        if(!LoadCurrent(out var raw,out var current,out var state,out int stateRevision,out var error))
            return Reject(error??"host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!CheckRevisions(request,raw,stateRevision,out var failure))return failure!;
        if(!TryBuildSource(request.SourceSlot,player.Items[request.SourceSlot],current,parent:false,
            nursery:true,out var source,out error)||source==null)
            return Reject(error??"host.breeding.unsupported_item");
        var sourceMaterial=current.Lifecycle.Find(source.MaterialId);
        if(sourceMaterial==null)return Reject("host.breeding.source_changed");
        string sourceSpecies=sourceMaterial.Record.Material.Identity.SpeciesId;
        if(!EvaluateGameplayUnlock(HostGameplayOperationKind.Nursery,null,sourceSpecies,source.MaterialId,
            source.Template.QualifiedItemId,request.Quantity,out var nurseryUnlockFailure))
            return nurseryUnlockFailure!;
        int moneyBefore=player.Money;
        var ids=DeriveIds(request,raw.Revision,stateRevision);
        if(!TryBuildSlots(current,state,null,out var beforeSlots,out _,out error))
            return Reject(error??"host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!TryScan(beforeSlots,current,false,out var baseline,out var observations))
            return Reject("host.breeding.inventory_unavailable",HostOperationStatus.Unavailable);
        var planner=CreatePlanner();
        var outcome=planner.PlanNursery(request,source,Array.Empty<HostBreedingEmptySlot>(),baseline,ids,
            NowTime(),moneyBefore,CurrentEnvironment());
        return ExecuteOutcome(outcome,current,baseline,observations,state,beforeSlots,includeWorld:false);
    }

    private HostBreedingPlanner CreatePlanner()=>
        new(session.Store,Restore,core.Bindings,mappings,core.EffectiveRuleFingerprint!,saveId,playerContainer,
            gameplayPolicies,core.Merge,ResolveOutputStackLimit);

    private HostGameplayPolicyEnvironment CurrentEnvironment()=>
        new(Game1.stats.DaysPlayed,Game1.timeOfDay,Game1.currentSeason);

    private GeneticTime NowTime()=>
        new("stardew:"+saveId,checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));

    /// <summary>按真实玩家物品槽与当前权威状态无副作用预览玩法费用/消耗/产出；仅供主机调用。</summary>
    internal HostGameplayQuoteResult PreviewGameplayOperation(HostGameplayPreviewRequest? request)
    {
        if(blocked||!Context.IsMainPlayer||!ReferenceEquals(Game1.player,player))
            return new(HostGameplayQuoteStatus.Unauthorized,"host.main_player_required");
        if(!session.SessionReadable)
            return new(HostGameplayQuoteStatus.Unavailable,"host.save.unavailable");
        if(request==null||request.Quantity<1||request.Quantity>HostBreeding.MaximumAttemptsPerBatch||
            !IsUnlockedSlot(player,request.SourceSlot)||
            !Enum.IsDefined(typeof(HostGameplayOperationKind),request.Operation)||
            request.TransplantReductionDays is int transplantDays&&
            (transplantDays<0||transplantDays>HostBreeding.MaximumTransplantReductionDays))
            return new(HostGameplayQuoteStatus.InvalidRequest,"host.request.invalid");
        if(gameplayPolicies==null)
            return new(HostGameplayQuoteStatus.Unavailable,"host.gameplay_policy.unsupported");
        if(request.Operation is not (HostGameplayOperationKind.Nursery or
            HostGameplayOperationKind.ArtificialHybridization))
            return new(HostGameplayQuoteStatus.InvalidRequest,"host.gameplay_policy.invalid_context");
        try
        {
            var raw=session.Store.Read();
            var current=Restore(raw);
            if(current==null)
                return new(HostGameplayQuoteStatus.Unavailable,"host.breeding.unavailable",null,raw.Revision,0);
            if(!HostBreedingStateCodec.TryReadExtension(current,out var state,out int stateRevision,out var error)||
                state==null)
                return new(HostGameplayQuoteStatus.Unavailable,error??"host.breeding.corrupt",null,raw.Revision,0);
            if(!HostBreedingInvariant.Validate(state,current,mappings,out error))
                return new(HostGameplayQuoteStatus.Unavailable,error??"host.breeding.corrupt",null,raw.Revision,stateRevision);
            if(!HostGameplayRemainderCodec.TryReadExtension(current,out var remainders,out _,out error)||
                remainders==null)
                return new(HostGameplayQuoteStatus.Blocked,error??HostGameplayPolicyErrors.Corrupt,null,raw.Revision,
                    stateRevision);
            if(!TryParsePlayerId(playerContainer,out long playerId))
                return new(HostGameplayQuoteStatus.Blocked,HostGameplayPolicyErrors.InvalidContext,null,
                    raw.Revision,stateRevision);
            var environment=CurrentEnvironment();
            HostGameplayPolicyContext context;
            if(request.Operation==HostGameplayOperationKind.Nursery)
            {
                if(request.Cross||request.SecondSlot!=-1||
                    !TryBuildSource(request.SourceSlot,player.Items[request.SourceSlot],current,
                        parent:false,nursery:true,out var source,out error)||source==null)
                    return new(HostGameplayQuoteStatus.InvalidRequest,error??"host.breeding.unsupported_item",
                        null,raw.Revision,stateRevision);
                var material=current.Lifecycle.Find(source.MaterialId);
                if(material==null)
                    return new(HostGameplayQuoteStatus.InvalidRequest,"host.breeding.source_changed",null,
                        raw.Revision,stateRevision);
                string species=material.Record.Material.Identity.SpeciesId;
                string? seedling=mappings.SeedlingItemId(species);
                if(seedling==null)
                    return new(HostGameplayQuoteStatus.InvalidRequest,"host.breeding.unsupported_item",null,
                        raw.Revision,stateRevision);
                context=CreateGameplayPolicyContext(playerId,HostGameplayOperationKind.Nursery,null,
                    species,source.MaterialId,source.Template.QualifiedItemId,request.Quantity,environment);
                string? nurseryUnlockError=EvaluateGameplayUnlockCode(context);
                if(nurseryUnlockError!=null)
                    return new(HostGameplayQuoteStatus.Blocked,nurseryUnlockError,null,raw.Revision,stateRevision);
                var evaluation=gameplayPolicies.Evaluate(context,0,allowLegacyFallback:false,remainders);
                if(!evaluation.Success||evaluation.Quote==null)
                    return new(HostGameplayQuoteStatus.Blocked,
                        evaluation.ErrorCode??HostGameplayPolicyErrors.InvalidContext,null,raw.Revision,
                        stateRevision);
                if(evaluation.MaterialConsumption is int needed&&needed>source.Quantity)
                    return new(HostGameplayQuoteStatus.Blocked,"host.breeding.insufficient_resources",null,
                        raw.Revision,stateRevision);
                int outputCount=evaluation.OutputQuantity??request.Quantity;
                if(outputCount<1||outputCount>HostBreeding.MaximumAttemptsPerBatch)
                    return new(HostGameplayQuoteStatus.Blocked,HostGameplayPolicyErrors.Overflow,null,
                        raw.Revision,stateRevision);
                int reductionDays=Math.Clamp(request.TransplantReductionDays??0,0,
                    HostBreeding.MaximumTransplantReductionDays);
                var seedlingTemplate=new HostGeneBankTemplate(seedling,0,null,new[]
                {
                    new KeyValuePair<string,string>(HostBreeding.TransplantDaysKey,
                        reductionDays.ToString(CultureInfo.InvariantCulture))
                });
                if(!seedlingTemplate.Valid()||mappings.UniqueSpeciesForItem(seedling)!=species)
                    return new(HostGameplayQuoteStatus.Blocked,"host.breeding.template_mapping",null,
                        raw.Revision,stateRevision);
                if(!TryBuildSlots(current,state,null,out var previewSlots,out _,out error))
                    return new(HostGameplayQuoteStatus.Unavailable,error??"host.breeding.unavailable",null,
                        raw.Revision,stateRevision);
                if(!TryScan(previewSlots,current,false,out _,out _))
                    return new(HostGameplayQuoteStatus.Blocked,"host.breeding.inventory_unavailable",null,
                        raw.Revision,stateRevision);
                // Nursery outputs are stored in the breeding batch; backpack capacity is checked on claim.
                if(state.Active.Count()>=HostBreeding.MaximumBatches)
                    return new(HostGameplayQuoteStatus.Blocked,"host.breeding.too_many_batches",null,
                        raw.Revision,stateRevision);
                if(ResolveOutputStackLimit(seedlingTemplate)<1)
                    return new(HostGameplayQuoteStatus.Blocked,"host.breeding.template_mapping",null,
                        raw.Revision,stateRevision);
                return new HostGameplayQuoteResult(HostGameplayQuoteStatus.Available,null,evaluation.Quote,
                    raw.Revision,stateRevision);
            }
            else
            {
                if(!TryBuildSource(request.SourceSlot,player.Items[request.SourceSlot],current,parent:true,
                    nursery:false,out var first,out error)||first==null)
                    return new(HostGameplayQuoteStatus.InvalidRequest,error??"host.breeding.source_changed",
                        null,raw.Revision,stateRevision);
                var material=current.Lifecycle.Find(first.MaterialId);
                if(material==null)
                    return new(HostGameplayQuoteStatus.InvalidRequest,"host.breeding.source_changed",null,
                        raw.Revision,stateRevision);
                string species=material.Record.Material.Identity.SpeciesId;
                if(request.Cross)
                {
                    if(request.SecondSlot==request.SourceSlot)
                    {
                        if(first.Quantity<2)
                            return new(HostGameplayQuoteStatus.InvalidRequest,"host.breeding.insufficient_individuals",
                                null,raw.Revision,stateRevision);
                    }
                    else
                    {
                        if(!IsUnlockedSlot(player,request.SecondSlot))
                            return new(HostGameplayQuoteStatus.InvalidRequest,"host.breeding.invalid_request",
                                null,raw.Revision,stateRevision);
                        if(!TryBuildSource(request.SecondSlot,player.Items[request.SecondSlot],current,parent:true,
                            nursery:false,out var second,out error)||second==null)
                            return new(HostGameplayQuoteStatus.InvalidRequest,error??"host.breeding.source_changed",
                                null,raw.Revision,stateRevision);
                        var secondMaterial=current.Lifecycle.Find(second.MaterialId);
                        if(secondMaterial==null||
                            secondMaterial.Record.Material.Identity.SpeciesId!=species)
                            return new(HostGameplayQuoteStatus.InvalidRequest,"host.breeding.source_changed",
                                null,raw.Revision,stateRevision);
                    }
                }
                context=CreateGameplayPolicyContext(playerId,HostGameplayOperationKind.ArtificialHybridization,
                    request.Cross?"cross":"self",species,first.MaterialId,first.Template.QualifiedItemId,
                    request.Quantity,environment);
                string? hybridizationUnlockError=EvaluateGameplayUnlockCode(context);
                if(hybridizationUnlockError!=null)
                    return new(HostGameplayQuoteStatus.Blocked,hybridizationUnlockError,null,raw.Revision,
                        stateRevision);
            }
            return EvaluatePreview(context,remainders,raw.Revision,stateRevision,null);
        }
        catch(Exception ex)
        {
            log?.Invoke($"Gameplay preview failed: {ex.GetType().Name}");
            return new(HostGameplayQuoteStatus.Unavailable,"host.gameplay_policy.unavailable");
        }
    }

    private bool TryParsePlayerId(string container,out long playerId)
    {
        playerId=0;
        const string prefix="player:";
        if(!container.StartsWith(prefix,StringComparison.Ordinal))return false;
        string text=container[prefix.Length..];
        return long.TryParse(text,NumberStyles.AllowLeadingSign,System.Globalization.CultureInfo.InvariantCulture,
            out playerId)&&playerId.ToString(System.Globalization.CultureInfo.InvariantCulture)==text;
    }

    private HostGameplayQuoteResult EvaluatePreview(HostGameplayPolicyContext context,
        HostGameplayRemainderState remainders,long coreRevision,int breedingRevision,int? availableSourceQuantity)
    {
        var evaluation=gameplayPolicies!.Evaluate(context,0,allowLegacyFallback:false,remainders);
        if(!evaluation.Success||evaluation.Quote==null)
            return new(HostGameplayQuoteStatus.Blocked,evaluation.ErrorCode??HostGameplayPolicyErrors.InvalidContext,
                null,coreRevision,breedingRevision);
        if(availableSourceQuantity is int available&&evaluation.MaterialConsumption is int needed&&
            needed>available)
            return new(HostGameplayQuoteStatus.Blocked,"host.breeding.insufficient_resources",null,
                coreRevision,breedingRevision);
        return new(HostGameplayQuoteStatus.Available,null,evaluation.Quote,coreRevision,breedingRevision);
    }

    private HostBreedingOperationResult SubmitStart(HostBreedingRequest request,HostBreedingBatchKind kind)
    {
        bool self=kind==HostBreedingBatchKind.Self;
        if(request.SourceSlot<0||request.SourceSlot>=player.Items.Count||
            request.Quantity<1||request.Quantity>HostBreeding.MaximumAttemptsPerBatch||
            string.IsNullOrWhiteSpace(request.ExpectedMaterialId)||request.ExpectedSourceQuantity<=0||
            (self&&request.SecondSlot!=-1)||(!self&&(request.SecondSlot<0||request.SecondSlot>=player.Items.Count)))
            return Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        if(!LoadCurrent(out var raw,out var current,out var state,out int stateRevision,out var error))
            return Reject(error??"host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!CheckRevisions(request,raw,stateRevision,out var failure))return failure!;
        bool sameSlot=!self&&request.SecondSlot==request.SourceSlot;
        var sources=new List<HostBreedingSourceItem>();
        if(self)
        {
            if(request.SourceSlot<0||!IsUnlockedSlot(player,request.SourceSlot))
                return Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        }
        else if(request.SecondSlot<0||!IsUnlockedSlot(player,request.SecondSlot))
        {
            return Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        }
        if(!TryBuildSource(request.SourceSlot,player.Items[request.SourceSlot],current,parent:true,
            nursery:false,out var firstSource,out error)||firstSource==null)
            return Reject(error??"host.breeding.source_changed");
        sources.Add(firstSource);
        if(!self&&!sameSlot)
        {
            if(!TryBuildSource(request.SecondSlot,player.Items[request.SecondSlot],current,parent:true,
                nursery:false,out var secondSource,out error)||secondSource==null)
                return Reject(error??"host.breeding.source_changed");
            sources.Add(secondSource);
        }
        if(sameSlot&&firstSource.Quantity<2)
            return Reject("host.breeding.insufficient_individuals");
        string species=current.Lifecycle.Find(firstSource.MaterialId)?.Record.Material.Identity.SpeciesId??string.Empty;
        if(string.IsNullOrWhiteSpace(species)||!mappings.SupportsExperimentalPlant(species))
            return Reject("host.breeding.unsupported_item");
        if(!EvaluateGameplayUnlock(HostGameplayOperationKind.ArtificialHybridization,self?"self":"cross",
            species,firstSource.MaterialId,firstSource.Template.QualifiedItemId,request.Quantity,
            out var startUnlockFailure))
            return startUnlockFailure!;
        if(!TryBuildSlots(current,state,null,out var beforeSlots,out _,out error))
            return Reject(error??"host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!TryScan(beforeSlots,current,false,out var baseline,out var observations))
            return Reject("host.breeding.inventory_unavailable",HostOperationStatus.Unavailable);
        var ids=DeriveIds(request,raw.Revision,stateRevision);
        var firstRecord=current.Lifecycle.Find(firstSource.MaterialId)?.Record
            ?? throw new InvalidOperationException("Breeding parent material unavailable.");
        GeneticRecord secondRecord=firstRecord;
        string firstIndividualId;
        string secondIndividualId;
        if(self)
        {
            firstIndividualId=firstSource.Quantity==1?firstSource.MaterialId:ids.ParentMaterialIds[0];
            secondIndividualId=firstIndividualId;
        }
        else if(sameSlot)
        {
            if(firstSource.Quantity==2)
            {
                firstIndividualId=firstSource.MaterialId;
                secondIndividualId=ids.ParentMaterialIds[0];
            }
            else
            {
                firstIndividualId=ids.ParentMaterialIds[0];
                secondIndividualId=ids.ParentMaterialIds[1];
            }
        }
        else
        {
            var secondSource=sources[1];
            secondRecord=current.Lifecycle.Find(secondSource.MaterialId)?.Record
                ?? throw new InvalidOperationException("Breeding second parent material unavailable.");
            firstIndividualId=firstSource.Quantity==1?firstSource.MaterialId:ids.ParentMaterialIds[0];
            secondIndividualId=secondSource.Quantity==1?secondSource.MaterialId:ids.ParentMaterialIds[1];
        }
        if(firstIndividualId==secondIndividualId&&!self)
            return Reject("host.breeding.insufficient_individuals");
        var firstParent=new ReproductionParent(firstIndividualId,firstRecord);
        var secondParent=new ReproductionParent(secondIndividualId,secondRecord);
        var catalog=core.Query.GetCatalog();
        string? ruleId;
        if(!string.IsNullOrWhiteSpace(request.RuleId))
        {
            var rule=catalog.ReproductionRules.FirstOrDefault(item=>item.Id==request.RuleId);
            if(rule==null||rule.SpeciesId!=species||
                rule.Mode!=(self?ReproductionMode.SelfFertilization:ReproductionMode.CrossFertilization))
                return Reject("host.breeding.rule_missing");
            var compatibility=core.Query.CheckReproduction(rule.Id,firstParent,self?firstParent:secondParent);
            if(!compatibility.Compatible)
            {
                string code=compatibility.BlockingStatus==ReproductionStatus.ParentInfertile
                    ?"host.breeding.parent_infertile":
                    compatibility.Errors.Contains(ReproductionError.ParentNotViable)
                        ?"host.breeding.parent_not_viable":"host.breeding.incompatible_parents";
                return Reject(code);
            }
            ruleId=rule.Id;
        }
        else
        {
            ruleId=HostBreedingReproduction.SelectRule(catalog,core.Query,species,
                self?ReproductionMode.SelfFertilization:ReproductionMode.CrossFertilization,
                firstParent,self?firstParent:secondParent,out _,out error);
            if(ruleId==null)return Reject(error??"host.breeding.incompatible_parents");
        }
        string randomFingerprint=HostStableIdentity.Fingerprint("breeding-production.v1",
            saveId,core.EffectiveRuleFingerprint!,ids.BatchId,ruleId,
            request.Quantity.ToString(CultureInfo.InvariantCulture),firstIndividualId,secondIndividualId);
        var random=calculationRandom.Create(saveId,"breeding",ids.BatchId,randomFingerprint);
        var attempts=HostBreedingReproduction.Compute(core.Query,ruleId,firstParent,
            self?firstParent:secondParent,request.Quantity,random);
        var normalized=request with {RuleId=ruleId};
        var planner=CreatePlanner();
        var outcome=planner.PlanStart(normalized,kind,sources,attempts,baseline,ids,NowTime(),
            Game1.stats.DaysPlayed,player.Money,CurrentEnvironment());
        return ExecuteOutcome(outcome,current,baseline,observations,state,beforeSlots,includeWorld:false);
    }

    private HostBreedingOperationResult SubmitClaim(HostBreedingRequest request)
    {
        if(string.IsNullOrWhiteSpace(request.BatchId)||request.Quantity!=1)
            return Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        if(!LoadCurrent(out var raw,out var current,out var state,out int stateRevision,out var error))
            return Reject(error??"host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!CheckRevisions(request,raw,stateRevision,out var failure))return failure!;
        var batch=state.Find(request.BatchId);
        string? batchVariant=batch?.Kind==HostBreedingBatchKind.Self?"self":
            batch?.Kind==HostBreedingBatchKind.Cross?"cross":
            batch?.Kind==HostBreedingBatchKind.Nursery?"nursery":null;
        if(!EvaluateGameplayUnlock(HostGameplayOperationKind.BatchClaim,batchVariant,batch?.SpeciesId,
            null,null,1,out var claimUnlockFailure))
            return claimUnlockFailure!;
        if(!TryBuildSlots(current,state,null,out var beforeSlots,out _,out error))
            return Reject(error??"host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!TryScan(beforeSlots,current,false,out var baseline,out var observations))
            return Reject("host.breeding.inventory_unavailable",HostOperationStatus.Unavailable);
        var ids=DeriveIds(request,raw.Revision,stateRevision);
        var planner=CreatePlanner();
        var outcome=planner.PlanClaim(request,BuildOutputTargets(current),baseline,ids,NowTime(),
            Game1.stats.DaysPlayed);
        return ExecuteOutcome(outcome,current,baseline,observations,state,beforeSlots,includeWorld:false);
    }

    private HostBreedingOperationResult SubmitUproot(HostBreedingRequest request)
    {
        if(string.IsNullOrWhiteSpace(request.LocationName)||request.TileX<0||request.TileY<0||
            string.IsNullOrWhiteSpace(request.ExpectedMaterialId))
            return Reject("host.breeding.invalid_request",HostOperationStatus.InvalidRequest);
        if(!LoadCurrent(out var raw,out var current,out var state,out int stateRevision,out var error))
            return Reject(error??"host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!CheckRevisions(request,raw,stateRevision,out var failure))return failure!;
        var location=HostPlantSite.FindUniqueLoaded(request.LocationName);
        if(location==null||!ReferenceEquals(location,Game1.currentLocation)||
            !ReferenceEquals(player.currentLocation,location)||
            !HostPlantSite.TryGetDirt(location,request.TileX,request.TileY,request.Pot,out var dirt)||
            dirt==null||!HostPlantSite.Matches(location,new Vector2(request.TileX,request.TileY),dirt,request.Pot)||
            dirt.crop is not Crop crop)
            return Reject("host.breeding.crop_unavailable");
        if(Math.Abs(request.TileX-(int)player.Tile.X)>1||Math.Abs(request.TileY-(int)player.Tile.Y)>1)
            return Reject("host.breeding.too_far");
        if(dirt.modData.ContainsKey(HarvestCropMutationMarkerCodec.RemovalKey)||
            crop.modData.ContainsKey(HarvestCropMutationMarkerCodec.Key)||
            crop.modData.ContainsKey(SmapiMaturityCycleStateCodec.Key))
            return Reject("host.breeding.crop_busy");
        if(crop.phaseDays.Count==0||!HostPlantSite.IsLoaded(location)||
            (!request.Pot&&!ReferenceEquals(dirt.Location,location))||crop.forageCrop.Value||
            crop.isWildSeedCrop()||crop.IsErrorCrop()||crop.dead.Value)
            return Reject("host.breeding.crop_unsupported");
        string seedId=crop.netSeedIndex.Value;
        string? species=mappings.PlantSpecies(seedId);
        if(string.IsNullOrWhiteSpace(species)||!mappings.SupportsExperimentalPlant(species))
            return Reject("host.breeding.unsupported_species");
        if(!crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var rawBinding)||
            string.IsNullOrWhiteSpace(rawBinding))
            return Reject("host.breeding.crop_unavailable");
        var resolved=PlantBinding.Resolve(rawBinding,saveId,"stardew",seedId,core.Bindings,
            current.Lifecycle.Find);
        if(resolved.Status!=PlantBindingStatus.Resolved||resolved.Binding?.Material==null||
            resolved.Binding.Material.Record.Material.Identity.SpeciesId!=species)
            return Reject("host.breeding.crop_unavailable");
        if(!EvaluateGameplayUnlock(HostGameplayOperationKind.UprootPlant,request.Pot?"pot":"field",species,
            resolved.Binding.Material.Record.MaterialId,seedId,1,out var uprootUnlockFailure))
            return uprootUnlockFailure!;
        int actualGrowthDays=HostBreedingGrowthRules.GrowthDays(crop.phaseDays,crop.currentPhase.Value,
            crop.dayOfCurrentPhase.Value,crop.fullyGrown.Value);
        if(!HostBreedingGrowthRules.CanUproot(crop.currentPhase.Value,crop.phaseDays.Count,
            crop.fullyGrown.Value,crop.dead.Value,crop.forageCrop.Value,crop.isWildSeedCrop(),
            crop.IsErrorCrop(),actualGrowthDays))
            return Reject(actualGrowthDays<HostBreedingGrowthRules.MinimumUprootGrowthDays
                ?"host.breeding.growth_too_early":"host.breeding.crop_unsupported");
        if(current.Pollination?.Export().Pending.Any(item=>item!=null&&item.RecipientId==resolved.Binding.Material.Record.MaterialId)==true)
            return Reject("host.breeding.crop_pollinated");
        string? seedlingItem=mappings.SeedlingItemId(species);
        if(seedlingItem==null)return Reject("host.breeding.unsupported_species");
        int reductionDays=Math.Clamp(request.TransplantReductionDays,0,HostBreeding.MaximumTransplantReductionDays);
        var modData=new List<KeyValuePair<string,string>>
        {
            new(HostBreeding.TransplantDaysKey,reductionDays.ToString(CultureInfo.InvariantCulture))
        };
        if(crop.modData.TryGetValue(HostBreeding.TransplantUsedKey,out var used)&&used=="1")
            modData.Add(new KeyValuePair<string,string>(HostBreeding.TransplantUsedKey,"1"));
        var outputTemplate=new HostGeneBankTemplate(seedlingItem,0,null,modData);
        if(!outputTemplate.Valid())return Reject("host.breeding.template_mapping");
        var outputTargets=BuildOutputTargets(current);
        HostBreedingEmptySlot? target=null;
        foreach(var candidate in outputTargets)
        {
            if(!candidate.Merge||candidate.View==null||candidate.MaterialId==null)continue;
            if(!HostStackContract.TemplateStackCompatible(outputTemplate,candidate.View,true))continue;
            var candidateRecord=current.Lifecycle.Find(candidate.MaterialId);
            if(candidateRecord?.State!="core.active"||candidateRecord.Quantity!=candidate.Quantity)continue;
            var mergeCheck=core.Merge.Prepare(resolved.Binding.Material.Record,candidateRecord.Record,
                StardewGenetics.Core.Materials.MergePolicy.SameGenotype,"uproot-select-check");
            if(!mergeCheck.Allowed)continue;
            target=candidate;
            break;
        }
        target??=outputTargets.FirstOrDefault(candidate=>!candidate.Merge);
        if(target==null)return Reject("host.breeding.no_space");
        int targetSlot=target.SlotIndex;
        var proof=new HostBreedingUprootProof(player,location,new Vector2(request.TileX,request.TileY),
            dirt,crop,saveId,resolved.Binding.Material.Record.MaterialId!,species,seedId,rawBinding,
            targetSlot,outputTemplate,target.Merge,target.Merge?target.MaterialId:null,
            target.Merge?target.Quantity:0,target.Merge?target.PhysicalFingerprint:null,
            target.Merge?target.BindingRaw:null);
        if(!TryBuildSlots(current,state,null,out var beforeSlots,out _,out error))
            return Reject(error??"host.breeding.unavailable",HostOperationStatus.Unavailable);
        if(!TryScan(beforeSlots,current,true,out var baseline,out var observations))
            return Reject("host.breeding.inventory_unavailable",HostOperationStatus.Unavailable);
        var cropAddress=HostPlantSite.Address(location,new Vector2(request.TileX,request.TileY),dirt);
        var ids=DeriveIds(request,raw.Revision,stateRevision);
        var planner=CreatePlanner();
        var outcome=planner.PlanUproot(request,cropAddress,resolved.Binding.Material.Record.MaterialId!,
            species,seedId,target,outputTemplate,baseline,ids,NowTime());
        return ExecuteOutcome(outcome,current,baseline,observations,state,beforeSlots,
            (context,plan,afterSlots)=>HostBreedingUprootAdapterFactory.Create(context,proof,state,mappings,
                beforeSlots,afterSlots));
    }
}
