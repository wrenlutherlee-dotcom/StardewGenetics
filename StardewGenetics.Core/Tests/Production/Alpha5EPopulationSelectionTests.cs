using StardewGenetics.Core.Content;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>Alpha.5-E：高组合数命名始祖群先按既有随机路径选中后直接登记，不再触发有界条件枚举上限。</summary>
public sealed class Alpha5EPopulationSelectionTests
{
    private const string Owner="StardewGenetics.Base";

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
        core.FreezeRules();
        return core;
    }

    [Fact]
    public void PreselectedGrapeEfficiencyFounderRegistersWithoutConditionalEnumerationOrChangingGenes()
    {
        var core=LoadOfficial();
        string species=Owner+".species.crop.grape";
        string population=Owner+".population.grape.efficiency";
        var selected=core.InitialMaterials.Select(species,new Random(17),null,population);
        Assert.NotNull(selected);
        var save=core.CreateSave("alpha5e-population");
        var time=new GeneticTime("test:"+save.SaveId,1);
        var registered=core.InitialMaterials.CreateTrackedFounder(save,selected!,species,"grape-founder",1,time,
            "grape-founder-event","grape-founder-node","grape-founder-family");
        Assert.Equal("grape-founder",registered.MaterialId);
        Assert.Equal(selected!.Material.Identity.SpeciesId,registered.Material.Identity.SpeciesId);
        Assert.Equal(selected.Material.Kind,registered.Material.Kind);
        Assert.Equal(selected.Material.Ploidy,registered.Material.Ploidy);
        Assert.Equal(selected.Material.Genes.Count,registered.Material.Genes.Count);
        foreach(var gene in selected.Material.Genes)
            Assert.Equal(gene.Value,registered.Material.Genes[gene.Key]);
        Assert.NotNull(registered.Lineage);
        Assert.Equal("grape-founder-node",registered.Lineage!.NodeId);
        Assert.Equal("grape-founder-family",registered.Lineage.FamilyId);
        Assert.True(save.Lineage.TryGet("grape-founder-node",out _));
        Assert.NotNull(save.Lifecycle.Find("grape-founder"));

        var repeated=core.InitialMaterials.CreateTrackedFounder(save,selected,species,"grape-founder",1,time,
            "grape-founder-event","grape-founder-node","grape-founder-family");
        Assert.Equal("grape-founder",repeated.MaterialId);
        Assert.Equal(registered.Material.Genes.Count,repeated.Material.Genes.Count);
    }

    [Fact]
    public void PreselectedFounderRegistrationRejectsStaleOrAlreadyBoundRecords()
    {
        var core=LoadOfficial();
        string species=Owner+".species.crop.strawberry";
        string population=Owner+".population.strawberry.special";
        var selected=core.InitialMaterials.Select(species,new Random(23),null,population);
        Assert.NotNull(selected);
        var save=core.CreateSave("alpha5e-population-invalid");
        var time=new GeneticTime("test:"+save.SaveId,1);
        var bound=selected! with { MaterialId="already-bound" };
        Assert.Throws<ArgumentException>(()=>core.InitialMaterials.CreateTrackedFounder(save,bound,species,
            "strawberry-founder",1,time,"event","node","family"));
        var stale=selected with
        {
            Material=selected.Material with
            {
                Identity=selected.Material.Identity with { RuleFingerprint=new string('f',64) }
            }
        };
        Assert.Throws<ArgumentException>(()=>core.InitialMaterials.CreateTrackedFounder(save,stale,species,
            "strawberry-founder",1,time,"event","node","family"));
        Assert.Null(save.Lifecycle.Find("strawberry-founder"));
    }
}
