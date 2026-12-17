namespace StardewGenetics.Core.Contracts;

/// <summary>遗传材料结构精确比较：倍性、染色体副本数量、位点等位基因顺序与副本位置顺序。</summary>
internal static class GeneticStructureComparison
{
    internal static bool Same(GeneticMaterial? left,GeneticMaterial? right)
    {
        if(left==null||right==null)return false;
        if(left.Ploidy!=right.Ploidy||left.Chromosomes==null||right.Chromosomes==null||
            left.Genes==null||right.Genes==null||left.CopyIndices==null||right.CopyIndices==null)
            return false;
        if(left.Chromosomes.Count!=right.Chromosomes.Count||
            left.Chromosomes.Any(p=>!right.Chromosomes.TryGetValue(p.Key,out var copies)||copies!=p.Value)||
            left.Genes.Count!=right.Genes.Count||left.CopyIndices.Count!=right.CopyIndices.Count)
            return false;
        return left.Genes.All(p=>right.Genes.TryGetValue(p.Key,out var alleles)&&
                p.Value!=null&&alleles!=null&&p.Value.SequenceEqual(alleles)) &&
            left.CopyIndices.All(p=>right.CopyIndices.TryGetValue(p.Key,out var positions)&&
                p.Value!=null&&positions!=null&&p.Value.SequenceEqual(positions));
    }
}
