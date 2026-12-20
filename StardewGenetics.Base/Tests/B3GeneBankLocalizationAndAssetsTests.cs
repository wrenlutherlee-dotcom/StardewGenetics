using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace StardewGenetics.Base.Tests;

public sealed class B3GeneBankLocalizationAndAssetsTests
{
    private static string ReadFile(params string[] parts)=>
        File.ReadAllText(Path.Combine(new[]{B2TestSupport.RepoRoot()}.Concat(parts).ToArray()));

    private static Dictionary<string,string> LoadTranslations(string file)
    {
        using var document=JsonDocument.Parse(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"i18n",file)));
        return document.RootElement.EnumerateObject()
            .ToDictionary(property=>property.Name,property=>property.Value.GetString()??string.Empty,
                StringComparer.Ordinal);
    }

    [Fact]
    public void AllBankAndConsoleKeysExistWithMatchingLanguages()
    {
        var english=LoadTranslations("default.json");
        var chinese=LoadTranslations("zh.json");
        Assert.Equal(english.Keys.OrderBy(key=>key,StringComparer.Ordinal),
            chinese.Keys.OrderBy(key=>key,StringComparer.Ordinal));
        var baseDirectory=B2TestSupport.BaseDirectory();
        var pattern=new Regex("\"((?:bank|console|codex)\\.[A-Za-z0-9._-]+)\"");
        var usedKeys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var file in Directory.GetFiles(baseDirectory,"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.Combine("Tests",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal)))
        {
            foreach(Match match in pattern.Matches(File.ReadAllText(file)))
                usedKeys.Add(match.Groups[1].Value);
        }
        usedKeys.RemoveWhere(key=>key.EndsWith(".",StringComparison.Ordinal)||
            !key.StartsWith("bank.",StringComparison.Ordinal)&&
            key!="console.open-bank"&&key!="codex.action.open-bank");
        foreach(var key in usedKeys)
        {
            Assert.True(english.ContainsKey(key),$"Missing English key '{key}'.");
            Assert.True(chinese.ContainsKey(key),$"Missing Chinese key '{key}'.");
            Assert.False(string.IsNullOrWhiteSpace(english[key]),key);
            Assert.False(string.IsNullOrWhiteSpace(chinese[key]),key);
            Assert.NotEqual(english[key],chinese[key]);
        }
        foreach(var key in new[]
                {
                    "bank.title","bank.subtitle","bank.view.all","bank.view.favorites","bank.view.protected",
                    "bank.action.deposit-all","bank.action.merge","bank.action.withdraw-batch",
                    "bank.confirm.protected","bank.confirm.mixed","bank.confirm.protected_mixed",
                    "bank.error.stale","bank.error.no_space","bank.error.recovery_required",
                    "bank.readonly.guest","bank.quality.normal","bank.quality.silver","bank.quality.gold",
                    "bank.quality.iridium","console.open-bank","codex.action.open-bank"
                })
        {
            Assert.True(english.ContainsKey(key),key);
            Assert.True(chinese.ContainsKey(key),key);
            Assert.NotEqual(english[key],chinese[key]);
        }
        foreach(var key in new[]
                {
                    "bank.quality.normal","bank.quality.silver","bank.quality.gold","bank.quality.iridium"
                })
            Assert.NotEqual(english[key],chinese[key]);
    }

    [Fact]
    public void GeneBankViewModelExposesFormalUiBindingsAndData()
    {
        var methods=typeof(GeneBankViewModel).GetMethods(BindingFlags.Public|BindingFlags.Instance)
            .Select(method=>method.Name).ToHashSet(StringComparer.Ordinal);
        foreach(var method in new[]
                {
                    "SelectView","SelectSpecies","SelectQuality","SelectPloidy","SelectLineage","SelectGeneration",
                    "SelectTrait","SelectGroup","SelectGroupMode","SelectSort","ClearFilters","NextPage","PreviousPage",
                    "SelectRecord","ToggleFavorite","ToggleProtection","ToggleBatch","ToggleCompare","DepositStack",
                    "DepositOne","DepositAll","WithdrawStack","WithdrawOne","WithdrawQuantity","WithdrawStackSelected",
                    "WithdrawOneSelected","WithdrawQuantitySelected","WithdrawBatchSelected","MergeOneClick",
                    "ConfirmPending","CancelPending","ClearComparison"
                })
            Assert.Contains(method,methods);
        foreach(var property in new[]
                {
                    "Title","Subtitle","Views","GroupModes","SortModes","SpeciesFilters","QualityFilters",
                    "PloidyFilters","LineageFilters","GenerationFilters","TraitFilters","GroupFilters",
                    "HasPloidyFilter","HasLineageFilter","HasGenerationFilter","HasTraitFilter",
                    "SearchText","WithdrawQuantityText","InventoryItems","Entries","HasEntries","IsEmpty",
                    "PageInfo","EntriesHeader","EmptyMessage","SelectedSections","ComparisonRows","HasComparison",
                    "HasPendingConfirmation","PendingConfirmationText","CanWrite","IsReadOnly","IsGuestReadOnly",
                    "ReadOnlyReason","StatusMessage","LastBatchCompleted","LastBatchSkipped","LastBatchFailed",
                    "LastBatchRemaining","LastBatchSpaceFull","LastBatchStoppedRecovery"
                })
            Assert.NotNull(typeof(GeneBankViewModel).GetProperty(property,BindingFlags.Public|BindingFlags.Instance));

        var view=ReadFile("StardewGenetics.Base","assets","views","GeneBank.sml");
        foreach(var expected in new[]
                {
                    "*repeat={Entries}","click=|^SelectRecord(this)|","*repeat={InventoryItems}",
                    "click=|^DepositStack(this)|","click=|^DepositAll()|","click=|^MergeOneClick()|",
                    "click=|^WithdrawBatchSelected()|","click=|^WithdrawStackSelected()|",
                    "click=|^WithdrawQuantitySelected()|","click=|^ToggleProtectionSelected()|",
                    "click=|^ToggleFavoriteSelected()|","click=|^ToggleCompareSelected()|",
                    "click=|^ConfirmPending()|","click=|^CancelPending()|",
                    "text={<>SearchText}","text={<>WithdrawQuantityText}","*if={HasEntries}","*if={IsEmpty}",
                    "*if={HasPendingConfirmation}","*if={IsReadOnly}","*repeat={SelectedSections}",
                    "*repeat={ComparisonRows}","*repeat={Views}","*repeat={GroupModes}","*repeat={SortModes}",
                    "*repeat={SpeciesFilters}","*repeat={GroupFilters}","*repeat={QualityFilters}",
                    "*repeat={PloidyFilters}","*repeat={LineageFilters}","*repeat={GenerationFilters}",
                    "*repeat={TraitFilters}","@Mods/StardewGenetics.Base/Sprites/codex:bank",
                    "@Mods/StardewGenetics.Base/Sprites/codex:protected",
                    "@Mods/StardewGenetics.Base/Sprites/codex:merge","<scrollable"
                })
            Assert.Contains(expected,view,StringComparison.Ordinal);
        Assert.DoesNotContain("GeneticsBrowser",view,StringComparison.Ordinal);

        var codexView=ReadFile("StardewGenetics.Base","assets","views","Codex.sml");
        Assert.Contains("click=|^OpenGeneBank()|",codexView,StringComparison.Ordinal);
    }

    [Fact]
    public void SpritesConfigAndPackagingIncludeGeneBankResources()
    {
        var spritePath=Path.Combine(B2TestSupport.BaseDirectory(),"assets","sprites","codex.png");
        Assert.True(File.Exists(spritePath));
        Assert.Equal(new byte[]{0x89,0x50,0x4E,0x47},File.ReadAllBytes(spritePath).Take(4).ToArray());
        using var spriteData=JsonDocument.Parse(ReadFile("StardewGenetics.Base","assets","sprites","codex.json"));
        foreach(var name in new[]{"sprout","leaf","notebook","chromosome","bank","favorite","protected","merge"})
            Assert.True(spriteData.RootElement.GetProperty("Sprites").TryGetProperty(name,out _),name);

        var config=new BaseConfig();
        Assert.Equal("F7",config.OpenCodexKey);
        Assert.Equal("LeftShift",config.InspectKey);
        Assert.Equal("F9",config.OpenGeneBankKey);
        Assert.Equal(3,new[]{config.OpenCodexKey,config.InspectKey,config.OpenGeneBankKey}
            .Distinct(StringComparer.OrdinalIgnoreCase).Count());
        config.OpenGeneBankKey="  ";
        config.Normalize();
        Assert.Equal("F9",config.OpenGeneBankKey);

        var script=ReadFile("scripts","package-dev.ps1");
        var project=ReadFile("StardewGenetics.Base","StardewGenetics.Base.csproj");
        Assert.Contains("assets/views/GeneBank.sml",script,StringComparison.Ordinal);
        Assert.Contains("assets/views/GeneBank.sml",project,StringComparison.Ordinal);
    }
}
