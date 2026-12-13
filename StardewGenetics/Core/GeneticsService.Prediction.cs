using StardewGenetics.Core.Data;

namespace StardewGenetics.Core;

/// <summary>正常分离且可萌发的子代分布，次数以等权路径或模拟取样为单位。</summary>
public sealed class OffspringForecast
{
    public bool Estimated { get; internal set; }
    public bool Phased { get; internal set; }
    public int Attempts { get; internal set; }
    public int Viable { get; internal set; }
    public Dictionary<(string Locus,string Copies),int> Loci { get; } = new();
    public Dictionary<string,int> Combinations { get; } = new();
    public Dictionary<(string Trait,double Value),int> Traits { get; } = new();
    public int Remaining => Viable - Combinations.Values.Sum();

    internal void Add(GeneticsService engine, GenomeData child, string[] ids)
    {
        Viable++;
        var parts = new List<string>();
        var phased = Phased ? ChromosomeOrder.Sort(child.Genes.ToDictionary(p=>p.Key,p=>p.Value.Alleles),
            engine.LayoutFor(child.SourceId)) : null;
        foreach (string id in ids)
        {
            string copies = child.Genes.TryGetValue(id,out var gene)
                ? string.Join("/",gene.Alleles.Select(a=>a.Id).OrderBy(x=>x,StringComparer.Ordinal)) : "–";
            Loci[(id,copies)] = Loci.GetValueOrDefault((id,copies)) + 1;
            parts.Add(phased != null && phased.TryGetValue(id,out var ordered) ? string.Join("/",ordered) : copies);
        }
        string key = string.Join(" · ",parts);
        Combinations[key] = Combinations.GetValueOrDefault(key) + 1;
        void Trait(string id, double value)
        {
            if (ids.Contains(id)) Traits[(id,value)] = Traits.GetValueOrDefault((id,value)) + 1;
        }
        var t = engine.GetCropTraits(child);
        Trait("GrowthRate",t.Growth);
        Trait("RegrowthRate",t.Regrowth);
        Trait("Quality",t.QualityRank);
        Trait("Value",t.Value);
        Trait("Yield",t.ExtraYield);
        Trait("Healing",t.Healing);
        Trait("Nutrition",t.Nutrition);
        Trait("Stability",1-engine.GetMaturityMutationChance(child));
        var env = GeneticsService.EnvironmentOf(child);
        Trait("Cold",env.Cold);
        Trait("Heat",env.Heat);
        Trait("Drought",env.Drought);
        if (GeneticsService.BlueFraction(child) is double blue) Trait("FlowerColor",blue);
    }
}

public sealed partial class GeneticsService
{
    /// <summary>小规模独立二倍体按等概率配子路径枚举。连锁和复杂核型复用实际繁殖算法与独立随机源。</summary>
    public OffspringForecast PredictOffspring(GenomeData a, GenomeData b, CancellationToken token = default, bool phased = false)
    {
        var result = new OffspringForecast { Phased = phased };
        if (!CanBreed(a,b)) return result;
        var rules = config.Snapshot();
        rules.AbnormalSeedChance = rules.AbnormalSegregationChance = 0;
        var sim = new GeneticsService(rules,new Random(8101),allowStabilityMutation);
        var ids = a.Genes.Keys.Union(b.Genes.Keys).OrderBy(id=>id,StringComparer.Ordinal).ToArray();
        string[] Variable(GenomeData p) => p.Genes.Where(g=>g.Value.Alleles.Select(x=>x.Id).Distinct().Skip(1).Any())
            .Select(g=>g.Key).ToArray();
        bool Independent(GenomeData p,string[] variable) => p.Ploidy == 2 && p.Chromosomes.Count == 0 &&
            p.Genes.Count == ids.Length && p.Genes.Values.All(g=>g.Alleles.Count == 2) &&
            Groups(p.SourceId,variable).All(group=>group.Count()==1);
        var left = Variable(a);
        var right = Variable(b);
        int bits = left.Length + right.Length;
        int budget = (int)Math.Clamp(100000L / Math.Max(1L,ids.Length * ((long)a.Ploidy + b.Ploidy)),64,4096);
        result.Estimated = bits > 12 || (1 << bits) > budget || !Independent(a,left) || !Independent(b,right);
        result.Attempts = result.Estimated ? budget : 1 << bits;
        for (int i=0; i<result.Attempts; i++)
        {
            token.ThrowIfCancellationRequested();
            if (result.Estimated)
            {
                if (sim.TryBreed(a,b,out var sample) == BreedingResult.Viable) result.Add(sim,sample!,ids);
                continue;
            }
            int mask = i;
            GameteData Draw(GenomeData p, string[] variable)
            {
                var gamete = sim.ExtractGamete(p);
                foreach (var id in variable)
                {
                    gamete.Genes[id][0] = p.Genes[id].Alleles[mask & 1];
                    mask >>= 1;
                }
                return gamete;
            }
            if (sim.TryCombineGametes(Draw(a,left),Draw(b,right),out var child) && sim.CanSeedGerminate(child))
                result.Add(sim,child,ids);
        }
        foreach (var pair in result.Combinations.OrderByDescending(p=>p.Value).Skip(24).ToArray())
            result.Combinations.Remove(pair.Key);
        return result;
    }
}
