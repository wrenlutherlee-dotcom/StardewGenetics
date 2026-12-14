using StardewGenetics.Core.Data;

namespace StardewGenetics.Core;

/// <summary>一次有性繁殖的结果，只有最后两种结果产生种子。</summary>
public enum BreedingResult { Incompatible, NoGamete, FertilizationFailed, Viable, Nonviable }

public sealed partial class GeneticsService
{
    /// <summary>无性来源没有可用于受精和工程编辑的配子。</summary>
    public bool IsAsexual(string source) => config.AsexualSources.Contains(source) || IsAsexualProduct(source);

    /// <summary>是否直接以产物自身扩繁。</summary>
    public bool IsAsexualProduct(string source) => config.AsexualProducts.Contains(source);

    /// <summary>无性扩繁原样继承亲本，低概率从可变位点中选一个替换单份副本。</summary>
    public GenomeData PropagateAsexually(GenomeData parent)
    {
        if (!CanSeedGerminate(parent) || !IsAsexual(parent.SourceId))
            throw new ArgumentException("需要有效的无性来源。", nameof(parent));
        var child = parent.Clone();
        if (!Roll(config.CloneMutationChance)) return child;
        var mutable = child.Genes.Where(p => (p.Key != StabilityLocus || allowStabilityMutation)
            && config.Loci[p.Key].Mutations.Any(r => r.Chance > 0 && p.Value.Alleles.Any(a => a.Id == r.From)))
            .OrderBy(p => p.Key, StringComparer.Ordinal).ToArray();
        if (mutable.Length > 0)
        {
            var (id, gene) = mutable[random.Next(mutable.Length)];
            MutateCopy(gene, config.Loci[id], 1);
        }
        return child;
    }

    /// <summary>传统繁殖只接受可存活的同源亲本，不提前抽取或保证受精成功。</summary>
    public bool CanBreed(GenomeData first, GenomeData second) =>
        CanSeedGerminate(first) && CanSeedGerminate(second) && first.SourceId == second.SourceId && !IsAsexual(first.SourceId)
        && (config.Rules.Compatibility != "Strict" ||
            first.Ploidy == second.Ploidy && first.Genes.Keys.ToHashSet().SetEquals(second.Genes.Keys));

    /// <summary>从两亲本各自独立提取一次。自交时传入同一个体两次，失败不重试。</summary>
    public BreedingResult TryBreed(GenomeData first, GenomeData second, out GenomeData? child)
    {
        child = null;
        if (!CanBreed(first, second)) return BreedingResult.Incompatible;
        var a = ExtractGamete(first);
        var b = ExtractGamete(second);
        if (a.IsEmpty || b.IsEmpty) return BreedingResult.NoGamete;
        if (!TryCombineGametes(a, b, out var seed)) return BreedingResult.FertilizationFailed;
        child = seed;
        return CanSeedGerminate(seed) ? BreedingResult.Viable : BreedingResult.Nonviable;
    }
}
