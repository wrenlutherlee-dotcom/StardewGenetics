using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostDefaultCropRegistrationTests
{
    private const string Owner="StardewGenetics.Base";
    private const string Template=Owner+".species.crop.parsnip";

    private static GeneticsCore LoadOfficial()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null&&!File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))
            directory=directory.Parent;
        Assert.NotNull(directory);
        var json=File.ReadAllText(Path.Combine(directory!.FullName,"StardewGenetics.Base","assets","genetics.json"));
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource(Owner,json)});
        Assert.Empty(loaded.Errors);
        var core=Assert.IsType<GeneticsCore>(loaded.Core);
        HostEffectContracts.Register(core);
        return core;
    }

    [Fact]
    public void DefaultCropRegistersDistinctSpeciesAndCompleteOrdinaryMappingsBeforeFreeze()
    {
        var core=LoadOfficial();
        var session=new RegistrationSession(core);
        var registry=session.ForOwner(Owner);
        var diagnostics=new List<string>();
        var crops=new[]
        {
            new HostDefaultCropCandidate("Example.SeedA","Example.HarvestA",true),
            new HostDefaultCropCandidate("Example.SeedB","Example.HarvestB",true),
            new HostDefaultCropCandidate("Example.DualUse","Example.DualUse",true)
        };
        Assert.Equal(3,HostDefaultCropRegistration.Register(core,registry,Owner,Template,crops,diagnostics.Add));
        Assert.Empty(diagnostics);
        Assert.True(core.Definitions.TryGetSpecies(Template,out var template));
        foreach(var crop in crops)
        {
            string species=HostDefaultCropRegistration.SpeciesId(Owner,crop.SeedId);
            Assert.True(core.Definitions.TryGetSpecies(species,out var generated));
            Assert.Equal(template!.Schema,generated!.Schema);
            Assert.Equal(template.InitialPloidy,generated.InitialPloidy);
            Assert.Equal(template.InitialPopulation.Count,generated.InitialPopulation.Count);
            Assert.Null(generated.FounderPopulations);
            Assert.Equal(species,core.Bindings.Find("stardew","(O)"+crop.SeedId,MaterialRoles.Seed)!.SpeciesId);
            Assert.Equal(species,core.Bindings.Find("stardew",crop.SeedId,MaterialRoles.Plant)!.SpeciesId);
            Assert.Equal(species,core.Bindings.Find("stardew","(O)"+crop.HarvestId,MaterialRoles.Harvest)!.SpeciesId);
            Assert.Equal(species,core.Bindings.Find("stardew","(O)"+crop.HarvestId,MaterialRoles.Item)!.SpeciesId);
            Assert.Equal(3,core.ReproductionRules.ForSpecies(species).Count);
            Assert.All(core.ReproductionRules.ForSpecies(species),rule=>Assert.Empty(rule.CompatibleSpecies));
        }
        Assert.Equal(3,crops.Select(crop=>core.Bindings.Find("stardew","(O)"+crop.SeedId,MaterialRoles.Seed)!.SpeciesId).Distinct().Count());
        session.Close();
        core.FreezeRules();
        Assert.True(core.RulesFrozen);
    }

    [Fact]
    public void ExplicitBindingsAndAmbiguousOrExcludedCropsAreNeverOverridden()
    {
        var core=LoadOfficial();
        var session=new RegistrationSession(core);
        var registry=session.ForOwner(Owner);
        Assert.Equal(RegistrationStatus.Registered,registry.RegisterBinding(
            new SpeciesBinding("stardew","(O)Example.PartialSeed",MaterialRoles.Seed,Template)));
        var crops=new[]
        {
            new HostDefaultCropCandidate("472","24",true),
            new HostDefaultCropCandidate("495","Example.Wild",true),
            new HostDefaultCropCandidate("770","Example.Mixed",true),
            new HostDefaultCropCandidate("MixedFlowerSeeds","Example.MixedFlower",true),
            new HostDefaultCropCandidate("Example.PartialSeed","Example.Shared",true),
            new HostDefaultCropCandidate("Example.OtherSeed","Example.Shared",true),
            new HostDefaultCropCandidate("Example.A","Example.Shared2",true),
            new HostDefaultCropCandidate("Example.B","Example.Shared2",true),
            new HostDefaultCropCandidate("Example.NonSeed","Example.Harvest",false),
            new HostDefaultCropCandidate("Example.ValidSeed","Example.ValidHarvest",true)
        };
        Assert.Equal(1,HostDefaultCropRegistration.Register(core,registry,Owner,Template,crops,_=>{}));
        Assert.Equal(Template,core.Bindings.Find("stardew","(O)472",MaterialRoles.Seed)!.SpeciesId);
        Assert.Equal(Template,core.Bindings.Find("stardew","(O)Example.PartialSeed",MaterialRoles.Seed)!.SpeciesId);
        foreach(var seed in new[]{"495","770","MixedFlowerSeeds","Example.OtherSeed","Example.A","Example.B","Example.NonSeed"})
            Assert.Null(core.Bindings.Find("stardew","(O)"+seed,MaterialRoles.Seed));
        Assert.Null(core.Bindings.Find("stardew","(O)Example.Shared",MaterialRoles.Harvest));
        Assert.NotNull(core.Bindings.Find("stardew","(O)Example.ValidSeed",MaterialRoles.Seed));
        session.Close();
    }
}
