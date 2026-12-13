using System.Text.Json;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Tests;

/// <summary>每次读取独立的默认配置，避免测试之间共享可变数据。</summary>
internal static class TestConfig
{
    internal static GeneticsConfig Load() => JsonSerializer.Deserialize<GeneticsConfig>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "genetics.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })
        ?? throw new InvalidDataException("genetics.json 不能为空。");
}
