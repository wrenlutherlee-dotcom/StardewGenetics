namespace StardewGenetics.Core.Contracts;

/// <summary>仅在位置明确时返回副本映射；不猜测旧式不完整列表。</summary>
public static class CopyPositions
{
    public static bool TryGet(GeneticMaterial material,string locus,int chromosome,out IReadOnlyList<int> positions)
    {
        positions=Array.Empty<int>();
        if(!material.Genes.TryGetValue(locus,out var alleles)) return true;
        if(material.CopyIndices.TryGetValue(locus,out var explicitPositions))
        { positions=explicitPositions; return true; }
        if(alleles.Count!=material.Chromosomes.GetValueOrDefault(chromosome,material.Ploidy)) return false;
        positions=Enumerable.Range(0,alleles.Count).ToArray();
        return true;
    }
}
