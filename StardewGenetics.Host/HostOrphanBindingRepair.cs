using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>可验证的异常绑定候选；只描述当前观察，不包含游戏对象引用。</summary>
internal sealed record HostOrphanBindingRepairCandidate(
    ObservedInventorySlot Observed,string MaterialId,bool IsPlant,string QualifiedItemId);

/// <summary>不覆盖已有记录、仅重建缺失材料身份的自检修复结果。</summary>
internal sealed record HostOrphanBindingRepairReport(
    int Repaired,string? ErrorCode,IReadOnlyList<string> Issues);

/// <summary>
/// 将已确认的悬空绑定补建为新的默认始祖记录。物理物品和旧绑定保持只读，
/// 不修改游戏槽位；每个事务组只写 Core 候选及其提交回执。
/// </summary>
internal static class HostOrphanBindingRepair
{
    internal const string Marker="OrphanBindingRepair";

    internal static HostOrphanBindingRepairReport Commit(GeneticsCore core,HostSaveSession session,
        byte[] secret,GeneticTime time,IReadOnlyList<HostOrphanBindingRepairCandidate> candidates,
        Func<CoreSaveSnapshot,CoreSaveState?,IReadOnlyList<HostOrphanBindingRepairCandidate>,string?>? validateCandidate=null)
    {
        var issues=new List<string>();
        HostOrphanBindingRepairReport Reject(string code)=>
            new(0,code,Array.AsReadOnly(issues.ToArray()));
        if(candidates==null||candidates.Count==0)
            return new(0,null,Array.Empty<string>());
        if(secret==null||secret.Length<32||core==null||session==null||
            !core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))
            return Reject("host.orphan-repair.invalid-context");
        if(candidates.Select(candidate=>candidate.Observed.Address).Distinct().Count()!=candidates.Count||
            candidates.Select(candidate=>candidate.MaterialId).Distinct(StringComparer.Ordinal).Count()!=candidates.Count)
            return Reject("host.orphan-repair.duplicate-candidate");
        var calculationRandom=new CalculationRandom(secret);
        var groups=new SortedDictionary<string,List<HostOrphanBindingRepairCandidate>>(StringComparer.Ordinal);
        var itemCandidates=new List<HostOrphanBindingRepairCandidate>();
        foreach(var candidate in candidates)
        {
            var observed=candidate.Observed;
            if(observed==null||observed.Address==null||
                observed.Address.AdapterId!="stardew.inventory"||
                !MaterialBindingCodec.TryDecode(observed.Binding,out var binding)||binding==null||
                binding.SaveId!=session.Store.Read().SaveId||binding.MaterialId!=candidate.MaterialId||
                observed.Quantity<=0||string.IsNullOrWhiteSpace(observed.SpeciesId)||
                string.IsNullOrWhiteSpace(observed.PhysicalFingerprint)||
                string.IsNullOrWhiteSpace(candidate.QualifiedItemId))
                return Reject("host.orphan-repair.invalid-candidate");
            if(candidate.IsPlant)
            {
                if(observed.Quantity!=1||
                    !HostFounderCandidateSelection.TryGetAdoptedPlantTransaction(candidate.MaterialId,out var transactionId))
                    return Reject("host.orphan-repair.invalid-plant-identity");
                if(!groups.TryGetValue(transactionId,out var list))
                    groups.Add(transactionId,list=new());
                list.Add(candidate);
            }
            else
            {
                if(!HostFounderBootstrapPlanner.IsCanonicalFounderId(candidate.MaterialId))
                    return Reject("host.orphan-repair.invalid-founder-identity");
                itemCandidates.Add(candidate);
            }
        }
        var initial=session.Store.Read();
        if(itemCandidates.Count>0)
        {
            var identity=HostStableIdentity.Derive(secret,"unified-binding-transaction",
                "orphan-binding-repair",initial.SaveId,
                initial.Revision.ToString(CultureInfo.InvariantCulture),
                string.Join("|",itemCandidates
                    .OrderBy(candidate=>candidate.MaterialId,StringComparer.Ordinal)
                    .Select(candidate=>candidate.MaterialId+"@"+candidate.Observed.Address.ContainerId+
                        ":"+candidate.Observed.Address.SlotId)));
            groups.Add(identity,itemCandidates);
        }
        var repaired=0;
        foreach(var group in groups)
        {
            var snapshot=session.Store.Read();
            var state=session.Restore(snapshot);
            if(state==null)return new(repaired,"host.orphan-repair.state-unavailable",Array.Empty<string>());
            foreach(var candidate in group.Value)
                if(session.Store.Find(group.Key)!=null||
                    state.Lifecycle.Find(candidate.MaterialId)!=null||
                    state.Lifecycle.FindCarrier(candidate.MaterialId)!=null)
                    return new(repaired,"host.orphan-repair.identity-occupied",Array.Empty<string>());

            string saveId=snapshot.SaveId;
            var events=group.Value.Select(candidate=>new GeneticEventDraft("core.material.founder.registered",
                candidate.MaterialId,JsonSerializer.Serialize(new {
                    UnifiedBinding=true,SaveId=saveId,BindingKind=candidate.IsPlant?"plant":"item",
                    SpeciesId=candidate.Observed.SpeciesId,Address=candidate.Observed.Address,
                    Quantity=candidate.Observed.Quantity,PhysicalFingerprint=candidate.Observed.PhysicalFingerprint,
                    QualifiedItemId=candidate.QualifiedItemId,Inherited=false,ParentId=(string?)null,Cycle=(long?)null,
                    OrphanBindingRepair=true
                }))).ToArray();
            string fingerprint=HostStableIdentity.Fingerprint(new[]{
                "host.orphan-binding-repair.v1",core.EffectiveRuleFingerprint!,saveId,
                snapshot.Revision.ToString(CultureInfo.InvariantCulture),group.Key
            }.Concat(group.Value.OrderBy(candidate=>candidate.MaterialId,StringComparer.Ordinal)
                .SelectMany(candidate=>new[]{candidate.MaterialId,candidate.Observed.Binding??string.Empty,
                    candidate.Observed.PhysicalFingerprint??string.Empty})).ToArray());
            var transactions=new CoreTransactions(session.Store,session.Restore);
            var preparedResult=transactions.Prepare(group.Key,fingerprint,snapshot.Revision,
                transactionState=>
                {
                    try
                    {
                        foreach(var candidate in group.Value)
                        {
                            string randomFingerprint=HostStableIdentity.Fingerprint(
                                "host.orphan-binding-repair.seed.v1",saveId,candidate.MaterialId,
                                candidate.Observed.PhysicalFingerprint??string.Empty,core.EffectiveRuleFingerprint!);
                            var random=calculationRandom.Create(saveId,"founder",candidate.MaterialId,randomFingerprint);
                            var founder=core.InitialMaterials.CreateTrackedFounder(transactionState,
                                candidate.Observed.SpeciesId!,candidate.MaterialId,candidate.Observed.Quantity,time,
                                HostStableIdentity.Derive(secret,"founder-event",candidate.MaterialId),
                                HostStableIdentity.Derive(secret,"founder-node",candidate.MaterialId),
                                HostStableIdentity.Derive(secret,"founder-family",candidate.MaterialId),
                                random,null,HistoryLevel.Basic,null);
                            if(founder.Material.Kind!=GeneticMaterialKind.Individual||
                                founder.Material.Identity.SpeciesId!=candidate.Observed.SpeciesId)return false;
                        }
                        return true;
                    }
                    catch(ArgumentException){return false;}
                    catch(InvalidOperationException){return false;}
                },out var prepared,events);
            if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null)
                return new(repaired,"host.orphan-repair.prepare-failed",Array.Empty<string>());
            if(!CoreSaveCodec.TryDecode(prepared.CandidateJson,out var candidateSnapshot)||
                candidateSnapshot==null||
                !core.TryRestoreSave(saveId,candidateSnapshot,out var candidateState)||candidateState==null)
                return new(repaired,"host.orphan-repair.candidate-unavailable",Array.Empty<string>());
            foreach(var candidate in group.Value)
            {
                var material=candidateState.Lifecycle.Find(candidate.MaterialId);
                if(material==null||material.State!="core.active"||
                    material.Quantity!=candidate.Observed.Quantity||
                    material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                    material.Record.Material.Identity.SpeciesId!=candidate.Observed.SpeciesId)
                    return new(repaired,"host.orphan-repair.candidate-invalid",Array.Empty<string>());
            }
            var remaining=candidates.Where(candidate=>!group.Value.Contains(candidate)).ToArray();
            if(validateCandidate!=null&&validateCandidate(candidateSnapshot,candidateState,remaining) is { } proofFailure)
                return new(repaired,"host.orphan-repair."+proofFailure,Array.Empty<string>());
            var committed=transactions.Commit(prepared);
            if(committed.Status!=TransactionStatus.Committed)
                return new(repaired,"host.orphan-repair.commit-failed",Array.Empty<string>());
            repaired+=group.Value.Count;
        }
        return new(repaired,null,Array.Empty<string>());
    }

}
