using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>
/// B6.3 官方基因工程默认内容与纯规则：空白承载物/基因工程工作台配方字符串、
/// 解锁要求与四档可见性到 Host 工程查询可见性档位的映射；不直接接触游戏实体或存档。
/// </summary>
internal static class EngineeringContent
{
    internal const string BlankCarrierNameKey="item.blank_carrier.name";
    internal const string BlankCarrierDescriptionKey="item.blank_carrier.description";
    internal const string LoadedCarrierNameKey="item.loaded_carrier.name";
    internal const string LoadedCarrierDescriptionKey="item.loaded_carrier.description";
    internal const string GameteNameKey="item.gamete.name";
    internal const string GameteDescriptionKey="item.gamete.description";
    internal const string GeneWorkbenchNameKey="gene_workbench.title";
    internal const string GeneWorkbenchDescriptionKey="gene_workbench.description";
    internal const string GeneWorkbenchPendingNoticeKey="gene_workbench.interaction.pending";
    internal const string BlankCarrierRecipeTitleKey="recipe.blank_carrier.title";
    internal const string GeneWorkbenchRecipeTitleKey="gene_workbench.title";
    internal const int BlankCarrierMaximumStack=999;
    internal const int BlankCarrierTextureIndex=0;
    internal const int LoadedCarrierTextureIndex=1;
    internal const int GameteTextureIndex=2;
    internal const int GeneWorkbenchTextureIndex=0;

    internal static BreedingContentPack Effective(BreedingContentPack? config)=>
        config!=null&&config.Valid()?config:BaseBreedingConfig.Default();

    internal static string BuildBlankCarrierRecipe(BreedingContentPack? config,string? title,
        out IReadOnlyList<string> diagnostics)
    {
        var messages=new List<string>();
        if(config==null)messages.Add("Final breeding content asset is unavailable; official default blank carrier recipe used.");
        else if(!config.Valid())messages.Add("Final breeding content asset is invalid; official default blank carrier recipe used.");
        string recipe=BuildRecipe(Effective(config).BlankCarrierRecipe,false,BaseOfficialContent.BlankCarrierItemId,
            string.IsNullOrWhiteSpace(title)?BaseOfficialContent.BlankCarrierItemId:title,
            RequiredRecipeUnlockLevel(config));
        diagnostics=messages.AsReadOnly();
        return recipe;
    }

    internal static string BuildGeneWorkbenchRecipe(BreedingContentPack? config,string? title,
        out IReadOnlyList<string> diagnostics)
    {
        var messages=new List<string>();
        if(config==null)messages.Add("Final breeding content asset is unavailable; official default gene workbench recipe used.");
        else if(!config.Valid())messages.Add("Final breeding content asset is invalid; official default gene workbench recipe used.");
        string recipe=BuildRecipe(Effective(config).GeneWorkbenchRecipe,true,BaseOfficialContent.GeneWorkbenchId,
            string.IsNullOrWhiteSpace(title)?BaseOfficialContent.GeneWorkbenchId:title,
            RequiredRecipeUnlockLevel(config));
        diagnostics=messages.AsReadOnly();
        return recipe;
    }

    private static string BuildRecipe(IReadOnlyList<BreedingRecipeIngredient> ingredients,bool bigCraftable,
        string outputId,string title,int requiredLevel)
    {
        string list=string.Join(" ",ingredients.Select(item=>
            item.ItemId+" "+item.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        return list+"/"+(bigCraftable?"Home":"Field")+"/"+outputId+" 1/"+
            (bigCraftable?"true":"false")+"/"+TechnologyUnlockResolver.SpaceCoreRecipeCondition(requiredLevel)+"/"+title;
    }

    /// <summary>工作台与空白承载物配方解锁等级；无效配置回退安全默认 Lv.5。</summary>
    internal static int RequiredRecipeUnlockLevel(BreedingContentPack? config)=>
        TechnologyUnlockResolver.ConfiguredLevel(Effective(config).Progression,TechnologyKey.GeneEngineeringBasic);

    /// <summary>按 SpaceCore 权威技能等级判断配方是否应学习；技能状态未知（null/非法）一律未解锁。</summary>
    internal static bool IsRecipeUnlocked(int? skillLevel,int requiredLevel)=>
        skillLevel is int level&&level>=Math.Max(0,requiredLevel)&&level<=GeneticsSkillConfig.MaximumLevel;

    /// <summary>工作台与空白承载物配方统一权限判定（与工程操作解锁共用同一技术键与等级）。</summary>
    internal static bool IsRecipeUnlocked(BreedingContentPack? config,int? skillLevel)=>
        TechnologyUnlockResolver.IsUnlocked(Effective(config).Progression,skillLevel,TechnologyKey.GeneEngineeringBasic);

    /// <summary>
    /// 从统一遗传信息权限派生 Host 工程信息可见性档位，不在 UI 或工程层重复硬编码科研难度：
    /// 完整结构、允许实际等位基因但隐藏染色体结构、隐藏位点/等位基因细节、仅物种四档保守映射。
    /// </summary>
    internal static HostEngineeringInfoVisibility HostVisibilityFor(ResearchDifficulty difficulty)
    {
        var access=GeneticsVisibility.AccessFor(difficulty);
        if(access.HasFlag(GeneticInfoAccess.ActualAlleles)&&
            access.HasFlag(GeneticInfoAccess.SpeciesAlleleReference)&&
            access.HasFlag(GeneticInfoAccess.AlleleDominance))
        {
            return access.HasFlag(GeneticInfoAccess.ChromosomeStructure)
                ?HostEngineeringInfoVisibility.Full
                :HostEngineeringInfoVisibility.NoChromosomeStructure;
        }
        return access.HasFlag(GeneticInfoAccess.MaterialPloidy)
            ?HostEngineeringInfoVisibility.NoAlleleDetails
            :HostEngineeringInfoVisibility.SpeciesOnly;
    }
}
