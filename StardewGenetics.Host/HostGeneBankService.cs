using System.Globalization;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>
/// 宿主种质资源库运行时服务：读取权威扩展记录、构建受限请求、经既有联合事务执行器提交，
/// 并在提交后核对 Core、扩展记录与物理/虚拟联合库存一致；不创建独立遗传库存副本。
/// </summary>
internal sealed class HostGeneBankService
{
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointRecoveryJournal journal;
    private readonly HostJointTransactionExecutor executor;
    private readonly byte[] secret;
    private readonly Farmer player;
    private readonly string saveId;
    private readonly string playerContainer;
    private readonly Dictionary<string,int> maximumStackCache=new(StringComparer.Ordinal);
    private readonly Dictionary<string,string> displayNameCache=new(StringComparer.Ordinal);
    private bool blocked;

    internal HostGeneBankService(GeneticsCore core,HostSaveSession session,HostJointRecoveryJournal journal,
        HostJointTransactionExecutor executor,byte[] secret,Farmer player)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.journal=journal??throw new ArgumentNullException(nameof(journal));
        this.executor=executor??throw new ArgumentNullException(nameof(executor));
        this.secret=secret??throw new ArgumentNullException(nameof(secret));
        this.player=player??throw new ArgumentNullException(nameof(player));
        saveId=session.Store.Read().SaveId;
        playerContainer="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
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

    private int MaximumStack(HostGeneBankTemplate template)
    {
        string key=template.Fingerprint();
        if(maximumStackCache.TryGetValue(key,out int cached))return cached;
        int maximum=999;
        try
        {
            var item=ItemRegistry.Create(template.QualifiedItemId,1,template.Quality);
            if(item!=null&&item.maximumStackSize()>0)maximum=item.maximumStackSize();
        }
        catch(Exception)
        {
        }
        maximumStackCache[key]=maximum;
        return maximum;
    }

    internal static HostGeneBankTemplate ExtractTemplate(Item item)
    {
        int quality=item is StardewValley.Object obj?obj.Quality:0;
        HostGeneBankColor? color=item is ColoredObject colored?
            new HostGeneBankColor(colored.color.Value.R,colored.color.Value.G,colored.color.Value.B,
                colored.color.Value.A):null;
        var modData=item.modData.Pairs
            .Where(pair=>pair.Key!=SmapiMaterialBinding.Key&&pair.Key!=SmapiInheritanceCarrierBinding.Key)
            .Select(pair=>new KeyValuePair<string,string>(pair.Key,pair.Value));
        return new HostGeneBankTemplate(item.QualifiedItemId,quality,color,modData);
    }

    /// <summary>读取当前存档权威种质库快照；损坏或非法记录拒绝并向调用方返回明确状态。</summary>
    internal HostGeneBankSnapshot GetSnapshot()
    {
        if(blocked||!Context.IsMainPlayer||!ReferenceEquals(Game1.player,player))
            return new(HostGeneBankReadStatus.Unauthorized,"host.main_player_required");
        if(!session.SessionReadable)
            return new(HostGeneBankReadStatus.Unavailable,"host.save.unavailable");
        try
        {
            var raw=session.Store.Read();
            var state=Restore(raw);
            if(state==null)return new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable",raw.Revision,0);
            if(!HostGeneBankStateCodec.TryReadExtension(state,out var bank,out int revision,out var error)||bank==null)
                return new(HostGeneBankReadStatus.Corrupt,error??"host.bank.payload_invalid",raw.Revision,0);
            if(!HostGeneBankInvariant.Validate(bank,state,core.Bindings,out error,core.InheritanceDefinitions))
                return new(HostGeneBankReadStatus.Corrupt,error??"host.bank.invariant_failed",raw.Revision,revision);
            return HostGeneBankSnapshotBuilder.Build(raw.Revision,bank,revision,saveId,state,core.Bindings,
                ResolveDisplayName,core.InheritanceDefinitions);
        }
        catch(Exception)
        {
            return new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable");
        }
    }

    /// <summary>B6.3 按可见性档位只读查询种质库已装载载体；不修改实体、Core 或存储。</summary>
    internal HostGeneBankCarrierQueryResult QueryCarriers(HostGeneBankCarrierFilter? filter)
    {
        if(blocked||!Context.IsMainPlayer||!ReferenceEquals(Game1.player,player))
            return new(HostGeneBankReadStatus.Unauthorized,"host.main_player_required");
        if(!session.SessionReadable)
            return new(HostGeneBankReadStatus.Unavailable,"host.save.unavailable");
        try
        {
            var raw=session.Store.Read();
            var state=Restore(raw);
            if(state==null)return new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable",raw.Revision,0);
            if(!HostGeneBankStateCodec.TryReadExtension(state,out var bank,out int revision,out var error)||bank==null)
                return new(HostGeneBankReadStatus.Corrupt,error??"host.bank.payload_invalid",raw.Revision,0);
            if(!HostGeneBankInvariant.Validate(bank,state,core.Bindings,out error,core.InheritanceDefinitions))
                return new(HostGeneBankReadStatus.Corrupt,error??"host.bank.invariant_failed",raw.Revision,revision);
            var entries=HostGeneBankCarrierQuery.Build(bank,state,filter,out error);
            if(entries==null)
            {
                var status=error is "host.bank.invalid_request" or "host.bank.filter_restricted"
                    ?HostGeneBankReadStatus.InvalidRequest:HostGeneBankReadStatus.Corrupt;
                return new(status,error??"host.bank.payload_invalid",raw.Revision,revision);
            }
            return new(HostGeneBankReadStatus.Available,null,raw.Revision,revision,entries);
        }
        catch(Exception)
        {
            return new(HostGeneBankReadStatus.Unavailable,"host.bank.unavailable");
        }
    }

    private static string Part(string? value)=>string.IsNullOrWhiteSpace(value)?"-":value;

    private HostGeneBankIds CreateIds(HostGeneBankRequest request,long coreRevision,long bankRevision)
    {
        string seed=HostStableIdentity.Derive(secret,"gene-bank-transaction",saveId,
            coreRevision.ToString(CultureInfo.InvariantCulture),bankRevision.ToString(CultureInfo.InvariantCulture),
            request.RequestId,request.Action.ToString(),request.SourceSlot.ToString(CultureInfo.InvariantCulture),
            Part(request.RecordId),Part(request.TargetRecordId),request.TargetSlot.ToString(CultureInfo.InvariantCulture),
            request.Quantity.ToString(CultureInfo.InvariantCulture),
            request.ExpectedQuantity.ToString(CultureInfo.InvariantCulture),Part(request.ExpectedMaterialId),
            request.ProtectionValue.HasValue?request.ProtectionValue.Value?"1":"0":"-",
            request.ManualOperation?"1":"0");
        string prefix=request.Action==HostGeneBankAction.SetProtection
            ?"core.gene_bank.protection:"
            :"core.gene_bank."+request.Action.ToString().ToLowerInvariant()+":";
        var events=new string[5];
        for(int i=0;i<events.Length;i++)
            events[i]=HostStableIdentity.Derive(secret,"gene-bank-event",seed,i.ToString(CultureInfo.InvariantCulture));
        return new HostGeneBankIds(prefix+seed,HostStableIdentity.Derive(secret,"gene-bank-operation",seed),
            events[0],events[1],events[2],events[3],events[4],
            HostStableIdentity.Derive(secret,"gene-bank-material",seed),
            HostStableIdentity.Derive(secret,"gene-bank-family",seed));
    }

    private InventoryAddress PlayerSlotAddress(int index)=>
        new(HostGeneBank.AdapterId,playerContainer,index.ToString(CultureInfo.InvariantCulture));

    private bool TryBuildSource(Item item,InventoryAddress address,int slot,CoreSaveState state,
        out HostGeneBankSourceSlot? source)
    {
        source=null;
        if(!SmapiGeneticItemFactory.SupportsBatchItem(item))return false;
        bool hasMaterial=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)&&
            !string.IsNullOrWhiteSpace(raw);
        bool hasCarrier=item.modData.TryGetValue(SmapiInheritanceCarrierBinding.Key,out var carrierRaw)&&
            !string.IsNullOrWhiteSpace(carrierRaw);
        if(hasMaterial==hasCarrier)return false; // 空白承载物/普通物品无绑定不得入库；双绑定拒绝
        var template=ExtractTemplate(item);
        if(!template.Valid())return false;
        int maximum=item.maximumStackSize();
        if(item.Stack<=0||item.Stack>maximum)return false;
        if(hasCarrier)
        {
            if(!HostGeneBankSourceRules.IsCarrierBindingPresent(hasMaterial?raw:null,carrierRaw)||
                !HostGeneBankSourceRules.TryResolveCarrierSource(carrierRaw,item.QualifiedItemId,item.Stack,
                    template,saveId,state.Lifecycle.FindCarrier,core.InheritanceDefinitions,out var carrierId)||
                string.IsNullOrWhiteSpace(carrierId))return false;
            source=new HostGeneBankSourceSlot(address,slot,carrierId,item.Stack,template,maximum,
                template.Fingerprint(),string.Empty)
            {
                IsCarrier=true,
                CarrierBindingRaw=carrierRaw
            };
            return true;
        }
        var resolved=SmapiMaterialBinding.Resolve(item,saveId,state.Lifecycle.Find);
        if(resolved.Status!=MaterialBindingStatus.Resolved||resolved.Material==null||
            resolved.Material.State!="core.active"||
            string.IsNullOrWhiteSpace(resolved.Material.Record.MaterialId))
            return false;
        var kind=resolved.Material.Record.Material.Kind;
        var mapping=HostGeneBank.FindItemMapping(core.Bindings,item.QualifiedItemId,kind);
        if(kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete)||mapping==null||
            !string.Equals(mapping.SpeciesId,resolved.Material.Record.Material.Identity.SpeciesId,
                StringComparison.Ordinal))return false;
        source=new HostGeneBankSourceSlot(address,slot,resolved.Material.Record.MaterialId,item.Stack,
            template,maximum,template.Fingerprint(),raw!);
        return true;
    }

    private HostGeneBankTargetSlot? BuildOccupiedTarget(int slot,Item item,CoreSaveState state,
        IReadOnlyDictionary<InventoryAddress,ObservedInventorySlot> observations)
    {
        var address=PlayerSlotAddress(slot);
        if(!observations.TryGetValue(address,out var observed)||
            observed.Quantity!=item.Stack||string.IsNullOrWhiteSpace(observed.PhysicalFingerprint)||
            !SmapiGeneticItemFactory.SupportsBatchItem(item))return null;
        var template=ExtractTemplate(item);
        if(!template.Valid())return null;
        int maximum=item.maximumStackSize();
        if(maximum<=0)return null;
        bool hasCarrier=item.modData.TryGetValue(SmapiInheritanceCarrierBinding.Key,out var carrierRaw)&&
            !string.IsNullOrWhiteSpace(carrierRaw);
        if(hasCarrier)
        {
            if(observed.InheritanceCarrierBinding!=carrierRaw||core.InheritanceDefinitions==null)
                return null;
            var resolvedCarrier=InheritanceCarrierBindingCodec.Resolve(carrierRaw,saveId,item.Stack,
                state.Lifecycle.FindCarrier,item.QualifiedItemId);
            if(resolvedCarrier.Status!=InheritanceCarrierBindingStatus.Resolved||
                resolvedCarrier.Carrier?.Carrier?.Payload==null||
                resolvedCarrier.Carrier.State!="core.active"||
                string.IsNullOrWhiteSpace(resolvedCarrier.Carrier.Carrier.MaterialId)||
                InheritanceCarrierValidation.Validate(resolvedCarrier.Carrier.Carrier,
                    core.InheritanceDefinitions).Count!=0)
                return null;
            return new HostGeneBankTargetSlot(address,slot,false,resolvedCarrier.Carrier.Carrier.MaterialId,
                item.Stack,template,maximum,observed.PhysicalFingerprint,string.Empty)
            {
                IsCarrier=true,
                CarrierBindingRaw=carrierRaw
            };
        }
        if(!item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||string.IsNullOrWhiteSpace(raw)||
            observed.Binding!=raw)return null;
        var resolved=SmapiMaterialBinding.Resolve(item,saveId,state.Lifecycle.Find);
        if(resolved.Status!=MaterialBindingStatus.Resolved||resolved.Material==null||
            resolved.Material.State!="core.active"||
            string.IsNullOrWhiteSpace(resolved.Material.Record.MaterialId))return null;
        var kind=resolved.Material.Record.Material.Kind;
        var mapping=HostGeneBank.FindItemMapping(core.Bindings,item.QualifiedItemId,kind);
        if(kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete)||mapping==null||
            !string.Equals(mapping.SpeciesId,resolved.Material.Record.Material.Identity.SpeciesId,
                StringComparison.Ordinal))return null;
        return new HostGeneBankTargetSlot(address,slot,false,resolved.Material.Record.MaterialId,item.Stack,
            template,maximum,observed.PhysicalFingerprint,raw);
    }

    private IReadOnlyList<HostGeneBankTargetSlot> BuildWithdrawTargets(CoreSaveState state,
        IReadOnlyList<ObservedInventorySlot> observations)
    {
        var byAddress=observations.Where(slot=>slot.Address.AdapterId==HostGeneBank.AdapterId&&
                slot.Address.ContainerId==playerContainer)
            .GroupBy(slot=>slot.Address).ToDictionary(group=>group.Key,group=>group.First());
        var targets=new List<HostGeneBankTargetSlot>(player.Items.Count);
        for(int slot=0;slot<player.Items.Count;slot++)
        {
            var item=player.Items[slot];
            if(item==null)
            {
                targets.Add(new HostGeneBankTargetSlot(PlayerSlotAddress(slot),slot,true,null,0,null,0,null,null));
                continue;
            }
            var occupied=BuildOccupiedTarget(slot,item,state,byAddress);
            if(occupied!=null)targets.Add(occupied);
        }
        return targets.AsReadOnly();
    }

    private bool TryVerifyPostCommit(HostGeneBankPlanOutcome outcome)
    {
        var raw=session.Store.Read();
        if(raw.Revision!=outcome.AfterCoreRevision)return false;
        var state=Restore(raw);
        if(state==null||outcome.AfterBank==null)return false;
        if(!HostGeneBankStateCodec.TryReadExtension(state,out var bank,out int revision,out _)||bank==null||
            revision!=outcome.AfterBankRevision||
            HostGeneBankStateCodec.Encode(bank)!=HostGeneBankStateCodec.Encode(outcome.AfterBank)||
            !HostGeneBankInvariant.Validate(bank,state,core.Bindings,out _,core.InheritanceDefinitions))return false;
        if(outcome.CoreOnly||outcome.Projected==null)return true;
        var bankSlots=HostGeneBankObservation.Build(saveId,bank,core.Bindings,state.Lifecycle.Find);
        var scan=SmapiJointInventoryScanner.ScanPlayerInventory(player,saveId,outcome.Projected.Revision,core.Bindings,
            state.Lifecycle.Find,out _,bankSlots,state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
        return scan.Snapshot!=null&&scan.Snapshot.Slots.ToHashSet().SetEquals(outcome.Projected.Slots);
    }

    /// <summary>通过正式受限请求提交种质库操作；重新校验真实库存、材料绑定、修订与确认范围。</summary>
    internal HostGeneBankOperationResult Submit(HostGeneBankRequest? request)
    {
        if(blocked||!Context.IsMainPlayer||!ReferenceEquals(Game1.player,player))
            return new(HostOperationStatus.Unauthorized,"host.main_player_required");
        if(request==null||string.IsNullOrWhiteSpace(request.RequestId)||
            !Enum.IsDefined(typeof(HostGeneBankAction),request.Action))
            return new(HostOperationStatus.InvalidRequest,"host.request.invalid");
        if(!session.CanBeginTransaction)
            return new(HostOperationStatus.Unavailable,"host.transaction_gate_closed");
        try
        {
            var raw=session.Store.Read();
            var state=Restore(raw);
            if(state==null)return new(HostOperationStatus.Unavailable,"host.bank.unavailable");
            if(!HostGeneBankStateCodec.TryReadExtension(state,out var bank,out int bankRevision,out var error)||
                bank==null)
                return new(HostOperationStatus.Unavailable,error??"host.bank.payload_invalid");
            if(!HostGeneBankInvariant.Validate(bank,state,core.Bindings,out error,core.InheritanceDefinitions))
                return new(HostOperationStatus.Unavailable,error??"host.bank.invariant_failed");
            var time=new GeneticTime("stardew:"+saveId,
                checked(Game1.stats.DaysPlayed*10000L+Game1.timeOfDay));
            var ids=CreateIds(request,raw.Revision,bankRevision);
            var planner=new HostGeneBankPlanner(session.Store,Restore,core.Bindings,core.Merge,
                core.EffectiveRuleFingerprint!,saveId,playerContainer,MaximumStack,core.InheritanceDefinitions);
            GeneticInventorySnapshot? baseline=null;
            IReadOnlyList<ObservedInventorySlot>? observations=null;
            HostGeneBankPlanOutcome outcome;
            if(request.Action==HostGeneBankAction.SetProtection)
            {
                outcome=planner.PlanSetProtection(request,ids);
            }
            else
            {
                var bankSlots=HostGeneBankObservation.Build(saveId,bank,core.Bindings,state.Lifecycle.Find);
                var scan=SmapiJointInventoryScanner.ScanPlayerInventory(player,saveId,0,core.Bindings,state.Lifecycle.Find,
                    out var observed,bankSlots,state.Lifecycle.FindCarrier,core.InheritanceDefinitions);
                if(scan.Snapshot==null)
                    return new(HostOperationStatus.Unavailable,"host.bank.inventory_unavailable");
                baseline=scan.Snapshot;
                observations=observed;
                switch(request.Action)
                {
                    case HostGeneBankAction.DepositInventory:
                    {
                        if(request.SourceSlot<0||request.SourceSlot>=player.Items.Count)
                            outcome=HostGeneBankPlanOutcome.Reject("host.bank.source_changed");
                        else
                        {
                            var item=player.Items[request.SourceSlot];
                            var address=PlayerSlotAddress(request.SourceSlot);
                            outcome=item!=null&&TryBuildSource(item,address,request.SourceSlot,state,out var source)&&
                                source!=null
                                ?planner.PlanDeposit(request,source,baseline,ids,time)
                                :HostGeneBankPlanOutcome.Reject("host.bank.unsupported_item");
                        }
                        break;
                    }
                    case HostGeneBankAction.WithdrawToInventory:
                    {
                        var targets=BuildWithdrawTargets(state,observations);
                        outcome=planner.PlanWithdraw(request,targets,baseline,ids,time);
                        break;
                    }
                    case HostGeneBankAction.MergeRecords:
                        outcome=planner.PlanMergeRecords(request,baseline,ids,time);
                        break;
                    default:
                        outcome=HostGeneBankPlanOutcome.Reject("host.bank.invalid_request",
                            HostOperationStatus.InvalidRequest);
                        break;
                }
            }
            switch(outcome.Status)
            {
                case HostGeneBankPlanStatus.ConfirmationRequired:
                    return new(HostOperationStatus.ConfirmationRequired,outcome.ErrorCode,
                        outcome.AffectedRecordIds,outcome.Confirmations,outcome.ConfirmationToken,outcome.TargetSlot);
                case HostGeneBankPlanStatus.NoChange:
                    return new(HostOperationStatus.Completed,null,outcome.AffectedRecordIds);
                case HostGeneBankPlanStatus.Rejected:
                    return new(outcome.OperationStatus,outcome.ErrorCode);
            }
            if(outcome.Core==null)return new(HostOperationStatus.Rejected,"host.bank.transaction_rejected");
            if(outcome.CoreOnly&&outcome.CommitCoreOnly)
            {
                var coreStatus=executor.ExecuteCoreOnly(outcome.Core);
                if(coreStatus==JointCommitStatus.Committed)
                {
                    if(!TryVerifyPostCommit(outcome))
                    {
                        session.BlockTransactions();
                        return new(HostOperationStatus.RecoveryRequired,"host.bank.post_commit_mismatch");
                    }
                    return new(HostOperationStatus.Completed,null,outcome.AffectedRecordIds);
                }
                if(coreStatus==JointCommitStatus.RecoveryRequired)
                {
                    session.BlockTransactions();
                    return new(HostOperationStatus.RecoveryRequired,"host.transaction.recovery_required");
                }
                return new(HostOperationStatus.Rejected,"host.bank.transaction_rejected");
            }
            if(outcome.Inventory==null||outcome.AfterBank==null||outcome.Projected==null||
                baseline==null||observations==null)
                return new(HostOperationStatus.Rejected,"host.bank.plan_invalid");
            var bankSlotsBefore=HostGeneBankObservation.Build(saveId,bank,core.Bindings,state.Lifecycle.Find);
            var guard=PhysicalInventoryGuard.ForPlan(baseline,outcome.Inventory,observations);
            if(guard==null)return new(HostOperationStatus.Rejected,"host.bank.plan_invalid");
            var afterBank=outcome.AfterBank;
            var outputTemplate=outcome.OutputTemplate;
            var status=executor.Execute(player,outcome.Core,baseline,outcome.Inventory,guard,_=>null,_=>true,
                context=>new HostGeneBankRuntimeAdapter(context,bank,afterBank,bankSlotsBefore,outputTemplate));
            if(status==JointCommitStatus.Committed)
            {
                if(!TryVerifyPostCommit(outcome))
                {
                    session.BlockTransactions();
                    return new(HostOperationStatus.RecoveryRequired,"host.bank.post_commit_mismatch");
                }
                return new(HostOperationStatus.Completed,null,outcome.AffectedRecordIds,TargetSlot:outcome.TargetSlot);
            }
            if(status==JointCommitStatus.RecoveryRequired)
            {
                session.BlockTransactions();
                return new(HostOperationStatus.RecoveryRequired,"host.transaction.recovery_required");
            }
            return new(HostOperationStatus.Rejected,"host.bank.transaction_rejected");
        }
        catch(Exception)
        {
            session.BlockTransactions();
            return new(HostOperationStatus.RecoveryRequired,"host.operation.failed");
        }
    }
}

/// <summary>种质库联合库存适配器：物理写入仅作用于玩家背包槽，权威扩展记录随 Core 候选提交。</summary>
internal sealed class HostGeneBankRuntimeAdapter : IRecoverableGeneticInventoryAdapter
{
    private readonly HostJointInventoryAdapter joint;

    internal HostGeneBankRuntimeAdapter(HostJointInventoryContext context,HostGeneBankState beforeBank,
        HostGeneBankState afterBank,IReadOnlyList<ObservedInventorySlot> beforeSlots,
        HostGeneBankTemplate? outputTemplate)
    {
        if(context==null)throw new ArgumentNullException(nameof(context));
        if(!GeneticInventoryValidation.TryProject(context.Baseline,context.Plan,out var projected)||projected==null)
            throw new ArgumentException("Invalid gene bank joint inventory plan.");
        var player=context.Player;
        var saveId=context.SaveId;
        var bindings=context.Bindings;
        var baseline=context.Baseline;
        var expected=context.Plan;
        var guard=context.Guard;
        var afterSlots=HostGeneBankObservation.Build(saveId,afterBank,bindings,context.Candidate);
        var container="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        bool physicalApplied=false;
        IReadOnlyList<PlayerSlotWrite>? writes=null;

        GeneticInventorySnapshot ReadPhysical()
        {
            if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
                !ReferenceEquals(Game1.player,player))
                throw new InvalidOperationException("Gene bank inventory session unavailable.");
            var revision=physicalApplied?projected.Revision:baseline.Revision;
            var find=physicalApplied?context.Candidate:context.Current;
            var slots=physicalApplied?afterSlots:beforeSlots;
            var scan=SmapiJointInventoryScanner.ScanPlayerInventory(player,saveId,revision,bindings,find,out _,slots,
                physicalApplied?context.CandidateCarrier:context.CurrentCarrier,context.Inheritance);
            return scan.Snapshot??throw new InvalidOperationException("Invalid gene bank physical inventory.");
        }

        bool VerifyAfter()
        {
            var revision=projected.Revision;
            var scan=SmapiJointInventoryScanner.ScanPlayerInventory(player,saveId,revision,bindings,context.Candidate,out _,afterSlots,
                context.CandidateCarrier,context.Inheritance);
            return scan.Snapshot!=null&&scan.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots);
        }

        HostGeneBankPhysicalSlotState? ReadSlotState(int slotIndex)
        {
            if(slotIndex<0||slotIndex>=player.Items.Count)return null;
            bool available=Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
                ReferenceEquals(Game1.player,player);
            if(!available)return null;
            var item=player.Items[slotIndex];
            if(item==null)
                return new HostGeneBankPhysicalSlotState(slotIndex,true,false,null,0,0,null,null,null,false,null);
            return new HostGeneBankPhysicalSlotState(slotIndex,true,true,item.QualifiedItemId,item.Stack,
                item.maximumStackSize(),HostGeneBankService.ExtractTemplate(item),
                item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)?raw:null,
                SmapiItemFingerprint.Compute(item),SmapiGeneticItemFactory.SupportsBatchItem(item),
                item.modData.TryGetValue(SmapiInheritanceCarrierBinding.Key,out var carrierRaw)?carrierRaw:null);
        }

        IReadOnlyList<PlayerSlotWrite>? PrepareWrites(GeneticInventoryPlan plan)
        {
            var scan=SmapiJointInventoryScanner.ScanPlayerInventory(player,saveId,baseline.Revision,bindings,context.Current,
                out var observations,beforeSlots,context.CurrentCarrier,context.Inheritance);
            if(scan.Snapshot==null||scan.Snapshot.Slots.Count!=baseline.Slots.Count||
                !scan.Snapshot.Slots.ToHashSet().SetEquals(baseline.Slots))return null;
            var expectedGuard=PhysicalInventoryGuard.ForPlan(baseline,plan,observations);
            if(expectedGuard==null||guard.Revision!=expectedGuard.Revision||
                !guard.Requirements.ToHashSet().SetEquals(expectedGuard.Requirements))return null;
            var covered=observations.Select(slot=>slot.Address.ContainerId)
                .Append(container).Append(HostGeneBank.BankContainerId)
                .Concat(plan.Changes.Where(change=>change.Address!=null)
                    .Select(change=>change.Address.ContainerId))
                .Distinct(StringComparer.Ordinal).ToArray();
            if(!guard.Matches(baseline.Revision,observations,covered,baseline.AdapterId))return null;
            var specs=HostGeneBankSlotWriteRules.Prepare(baseline,plan,observations,container,
                player.Items.Count,ReadSlotState,bindings,context.Candidate,saveId,outputTemplate,
                context.CandidateCarrier,context.Inheritance);
            if(specs==null)return null;
            var list=new List<PlayerSlotWrite>();
            foreach(var spec in specs)
            {
                var physical=SmapiPhysicalItemSlot.Player(player,spec.SlotIndex,
                    ()=>ReferenceEquals(player,Game1.player));
                if(!physical.Available())return null;
                var old=physical.Read();
                switch(spec.Kind)
                {
                    case HostGeneBankSlotWriteKind.CreateOutput:
                        if(old!=null||spec.OutputTemplate==null||
                            string.IsNullOrWhiteSpace(spec.AfterMaterialId))return null;
                        var replacement=spec.IsCarrier
                            ?SmapiGeneticItemFactory.CreateCarrierFromTemplate(spec.OutputTemplate,saveId,
                                spec.AfterMaterialId,spec.AfterQuantity,context.CandidateCarrier,
                                context.Inheritance)
                            :SmapiGeneticItemFactory.CreateFromTemplate(spec.OutputTemplate,saveId,
                                new GeneticInventorySlot(spec.Address,spec.AfterMaterialId,spec.AfterQuantity),
                                bindings,context.Candidate,
                                spec.IsGamete?GeneticMaterialKind.Gamete:GeneticMaterialKind.Individual);
                        if(replacement==null||replacement.Stack!=spec.AfterQuantity||
                            !string.Equals(replacement.QualifiedItemId,spec.OutputTemplate.QualifiedItemId,
                                StringComparison.Ordinal))return null;
                        list.Add(new PlayerSlotWrite(spec.Address,null,null,0,replacement));
                        break;
                    case HostGeneBankSlotWriteKind.Remove:
                        if(old==null||string.IsNullOrWhiteSpace(spec.ExpectedFingerprint)||
                            old.Stack!=spec.ExpectedQuantity||
                            !string.Equals(old.QualifiedItemId,spec.ExpectedItemId,StringComparison.Ordinal)||
                            SmapiItemFingerprint.Compute(old)!=spec.ExpectedFingerprint)return null;
                        if(spec.IsCarrier)
                        {
                            if(string.IsNullOrWhiteSpace(spec.BeforeCarrierBinding)||
                                !old.modData.TryGetValue(SmapiInheritanceCarrierBinding.Key,out var oldCarrier)||
                                !string.Equals(oldCarrier,spec.BeforeCarrierBinding,StringComparison.Ordinal)||
                                old.modData.ContainsKey(SmapiMaterialBinding.Key))return null;
                        }
                        else if(!old.modData.TryGetValue(SmapiMaterialBinding.Key,out var oldMaterial)||
                            old.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
                            !string.Equals(oldMaterial,spec.BeforeBinding,StringComparison.Ordinal))return null;
                        list.Add(new PlayerSlotWrite(spec.Address,old,spec.ExpectedFingerprint,
                            spec.ExpectedQuantity,null));
                        break;
                    case HostGeneBankSlotWriteKind.ReduceQuantity:
                    case HostGeneBankSlotWriteKind.MergeIntoStack:
                        string? beforeBinding=spec.IsCarrier?spec.BeforeCarrierBinding:spec.BeforeBinding;
                        string? afterBinding=spec.IsCarrier?spec.AfterCarrierBinding:spec.AfterBinding;
                        string bindingKey=spec.IsCarrier?SmapiInheritanceCarrierBinding.Key:SmapiMaterialBinding.Key;
                        string otherKey=spec.IsCarrier?SmapiMaterialBinding.Key:SmapiInheritanceCarrierBinding.Key;
                        if(old==null||string.IsNullOrWhiteSpace(spec.ExpectedFingerprint)||
                            string.IsNullOrWhiteSpace(beforeBinding)||
                            string.IsNullOrWhiteSpace(afterBinding)||
                            old.Stack!=spec.ExpectedQuantity||
                            !string.Equals(old.QualifiedItemId,spec.ExpectedItemId,StringComparison.Ordinal)||
                            SmapiItemFingerprint.Compute(old)!=spec.ExpectedFingerprint||
                            !old.modData.TryGetValue(bindingKey,out var currentBinding)||
                            old.modData.ContainsKey(otherKey)||
                            !string.Equals(currentBinding,beforeBinding,StringComparison.Ordinal)||
                            spec.AfterQuantity<=0||spec.AfterQuantity>old.maximumStackSize())return null;
                        var stable=SmapiItemFingerprint.Compute(old,true);
                        if(string.IsNullOrWhiteSpace(stable))return null;
                        list.Add(new PlayerSlotWrite(spec.Address,old,spec.ExpectedFingerprint,
                            spec.ExpectedQuantity,null,StateChange:new(spec.AfterQuantity,beforeBinding,
                                afterBinding,stable,spec.IsCarrier)));
                        break;
                    default:
                        return null;
                }
            }
            return list.AsReadOnly();
        }

        PlayerSlotWriteStatus ApplyPhysical(GeneticInventoryPlan plan)
        {
            if(writes==null)return PlayerSlotWriteStatus.Rejected;
            if(writes.Count==0)
            {
                if(!VerifyAfter())return PlayerSlotWriteStatus.Rejected;
                physicalApplied=true;
                return PlayerSlotWriteStatus.Applied;
            }
            var status=SmapiWritablePlayerSlots.Apply(player,writes,null,VerifyAfter);
            if(status==PlayerSlotWriteStatus.Applied)physicalApplied=true;
            return status;
        }

        joint=new HostJointInventoryAdapter(baseline,expected,context.Checkpoint,context.Journal,
            ReadPhysical,ApplyPhysical,plan=>
            {
                writes=PrepareWrites(plan);
                return writes!=null;
            });
    }

    public string Id=>joint.Id;
    public GeneticInventorySnapshot Read()=>joint.Read();
    public InventoryApplyState GetApplyState(string transactionId)=>joint.GetApplyState(transactionId);
    public bool TryApply(GeneticInventoryPlan plan)=>joint.TryApply(plan);
    public bool WasRejectedCleanly(string transactionId)=>joint.WasRejectedCleanly(transactionId);
}
