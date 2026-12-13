using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Persistence;

/// <summary>单个结果周期的固定授粉结果。空记录表示尚未尝试，空子代表示未结籽。</summary>
public sealed record Pollination(int Version, string Method, string First, string Second, BreedingResult? Result, string? Seed)
{
    /// <summary>在同一份记录里固定双亲和受精结果，收获时只读取快照。</summary>
    public static Pollination Capture(GeneticsService service, GenomeBinding binding, string method,
        GenomeData first, string firstFamily, GenomeData second, string secondFamily)
    {
        var result = service.TryBreed(first, second, out var seed);
        return new(1, method, firstFamily, secondFamily, result, seed == null ? null : binding.Encode(seed));
    }

    /// <summary>只有缺少字段的旧植株或新周期能进行首次抽取，未知版本和损坏记录都不重抽。</summary>
    public static string Resolve(string? existing, Func<Pollination> attempt) =>
        existing ?? JsonSerializer.Serialize(attempt());

    /// <summary>只解码已知版本。</summary>
    public static Pollination? Read(string raw)
    {
        try { return JsonSerializer.Deserialize<Pollination>(raw) is { Version: 1 } state ? state : null; }
        catch (JsonException) { return null; }
    }
}
