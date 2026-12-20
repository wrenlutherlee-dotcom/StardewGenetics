using StardewGenetics.Core.Events;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

/// <summary>在隔离候选状态中准备成熟周期授粉，使用持久提交凭证防止重复抽取。</summary>
public sealed class PollinationPreparation
{
    private readonly CoreTransactions transactions;
    public PollinationPreparation(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore)
    {transactions=new(store,restore);}

    /// <summary>提交成功或无供粉结果的周期凭证；技术错误不消耗周期。</summary>
    public TransactionResult Prepare(string materialId,long cycle,string ruleId,long revision,
        IReadOnlyList<PollenCandidate> candidates,long now,long expiresAt,out PreparedTransaction? prepared)
    {
        prepared=null;
        if(string.IsNullOrWhiteSpace(materialId)||cycle<0||string.IsNullOrWhiteSpace(ruleId)||
            candidates==null||now<0||expiresAt<=now)return new(TransactionStatus.Rejected);
        var id=PollinationCycleIdentity.Create(materialId,cycle);
        // 周期是业务请求身份；日期和候选变化不得触发重新抽取。
        var events=new List<GeneticEventDraft>();
        return transactions.Prepare(id,id,revision,state=>{
            var plant=state.Lifecycle.Find(materialId);
            if(plant==null||plant.Quantity!=1||plant.State!="core.active"||plant.BiologicalStatus==StardewGenetics.Core.History.BiologicalStatus.Dead||
                plant.Record.Material.Kind!=StardewGenetics.Core.Contracts.GeneticMaterialKind.Individual||
                state.Pollination==null)return false;
            var verified=new List<PollenCandidate>();
            var donorIds=new HashSet<string>(StringComparer.Ordinal);
            foreach(var candidate in candidates)
            {
                if(candidate==null||candidate.Donor==null||
                    string.IsNullOrWhiteSpace(candidate.Donor.IndividualId)||
                    !donorIds.Add(candidate.Donor.IndividualId))return false;
                var donor=state.Lifecycle.Find(candidate.Donor.IndividualId);
                if(donor==null||donor.Quantity!=1||donor.State!="core.active"||donor.BiologicalStatus==StardewGenetics.Core.History.BiologicalStatus.Dead)return false;
                verified.Add(candidate with {Donor=new ReproductionParent(candidate.Donor.IndividualId,donor.Record)});
            }
            var result=state.Pollination.Transfer(id,ruleId,new ReproductionParent(materialId,plant.Record),
                verified,now,expiresAt);
            if(result.Status!=PollinationStatus.Transferred&&result.Status!=PollinationStatus.NoDonor&&
                result.Status!=PollinationStatus.NoGamete)return false;
            events.Add(new("core.pollination",materialId,JsonSerializer.Serialize(new {cycle,ruleId,status=result.Status,transferId=result.Transfer?.Id,donor=result.Transfer==null?null:(result.Transfer.DonorId==materialId?plant.Record:verified.Single(x=>x.Donor.IndividualId==result.Transfer.DonorId).Donor.Record)})));
            return true;
        },out prepared,events);
    }

    /// <summary>原子提交花粉快照及周期凭证。</summary>
    public TransactionResult Commit(PreparedTransaction prepared)=>transactions.Commit(prepared);

    /// <summary>
    /// 记录本成熟周期自然授粉概率判定失败：仅写入终止周期凭证，不生成花粉、不消耗供体，
    /// 同一周期后续每日更新、读档或重复事件只读复用该终止结果而不再判定。
    /// </summary>
    public TransactionResult PrepareFailure(string materialId,long cycle,string ruleId,long revision,
        out PreparedTransaction? prepared)
    {
        prepared=null;
        if(string.IsNullOrWhiteSpace(materialId)||cycle<0||string.IsNullOrWhiteSpace(ruleId)||revision<0)
            return new(TransactionStatus.Rejected);
        var id=PollinationCycleIdentity.Create(materialId,cycle);
        var events=new List<GeneticEventDraft>();
        return transactions.Prepare(id,id,revision,state=>{
            var plant=state.Lifecycle.Find(materialId);
            if(plant==null||plant.Quantity!=1||plant.State!="core.active"||
                plant.BiologicalStatus==StardewGenetics.Core.History.BiologicalStatus.Dead||
                plant.Record.Material.Kind!=StardewGenetics.Core.Contracts.GeneticMaterialKind.Individual||
                state.Pollination==null)return false;
            var snapshot=state.Pollination.Export();
            if(snapshot.Pending.Any(x=>x.Id==id)||snapshot.Consumed.Contains(id,StringComparer.Ordinal))
                return false;
            events.Add(new("core.pollination",materialId,JsonSerializer.Serialize(new
            {
                cycle,ruleId,status=PollinationStatus.Failed,transferId=(string?)null,donor=(string?)null
            })));
            return true;
        },out prepared,events);
    }
}
