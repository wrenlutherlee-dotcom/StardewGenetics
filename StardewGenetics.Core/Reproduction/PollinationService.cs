using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Operations;
using System.Globalization;

namespace StardewGenetics.Core.Reproduction;

public sealed record PollenCandidate(ReproductionParent Donor,double Weight);
public sealed record PollenTransfer(string Id,string RuleId,string RecipientId,string RecipientSpecies,
    string DonorId,GeneticRecord Pollen,long CreatedAt,long ExpiresAt,int DonorPloidy=0);
public enum PollinationStatus { Transferred, Rejected, NoDonor, NoGamete, KernelUnavailable, Expired, Consumed, UnknownTransfer, Failed }
public sealed record PollinationResult(PollinationStatus Status,PollenTransfer? Transfer = null);

/// <summary>独立的花粉传递原型。时间单位由宿主统一提供，记录仅在当前服务实例有效。</summary>
public sealed partial class PollinationService
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly ReproductionRegistry rules;
    private readonly ReproductionEligibility eligibility;
    private readonly DevelopmentRules development;
    private readonly GameteFusion fusion;
    private readonly Func<string,IGeneticKernel?> kernel;
    private readonly Random random;
    private readonly Func<string,string,string,Random>? requestRandom;
    private readonly Func<Random,string,IGeneticKernel?>? requestKernel;
    private readonly Func<string>? rulesRevision;
    private readonly OffspringDevelopment offspring;
    private readonly MaterialCompatibilityCompletion compatibility;
    private readonly Dictionary<string,PollenTransfer> pending = new(StringComparer.Ordinal);
    private readonly HashSet<string> consumed = new(StringComparer.Ordinal);

    public PollinationService(DefinitionRegistry definitions,ReproductionRegistry rules,
        DevelopmentRules development,GametePermissions permissions,
        Func<string,IGeneticKernel?> kernel,Random random,OffspringDevelopment? offspring=null,
        Func<string,string,string,Random>? requestRandom=null,Func<Random,string,IGeneticKernel?>? requestKernel=null,Func<string>? rulesRevision=null)
    {
        if(requestRandom!=null && (requestKernel==null || rulesRevision==null))throw new ArgumentException("Replay requires kernel and rules revision.");
        this.requestRandom=requestRandom;this.requestKernel=requestKernel;this.rulesRevision=rulesRevision;
        this.definitions=definitions; validation=new(definitions);
        this.rules=rules; this.development=development; this.kernel=kernel; this.random=random;
        this.offspring=offspring??new OffspringDevelopment(development);
        eligibility=new(rules,new MaterialValidation(definitions),r=>development.Evaluate(r).Viable);
        fusion=new(definitions,permissions);
        compatibility=new(definitions);
    }

    public PollinationResult Transfer(string id,string ruleId,ReproductionParent recipient,
        IEnumerable<PollenCandidate> candidates,long now,long expiresAt)
    {
        if (string.IsNullOrWhiteSpace(id) || pending.ContainsKey(id) || consumed.Contains(id) ||
            candidates==null || now<0 || expiresAt<=now || !rules.TryGet(ruleId,out var rule) || rule!.Transfer!=TransferMode.Pollination)
            return new(PollinationStatus.Rejected);
        var eligible=candidates.Where(c=>c!=null && c.Donor!=null && double.IsFinite(c.Weight) && c.Weight>0 &&
            !string.IsNullOrWhiteSpace(c.Donor.IndividualId) &&
            eligibility.Check(ruleId,recipient,c.Donor).Count==0 &&
            development.Evaluate(recipient.Record).Fertile && development.Evaluate(c.Donor.Record).Fertile)
            .OrderBy(c=>c.Donor.IndividualId,StringComparer.Ordinal).ToArray();
        if (eligible.Length==0) return new(PollinationStatus.NoDonor);
        if(eligible.Select(c=>c.Donor.IndividualId).Distinct(StringComparer.Ordinal).Count()!=eligible.Length)
            return new(PollinationStatus.Rejected);
        var draw=random;
        if(requestRandom!=null)
        {
            var parameters=new Dictionary<string,string>{
                ["now"]=now.ToString(CultureInfo.InvariantCulture),["expires"]=expiresAt.ToString(CultureInfo.InvariantCulture)
            };
            for(int i=0;i<eligible.Length;i++)parameters["weight:"+i.ToString(CultureInfo.InvariantCulture)]=eligible[i].Weight.ToString("R",CultureInfo.InvariantCulture);
            var fingerprint=RequestFingerprint.Compute("core.pollination.transfer."+ruleId,rulesRevision!(),
                new[]{recipient.Record}.Concat(eligible.Select(c=>c.Donor.Record)).ToArray(),parameters,
                new[]{recipient.IndividualId}.Concat(eligible.Select(c=>c.Donor.IndividualId)).ToArray());
            draw=requestRandom("pollination.transfer",id,fingerprint);
        }
        // 归一化避免权重求和溢出。
        double max=eligible.Max(c=>c.Weight);
        double pick=draw.NextDouble()*eligible.Sum(c=>c.Weight/max);
        var chosen=eligible[^1];
        foreach(var c in eligible) { pick-=c.Weight/max; if(pick<0) { chosen=c; break; } }
        var donor=rule.Mode==ReproductionMode.SelfFertilization?recipient:chosen.Donor;
        var k=requestRandom==null?kernel(donor.Record.Material.Identity.SpeciesId):requestKernel!(draw,donor.Record.Material.Identity.SpeciesId);
        if(k==null) return new(PollinationStatus.KernelUnavailable);
        if(!compatibility.TryComplete(donor.Record,out var donorRecord))
            return new(PollinationStatus.Rejected);
        var pollen=k.Extract(donorRecord);
        if(pollen.Material.Genes.Count==0) return new(PollinationStatus.NoGamete);
        var transfer=new PollenTransfer(id,ruleId,recipient.IndividualId,recipient.Record.Material.Identity.SpeciesId,
            donor.IndividualId,Engineering.OperationRegistry.Snapshot(pollen),now,expiresAt,donor.Record.Material.Ploidy);
        pending.Add(id,transfer);
        return new(PollinationStatus.Transferred,CopyTransfer(transfer));
    }

    /// <summary>受精使用已保存花粉，不重新读取供体。尝试融合后消耗花粉。</summary>
    public ReproductionOutcome Fertilize(string id,ReproductionParent recipient,long now,
        Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring=null,string? resolverRevision=null)
    {
        if (!pending.TryGetValue(id,out var t) || now<t.CreatedAt || now>=t.ExpiresAt ||
            recipient.IndividualId!=t.RecipientId || recipient.Record.Material.Identity.SpeciesId!=t.RecipientSpecies ||
            !rules.TryGet(t.RuleId,out var rule) || !development.Evaluate(recipient.Record).Fertile)
            return new(ReproductionStatus.Rejected);
        var draw=random;
        if(requestRandom!=null)
        {
            if(resolveOffspring!=null && string.IsNullOrWhiteSpace(resolverRevision))
                return new(ReproductionStatus.Rejected);
            var fingerprint=RequestFingerprint.Compute("core.pollination.fertilize."+t.RuleId,rulesRevision!(),
                new[]{recipient.Record,t.Pollen},new Dictionary<string,string>{
                    ["now"]=now.ToString(CultureInfo.InvariantCulture),
                    ["donorPloidy"]=t.DonorPloidy.ToString(CultureInfo.InvariantCulture),
                    ["resolverRevision"]=resolverRevision??"",["hasResolver"]=resolveOffspring==null?"false":"true"
                },new[]{t.RecipientId,t.DonorId});
            draw=requestRandom("pollination.fertilize",id,fingerprint);
        }
        var activeRule=rule!;
        var k=requestRandom==null?kernel(t.RecipientSpecies):requestKernel!(draw,t.RecipientSpecies);
        if(k==null) return new(ReproductionStatus.KernelUnavailable);
        if(!compatibility.TryComplete(recipient.Record,out var recipientRecord) ||
            !compatibility.TryComplete(t.Pollen,out var pollen))
            return new(ReproductionStatus.Rejected);
        var egg=k.Extract(recipientRecord);
        pending.Remove(id); consumed.Add(id);
        if(egg.Material.Genes.Count==0) return new(ReproductionStatus.NoGamete);
        var result=fusion.Combine(egg,pollen,resolveOffspring,
            (a,b)=>a==activeRule.SpeciesId && activeRule.CompatibleSpecies.Contains(b,StringComparer.Ordinal),activeRule.Fusion);
        if(result.Status!=FusionStatus.Formed) return new(ReproductionStatus.FusionFailed,Fusion:result.Status);
        return offspring.Complete(result.Offspring!,t.RuleId,new[]{t.RecipientId,t.DonorId},draw,activeRule.ParentPloidy,
            recipient.Record.Material.Ploidy,t.DonorPloidy);
    }

    /// <summary>查询指定受体当前有效花粉的防御性快照，不消耗花粉或随机数。</summary>
    public IReadOnlyList<PollenTransfer> FindPending(string recipientId,long now)
    {
        if(string.IsNullOrWhiteSpace(recipientId)||now<0)
            return Array.Empty<PollenTransfer>();
        return Array.AsReadOnly(pending.Values
            .Where(t=>t.RecipientId==recipientId&&t.CreatedAt<=now&&now<t.ExpiresAt)
            .OrderBy(t=>t.Id,StringComparer.Ordinal).Select(CopyTransfer).ToArray());
    }

    /// <summary>仅终止指定受体已过期的花粉，不影响其他成熟周期。</summary>
    public bool TryExpire(string id,string recipientId,long now)
    {
        if(!pending.TryGetValue(id,out var transfer)||transfer.RecipientId!=recipientId||
            now<transfer.ExpiresAt)return false;
        pending.Remove(id);
        consumed.Add(id);
        return true;
    }

    public int Expire(long now)
    {
        var ids=pending.Values.Where(t=>now>=t.ExpiresAt).Select(t=>t.Id).ToArray();
        foreach(var id in ids) { pending.Remove(id); consumed.Add(id); }
        return ids.Length;
    }
}
