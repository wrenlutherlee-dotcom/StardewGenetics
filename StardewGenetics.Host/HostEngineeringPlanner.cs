using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>
/// B6.2 工程权威纯规划器：无副作用读取当前候选/容器视图，通过 Core Plan/Apply 与策略报价生成
/// 联合事务候选、精确资源/承载物/槽位计划、计划凭证与恢复载荷；不直接写入游戏实体或存储。
/// </summary>
internal sealed class HostEngineeringPlanner
{
    private readonly GeneticsCore core;
    private readonly string saveId;
    private readonly string playerContainerId;
    private readonly HostGameplayPolicyEngine? policies;
    private readonly byte[] secret;

    internal HostEngineeringPlanner(GeneticsCore core,string saveId,string playerContainerId,
        HostGameplayPolicyEngine? policies,byte[] secret)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        if(string.IsNullOrWhiteSpace(saveId))throw new ArgumentException("Save ID required.",nameof(saveId));
        if(string.IsNullOrWhiteSpace(playerContainerId))throw new ArgumentException("Player container required.",nameof(playerContainerId));
        if(secret==null||secret.Length<32)throw new ArgumentException("Host secret required.",nameof(secret));
        this.saveId=saveId;this.playerContainerId=playerContainerId;
        this.policies=policies;this.secret=secret;
    }

    private HostEngineeringPlan Reject(HostEngineeringRequest? request,string code,bool blocked=false,
        string? coreError=null,HostEngineeringFeeQuote? fee=null,bool unlocked=true,
        IReadOnlyList<string>? failedUnlocks=null,long revision=0,string? requestFingerprint=null)
        =>new()
        {
            Prepared=false,Blocked=blocked,Unlocked=unlocked,
            FailedUnlocks=failedUnlocks??Array.Empty<string>(),
            ErrorCode=code,CoreErrorCode=coreError,Request=request,
            Operation=request?.Operation,CoreRevision=revision,Fee=fee,
            RequestFingerprint=requestFingerprint??HostEngineeringRequestFingerprint.Compute(request)
        };

    private static bool ValidRequestId(string? id)=>
        !string.IsNullOrWhiteSpace(id)&&id.Length<=200&&id.Trim()==id&&!id.Any(char.IsControl);

    internal HostEngineeringPlan Plan(CoreSaveSnapshot raw,CoreSaveState current,HostEngineeringRequest? request,
        HostEngineeringInventoryView view,HostGeneBankState bank,int bankRevision,int moneyBefore,
        HostEngineeringEnvironment env)
    {
        if(request==null||!ValidRequestId(request.RequestId)||
            !Enum.IsDefined(typeof(HostEngineeringOperation),request.Operation)||
            !Enum.IsDefined(typeof(HostEngineeringInfoVisibility),request.Visibility)||
            request.Source==null||string.IsNullOrWhiteSpace(request.Role)||
            view==null||current==null||raw==null||string.IsNullOrWhiteSpace(request.Source.Container))
            return Reject(request,HostEngineeringErrors.InvalidRequest,revision:raw?.Revision??0);
        if(moneyBefore<0||env==null||env.PlayerId<0||env.GameDay<0||env.TimeOfDay<0)
            return Reject(request,HostEngineeringErrors.InvalidRequest,revision:raw.Revision);
        string fingerprint=HostEngineeringRequestFingerprint.Compute(request);
        if(view.Revision!=0)
            return Reject(request,HostEngineeringErrors.InvalidState,revision:raw.Revision,
                requestFingerprint:fingerprint);
        if(view.Slots.Any(slot=>slot?.Invalid==true))
            return Reject(request,HostEngineeringErrors.InvalidStackBinding,revision:raw.Revision,
                requestFingerprint:fingerprint);
        var baseline=view.Snapshot();
        if(!GeneticInventoryValidation.Valid(baseline)||
            !GeneticInventoryValidation.MatchesLifecycle(baseline,current.Lifecycle))
            return Reject(request,HostEngineeringErrors.InventoryInvalid,revision:raw.Revision,
                requestFingerprint:fingerprint);
        if(request.Operation==HostEngineeringOperation.Extraction)
        {
            if(string.IsNullOrWhiteSpace(request.LocusId)||request.CopyPosition<0||
                string.IsNullOrWhiteSpace(request.CarrierDefinitionId)||
                request.Replacements!=null&&request.Replacements.Count!=0)
                return Reject(request,HostEngineeringErrors.InvalidRequest,revision:raw.Revision,
                    requestFingerprint:fingerprint);
        }
        else
        {
            if(request.Replacements==null||request.Replacements.Count==0||
                request.LocusId!=null||request.CopyPosition!=-1||request.CarrierDefinitionId!=null||
                request.BlankCarrier!=null)
                return Reject(request,HostEngineeringErrors.InvalidRequest,revision:raw.Revision,
                    requestFingerprint:fingerprint);
            if(request.Replacements.Any(r=>r==null||string.IsNullOrWhiteSpace(r.LocusId)||
                r.CopyPosition<0||r.Carrier==null||string.IsNullOrWhiteSpace(r.Carrier.Container)))
                return Reject(request,HostEngineeringErrors.InvalidRequest,revision:raw.Revision,
                    requestFingerprint:fingerprint);
        }
        string? containerError=null;
        string sourceContainer=string.Empty;
        HostEngineeringContainerMeta sourceMeta=null!;
        HostEngineeringSlotData? sourceSlot=null;
        if(!TryNormalizeContainer(request.Source.Container,out sourceContainer)||
            !TryResolveSlot(view,sourceContainer,request.Source.Slot,out sourceMeta,out sourceSlot,
                out containerError))
            return Reject(request,containerError??HostEngineeringErrors.ContainerUnsupported,
                revision:raw.Revision,requestFingerprint:fingerprint);
        if(sourceSlot==null||sourceSlot.Empty||sourceSlot.Invalid)
            return Reject(request,request.Operation==HostEngineeringOperation.Extraction
                ?HostEngineeringErrors.SourceChanged:HostEngineeringErrors.TargetChanged,
                revision:raw.Revision,requestFingerprint:fingerprint);
        if(sourceSlot.TrackedKind!=HostEngineeringTrackedKind.Material||
            string.IsNullOrWhiteSpace(sourceSlot.TrackedId)||string.IsNullOrWhiteSpace(sourceSlot.BindingRaw))
            return Reject(request,request.Operation==HostEngineeringOperation.Extraction
                ?HostEngineeringErrors.SourceChanged:HostEngineeringErrors.TargetChanged,
                revision:raw.Revision,requestFingerprint:fingerprint);
        if(request.Operation==HostEngineeringOperation.Extraction)
            return PlanExtraction(request,raw,current,view,baseline,bank,bankRevision,moneyBefore,env,
                fingerprint,sourceContainer,sourceMeta,sourceSlot);
        return PlanEditing(request,raw,current,view,baseline,bank,bankRevision,moneyBefore,env,
            fingerprint,sourceContainer,sourceMeta,sourceSlot);
    }

    private bool TryNormalizeContainer(string? value,out string publicId)
    {
        publicId=string.Empty;
        return HostEngineeringAddress.TryNormalizeRequestContainer(value,playerContainerId,out publicId);
    }

    private bool TryResolveSlot(HostEngineeringInventoryView view,string publicContainer,string? slotId,
        out HostEngineeringContainerMeta meta,out HostEngineeringSlotData? slot,out string? error)
    {
        slot=null;error=null;
        meta=view.FindContainer(publicContainer)!;
        if(meta==null)
        {
            error=publicContainer=="gene-bank"||publicContainer=="player"||
                publicContainer.StartsWith("chest:",StringComparison.Ordinal)
                ?HostEngineeringErrors.ContainerUnavailable:HostEngineeringErrors.ContainerUnsupported;
            return false;
        }
        if(meta.Kind==HostEngineeringContainerKind.GeneBank)
        {
            if(string.IsNullOrWhiteSpace(slotId)||!HostGeneBank.ValidIdentifier(slotId))
            {
                error=HostEngineeringErrors.InvalidRequest;
                return false;
            }
            slot=view.FindSlot(HostEngineeringAddress.GeneBank(slotId));
            return true;
        }
        if(!HostEngineeringAddress.TryParseSlotIndex(slotId,out int index)||index>=meta.Capacity)
        {
            error=HostEngineeringErrors.InvalidRequest;
            return false;
        }
        var address=HostEngineeringAddress.Physical(meta.InternalContainerId,index);
        slot=view.FindSlot(address);
        if(slot==null)
        {
            error=HostEngineeringErrors.InvalidState;
            return false;
        }
        return true;
    }

    private bool RoleMatches(string itemId,string role,string speciesId)
    {
        var mapping=core.Bindings.Find("stardew",itemId,role);
        return mapping!=null&&mapping.CarrierDefinitionId==null&&
            string.Equals(mapping.SpeciesId,speciesId,StringComparison.Ordinal);
    }

    private string currentEffectiveRules()=>core.EffectiveRuleFingerprint??string.Empty;

    private HostEngineeringPlan PlanExtraction(HostEngineeringRequest request,CoreSaveSnapshot raw,
        CoreSaveState current,HostEngineeringInventoryView view,GeneticInventorySnapshot baseline,
        HostGeneBankState bank,int bankRevision,int moneyBefore,HostEngineeringEnvironment env,
        string requestFingerprint,string sourceContainer,HostEngineeringContainerMeta sourceMeta,
        HostEngineeringSlotData sourceSlot)
    {
        var source=current.Lifecycle.Find(sourceSlot.TrackedId!);
        if(source==null||source.Record.MaterialId!=sourceSlot.TrackedId||source.Quantity!=sourceSlot.Quantity||
            source.State is not ("core.active" or "core.stored"))
            return Reject(request,HostEngineeringErrors.SourceChanged,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        string speciesId=source.Record.Material.Identity.SpeciesId;
        if(!RoleMatches(sourceSlot.ItemId!,request.Role,speciesId))
            return Reject(request,HostEngineeringErrors.RoleInvalid,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        var time=new GeneticTime("stardew:"+saveId,checked(env.GameDay*10000L+env.TimeOfDay));
        string seed=HostStableIdentity.Derive(secret,"engineering-request-seed",request.RequestId);
        string transactionId="core.engineering."+HostStableIdentity.Derive(secret,"engineering-transaction",
            saveId,request.RequestId);
        string traceId=HostStableIdentity.Derive(secret,"engineering-trace",seed);
        string resultId=HostStableIdentity.Derive(secret,"engineering-result",seed);
        string storedEventId=HostStableIdentity.Derive(secret,"engineering-event-store",seed);
        var coreRequest=new InheritanceExtractionRequest(sourceSlot.TrackedId!,request.Role,
            request.LocusId!,request.CopyPosition,request.CarrierDefinitionId!,resultId,traceId,time);
        var planned=core.InheritanceEngineering.PlanExtraction(current,coreRequest);
        if(!planned.Success||planned.Plan==null)
            return Reject(request,planned.Error??InheritanceErrorCodes.StateConflict,blocked:true,
                coreError:planned.Error,revision:raw.Revision,requestFingerprint:requestFingerprint);
        var extraction=planned.Plan;

        HostEngineeringSlotData? blankSlot=null;
        if(request.BlankCarrier!=null)
        {
            string? blankError=null;
            string blankContainer=string.Empty;
            HostEngineeringContainerMeta blankMeta=null!;
            if(string.IsNullOrWhiteSpace(request.BlankCarrier.Container)||
                !TryNormalizeContainer(request.BlankCarrier.Container,out blankContainer)||
                !TryResolveSlot(view,blankContainer,request.BlankCarrier.Slot,out blankMeta,
                    out blankSlot,out blankError)||blankSlot==null)
                return Reject(request,blankError??HostEngineeringErrors.BlankCarrierInsufficient,
                    revision:raw.Revision,requestFingerprint:requestFingerprint);
            if(blankMeta.Kind==HostEngineeringContainerKind.GeneBank||blankSlot.Invalid||blankSlot.Empty||
                !IsBlankCarrierSlot(blankSlot,extraction.BlankResourceId))
                return Reject(request,HostEngineeringErrors.BlankCarrierInsufficient,
                    revision:raw.Revision,requestFingerprint:requestFingerprint);
        }
        else
        {
            foreach(var containerId in new[]{HostEngineeringAddress.PlayerPublic,sourceContainer}
                .Distinct(StringComparer.Ordinal))
            {
                var meta=view.FindContainer(containerId);
                if(meta==null||meta.Kind==HostEngineeringContainerKind.GeneBank)continue;
                foreach(var slot in view.ContainerSlots(containerId))
                {
                    if(!IsBlankCarrierSlot(slot,extraction.BlankResourceId))continue;
                    blankSlot=slot;
                    break;
                }
                if(blankSlot!=null)break;
            }
            if(blankSlot==null)
                return Reject(request,HostEngineeringErrors.BlankCarrierInsufficient,
                    revision:raw.Revision,requestFingerprint:requestFingerprint);
        }

        if(policies==null)
            return Reject(request,HostEngineeringErrors.FeePolicyUnavailable,blocked:true,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var policyContext=new HostGameplayPolicyContext(env.PlayerId,saveId,
            HostGameplayOperationKind.Extraction,1,speciesId,sourceSlot.TrackedId,sourceSlot.ItemId,
            env.EquipmentId,env.GameDay,env.TimeOfDay,env.Season,null,1,1,extraction.CarrierResourceId)
        {
            EffectiveModificationCount=0
        };
        var feeResult=policies.EvaluateEngineeringFee(policyContext);
        if(!feeResult.Success||feeResult.Quote==null)
            return Reject(request,feeResult.ErrorCode??HostEngineeringErrors.InvalidState,blocked:true,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var fee=feeResult.Quote;
        var unlockContext=new HostEngineeringUnlockContext(env.PlayerId,saveId,HostEngineeringOperation.Extraction,
            speciesId,sourceSlot.TrackedId,sourceSlot.ItemId,extraction.CarrierDefinitionId,env.EquipmentId,
            env.GameDay,env.TimeOfDay,env.Season);
        bool unlocked=policies.EvaluateEngineeringUnlocks(unlockContext,out var failedUnlocks,
            out string? unlockError);
        if(unlockError!=null)
            return Reject(request,unlockError,blocked:true,fee:fee,unlocked:false,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        if(!unlocked)
            return Reject(request,HostEngineeringErrors.Locked,blocked:true,fee:fee,unlocked:false,
                failedUnlocks:failedUnlocks,revision:raw.Revision,requestFingerprint:requestFingerprint);
        if(moneyBefore<fee.FinalCost)
            return Reject(request,HostEngineeringErrors.GoldInsufficient,blocked:true,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);

        var consumed=BuildConsumptionMap(sourceSlot,1);
        int blankBefore=blankSlot.Quantity;
        int blankAfter=blankBefore-1;
        var blankChange=new HostEngineeringPlainChange(blankSlot.Address,blankSlot.ItemId!,blankBefore,
            blankAfter,blankSlot.Fingerprint,blankAfter>0?blankSlot.Fingerprint:null);
        var target=ChooseOutput(view,request,
            new[]{sourceSlot.Address,blankSlot.Address},consumed,
            new Dictionary<InventoryAddress,int>{{blankSlot.Address,blankAfter}},
            out string? targetError,out bool targetGeneBank);
        if(target==null)
            return Reject(request,targetError??HostEngineeringErrors.NoOutputSpace,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var outputTemplate=new HostGeneBankTemplate(extraction.CarrierResourceId,0,null,null);
        if(targetGeneBank&&bank.Find(resultId)!=null)
            return Reject(request,HostEngineeringErrors.TargetInvalid,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);

        var changes=new Dictionary<InventoryAddress,InventorySlotChange>(consumed);
        var outputAddress=targetGeneBank?HostEngineeringAddress.GeneBank(resultId):target.TargetAddress;
        var outputSlot=new GeneticInventorySlot(outputAddress,resultId,1);
        if(targetGeneBank)
        {
            changes[outputAddress]=new InventorySlotChange(outputAddress,null,outputSlot);
        }
        else if(changes.TryGetValue(target.TargetAddress,out var existing))
        {
            if(existing.Before==null||existing.After!=null)
                return Reject(request,HostEngineeringErrors.NoOutputSpace,fee:fee,
                    revision:raw.Revision,requestFingerprint:requestFingerprint);
            changes[target.TargetAddress]=new InventorySlotChange(existing.Address,existing.Before,outputSlot);
        }
        else
        {
            changes[target.TargetAddress]=new InventorySlotChange(target.TargetAddress,null,outputSlot);
        }
        var inventoryPlan=new GeneticInventoryPlan(transactionId,HostEngineeringAddress.AdapterId,
            baseline.Revision,changes.Values.OrderBy(c=>c.Address.ContainerId,StringComparer.Ordinal)
                .ThenBy(c=>c.Address.SlotId,StringComparer.Ordinal).ToArray());
        if(!GeneticInventoryValidation.TryProject(baseline,inventoryPlan,out var projected)||projected==null)
            return Reject(request,HostEngineeringErrors.InvalidState,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var bankChanges=BuildBankChanges(bank,consumed.Values,true,resultId,1,
            outputTemplate,true,targetGeneBank);
        if(bankChanges.Error!=null)
            return Reject(request,bankChanges.Error,fee:fee,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        var nextBank=bankChanges.State!;
        if(targetGeneBank&&nextBank.Records.Count>HostGeneBank.MaximumRecords)
            return Reject(request,HostEngineeringErrors.NoOutputSpace,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var plainChanges=new[]{blankChange};
        var physicalWrites=BuildPhysicalWrites(view,blankSlot,consumed,target,outputSlot,
            outputTemplate,true,resultId,extraction.CarrierResourceId);
        if(physicalWrites==null)
            return Reject(request,HostEngineeringErrors.InvalidState,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var details=new HostEngineeringResultDetails("InheritanceCarrier",speciesId,null,
            extraction.CarrierDefinitionId,extraction.CarrierResourceId,extraction.LocusId,
            extraction.AlleleId,Array.Empty<HostEngineeringChangePreview>());
        string planToken=ComputePlanToken(raw.Revision,currentEffectiveRules(),
            HostEngineeringRequestFingerprint.ComputePlanContent(request),view.ComputeHash(),
            inventoryPlan,fee,moneyBefore,target.PublicContainer,target.PublicSlot,resultId,"InheritanceCarrier");
        var payload=new HostEngineeringEventPayload("extract",currentEffectiveRules(),
            request.RequestId,requestFingerprint,sourceSlot.TrackedId!,resultId,"InheritanceCarrier",
            extraction.CarrierResourceId,speciesId,extraction.CarrierDefinitionId,traceId,1,
            Array.Empty<HostEngineeringCarrierConsumptionPayload>(),plainChanges,
            fee.BaseCost,fee.ModificationSurchargeTotal,fee.FinalCost,moneyBefore,
            moneyBefore-fee.FinalCost,inventoryPlan,time,planToken);
        string payloadJson=JsonSerializer.Serialize(payload);
        string txFingerprint=HostStableIdentity.Fingerprint("sg-engineering-tx-v1",transactionId,payloadJson);
        Func<CoreSaveState,bool> apply=s=>
        {
            var applied=core.InheritanceEngineering.ApplyExtraction(s,extraction);
            if(!applied.Success)return false;
            if(targetGeneBank&&!s.Lifecycle.ChangeCarrierState(resultId,"core.stored",time,storedEventId,
                "core.engineering.store","engineering.output.gene_bank"))return false;
            if(bankChanges.Changed&&!HostGeneBankStateCodec.TryWriteExtension(s,nextBank,bankRevision))
                return false;
            return true;
        };
        var phenotype=HostEngineeringPhenotypeProjection.Build(core,HostEngineeringOperation.Extraction,
            null,null,request.Visibility);
        return Finalize(request,raw,view,baseline,projected,inventoryPlan,target,outputSlot,
            resultId,"InheritanceCarrier",extraction.CarrierResourceId,speciesId,traceId,time,
            transactionId,payloadJson,txFingerprint,fee,moneyBefore,plainChanges,physicalWrites,
            Array.Empty<HostEngineeringCarrierConsumptionPayload>(),details,apply,
            "core.engineering.extract",resultId,bank,nextBank,bankRevision,bankChanges.Changed,
            1,1,0,requestFingerprint,phenotype);
    }

    private bool IsBlankCarrierSlot(HostEngineeringSlotData? slot,string blankResourceId)
        =>slot!=null&&!slot.Empty&&!slot.Invalid&&slot.TrackedKind==null&&slot.BindingRaw==null&&
            slot.CarrierBindingRaw==null&&string.Equals(slot.ItemId,blankResourceId,StringComparison.Ordinal)&&
            slot.Quantity>=1&&slot.Address.AdapterId==HostEngineeringAddress.AdapterId;

    private Dictionary<InventoryAddress,InventorySlotChange> BuildConsumptionMap(
        HostEngineeringSlotData slot,int quantity)
    {
        var before=new GeneticInventorySlot(slot.Address,slot.TrackedId!,slot.Quantity);
        var after=quantity>=slot.Quantity?null:
            new GeneticInventorySlot(slot.Address,slot.TrackedId!,slot.Quantity-quantity);
        return new Dictionary<InventoryAddress,InventorySlotChange>
        {
            [slot.Address]=new InventorySlotChange(slot.Address,before,after)
        };
    }

    private sealed record BankChangeResult(HostGeneBankState? State,string? Error,bool Changed);

    private BankChangeResult BuildBankChanges(HostGeneBankState bank,
        IEnumerable<InventorySlotChange> changes,bool hasResult,string resultId,int resultQuantity,
        HostGeneBankTemplate? outputTemplate,bool resultIsCarrier,bool outputGeneBank)
    {
        var records=bank.Records.ToList();
        bool changed=false;
        foreach(var change in changes)
        {
            if(!HostGeneBankAddress.TryParse(change.Address,out string recordId))continue;
            var record=records.FirstOrDefault(r=>r.RecordId==recordId);
            if(record==null)
            {
                if(hasResult&&outputGeneBank&&recordId==resultId&&change.Before==null)continue;
                return new(null,"host.bank.record_missing",false);
            }
            if(change.After==null)
            {
                records.Remove(record);changed=true;
                continue;
            }
            if(change.After.MaterialId!=record.MaterialId||change.After.Quantity<=0)
                return new(null,"host.bank.record_changed",false);
            if(change.After.Quantity!=record.Quantity)
            {
                int index=records.IndexOf(record);
                records[index]=record with {Quantity=change.After.Quantity};
                changed=true;
            }
        }
        if(hasResult&&outputGeneBank)
        {
            if(records.Any(r=>r.RecordId==resultId)||resultQuantity<=0||outputTemplate==null||
                !outputTemplate.Valid())
                return new(null,HostEngineeringErrors.TargetInvalid,false);
            records.Add(new HostGeneBankRecordState(resultId,resultId,resultQuantity,outputTemplate,false)
            {
                Carrier=resultIsCarrier
            });
            changed=true;
        }
        var next=new HostGeneBankState(records);
        if(!HostGeneBankStateCodec.TryValidate(next,out string? error))
            return new(null,error??"host.bank.payload_invalid",false);
        return new(changed?next:bank,null,changed);
    }

    private sealed record OutputTarget(InventoryAddress TargetAddress,string PublicContainer,string PublicSlot,
        int SlotIndex,bool GeneBank);

    private OutputTarget? ChooseOutput(HostEngineeringInventoryView view,HostEngineeringRequest request,
        IReadOnlyList<InventoryAddress> freedOrder,
        IReadOnlyDictionary<InventoryAddress,InventorySlotChange> trackedChanges,
        IReadOnlyDictionary<InventoryAddress,int> plainAfter,
        out string? error,out bool geneBank)
    {
        error=null;geneBank=false;
        bool EmptyAfter(InventoryAddress address)
        {
            if(trackedChanges.TryGetValue(address,out var change))return change.After==null;
            if(plainAfter.TryGetValue(address,out int remaining))return remaining==0;
            if(address.ContainerId==HostEngineeringAddress.GeneBankInternal)
                return view.FindSlot(address)==null;
            var slot=view.FindSlot(address);
            return slot!=null&&slot.Empty;
        }
        OutputTarget PhysicalTarget(HostEngineeringContainerMeta meta,int index)=>
            new(HostEngineeringAddress.Physical(meta.InternalContainerId,index),meta.PublicId,
                HostEngineeringAddress.SlotText(index),index,false);
        OutputTarget GeneBankTarget()=>new(HostEngineeringAddress.GeneBank("new"),
            HostEngineeringAddress.GeneBankPublic,string.Empty,-1,true);

        if(request.Output!=null)
        {
            if(request.Output.Slot==null||string.IsNullOrWhiteSpace(request.Output.Container)||
                !TryNormalizeContainer(request.Output.Container,out string requested))
            {
                error=HostEngineeringErrors.ContainerUnsupported;
                return null;
            }
            var meta=view.FindContainer(requested);
            if(meta==null)
            {
                error=HostEngineeringErrors.ContainerUnavailable;
                return null;
            }
            if(meta.Kind==HostEngineeringContainerKind.GeneBank)
            {
                if(!string.IsNullOrEmpty(request.Output.Slot))
                {
                    error=HostEngineeringErrors.InvalidRequest;
                    return null;
                }
                geneBank=true;
                return GeneBankTarget();
            }
            if(!string.IsNullOrEmpty(request.Output.Slot))
            {
                if(!HostEngineeringAddress.TryParseSlotIndex(request.Output.Slot,out int index)||
                    index>=meta.Capacity)
                {
                    error=HostEngineeringErrors.TargetInvalid;
                    return null;
                }
                var address=HostEngineeringAddress.Physical(meta.InternalContainerId,index);
                if(!EmptyAfter(address))
                {
                    error=HostEngineeringErrors.NoOutputSpace;
                    return null;
                }
                return PhysicalTarget(meta,index);
            }
            foreach(var address in freedOrder)
            {
                if(address.ContainerId!=meta.InternalContainerId||!EmptyAfter(address))continue;
                if(HostEngineeringAddress.TryParseSlotIndex(address.SlotId,out int index)&&index<meta.Capacity)
                    return PhysicalTarget(meta,index);
            }
            for(int index=0;index<meta.Capacity;index++)
            {
                var address=HostEngineeringAddress.Physical(meta.InternalContainerId,index);
                if(EmptyAfter(address))return PhysicalTarget(meta,index);
            }
            error=HostEngineeringErrors.NoOutputSpace;
            return null;
        }

        foreach(var address in freedOrder)
        {
            var container=view.Containers.FirstOrDefault(c=>c.InternalContainerId==address.ContainerId);
            if(container==null||!EmptyAfter(address))continue;
            if(container.Kind==HostEngineeringContainerKind.GeneBank)
            {
                geneBank=true;
                return GeneBankTarget();
            }
            if(HostEngineeringAddress.TryParseSlotIndex(address.SlotId,out int index)&&index<container.Capacity)
                return PhysicalTarget(container,index);
        }
        var player=view.FindContainer(HostEngineeringAddress.PlayerPublic);
        if(player==null)
        {
            error=HostEngineeringErrors.ContainerUnavailable;
            return null;
        }
        for(int index=0;index<player.Capacity;index++)
        {
            var address=HostEngineeringAddress.Physical(player.InternalContainerId,index);
            if(EmptyAfter(address))return PhysicalTarget(player,index);
        }
        error=HostEngineeringErrors.NoOutputSpace;
        return null;
    }

    private IReadOnlyList<HostEngineeringPhysicalWrite>? BuildPhysicalWrites(
        HostEngineeringInventoryView view,HostEngineeringSlotData? blankSlot,
        Dictionary<InventoryAddress,InventorySlotChange> consumed,OutputTarget target,
        GeneticInventorySlot outputSlot,HostGeneBankTemplate outputTemplate,bool outputCarrier,
        string resultId,string? carrierResourceId)
    {
        var addresses=new HashSet<InventoryAddress>();
        if(!target.GeneBank)addresses.Add(target.TargetAddress);
        foreach(var change in consumed.Values)
            if(change.Address.ContainerId!=HostEngineeringAddress.GeneBankInternal)
                addresses.Add(change.Address);
        if(blankSlot!=null&&blankSlot.Address.ContainerId!=HostEngineeringAddress.GeneBankInternal)
            addresses.Add(blankSlot.Address);
        var list=new List<HostEngineeringPhysicalWrite>();
        foreach(var address in addresses.OrderBy(a=>a.ContainerId,StringComparer.Ordinal)
            .ThenBy(a=>a.SlotId,StringComparer.Ordinal))
        {
            if(address.ContainerId==HostEngineeringAddress.GeneBankInternal)
                continue;
            var container=view.Containers.FirstOrDefault(c=>c.InternalContainerId==address.ContainerId);
            if(container==null||!HostEngineeringAddress.TryParseSlotIndex(address.SlotId,out int index))return null;
            var initial=view.FindSlot(address);
            if(!target.GeneBank&&address==target.TargetAddress)
            {
                list.Add(new HostEngineeringPhysicalWrite(address,container.PublicId,index,
                    HostEngineeringPhysicalWriteKind.CreateResult,
                    initial==null||initial.Empty?null:initial.ItemId,
                    initial==null||initial.Empty?0:initial.Quantity,
                    initial==null||initial.Empty?null:initial.Fingerprint,
                    initial==null?null:initial.BindingRaw,
                    initial==null?null:initial.CarrierBindingRaw,
                    outputSlot.Quantity,outputTemplate.QualifiedItemId,outputTemplate,outputCarrier,
                    resultId,carrierResourceId));
                continue;
            }
            if(consumed.TryGetValue(address,out var change))
            {
                if(!AppendConsumptionWrite(view,address,change,list))return null;
                continue;
            }
            if(blankSlot!=null&&address==blankSlot.Address)
            {
                if(blankSlot.Quantity<=1)
                    list.Add(new HostEngineeringPhysicalWrite(address,container.PublicId,index,
                        HostEngineeringPhysicalWriteKind.Remove,blankSlot.ItemId,blankSlot.Quantity,
                        blankSlot.Fingerprint,null,null,0,null,null,false,null,null));
                else
                    list.Add(new HostEngineeringPhysicalWrite(address,container.PublicId,index,
                        HostEngineeringPhysicalWriteKind.ReduceQuantity,blankSlot.ItemId,blankSlot.Quantity,
                        blankSlot.Fingerprint,null,null,blankSlot.Quantity-1,null,null,false,null,null));
            }
        }
        return list.AsReadOnly();
    }

    private bool AppendConsumptionWrite(HostEngineeringInventoryView view,InventoryAddress address,
        InventorySlotChange change,List<HostEngineeringPhysicalWrite> writes)
    {
        var container=view.Containers.FirstOrDefault(c=>c.InternalContainerId==address.ContainerId);
        if(container==null||!HostEngineeringAddress.TryParseSlotIndex(address.SlotId,out int index))return false;
        var initial=view.FindSlot(address);
        if(initial==null||initial.Empty)return false;
        if(change.After==null)
        {
            writes.Add(new HostEngineeringPhysicalWrite(address,container.PublicId,index,
                HostEngineeringPhysicalWriteKind.Remove,initial.ItemId,initial.Quantity,initial.Fingerprint,
                initial.BindingRaw,initial.CarrierBindingRaw,0,null,null,false,null,null));
        }
        else
        {
            if(change.After.Quantity>=initial.Quantity)return false;
            writes.Add(new HostEngineeringPhysicalWrite(address,container.PublicId,index,
                HostEngineeringPhysicalWriteKind.ReduceQuantity,initial.ItemId,initial.Quantity,
                initial.Fingerprint,initial.BindingRaw,initial.CarrierBindingRaw,change.After.Quantity,
                null,null,false,null,null));
        }
        return true;
    }

    private HostEngineeringPlan PlanEditing(HostEngineeringRequest request,CoreSaveSnapshot raw,
        CoreSaveState current,HostEngineeringInventoryView view,GeneticInventorySnapshot baseline,
        HostGeneBankState bank,int bankRevision,int moneyBefore,HostEngineeringEnvironment env,
        string requestFingerprint,string sourceContainer,HostEngineeringContainerMeta sourceMeta,
        HostEngineeringSlotData targetSlot)
    {
        var target=current.Lifecycle.Find(targetSlot.TrackedId!);
        if(target==null||target.Record.MaterialId!=targetSlot.TrackedId||
            target.Quantity!=targetSlot.Quantity||target.State is not ("core.active" or "core.stored"))
            return Reject(request,HostEngineeringErrors.TargetChanged,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        string speciesId=target.Record.Material.Identity.SpeciesId;
        if(!RoleMatches(targetSlot.ItemId!,request.Role,speciesId))
            return Reject(request,HostEngineeringErrors.RoleInvalid,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        var carrierOrder=new List<InventoryAddress>();
        var carrierSlots=new Dictionary<InventoryAddress,HostEngineeringSlotData>();
        var carrierUsage=new Dictionary<string,int>(StringComparer.Ordinal);
        var replacementRequests=new List<InheritanceReplacementRequest>();
        foreach(var replacement in request.Replacements!)
        {
            string? carrierContainerError=null;
            string carrierContainer=string.Empty;
            HostEngineeringSlotData? carrierSlot=null;
            if(!TryNormalizeContainer(replacement.Carrier.Container,out carrierContainer)||
                !TryResolveSlot(view,carrierContainer,replacement.Carrier.Slot,out _,out carrierSlot,
                    out carrierContainerError)||carrierSlot==null)
                return Reject(request,carrierContainerError??HostEngineeringErrors.CarrierChanged,
                    revision:raw.Revision,requestFingerprint:requestFingerprint);
            if(carrierSlot.Empty||carrierSlot.Invalid||
                carrierSlot.TrackedKind!=HostEngineeringTrackedKind.Carrier||
                string.IsNullOrWhiteSpace(carrierSlot.TrackedId)||
                string.IsNullOrWhiteSpace(carrierSlot.CarrierBindingRaw))
                return Reject(request,HostEngineeringErrors.CarrierChanged,
                    revision:raw.Revision,requestFingerprint:requestFingerprint);
            var trackedCarrier=current.Lifecycle.FindCarrier(carrierSlot.TrackedId);
            if(trackedCarrier?.Carrier==null||trackedCarrier.Carrier.MaterialId!=carrierSlot.TrackedId||
                trackedCarrier.Quantity!=carrierSlot.Quantity||
                trackedCarrier.State is not ("core.active" or "core.stored")||
                InheritanceCarrierValidation.Validate(trackedCarrier.Carrier,core.InheritanceDefinitions).Count!=0)
                return Reject(request,HostEngineeringErrors.CarrierChanged,
                    revision:raw.Revision,requestFingerprint:requestFingerprint);
            string carrierId=carrierSlot.TrackedId!;
            int used=carrierUsage.GetValueOrDefault(carrierId)+1;
            if(used>carrierSlot.Quantity)
                return Reject(request,HostEngineeringErrors.CarrierInsufficient,
                    revision:raw.Revision,requestFingerprint:requestFingerprint);
            carrierUsage[carrierId]=used;
            if(!carrierSlots.ContainsKey(carrierSlot.Address))
            {
                carrierSlots[carrierSlot.Address]=carrierSlot;
                carrierOrder.Add(carrierSlot.Address);
            }
            replacementRequests.Add(new InheritanceReplacementRequest(replacement.LocusId,
                replacement.CopyPosition,carrierId));
        }
        var time=new GeneticTime("stardew:"+saveId,checked(env.GameDay*10000L+env.TimeOfDay));
        string seed=HostStableIdentity.Derive(secret,"engineering-request-seed",request.RequestId);
        string transactionId="core.engineering."+HostStableIdentity.Derive(secret,
            "engineering-transaction",saveId,request.RequestId);
        string traceId=HostStableIdentity.Derive(secret,"engineering-trace",seed);
        string resultId=HostStableIdentity.Derive(secret,"engineering-result",seed);
        string nodeId=HostStableIdentity.Derive(secret,"engineering-node",seed);
        string familyId=HostStableIdentity.Derive(secret,"engineering-family",seed);
        string storedEventId=HostStableIdentity.Derive(secret,"engineering-event-store",seed);
        var coreRequest=new InheritanceEditRequest(targetSlot.TrackedId!,request.Role,
            replacementRequests,resultId,nodeId,familyId,traceId,time);
        var planned=core.InheritanceEngineering.PlanEdit(current,coreRequest);
        if(!planned.Success||planned.Plan==null)
            return Reject(request,planned.Error??InheritanceErrorCodes.StateConflict,blocked:true,
                coreError:planned.Error,revision:raw.Revision,requestFingerprint:requestFingerprint);
        var edit=planned.Plan;
        var phenotype=HostEngineeringPhenotypeProjection.Build(core,HostEngineeringOperation.GeneEditing,
            target.Record,edit.ResultRecord,request.Visibility);
        var expectedConsumptions=carrierUsage.OrderBy(p=>p.Key,StringComparer.Ordinal)
            .Select(p=>new HostEngineeringCarrierConsumptionPayload(p.Key,p.Value)).ToArray();
        var plannedConsumptions=edit.CarrierConsumptions.OrderBy(c=>c.CarrierMaterialId,StringComparer.Ordinal)
            .Select(c=>new HostEngineeringCarrierConsumptionPayload(c.CarrierMaterialId,c.Quantity)).ToArray();
        if(!expectedConsumptions.SequenceEqual(plannedConsumptions))
            return Reject(request,HostEngineeringErrors.InvalidState,revision:raw.Revision,
                requestFingerprint:requestFingerprint);

        if(policies==null)
            return Reject(request,HostEngineeringErrors.FeePolicyUnavailable,blocked:true,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        int effectiveModifications=edit.Changes.Count;
        var policyContext=new HostGameplayPolicyContext(env.PlayerId,saveId,
            HostGameplayOperationKind.GeneEditing,Math.Max(1,effectiveModifications),speciesId,
            targetSlot.TrackedId,targetSlot.ItemId,env.EquipmentId,env.GameDay,env.TimeOfDay,env.Season,
            null,1,1,targetSlot.ItemId)
        {
            EffectiveModificationCount=effectiveModifications
        };
        var feeResult=policies.EvaluateEngineeringFee(policyContext);
        if(!feeResult.Success||feeResult.Quote==null)
            return Reject(request,feeResult.ErrorCode??HostEngineeringErrors.InvalidState,blocked:true,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var fee=feeResult.Quote;
        var unlockContext=new HostEngineeringUnlockContext(env.PlayerId,saveId,
            HostEngineeringOperation.GeneEditing,speciesId,targetSlot.TrackedId,targetSlot.ItemId,
            null,env.EquipmentId,env.GameDay,env.TimeOfDay,env.Season);
        bool unlocked=policies.EvaluateEngineeringUnlocks(unlockContext,out var failedUnlocks,
            out string? unlockError);
        if(unlockError!=null)
            return Reject(request,unlockError,blocked:true,fee:fee,unlocked:false,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        if(!unlocked)
            return Reject(request,HostEngineeringErrors.Locked,blocked:true,fee:fee,unlocked:false,
                failedUnlocks:failedUnlocks,revision:raw.Revision,requestFingerprint:requestFingerprint);
        if(moneyBefore<fee.FinalCost)
            return Reject(request,HostEngineeringErrors.GoldInsufficient,blocked:true,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);

        var changes=new Dictionary<InventoryAddress,InventorySlotChange>();
        var targetBefore=new GeneticInventorySlot(targetSlot.Address,targetSlot.TrackedId!,targetSlot.Quantity);
        changes[targetSlot.Address]=new InventorySlotChange(targetSlot.Address,targetBefore,
            target.Quantity>1?new GeneticInventorySlot(targetSlot.Address,targetSlot.TrackedId!,
                target.Quantity-1):null);
        foreach(var address in carrierOrder)
        {
            var slot=carrierSlots[address];
            int used=carrierUsage[slot.TrackedId!];
            var before=new GeneticInventorySlot(address,slot.TrackedId!,slot.Quantity);
            var after=used>=slot.Quantity?null:new GeneticInventorySlot(address,slot.TrackedId!,
                slot.Quantity-used);
            changes[address]=new InventorySlotChange(address,before,after);
        }
        var freed=new List<InventoryAddress>();
        foreach(var address in new[]{targetSlot.Address}.Concat(carrierOrder))
            if(changes.TryGetValue(address,out var change)&&change.After==null)freed.Add(address);
        var outputTemplate=targetSlot.Template();
        if(outputTemplate==null)
            return Reject(request,HostEngineeringErrors.TargetChanged,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var outputMapping=core.Bindings.Find("stardew",outputTemplate.QualifiedItemId,"item");
        if(outputMapping==null||outputMapping.CarrierDefinitionId!=null||
            !string.Equals(outputMapping.SpeciesId,edit.ResultRecord.Material.Identity.SpeciesId,
                StringComparison.Ordinal))
            return Reject(request,HostEngineeringErrors.TargetChanged,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var chosen=ChooseOutput(view,request,freed,changes,new Dictionary<InventoryAddress,int>(),
            out string? targetError,out bool targetGeneBank);
        if(chosen==null)
            return Reject(request,targetError??HostEngineeringErrors.NoOutputSpace,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        if(targetGeneBank&&bank.Find(resultId)!=null)
            return Reject(request,HostEngineeringErrors.TargetInvalid,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var outputAddress=targetGeneBank?HostEngineeringAddress.GeneBank(resultId):chosen.TargetAddress;
        var outputSlot=new GeneticInventorySlot(outputAddress,resultId,1);
        if(targetGeneBank)
        {
            changes[outputAddress]=new InventorySlotChange(outputAddress,null,outputSlot);
        }
        else if(changes.TryGetValue(chosen.TargetAddress,out var existing))
        {
            if(existing.Before==null||existing.After!=null)
                return Reject(request,HostEngineeringErrors.NoOutputSpace,fee:fee,
                    revision:raw.Revision,requestFingerprint:requestFingerprint);
            changes[chosen.TargetAddress]=new InventorySlotChange(existing.Address,existing.Before,outputSlot);
        }
        else
        {
            changes[chosen.TargetAddress]=new InventorySlotChange(chosen.TargetAddress,null,outputSlot);
        }
        var inventoryPlan=new GeneticInventoryPlan(transactionId,HostEngineeringAddress.AdapterId,
            baseline.Revision,changes.Values.OrderBy(c=>c.Address.ContainerId,StringComparer.Ordinal)
                .ThenBy(c=>c.Address.SlotId,StringComparer.Ordinal).ToArray());
        if(!GeneticInventoryValidation.TryProject(baseline,inventoryPlan,out var projected)||projected==null)
            return Reject(request,HostEngineeringErrors.InvalidState,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var bankChanges=BuildBankChanges(bank,changes.Values,true,resultId,1,outputTemplate,false,
            targetGeneBank);
        if(bankChanges.Error!=null)
            return Reject(request,bankChanges.Error,fee:fee,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        var nextBank=bankChanges.State!;
        if(targetGeneBank&&nextBank.Records.Count>HostGeneBank.MaximumRecords)
            return Reject(request,HostEngineeringErrors.NoOutputSpace,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var physicalWrites=BuildEditPhysicalWrites(view,targetSlot,carrierSlots,changes,chosen,
            outputSlot,outputTemplate);
        if(physicalWrites==null)
            return Reject(request,HostEngineeringErrors.InvalidState,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        var changePreviews=edit.Changes.Select(c=>new HostEngineeringChangePreview(c.LocusId,
            c.CopyPosition,c.BeforeAlleleId,c.AfterAlleleId)).ToArray();
        var details=new HostEngineeringResultDetails("GeneticMaterial",
            edit.ResultRecord.Material.Identity.SpeciesId,edit.ResultRecord.Material.Ploidy,
            null,null,null,null,changePreviews);
        string planToken=ComputePlanToken(raw.Revision,currentEffectiveRules(),
            HostEngineeringRequestFingerprint.ComputePlanContent(request),view.ComputeHash(),
            inventoryPlan,fee,moneyBefore,chosen.PublicContainer,chosen.PublicSlot,resultId,"GeneticMaterial");
        var payload=new HostEngineeringEventPayload("edit",currentEffectiveRules(),
            request.RequestId,requestFingerprint,targetSlot.TrackedId!,resultId,"GeneticMaterial",
            outputTemplate.QualifiedItemId,edit.ResultRecord.Material.Identity.SpeciesId,null,traceId,0,
            expectedConsumptions,Array.Empty<HostEngineeringPlainChange>(),
            fee.BaseCost,fee.ModificationSurchargeTotal,fee.FinalCost,moneyBefore,
            moneyBefore-fee.FinalCost,inventoryPlan,time,planToken);
        string payloadJson=JsonSerializer.Serialize(payload);
        string txFingerprint=HostStableIdentity.Fingerprint("sg-engineering-tx-v1",transactionId,payloadJson);
        Func<CoreSaveState,bool> apply=s=>
        {
            var applied=core.InheritanceEngineering.ApplyEdit(s,edit);
            if(!applied.Success)return false;
            if(targetGeneBank&&!s.Lifecycle.ChangeState(resultId,"core.stored",time,storedEventId,
                "core.engineering.store","engineering.output.gene_bank"))return false;
            if(bankChanges.Changed&&!HostGeneBankStateCodec.TryWriteExtension(s,nextBank,bankRevision))
                return false;
            return true;
        };
        return Finalize(request,raw,view,baseline,projected,inventoryPlan,chosen,outputSlot,
            resultId,"GeneticMaterial",outputTemplate.QualifiedItemId,
            edit.ResultRecord.Material.Identity.SpeciesId,traceId,time,transactionId,payloadJson,
            txFingerprint,fee,moneyBefore,Array.Empty<HostEngineeringPlainChange>(),physicalWrites,
            expectedConsumptions,details,apply,"core.engineering.edit",resultId,bank,nextBank,
            bankRevision,bankChanges.Changed,1,0,carrierUsage.Values.Sum(),requestFingerprint,phenotype);
    }

    private IReadOnlyList<HostEngineeringPhysicalWrite>? BuildEditPhysicalWrites(
        HostEngineeringInventoryView view,HostEngineeringSlotData targetSlot,
        IReadOnlyDictionary<InventoryAddress,HostEngineeringSlotData> carrierSlots,
        Dictionary<InventoryAddress,InventorySlotChange> changes,OutputTarget target,
        GeneticInventorySlot outputSlot,HostGeneBankTemplate outputTemplate)
    {
        var addresses=new HashSet<InventoryAddress>{targetSlot.Address};
        foreach(var address in carrierSlots.Keys)addresses.Add(address);
        if(!target.GeneBank)addresses.Add(target.TargetAddress);
        var writes=new List<HostEngineeringPhysicalWrite>();
        foreach(var address in addresses.OrderBy(a=>a.ContainerId,StringComparer.Ordinal)
            .ThenBy(a=>a.SlotId,StringComparer.Ordinal))
        {
            if(address.ContainerId==HostEngineeringAddress.GeneBankInternal)continue;
            var container=view.Containers.FirstOrDefault(c=>c.InternalContainerId==address.ContainerId);
            if(container==null||!HostEngineeringAddress.TryParseSlotIndex(address.SlotId,out int index))return null;
            var initial=view.FindSlot(address);
            if(!target.GeneBank&&address==target.TargetAddress)
            {
                writes.Add(new HostEngineeringPhysicalWrite(address,container.PublicId,index,
                    HostEngineeringPhysicalWriteKind.CreateResult,
                    initial==null||initial.Empty?null:initial.ItemId,
                    initial==null||initial.Empty?0:initial.Quantity,
                    initial==null||initial.Empty?null:initial.Fingerprint,
                    initial==null?null:initial.BindingRaw,initial==null?null:initial.CarrierBindingRaw,
                    outputSlot.Quantity,outputTemplate.QualifiedItemId,outputTemplate,false,
                    outputSlot.MaterialId,null));
                continue;
            }
            var change=changes.GetValueOrDefault(address);
            if(change==null)continue;
            if(!AppendConsumptionWrite(view,address,change,writes))return null;
        }
        return writes.AsReadOnly();
    }

    private HostEngineeringPlan Finalize(HostEngineeringRequest request,CoreSaveSnapshot raw,
        HostEngineeringInventoryView view,GeneticInventorySnapshot baseline,
        GeneticInventorySnapshot projected,GeneticInventoryPlan inventoryPlan,OutputTarget target,
        GeneticInventorySlot outputSlot,string resultId,string resultKind,string resultItemId,
        string resultSpeciesId,string traceId,GeneticTime time,string transactionId,string payloadJson,
        string txFingerprint,HostEngineeringFeeQuote fee,int moneyBefore,
        IReadOnlyList<HostEngineeringPlainChange> plainChanges,
        IReadOnlyList<HostEngineeringPhysicalWrite> physicalWrites,
        IReadOnlyList<HostEngineeringCarrierConsumptionPayload> carrierConsumptions,
        HostEngineeringResultDetails details,Func<CoreSaveState,bool> apply,string eventType,
        string subjectId,HostGeneBankState bank,HostGeneBankState nextBank,int bankRevision,
        bool bankChanged,int sourceCost,int blankCost,int carrierCost,string requestFingerprint,
        HostEngineeringPhenotypePrediction? phenotypePrediction=null)
    {
        if(!core.TryRestoreSave(saveId,raw,out var candidate)||candidate==null)
            return Reject(request,HostEngineeringErrors.InvalidState,fee:fee,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        bool applied;
        try{applied=apply(candidate);}
        catch(Exception){applied=false;}
        if(!applied)
            return Reject(request,HostEngineeringErrors.PlanChanged,fee:fee,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        CoreSaveSnapshot next;
        try{next=candidate.Export(raw.Revision+1);}
        catch(Exception)
        {
            return Reject(request,HostEngineeringErrors.InvalidState,fee:fee,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        }
        if(!core.TryRestoreSave(saveId,next,out var restored)||restored==null)
            return Reject(request,HostEngineeringErrors.InvalidState,fee:fee,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        if(bankChanged&&!HostGeneBankInvariant.Validate(nextBank,restored,core.Bindings,
            out string? bankError,core.InheritanceDefinitions))
            return Reject(request,bankError??HostEngineeringErrors.InvalidState,fee:fee,
                revision:raw.Revision,requestFingerprint:requestFingerprint);
        if(!GeneticInventoryValidation.MatchesLifecycle(projected,restored.Lifecycle))
            return Reject(request,HostEngineeringErrors.InvalidState,fee:fee,revision:raw.Revision,
                requestFingerprint:requestFingerprint);
        var events=new[]{new GeneticEventDraft(eventType,subjectId,payloadJson)};
        string viewHash=view.ComputeHash();
        string token=ComputePlanToken(raw.Revision,currentEffectiveRules(),
            HostEngineeringRequestFingerprint.ComputePlanContent(request),viewHash,
            inventoryPlan,fee,moneyBefore,target.PublicContainer,target.PublicSlot,resultId,resultKind);
        if(JsonSerializer.Deserialize<HostEngineeringEventPayload>(payloadJson)?.PlanToken is { Length:>0 } storedToken)
            token=storedToken;
        var prepared=new PreparedTransaction(transactionId,txFingerprint,raw.Revision,
            CoreSaveCodec.Encode(next)){Events=Array.AsReadOnly(events)};
        var targetRef=new HostEngineeringSlotRef(target.PublicContainer,
            target.GeneBank?string.Empty:target.PublicSlot);
        return new HostEngineeringPlan
        {
            Prepared=true,Operation=request.Operation,CoreRevision=raw.Revision,
            Baseline=baseline,Projected=projected,Inventory=inventoryPlan,Core=prepared,ApplyCore=apply,
            Events=events,TransactionId=transactionId,TransactionFingerprint=txFingerprint,
            RequestFingerprint=requestFingerprint,PlanToken=token,ResultId=resultId,ResultKind=resultKind,
            ResultItemId=resultItemId,ResultSpeciesId=resultSpeciesId,TraceId=traceId,
            EventPayloadJson=payloadJson,ResultDetails=details,Target=targetRef,Fee=fee,
            SourceMaterialCost=sourceCost,BlankCarrierCost=blankCost,LoadedCarrierCost=carrierCost,
            MoneyBefore=moneyBefore,MoneyAfter=moneyBefore-fee.FinalCost,Time=time,
            PlainChanges=plainChanges,PhysicalWrites=physicalWrites,
            CarrierConsumptions=carrierConsumptions,BeforeBank=bank,
            AfterBank=bankChanged?nextBank:bank,BankRevision=bankRevision,BankChanged=bankChanged,
            AfterBankRevision=bankRevision+(bankChanged?1:0),BeforeView=view,AfterView=view,
            Request=request,PhenotypePrediction=phenotypePrediction
        };
    }

    private static string ComputePlanToken(long coreRevision,string rules,string requestFingerprint,
        string viewHash,GeneticInventoryPlan inventoryPlan,HostEngineeringFeeQuote fee,int moneyBefore,
        string targetContainer,string targetSlot,string resultId,string resultKind)
    {
        var payload=new
        {
            Format="sg-engineering-plan-v1",
            CoreRevision=coreRevision,Rules=rules,RequestFingerprint=requestFingerprint,
            ViewHash=viewHash,Inventory=inventoryPlan,
            Fee=fee.FinalCost,Base=fee.BaseCost,Surcharge=fee.ModificationSurchargeTotal,
            Multiplier=fee.Multiplier,Modifications=fee.ModificationCount,
            Policies=fee.Policies.Select(p=>new{p.PolicyId,p.Version,p.Multiplier,p.Active,p.Effective}).ToArray(),
            MoneyBefore=moneyBefore,TargetContainer=targetContainer,TargetSlot=targetSlot,
            ResultId=resultId,ResultKind=resultKind
        };
        return "sg-engineering-plan-v1:"+Convert.ToHexString(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(payload))).ToLowerInvariant();
    }
}
