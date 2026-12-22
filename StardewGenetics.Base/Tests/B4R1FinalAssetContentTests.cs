using StardewGenetics.Core.Content;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B4R1FinalAssetContentTests
{
    private static GeneticContentPack OfficialPack()=>
        BaseOfficialContent.ParseAsset(B2TestSupport.OfficialJson())[BaseOfficialContent.OwnerId];

    private static BreedingContentPack OfficialBreeding()=>
        BaseBreedingConfig.ParseSingle(File.ReadAllText(
            Path.Combine(B2TestSupport.BaseDirectory(),"assets","breeding.json")));

    private static string[] OfficialCropKeys(GeneticContentPack pack)
    {
        string prefix=BaseOfficialContent.OwnerId+".species.crop.";
        return pack.Bindings
            .Where(binding=>binding.AdapterId=="stardew"&&binding.Role==MaterialRoles.Seed&&
                binding.CarrierDefinitionId==null&&binding.SpeciesId.StartsWith(prefix,StringComparison.Ordinal)&&
                !binding.ObjectId.StartsWith("(O)"+BaseOfficialContent.SeedlingItemPrefix,StringComparison.Ordinal))
            .Select(binding=>binding.ObjectId.StartsWith("(O)",StringComparison.Ordinal)
                ?binding.ObjectId["(O)".Length..]:binding.ObjectId)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
    }

    private static Dictionary<string,GeneticContentPack> AsAsset(GeneticContentPack pack)=>
        new(){[BaseOfficialContent.OwnerId]=pack};

    private static GeneticContentPack WithSeedMapping(GeneticContentPack pack,string slug,string objectId)
    {
        var bindings=pack.Bindings.Select(binding=>
            binding.AdapterId=="stardew"&&binding.Role==MaterialRoles.Seed&&
            binding.CarrierDefinitionId==null&&binding.SpeciesId==BaseOfficialContent.SpeciesIdFor(slug)&&
            !binding.ObjectId.StartsWith("(O)"+BaseOfficialContent.SeedlingItemPrefix,StringComparison.Ordinal)
                ?binding with {ObjectId=objectId}
                :binding).ToArray();
        return pack with {Bindings=bindings};
    }

    [Fact]
    public void DefaultFinalContentDerivesAllOfficialSeedMappingsAndWorkbenchRecipe()
    {
        var pack=OfficialPack();
        var resolution=WorkbenchContentResolver.ResolveSeedMappings(
            new Dictionary<string,GeneticContentPack>{[BaseOfficialContent.OwnerId]=pack},
            OfficialCropKeys(pack),BaseOfficialContent.SpeciesSlugs);
        Assert.Empty(resolution.Diagnostics);
        Assert.Equal(BaseOfficialContent.SpeciesSlugs.Length,resolution.SeedBySlug.Count);
        Assert.Equal("(O)472",resolution.SeedBySlug["parsnip"]);
        Assert.All(BaseOfficialContent.SpeciesSlugs,slug=>Assert.True(resolution.SeedBySlug.ContainsKey(slug),slug));

        var config=OfficialBreeding();
        var recipe=WorkbenchContentResolver.BuildWorkbenchRecipe(config,"Breeding Workbench",out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.Equal(
            "388 25 771 10/Home/StardewGenetics.Base_Workbench 1/true/StardewGenetics.Base.genetics 1/Breeding Workbench",recipe);
    }

    [Fact]
    public void FinalSeedMappingEditChangesDerivedSeedlingSourceWithoutChangingStableItemIds()
    {
        var pack=WithSeedMapping(OfficialPack(),"parsnip","(O)475");
        var cropKeys=OfficialCropKeys(pack).Append("475").Distinct(StringComparer.Ordinal).ToArray();
        var resolution=WorkbenchContentResolver.ResolveSeedMappings(
            new Dictionary<string,GeneticContentPack>{[BaseOfficialContent.OwnerId]=pack},
            cropKeys,BaseOfficialContent.SpeciesSlugs);
        Assert.Empty(resolution.Diagnostics);
        Assert.Equal("(O)475",resolution.SeedBySlug["parsnip"]);
        Assert.Equal("(O)473",resolution.SeedBySlug["green_bean"]);
        Assert.Equal("StardewGenetics.Base_Seedling_parsnip",BaseOfficialContent.SeedlingItemId("parsnip"));
        Assert.Equal(BaseOfficialContent.SpeciesSlugs.Length,resolution.SeedBySlug.Count);
    }

    [Fact]
    public void FinalWorkbenchRecipeEditChangesDerivedRecipeAndUsesFinalTitle()
    {
        var edited=OfficialBreeding();
        edited.WorkbenchRecipe=new List<BreedingRecipeIngredient>
        {
            new(){ItemId="475",Count=5},
            new(){ItemId="771",Count=2}
        };
        var recipe=WorkbenchContentResolver.BuildWorkbenchRecipe(edited,"Edited Bench",out var diagnostics);
        Assert.Empty(diagnostics);
        Assert.Equal("475 5 771 2/Home/StardewGenetics.Base_Workbench 1/true/StardewGenetics.Base.genetics 1/Edited Bench",recipe);
    }

    [Fact]
    public void LegalFinalOverridesStayIsolatedByOwnerAndSharedAcrossConsumers()
    {
        var official=OfficialPack();
        var edited=WithSeedMapping(official,"parsnip","(O)475");
        var thirdParty=new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId="ThirdParty.Content",
            Version="1.0.0",
            Bindings=new[]
            {
                new SpeciesBinding("stardew","(O)999","seed",BaseOfficialContent.SpeciesIdFor("parsnip"))
            }
        };
        var asset=new Dictionary<string,GeneticContentPack>
        {
            [BaseOfficialContent.OwnerId]=edited,
            [thirdParty.OwnerId]=thirdParty
        };
        var resolution=WorkbenchContentResolver.ResolveSeedMappings(asset,
            OfficialCropKeys(edited).Append("475").Distinct(StringComparer.Ordinal).ToArray(),
            BaseOfficialContent.SpeciesSlugs);
        Assert.Empty(resolution.Diagnostics);
        Assert.Equal("(O)475",resolution.SeedBySlug["parsnip"]);

        int geneticsLoads=0,breedingLoads=0;
        var breeding=OfficialBreeding();
        breeding.NurseryFee=33;
        breeding.WorkbenchRecipe=new List<BreedingRecipeIngredient>
        {
            new(){ItemId="400",Count=3}
        };
        var provider=new BaseFinalContentProvider(
            ()=>{geneticsLoads++;return asset;},
            ()=>{breedingLoads++;return new Dictionary<string,BreedingContentPack>
            {
                [BaseOfficialContent.OwnerId]=breeding
            };},
            ()=>OfficialBreeding());
        var first=provider.GetBreedingConfig();
        var second=provider.GetBreedingConfig();
        Assert.Equal(33,first.NurseryFee);
        Assert.Equal(33,second.NurseryFee);
        Assert.Equal("400",first.WorkbenchRecipe[0].ItemId);
        Assert.Equal(1,breedingLoads);
        Assert.Equal("(O)475",
            WorkbenchContentResolver.ResolveSeedMappings(
                AsAsset(provider.GetBaseGeneticsPack()!),
                OfficialCropKeys(edited).Append("475").Distinct(StringComparer.Ordinal).ToArray(),
                BaseOfficialContent.SpeciesSlugs).SeedBySlug["parsnip"]);
        Assert.Equal(1,geneticsLoads);
    }

    [Fact]
    public void InvalidFinalReferencesProduceDiagnosticsAndSkipOnlyAffectedOutput()
    {
        var pack=WithSeedMapping(OfficialPack(),"parsnip","(O)999999");
        var cropKeys=OfficialCropKeys(OfficialPack());
        var resolution=WorkbenchContentResolver.ResolveSeedMappings(
            new Dictionary<string,GeneticContentPack>{[BaseOfficialContent.OwnerId]=pack},
            cropKeys,BaseOfficialContent.SpeciesSlugs);
        Assert.False(resolution.SeedBySlug.ContainsKey("parsnip"));
        Assert.Equal(BaseOfficialContent.SpeciesSlugs.Length-1,resolution.SeedBySlug.Count);
        Assert.Contains(resolution.Diagnostics,diagnostic=>
            diagnostic.Contains("parsnip",StringComparison.Ordinal)&&
            diagnostic.Contains("999999",StringComparison.Ordinal));

        var missingOwner=WorkbenchContentResolver.ResolveSeedMappings(
            new Dictionary<string,GeneticContentPack>(),cropKeys,BaseOfficialContent.SpeciesSlugs);
        Assert.Empty(missingOwner.SeedBySlug);
        Assert.Contains(missingOwner.Diagnostics,diagnostic=>
            diagnostic.Contains(BaseOfficialContent.OwnerId,StringComparison.Ordinal));

        var conflicting=OfficialPack();
        var bindings=conflicting.Bindings.Concat(new[]
        {
            new SpeciesBinding("stardew","(O)475","seed",BaseOfficialContent.SpeciesIdFor("parsnip"))
        }).ToArray();
        conflicting=conflicting with {Bindings=bindings};
        var conflictResolution=WorkbenchContentResolver.ResolveSeedMappings(
            new Dictionary<string,GeneticContentPack>{[BaseOfficialContent.OwnerId]=conflicting},
            OfficialCropKeys(conflicting).Append("475").Distinct(StringComparer.Ordinal).ToArray(),
            BaseOfficialContent.SpeciesSlugs);
        Assert.Equal("(O)472",conflictResolution.SeedBySlug["parsnip"]);
        Assert.Contains(conflictResolution.Diagnostics,diagnostic=>
            diagnostic.Contains("Conflicting seed mappings",StringComparison.Ordinal)&&
            diagnostic.Contains("parsnip",StringComparison.Ordinal));

        var invalidBreeding=new BreedingContentPack{WorkbenchRecipe=new List<BreedingRecipeIngredient>()};
        var fallbackRecipe=WorkbenchContentResolver.BuildWorkbenchRecipe(invalidBreeding,"Broken",out var recipeDiagnostics);
        Assert.Equal(
            "388 25 771 10/Home/StardewGenetics.Base_Workbench 1/true/StardewGenetics.Base.genetics 1/Broken",fallbackRecipe);
        Assert.Contains(recipeDiagnostics,diagnostic=>diagnostic.Contains("invalid",StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void FinalContentStateCachesRepeatedReadsAndRefreshesDerivedAssetsAfterInvalidation()
    {
        var v1=WithSeedMapping(OfficialPack(),"parsnip","(O)472");
        var v2=WithSeedMapping(OfficialPack(),"parsnip","(O)475");
        var breedingV1=OfficialBreeding();
        breedingV1.WorkbenchRecipe=new List<BreedingRecipeIngredient>{new(){ItemId="388",Count=25}};
        var breedingV2=OfficialBreeding();
        breedingV2.WorkbenchRecipe=new List<BreedingRecipeIngredient>{new(){ItemId="475",Count=4}};
        int geneticsLoads=0,breedingLoads=0;
        GeneticContentPack currentGenetics=v1;
        BreedingContentPack currentBreeding=breedingV1;
        var warnings=new List<string>();
        var provider=new BaseFinalContentProvider(
            ()=>{geneticsLoads++;return new Dictionary<string,GeneticContentPack>
            {
                [BaseOfficialContent.OwnerId]=currentGenetics
            };},
            ()=>{breedingLoads++;return new Dictionary<string,BreedingContentPack>
            {
                [BaseOfficialContent.OwnerId]=currentBreeding
            };},
            ()=>OfficialBreeding(),warnings.Add);
        var state=new WorkbenchFinalContentState(provider);
        var keys=OfficialCropKeys(v1).Append("475").Distinct(StringComparer.Ordinal).ToArray();

        Assert.Equal("(O)472",
            WorkbenchContentResolver.ResolveSeedMappings(AsAsset(provider.GetBaseGeneticsPack()!),keys,
                BaseOfficialContent.SpeciesSlugs).SeedBySlug["parsnip"]);
        Assert.Equal("388",provider.GetBreedingConfig().WorkbenchRecipe[0].ItemId);
        Assert.Equal("(O)472",
            WorkbenchContentResolver.ResolveSeedMappings(AsAsset(provider.GetBaseGeneticsPack()!),keys,
                BaseOfficialContent.SpeciesSlugs).SeedBySlug["parsnip"]);
        Assert.Equal(1,geneticsLoads);
        Assert.Equal(1,breedingLoads);
        Assert.True(provider.IsGeneticsCached);
        Assert.True(provider.IsBreedingCached);

        // 最终资产尚未收到失效通知时保持当前缓存，缓存失效后下一请求读取新版本。
        currentGenetics=v2;
        currentBreeding=breedingV2;
        Assert.Equal("(O)472",provider.GetBaseGeneticsPack()!.Bindings
            .Single(binding=>binding.Role==MaterialRoles.Seed&&
                binding.SpeciesId==BaseOfficialContent.SpeciesIdFor("parsnip")&&
                !binding.ObjectId.StartsWith("(O)"+BaseOfficialContent.SeedlingItemPrefix,
                    StringComparison.Ordinal)).ObjectId);
        state.OnAssetsInvalidated(new[]{"Data/Crops","Unrelated.Asset"});
        Assert.True(provider.IsGeneticsCached);
        Assert.Empty(state.TakePendingDerivedAssets());

        state.OnAssetsInvalidated(new[]{
            GeneticsContentAsset.Name,BaseOfficialContent.BreedingContentAssetName,
            GeneticsContentAsset.Name
        });
        Assert.False(provider.IsGeneticsCached);
        Assert.False(provider.IsBreedingCached);
        var pending=state.TakePendingDerivedAssets();
        Assert.Equal(new[]{WorkbenchFinalContentState.CropsAssetName,
            WorkbenchFinalContentState.CraftingRecipesAssetName},pending);
        Assert.False(state.HasPendingDerivedInvalidation);
        Assert.Empty(state.TakePendingDerivedAssets());

        Assert.Equal("(O)475",
            WorkbenchContentResolver.ResolveSeedMappings(AsAsset(provider.GetBaseGeneticsPack()!),keys,
                BaseOfficialContent.SpeciesSlugs).SeedBySlug["parsnip"]);
        Assert.Equal("475",provider.GetBreedingConfig().WorkbenchRecipe[0].ItemId);
        Assert.Equal(2,geneticsLoads);
        Assert.Equal(2,breedingLoads);
        Assert.Empty(warnings);
    }

    [Fact]
    public void ProviderHandlesSimulatedTimingFailuresRecursionAndRetriesWithoutStaleCache()
    {
        var official=OfficialPack();
        var edited=WithSeedMapping(official,"parsnip","(O)475");
        var warnings=new List<string>();
        int geneticsLoads=0;
        bool geneticsAvailable=false;
        var provider=new BaseFinalContentProvider(
            ()=>{
                geneticsLoads++;
                if(!geneticsAvailable)throw new InvalidOperationException("asset not ready");
                return new Dictionary<string,GeneticContentPack>{[BaseOfficialContent.OwnerId]=edited};
            },
            ()=>new Dictionary<string,BreedingContentPack>{[BaseOfficialContent.OwnerId]=OfficialBreeding()},
            ()=>OfficialBreeding(),warnings.Add);

        // 模拟最终资产在首次派生请求时尚未就绪：记录诊断但不缓存失败，也不回退磁盘。
        Assert.Null(provider.GetBaseGeneticsPack());
        Assert.Null(provider.GetBaseGeneticsPack());
        Assert.Equal(2,geneticsLoads);
        Assert.Single(warnings);
        Assert.Contains("could not be loaded",warnings[0],StringComparison.Ordinal);

        geneticsAvailable=true;
        var resolved=WorkbenchContentResolver.ResolveSeedMappings(AsAsset(provider.GetBaseGeneticsPack()!),
            OfficialCropKeys(edited).Append("475").Distinct(StringComparer.Ordinal).ToArray(),
            BaseOfficialContent.SpeciesSlugs);
        Assert.Empty(resolved.Diagnostics);
        Assert.Equal("(O)475",resolved.SeedBySlug["parsnip"]);
        Assert.Equal(3,geneticsLoads);
        Assert.NotNull(provider.GetBaseGeneticsPack());
        Assert.Equal(3,geneticsLoads);

        // 模拟递归解析：嵌套请求被安全拒绝且不重复调用加载器。
        int recursiveLoads=0;
        BaseFinalContentProvider? recursiveProvider=null;
        recursiveProvider=new BaseFinalContentProvider(
            ()=>{
                recursiveLoads++;
                Assert.Null(recursiveProvider!.GetBaseGeneticsPack());
                return new Dictionary<string,GeneticContentPack>{[BaseOfficialContent.OwnerId]=official};
            },
            ()=>new Dictionary<string,BreedingContentPack>{[BaseOfficialContent.OwnerId]=OfficialBreeding()},
            ()=>OfficialBreeding(),warnings.Add);
        Assert.NotNull(recursiveProvider.GetBaseGeneticsPack());
        Assert.Equal(1,recursiveLoads);
        Assert.Contains(warnings,message=>message.Contains("recursively",StringComparison.Ordinal));

        // 模拟育种最终资产无效时安全回退，并在后续可用时读取最终配置而不是长期缓存回退值。
        int finalBreedingLoads=0,fallbackLoads=0;
        bool finalBreedingValid=false;
        var fallback=OfficialBreeding();
        fallback.NurseryFee=11;
        var finalBreeding=OfficialBreeding();
        finalBreeding.NurseryFee=77;
        var breedingProvider=new BaseFinalContentProvider(
            ()=>new Dictionary<string,GeneticContentPack>{[BaseOfficialContent.OwnerId]=official},
            ()=>{
                finalBreedingLoads++;
                return finalBreedingValid
                    ?new Dictionary<string,BreedingContentPack>{[BaseOfficialContent.OwnerId]=finalBreeding}
                    :new Dictionary<string,BreedingContentPack>
                    {
                        [BaseOfficialContent.OwnerId]=new BreedingContentPack
                        {
                            WorkbenchRecipe=new List<BreedingRecipeIngredient>()
                        }
                    };
            },
            ()=>{fallbackLoads++;return fallback;},warnings.Add);
        Assert.Equal(11,breedingProvider.GetBreedingConfig().NurseryFee);
        Assert.Equal(11,breedingProvider.GetBreedingConfig().NurseryFee);
        Assert.Equal(2,finalBreedingLoads);
        Assert.True(fallbackLoads>=1);
        finalBreedingValid=true;
        Assert.Equal(77,breedingProvider.GetBreedingConfig().NurseryFee);
        Assert.True(breedingProvider.IsBreedingCached);
        Assert.Equal(77,breedingProvider.GetBreedingConfig().NurseryFee);
        Assert.Equal(3,finalBreedingLoads);
    }

    [Fact]
    public void WorkbenchRuntimeConsumesFinalContentEntryPointsInsteadOfDiskReads()
    {
        var content=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"Gameplay","WorkbenchContent.cs"));
        Assert.DoesNotContain("private Dictionary<string,string> SeedBySlug()",content,StringComparison.Ordinal);
        Assert.DoesNotContain("BaseOfficialContent.LoadAsset",content,StringComparison.Ordinal);
        Assert.Contains("Provider.GetBaseGeneticsPack()",content,StringComparison.Ordinal);
        Assert.Contains("Provider.GetBreedingConfig()",content,StringComparison.Ordinal);
        Assert.Contains("AssetsInvalidatedEventArgs",content,StringComparison.Ordinal);
        Assert.Contains("InvalidateCache",content,StringComparison.Ordinal);
        var modEntry=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"ModEntry.cs"));
        Assert.Contains("new BaseFinalContentProvider(",modEntry,StringComparison.Ordinal);
        Assert.Contains("AssetsInvalidated+=workbenchContent.OnAssetsInvalidated",modEntry,StringComparison.Ordinal);
        Assert.Contains("new BreedingRuntime(helper,Monitor,config,codexRuntime,finalContent,",modEntry,
            StringComparison.Ordinal);
        Assert.Contains("GameplayProfessionPolicies.Register",modEntry,StringComparison.Ordinal);
        Assert.Contains("RegisterGameplayPolicies",modEntry,StringComparison.Ordinal);
        var runtime=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),"BreedingRuntime.cs"));
        Assert.DoesNotContain("BaseBreedingConfigRuntime",runtime,StringComparison.Ordinal);
        Assert.Contains("finalContent.GetBreedingConfig()",runtime,StringComparison.Ordinal);
    }
}
