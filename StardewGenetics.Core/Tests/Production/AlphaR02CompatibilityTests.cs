using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>
/// Alpha R02: regression audit for save-load crop scanning (forage crops without
/// regular seed index), ordinary-operation interception scope and Harmony target
/// boundaries on the Farm Queue tilling/watering/chopping/mining paths.
/// </summary>
public sealed class AlphaR02CompatibilityTests
{
    [Fact]
    public void CropScannerSkipsForageAndNullSeedIndexCropsAndGuardsLoadedLocations()
    {
        string scanner=Read("StardewGenetics.Host","SmapiCropInventoryScanner.cs");
        Assert.Contains("HostPlantSite.TryGetRegularSeedId(plant.Crop,out var seedId)",scanner,
            StringComparison.Ordinal);
        Assert.Contains("if(!HostPlantSite.TryGetRegularSeedId(plant.Crop,out var seedId))continue;",
            scanner,StringComparison.Ordinal);
        Assert.DoesNotContain("netSeedIndex.Value.ToString",scanner,StringComparison.Ordinal);

        string site=Read("StardewGenetics.Host","HostPlantSite.cs");
        Assert.Contains("crop.forageCrop.Value",site,StringComparison.Ordinal);
        Assert.Contains("string.IsNullOrWhiteSpace(crop.whichForageCrop.Value)",site,StringComparison.Ordinal);
        Assert.Contains("string? raw=crop.netSeedIndex.Value;",site,StringComparison.Ordinal);
        Assert.Contains("if(string.IsNullOrWhiteSpace(raw)||raw==\"0\")return false;",site,
            StringComparison.Ordinal);
        Assert.Contains("if(location.terrainFeatures!=null)",site,StringComparison.Ordinal);
        Assert.Contains("if(location.Objects!=null)",site,StringComparison.Ordinal);
        Assert.Contains("if(location.Objects==null)continue;",site,StringComparison.Ordinal);
    }

    [Fact]
    public void OrdinaryInterceptionPreservesUnmappedItemsAndProtectsMappedOrBoundSeeds()
    {
        string policy=Read("StardewGenetics.Host","HostPlantingInputPolicy.cs");
        Assert.Contains("bool hasGeneticBinding,bool ordinaryHostAvailable",policy,StringComparison.Ordinal);
        Assert.Contains("=>isOrdinarySeed&&(hasGeneticBinding||hasExplicitSeedMapping);",
            policy,StringComparison.Ordinal);
        Assert.True(HostPlantingInputPolicy.ShouldIntercept(true,true,false,false));
        Assert.False(HostPlantingInputPolicy.ShouldIntercept(true,false,false,false));
        Assert.True(HostPlantingInputPolicy.ShouldIntercept(true,true,false,true));
        Assert.True(HostPlantingInputPolicy.ShouldIntercept(true,true,true,false));
        Assert.True(HostPlantingInputPolicy.ShouldIntercept(true,false,true,false));
        Assert.False(HostPlantingInputPolicy.ShouldIntercept(false,true,true,true));

        string entry=Read("StardewGenetics.Host","ModEntry.cs");
        Assert.True(entry.Split(
            "HostPlantingInputPolicy.ShouldIntercept(isOrdinarySeed,hasExplicitSeedMapping,",
            StringSplitOptions.None).Length-1>=2);
        Assert.Contains("bool hasGeneticBinding=seed.modData.ContainsKey(SmapiMaterialBinding.Key);",
            entry,StringComparison.Ordinal);
        Assert.Contains("!founderBootstrapBlocked",entry,StringComparison.Ordinal);
        Assert.Contains("()=>!blocked&&!founderBootstrapBlocked&&founderBootstrap!=null&&save!=null&&",
            entry,StringComparison.Ordinal);

        string planting=Read("StardewGenetics.Host","SmapiPlantingInputHook.cs");
        Assert.Contains("nameof(HoeDirt.plant)",planting,StringComparison.Ordinal);
        Assert.Contains("mappedSeed?.Invoke(__0)!=true",planting,StringComparison.Ordinal);
        Assert.Contains("ReferenceEquals(__instance,authorization.Dirt)",planting,StringComparison.Ordinal);
        Assert.Contains("if(vanillaPlantingDepth>0)return true;",planting,StringComparison.Ordinal);
        Assert.Contains("vanillaPlantingDepth++;",planting,StringComparison.Ordinal);
        Assert.Contains("nameof(Finalizer)",planting,StringComparison.Ordinal);
        Assert.Contains("out int __state",planting,StringComparison.Ordinal);
        Assert.Contains("Finalizer(Exception? __exception,int __state)",planting,StringComparison.Ordinal);
        Assert.Contains("UnmanagedSeedOriginKey",planting,StringComparison.Ordinal);
        Assert.Contains("mixedSeedPlantingDepth>0",planting,StringComparison.Ordinal);
        Assert.Contains("nameof(PlantPostfix)",planting,StringComparison.Ordinal);
        string bootstrap=Read("StardewGenetics.Host","SmapiFounderBootstrap.cs");
        Assert.Contains("crop.modData.ContainsKey(SmapiPlantingInputHook.UnmanagedSeedOriginKey)",
            bootstrap,StringComparison.Ordinal);
        string adapter=Read("StardewGenetics.Host","SmapiVanillaPlantingAdapter.cs");
        Assert.Contains("AuthorizePlanting(proof.Dirt,seedObjectId,proof.Player)",adapter,StringComparison.Ordinal);

        string forage=Read("StardewGenetics.Host","SmapiWildForagePickupHook.cs");
        Assert.Contains("if(!facts.HasGeneticBinding)",forage,StringComparison.Ordinal);
        Assert.Contains("if(!hostAvailable)return null;",forage,StringComparison.Ordinal);
        Assert.Contains("ClassifyBranch(core.Bindings,facts)",forage,StringComparison.Ordinal);

        string machine=Read("StardewGenetics.Host","SmapiMachineHook.cs");
        Assert.Contains("ordinaryInterceptionAvailable?.Invoke()!=false",machine,StringComparison.Ordinal);
        Assert.Contains("SmapiBatchHook.IsManaged(item)||",machine,StringComparison.Ordinal);
        Assert.Contains("ordinaryAvailable=null",machine,StringComparison.Ordinal);

        string shop=Read("StardewGenetics.Host","SmapiShopSeedPurchaseHook.cs");
        Assert.Contains("bool boundOffer=item is Item offerItem&&SmapiBatchHook.IsManaged(offerItem);",
            shop,StringComparison.Ordinal);
        Assert.Contains("if(!boundOffer&&Context.IsMainPlayer)return null;",shop,StringComparison.Ordinal);
        Assert.Contains("return Failure(\"shop-host-unavailable\",null,false,log);",shop,
            StringComparison.Ordinal);
    }

    [Fact]
    public void HostHarmonyScopeLeavesOrdinaryToolChainsUnpatchedAndKeepsBoundCropProtection()
    {
        string hostDir=Path.Combine(RepoRoot(),"StardewGenetics.Host");
        string[] forbiddenTargets=
        {
            "DoFunction","makeHoeDirt","GetToolLocation","Farmer.useTool","Tool.Update",
            "FarmerSprite","HoeDirt.performToolAction(Hoe"
        };
        foreach(string file in Directory.GetFiles(hostDir,"*.cs",SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal)))
        {
            string text=File.ReadAllText(file);
            foreach(string forbidden in forbiddenTargets)
                Assert.False(text.Contains(forbidden,StringComparison.Ordinal),
                    $"{Path.GetFileName(file)}: {forbidden}");
        }

        string removal=Read("StardewGenetics.Host","SmapiPlantRemovalHook.cs");
        int prefix=removal.IndexOf("private static bool Prefix(HoeDirt __instance",StringComparison.Ordinal);
        Assert.True(prefix>=0);
        string body=removal[prefix..];
        Assert.Contains("if(__instance.crop==null)",body,StringComparison.Ordinal);
        Assert.Contains("return true;",body,StringComparison.Ordinal);
        Assert.Contains("t.isHeavyHitter()&&",body,StringComparison.Ordinal);
        Assert.Contains("t is not Hoe&&t is not MeleeWeapon",body,StringComparison.Ordinal);
        Assert.Contains("deadCropScythe=t!=null&&t.isScythe()&&dead;",body,StringComparison.Ordinal);
        Assert.Contains("if(!destructiveTool&&!destructiveDamage&&!deadCropScythe)",body,StringComparison.Ordinal);
        Assert.Contains("if(!__instance.crop.modData.ContainsKey(SmapiMaterialBinding.Key))",body,
            StringComparison.Ordinal);

        string targets=Read("StardewGenetics.Host","SmapiHarmonyTargets.cs");
        Assert.Contains("target.DeclaringType!=type",targets,StringComparison.Ordinal);
        Assert.Contains("is inherited from",targets,StringComparison.Ordinal);
    }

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

    private static string Read(params string[] parts)=>File.ReadAllText(
        Path.Combine(new[]{RepoRoot()}.Concat(parts).ToArray()));
}
