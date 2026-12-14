using System.Text.Json;

namespace StardewGenetics.Persistence;

/// <summary>普通遗传物品的独立快照，保留全部附加数据而非仅保存基因型。</summary>
public sealed record GeneBankSnapshot(string QualifiedItemId, int Quality, Dictionary<string,string> Metadata)
{
    /// <summary>以稳定键顺序保存原始字段，不解析或重写遗传内容。</summary>
    public string Encode() => JsonSerializer.Serialize(new GeneBankSnapshot(QualifiedItemId, Quality,
        Metadata.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value)));

    /// <summary>校验快照格式；游戏层仍需验证实际物品类型和完整恢复能力。</summary>
    public static bool TryDecode(string raw, out GeneBankSnapshot? snapshot)
    {
        snapshot = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            using var document = JsonDocument.Parse(raw);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                !UniqueProperties(root) || root.EnumerateObject().Count() != 3 ||
                !root.TryGetProperty("QualifiedItemId", out _) ||
                !root.TryGetProperty("Quality", out _) ||
                !root.TryGetProperty("Metadata", out var metadata) ||
                metadata.ValueKind != JsonValueKind.Object || !UniqueProperties(metadata))
                return false;
            var value = JsonSerializer.Deserialize<GeneBankSnapshot>(raw);
            if (value is not { QualifiedItemId.Length: > 3, Metadata: not null } ||
                !value.QualifiedItemId.StartsWith("(O)", StringComparison.Ordinal) ||
                value.Quality < 0 || value.Metadata.Any(p => string.IsNullOrEmpty(p.Key) || p.Value == null))
                return false;
            snapshot = value;
            return true;
        }
        catch (JsonException) { return false; }
    }
    private static bool UniqueProperties(JsonElement element)
    {
        var names = new HashSet<string>(StringComparer.Ordinal);
        return element.EnumerateObject().All(property => names.Add(property.Name));
    }
}
