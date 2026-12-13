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
