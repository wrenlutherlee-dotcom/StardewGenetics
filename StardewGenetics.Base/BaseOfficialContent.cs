using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Base;

/// <summary>Base 官方遗传资源资产的解析与目录校验；正式校验和注册仍由 Host/Core 完成。</summary>
internal static class BaseOfficialContent
{
    internal const string OwnerId="StardewGenetics.Base";
    internal const string RelativePath="assets/genetics.json";
    internal const string SchemaId=OwnerId+".schema.crop.standard.v1";
    internal const string StrawberrySchemaId=OwnerId+".schema.crop.strawberry.v1";
    internal const string GrapeSchemaId=OwnerId+".schema.crop.grape.v1";
    internal const string ParsnipSpeciesId=OwnerId+".species.crop.parsnip";
    internal const string PotatoSpeciesId=OwnerId+".species.crop.potato";
    internal const string StrawberrySpeciesId=OwnerId+".species.crop.strawberry";
    internal const string GrapeSpeciesId=OwnerId+".species.crop.grape";
    /// <summary>X02 官方命名始祖群配置标识（仅内容配置，未映射任何来源渠道或玩法奖励）。</summary>
    internal const string ParsnipHeirloomPopulationId=OwnerId+".population.parsnip.heirloom";
    internal const string ParsnipWildPopulationId=OwnerId+".population.parsnip.wild";
    internal const string StrawberryWildPopulationId=OwnerId+".population.strawberry.wild";
    internal const string StrawberrySpecialPopulationId=OwnerId+".population.strawberry.special";
    internal const string GrapeWildPopulationId=OwnerId+".population.grape.wild";
    internal const string GrapeCommercialPopulationId=OwnerId+".population.grape.commercial";
    internal const string GrapeEfficiencyPopulationId=OwnerId+".population.grape.efficiency";
    internal const string GrapeMuscatPopulationId=OwnerId+".population.grape.muscat";
    internal const string CactusFruitWildPopulationId=OwnerId+".population.cactus_fruit.wild";
    internal const string CactusFruitDesertPopulationId=OwnerId+".population.cactus_fruit.desert";
    internal const string SweetGemBerryRarePopulationId=OwnerId+".population.sweet_gem_berry.rare";
    internal const string CoffeeBeanRarePopulationId=OwnerId+".population.coffee_bean.rare";
    internal const string GrowthSpeedEffectId="StardewGenetics.Host.effect.growth_speed";
    internal const string FlowerColorEffectId="StardewGenetics.Host.effect.flower_color";
    /// <summary>B9.4 官方市场价值效果 ID；由 Base 在启动注册窗口声明给 Host 售价读取层使用。</summary>
    internal const string MarketValueEffectId=OwnerId+".effect.market_value_multiplier";
    /// <summary>B9.5 官方额外产量与再生速度效果 ID；由 Base 在启动注册窗口声明给 Host 收获预检使用。</summary>
    internal const string YieldBonusEffectId=OwnerId+".effect.yield_bonus";
    internal const string RegrowthSpeedEffectId=OwnerId+".effect.regrowth_speed";
    /// <summary>Alpha.5-C 官方抗逆效果 ID；由 Base 在启动注册窗口声明给 Host 环境判定使用。</summary>
    internal const string ColdResistanceEffectId=OwnerId+".effect.cold_resistance";
    internal const string HeatResistanceEffectId=OwnerId+".effect.heat_resistance";
    internal const string DroughtResistanceEffectId=OwnerId+".effect.drought_resistance";
    /// <summary>Alpha.5-D 持续收获与抗鸟害效果 ID；由 Base 在启动注册窗口交给 Host 运行时读取。</summary>
    internal const string ContinuousHarvestEffectId=OwnerId+".effect.continuous_harvest";
    internal const string BirdResistanceEffectId=OwnerId+".effect.bird_resistance";
    internal const string ContinuousHarvestLocusId="ContinuousHarvest";
    internal const string BirdResistanceLocusId="BirdResistance";
    internal const string ContinuousHarvestAlleleId="Ch";
    internal const string ContinuousHarvestUnfavorableAlleleId="ch";
    internal const string BirdResistanceAlleleId="Br";
    internal const string BirdResistanceUnfavorableAlleleId="br";
    internal const string DefinitionMigrationId=OwnerId+".migration.alpha5c-definition-v1";
    internal const string SeedlingRole="seedling";
    internal const string SeedlingItemPrefix="StardewGenetics.Base_Seedling_";
    internal const string WorkbenchId="StardewGenetics.Base_Workbench";
    internal const string WorkbenchQualifiedId="(BC)StardewGenetics.Base_Workbench";
    internal const string WorkbenchRecipeId="StardewGenetics.Base_Workbench";
    internal const string WorkbenchTextureAsset="Mods/StardewGenetics.Base/Sprites/workbench";
    /// <summary>B6.3 统一基因工程工作台（可放置设备，完整交互界面留 B6.4）</summary>
    internal const string GeneWorkbenchId="StardewGenetics.Base_GeneEngineeringWorkbench";
    internal const string GeneWorkbenchQualifiedId="(BC)StardewGenetics.Base_GeneEngineeringWorkbench";
    internal const string GeneWorkbenchRecipeId="StardewGenetics.Base_GeneEngineeringWorkbench";
    internal const string GeneWorkbenchTextureAsset="Mods/StardewGenetics.Base/Sprites/gene_engineering_workbench";
    /// <summary>B6.3 通用空白承载物（普通可堆叠物品，无受管遗传身份）</summary>
    internal const string BlankCarrierItemId="StardewGenetics.Base_BlankCarrier";
    internal const string BlankCarrierQualifiedItemId="(O)StardewGenetics.Base_BlankCarrier";
    internal const string BlankCarrierRecipeId="StardewGenetics.Base_BlankCarrier";
    /// <summary>B6.3 通用已装载单等位基因承载物资源（由 Core 工程事务绑定受管身份）</summary>
    internal const string LoadedCarrierItemId="StardewGenetics.Base_LoadedCarrier";
    internal const string LoadedCarrierQualifiedItemId="(O)StardewGenetics.Base_LoadedCarrier";
    internal const string CarrierTextureAsset="Mods/StardewGenetics.Base/Sprites/carriers";
    /// <summary>完整配子物品前缀；每种官方常规作物拥有独立物种映射，避免跨物种配子错误堆叠或映射。</summary>
    internal const string GameteItemPrefix="StardewGenetics.Base_Gamete_";
    /// <summary>B6.3 官方默认遗传承载物定义（资源/空白资源 + 物种能力）</summary>
    internal const string InheritanceCarrierId=OwnerId+".carrier.generic";
    internal const string SeedlingTextureAsset="Mods/StardewGenetics.Base/Sprites/seedlings";
    internal const string BreedingUiSpriteAsset="Mods/StardewGenetics.Base/Sprites/breeding";
    internal const string BreedingContentAssetName="StardewGenetics.Base/BreedingContent";
    internal const string BreedingContentKey=OwnerId;
    /// <summary>B7.1 用途评价规则、加工表型转换与遗传经济效果独立内容资产。</summary>
    internal const string EvaluationContentAssetName="StardewGenetics.Base/EvaluationContent";
    internal const string EvaluationContentRelativePath="assets/evaluation.json";
    /// <summary>Alpha R5 种子繁育价值独立内容资产。</summary>
    internal const string SeedPricingContentAssetName="StardewGenetics.Base/SeedPricingContent";
    internal const string SeedPricingContentRelativePath="assets/seed_pricing.json";
    /// <summary>Alpha R5 NPC 遗传性状偏好独立内容资产。</summary>
    internal const string NpcPreferenceContentAssetName="StardewGenetics.Base/NpcPreferenceContent";
    internal const string NpcPreferenceContentRelativePath="assets/npc_preferences.json";
    /// <summary>X03 声明式首次始祖来源映射独立内容资产；B8.4 起包含官方真实渠道映射。</summary>
    internal const string FounderSourceContentAssetName="StardewGenetics.Base/FounderSourceContent";
    internal const string FounderSourceContentRelativePath="assets/founder_sources.json";
    /// <summary>Alpha R6 育种委托最终内容资产：模板、生成概率与中英文文本，支持 Content Patcher 扩展与覆盖。</summary>
    internal const string CommissionContentAssetName="StardewGenetics.Base/CommissionContent";
    internal const string CommissionContentRelativePath="assets/breeding_commissions.json";

    internal static readonly string[] SpeciesSlugs=
    {
        "parsnip","green_bean","cauliflower","potato","garlic","rice","taro","kale","rhubarb","strawberry",
        "melon","tomato","blueberry","hot_pepper","wheat","radish","red_cabbage","starfruit","pineapple",
        "coffee_bean","cactus_fruit","corn","hops","grape","amaranth","eggplant","artichoke","pumpkin",
        "bok_choy","yam","cranberry","beet","ancient_fruit","tulip","blue_jazz","poppy","summer_spangle",
        "sunflower","fairy_rose","sweet_gem_berry","fiber","qi_fruit","carrot","summer_squash","broccoli",
        "powdermelon"
    };

    /// <summary>B8.4 官方野生采集植物物种 slug；仅物品映射，不创建实验植株或种子映射。</summary>
    internal static readonly string[] WildSpeciesSlugs=
    {
        "wild_horseradish","daffodil","leek","dandelion","fiddlehead_fern","holly","spice_berry","sweet_pea",
        "wild_plum","hazelnut","blackberry","crystal_fruit","crocus","coconut"
    };

    internal static readonly string[] AllSpeciesSlugs=SpeciesSlugs.Concat(WildSpeciesSlugs).ToArray();

    internal static readonly string[] BaseEffectNames=
    {
        "regrowth_speed","yield_bonus","market_value_multiplier","nutrition_multiplier","healing_multiplier",
        "cold_resistance","heat_resistance","drought_resistance","processing_bonus","sweetness","acidity",
        "aroma","spiciness","recombination_tendency","genetic_stability","fruit_gloss",
        "continuous_harvest","bird_resistance"
    };

    internal static readonly string[] FlowerSpeciesSlugs=new[]
    {
        "tulip","blue_jazz","poppy","summer_spangle","sunflower","fairy_rose"
    };

    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    /// <summary>从 Base 模组目录加载官方资产，并包装为正式最终资产所需的按所有者索引字典。</summary>
    internal static Dictionary<string,GeneticContentPack> LoadAsset(string modDirectory)
    {
        if(string.IsNullOrWhiteSpace(modDirectory))
            throw new ArgumentException("Mod directory required.",nameof(modDirectory));
        return ParseAsset(File.ReadAllText(Path.Combine(modDirectory,"assets","genetics.json")));
    }

    /// <summary>解析官方声明式内容；完整领域校验仍由 Host 调用现有 ContentPackLoader 完成。</summary>
    internal static Dictionary<string,GeneticContentPack> ParseAsset(string json)
    {
        var pack=JsonSerializer.Deserialize<GeneticContentPack>(json,Options)
            ??throw new InvalidDataException("Base official genetic content is empty.");
        if(!string.Equals(pack.OwnerId,OwnerId,StringComparison.Ordinal))
            throw new InvalidDataException(
                $"Base official genetic content owner '{pack.OwnerId}' does not match '{OwnerId}'.");
        return new Dictionary<string,GeneticContentPack>(StringComparer.Ordinal){[OwnerId]=WithGameteBindings(pack)};
    }

    internal static string SpeciesIdFor(string slug)=>OwnerId+".species.crop."+slug;
    internal static string WildSpeciesIdFor(string slug)=>OwnerId+".species.wild."+slug;
    internal static string CropPopulationIdFor(string slug,string suffix)=>OwnerId+".population."+slug+"."+suffix;
    internal static string WildPopulationIdFor(string slug)=>OwnerId+".population."+slug+".wild";
    internal static string SeedlingItemId(string slug)=>SeedlingItemPrefix+slug;
    internal static string SeedlingQualifiedItemId(string slug)=>"(O)"+SeedlingItemId(slug);
    internal static string GameteItemId(string slug)=>GameteItemPrefix+slug;
    internal static string GameteQualifiedItemId(string slug)=>"(O)"+GameteItemId(slug);

    /// <summary>
    /// 为官方 46 种常规作物补全完整配子物品的显式角色映射；野生预留物种不新增渠道或可操作入口。
    /// 映射由内容加载期合成，兼容既有声明式内容，不改变物种模板、Schema、位点或倍性。
    /// </summary>
    private static GeneticContentPack WithGameteBindings(GeneticContentPack pack)
    {
        var bindings=pack.Bindings.ToList();
        foreach(var slug in SpeciesSlugs)
        {
            string itemId=GameteQualifiedItemId(slug);
            string speciesId=SpeciesIdFor(slug);
            if(bindings.Any(binding=>binding!=null&&binding.AdapterId=="stardew"&&
                binding.ObjectId==itemId&&binding.Role=="gamete"))continue;
            bindings.Add(new SpeciesBinding("stardew",itemId,"gamete",speciesId));
        }
        return pack with {Bindings=bindings.AsReadOnly()};
    }

    /// <summary>校验冻结后的公共目录包含完整 Base 官方资源；缺失时返回诊断信息。</summary>
    internal static string? ValidateCatalog(GeneticsCatalog? catalog)
    {
        if(catalog==null)return "Host query catalog is unavailable after registration completion.";
        if(!catalog.RulesFrozen||string.IsNullOrWhiteSpace(catalog.EffectiveRuleFingerprint))
            return "Host rules are not frozen with an effective fingerprint.";
        var missing=new List<string>();
        foreach(var schema in new[]{SchemaId,StrawberrySchemaId,GrapeSchemaId})
            if(!catalog.Schemas.Any(item=>item.Identity.Id==schema))
                missing.Add($"schema '{schema}'");
        foreach(var slug in SpeciesSlugs)
        {
            var species=SpeciesIdFor(slug);
            if(!catalog.Species.Any(definition=>definition.Id==species))
                missing.Add($"species '{species}'");
        }
        foreach(var slug in WildSpeciesSlugs)
        {
            var species=WildSpeciesIdFor(slug);
            if(!catalog.Species.Any(definition=>definition.Id==species))
                missing.Add($"species '{species}'");
        }
        foreach(var effect in new[]{GrowthSpeedEffectId,FlowerColorEffectId})
            if(!catalog.Effects.Any(item=>item.Id==effect))
                missing.Add($"effect '{effect}'");
        foreach(var name in BaseEffectNames)
        {
            var effect=OwnerId+".effect."+name;
            if(!catalog.Effects.Any(item=>item.Id==effect))
                missing.Add($"effect '{effect}'");
        }
        foreach(var (speciesId,population) in new[]{
            (SpeciesIdFor("parsnip"),ParsnipHeirloomPopulationId),(SpeciesIdFor("parsnip"),ParsnipWildPopulationId),
            (SpeciesIdFor("strawberry"),StrawberryWildPopulationId),
            (SpeciesIdFor("strawberry"),StrawberrySpecialPopulationId),
            (SpeciesIdFor("grape"),GrapeWildPopulationId),
            (SpeciesIdFor("grape"),GrapeCommercialPopulationId),
            (SpeciesIdFor("grape"),GrapeEfficiencyPopulationId),
            (SpeciesIdFor("grape"),GrapeMuscatPopulationId),
            (SpeciesIdFor("cactus_fruit"),CactusFruitWildPopulationId),
            (SpeciesIdFor("cactus_fruit"),CactusFruitDesertPopulationId),
            (SpeciesIdFor("sweet_gem_berry"),SweetGemBerryRarePopulationId),
            (SpeciesIdFor("coffee_bean"),CoffeeBeanRarePopulationId)})
        {
            var species=catalog.Species.FirstOrDefault(item=>item.Id==speciesId);
            if(species?.FounderPopulations==null||
                !species.FounderPopulations.Any(item=>item!=null&&item.Name==population))
                missing.Add($"founder population '{population}'");
        }
        foreach(var slug in WildSpeciesSlugs)
        {
            var speciesId=WildSpeciesIdFor(slug);
            var population=WildPopulationIdFor(slug);
            var species=catalog.Species.FirstOrDefault(item=>item.Id==speciesId);
            if(species?.FounderPopulations==null||
                !species.FounderPopulations.Any(item=>item!=null&&item.Name==population))
                missing.Add($"founder population '{population}'");
        }
        if(!catalog.InheritanceCarriers.Any(item=>item!=null&&
            item.Id==InheritanceCarrierId&&
            item.ResourceId==LoadedCarrierQualifiedItemId&&
            item.BlankResourceId==BlankCarrierQualifiedItemId))
            missing.Add($"inheritance carrier '{InheritanceCarrierId}'");
        foreach(var slug in SpeciesSlugs)
            if(!catalog.Bindings.Any(item=>item!=null&&item.AdapterId=="stardew"&&
                item.ObjectId==GameteQualifiedItemId(slug)&&item.Role=="gamete"&&
                item.SpeciesId==SpeciesIdFor(slug)&&item.CarrierDefinitionId==null))
                missing.Add($"gamete mapping '{slug}'");
        var capabilityIds=new HashSet<string>(
            catalog.InheritanceCapabilities.Where(item=>item!=null).Select(item=>item.SpeciesId),
            StringComparer.Ordinal);
        foreach(var slug in SpeciesSlugs)
        {
            string species=SpeciesIdFor(slug);
            if(!capabilityIds.Contains(species))missing.Add($"inheritance capability '{species}'");
        }
        foreach(var slug in WildSpeciesSlugs)
        {
            string species=WildSpeciesIdFor(slug);
            if(!capabilityIds.Contains(species))missing.Add($"inheritance capability '{species}'");
        }
        return missing.Count==0
            ?null
            :"Base official genetic content is missing from the frozen catalog: "+string.Join(", ",missing)+".";
    }
}
