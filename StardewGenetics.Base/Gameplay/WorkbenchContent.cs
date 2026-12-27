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
using StardewValley.GameData.SpecialOrders;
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
    private readonly WorkbenchFinalContentState finalContent;
    private readonly CommissionContentProvider? commissionContent;
    private readonly string modDirectory;

    internal WorkbenchContent(IModHelper helper,IMonitor monitor,WorkbenchFinalContentState finalContent,
        string modDirectory,CommissionContentProvider? commissionContent=null)
    {
        this.helper=helper??throw new ArgumentNullException(nameof(helper));
        this.monitor=monitor??throw new ArgumentNullException(nameof(monitor));
        this.finalContent=finalContent??throw new ArgumentNullException(nameof(finalContent));
        this.modDirectory=modDirectory??throw new ArgumentNullException(nameof(modDirectory));
        this.commissionContent=commissionContent;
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
        if(e.NameWithoutLocale.IsEquivalentTo(BaseOfficialContent.EvaluationContentAssetName))
        {
            e.LoadFrom(()=>BaseEvaluationContent.LoadAsset(modDirectory),AssetLoadPriority.Medium);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo(BaseOfficialContent.SeedPricingContentAssetName))
        {
            e.LoadFrom(()=>BaseSeedPricingContent.LoadAsset(modDirectory),AssetLoadPriority.Medium);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo(BaseOfficialContent.NpcPreferenceContentAssetName))
        {
            e.LoadFrom(()=>BaseNpcPreferenceContent.LoadAsset(modDirectory),AssetLoadPriority.Medium);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo(BaseOfficialContent.FounderSourceContentAssetName))
        {
            e.LoadFrom(()=>BaseFounderSourceContent.LoadAsset(modDirectory),AssetLoadPriority.Medium);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo(BaseOfficialContent.CommissionContentAssetName))
        {
            e.LoadFrom(()=>BaseCommissionContent.LoadAsset(modDirectory),AssetLoadPriority.Medium);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo("Data/SpecialOrders"))
        {
            e.Edit(EditSpecialOrders,AssetEditPriority.Default);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo("Strings/SpecialOrderStrings"))
        {
            e.Edit(EditSpecialOrderStrings,AssetEditPriority.Default);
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
        if(e.NameWithoutLocale.IsEquivalentTo(BaseOfficialContent.GeneWorkbenchTextureAsset))
        {
            e.LoadFrom(()=>helper.ModContent.Load<Texture2D>("assets/sprites/gene_engineering_workbench.png"),
                AssetLoadPriority.Exclusive);
            return;
        }
        if(e.NameWithoutLocale.IsEquivalentTo(BaseOfficialContent.CarrierTextureAsset))
        {
            e.LoadFrom(()=>helper.ModContent.Load<Texture2D>("assets/sprites/carriers.png"),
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
            string name=LocalizedRecipeText.Token("item.seedling."+slug,id);
            string description=LocalizedRecipeText.Token("item.seedling.description."+slug,
                "An experimental plant carrying verified genetics.");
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
        var config=finalContent.Provider.GetBreedingConfig();
        int carrierPrice=config.Valid()?config.BlankCarrierPrice:1000;
        objects[BaseOfficialContent.BlankCarrierItemId]=new ObjectData
        {
            Name=BaseOfficialContent.BlankCarrierItemId,
            DisplayName=LocalizedRecipeText.Token(EngineeringContent.BlankCarrierNameKey,
                "Blank Genetic Carrier"),
            Description=LocalizedRecipeText.Token(EngineeringContent.BlankCarrierDescriptionKey,
                "A generic stackable blank carrier used to preserve a single extracted allele."),
            Type="Basic",
            Category=0,
            Price=carrierPrice,
            Texture=BaseOfficialContent.CarrierTextureAsset,
            SpriteIndex=EngineeringContent.BlankCarrierTextureIndex,
            Edibility=-300,
            CanBeGivenAsGift=false
        };
        objects[BaseOfficialContent.LoadedCarrierItemId]=new ObjectData
        {
            Name=BaseOfficialContent.LoadedCarrierItemId,
            DisplayName=LocalizedRecipeText.Token(EngineeringContent.LoadedCarrierNameKey,
                "Loaded Genetic Carrier"),
            Description=LocalizedRecipeText.Token(EngineeringContent.LoadedCarrierDescriptionKey,
                "A loaded carrier holding one extracted allele with its source species, origin and trace."),
            Type="Basic",
            Category=0,
            Price=0,
            Texture=BaseOfficialContent.CarrierTextureAsset,
            SpriteIndex=EngineeringContent.LoadedCarrierTextureIndex,
            Edibility=-300,
            CanBeGivenAsGift=false
        };
        foreach(var slug in BaseOfficialContent.SpeciesSlugs)
        {
            objects[BaseOfficialContent.GameteItemId(slug)]=new ObjectData
            {
                Name=BaseOfficialContent.GameteItemId(slug),
                DisplayName=LocalizedRecipeText.Token(EngineeringContent.GameteNameKey,
                    "Complete Genetic Gamete"),
                Description=LocalizedRecipeText.Token(EngineeringContent.GameteDescriptionKey,
                    "A complete gamete preserving its real chromosomes, copy positions, alleles and genetic origin."),
                Type="Basic",
                Category=0,
                Price=0,
                Texture=BaseOfficialContent.CarrierTextureAsset,
                SpriteIndex=EngineeringContent.GameteTextureIndex,
                Edibility=-300,
                CanBeGivenAsGift=false
            };
        }
    }

    private void EditSpecialOrders(IAssetData asset)
    {
        if(commissionContent==null)return;
        IEnumerable<CommissionTemplate> templates;
        try{templates=commissionContent.GetRawTemplates();}
        catch(Exception ex)
        {
            monitor.Log($"Base commission special order data could not be prepared: {ex.GetType().Name}",LogLevel.Warn);
            return;
        }
        var data=asset.AsDictionary<string,SpecialOrderData>().Data;
        foreach(var template in templates.Where(template=>template.Type==CommissionType.SpecialOrder))
        {
            string key=template.SpecialOrderKey;
            if(string.IsNullOrWhiteSpace(key))continue;
            string box=BaseCommissionContent.SpecialOrderBoxFor(template.Id);
            string requiredCount;
            List<RandomizedElement>? randomized=null;
            if(template.QuantityMax>template.QuantityMin)
            {
                requiredCount="{sg_quantity}";
                randomized=new List<RandomizedElement>
                {
                    new()
                    {
                        Name="sg_quantity",
                        Values=Enumerable.Range(template.QuantityMin,
                                template.QuantityMax-template.QuantityMin+1)
                            .Select(quantity=>new RandomizedElementItem
                            {
                                RequiredTags="",
                                Value=quantity.ToString(System.Globalization.CultureInfo.InvariantCulture)
                            }).ToList()
                    }
                };
            }
            else
                requiredCount=template.QuantityMin.ToString(System.Globalization.CultureInfo.InvariantCulture);
            var rewards=new List<SpecialOrderRewardData>
            {
                new()
                {
                    Type="Money",
                    Data=new Dictionary<string,string>
                    {
                        ["Amount"]=template.GoldReward.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    }
                }
            };
            if(template.FriendshipReward>0)
                rewards.Add(new SpecialOrderRewardData
                {
                    Type="Friendship",
                    Data=new Dictionary<string,string>
                    {
                        ["Amount"]=template.FriendshipReward.ToString(System.Globalization.CultureInfo.InvariantCulture)
                    }
                });
            string prefix=template.StringKeyPrefix;
            data[key]=new SpecialOrderData
            {
                Name="["+prefix+".name]",
                Requester=template.NpcId,
                Duration=string.Equals(template.Duration,"TwoWeeks",StringComparison.OrdinalIgnoreCase)
                    ?QuestDuration.TwoWeeks:QuestDuration.Week,
                Repeatable=true,
                RequiredTags=BaseCommissionContent.SpecialOrderDescriptionTags,
                Condition="",
                OrderType="",
                SpecialRule="",
                Text="["+prefix+".text]",
                ItemToRemoveOnEnd=null,
                MailToRemoveOnEnd=null,
                RandomizedElements=randomized,
                Objectives=new List<SpecialOrderObjectiveData>
                {
                    new()
                    {
                        Type="Donate",
                        Text=template.Objective.Select(false),
                        RequiredCount=requiredCount,
                        Data=new Dictionary<string,string>
                        {
                            ["DropBox"]=box
                        }
                    }
                },
                Rewards=rewards,
                CustomFields=new Dictionary<string,string>
                {
                    [BaseCommissionContent.SpecialOrderMetadataField]=CommissionMetadataCodec.EncodeAssetSnapshot(template)
                }
            };
        }
    }

    private void EditSpecialOrderStrings(IAssetData asset)
    {
        if(commissionContent==null)return;
        IEnumerable<CommissionTemplate> templates;
        try{templates=commissionContent.GetRawTemplates();}
        catch(Exception){return;}
        bool chinese=LocalizedContentManager.CurrentLanguageCode==LocalizedContentManager.LanguageCode.zh;
        var data=asset.AsDictionary<string,string>().Data;
        foreach(var template in templates.Where(template=>template.Type==CommissionType.SpecialOrder))
        {
            string prefix=template.StringKeyPrefix;
            string npcName;
            try{npcName=NPC.GetDisplayName(template.NpcId);}
            catch(Exception){npcName=template.NpcId;}
            string title=template.Title.Select(chinese).Replace("{npc}",npcName,StringComparison.OrdinalIgnoreCase);
            string text=template.Description.Select(chinese).Replace("{npc}",npcName,StringComparison.OrdinalIgnoreCase);
            data[prefix+".name"]=title;
            data[prefix+".text"]=text;
        }
    }

    private void EditBigCraftables(IAssetData asset)
    {
        var data=asset.AsDictionary<string,BigCraftableData>().Data;
        data[BaseOfficialContent.WorkbenchId]=new BigCraftableData
        {
            Name=BaseOfficialContent.WorkbenchId,
            DisplayName=LocalizedRecipeText.Token("workbench.title","Breeding Workbench"),
            Description=LocalizedRecipeText.Token("workbench.description",
                "Right-click to open traditional breeding, nursery and prediction."),
            Texture=BaseOfficialContent.WorkbenchTextureAsset,
            SpriteIndex=0,
            CanBePlacedIndoors=true,
            CanBePlacedOutdoors=true
        };
        data[BaseOfficialContent.GeneWorkbenchId]=new BigCraftableData
        {
            Name=BaseOfficialContent.GeneWorkbenchId,
            DisplayName=LocalizedRecipeText.Token(EngineeringContent.GeneWorkbenchNameKey,
                "Gene Engineering Workbench"),
            Description=LocalizedRecipeText.Token(EngineeringContent.GeneWorkbenchDescriptionKey,
                "A placeable workbench for complete gamete engineering and single-gene gamete editing."),
            Texture=BaseOfficialContent.GeneWorkbenchTextureAsset,
            SpriteIndex=EngineeringContent.GeneWorkbenchTextureIndex,
            CanBePlacedIndoors=true,
            CanBePlacedOutdoors=true
        };
    }

    private void EditCraftingRecipes(IAssetData asset)
    {
        var recipes=asset.AsDictionary<string,string>().Data;
        var config=finalContent.Provider.GetBreedingConfig();
        string recipe=WorkbenchContentResolver.BuildWorkbenchRecipe(config,
            LocalizedRecipeText.Token("workbench.title","Breeding Workbench"),
            out var diagnostics);
        LogDiagnostics("workbench recipe",diagnostics);
        recipes[BaseOfficialContent.WorkbenchRecipeId]=recipe;
        string blankRecipe=EngineeringContent.BuildBlankCarrierRecipe(config,
            LocalizedRecipeText.Token(EngineeringContent.BlankCarrierRecipeTitleKey,"Blank Genetic Carrier"),
            out var blankDiagnostics);
        LogDiagnostics("blank carrier recipe",blankDiagnostics);
        recipes[BaseOfficialContent.BlankCarrierRecipeId]=blankRecipe;
        string geneWorkbenchRecipe=EngineeringContent.BuildGeneWorkbenchRecipe(config,
            LocalizedRecipeText.Token(EngineeringContent.GeneWorkbenchRecipeTitleKey,
                "Gene Engineering Workbench"),out var geneDiagnostics);
        LogDiagnostics("gene workbench recipe",geneDiagnostics);
        recipes[BaseOfficialContent.GeneWorkbenchRecipeId]=geneWorkbenchRecipe;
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

    internal static bool TryGetTargetGeneWorkbench(ButtonPressedEventArgs e,out StardewValley.Object workbench)
    {
        workbench=null!;
        if(!Context.IsWorldReady||Game1.player?.currentLocation is not GameLocation location)return false;
        var tile=e.Cursor.Tile;
        if(!location.Objects.TryGetValue(tile,out var value)||value is not StardewValley.Object obj||
            !obj.bigCraftable.Value)return false;
        if(obj.QualifiedItemId!=BaseOfficialContent.GeneWorkbenchQualifiedId&&
            obj.ItemId!=BaseOfficialContent.GeneWorkbenchId)return false;
        if(!Utility.tileWithinRadiusOfPlayer((int)tile.X,(int)tile.Y,2,Game1.player))return false;
        workbench=obj;
        return true;
    }

    /// <summary>判断本地玩家当前是否拥有指定配方知识。</summary>
    internal static bool IsRecipeKnown(Farmer? player,string recipeId)=>player!=null&&
        !string.IsNullOrWhiteSpace(recipeId)&&player.craftingRecipes.ContainsKey(recipeId);

    /// <summary>判断本地玩家是否已经知道育种工作台配方。</summary>
    internal static bool IsRecipeKnown(Farmer? player)=>IsRecipeKnown(player,BaseOfficialContent.WorkbenchRecipeId);

    /// <summary>在调用方确认技术解锁后补齐工作台配方知识；已有记录保持不变。</summary>
    internal static void EnsureRecipeKnown(Farmer? player)=>EnsureRecipeKnown(player,
        BaseOfficialContent.WorkbenchRecipeId);

    /// <summary>补齐指定配方知识（仅由成功解锁路径调用）；已有记录保持不变，不撤销任何旧配方。</summary>
    internal static void EnsureRecipeKnown(Farmer? player,string recipeId)
    {
        if(player==null||string.IsNullOrWhiteSpace(recipeId))return;
        if(!player.craftingRecipes.ContainsKey(recipeId))player.craftingRecipes[recipeId]=0;
    }

    /// <summary>
    /// 技术未达标时仅从当前玩家的配方知识中暂时移除指定配方，阻止原版制作入口使用；
    /// 不删除设备、物品或遗传材料，不迁移存档；达到等级后由解锁路径自动补回。
    /// </summary>
    internal static bool RemoveRecipeKnown(Farmer? player,string recipeId)
    {
        if(player==null||string.IsNullOrWhiteSpace(recipeId))return false;
        if(!player.craftingRecipes.ContainsKey(recipeId))return false;
        return player.craftingRecipes.Remove(recipeId);
    }

    private static void SyncRecipeKnowledge(Farmer player,string recipeId,int? skillLevel,int requiredLevel)
    {
        var change=TechnologyUnlockResolver.ResolveRecipeKnowledge(IsRecipeKnown(player,recipeId),skillLevel,requiredLevel);
        if(change==RecipeKnowledgeChange.Learn)EnsureRecipeKnown(player,recipeId);
        else if(change==RecipeKnowledgeChange.Remove)RemoveRecipeKnown(player,recipeId);
    }

    /// <summary>已确认等级达标则补齐，明确未达标则移除；未知等级不破坏配方知识。</summary>
    internal static bool SyncBreedingWorkbenchRecipe(Farmer? player,ProgressionConfig? progression,int? skillLevel)
    {
        if(player==null)return false;
        SyncRecipeKnowledge(player,BaseOfficialContent.WorkbenchRecipeId,skillLevel,
            TechnologyUnlockResolver.EffectiveWorkbenchUnlockLevel(progression));
        return TechnologyUnlockResolver.IsWorkbenchUnlocked(progression,skillLevel);
    }

    /// <summary>
    /// 统一同步基因工程工作台与空白承载物配方；只有确认未达标才移除知识。
    /// 未知等级仍不授予工程操作权限，也不删除工作台、物品或材料。
    /// </summary>
    internal static bool EnsureGeneEngineeringRecipesUnlocked(Farmer? player,int? skillLevel,int requiredLevel)
    {
        if(player==null)return false;
        SyncRecipeKnowledge(player,BaseOfficialContent.BlankCarrierRecipeId,skillLevel,requiredLevel);
        SyncRecipeKnowledge(player,BaseOfficialContent.GeneWorkbenchRecipeId,skillLevel,requiredLevel);
        return EngineeringContent.IsRecipeUnlocked(skillLevel,requiredLevel);
    }
}
