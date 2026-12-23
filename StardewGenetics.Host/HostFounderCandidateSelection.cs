using System.Globalization;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>共享明确种子/收获物映射资格及首次初始化的显式/来源群体规则，不根据取得渠道猜测物种。</summary>
internal static class HostFounderCandidateSelection
{
    /// <summary>
    /// 按既有优先级解析首次初始化的命名始祖群：显式群体优先（非法显式值拒绝，不回退）；
    /// 其次由可选来源解析器返回映射或默认；无来源、无解析器或无匹配走既有默认路径。
    /// 解析失败或返回非法/跨物种群体时返回明确错误码且不产生任何写入。
    /// </summary>
    internal static bool TryResolveInitializationPopulation(SpeciesDefinition? species,string? explicitPopulation,
        HostFounderSourceRequest? sourceContext,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource,
        out string? populationName,out string? errorCode)
    {
        populationName=null;
        errorCode=null;
        if(explicitPopulation!=null)
        {
            if(!IsEligiblePopulation(species,explicitPopulation))
            {
                errorCode="founder-population-unknown";
                return false;
            }
            populationName=explicitPopulation;
            return true;
        }
        if(sourceContext==null)return true;
        if(string.IsNullOrWhiteSpace(sourceContext.SpeciesId)||
            !HostFounderSourceIdentifier.IsValid(sourceContext.SourceType)||
            (sourceContext.SourceId!=null&&!HostFounderSourceIdentifier.IsValid(sourceContext.SourceId)))
        {
            errorCode="founder-source-invalid";
            return false;
        }
        if(resolveSource==null)return true;
        HostFounderSourceResolution? resolution;
        try{resolution=resolveSource(sourceContext);}
        catch(Exception)
        {
            errorCode="founder-source-resolution-failed";
            return false;
        }
        if(resolution==null)
        {
            errorCode="founder-source-resolution-failed";
            return false;
        }
        switch(resolution.Status)
        {
            case HostFounderSourceResolutionStatus.Default:
                if(resolution.Population!=null)
                {
                    errorCode="founder-source-resolution-failed";
                    return false;
                }
                return true;
            case HostFounderSourceResolutionStatus.Mapped:
                if(resolution.Population==null||!IsEligiblePopulation(species,resolution.Population))
                {
                    errorCode="founder-source-population-invalid";
                    return false;
                }
                populationName=resolution.Population;
                return true;
            case HostFounderSourceResolutionStatus.Failed:
                errorCode="founder-source-resolution-failed";
                return false;
            default:
                errorCode="founder-source-resolution-failed";
                return false;
        }
    }

    /// <summary>
    /// 计算首次始祖事务指纹：无来源路径保持 X02 默认/显式群体指纹完全兼容；
    /// 携带来源上下文时仅纳入调用方来源语义（不纳入运行时解析结果），
    /// 避免映射配置变化被误当作调用方请求变化或触发重新选择群体。
    /// </summary>
    internal static string ComputeFounderTransactionFingerprint(string saveId,string rulesFingerprint,
        string materialId,string speciesId,string physicalFingerprint,int quantity,
        string? explicitPopulation,HostFounderSourceRequest? sourceContext)
    {
        var parts=new List<string>(10)
        {
            "core.founder.registration.v1",saveId,rulesFingerprint,materialId,speciesId,
            physicalFingerprint,quantity.ToString(CultureInfo.InvariantCulture)
        };
        if(sourceContext==null)
        {
            if(explicitPopulation!=null)
            {
                parts.Add("population");
                parts.Add(explicitPopulation);
            }
            return HostStableIdentity.Fingerprint(parts.ToArray());
        }
        if(explicitPopulation!=null)
        {
            parts.Add("population");
            parts.Add(explicitPopulation);
        }
        parts.Add("source");
        parts.Add(sourceContext.SourceType);
        parts.Add(sourceContext.SourceId==null?"generic":"id:"+sourceContext.SourceId);
        return HostStableIdentity.Fingerprint(parts.ToArray());
    }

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

    /// <summary>普通栽培作物的明确 item/harvest 映射即可进入来源无关的默认初始化；
    /// 既有纯无性物种及显式加工输入保持原有资格，不恢复野外采集入口。</summary>
    internal static bool IsEligibleMappedHarvest(SpeciesBinding? itemMapping,SpeciesBinding? harvestMapping,
        string candidateSpeciesId,bool hasCultivatedPlantMapping,bool hasClonalOnlyRule,bool explicitHarvestInput=false)
        =>IsEligibleAsexualHarvest(true,itemMapping,harvestMapping,candidateSpeciesId,
            hasCultivatedPlantMapping||hasClonalOnlyRule||explicitHarvestInput);

    private const string UnifiedPlantPrefix="host.unified-plant-material.";
    internal const string UnifiedTransactionPrefix="host.unified-binding-transaction.";

    /// <summary>补登记植株的身份携带实际批次 ID；无需新增游戏存档标记。</summary>
    internal static bool TryGetAdoptedPlantTransaction(string? materialId,out string transactionId)
    {
        transactionId=string.Empty;
        if(materialId==null||!materialId.StartsWith(UnifiedPlantPrefix,StringComparison.Ordinal))return false;
        var parts=materialId[UnifiedPlantPrefix.Length..].Split('.');
        if(parts.Length!=2||parts.Any(part=>part.Length!=64||
            part.Any(c=>!(c is >= '0' and <= '9' or >= 'A' and <= 'F'))))return false;
        transactionId=UnifiedTransactionPrefix+parts[0];
        return true;
    }

    internal static string DeriveAdoptedPlantIdentity(byte[] secret,string transactionId,InventoryAddress address)
    {
        if(!transactionId.StartsWith(UnifiedTransactionPrefix,StringComparison.Ordinal))
            throw new ArgumentException("Invalid unified registration transaction.",nameof(transactionId));
        string slot=HostStableIdentity.Derive(secret,"unified-plant-slot",transactionId,address.ContainerId,address.SlotId);
        return UnifiedPlantPrefix+transactionId[UnifiedTransactionPrefix.Length..]+"."+slot[(slot.LastIndexOf('.')+1)..];
    }

    /// <summary>
    /// 仅允许具有一致 item/harvest 映射且物种只注册无性克隆规则的普通收获物
    /// （如基础蘑菇）在进入宿主库存时登记为始祖；普通栽培物的通用资格由 IsEligibleMappedHarvest 调用此映射校验。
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
