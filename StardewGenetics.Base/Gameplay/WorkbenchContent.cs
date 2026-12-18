using System.Reflection;
using Microsoft.Xna.Framework.Graphics;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.GameData.BigCraftables;
using StardewValley.GameData.Crops;
using StardewValley.GameData.Objects;
using StardewValley.Objects;
using SObject=StardewValley.Object;

namespace StardewGenetics.Base;

/// <summary>
/// Base 官方游戏内容资产：育种工作台实体/配方/像素贴图、各官方物种实验植株物品与作物数据。
/// 通过 SMAPI AssetRequested 提供正式内容，仍允许 Content Patcher 按资产规则覆盖。
/// </summary>
internal sealed class WorkbenchContent
{
    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly GeneticsBrowserText text;
    private readonly WorkbenchFinalContentState finalContent;
    private readonly string modDirectory;

    internal WorkbenchContent(IModHelper helper,IMonitor monitor,WorkbenchFinalContentState finalContent,
        string modDirectory)
    {
        this.helper=helper??throw new ArgumentNullException(nameof(helper));
        this.monitor=monitor??throw new ArgumentNullException(nameof(monitor));
        this.finalContent=finalContent??throw new ArgumentNullException(nameof(finalContent));
        this.modDirectory=modDirectory??throw new ArgumentNullException(nameof(modDirectory));
        text=new GeneticsBrowserText(key=>helper.Translation.Get(key));
    }

    /// <summary>接收最终资产失效通知并排队刷新派生游戏资产。</summary>
    internal void OnAssetsInvalidated(object? sender,AssetsInvalidatedEventArgs e)
    {
        if(e.NamesWithoutLocale==null)return;
        finalContent.OnAssetsInvalidated(e.NamesWithoutLocale.Select(name=>name.Name));
    }

    /// <summary>在更新帧安全失效已排队刷新的派生资产，避免在失效回调中递归失效。</summary>
    internal void OnUpdateTicked()
    {
        foreach(var assetName in finalContent.TakePendingDerivedAssets())
        {
            try
            {
                helper.GameContent.InvalidateCache(assetName);
            }
            catch(Exception ex)
            {
                monitor.Log(
                    $"Base workbench derived asset '{assetName}' could not be invalidated after final content changed: {ex.GetType().Name}",
                    LogLevel.Warn);
            }
        }
    }

    private void LogDiagnostics(string scope,IReadOnlyList<string> diagnostics)
    {
        foreach(var diagnostic in diagnostics)
            monitor.Log($"Base workbench {scope} diagnostic: {diagnostic}",LogLevel.Warn);
    }

    internal void OnAssetRequested(object? sender,AssetRequestedEventArgs e)
    {
        if(e.NameWithoutLocale.IsEquivalentTo(BaseOfficialContent.BreedingContentAssetName))
        {
            e.LoadFrom(()=>BaseBreedingConfig.LoadAsset(modDirectory),AssetLoadPriority.Medium);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo(BaseOfficialContent.WorkbenchTextureAsset))
        {
            e.LoadFrom(()=>helper.ModContent.Load<Texture2D>("assets/sprites/workbench.png"),
                AssetLoadPriority.Exclusive);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo(BaseOfficialContent.SeedlingTextureAsset))
        {
            e.LoadFrom(()=>helper.ModContent.Load<Texture2D>("assets/sprites/seedlings.png"),
                AssetLoadPriority.Exclusive);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo("Data/Objects"))
        {
            e.Edit(EditObjects,AssetEditPriority.Default);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo("Data/BigCraftables"))
        {
            e.Edit(EditBigCraftables,AssetEditPriority.Default);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo("Data/CraftingRecipes"))
        {
            e.Edit(EditCraftingRecipes,AssetEditPriority.Default);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo("Data/Crops"))
        {
            e.Edit(EditCrops,AssetEditPriority.Default);
        }
    }

    private void EditObjects(IAssetData asset)
    {
        var objects=asset.AsDictionary<string,ObjectData>().Data;
        int index=0;
        foreach(var slug in BaseOfficialContent.SpeciesSlugs)
        {
            string id=BaseOfficialContent.SeedlingItemId(slug);
            string name=text.SafeText("item.seedling."+slug,id);
            string description=text.SafeText("item.seedling.description."+slug,text.Text("item.seedling.description"));
            objects[id]=new ObjectData
            {
                Name=id,
                DisplayName=name,
                Description=description,
                Type="Seeds",
                Category=-74,
                Price=0,
                Texture=BaseOfficialContent.SeedlingTextureAsset,
                SpriteIndex=index,
                Edibility=-300,
                CanBeGivenAsGift=false
            };
            index++;
        }
    }

    private void EditBigCraftables(IAssetData asset)
    {
        var data=asset.AsDictionary<string,BigCraftableData>().Data;
        data[BaseOfficialContent.WorkbenchId]=new BigCraftableData
        {
            Name=BaseOfficialContent.WorkbenchId,
            DisplayName=text.Text("workbench.title"),
            Description=text.Text("workbench.description"),
            Texture=BaseOfficialContent.WorkbenchTextureAsset,
            SpriteIndex=0,
            CanBePlacedIndoors=true,
            CanBePlacedOutdoors=true
        };
    }

    private void EditCraftingRecipes(IAssetData asset)
    {
        var recipes=asset.AsDictionary<string,string>().Data;
        var config=finalContent.Provider.GetBreedingConfig();
        string recipe=WorkbenchContentResolver.BuildWorkbenchRecipe(config,text.Text("workbench.title"),
            out var diagnostics);
        LogDiagnostics("workbench recipe",diagnostics);
        recipes[BaseOfficialContent.WorkbenchRecipeId]=recipe;
    }

    private void EditCrops(IAssetData asset)
    {
        var crops=asset.AsDictionary<string,CropData>().Data;
        var resolution=WorkbenchContentResolver.ResolveSeedMappings(
            finalContent.Provider.GetBaseGeneticsPack(),crops.Keys.ToArray(),BaseOfficialContent.SpeciesSlugs);
        LogDiagnostics("seedling crop",resolution.Diagnostics);
        foreach(var slug in BaseOfficialContent.SpeciesSlugs)
        {
            if(!resolution.SeedBySlug.TryGetValue(slug,out var seedObjectId))continue;
            string unqualified=seedObjectId.StartsWith("(O)",StringComparison.Ordinal)
                ?seedObjectId["(O)".Length..]:seedObjectId;
            if(!crops.TryGetValue(unqualified,out var source)||source==null)continue;
            string seedlingId=BaseOfficialContent.SeedlingItemId(slug);
            var clone=CloneCropData(source);
            if(clone!=null)crops[seedlingId]=clone;
        }
    }

    private static CropData? CloneCropData(CropData source)
    {
        try
        {
            var clone=new CropData();
            foreach(var property in typeof(CropData).GetProperties(BindingFlags.Public|BindingFlags.Instance))
            {
                if(!property.CanRead||!property.CanWrite||property.GetIndexParameters().Length!=0)continue;
                property.SetValue(clone,CloneValue(property.GetValue(source)));
            }
            foreach(var field in typeof(CropData).GetFields(BindingFlags.Public|BindingFlags.Instance))
            {
                if(field.IsInitOnly)continue;
                field.SetValue(clone,CloneValue(field.GetValue(source)));
            }
            return clone;
        }
        catch
        {
            return null;
        }
    }

    private static object? CloneValue(object? value)=>value switch
    {
        null=>null,
        int[] array=>(int[])array.Clone(),
        string[] array=>(string[])array.Clone(),
        List<int> list=>new List<int>(list),
        List<string> list=>new List<string>(list),
        IEnumerable<int> enumerable=>enumerable.ToList(),
        IEnumerable<string> enumerable=>enumerable.ToList(),
        _=>value
    };

    internal static bool TryGetTargetWorkbench(ButtonPressedEventArgs e,out StardewValley.Object workbench)
    {
        workbench=null!;
        if(!Context.IsWorldReady||Game1.player?.currentLocation is not GameLocation location)return false;
        var tile=e.Cursor.Tile;
        if(!location.Objects.TryGetValue(tile,out var value)||value is not StardewValley.Object obj||
            !obj.bigCraftable.Value)return false;
        if(obj.QualifiedItemId!=BaseOfficialContent.WorkbenchQualifiedId&&
            obj.ItemId!=BaseOfficialContent.WorkbenchId)return false;
        if(!Utility.tileWithinRadiusOfPlayer((int)tile.X,(int)tile.Y,2,Game1.player))return false;
        workbench=obj;
        return true;
    }

    internal static bool TryGetTargetCrop(ButtonPressedEventArgs e,Farmer player,
        out GameLocation location,out Microsoft.Xna.Framework.Vector2 tile,out bool pot)
    {
        location=null!;tile=default;pot=false;
        if(!Context.IsWorldReady||player?.currentLocation is not GameLocation current)return false;
        if(!ReferenceEquals(current,Game1.currentLocation))return false;
        tile=e.Cursor.Tile;
        if(!Utility.tileWithinRadiusOfPlayer((int)tile.X,(int)tile.Y,1,player))return false;
        if(current.terrainFeatures.TryGetValue(tile,out var feature)&&feature is StardewValley.TerrainFeatures.HoeDirt dirt&&
            dirt.crop!=null)
        {
            location=current;pot=false;
            return true;
        }
        if(current.Objects.TryGetValue(tile,out var value)&&value is IndoorPot indoor&&
            indoor.hoeDirt?.Value?.crop!=null)
        {
            location=current;pot=true;
            return true;
        }
        return false;
    }

    /// <summary>判断本地玩家是否已经知道育种工作台配方；只增不减，旧存档已学配方不会被撤销。</summary>
    internal static bool IsRecipeKnown(Farmer? player)=>player!=null&&
        player.craftingRecipes.ContainsKey(BaseOfficialContent.WorkbenchRecipeId);

    /// <summary>在调用方确认技术解锁后补齐工作台配方知识；已有记录保持不变。</summary>
    internal static void EnsureRecipeKnown(Farmer? player)
    {
        if(player==null)return;
        if(!player.craftingRecipes.ContainsKey(BaseOfficialContent.WorkbenchRecipeId))
            player.craftingRecipes[BaseOfficialContent.WorkbenchRecipeId]=0;
    }
}
