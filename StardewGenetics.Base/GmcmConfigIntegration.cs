using StardewModdingAPI;

namespace StardewGenetics.Base;

/// <summary>
/// Minimal optional Generic Mod Config Menu API surface implemented by the local
/// GMCM boundary. SMAPI maps this public interface to the loaded GMCM mod API.
/// </summary>
public interface IGenericModConfigMenuApi
{
    void Register(IManifest mod,Action reset,Action save,bool titleScreenOnly=false);
    void AddSectionTitle(IManifest mod,Func<string> text,Func<string>? tooltip=null);
    void AddBoolOption(IManifest mod,Func<bool> getValue,Action<bool> setValue,Func<string> name,
        Func<string>? tooltip=null,string? fieldId=null);
    void AddKeybind(IManifest mod,Func<SButton> getValue,Action<SButton> setValue,Func<string> name,
        Func<string>? tooltip=null,string? fieldId=null);
}

/// <summary>
/// Optional Generic Mod Config Menu adapter. GMCM is never a dependency and is never
/// referenced as an assembly: when it is not installed, Base continues to use the
/// existing SMAPI config.json read/write path unchanged. Only player-adjustable
/// existing BaseConfig options are exposed; the developer diagnostics gate and the
/// internal tasting capacity limit stay hidden. Difficulty remains host-authoritative
/// save state and is intentionally not exposed here.
/// </summary>
internal static class GmcmConfigIntegration
{
    internal const string ApiModId="spacechase0.GenericModConfigMenu";
    private const string SectionPreferences="gmcm.section.preferences";
    private static bool registrationAttempted;

    /// <summary>
    /// Register the optional config menu once. Any missing API or registration error
    /// is logged without affecting Base initialization or config.json behavior.
    /// </summary>
    internal static void TryRegister(IModHelper helper,IManifest manifest,BaseConfig config,
        IMonitor monitor)
    {
        ArgumentNullException.ThrowIfNull(helper);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(monitor);
        if(registrationAttempted)return;
        registrationAttempted=true;
        try
        {
            if(helper.ModRegistry.Get(ApiModId)==null)
            {
                monitor.Log(
                    "Generic Mod Config Menu was not detected; config.json remains the active settings source.",
                    LogLevel.Trace);
                return;
            }
            var api=helper.ModRegistry.GetApi<IGenericModConfigMenuApi>(ApiModId);
            if(api==null)
            {
                monitor.Log(
                    "Generic Mod Config Menu is loaded but its config API is unavailable; config.json remains the active settings source.",
                    LogLevel.Trace);
                return;
            }

            Func<string,Func<string>> text=key=>()=>helper.Translation.Get(key).ToString();
            api.Register(manifest,
                ()=>config.ResetExposedPreferences(),
                ()=>SaveConfig(helper,config,monitor));
            api.AddSectionTitle(manifest,text(SectionPreferences),
                text("gmcm.section.preferences.tooltip"));
            api.AddKeybind(manifest,
                ()=>GmcmKeyNames.Parse(config.OpenCodexKey,BaseConfig.DefaultOpenCodexKey),
                value=>config.OpenCodexKey=GmcmKeyNames.Format(value),
                text("gmcm.open-codex.name"),text("gmcm.open-codex.tooltip"),"OpenCodexKey");
            api.AddKeybind(manifest,
                ()=>GmcmKeyNames.Parse(config.InspectKey,BaseConfig.DefaultInspectKey),
                value=>config.InspectKey=GmcmKeyNames.Format(value),
                text("gmcm.inspect.name"),text("gmcm.inspect.tooltip"),"InspectKey");
            api.AddKeybind(manifest,
                ()=>GmcmKeyNames.Parse(config.OpenGeneBankKey,BaseConfig.DefaultOpenGeneBankKey),
                value=>config.OpenGeneBankKey=GmcmKeyNames.Format(value),
                text("gmcm.open-bank.name"),text("gmcm.open-bank.tooltip"),"OpenGeneBankKey");
            api.AddKeybind(manifest,
                ()=>GmcmKeyNames.Parse(config.UprootKey,BaseConfig.DefaultUprootKey),
                value=>config.UprootKey=GmcmKeyNames.Format(value),
                text("gmcm.uproot-key.name"),text("gmcm.uproot-key.tooltip"),"UprootKey");
            api.AddKeybind(manifest,
                ()=>GmcmKeyNames.Parse(config.UprootModifier,BaseConfig.DefaultUprootModifier),
                value=>config.UprootModifier=GmcmKeyNames.Format(value),
                text("gmcm.uproot-modifier.name"),text("gmcm.uproot-modifier.tooltip"),"UprootModifier");
            api.AddBoolOption(manifest,
                ()=>config.ShowGeneticTooltips,value=>config.ShowGeneticTooltips=value,
                text("gmcm.show-tooltips.name"),text("gmcm.show-tooltips.tooltip"),"ShowGeneticTooltips");
            api.AddBoolOption(manifest,
                ()=>config.ShowInspectHints,value=>config.ShowInspectHints=value,
                text("gmcm.show-inspect-hints.name"),text("gmcm.show-inspect-hints.tooltip"),"ShowInspectHints");
            api.AddBoolOption(manifest,
                ()=>config.ShowTastingFeedback,value=>config.ShowTastingFeedback=value,
                text("gmcm.show-tasting-feedback.name"),text("gmcm.show-tasting-feedback.tooltip"),
                "ShowTastingFeedback");
            monitor.Log(
                "Optional Generic Mod Config Menu integration registered using existing BaseConfig.",
                LogLevel.Trace);
        }
        catch(Exception ex)
        {
            monitor.Log(
                $"Generic Mod Config Menu registration failed; config.json remains the active settings source: {ex.GetType().Name}: {ex.Message}",
                LogLevel.Warn);
        }
    }

    /// <summary>Normalize and persist the existing BaseConfig object through SMAPI config.json.</summary>
    internal static void SaveConfig(IModHelper helper,BaseConfig config,IMonitor monitor)
    {
        try
        {
            config.Normalize();
            helper.WriteConfig(config);
        }
        catch(Exception ex)
        {
            monitor.Log(
                $"Could not save Base config; continuing with in-memory settings: {ex.GetType().Name}: {ex.Message}",
                LogLevel.Warn);
        }
    }
}

/// <summary>Convert BaseConfig key names to and from GMCM SButton values.</summary>
internal static class GmcmKeyNames
{
    internal static SButton Parse(string? configured,string fallback)
    {
        if(Enum.TryParse<SButton>(string.IsNullOrWhiteSpace(configured)?fallback:configured.Trim(),
            true,out var button)&&Enum.IsDefined(typeof(SButton),button))
            return button;
        return Enum.TryParse<SButton>(fallback,true,out var defaultValue)?defaultValue:SButton.None;
    }

    internal static string Format(SButton button)=>button==SButton.None?"None":button.ToString();
}
