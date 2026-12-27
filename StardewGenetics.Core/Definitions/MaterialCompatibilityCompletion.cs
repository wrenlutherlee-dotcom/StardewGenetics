using System.Collections.ObjectModel;
using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Definitions;

/// <summary>
/// 旧定义内容的非持久化兼容补全：仅在直接领域操作中为旧定义指纹补齐完全缺失的默认隐性模板位点，
/// 返回独立副本，不写回原记录，不修改倍性、染色体结构、保存相位、注释与家系。
/// Host 官方存档在加载边界完成一次性显式迁移并更新为当前指纹，因此当前版本中玩家主动删除的位点
/// 不会再经本机制恢复；未知或损坏材料仍由领域校验拒绝。
/// </summary>
internal sealed class MaterialCompatibilityCompletion
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;

    internal MaterialCompatibilityCompletion(DefinitionRegistry definitions)
    {
        this.definitions = definitions ?? throw new ArgumentNullException(nameof(definitions));
        validation = new MaterialValidation(definitions);
    }

    /// <summary>
    /// 尝试生成按需补全副本；输入结构非法或补全结果无法通过现有校验时返回 false。
    /// 没有可安全补全的缺失位点时返回原记录引用。
    /// </summary>
    internal bool TryComplete(GeneticRecord? record, out GeneticRecord completed)
    {
        completed = null!;
        if (record == null || validation.Validate(record).Count != 0) return false;
        var material = record.Material;
        if (!definitions.TryGetSpecies(material.Identity.SpeciesId, out var species) ||
            !definitions.TryGetSchema(material.Identity.Schema, out var schema) ||
            species == null || schema == null || species.Schema != schema.Identity)
            return false;
        // 当前定义指纹却缺少模板位点属于玩家工程结果或结构不完整，不静默补齐。
        if (string.Equals(material.Identity.RuleFingerprint, DefinitionFingerprint.Compute(schema, species),
            StringComparison.Ordinal))
        {
            completed = record;
            return true;
        }

        var additions = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var pair in species.InitialGenes.OrderBy(p => p.Key, StringComparer.Ordinal))
        {
            string locusId = pair.Key;
            if (material.Genes.ContainsKey(locusId)) continue;
            var defaultAlleles = pair.Value;
            if (defaultAlleles == null || defaultAlleles.Count == 0) continue;
            // 仅补全默认模板为单一纯合等位基因的位点，避免为配子补全时引入随机或任意等位基因选择。
            if (defaultAlleles.Any(allele => !string.Equals(allele, defaultAlleles[0], StringComparison.Ordinal)))
                continue;
            var locus = schema.Loci.FirstOrDefault(item => item.Id == locusId);
            if (locus == null) continue;
            var allele = locus.Alleles.FirstOrDefault(item => item.Id == defaultAlleles[0]);
            // 只接受隐性默认等位基因，不补全显性默认模板或可能带来额外收益的等位基因。
            if (allele == null || allele.Dominance > 0) continue;
            int copies = material.Chromosomes.TryGetValue(locus.Chromosome, out int chromosomeCopies)
                ? chromosomeCopies : material.Ploidy;
            // 不凭空扩大模板副本数；零副本染色体无需补全，非法负值已由校验拒绝。
            if (copies <= 0 || copies > defaultAlleles.Count) continue;
            additions.Add(locusId, Array.AsReadOnly(Enumerable.Repeat(defaultAlleles[0], copies).ToArray()));
        }
        if (additions.Count == 0)
        {
            completed = record;
            return true;
        }

        var genes = material.Genes.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        foreach (var pair in additions) genes.Add(pair.Key, pair.Value);
        var copyIndices = material.CopyIndices.ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        var completedMaterial = material with
        {
            Genes = new ReadOnlyDictionary<string, IReadOnlyList<string>>(genes),
            CopyIndices = new ReadOnlyDictionary<string, IReadOnlyList<int>>(copyIndices)
        };
        var result = record with { Material = completedMaterial };
        if (validation.Validate(result).Count != 0) return false;
        completed = result;
        return true;
    }
}
