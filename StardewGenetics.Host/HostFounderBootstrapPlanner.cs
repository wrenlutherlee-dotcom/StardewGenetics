using System.Globalization;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>首次始祖初始化规划的处理结果；不修改 Core、库存或恢复状态。</summary>
internal enum HostFounderPlanStatus { Prepared, Rejected }

/// <summary>首次始祖初始化规划；携带候选身份、事务身份、事务指纹与解析后的命名群体。</summary>
internal sealed record HostFounderInitializationPlan(
    HostFounderPlanStatus Status,
    string? MaterialId,
    string? TransactionId,
    int Generation,
    string? Fingerprint,
    string? Population,
    string? ErrorCode)
{
    internal static HostFounderInitializationPlan Prepared(string materialId,string transactionId,
        int generation,string fingerprint,string? population)=>
        new(HostFounderPlanStatus.Prepared,materialId,transactionId,generation,fingerprint,population,null);

    internal static HostFounderInitializationPlan Rejected(string errorCode)=>
        new(HostFounderPlanStatus.Rejected,null,null,0,null,null,errorCode);
}

/// <summary>
/// 首次始祖初始化身份与事务规划适配器；由 SmapiFounderBootstrap 与远端登记共用。
/// 仅执行确定性派生、历史占用检查与 X02/X03 群体验证，不产生任何写入。
/// 新初始化从代次 0 开始探测首个既无 Core 材料/载体也无事务回执占用的代次；
/// 代次 0 保持 X02/X03 历史公式兼容，已持久化的历史事务、存活材料与终态材料均不会被覆盖。
/// </summary>
internal static class HostFounderBootstrapPlanner
{
    internal static HostFounderInitializationPlan Plan(
        byte[] secret,
        string saveId,
        string rulesFingerprint,
        InventoryAddress address,
        string speciesId,
        string physicalFingerprint,
        int quantity,
        string? populationName,
        HostFounderSourceRequest? sourceRequest,
        SpeciesDefinition? species,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource,
        Func<string,TrackedMaterial?> findMaterial,
        Func<string,TrackedCarrier?> findCarrier,
        Func<string,TransactionReceipt?> findReceipt)
    {
        ArgumentNullException.ThrowIfNull(secret);
        ArgumentNullException.ThrowIfNull(address);
        ArgumentNullException.ThrowIfNull(findMaterial);
        ArgumentNullException.ThrowIfNull(findCarrier);
        ArgumentNullException.ThrowIfNull(findReceipt);
        // 解析在任何候选写入前完成；每个代次仅改变材料/事务身份，不改变调用方来源语义。
        if(!HostFounderCandidateSelection.TryResolveInitializationPopulation(species,populationName,
            sourceRequest,resolveSource,out string? resolvedPopulation,out string? resolutionError))
            return HostFounderInitializationPlan.Rejected(resolutionError!);
        int generation=0;
        while(true)
        {
            string materialId=DeriveMaterialId(secret,saveId,address,speciesId,physicalFingerprint,
                quantity,generation);
            string transactionId=DeriveTransactionId(secret,materialId);
            bool occupied=findMaterial(materialId)!=null||findCarrier(materialId)!=null||
                findReceipt(transactionId)!=null;
            if(!occupied)
            {
                string transactionFingerprint=HostFounderCandidateSelection.ComputeFounderTransactionFingerprint(
                    saveId,rulesFingerprint,materialId,speciesId,physicalFingerprint,quantity,
                    populationName,sourceRequest);
                return HostFounderInitializationPlan.Prepared(materialId,transactionId,generation,
                    transactionFingerprint,resolvedPopulation);
            }
            if(generation==int.MaxValue)
                return HostFounderInitializationPlan.Rejected("founder-identity-exhausted");
            generation++;
        }
    }

    /// <summary>派生首次始祖材料身份；代次 0 保持 X02/X03 历史公式兼容。</summary>
    internal static string DeriveMaterialId(byte[] secret,string saveId,InventoryAddress address,
        string speciesId,string physicalFingerprint,int quantity,int generation)
    {
        if(generation<0)throw new ArgumentOutOfRangeException(nameof(generation));
        string quantityText=quantity.ToString(CultureInfo.InvariantCulture);
        if(generation==0)
            return HostStableIdentity.Derive(secret,"founder-material",saveId,
                address.AdapterId,address.ContainerId,address.SlotId,speciesId,physicalFingerprint,quantityText);
        return HostStableIdentity.Derive(secret,"founder-material",saveId,
            address.AdapterId,address.ContainerId,address.SlotId,speciesId,physicalFingerprint,
            quantityText,"generation",generation.ToString(CultureInfo.InvariantCulture));
    }

    /// <summary>派生首次始祖逻辑事务身份；每个材料身份对应唯一首次登记事务。</summary>
    internal static string DeriveTransactionId(byte[] secret,string materialId)=>
        HostStableIdentity.Derive(secret,"founder-transaction",materialId);
}
