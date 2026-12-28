using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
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
            string gameteItem=HostDefaultCropRegistration.GameteQualifiedItemId(Owner,crop.SeedId);
            Assert.NotEqual("(O)"+crop.SeedId,gameteItem);
            Assert.NotEqual("(O)"+crop.HarvestId,gameteItem);
            Assert.Null(core.Bindings.Find("stardew","(O)"+crop.SeedId,MaterialRoles.Gamete));
            Assert.Null(core.Bindings.Find("stardew","(O)"+crop.HarvestId,MaterialRoles.Gamete));
            Assert.Equal(species,core.Bindings.Find("stardew",gameteItem,MaterialRoles.Gamete)!.SpeciesId);
            Assert.Equal(3,core.ReproductionRules.ForSpecies(species).Count);
            Assert.All(core.ReproductionRules.ForSpecies(species),rule=>Assert.Empty(rule.CompatibleSpecies));
        }
        Assert.Equal(3,crops.Select(crop=>core.Bindings.Find("stardew","(O)"+crop.SeedId,MaterialRoles.Seed)!.SpeciesId).Distinct().Count());
        session.Close();
        core.FreezeRules();
        Assert.True(core.RulesFrozen);

        var reversedCore=LoadOfficial();
        var reversedSession=new RegistrationSession(reversedCore);
        Assert.Equal(3,HostDefaultCropRegistration.Register(reversedCore,reversedSession.ForOwner(Owner),Owner,
            Template,crops.Reverse().ToArray(),_=>{}));
        reversedSession.Close();
        foreach(var crop in crops)
        {
            string expected=HostDefaultCropRegistration.GameteQualifiedItemId(Owner,crop.SeedId);
            Assert.NotNull(reversedCore.Bindings.Find("stardew",expected,MaterialRoles.Gamete));
            Assert.Equal(expected,HostDefaultCropRegistration.GameteQualifiedItemId(Owner,crop.SeedId));
        }
        Assert.NotEqual(HostDefaultCropRegistration.GameteQualifiedItemId(Owner,"Example.SeedA"),
            HostDefaultCropRegistration.GameteQualifiedItemId(Owner,"Example.SeedB"));
        Assert.NotEqual(HostDefaultCropRegistration.GameteQualifiedItemId(Owner,"Example.SeedA"),
            HostDefaultCropRegistration.GameteQualifiedItemId(Owner+".Other","Example.SeedA"));
    }

    [Fact]
    public void AutomaticGameteItemsUseDedicatedStableIdsAndHostGameAssetRegistration()
    {
        string first=HostDefaultCropRegistration.GameteQualifiedItemId(Owner,"Example.SeedA");
        string second=HostDefaultCropRegistration.GameteQualifiedItemId(Owner,"Example.SeedB");
        Assert.StartsWith("(O)"+HostDefaultCropRegistration.AutoGameteItemPrefix,first,StringComparison.Ordinal);
        Assert.NotEqual(first,second);
        Assert.NotEqual(HostDefaultCropRegistration.GameteQualifiedItemId(Owner+".Other","Example.SeedA"),first);
        Assert.Equal(first,HostDefaultCropRegistration.GameteQualifiedItemId(Owner,"Example.SeedA"));
        var explicitBinding=new SpeciesBinding("stardew","(O)Example.SeedA",MaterialRoles.Seed,Template);
        var generated=HostDefaultCropRegistration.GameteItemsFor(new[]
        {
            new HostDefaultCropCandidate("Example.SeedA","Example.HarvestA",true),
            new HostDefaultCropCandidate("Example.SeedB","Example.HarvestB",true),
            new HostDefaultCropCandidate("Example.NotSeed","Example.HarvestC",false)
        },new[]{explicitBinding},Owner);
        var item=Assert.Single(generated);
        Assert.Equal("Example.SeedB",item.SeedId);
        Assert.Equal(second,item.QualifiedItemId);
        Assert.Equal(HostDefaultCropRegistration.SpeciesId(Owner,"Example.SeedB"),item.SpeciesId);

        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null&&!File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))
            directory=directory.Parent;
        Assert.NotNull(directory);
        string root=directory!.FullName;
        string host=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host","ModEntry.cs"));
        Assert.Contains("e.NameWithoutLocale.IsEquivalentTo(\"Data/Objects\")",host,StringComparison.Ordinal);
        Assert.Contains("e.Edit(EditAutomaticCropGameteObjects,AssetEditPriority.Late+1000)",host,
            StringComparison.Ordinal);
        Assert.Contains("HostDefaultCropRegistration.GameteItemsFor(candidates,bindings,owner)",host,
            StringComparison.Ordinal);
        Assert.Contains("HostDefaultCropRegistration.AutoGameteTextureAsset",host,StringComparison.Ordinal);
        Assert.Contains("Type=\"Basic\"",host,StringComparison.Ordinal);
        Assert.Contains("Category=0",host,StringComparison.Ordinal);
        Assert.Contains("Price=0",host,StringComparison.Ordinal);
        Assert.Contains("Edibility=-300",host,StringComparison.Ordinal);
        Assert.Contains("CanBeGivenAsGift=false",host,StringComparison.Ordinal);
        string registration=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host",
            "HostDefaultCropRegistration.cs"));
        Assert.DoesNotContain("(seed,MaterialRoles.Gamete)",registration,StringComparison.Ordinal);
        Assert.Contains("(GameteQualifiedItemId(owner,crop.SeedId),MaterialRoles.Gamete)",registration,
            StringComparison.Ordinal);
        string project=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host",
            "StardewGenetics.Host.csproj"));
        string package=File.ReadAllText(Path.Combine(root,"scripts","package-dev.ps1"));
        Assert.Contains("assets/sprites/auto_gamete.png",project,StringComparison.Ordinal);
        Assert.Contains("assets/sprites/auto_gamete.png",package,StringComparison.Ordinal);
        byte[] png=File.ReadAllBytes(Path.Combine(root,"StardewGenetics.Host","assets","sprites","auto_gamete.png"));
        Assert.True(png.Length>8&&png[0]==0x89&&png[1]==0x50&&png[2]==0x4E&&png[3]==0x47);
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

    [Fact]
    public void ContinuousCropCandidateCompletesDefaultTemplateAndPopulationGenes()
    {
        var core=LoadOfficial();
        var session=new RegistrationSession(core);
        var registry=session.ForOwner(Owner);
        var crops=new[]
        {
            new HostDefaultCropCandidate("Example.Regrow","Example.RegrowHarvest",true,true),
            new HostDefaultCropCandidate("Example.Single","Example.SingleHarvest",true,false)
        };
        Assert.Equal(2,HostDefaultCropRegistration.Register(core,registry,Owner,Template,crops,_=>{}));
        Assert.True(core.Definitions.TryGetSpecies(Template,out var template));
        Assert.False(template!.InitialGenes.ContainsKey("ContinuousHarvest"));
        Assert.False(template.InitialGenes.ContainsKey("RegrowthRate"));

        string regrow=HostDefaultCropRegistration.SpeciesId(Owner,"Example.Regrow");
        string single=HostDefaultCropRegistration.SpeciesId(Owner,"Example.Single");
        Assert.True(core.Definitions.TryGetSpecies(regrow,out var regrowing));
        Assert.True(core.Definitions.TryGetSpecies(single,out var annual));
        Assert.Equal(Enumerable.Repeat("Ch",template.InitialPloidy),regrowing!.InitialGenes["ContinuousHarvest"]);
        Assert.Equal(Enumerable.Repeat("r",template.InitialPloidy),regrowing.InitialGenes["RegrowthRate"]);
        Assert.All(regrowing.InitialPopulation,entry=>
        {
            Assert.Equal(Enumerable.Repeat("Ch",template.InitialPloidy),entry.Genes["ContinuousHarvest"]);
            Assert.Equal(Enumerable.Repeat("r",template.InitialPloidy),entry.Genes["RegrowthRate"]);
            Assert.Equal(regrowing.InitialGenes.Count,entry.Genes.Count);
        });
        Assert.False(annual!.InitialGenes.ContainsKey("ContinuousHarvest"));
        Assert.False(annual.InitialGenes.ContainsKey("RegrowthRate"));
        Assert.All(annual.InitialPopulation,entry=>
        {
            Assert.False(entry.Genes.ContainsKey("ContinuousHarvest"));
            Assert.False(entry.Genes.ContainsKey("RegrowthRate"));
        });

        session.Close();
        core.FreezeRules();
        var save=core.CreateSave("regrow-traits");
        var record=core.InitialMaterials.CreateTrackedFounder(save,regrow,"material-regrow",1,
            new GeneticTime("test:regrow",1),"event-regrow","node-regrow","family-regrow",new Random(5));
        var yield=new HashSet<string>(StringComparer.Ordinal){"StardewGenetics.Base.effect.yield_bonus"};
        var speed=new HashSet<string>(StringComparer.Ordinal){"StardewGenetics.Base.effect.regrowth_speed"};
        var continuous=new HashSet<string>(StringComparer.Ordinal){"StardewGenetics.Base.effect.continuous_harvest"};
        var values=HostHarvestTraits.Resolve(record,core.Phenotypes,yield,speed,continuous);
        Assert.NotNull(values);
        Assert.True(values!.ContinuousHarvest);
        Assert.True(values.ContinuousHarvestPresent);
        Assert.Equal(5,HostHarvestTraits.ResolveRegrowthDays(5,new[]{1,1,1,1,1},values,out _,out _));
    }
}
