using StardewGenetics.Core.Content;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>最终遗传资产派生的实验植株种子映射及诊断结果。</summary>
internal sealed class SeedMappingResolution
{
    internal SeedMappingResolution(IReadOnlyDictionary<string,string> seedBySlug,
        IReadOnlyList<string> diagnostics)
    {
        SeedBySlug=seedBySlug;
        Diagnostics=diagnostics;
    }

    /// <summary>官方物种 slug 到种子物品 ID 的有效映射；只包含引用存在的作物数据键。</summary>
    internal IReadOnlyDictionary<string,string> SeedBySlug {get;}
    /// <summary>缺失、冲突或非法引用等诊断；有效映射仍可继续使用。</summary>
    internal IReadOnlyList<string> Diagnostics {get;}
}

/// <summary>从最终遗传/育种内容资产派生 Base 工作台游戏内容，不直接读取磁盘资产。</summary>
internal static class WorkbenchContentResolver
{
    /// <summary>根据最终遗传内容资产与当前 Data/Crops 键派生实验植株种子映射。</summary>
    internal static SeedMappingResolution ResolveSeedMappings(
        IReadOnlyDictionary<string,GeneticContentPack>? finalAsset,
        IReadOnlyCollection<string>? availableCropKeys,
        IReadOnlyList<string>? speciesSlugs)
    {
        var diagnostics=new List<string>();
        if(finalAsset==null)
        {
            diagnostics.Add("Final genetic content asset is unavailable; seedling crop mappings were not derived.");
            return new(new Dictionary<string,string>(StringComparer.Ordinal),diagnostics.AsReadOnly());
        }
        if(!finalAsset.TryGetValue(BaseOfficialContent.OwnerId,out var pack)||pack==null)
        {
            diagnostics.Add(
                $"Final genetic content asset does not contain owner '{BaseOfficialContent.OwnerId}'.");
            return new(new Dictionary<string,string>(StringComparer.Ordinal),diagnostics.AsReadOnly());
        }
        if(!string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
        {
            diagnostics.Add(
                $"Final genetic content pack owner '{pack.OwnerId}' does not match '{BaseOfficialContent.OwnerId}'.");
            return new(new Dictionary<string,string>(StringComparer.Ordinal),diagnostics.AsReadOnly());
        }
        return ResolveSeedMappings(pack,availableCropKeys,speciesSlugs);
    }

    /// <summary>根据已解析的 Base 官方最终遗传内容包与当前 Data/Crops 键派生实验植株种子映射。</summary>
    internal static SeedMappingResolution ResolveSeedMappings(
        GeneticContentPack? pack,
        IReadOnlyCollection<string>? availableCropKeys,
        IReadOnlyList<string>? speciesSlugs)
    {
        var diagnostics=new List<string>();
        var map=new Dictionary<string,string>(StringComparer.Ordinal);
        if(pack==null)
        {
            diagnostics.Add("Final genetic content pack is unavailable; seedling crop mappings were not derived.");
            return new(map,diagnostics.AsReadOnly());
        }
        if(!string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
        {
            diagnostics.Add(
                $"Final genetic content pack owner '{pack.OwnerId}' does not match '{BaseOfficialContent.OwnerId}'.");
            return new(map,diagnostics.AsReadOnly());
        }
        var slugs=speciesSlugs?.Where(slug=>!string.IsNullOrWhiteSpace(slug))
            .Distinct(StringComparer.Ordinal).ToArray()??Array.Empty<string>();
        var official=new HashSet<string>(slugs,StringComparer.Ordinal);
        var cropKeys=new HashSet<string>(availableCropKeys??Array.Empty<string>(),StringComparer.Ordinal);
        string prefix=BaseOfficialContent.OwnerId+".species.crop.";
        var raw=new Dictionary<string,string>(StringComparer.Ordinal);
        var bindings=pack.Bindings??Array.Empty<SpeciesBinding>();
        foreach(var binding in bindings)
        {
            if(binding==null)
            {
                diagnostics.Add("Final genetic content contains a null binding entry.");
                continue;
            }
            if(!string.Equals(binding.AdapterId,"stardew",StringComparison.Ordinal)||
                !string.Equals(binding.Role,MaterialRoles.Seed,StringComparison.Ordinal)||
                binding.CarrierDefinitionId!=null||
                string.IsNullOrWhiteSpace(binding.SpeciesId)||
                !binding.SpeciesId.StartsWith(prefix,StringComparison.Ordinal)||
                string.IsNullOrWhiteSpace(binding.ObjectId)||
                binding.ObjectId.StartsWith("(O)"+BaseOfficialContent.SeedlingItemPrefix,
                    StringComparison.Ordinal))
                continue;
            string slug=binding.SpeciesId[prefix.Length..];
            if(string.IsNullOrWhiteSpace(slug)||!official.Contains(slug))continue;
            if(raw.TryGetValue(slug,out var existing))
            {
                if(!string.Equals(existing,binding.ObjectId,StringComparison.Ordinal))
                    diagnostics.Add(
                        $"Conflicting seed mappings for species '{BaseOfficialContent.SpeciesIdFor(slug)}': "+
                        $"'{existing}' retained and '{binding.ObjectId}' ignored.");
                continue;
            }
            raw.Add(slug,binding.ObjectId);
        }
        foreach(var slug in slugs)
        {
            if(!raw.TryGetValue(slug,out var seedObjectId))
            {
                diagnostics.Add(
                    $"Final genetic content has no seed mapping for official species '{BaseOfficialContent.SpeciesIdFor(slug)}'.");
                continue;
            }
            string cropKey=seedObjectId.StartsWith("(O)",StringComparison.Ordinal)
                ?seedObjectId["(O)".Length..]:seedObjectId;
            if(string.IsNullOrWhiteSpace(cropKey)||!cropKeys.Contains(cropKey))
            {
                diagnostics.Add(
                    $"Seed mapping for species '{BaseOfficialContent.SpeciesIdFor(slug)}' references missing Data/Crops key "+
                    $"'{cropKey}' (mapping '{seedObjectId}'); seedling crop data skipped.");
                continue;
            }
            map.Add(slug,seedObjectId);
        }
        return new(map,diagnostics.AsReadOnly());
    }

    /// <summary>根据最终育种配置生成工作台配方字符串；无效配置给出诊断并回退官方候选默认值。</summary>
    internal static string BuildWorkbenchRecipe(BreedingContentPack? config,string? title,
        out IReadOnlyList<string> diagnostics)
    {
        var messages=new List<string>();
        var effective=config;
        if(effective==null)
        {
            messages.Add("Final breeding content asset is unavailable; official default workbench recipe used.");
            effective=BaseBreedingConfig.Default();
        }
        else if(!effective.Valid())
        {
            messages.Add("Final breeding content asset is invalid; official default workbench recipe used.");
            effective=BaseBreedingConfig.Default();
        }
        var ingredients=effective.WorkbenchRecipe
            .Select(item=>item.ItemId+" "+item.Count.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .ToArray();
        string displayTitle=string.IsNullOrWhiteSpace(title)?BaseOfficialContent.WorkbenchId:title;
        string condition=TechnologyUnlockResolver.SpaceCoreRecipeCondition(
            TechnologyUnlockResolver.EffectiveWorkbenchUnlockLevel(effective.Progression));
        string recipe=string.Join(" ",ingredients)+"/Home/"+BaseOfficialContent.WorkbenchId+" 1/true/"+condition+"/"+
            displayTitle;
        diagnostics=messages.AsReadOnly();
        return recipe;
    }
}

/// <summary>
/// Base 最终内容资产的共享缓存与解析入口：统一遗传资产与育种配置读取、失效刷新和安全回退，
/// 供工作台内容与育种运行时共同消费，避免各模块使用不同的磁盘或过期配置。
/// </summary>
internal sealed class BaseFinalContentProvider
{
    private readonly Func<Dictionary<string,GeneticContentPack>?> loadGeneticsAsset;
    private readonly Func<Dictionary<string,BreedingContentPack>?> loadBreedingAsset;
    private readonly Func<BreedingContentPack?> loadOfficialBreedingFallback;
    private readonly Action<string>? warn;
    private GeneticContentPack? geneticsPack;
    private bool geneticsLoaded;
    private bool resolvingGenetics;
    private string? lastGeneticsFailure;
    private BreedingContentPack? breedingConfig;
    private bool breedingLoaded;
    private bool resolvingBreeding;
    private string? lastBreedingFailure;
    private string? lastBreedingFallbackFailure;

    internal BaseFinalContentProvider(
        Func<Dictionary<string,GeneticContentPack>?> loadGeneticsAsset,
        Func<Dictionary<string,BreedingContentPack>?> loadBreedingAsset,
        Func<BreedingContentPack?> loadOfficialBreedingFallback,
        Action<string>? warn=null)
    {
        this.loadGeneticsAsset=loadGeneticsAsset??throw new ArgumentNullException(nameof(loadGeneticsAsset));
        this.loadBreedingAsset=loadBreedingAsset??throw new ArgumentNullException(nameof(loadBreedingAsset));
        this.loadOfficialBreedingFallback=loadOfficialBreedingFallback??
            throw new ArgumentNullException(nameof(loadOfficialBreedingFallback));
        this.warn=warn;
    }

    /// <summary>是否已缓存有效的最终育种配置。</summary>
    internal bool IsBreedingCached=>breedingLoaded;
    /// <summary>是否已缓存有效的最终官方遗传内容包。</summary>
    internal bool IsGeneticsCached=>geneticsLoaded;

    /// <summary>取得最终资产中的 Base 官方遗传内容包；缺失/非法时记录诊断并返回 null，不绕过最终资产读取磁盘。</summary>
    internal GeneticContentPack? GetBaseGeneticsPack()
    {
        if(geneticsLoaded)return geneticsPack;
        if(resolvingGenetics)
        {
            WarnOnce(ref lastGeneticsFailure,
                "Base final genetic content asset resolution re-entered recursively; nested mapping request ignored.");
            return null;
        }
        resolvingGenetics=true;
        try
        {
            Dictionary<string,GeneticContentPack>? asset;
            try
            {
                asset=loadGeneticsAsset();
            }
            catch(Exception ex)
            {
                WarnOnce(ref lastGeneticsFailure,
                    $"Base final genetic content asset could not be loaded ({ex.GetType().Name}); seedling crop mappings are unavailable until it reloads.");
                return null;
            }
            if(asset==null||!asset.TryGetValue(BaseOfficialContent.OwnerId,out var pack)||pack==null||
                !string.Equals(pack.OwnerId,BaseOfficialContent.OwnerId,StringComparison.Ordinal))
            {
                WarnOnce(ref lastGeneticsFailure,
                    $"Base final genetic content asset is missing or invalid for owner '{BaseOfficialContent.OwnerId}'; seedling crop mappings are unavailable until it reloads.");
                return null;
            }
            geneticsPack=pack;
            geneticsLoaded=true;
            lastGeneticsFailure=null;
            return geneticsPack;
        }
        finally
        {
            resolvingGenetics=false;
        }
    }

    /// <summary>取得最终育种配置副本；在校验失败时按既有安全策略回退官方文件/默认值并记录诊断。</summary>
    internal BreedingContentPack GetBreedingConfig(bool forceRefresh=false)
    {
        if(forceRefresh)InvalidateBreeding();
        if(breedingLoaded)return breedingConfig!.Clone();
        if(resolvingBreeding)
        {
            WarnOnce(ref lastBreedingFailure,
                "Base final breeding content resolution re-entered recursively; official default configuration used.");
            return BaseBreedingConfig.Default();
        }
        resolvingBreeding=true;
        try
        {
            string? failure=null;
            try
            {
                var asset=loadBreedingAsset();
                if(asset!=null&&asset.TryGetValue(BaseOfficialContent.OwnerId,out var pack)&&pack!=null&&
                    pack.Valid())
                {
                    breedingConfig=pack.Clone();
                    breedingLoaded=true;
                    lastBreedingFailure=null;
                    return breedingConfig.Clone();
                }
                failure="missing or invalid";
            }
            catch(Exception ex)
            {
                failure=$"load failed ({ex.GetType().Name})";
            }
            WarnOnce(ref lastBreedingFailure,
                $"Base final breeding content asset is {failure}; using the official fallback configuration until it reloads.");
            try
            {
                var fallback=loadOfficialBreedingFallback();
                if(fallback!=null&&fallback.Valid())return fallback.Clone();
                WarnOnce(ref lastBreedingFallbackFailure,
                    "Base official breeding fallback asset is invalid; built-in defaults used.");
            }
            catch(Exception ex)
            {
                WarnOnce(ref lastBreedingFallbackFailure,
                    $"Base official breeding fallback could not be loaded ({ex.GetType().Name}); built-in defaults used.");
            }
            return BaseBreedingConfig.Default();
        }
        finally
        {
            resolvingBreeding=false;
        }
    }

    /// <summary>清除最终遗传内容缓存；下一次读取重新请求最终资产。</summary>
    internal bool InvalidateGenetics()
    {
        bool changed=geneticsLoaded||geneticsPack!=null;
        geneticsLoaded=false;
        geneticsPack=null;
        lastGeneticsFailure=null;
        return changed;
    }

    /// <summary>清除最终育种配置缓存；下一次读取重新请求最终资产。</summary>
    internal bool InvalidateBreeding()
    {
        bool changed=breedingLoaded||breedingConfig!=null;
        breedingLoaded=false;
        breedingConfig=null;
        lastBreedingFailure=null;
        lastBreedingFallbackFailure=null;
        return changed;
    }

    private void WarnOnce(ref string? state,string message)
    {
        if(string.Equals(state,message,StringComparison.Ordinal))return;
        state=message;
        warn?.Invoke(message);
    }
}

/// <summary>
/// 最终内容资产失效后的派生游戏资产刷新队列：立即清除共享缓存，并在后续更新安全地失效
/// Data/Crops 与 Data/CraftingRecipes，避免在 AssetsInvalidated 回调内递归触发失效。
/// </summary>
internal sealed class WorkbenchFinalContentState
{
    internal const string CropsAssetName="Data/Crops";
    internal const string CraftingRecipesAssetName="Data/CraftingRecipes";
    internal const string SpecialOrdersAssetName="Data/SpecialOrders";
    internal const string SpecialOrderStringsAssetName="Strings/SpecialOrderStrings";
    private readonly BaseFinalContentProvider provider;
    private bool cropsPending;
    private bool recipesPending;
    private bool specialOrdersPending;
    private bool specialOrderStringsPending;

    internal WorkbenchFinalContentState(BaseFinalContentProvider provider)
    {
        this.provider=provider??throw new ArgumentNullException(nameof(provider));
    }

    internal BaseFinalContentProvider Provider=>provider;
    internal bool HasPendingDerivedInvalidation=>cropsPending||recipesPending||specialOrdersPending||specialOrderStringsPending;

    /// <summary>处理 SMAPI 最终资产失效通知：只匹配对应最终资产名，并合并待刷新派生资产。</summary>
    internal void OnAssetsInvalidated(IEnumerable<string>? assetNames)
    {
        if(assetNames==null)return;
        bool genetics=false,breeding=false,commissions=false;
        foreach(var raw in assetNames)
        {
            string name=Normalize(raw);
            if(name.Length==0)continue;
            if(name.Equals(GeneticsContentAsset.Name,StringComparison.OrdinalIgnoreCase))genetics=true;
            else if(name.Equals(BaseOfficialContent.BreedingContentAssetName,StringComparison.OrdinalIgnoreCase))
                breeding=true;
            else if(name.Equals(BaseOfficialContent.CommissionContentAssetName,StringComparison.OrdinalIgnoreCase))
                commissions=true;
        }
        if(genetics)
        {
            provider.InvalidateGenetics();
            cropsPending=true;
        }
        if(breeding)
        {
            provider.InvalidateBreeding();
            recipesPending=true;
        }
        if(commissions)
        {
            specialOrdersPending=true;
            specialOrderStringsPending=true;
        }
    }

    /// <summary>取出并清空待失效的派生游戏资产名称列表。</summary>
    internal IReadOnlyList<string> TakePendingDerivedAssets()
    {
        if(!cropsPending&&!recipesPending&&!specialOrdersPending&&!specialOrderStringsPending)
            return Array.Empty<string>();
        var result=new List<string>(4);
        if(cropsPending)result.Add(CropsAssetName);
        if(recipesPending)result.Add(CraftingRecipesAssetName);
        if(specialOrdersPending)result.Add(SpecialOrdersAssetName);
        if(specialOrderStringsPending)result.Add(SpecialOrderStringsAssetName);
        cropsPending=false;
        recipesPending=false;
        specialOrdersPending=false;
        specialOrderStringsPending=false;
        return result.AsReadOnly();
    }

    private static string Normalize(string? name)=>
        (name??string.Empty).Trim().Replace('\\','/');
}
