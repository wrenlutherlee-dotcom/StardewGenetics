using System.Text.Json;
using System.Text.RegularExpressions;

namespace StardewGenetics.Tests;

/// <summary>取苗年龄、旧配置升级和双语资源回归。</summary>
public sealed class LocalizationAndNurseryTests
{
    /// <summary>SMAPI 只为程序集外可见的接口生成模组 API 代理。</summary>
    [Fact]
    public void ConfigMenuApiIsPublic()
    {
        Assert.True(typeof(IConfigMenu).IsInterface);
        Assert.True(typeof(IConfigMenu).IsVisible);
    }

    /// <summary>阶段天数含肥料缩减，成熟占位和再生倒计时不计入苗龄。</summary>
    [Fact]
    public void GrowthUsesActualPhases()
    {
        int[] phases = { 1, 0, 3, 99999 };
        var options = new ModConfig { UprootDays = 0 };
        Assert.False(options.CanUproot(ModConfig.GrowthDays(phases, 0, 0, false)));
        Assert.True(options.CanUproot(ModConfig.GrowthDays(phases, 2, 0, false)));
        options.UprootDays = 3;
        Assert.False(options.CanUproot(ModConfig.GrowthDays(phases, 2, 1, false)));
        Assert.True(options.CanUproot(ModConfig.GrowthDays(phases, 2, 2, false)));
        Assert.Equal(4, ModConfig.GrowthDays(phases, 3, 7, true));
    }

    /// <summary>旧配置补写新键，保留自定义制种、科研键与半径。</summary>
    [Fact]
    public void SettingsUpgradeOnce()
    {
        var options = JsonSerializer.Deserialize<ModConfig>(
            "{\"ReproductionVersion\":2,\"ResearchCenterKey\":\"F9\",\"SeedMakerMode\":\"Self\",\"Pollination\":{\"Radius\":4}}")!;
        Assert.True(options.ApplyTo(TestConfig.Load()));
        Assert.Equal("MouseRight", options.UprootKey);
        Assert.Equal("LeftShift", options.UprootModifier);
        Assert.Equal("F8", options.GeneBankKey);
        Assert.Equal("PlacedTerminal", options.GeneBankAccess);
        Assert.Equal("F9", options.ResearchCenterKey);
        Assert.Equal(1, options.UprootDays);
        Assert.Equal(4, options.Pollination.Radius);
        Assert.False(options.Clones("745"));
        options.UprootKey = "None";
        options.UprootDays = 4;
        var saved = JsonSerializer.Deserialize<ModConfig>(JsonSerializer.Serialize(options))!;
        Assert.False(saved.ApplyTo(TestConfig.Load()));
        Assert.Equal("None", saved.UprootKey);
        Assert.Equal(4, saved.UprootDays);
    }

    /// <summary>旧默认快捷键仅迁移一次，之后保留玩家显式配置。</summary>
    [Fact]
    public void ShortcutDefaultsMigrateOnce()
    {
        var options = new ModConfig { ResearchCenterKey = "F8", UprootKey = "F7" };
        Assert.True(options.ApplyTo(TestConfig.Load()));
        Assert.Equal("F7", options.ResearchCenterKey);
        Assert.Equal("MouseRight", options.UprootKey);
        options.ResearchCenterKey = "F8";
        options.UprootKey = "F7";
        Assert.False(options.ApplyTo(TestConfig.Load()));
        Assert.Equal("F8", options.ResearchCenterKey);
        Assert.Equal("F7", options.UprootKey);
    }

    /// <summary>发布输出中的中英文键和参数必须一致，并能实际格式化。</summary>
    [Fact]
    public void LanguagesMatch()
    {
        static Dictionary<string,string> Read(string lang) => JsonSerializer.Deserialize<Dictionary<string,string>>(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "i18n", lang + ".json")))!;
        var en = Read("default");
        var zh = Read("zh");
        Assert.Equal(en.Keys.OrderBy(k => k), zh.Keys.OrderBy(k => k));
        Assert.Contains("config.uproot", en.Keys);
        Assert.Contains("ui.experimental-seedling", en.Keys);
        static string[] Tokens(string value) => Regex.Matches(value, @"\{\d+[^}]*\}").Select(m => m.Value).OrderBy(x => x).ToArray();
        var args = Enumerable.Range(0, 12).Cast<object>().ToArray();
        foreach (var (key, value) in en)
        {
            Assert.Equal(Tokens(value), Tokens(zh[key]));
            Assert.False(string.IsNullOrWhiteSpace(string.Format(value, args)));
            Assert.False(string.IsNullOrWhiteSpace(string.Format(zh[key], args)));
            Assert.DoesNotMatch("[一-龥]", value);
        }
    }
}
