namespace StardewGenetics.Core.Data;

/// <summary>
/// 倍性定义。
/// </summary>
public sealed class PloidyDefinition
{
    /// <summary>
    /// 染色体组数量。
    /// 例如二倍体为2，三倍体为3。
    /// </summary>
    public int Level { get; set; } = 2;

    public void Validate()
    {
        if (Level < 1)
            throw new InvalidOperationException(
                "Ploidy level must be at least 1.");
    }
}