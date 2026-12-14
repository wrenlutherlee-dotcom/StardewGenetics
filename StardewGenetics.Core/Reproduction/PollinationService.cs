using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Reproduction;

public sealed record PollenCandidate(ReproductionParent Donor,double Weight);
public sealed record PollenTransfer(string Id,string RuleId,string RecipientId,string RecipientSpecies,
    string DonorId,GeneticRecord Pollen,long CreatedAt,long ExpiresAt);
public enum PollinationStatus { Transferred, Rejected, NoDonor, NoGamete, KernelUnavailable, Expired, Consumed, UnknownTransfer }
public sealed record PollinationResult(PollinationStatus Status,PollenTransfer? Transfer = null);

/// <summary>独立的花粉传递原型。时间单位由宿主统一提供，记录仅在当前服务实例有效。</summary>
public sealed class PollinationService
{
    private readonly ReproductionRegistry rules;
    private readonly ReproductionEligibility eligibility;
    private readonly DevelopmentRules development;
    private readonly GameteFusion fusion;
    private readonly Func<string,GeneticKernelAdapter?> kernel;
    private readonly Random random;
    private readonly Dictionary<string,PollenTransfer> pending = new(StringComparer.Ordinal);
    private readonly HashSet<string> consumed = new(StringComparer.Ordinal);

    public PollinationService(DefinitionRegistry definitions,ReproductionRegistry rules,
        DevelopmentRules development,GametePermissions permissions,
        Func<string,GeneticKernelAdapter?> kernel,Random random)
    {
        this.rules=rules; this.development=development; this.kernel=kernel; this.random=random;
        eligibility=new(rules,new MaterialValidation(definitions),r=>development.Evaluate(r).Viable);
        fusion=new(definitions,permissions);
    }

    public PollinationResult Transfer(string id,string ruleId,ReproductionParent recipient,
        IEnumerable<PollenCandidate> candidates,long now,long expiresAt)
    {
        if (string.IsNullOrWhiteSpace(id) || pending.ContainsKey(id) || consumed.Contains(id) ||
            expiresAt<=now || !rules.TryGet(ruleId,out var rule) || rule!.Transfer!=TransferMode.Pollination)
            return new(PollinationStatus.Rejected);
        var eligible=candidates.Where(c=>c!=null && double.IsFinite(c.Weight) && c.Weight>0 &&
            eligibility.Check(ruleId,recipient,c.Donor).Count==0 &&
            development.Evaluate(recipient.Record).Fertile && development.Evaluate(c.Donor.Record).Fertile)
            .ToArray();
        if (eligible.Length==0) return new(PollinationStatus.NoDonor);
        // 归一化避免权重求和溢出。
        double max=eligible.Max(c=>c.Weight);
        double pick=random.NextDouble()*eligible.Sum(c=>c.Weight/max);
        var chosen=eligible[^1];
        foreach(var c in eligible) { pick-=c.Weight/max; if(pick<0) { chosen=c; break; } }
        var donor=rule.Mode==ReproductionMode.SelfFertilization?recipient:chosen.Donor;
        var k=kernel(donor.Record.Material.Identity.SpeciesId);
        if(k==null) return new(PollinationStatus.KernelUnavailable);
        var pollen=k.Extract(donor.Record);
        if(pollen.Material.Genes.Count==0) return new(PollinationStatus.NoGamete);
        var transfer=new PollenTransfer(id,ruleId,recipient.IndividualId,recipient.Record.Material.Identity.SpeciesId,
            donor.IndividualId,pollen,now,expiresAt);
        pending.Add(id,transfer);
        return new(PollinationStatus.Transferred,transfer);
    }

    /// <summary>受精使用已保存花粉，不重新读取供体。尝试融合后消耗花粉。</summary>
    public ReproductionOutcome Fertilize(string id,ReproductionParent recipient,long now,
        Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring=null)
    {
        if (!pending.TryGetValue(id,out var t) || now<t.CreatedAt || now>=t.ExpiresAt ||
            recipient.IndividualId!=t.RecipientId || recipient.Record.Material.Identity.SpeciesId!=t.RecipientSpecies ||
            !rules.TryGet(t.RuleId,out var rule) || !development.Evaluate(recipient.Record).Fertile)
            return new(ReproductionStatus.Rejected);
        var k=kernel(t.RecipientSpecies);
        if(k==null) return new(ReproductionStatus.KernelUnavailable);
        var egg=k.Extract(recipient.Record);
        pending.Remove(id); consumed.Add(id);
        if(egg.Material.Genes.Count==0) return new(ReproductionStatus.NoGamete);
        var result=fusion.Combine(egg,t.Pollen,resolveOffspring,
            (a,b)=>a==rule!.SpeciesId && rule.CompatibleSpecies.Contains(b,StringComparer.Ordinal));
        if(result.Status!=FusionStatus.Formed) return new(ReproductionStatus.FusionFailed,Fusion:result.Status);
        var child=result.Offspring!;
        child=child with { Annotations=child.Annotations with {
            Origin=new GeneticOrigin(t.RuleId,Array.AsReadOnly(new[]{t.RecipientId,t.DonorId}))
        }};
        if(!development.Evaluate(child).Valid) return new(ReproductionStatus.DevelopmentUnresolved,child);
        child=development.RecordBirthOutcome(child,random);
        return new(ReproductionStatus.Formed,child,development.Evaluate(child));
    }

    public int Expire(long now)
    {
        var ids=pending.Values.Where(t=>now>=t.ExpiresAt).Select(t=>t.Id).ToArray();
        foreach(var id in ids) { pending.Remove(id); consumed.Add(id); }
        return ids.Length;
    }
}
