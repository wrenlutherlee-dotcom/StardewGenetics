using System.Text.Json;
using System.Text.RegularExpressions;

namespace StardewGenetics.Base.Tests;

public sealed class GmcmConfigIntegrationTests
{
    private static string ReadFile(params string[] parts)=>File.ReadAllText(
        Path.Combine(new[]{B2TestSupport.RepoRoot()}.Concat(parts).ToArray()));

    private static Dictionary<string,string> LoadTranslations(string fileName)
    {
        var path=Path.Combine(B2TestSupport.BaseDirectory(),"i18n",fileName);
        using var document=JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateObject()
            .ToDictionary(property=>property.Name,property=>property.Value.GetString()??string.Empty,
                StringComparer.Ordinal);
    }

    [Fact]
    public void OptionalGmcmAdapterUsesExistingConfigModelAndRemainsOptional()
    {
        string adapter=ReadFile("StardewGenetics.Base","GmcmConfigIntegration.cs");
        Assert.Contains("public interface IGenericModConfigMenuApi",adapter,StringComparison.Ordinal);
        Assert.Contains("helper.ModRegistry.Get(ApiModId)==null",adapter,StringComparison.Ordinal);
        Assert.Contains("GetApi<IGenericModConfigMenuApi>(ApiModId)",adapter,StringComparison.Ordinal);
        Assert.Contains("helper.WriteConfig(config)",adapter,StringComparison.Ordinal);
        Assert.Contains("config.Normalize();",adapter,StringComparison.Ordinal);
        Assert.Contains("()=>config.ResetExposedPreferences()",adapter,StringComparison.Ordinal);
        Assert.Contains("()=>SaveConfig(helper,config,monitor)",adapter,StringComparison.Ordinal);
        Assert.Contains("catch(Exception ex)",adapter,StringComparison.Ordinal);
        Assert.Contains("LogLevel.Trace",adapter,StringComparison.Ordinal);
        Assert.Contains("LogLevel.Warn",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("FailInitialization",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("EnableDeveloperDiagnostics",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("MaxTastingRecordsPerPlayer",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("AddNumberOption",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("File.WriteAllText",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("JsonSerializer",adapter,StringComparison.Ordinal);
        Assert.DoesNotContain("Path.Combine",adapter,StringComparison.Ordinal);
        Assert.Contains("AddTextOption(",adapter,StringComparison.Ordinal);
        Assert.Contains("OnFieldChanged(",adapter,StringComparison.Ordinal);
        Assert.Contains("TryChangeDifficulty(",adapter,StringComparison.Ordinal);
        Assert.Contains("IsRegistered",adapter,StringComparison.Ordinal);
        string bindings=ReadFile("StardewGenetics.Base","Gameplay","GmcmConfigBindings.cs");
        Assert.Contains("FieldResearchDifficulty",bindings,StringComparison.Ordinal);
        Assert.Contains("TryParseDifficulty",bindings,StringComparison.Ordinal);
        Assert.DoesNotContain("Difficulty",ReadFile("StardewGenetics.Base","BaseConfig.cs"),
            StringComparison.OrdinalIgnoreCase);

        string manifest=ReadFile("StardewGenetics.Base","manifest.json");
        string project=ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj");
        string package=ReadFile("scripts","package-dev.ps1");
        Assert.DoesNotContain("GenericModConfigMenu",manifest,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("GenericModConfigMenu",project,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("'GenericModConfigMenu.dll'",package,StringComparison.Ordinal);

        string entry=ReadFile("StardewGenetics.Base","ModEntry.cs");
        int launched=entry.IndexOf("private void OnGameLaunched(",StringComparison.Ordinal);
        int register=entry.IndexOf("GmcmConfigIntegration.TryRegister(Helper,ModManifest,config,Monitor,codexRuntime);",launched,
            StringComparison.Ordinal);
        int hostGate=entry.IndexOf("if(hostApi!=null||initializationFailed)return;",launched,
            StringComparison.Ordinal);
        Assert.True(launched>=0&&register>launched&&hostGate>register);
    }

    [Fact]
    public void MenuExposesOnlyApprovedExistingOptionsWithResetAndSave()
    {
        string adapter=ReadFile("StardewGenetics.Base","GmcmConfigIntegration.cs");
        string bindings=ReadFile("StardewGenetics.Base","Gameplay","GmcmConfigBindings.cs");
        foreach(var key in new[]
                {
                    "OpenCodexKey","InspectKey","OpenGeneBankKey","UprootKey","UprootModifier"
                })
        {
            Assert.Contains($"\"{key}\"",bindings,StringComparison.Ordinal);
        }
        Assert.Equal(5,Regex.Matches(adapter,@"api\.AddKeybind\(").Count);
        Assert.Equal(4,Regex.Matches(adapter,@"api\.AddBoolOption\(").Count);
        Assert.Single(Regex.Matches(adapter,@"api\.AddTextOption\(").Cast<System.Text.RegularExpressions.Match>());
        foreach(var option in new[]
                {
                    "ShowGeneticTooltips","ShowInspectHints","ShowTastingFeedback","ShowExperienceFeedback"
                })
        {
            Assert.Contains($"\"{option}\"",bindings,StringComparison.Ordinal);
        }
        Assert.Contains("ResearchDifficulty",bindings,StringComparison.Ordinal);
        Assert.Contains("GmcmConfigBindings.FieldResearchDifficulty",adapter,StringComparison.Ordinal);
        Assert.Contains("api.Register(manifest,",adapter,StringComparison.Ordinal);

        var expectedKeys=new[]
        {
            "gmcm.section.preferences","gmcm.section.preferences.tooltip",
            "gmcm.section.difficulty","gmcm.section.difficulty.tooltip",
            "gmcm.difficulty.name","gmcm.difficulty.tooltip",
            "gmcm.open-codex.name","gmcm.open-codex.tooltip",
            "gmcm.inspect.name","gmcm.inspect.tooltip",
            "gmcm.open-bank.name","gmcm.open-bank.tooltip",
            "gmcm.uproot-key.name","gmcm.uproot-key.tooltip",
            "gmcm.uproot-modifier.name","gmcm.uproot-modifier.tooltip",
            "gmcm.show-tooltips.name","gmcm.show-tooltips.tooltip",
            "gmcm.show-inspect-hints.name","gmcm.show-inspect-hints.tooltip",
            "gmcm.show-tasting-feedback.name","gmcm.show-tasting-feedback.tooltip",
            "gmcm.show-experience-feedback.name","gmcm.show-experience-feedback.tooltip"
        };
        var english=LoadTranslations("default.json");
        var chinese=LoadTranslations("zh.json");
        foreach(var key in expectedKeys)
        {
            Assert.True(english.TryGetValue(key,out var en),key);
            Assert.True(chinese.TryGetValue(key,out var zh),key);
            Assert.False(string.IsNullOrWhiteSpace(en),key);
            Assert.False(string.IsNullOrWhiteSpace(zh),key);
            Assert.NotEqual(key,en);
            Assert.NotEqual(key,zh);
            Assert.NotEqual(en,zh);
        }
        Assert.Contains("config.json",english["gmcm.section.preferences.tooltip"],StringComparison.Ordinal);
        Assert.Contains("immediately",english["gmcm.section.preferences.tooltip"],StringComparison.OrdinalIgnoreCase);
        Assert.Contains("save-level",english["gmcm.section.preferences.tooltip"],StringComparison.OrdinalIgnoreCase);
        Assert.Contains("难度",chinese["gmcm.section.preferences.tooltip"],StringComparison.Ordinal);
        Assert.Contains("stored in config.json",english["gmcm.difficulty.tooltip"],StringComparison.OrdinalIgnoreCase);
        Assert.Contains("never",english["gmcm.difficulty.tooltip"],StringComparison.OrdinalIgnoreCase);
        Assert.Contains("不写入 config.json",chinese["gmcm.difficulty.tooltip"],StringComparison.Ordinal);
        Assert.Contains("Save",english["gmcm.difficulty.tooltip"],StringComparison.OrdinalIgnoreCase);
        Assert.Contains("保存",chinese["gmcm.difficulty.tooltip"],StringComparison.Ordinal);
        var referenced=Regex.Matches(adapter,"\"(gmcm\\.[A-Za-z0-9._-]+)\"")
            .Select(match=>match.Groups[1].Value).Distinct(StringComparer.Ordinal).ToArray();
        Assert.Equal(expectedKeys.OrderBy(key=>key,StringComparer.Ordinal).ToArray(),
            referenced.OrderBy(key=>key,StringComparer.Ordinal).ToArray());
    }

    [Fact]
    public void ResetRestoresExposedPreferencesAndPreservesHiddenAndSaveLevelState()
    {
        var config=new BaseConfig
        {
            OpenCodexKey="F1",
            InspectKey="F2",
            OpenGeneBankKey="F3",
            UprootKey="MouseLeft",
            UprootModifier="None",
            ShowGeneticTooltips=false,
            ShowInspectHints=false,
            ShowTastingFeedback=false,
            EnableDeveloperDiagnostics=true,
            MaxTastingRecordsPerPlayer=321
        };
        config.ResetExposedPreferences();
        Assert.Equal(BaseConfig.DefaultOpenCodexKey,config.OpenCodexKey);
        Assert.Equal(BaseConfig.DefaultInspectKey,config.InspectKey);
        Assert.Equal(BaseConfig.DefaultOpenGeneBankKey,config.OpenGeneBankKey);
        Assert.Equal(BaseConfig.DefaultUprootKey,config.UprootKey);
        Assert.Equal(BaseConfig.DefaultUprootModifier,config.UprootModifier);
        Assert.True(config.ShowGeneticTooltips);
        Assert.True(config.ShowInspectHints);
        Assert.True(config.ShowTastingFeedback);
        Assert.True(config.EnableDeveloperDiagnostics);
        Assert.Equal(321,config.MaxTastingRecordsPerPlayer);

        config.Normalize();
        Assert.True(config.EnableDeveloperDiagnostics);
        Assert.Equal(321,config.MaxTastingRecordsPerPlayer);
        Assert.DoesNotContain(typeof(BaseConfig).GetProperties(),
            property=>property.Name.Contains("Difficulty",StringComparison.OrdinalIgnoreCase));
    }
}
