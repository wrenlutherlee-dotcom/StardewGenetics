using System.Text.Json;

namespace StardewGenetics;

// 存档、配置与工程操作继续使用原始标识，只有展示时才查表。
internal static class L
{
    internal static Func<string,string>? Lookup;
    private static readonly Dictionary<string,string> Chinese = ReadDefaults();
    private static readonly Dictionary<string,string> Labels = Chinese
        .Where(p => p.Key.StartsWith("ui.") && !p.Value.Contains('{'))
        .ToDictionary(p => p.Value, p => p.Key, StringComparer.Ordinal);

    private static Dictionary<string,string> ReadDefaults()
    {
        using var stream = typeof(L).Assembly.GetManifestResourceStream("translations.zh")!;
        return JsonSerializer.Deserialize<Dictionary<string,string>>(stream)!;
    }

    internal static string Label(string raw) => Labels.TryGetValue(raw, out var key) ? T(key) : raw;

    internal static string T(string key, params object?[] args)
    {
        string template = Lookup?.Invoke(key) ?? Chinese[key];
        if (args.Length == 0) return template;
        try { return string.Format(template, args); }
        catch (FormatException) { return string.Format(Chinese[key], args); }
    }
}
