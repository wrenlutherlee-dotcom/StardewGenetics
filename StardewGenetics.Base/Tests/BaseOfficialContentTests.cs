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

    private static (GeneticsCore Core, StardewGenetics.Core.Api.GeneticsCatalog Catalog) LoadOfficialCore()
    {
        var json=File.ReadAllText(Path.Combine(BaseDirectory(),"assets","genetics.json"));
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(BaseOfficialContent.OwnerId,json)});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        Assert.True(HostEffectContracts.Register(core));
        core.FreezeRules();
        return (core,core.Query.GetCatalog());
    }

    [Fact]
    public void OfficialAssetFileLoadsAsSingleOwnerEntry()
    {
        Assert.True(File.Exists(Path.Combine(BaseDirectory(),"assets","genetics.json")));
        var asset=BaseOfficialContent.LoadAsset(BaseDirectory());

        var entry=Assert.Single(asset);
        Assert.Equal(BaseOfficialContent.OwnerId,entry.Key);
        Assert.Equal(BaseOfficialContent.OwnerId,entry.Value.OwnerId);
        Assert.Equal(1,entry.Value.FormatVersion);
        Assert.Equal(BaseOfficialContent.SpeciesSlugs.Length+BaseOfficialContent.WildSpeciesSlugs.Length,
            entry.Value.Species.Count);
        Assert.Equal(BaseOfficialContent.SchemaId,entry.Value.Schemas[0].Identity.Id);
        Assert.DoesNotContain("sample_vigor",File.ReadAllText(
            Path.Combine(BaseDirectory(),"assets","genetics.json")),StringComparison.Ordinal);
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
        var (core,catalog)=LoadOfficialCore();

        Assert.True(catalog.RulesFrozen);
        Assert.False(string.IsNullOrWhiteSpace(catalog.EffectiveRuleFingerprint));
        Assert.Null(BaseOfficialContent.ValidateCatalog(catalog));
        Assert.Contains(catalog.Schemas,schema=>schema.Identity.Id==BaseOfficialContent.StrawberrySchemaId);
        Assert.Contains(catalog.Schemas,schema=>schema.Identity.Id==BaseOfficialContent.GrapeSchemaId);
        Assert.Contains(catalog.Effects,effect=>effect.Id==BaseOfficialContent.GrowthSpeedEffectId);
        Assert.Contains(catalog.Effects,effect=>effect.Id==BaseOfficialContent.FlowerColorEffectId);

        var parsnip=core.InitialMaterials.Create(BaseOfficialContent.ParsnipSpeciesId);
        Assert.Empty(core.Query.Validate(parsnip));
        var development=core.Query.AssessDevelopment(parsnip);
        Assert.True(development.Valid);
        Assert.True(development.Viable);
        Assert.True(development.Fertile);
        var compatibility=core.Query.CheckReproduction(
            BaseOfficialContent.OwnerId+".reproduction.crop.parsnip",
            new ReproductionParent("parsnip-1",parsnip),
            new ReproductionParent("parsnip-1",parsnip));
        Assert.True(compatibility.Compatible);
        Assert.Equal(ReproductionMode.SelfFertilization,compatibility.Mode);
        Assert.Equal(TransferMode.Pollination,compatibility.Transfer);
        Assert.True(compatibility.TransferRequired);
        var cross=core.Query.CheckReproduction(
            BaseOfficialContent.OwnerId+".reproduction.crop.parsnip.cross",
            new ReproductionParent("parsnip-1",parsnip),
            new ReproductionParent("parsnip-2",parsnip));
        Assert.True(cross.Compatible);
        Assert.Equal(ReproductionMode.CrossFertilization,cross.Mode);
        Assert.Equal(TransferMode.Pollination,cross.Transfer);
        Assert.True(cross.TransferRequired);

        var clone=core.Query.CheckReproduction(
            BaseOfficialContent.OwnerId+".reproduction.crop.parsnip.clone",
            new ReproductionParent("parsnip-1",parsnip));
        Assert.True(clone.Compatible);
        Assert.True(clone.Clonal);
        Assert.Equal(ReproductionMode.Clonal,clone.Mode);
        Assert.Equal(TransferMode.Direct,clone.Transfer);

        var potato=core.InitialMaterials.Create(BaseOfficialContent.PotatoSpeciesId);
        Assert.Empty(core.Query.Validate(potato));
        Assert.True(core.Query.AssessDevelopment(potato).Viable);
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
