using StardewGenetics.Core.Content;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class BaseOfficialContentTests
{
    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string BaseDirectory()=>Path.Combine(RepoRoot(),"StardewGenetics.Base");

    [Fact]
    public void OfficialAssetFileLoadsAsSingleOwnerEntry()
    {
        Assert.True(File.Exists(Path.Combine(BaseDirectory(),"assets","genetics.json")));
        var asset=BaseOfficialContent.LoadAsset(BaseDirectory());

        var entry=Assert.Single(asset);
        Assert.Equal(BaseOfficialContent.OwnerId,entry.Key);
        Assert.Equal(BaseOfficialContent.OwnerId,entry.Value.OwnerId);
        Assert.Equal(1,entry.Value.FormatVersion);
        Assert.Contains("StardewGenetics.Base.",entry.Value.Schemas[0].Identity.Id,StringComparison.Ordinal);
    }

    [Fact]
    public void ParseAssetRejectsMismatchedOwner()
    {
        var json=File.ReadAllText(Path.Combine(BaseDirectory(),"assets","genetics.json"))
            .Replace("\"OwnerId\": \"StardewGenetics.Base\"","\"OwnerId\": \"Other.Owner\"",StringComparison.Ordinal);
        Assert.Throws<InvalidDataException>(()=>BaseOfficialContent.ParseAsset(json));
    }

    [Fact]
    public void OfficialAssetPassesCoreValidationFreezeAndCatalogCheck()
    {
        var json=File.ReadAllText(Path.Combine(BaseDirectory(),"assets","genetics.json"));
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(BaseOfficialContent.OwnerId,json)});

        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        core.FreezeRules();
        var catalog=core.Query.GetCatalog();
        Assert.Null(BaseOfficialContent.ValidateCatalog(catalog));

        var parsnip=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        Assert.Empty(core.Query.Validate(parsnip));
        var development=core.Query.AssessDevelopment(parsnip);
        Assert.True(development.Valid);
        Assert.True(development.Viable);
        var effect=Assert.Single(core.Query.EvaluatePhenotype(parsnip)
            .Where(phenotype=>phenotype.EffectId==BaseOfficialContent.SampleEffectId));
        Assert.Equal(0.25,effect.NumericValue);
        var compatibility=core.Query.CheckReproduction(
            BaseOfficialContent.OwnerId+".reproduction.crop.parsnip",
            new ReproductionParent("parsnip-1",parsnip),
            new ReproductionParent("parsnip-1",parsnip));
        Assert.True(compatibility.Compatible);
        Assert.Equal(ReproductionMode.SelfFertilization,compatibility.Mode);
        Assert.Equal(TransferMode.Pollination,compatibility.Transfer);
    }

    [Fact]
    public void ValidateCatalogRejectsMissingOfficialContent()
    {
        Assert.NotNull(BaseOfficialContent.ValidateCatalog(null));
        var empty=new GeneticsCore();
        empty.FreezeRules();
        var message=BaseOfficialContent.ValidateCatalog(empty.Query.GetCatalog());
        Assert.NotNull(message);
        Assert.Contains(BaseOfficialContent.SchemaId,message,StringComparison.Ordinal);
    }

    [Fact]
    public void BaseStartupRegistrationSuppliesAndVerifiesOfficialContentBeforeFreeze()
    {
        var installed=new HashSet<string>{BaseOfficialContent.OwnerId};
        var order=new List<string>();
        var api=new StartupApi(id=>installed.Contains(id));
        api.RegistrationCompleted+=()=>order.Add("completed");
        api.RegistrationCompleted+=()=>
        {
            Assert.NotNull(api.GetQuery());
            Assert.Null(BaseOfficialContent.ValidateCatalog(api.GetQuery()!.GetCatalog()));
        };
        Assert.True(api.RegisterStartup(BaseOfficialContent.OwnerId,_=>order.Add("base-callback")));
        Assert.False(api.GetStatus().IsInitialized);

        var json=File.ReadAllText(Path.Combine(BaseDirectory(),"assets","genetics.json"));
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(BaseOfficialContent.OwnerId,json)});
        Assert.NotNull(loaded.Core);
        api.Complete(loaded.Core!);

        Assert.Equal(new[]{"base-callback","completed"},order);
        Assert.True(loaded.Core!.RulesFrozen);
        Assert.True(api.GetStatus().IsInitialized);
        Assert.False(api.GetStatus().IsSaveSessionAvailable);
        Assert.False(api.RegisterStartup(BaseOfficialContent.OwnerId,_=>{ }));
    }
}
