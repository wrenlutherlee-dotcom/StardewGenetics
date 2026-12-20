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
    void AddTextOption(IManifest mod,Func<string> getValue,Action<string> setValue,Func<string> name,
        Func<string>? tooltip=null,string[]? allowedValues=null,Func<string,string>? formatAllowedValue=null,
        string? fieldId=null);
    void OnFieldChanged(IManifest mod,Action<string,object> onChange);
}

/// <summary>
/// Optional Generic Mod Config Menu adapter. GMCM is never a dependency and is never
/// referenced as an assembly: when it is not installed, Base continues to use the
/// existing SMAPI config.json read/write path for local preferences, and the codex
/// keeps its existing save-level difficulty fallback controls. Only player-adjustable
/// existing BaseConfig options are written locally; the developer diagnostics gate and
/// the internal tasting capacity limit stay hidden. Research difficulty is exposed as
/// a separate save-level host-authoritative option and is never stored in BaseConfig.
/// </summary>
internal static class GmcmConfigIntegration
{
    internal const string ApiModId="spacechase0.GenericModConfigMenu";
    private const string SectionPreferences="gmcm.section.preferences";
    private const string SectionDifficulty="gmcm.section.difficulty";
    private static bool registrationAttempted;

    /// <summary>是否已在当前进程成功注册 GMCM 菜单；图鉴难度控件仅在未注册时作为安全回退显示。</summary>
    internal static bool IsRegistered {get;private set;}

    /// <summary>
    /// Register the optional config menu once. Any missing API or registration error
    /// is logged without affecting Base initialization or config.json behavior.
    /// </summary>
    internal static void TryRegister(IModHelper helper,IManifest manifest,BaseConfig config,
        IMonitor monitor,CodexRuntime? codexRuntime=null)
    {
        ArgumentNullException.ThrowIfNull(helper);
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(monitor);
        if(registrationAttempted)return;
        registrationAttempted=true;
        IsRegistered=false;
        try
        {
            if(helper.ModRegistry.Get(ApiModId)==null)
            {
                monitor.Log(
                    "Generic Mod Config Menu was not detected; config.json remains the active settings source and codex difficulty fallback stays available.",
                    LogLevel.Trace);
                return;
            }
            var api=helper.ModRegistry.GetApi<IGenericModConfigMenuApi>(ApiModId);
            if(api==null)
            {
                monitor.Log(
                    "Generic Mod Config Menu is loaded but its config API is unavailable; config.json remains the active settings source and codex difficulty fallback stays available.",
                    LogLevel.Trace);
                return;
            }

            Func<string,Func<string>> text=key=>()=>helper.Translation.Get(key).ToString();
            api.Register(manifest,
                ()=>config.ResetExposedPreferences(),
                ()=>SaveConfig(helper,config,monitor),
                false);
            api.AddSectionTitle(manifest,text(SectionPreferences),
                text("gmcm.section.preferences.tooltip"));
            api.AddKeybind(manifest,
                ()=>GmcmKeyNames.Parse(config.OpenCodexKey,BaseConfig.DefaultOpenCodexKey),
                value=>config.OpenCodexKey=GmcmKeyNames.Format(value),
                text("gmcm.open-codex.name"),text("gmcm.open-codex.tooltip"),
                GmcmConfigBindings.FieldOpenCodexKey);
            api.AddKeybind(manifest,
                ()=>GmcmKeyNames.Parse(config.InspectKey,BaseConfig.DefaultInspectKey),
                value=>config.InspectKey=GmcmKeyNames.Format(value),
                text("gmcm.inspect.name"),text("gmcm.inspect.tooltip"),
                GmcmConfigBindings.FieldInspectKey);
            api.AddKeybind(manifest,
                ()=>GmcmKeyNames.Parse(config.OpenGeneBankKey,BaseConfig.DefaultOpenGeneBankKey),
                value=>config.OpenGeneBankKey=GmcmKeyNames.Format(value),
                text("gmcm.open-bank.name"),text("gmcm.open-bank.tooltip"),
                GmcmConfigBindings.FieldOpenGeneBankKey);
            api.AddKeybind(manifest,
                ()=>GmcmKeyNames.Parse(config.UprootKey,BaseConfig.DefaultUprootKey),
                value=>config.UprootKey=GmcmKeyNames.Format(value),
                text("gmcm.uproot-key.name"),text("gmcm.uproot-key.tooltip"),
                GmcmConfigBindings.FieldUprootKey);
            api.AddKeybind(manifest,
                ()=>GmcmKeyNames.Parse(config.UprootModifier,BaseConfig.DefaultUprootModifier),
                value=>config.UprootModifier=GmcmKeyNames.Format(value),
                text("gmcm.uproot-modifier.name"),text("gmcm.uproot-modifier.tooltip"),
                GmcmConfigBindings.FieldUprootModifier);
            api.AddBoolOption(manifest,
                ()=>config.ShowGeneticTooltips,value=>config.ShowGeneticTooltips=value,
                text("gmcm.show-tooltips.name"),text("gmcm.show-tooltips.tooltip"),
                GmcmConfigBindings.FieldShowGeneticTooltips);
            api.AddBoolOption(manifest,
                ()=>config.ShowInspectHints,value=>config.ShowInspectHints=value,
                text("gmcm.show-inspect-hints.name"),text("gmcm.show-inspect-hints.tooltip"),
                GmcmConfigBindings.FieldShowInspectHints);
            api.AddBoolOption(manifest,
                ()=>config.ShowTastingFeedback,value=>config.ShowTastingFeedback=value,
                text("gmcm.show-tasting-feedback.name"),text("gmcm.show-tasting-feedback.tooltip"),
                GmcmConfigBindings.FieldShowTastingFeedback);
            api.AddBoolOption(manifest,
                ()=>config.ShowExperienceFeedback,value=>config.ShowExperienceFeedback=value,
                text("gmcm.show-experience-feedback.name"),text("gmcm.show-experience-feedback.tooltip"),
                GmcmConfigBindings.FieldShowExperienceFeedback);
            if(codexRuntime!=null)
            {
                api.AddSectionTitle(manifest,text(SectionDifficulty),
                    text("gmcm.section.difficulty.tooltip"));
                api.AddTextOption(manifest,
                    ()=>GmcmConfigBindings.FormatDifficulty(codexRuntime.CurrentDifficultyForMenu),
                    value=>ApplyDifficulty(codexRuntime,value,monitor),
                    text("gmcm.difficulty.name"),text("gmcm.difficulty.tooltip"),
                    GmcmConfigBindings.DifficultyValues,
                    value=>LocalizedDifficultyName(helper,value),
                    GmcmConfigBindings.FieldResearchDifficulty);
            }
            api.OnFieldChanged(manifest,(fieldId,value)=>
                OnFieldChanged(helper,config,monitor,fieldId,value));
            IsRegistered=true;
            monitor.Log(
                "Optional Generic Mod Config Menu integration registered using existing BaseConfig and host-authoritative save difficulty.",
                LogLevel.Trace);
        }
        catch(Exception ex)
        {
            IsRegistered=false;
            monitor.Log(
                $"Generic Mod Config Menu registration failed; config.json remains the active settings source and codex difficulty fallback stays available: {ex.GetType().Name}: {ex.Message}",
                LogLevel.Warn);
        }
    }

    private static void ApplyDifficulty(CodexRuntime runtime,string? value,IMonitor monitor)
    {
        if(!GmcmConfigBindings.TryParseDifficulty(value,out var difficulty))
        {
            monitor.Log($"Generic Mod Config Menu returned an unknown research difficulty '{value}'; change ignored.",LogLevel.Trace);
            return;
        }
        var result=runtime.TryChangeDifficulty(difficulty);
        if(result is not (CodexMutationResult.Applied or CodexMutationResult.NoChange))
        {
            monitor.Log(
                $"Research difficulty change was not applied ({result}); a loaded save with host writable state is required.",
                LogLevel.Trace);
        }
    }

    private static string LocalizedDifficultyName(IModHelper helper,string value)
    {
        if(!GmcmConfigBindings.TryParseDifficulty(value,out var difficulty))return value;
        string key=GmcmConfigBindings.DifficultyTranslationKey(difficulty);
        try
        {
            if(!helper.Translation.ContainsKey(key))return difficulty.ToString();
            string localized=helper.Translation.Get(key).UsePlaceholder(false).ToString();
            return string.IsNullOrWhiteSpace(localized)?difficulty.ToString():localized;
        }
        catch(Exception)
        {
            return difficulty.ToString();
        }
    }

    /// <summary>
    /// GMCM caches option values and invokes its setters on Save; field changes are observed
    /// here so local preferences apply immediately and are written to config.json at once.
    /// Research difficulty is intentionally excluded from local config writes and is applied
    /// only by the save-level setter when GMCM saves.
    /// </summary>
    private static void OnFieldChanged(IModHelper helper,BaseConfig config,IMonitor monitor,
        string? fieldId,object? rawValue)
    {
        if(string.IsNullOrWhiteSpace(fieldId))return;
        try
        {
            bool changed=false;
            switch(fieldId)
            {
                case GmcmConfigBindings.FieldOpenCodexKey:
                    if(rawValue is SButton openCodex){config.OpenCodexKey=GmcmKeyNames.Format(openCodex);changed=true;}
                    break;
                case GmcmConfigBindings.FieldInspectKey:
                    if(rawValue is SButton inspect){config.InspectKey=GmcmKeyNames.Format(inspect);changed=true;}
                    break;
                case GmcmConfigBindings.FieldOpenGeneBankKey:
                    if(rawValue is SButton openBank){config.OpenGeneBankKey=GmcmKeyNames.Format(openBank);changed=true;}
                    break;
                case GmcmConfigBindings.FieldUprootKey:
                    if(rawValue is SButton uproot){config.UprootKey=GmcmKeyNames.Format(uproot);changed=true;}
                    break;
                case GmcmConfigBindings.FieldUprootModifier:
                    if(rawValue is SButton modifier){config.UprootModifier=GmcmKeyNames.Format(modifier);changed=true;}
                    break;
                case GmcmConfigBindings.FieldShowGeneticTooltips:
                    if(rawValue is bool tooltips){config.ShowGeneticTooltips=tooltips;changed=true;}
                    break;
                case GmcmConfigBindings.FieldShowInspectHints:
                    if(rawValue is bool hints){config.ShowInspectHints=hints;changed=true;}
                    break;
                case GmcmConfigBindings.FieldShowTastingFeedback:
                    if(rawValue is bool tasting){config.ShowTastingFeedback=tasting;changed=true;}
                    break;
                case GmcmConfigBindings.FieldShowExperienceFeedback:
                    if(rawValue is bool experience){config.ShowExperienceFeedback=experience;changed=true;}
                    break;
                default:
                    break;
            }
            if(changed)SaveConfig(helper,config,monitor);
        }
        catch(Exception ex)
        {
            monitor.Log(
                $"Generic Mod Config Menu field change for '{fieldId}' could not be applied; continuing with current settings: {ex.GetType().Name}: {ex.Message}",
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
