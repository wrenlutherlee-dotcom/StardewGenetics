using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Persistence;

/// <summary>游戏世界日期，用于判断育种委托的开放季节和领奖周期。</summary>
public readonly record struct OrderDate(string Season, int Year, int Day);

/// <summary>一份可配置的育种委托。所有已列出的遗传性状均须达标。</summary>
public sealed record BreedingOrder
{
    internal const string FileName = "breeding-orders.json";
    private static readonly string[] SeasonsAllowed = { "spring", "summer", "fall", "winter" };
    private static readonly Dictionary<string, string> Names = new()
    {
        ["GrowthRate"] = "生长缩短", ["RegrowthRate"] = "再生缩短", ["Yield"] = "额外产量",
        ["Quality"] = "品质保底", ["Value"] = "售价加成", ["Nutrition"] = "体力恢复加成",
        ["Healing"] = "生命恢复加成", ["Stability"] = "稳定性"
    };

    /// <summary>存档中永久使用的委托编号。</summary>
    public string Id { get; init; } = "";
    /// <summary>种子来源 ID。</summary>
    public string Source { get; init; } = "";
    /// <summary>委托人显示名。</summary>
    public string Client { get; init; } = "";
    /// <summary>作物显示名。</summary>
    public string Crop { get; init; } = "";
    /// <summary>金币奖励。</summary>
    public int Gold { get; init; }
    /// <summary>开放季节，空数组表示全年。</summary>
    public string[] Seasons { get; init; } = Array.Empty<string>();
    /// <summary>Once、Season 或 Week。</summary>
    public string Repeat { get; init; } = "Once";
    /// <summary>性状下限，零表示必须有正向效果。</summary>
    public Dictionary<string, double> Requirements { get; init; } = new();

    internal static readonly string Template = ReadTemplate();
    private static string ReadTemplate()
    {
        using var reader = new StreamReader(typeof(BreedingOrder).Assembly.GetManifestResourceStream(FileName)!);
        return reader.ReadToEnd();
    }

    /// <summary>随模组提供的默认委托。</summary>
    public static IReadOnlyList<BreedingOrder> All { get; } = Parse(Template, error => throw new InvalidDataException(error));

    /// <summary>解析配置，单项错误不影响其他委托。格式损坏时交由加载方保留旧表。</summary>
    public static IReadOnlyList<BreedingOrder> Parse(string json, Action<string> warn)
    {
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions
            { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        if (doc.RootElement.ValueKind != JsonValueKind.Array) throw new JsonException(L.T("ui.expected-an-order-array"));
        var orders = new List<BreedingOrder>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int position = 0;
        foreach (var row in doc.RootElement.EnumerateArray())
        {
            position++;
            try
            {
                if (row.ValueKind != JsonValueKind.Object) throw new JsonException(L.T("ui.expected-an-object"));
                foreach (var field in row.EnumerateObject())
                    if (field.Name is not ("Id" or "Source" or "Client" or "Crop" or "Gold" or "Seasons" or "Repeat" or "Requirements"))
                        throw new JsonException(L.T("ui.unknown-field", field.Name));
                var order = row.Deserialize<BreedingOrder>()!;
                order.Validate();
                if (!seen.Add(order.Id)) throw new JsonException(L.T("ui.duplicate-id", order.Id));
                orders.Add(order);
            }
            catch (JsonException ex) { warn(L.T("ui.entry-skipped", position, ex.Message)); }
        }
        return orders;
    }

    private void Validate()
    {
        if (new[] { Id, Source, Client, Crop }.Any(v => string.IsNullOrWhiteSpace(v) || v.Trim() != v || v.Any(char.IsControl))
            || Id.Contains('@') || Gold <= 0)
            throw new JsonException(L.T("ui.verify-id-source-client-crop-and"));
        if (Seasons == null || Seasons.Any(s => !SeasonsAllowed.Contains(s, StringComparer.OrdinalIgnoreCase))
            || Repeat is not ("Once" or "Season" or "Week"))
            throw new JsonException(L.T("ui.invalid-seasons-or-repeat-for", Id));
        if (Requirements == null || Requirements.Count == 0) throw new JsonException(L.T("ui.missing-traits-for", Id));
        foreach (var (key, value) in Requirements)
            if (!Names.ContainsKey(key) || !double.IsFinite(value) || value < 0
                || key == "Quality" && (value > 3 || value != Math.Truncate(value))
                || key == "Stability" && value > 1
                || key is "GrowthRate" or "RegrowthRate" && value > .8)
                throw new JsonException(L.T("ui.invalid-trait-or-minimum-for", Id, key));
    }

    /// <summary>当前季节能否交付。未传日期仅用于全年一次性委托。</summary>
    public bool Available(OrderDate? date) => date is { } d
        ? d.Year > 0 && d.Day is >= 1 and <= 28 && SeasonsAllowed.Contains(d.Season, StringComparer.OrdinalIgnoreCase)
            && (Seasons.Length == 0 || Seasons.Contains(d.Season, StringComparer.OrdinalIgnoreCase))
        : Seasons.Length == 0 && Repeat == "Once";

    /// <summary>一次性委托沿用原存档编号，周期委托独立记录。</summary>
    public string CompletionKey(OrderDate? date)
    {
        if (!Available(date)) throw new ArgumentException(L.T("ui.order-currently-unavailable"), nameof(date));
        if (Repeat == "Once") return Id;
        var d = date!.Value;
        string season = $"{Id}@{d.Year}-{d.Season.ToLowerInvariant()}";
        return Repeat == "Week" ? $"{season}-{(d.Day - 1) / 7}" : season;
    }

    /// <summary>由验收条件生成界面提示。</summary>
    public string Goal()
    {
        string Describe(KeyValuePair<string, double> pair)
        {
            var (key, min) = pair;
            if (min == 0) return L.Label(Names[key]) + " > 0";
            string amount = key switch
            {
                "Quality" => new[] { "", L.T("ui.silver"), L.T("ui.gold"), L.T("ui.iridium-2") }[(int)min],
                "Yield" => L.T("ui.items-2", min),
                _ => $"{min:0.####%}"
            };
            return $"{L.Label(Names[key])} ≥ {amount}";
        }
        return $"{L.Label(Client)} · {L.Label(Crop)}\n" + string.Join("\n", Requirements.Select(Describe));
    }

    /// <summary>只检查来源及实际遗传性状，不限制等位基因组合。</summary>
    public bool Accepts(GeneticsService genetics, GenomeData genome)
    {
        if (genome.SourceId != Source || !genetics.CanSeedGerminate(genome) || Requirements.Count == 0) return false;
        var traits = genetics.GetCropTraits(genome);
        foreach (var (key, minimum) in Requirements)
        {
            double actual = key switch
            {
                "GrowthRate" => traits.Growth, "RegrowthRate" => traits.Regrowth,
                "Yield" => traits.ExtraYield, "Quality" => traits.QualityRank, "Value" => traits.Value,
                "Nutrition" => traits.Nutrition, "Healing" => traits.Healing,
                "Stability" => 1 - genetics.GetMaturityMutationChance(genome),
                _ => -1
            };
            if (actual <= 0 || actual < minimum) return false;
        }
        return true;
    }
}
