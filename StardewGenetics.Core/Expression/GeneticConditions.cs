using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Expression;

public sealed record AlleleCondition(string LocusId,string AlleleId,int Minimum=1,int? Maximum=null);

/// <summary>所有条件同时满足；同一染色体相位条件由后续专用判定器处理。</summary>
public static class GeneticConditions
{
    public static bool Matches(GeneticMaterial material,IReadOnlyList<AlleleCondition> conditions) =>
        conditions.All(c => {
            int count=material.Genes.TryGetValue(c.LocusId,out var alleles)?
                alleles.Count(a=>a==c.AlleleId):0;
            return count>=c.Minimum && (c.Maximum==null || count<=c.Maximum);
        });
}
