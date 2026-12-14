namespace StardewGenetics.Core.Contracts;

/// <summary>材料类别不决定其是否可存活或可受精。</summary>
public enum GeneticMaterialKind { Individual, Gamete }

/// <summary>只保存稳定等位基因 ID；同一染色体上的副本索引保留连锁相位。</summary>
public sealed record GeneticMaterial(
    GeneticIdentity Identity,
    GeneticMaterialKind Kind,
    int Ploidy,
    IReadOnlyDictionary<int, int> Chromosomes,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Genes)
{
    /// <summary>稀疏位点的副本索引，与等位基因列表逐项对应。</summary>
    public IReadOnlyDictionary<string,IReadOnlyList<int>> CopyIndices { get; init; } =
        new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<int>>(
            new Dictionary<string,IReadOnlyList<int>>());
}

/// <summary>持久化格式版本与遗传结构版本分别管理。</summary>
public sealed record GeneticRecord(int DataVersion, GeneticMaterial Material, LineageReference? Lineage = null)
{
    public string? MaterialId { get; init; }
    public GeneticAnnotations Annotations { get; init; } = new();
}

/// <summary>引用家系节点而非内嵌全部祖先；未知世代用 null。</summary>
public sealed record LineageReference(string FamilyId, string? NodeId, int? Generation, LineageStatus Status);

public enum LineageStatus { Known, Mixed, Unknown }
