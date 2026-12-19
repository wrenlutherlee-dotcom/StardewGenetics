using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>限制始祖登记候选，避免将普通收获物或冲突映射误登记为种子始祖。</summary>
internal static class HostFounderCandidateSelection
{
    /// <summary>
    /// 校验可选命名始祖群：null 保持原有默认初始化行为；显式名称必须精确匹配该物种
    /// 已注册的命名群体，空值、未知名称或跨物种名称一律拒绝，不静默回退。
    /// </summary>
    internal static bool IsEligiblePopulation(SpeciesDefinition? species,string? populationName)
    {
        if(populationName==null)return true;
        if(species==null||string.IsNullOrWhiteSpace(populationName))return false;
        return species.FounderPopulations!=null&&species.FounderPopulations.Any(population=>
            population!=null&&string.Equals(population.Name,populationName,StringComparison.Ordinal));
    }

    /// <summary>
    /// 只有实际种子、同时具有 item/seed 两种一致物种映射的普通物品才能成为始祖候选。
    /// 通用承载物、缺失映射、跨物种映射和非种子均被排除。
    /// </summary>
    internal static bool IsEligibleSeed(bool isSeed,SpeciesBinding? itemMapping,
        SpeciesBinding? seedMapping,string candidateSpeciesId)
    {
        if(!isSeed||itemMapping==null||seedMapping==null||
            string.IsNullOrWhiteSpace(candidateSpeciesId)||
            itemMapping.AdapterId!="stardew"||seedMapping.AdapterId!="stardew"||
            itemMapping.Role!=MaterialRoles.Item||seedMapping.Role!=MaterialRoles.Seed||
            itemMapping.ObjectId!=seedMapping.ObjectId||
            itemMapping.CarrierDefinitionId!=null||seedMapping.CarrierDefinitionId!=null||
            string.IsNullOrWhiteSpace(itemMapping.SpeciesId)||
            itemMapping.SpeciesId!=seedMapping.SpeciesId||
            itemMapping.SpeciesId!=candidateSpeciesId)
            return false;

        return true;
    }

    /// <summary>
    /// 仅允许具有一致 item/harvest 映射且物种只注册无性克隆规则的普通收获物
    /// （如基础蘑菇）在进入宿主库存时登记为始祖；有性作物产物仍由植株收获事务登记。
    /// </summary>
    internal static bool IsEligibleAsexualHarvest(bool isHarvestItem,SpeciesBinding? itemMapping,
        SpeciesBinding? harvestMapping,string candidateSpeciesId,bool hasClonalOnlyRule)
    {
        if(!isHarvestItem||!hasClonalOnlyRule||itemMapping==null||harvestMapping==null||
            string.IsNullOrWhiteSpace(candidateSpeciesId)||
            itemMapping.AdapterId!="stardew"||harvestMapping.AdapterId!="stardew"||
            itemMapping.Role!=MaterialRoles.Item||harvestMapping.Role!=MaterialRoles.Harvest||
            itemMapping.ObjectId!=harvestMapping.ObjectId||
            itemMapping.CarrierDefinitionId!=null||harvestMapping.CarrierDefinitionId!=null||
            string.IsNullOrWhiteSpace(itemMapping.SpeciesId)||
            itemMapping.SpeciesId!=harvestMapping.SpeciesId||
            itemMapping.SpeciesId!=candidateSpeciesId)
            return false;
        return true;
    }
}
