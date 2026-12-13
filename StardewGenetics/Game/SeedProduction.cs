using StardewGenetics.Persistence;

namespace StardewGenetics.Game;

/// <summary>核验收获物及来源，返回制种亲本，繁殖方式由机器适配层决定。</summary>
public sealed record SeedProduction(string SeedId, string Genome)
{
    /// <summary>由种子来源反查产物。只有完全没有绑定数据时才采用作物初始模板。</summary>
    public static SeedProduction? FromHarvest(GenomeBinding binding, string harvestId, string? stored,
        string? fallbackSeed, Func<string, string?> harvestForSeed)
    {
        if (stored == null)
        {
            if (string.IsNullOrWhiteSpace(fallbackSeed)) return null;
            stored = binding.Initial(fallbackSeed);
        }
        if (!binding.TryDecodeViable(stored, out var genome))
            return null;
        string? expected = harvestForSeed(genome.SourceId);
        if (expected != harvestId && expected != "(O)" + harvestId)
            return null;
        return new SeedProduction(genome.SourceId, binding.Encode(genome));
    }

    /// <summary>识别复用制种方法、保留制种机名称或由玩家登记的机器，兼容限定 ID。</summary>
    public static bool IsMaker(string machineId, string? outputMethod, string[]? extraIds)
    {
        string id = machineId.StartsWith("(BC)", StringComparison.Ordinal) ? machineId[4..] : machineId;
        static bool Named(string name) => name.Replace("_", "").Replace("-", "").Replace(" ", "")
            .Contains("SeedMaker", StringComparison.OrdinalIgnoreCase);
        return id == "25" || Named(id) || (outputMethod != null && Named(outputMethod))
            || (extraIds != null && (extraIds.Contains(id) || extraIds.Contains("(BC)" + id)));
    }

    /// <summary>不同 ID 的机器可按收获物到对应种子的配方识别，特殊随机产物只在制种机中纠正。</summary>
    public static bool HandlesOutput(bool maker, string inputId, string outputId, string? outputHarvest)
    {
        if (maker && outputId is "770" or "MixedFlowerSeeds" or "499")
            return true;
        if (outputHarvest == null || (!maker && inputId == outputId)) return false;
        return outputHarvest == inputId || outputHarvest == "(O)" + inputId;
    }
}
