using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;
using StardewGenetics.Game;
using StardewGenetics.Persistence;

namespace StardewGenetics.Tests;

/// <summary>覆盖工作台材料、命名及在已有存档中新增作物模板的行为。</summary>
public sealed class WorkbenchTests
{
    private static GeneticsConfig Load() => JsonSerializer.Deserialize<GeneticsConfig>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "genetics.json")),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true, ReadCommentHandling = JsonCommentHandling.Skip })!;

    /// <summary>仅新增使用已有位点的作物时不影响已保存个体和配子。</summary>
    [Fact]
    public void AddingCropPreservesExistingDataAndUsesNewTemplate()
    {
        const string id = "Example.CustomSeed";
        var config = Load();
        config.AbnormalSegregationChance = 0;
        var previous = new GeneticsService(config);
        var stored = new GenomeBinding(previous);
        var existing = stored.Initial("745");
        var fallback = stored.Initial(id);
        var gamete = new GameteBinding(previous).Encode(previous.ExtractGamete(previous.CreateInitialGenome("745")));
        config.Crops.Add(id, config.Crops["472"]);
        var current = new GeneticsService(config);
        Assert.Equal(previous.SchemaId, current.SchemaId);
        var loaded = new GenomeBinding(current);
        Assert.True(loaded.CanPlant("745", existing));
        Assert.True(loaded.CanPlant(id, fallback));
        Assert.Equal(fallback, loaded.Upgrade(fallback));
        Assert.NotEqual(fallback, loaded.Initial(id));
        Assert.True(new GameteBinding(current).TryDecode(gamete, out var recovered));
        Assert.True(current.ValidateGamete(recovered));
        Assert.True(loaded.TryDecode(loaded.Initial(id), out var seed));
        Assert.Equal(id, seed.SourceId);
        Assert.True(seed.IsSameGenotype(current.CreateInitialGenome("472")));
    }

    /// <summary>在未装模组的阶段原文保持不变时，恢复后可复用收获缓存和配子。</summary>
    [Fact]
    public void RetainedMetadataSurvivesReinitialization()
    {
        var service = new GeneticsService(Load());
        var binding = new GenomeBinding(service);
        var mother = binding.Initial("472");
        var pending = binding.PrepareHarvest("472", mother, null)!;
        var data = new Dictionary<string, string> { ["Genome"] = mother, ["PendingHarvest"] = pending,
            ["Label"] = "春一号", ["Gamete"] = new GameteBinding(service).Encode(service.ExtractGamete(service.CreateInitialGenome("472"))) };
        var after = JsonSerializer.Deserialize<Dictionary<string, string>>(JsonSerializer.Serialize(data))!;
        var reloaded = new GeneticsService(Load(), new NoRoll());
        var restored = new GenomeBinding(reloaded);
        Assert.Equal(pending, restored.PrepareHarvest("472", after["Genome"], after["PendingHarvest"]));
        Assert.Equal("春一号", after["Label"]);
        Assert.True(new GameteBinding(reloaded).TryDecode(after["Gamete"], out _));
    }

    /// <summary>预览兼容性不产生子代或抽取随机数。</summary>
    [Fact]
    public void PreviewHasNoRandomSideEffects()
    {
        var config = Load();
        config.AbnormalSegregationChance = 0;
        var source = new GeneticsService(config);
        var service = new GeneticsService(config, new NoRoll());
        var a = source.ExtractGamete(source.CreateInitialGenome("472"));
        var b = source.ExtractGamete(source.CreateInitialGenome("745"));
        Assert.True(service.CanCombineGametes(a, a));
        Assert.False(service.CanCombineGametes(a, b));
        b.SourceId = a.SourceId;
        b.Genes.Remove("Yield");
        Assert.False(service.CanCombineGametes(a, b));
        Assert.False(service.TryCombineGametes(a, b, out _));
    }

    /// <summary>完整分离需要两个不同输出位置，空间不足不扣料。</summary>
    [Theory]
    [InlineData(1, 0, 3, 0, 1)]
    [InlineData(2, 0, 0, 1, 2)]
    [InlineData(1, 1, 1, -1, -1)]
    [InlineData(2, 0, 3, -1, -1)]
    [InlineData(0, 0, 0, -1, -1)]
    public void SegregationReservesBothOutputs(int a, int b, int c, int first, int second)
    {
        int[] stacks = { a, b, c };
        Assert.Equal(first >= 0, BreedingSlots.TrySeparate(stacks, 0, out var plan, out int extra));
        if (first >= 0)
            Assert.Equal(first, plan.Output);
        Assert.Equal(second, extra);
        Assert.Equal(new[] { a, b, c }, stacks);
    }

    /// <summary>空名称可重置，拒绝控制符、物品标记和超长名称。</summary>
    [Theory]
    [InlineData("  春一号 ", true, "春一号")]
    [InlineData("  ", true, "")]
    [InlineData("a\nb", false, null)]
    [InlineData("[472]", false, null)]
    [InlineData("12345678901234567", false, null)]
    public void Naming(string value, bool valid, string? expected)
    {
        Assert.Equal(valid, BreedingSlots.TryLabel(value, out string name));
        if (valid) Assert.Equal(expected, name);
    }

    private sealed class NoRoll : Random
    {
        public override double NextDouble() => throw new InvalidOperationException();
    }
}