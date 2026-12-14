using StardewGenetics.Core.Data;

namespace StardewGenetics.Core;

/// <summary>只对配子执行基因工程操作，解锁和物品消耗由游戏层负责。</summary>
public sealed partial class GeneEditingService
{
    private readonly GeneticsService genetics;

    /// <summary>使用与提取和组合相同的规则校验编辑结果。</summary>
    public GeneEditingService(GeneticsService genetics)
    {
        this.genetics = genetics ?? throw new ArgumentNullException(nameof(genetics));
    }

    /// <summary>解除来源限制，不改变来源、倍性或副本，不能修复异常。</summary>
    public bool TryRemoveSourceRestriction(GameteData gamete)
    {
        if (!genetics.EngineeringEnabled || !genetics.ValidateGameteStructure(gamete) || genetics.IsAsexual(gamete.SourceId))
            return false;

        gamete.Modifications |= GameteModification.IgnoreSourceRestriction;
        return true;
    }

    /// <summary>以编辑完成的副本列表修复或修改配子。校验失败时保留原数据。</summary>
    public bool TryApplyEdit(GameteData gamete, int ploidy,
        IReadOnlyDictionary<string, List<AlleleDefinition>> genes)
    {
        if (!genetics.EngineeringEnabled || !genetics.ValidateGameteStructure(gamete) || genetics.IsAsexual(gamete.SourceId) || genes == null)
            return false;

        var candidate = new GameteData
        {
            SchemaId = gamete.SchemaId,
            SourceId = gamete.SourceId,
            Ploidy = ploidy
        };
        foreach (var entry in genes)
        {
            if (entry.Value == null)
                return false;
            var copies = new List<AlleleDefinition>(entry.Value.Count);
            foreach (var allele in entry.Value)
            {
                if (allele == null)
                    return false;
                var definition = genetics.ResolveAllele(entry.Key, allele.Id);
                if (definition == null)
                    return false;
                copies.Add(definition);
            }
            candidate.Genes.Add(entry.Key, copies);
        }

        if (!genetics.ValidateGameteStructure(candidate) || candidate.ResolvePloidy(gamete.Ploidy) != ploidy)
            return false;

        if (ploidy != gamete.Ploidy)
            gamete.Modifications |= GameteModification.PloidyModified;
        gamete.Modifications |= GameteModification.LocusModified | GameteModification.IgnoreSourceRestriction;
        gamete.Ploidy = ploidy;
        gamete.Genes = candidate.Genes;
        return true;
    }
}
