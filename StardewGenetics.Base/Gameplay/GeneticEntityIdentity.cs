using StardewGenetics.Core.Api;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>共享遗传实体身份分类：仅用于区分实体类别，不表示检视、入库或玩法资格。</summary>
internal enum GeneticEntityClassification
{
    /// <summary>没有显式遗传映射、载体资源或 Host 已解析材料证明的普通实体。</summary>
    None,
    /// <summary>显式映射的遗传材料物品，或 Host 已解析的材料物品。</summary>
    Material,
    /// <summary>显式映射的田间植株，或 Host 已解析的植株。</summary>
    Plant,
    /// <summary>目录显式声明的空白载体资源。</summary>
    BlankCarrier,
    /// <summary>目录显式声明的已装载载体资源。</summary>
    LoadedCarrier
}

/// <summary>
/// 各遗传入口共享的基础实体身份判定：只依据 Host 权威 <see cref="HostMaterialEntityLookup"/>、
/// 冻结目录中显式物品绑定/载体资源标识判断实体是否属于遗传材料或载体，不按名称、显示名或宽泛物品类型猜测。
/// 该判定只回答“是否为遗传相关实体”，不替代可检视、可入库、可作玩法材料等独立资格判定。
/// </summary>
internal sealed record GeneticEntityIdentity(
    HostMaterialLookupStatus Status,
    GeneticEntityClassification Classification,
    bool IsRecognized,
    bool IsResolved,
    bool IsPlant,
    bool IsBlankCarrier,
    bool IsLoadedCarrier,
    string? ItemId,
    string? Role)
{
    internal const string AdapterId="stardew";

    /// <summary>是否为没有任何显式遗传身份证明的普通实体（如工具、武器、矿石、木材、石头）。</summary>
    internal bool IsOrdinaryUnrelated=>!IsRecognized;
    internal bool IsCarrier=>IsBlankCarrier||IsLoadedCarrier;
    internal bool IsMaterialEntity=>IsRecognized&&!IsCarrier;
    /// <summary>是否允许打开只读遗传材料详情：必须由 Host 解析为已提交材料。</summary>
    internal bool IsViewable=>IsResolved;

    /// <summary>
    /// 按 Host 只读解析结果与冻结目录显式映射识别实体身份；<paramref name="qualifiedItemId"/> 可在 lookup 未携带对象标识时补充，
    /// 但不得来自显示名称或宽泛类型推断。普通实体在即使存在损坏绑定字符串时仍保持未识别。
    /// </summary>
    internal static GeneticEntityIdentity Classify(HostMaterialEntityLookup? lookup,GeneticsCatalog? catalog,
        string? qualifiedItemId=null)
    {
        var status=lookup?.Status??HostMaterialLookupStatus.Unavailable;
        string? itemId=!string.IsNullOrWhiteSpace(qualifiedItemId)
            ?qualifiedItemId
            :lookup?.ObjectId;
        bool mapped=HasExplicitMaterialBinding(catalog,itemId);
        bool blankCarrier=IsCarrierResource(catalog,itemId,blank:true);
        bool loadedCarrier=IsCarrierResource(catalog,itemId,blank:false);
        if(lookup?.Resolved==true)
        {
            if(lookup.EntityKind==HostMaterialEntityKind.Plant)
                return new(status,GeneticEntityClassification.Plant,true,true,true,false,false,itemId,
                    lookup.Role??MaterialRoles.Plant);
            return new(status,GeneticEntityClassification.Material,true,true,false,false,false,itemId,
                lookup.Role);
        }
        if(lookup?.EntityKind==HostMaterialEntityKind.Plant&&mapped)
            return new(status,GeneticEntityClassification.Plant,true,false,true,false,false,itemId,
                lookup.Role??MaterialRoles.Plant);
        if(blankCarrier)
            return new(status,GeneticEntityClassification.BlankCarrier,true,false,false,true,false,itemId,
                lookup?.Role);
        if(loadedCarrier)
            return new(status,GeneticEntityClassification.LoadedCarrier,true,false,false,false,true,itemId,
                lookup?.Role);
        if(mapped)
            return new(status,GeneticEntityClassification.Material,true,false,false,false,false,itemId,
                lookup?.Role);
        return new(status,GeneticEntityClassification.None,false,false,false,false,false,itemId,
            lookup?.Role);
    }

    /// <summary>是否在冻结目录中具有指向该物品的显式非载体材料绑定。</summary>
    internal static bool HasExplicitMaterialBinding(GeneticsCatalog? catalog,string? qualifiedItemId)
    {
        if(catalog?.Bindings==null||string.IsNullOrWhiteSpace(qualifiedItemId))return false;
        return catalog.Bindings.Any(binding=>binding!=null&&
            string.Equals(binding.AdapterId,AdapterId,StringComparison.Ordinal)&&
            string.Equals(binding.ObjectId,qualifiedItemId,StringComparison.Ordinal)&&
            binding.CarrierDefinitionId==null);
    }

    /// <summary>是否为冻结目录显式声明的空白载体或已装载载体资源标识。</summary>
    internal static bool IsCarrierResource(GeneticsCatalog? catalog,string? qualifiedItemId,bool blank)
    {
        if(catalog?.InheritanceCarriers==null||string.IsNullOrWhiteSpace(qualifiedItemId))return false;
        return catalog.InheritanceCarriers.Any(carrier=>carrier!=null&&
            string.Equals(blank?carrier.BlankResourceId:carrier.ResourceId,qualifiedItemId,
                StringComparison.Ordinal));
    }
}
