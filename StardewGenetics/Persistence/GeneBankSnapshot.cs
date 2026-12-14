using System.Text.Json;
using System.Text.Json.Serialization;

namespace StardewGenetics.Persistence;

/// <summary>原版染色物品的颜色和图层绘制方式。</summary>
public sealed record GeneBankTint(uint PackedColor, bool SameSpriteIndex);

/// <summary>遗传物品的独立快照，保留附加数据及原版染色状态。</summary>
public sealed record GeneBankSnapshot(string QualifiedItemId, int Quality, Dictionary<string,string> Metadata)
{
    /// <summary>仅染色物品保存此字段，旧快照保持原样。</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public GeneBankTint? Tint { get; init; }

    internal const string FamilyKey = "StardewGenetics.Core/Family1";
    internal const string OriginKey = "StardewGenetics.Core/Origin";
    internal const string GenomeKey = "StardewGenetics.Core/Genome";

    // 遗传等价由游戏层校验。日志按物品、品质和其余元数据对账。
    internal static string? MixKey(string raw)
    {
        if (!TryDecode(raw, out var snapshot) || snapshot == null ||
            !snapshot.Metadata.Remove(GenomeKey)) return null;
        snapshot.Metadata.Remove(FamilyKey);
        snapshot.Metadata.Remove(OriginKey);
        return snapshot.Encode();
    }

    internal static bool IsMixedReplacement(string before, string after)
    {
        if (!TryDecode(before, out var first) || first == null ||
            !TryDecode(after, out var last) || last == null ||
            !first.Metadata.ContainsKey(GenomeKey) ||
            last.Metadata.GetValueOrDefault(FamilyKey) is not (FamilyStack.Mixed or FamilyStack.Unknown) ||
            last.Metadata.GetValueOrDefault(OriginKey) != "fixed") return false;
        first.Metadata[FamilyKey] = last.Metadata[FamilyKey];
        first.Metadata[OriginKey] = "fixed";
        return first.Encode() == last.Encode();
    }

    /// <summary>以稳定键顺序保存原始字段，不解析或重写遗传内容。</summary>
    public string Encode() => JsonSerializer.Serialize(this with
    {
        Metadata = Metadata.OrderBy(p => p.Key, StringComparer.Ordinal).ToDictionary(p => p.Key, p => p.Value)
    });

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
                !UniqueProperties(root) ||
                !root.TryGetProperty("QualifiedItemId", out _) ||
                !root.TryGetProperty("Quality", out _) ||
                !root.TryGetProperty("Metadata", out var metadata) ||
                metadata.ValueKind != JsonValueKind.Object || !UniqueProperties(metadata))
                return false;
            bool hasTint = root.TryGetProperty("Tint", out var tint);
            if (root.EnumerateObject().Count() != (hasTint ? 4 : 3) ||
                hasTint && (tint.ValueKind != JsonValueKind.Object || !UniqueProperties(tint) ||
                    tint.EnumerateObject().Count() != 2 || !tint.TryGetProperty("PackedColor", out _) ||
                    !tint.TryGetProperty("SameSpriteIndex", out _))) return false;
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
