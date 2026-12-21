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

    /// <summary>
    /// 仅认证原始普通种子始祖身份的缺失记录；同存档、精确槽位、物种、
    /// 未绑定指纹和数量均须匹配安装级秘密派生的首个未占用身份。
    /// 不补登已有材料、载体或历史回执，不把其他绑定类型当作始祖。
    /// </summary>
    internal static HostFounderInitializationPlan PlanMissingPlainFounder(
        byte[] secret,string saveId,string rulesFingerprint,InventoryAddress address,
        string speciesId,string physicalFingerprint,int quantity,MaterialBinding binding,
        SpeciesDefinition species,Func<string,TrackedMaterial?> findMaterial,
        Func<string,TrackedCarrier?> findCarrier,Func<string,TransactionReceipt?> findReceipt)
    {
        if(binding==null||binding.Version!=1||binding.SaveId!=saveId||quantity<=0||
            string.IsNullOrWhiteSpace(binding.MaterialId)||
            !binding.MaterialId.StartsWith("host.founder-material.",StringComparison.Ordinal)||
            findMaterial(binding.MaterialId)!=null||findCarrier(binding.MaterialId)!=null||
            findReceipt(DeriveTransactionId(secret,binding.MaterialId))!=null)
            return HostFounderInitializationPlan.Rejected("missing-founder-not-authenticated");
        var plan=Plan(secret,saveId,rulesFingerprint,address,speciesId,physicalFingerprint,
            quantity,null,null,species,null,findMaterial,findCarrier,findReceipt);
        return plan.Status==HostFounderPlanStatus.Prepared&&plan.MaterialId==binding.MaterialId
            ?plan:HostFounderInitializationPlan.Rejected("missing-founder-not-authenticated");
    }

    /// <summary>仅将唯一 Missing 原始观察逻辑投影为未登记槽，其他实体异常不放行。</summary>
    internal static IReadOnlyList<ObservedInventorySlot>? NormalizeMissingPlainFounder(
        InventoryScanResult scan,IReadOnlyList<ObservedInventorySlot> observations,
        ObservedInventorySlot original,ObservedInventorySlot unbound,string materialId)
    {
        if(scan.Snapshot!=null||scan.Issues.Count!=1||
            scan.Issues[0]!=new InventoryScanIssue(original.Address,MaterialBindingStatus.Missing.ToString())||
            original.Binding==null||!MaterialBindingCodec.TryDecode(original.Binding,out var binding)||
            binding?.MaterialId!=materialId||unbound.Binding!=null||
            unbound!=(original with {Binding=null,PhysicalFingerprint=unbound.PhysicalFingerprint})||
            string.IsNullOrWhiteSpace(unbound.PhysicalFingerprint)||
            observations.Count(slot=>slot.Address==original.Address)!=1||
            observations.Count(slot=>slot==original)!=1||
            observations.Count(slot=>MaterialBindingCodec.TryDecode(slot.Binding,out var decoded)&&
                decoded?.MaterialId==materialId)!=1)return null;
        return observations.Select(slot=>slot.Address==original.Address?unbound:slot).ToArray();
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
