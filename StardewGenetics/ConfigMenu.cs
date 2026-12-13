using StardewModdingAPI;

namespace StardewGenetics;

/// <summary>供 SMAPI 映射的公共接口，仅声明本模组使用的 GMCM 功能。</summary>
public interface IConfigMenu
{
    /// <summary>注册配置菜单以及重置和保存操作。</summary>
    void Register(IManifest mod, Action reset, Action save, bool titleScreenOnly = false);
    /// <summary>添加开关选项。</summary>
    void AddBoolOption(IManifest mod, Func<bool> getValue, Action<bool> setValue, Func<string> name,
        Func<string>? tooltip = null, string? fieldId = null);
    /// <summary>添加带有固定选项的下拉列表。</summary>
    void AddTextOption(IManifest mod, Func<string> getValue, Action<string> setValue, Func<string> name,
        Func<string>? tooltip = null, string[]? allowedValues = null, Func<string,string>? formatAllowedValue = null,
        string? fieldId = null);
    /// <summary>添加整数选项。</summary>
    void AddNumberOption(IManifest mod, Func<int> getValue, Action<int> setValue, Func<string> name,
        Func<string>? tooltip = null, int? min = null, int? max = null, int? interval = null,
        Func<int,string>? formatValue = null, string? fieldId = null);
    /// <summary>添加单键绑定选项。</summary>
    void AddKeybind(IManifest mod, Func<SButton> getValue, Action<SButton> setValue, Func<string> name,
        Func<string>? tooltip = null, string? fieldId = null);
}

internal static class ConfigMenu
{
    internal static void Register(ModEntry mod)
    {
        const string menuId = "spacechase0.GenericModConfigMenu";
        if (!mod.Helper.ModRegistry.IsLoaded(menuId)) return;
        var api = mod.Helper.ModRegistry.GetApi<IConfigMenu>(menuId);
        if (api == null) return;
        var id = mod.ModManifest;
        ModConfig Current() => mod.Settings;
        var reset = new List<Action>();
        api.Register(id, () => reset.ForEach(action => action()), () =>
        {
            mod.Helper.WriteConfig(Current());
            Game.CropBinding.RefreshOptions(mod);
        });
        var defaults = new ModConfig { ResearchCenterKey = "F8" };
        void Toggle(string key, Func<ModConfig,bool> read, Action<ModConfig,bool> write)
        {
            api.AddBoolOption(id, () => read(Current()), value => write(Current(), value), () => L.T(key));
            reset.Add(() => write(Current(), read(defaults)));
        }
        void Number(string key, Func<ModConfig,int> read, Action<ModConfig,int> write, int min, int max)
        {
            api.AddNumberOption(id, () => read(Current()), value => write(Current(), value), () => L.T(key), null, min, max, 1);
            reset.Add(() => write(Current(), read(defaults)));
        }
        void Key(string key, Func<ModConfig,string?> read, Action<ModConfig,string> write)
        {
            api.AddKeybind(id, () => Enum.TryParse<SButton>(read(Current()), true, out var button) ? button : SButton.None,
                value => write(Current(), value.ToString()), () => L.T(key), () => L.T("config.keys-help"));
            reset.Add(() => write(Current(), read(defaults)!));
        }
        string ModeName(string value) => L.T("config.mode-" + value.ToLowerInvariant());
        api.AddTextOption(id, () => Current().Difficulty, v => Current().Difficulty = v, () => L.T("config.difficulty"),
            () => L.T("config.difficulty-help"), EffectiveSettings.Modes, ModeName);
        api.AddTextOption(id, () => Current().CustomBase, v => Current().CustomBase = v, () => L.T("config.custom-base"),
            () => L.T("config.custom-help"), EffectiveSettings.Presets, ModeName);
        reset.Add(() => { Current().Difficulty = defaults.Difficulty; Current().CustomBase = defaults.CustomBase; });
        Key("config.uproot", c => c.UprootKey, (c,v) => c.UprootKey = v);
        Key("config.research", c => c.ResearchCenterKey, (c,v) => c.ResearchCenterKey = v);
        Toggle("config.traits", c => c.ShowPhenotype, (c,v) => c.ShowPhenotype = v);
        Toggle("config.ignore-coordinates", c => c.IgnoreCoordinates ?? false, (c,v) => c.IgnoreCoordinates = v);
        Number("config.chromosome-limit", c => c.MaxMissingChromosomes ?? 0, (c,v) => c.MaxMissingChromosomes = v, 0, 32);
        Toggle("config.genes", c => c.ShowGenotype, (c,v) => c.ShowGenotype = v);
        Number("config.age", c => c.UprootDays, (c,v) => c.UprootDays = v, 1, 28);
        Number("config.days", c => c.SeedlingDays, (c,v) => c.SeedlingDays = v, 0, 28);
        Number("config.nursery-fee", c => c.NurseryFee, (c,v) => c.NurseryFee = v, 1, 9999);
        Number("config.cost", c => c.SelfCost, (c,v) => c.SelfCost = v, 1, 999);
        Toggle("config.self", c => c.Pollination.Self, (c,v) => c.Pollination.Self = v);
        Toggle("config.cross", c => c.Pollination.Cross, (c,v) => c.Pollination.Cross = v);
        Number("config.radius", c => c.Pollination.Radius, (c,v) => c.Pollination.Radius = v, 0, 16);
        Number("config.chance", c => (int)Math.Round(c.Pollination.Chance * 100), (c,v) => c.Pollination.Chance = v / 100d, 0, 100);
    }
}
