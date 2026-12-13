using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Persistence;

/// <summary>保存登记时的名称、日期和规范化基因组。</summary>
public sealed record Variety(string Name, string Date, string Genome, string? Family = null);

/// <summary>玩家个人的品系收藏和委托进度。</summary>
public sealed class BreedingJournal
{
    /// <summary>按首次登记顺序保存品系。</summary>
    public List<Variety> Entries { get; init; } = new();
    /// <summary>保存已交付的委托编号。</summary>
    public HashSet<string> Completed { get; init; } = new();

    /// <summary>仅缺少存档时创建空记录，损坏的数据由调用方保留。</summary>
    public static BreedingJournal? Read(string? raw)
    {
        if (raw == null) return new();
        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty(nameof(Entries), out _)
                || !root.TryGetProperty(nameof(Completed), out _)) return null;
            var journal = root.Deserialize<BreedingJournal>();
            return journal?.Completed != null && journal.Entries != null &&
                journal.Entries.All(e => e?.Name != null && e.Date != null && e.Genome != null)
                ? journal : null;
        }
        catch (JsonException) { return null; }
    }

    /// <summary>同一家系的等价品系仅保留首次登记，返回其页码索引。</summary>
    public int Register(GenomeBinding binding, GenomeData genome, string name, string date, string? family = null)
    {
        string encoded = binding.Encode(genome);
        int index = Entries.FindIndex(e => e.Family == family && binding.CanStack(e.Genome, encoded));
        if (index >= 0) return index;
        Entries.Add(new(name, date, encoded, family));
        return Entries.Count - 1;
    }

    /// <summary>核对季节、来源和实际遗传效果，同一周期只结算一次。</summary>
    public bool TryComplete(BreedingOrder order, GeneticsService genetics, GenomeData genome, OrderDate? date = null)
    {
        return order.Available(date) && order.Accepts(genetics, genome) && Completed.Add(order.CompletionKey(date));
    }
}
