using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using StardewGenetics.Core.Api;

namespace StardewGenetics.Base.Tests;

public sealed class B2LocalizationAndAssetsTests
{
    private static Dictionary<string,string> LoadTranslations(string fileName)
    {
        var path=Path.Combine(B2TestSupport.BaseDirectory(),"i18n",fileName);
        using var document=JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.EnumerateObject()
            .ToDictionary(property=>property.Name,property=>property.Value.GetString()??string.Empty,
                StringComparer.Ordinal);
    }

    [Fact]
    public void EnglishAndChineseTranslationsHaveCompleteMatchingKeys()
    {
        var english=LoadTranslations("default.json");
        var chinese=LoadTranslations("zh.json");
        Assert.Equal(english.Keys.OrderBy(key=>key,StringComparer.Ordinal),
            chinese.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        foreach(var pair in english)
        {
            Assert.False(string.IsNullOrWhiteSpace(pair.Value),pair.Key);
            Assert.False(string.IsNullOrWhiteSpace(chinese[pair.Key]),pair.Key);
            Assert.NotEqual(pair.Key,pair.Value);
            Assert.NotEqual(pair.Key,chinese[pair.Key]);
        }
        foreach(var key in new[]
                {
                    "codex.title","codex.subtitle","codex.search.placeholder","material.title",
                    "material.status.unbound","material.status.unauthorized","tooltip.species","tooltip.traits",
                    "tooltip.genotype.known","tooltip.genotype.unknown","tooltip.genotype.not-applicable",
                    "tooltip.genotype.restricted","difficulty.casual","difficulty.normal",
                    "difficulty.hard","difficulty.hardcore","console.open-codex","codex.help.line1",
                    "lineage.generation","codex.category.species","codex.category.traits",
                    "codex.state.not-applicable","codex.state.untested","codex.state.restricted",
                    "species.unknown"
                })
        {
            Assert.False(string.IsNullOrWhiteSpace(english[key]),key);
            Assert.False(string.IsNullOrWhiteSpace(chinese[key]),key);
            Assert.NotEqual(english[key],chinese[key]);
        }
        Assert.All(BaseOfficialContent.SpeciesSlugs,slug=>
        {
            var key="species."+BaseOfficialContent.SpeciesIdFor(slug);
            Assert.NotEqual(english[key],chinese[key]);
        });
    }

    [Fact]
    public void AllStaticAndCatalogDerivedLocalizationKeysExistInBothLanguages()
    {
        var english=LoadTranslations("default.json");
        var chinese=LoadTranslations("zh.json");
        var baseDirectory=B2TestSupport.BaseDirectory();
        var pattern=new Regex("\"((?:codex|material|tooltip|phenotype|lineage|difficulty|console|browser|skill|gmcm)\\.[A-Za-z0-9._-]+)\"");
        var usedKeys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var file in Directory.GetFiles(baseDirectory,"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.Combine("Tests",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal)))
        {
            foreach(Match match in pattern.Matches(File.ReadAllText(file)))
                usedKeys.Add(match.Groups[1].Value);
        }
        usedKeys.RemoveWhere(key=>key.EndsWith(".",StringComparison.Ordinal)||key.StartsWith("browser.",StringComparison.Ordinal));
        var used=usedKeys.OrderBy(key=>key,StringComparer.Ordinal).ToArray();
        Assert.NotEmpty(used);
        foreach(var key in used)
        {
            Assert.True(english.ContainsKey(key),$"Missing English key '{key}'.");
            Assert.True(chinese.ContainsKey(key),$"Missing Chinese key '{key}'.");
        }

        var (_,catalog)=B2TestSupport.LoadOfficial();
        var effectIds=catalog.Effects.Select(effect=>effect.Id).ToArray();
        foreach(var effectId in effectIds)
        {
            var name="trait.effect."+GeneticsBrowserText.ShortId(effectId);
            var description=name+".desc";
            Assert.True(english.ContainsKey(name),name);
            Assert.True(chinese.ContainsKey(name),name);
            Assert.True(english.ContainsKey(description),description);
            Assert.True(chinese.ContainsKey(description),description);
            var category="trait.category."+GeneticsBrowserText.EffectCategory(effectId);
            Assert.True(english.ContainsKey(category),category);
            Assert.True(chinese.ContainsKey(category),category);
            Assert.NotEqual(english[name],chinese[name]);
        }
        foreach(var locus in catalog.Schemas.SelectMany(schema=>schema.Loci).Select(locus=>locus.Id).Distinct())
        {
            var key="locus."+locus;
            Assert.True(english.ContainsKey(key),key);
            Assert.True(chinese.ContainsKey(key),key);
            Assert.NotEqual(english[key],chinese[key]);
        }
        using var official=JsonDocument.Parse(B2TestSupport.OfficialJson());
        var discreteValues=official.RootElement.GetProperty("Traits").EnumerateArray()
            .Where(trait=>trait.TryGetProperty("DiscreteValue",out _))
            .Select(trait=>trait.GetProperty("DiscreteValue").GetString()!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
        Assert.NotEmpty(discreteValues);
        foreach(var value in discreteValues)
        {
            var key="color."+value.ToUpperInvariant();
            Assert.True(english.ContainsKey(key),key);
            Assert.True(chinese.ContainsKey(key),key);
            Assert.NotEqual(english[key],chinese[key]);
        }
    }

    [Fact]
    public void ConfigBoundariesKeepPlayerPreferencesSeparateFromSaveDifficulty()
    {
        var config=new BaseConfig();
        Assert.Equal("F7",config.OpenCodexKey);
        Assert.Equal("LeftShift",config.InspectKey);
        Assert.True(config.ShowGeneticTooltips);
        Assert.True(config.ShowInspectHints);
        Assert.False(config.EnableDeveloperDiagnostics);
        config.OpenCodexKey="  ";
        config.InspectKey="K";
        config.Normalize();
        Assert.Equal("F7",config.OpenCodexKey);
        Assert.Equal("K",config.InspectKey);
        config.InspectKey="F8";
        config.Normalize();
        Assert.Equal("F8",config.InspectKey);
        var configProperties=typeof(BaseConfig).GetProperties(BindingFlags.Public|BindingFlags.Instance)
            .Select(property=>property.Name).ToArray();
        Assert.DoesNotContain(configProperties,name=>name.Contains("Difficulty",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(configProperties,name=>name.Contains("Knowledge",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(configProperties,name=>name.Contains("Codex",StringComparison.OrdinalIgnoreCase)&&
            !name.Equals("OpenCodexKey",StringComparison.Ordinal));

        var state=new CodexSaveState();
        Assert.Equal(ResearchDifficulty.Normal,state.Difficulty);
        Assert.Equal(2,CodexSaveState.CurrentVersion);
        Assert.Equal(2,state.Version);
        Assert.Contains("\"Difficulty\":\"Normal\"",CodexSaveStateCodec.Encode(state),StringComparison.Ordinal);
        Assert.NotNull(typeof(CodexSaveState).GetProperty(nameof(CodexSaveState.Difficulty)));
        var officialText=B2TestSupport.OfficialJson();
        Assert.DoesNotContain("ResearchDifficulty",officialText,StringComparison.Ordinal);
    }

    [Fact]
    public void FormalUiAssetsAndBindingsArePresentAndDistinctFromDiagnosticBrowser()
    {
        var baseDirectory=B2TestSupport.BaseDirectory();
        var codexView=File.ReadAllText(Path.Combine(baseDirectory,"assets","views","Codex.sml"));
        var detailView=File.ReadAllText(Path.Combine(baseDirectory,"assets","views","MaterialDetail.sml"));
        Assert.DoesNotContain("GeneticsBrowser",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("GeneticsBrowser",detailView,StringComparison.Ordinal);
        Assert.Contains("text={<>SearchText}",codexView,StringComparison.Ordinal);
        Assert.Contains("*repeat={Categories}",codexView,StringComparison.Ordinal);
        Assert.Contains("*repeat={LevelFilters}",codexView,StringComparison.Ordinal);
        Assert.Contains("*repeat={Entries}",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("*if={ShowDifficultyControls}",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("*repeat={DifficultyOptions}",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("click=|^SelectDifficulty(this)|",codexView,StringComparison.Ordinal);
        Assert.Contains("text={CurrentDifficultyName}",codexView,StringComparison.Ordinal);
        Assert.Contains("text={DifficultyNote}",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("CurrentDifficultyDescription",codexView,StringComparison.Ordinal);
        Assert.Contains("*repeat={SelectedSections}",codexView,StringComparison.Ordinal);
        Assert.Contains("click=|^SelectCategory(this)|",codexView,StringComparison.Ordinal);
        Assert.Contains("click=|^SelectEntry(this)|",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("click=|^ToggleTooltips()|",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("click=|^ToggleInspectHints()|",codexView,StringComparison.Ordinal);
        Assert.DoesNotContain("SettingsTitle",codexView,StringComparison.Ordinal);
        Assert.Contains("*repeat={Sections}",detailView,StringComparison.Ordinal);
        Assert.Contains("text={StatusLabel}",detailView,StringComparison.Ordinal);
        Assert.Contains("text={HelpText}",detailView,StringComparison.Ordinal);

        var codexMethods=typeof(CodexViewModel).GetMethods(BindingFlags.Public|BindingFlags.Instance)
            .Select(method=>method.Name).ToHashSet(StringComparer.Ordinal);
        foreach(var method in new[]
                {
                    "SelectCategory","SelectLevel","SelectEntry","SelectDifficulty"
                })
            Assert.Contains(method,codexMethods);
        foreach(var property in new[]
                {
                    "SearchText","Entries","Categories","LevelFilters","DifficultyOptions","SelectedSections",
                    "HelpLine1","HelpLine2","HelpLine3","HelpLine4","ShowDifficultyControls"
                })
            Assert.NotNull(typeof(CodexViewModel).GetProperty(property,BindingFlags.Public|BindingFlags.Instance));
        Assert.DoesNotContain("ToggleTooltips",codexMethods);
        Assert.DoesNotContain("ToggleInspectHints",codexMethods);
        Assert.Null(typeof(CodexViewModel).GetProperty("TooltipToggleLabel",BindingFlags.Public|BindingFlags.Instance));
        Assert.Null(typeof(CodexViewModel).GetProperty("HintToggleLabel",BindingFlags.Public|BindingFlags.Instance));
        foreach(var property in new[] {"Title","ItemName","StatusLabel","Note","Sections","HasSections","HelpText"})
            Assert.NotNull(typeof(MaterialDetailViewModel).GetProperty(property,BindingFlags.Public|BindingFlags.Instance));

        var spritePath=Path.Combine(baseDirectory,"assets","sprites","codex.png");
        Assert.True(File.Exists(spritePath));
        var header=File.ReadAllBytes(spritePath).Take(4).ToArray();
        Assert.Equal(new byte[]{0x89,0x50,0x4E,0x47},header);
        using var spriteData=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(baseDirectory,"assets","sprites","codex.json")));
        Assert.Equal("Mods/StardewGenetics.Base/Sprites/codex",
            spriteData.RootElement.GetProperty("Texture").GetString());
        foreach(var name in new[]{"sprout","leaf","notebook","chromosome"})
            Assert.True(spriteData.RootElement.GetProperty("Sprites").TryGetProperty(name,out _),name);

        var script=File.ReadAllText(Path.Combine(B2TestSupport.RepoRoot(),"scripts","package-dev.ps1"));
        foreach(var relative in new[]
                {
                    "assets/views/Codex.sml","assets/views/MaterialDetail.sml","assets/views/GeneBank.sml",
                    "assets/sprites/codex.png","assets/sprites/codex.json"
                })
            Assert.Contains(relative,script,StringComparison.Ordinal);
        var project=File.ReadAllText(Path.Combine(baseDirectory,"StardewGenetics.Base.csproj"));
        foreach(var relative in new[]
                {
                    "assets/views/Codex.sml","assets/views/MaterialDetail.sml","assets/views/GeneBank.sml",
                    "assets/sprites/codex.png","assets/sprites/codex.json"
                })
            Assert.Contains(relative,project,StringComparison.Ordinal);
        Assert.Contains("EnableHarmony",project,StringComparison.Ordinal);
        var uiCode=File.ReadAllText(Path.Combine(baseDirectory,"Ui","GeneticsBrowserUi.cs"));
        Assert.Contains("CodexViewAssetName",uiCode,StringComparison.Ordinal);
        Assert.Contains("MaterialDetailViewAssetName",uiCode,StringComparison.Ordinal);
        Assert.Contains("RegisterSprites",uiCode,StringComparison.Ordinal);
        var entry=File.ReadAllText(Path.Combine(baseDirectory,"ModEntry.cs"));
        Assert.Contains("EnableDeveloperDiagnostics",entry,StringComparison.Ordinal);
        Assert.Contains("separate from the player genetics codex",entry,StringComparison.Ordinal);
        var fallbackText=new GeneticsBrowserText(key=>key=="species.unknown"?"Unknown species":null);
        Assert.Equal("Unknown species",fallbackText.DisplaySpeciesName("Example.Missing.species"));
        var knownText=new GeneticsBrowserText(key=>key=="species.Example.Known"?"Known species":null);
        Assert.Equal("Known species",knownText.DisplaySpeciesName("Example.Known"));
        Assert.Equal("Known species",knownText.SpeciesName("Example.Known"));
        Assert.Equal("Example.Missing",knownText.SpeciesName("Example.Missing"));
    }
}
