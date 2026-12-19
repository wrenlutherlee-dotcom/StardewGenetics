using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>育种工作台物品资格判定结果；不相关物品不进入列表，相关但暂不可用项附带原因键。</summary>
internal sealed record BreedingItemEligibility(
    bool Relevant,
    bool CanNursery,
    bool CanParent,
    string? NurseryReasonKey,
    string? ParentReasonKey);

/// <summary>种质资源库背包物品资格判定结果；不相关物品不进入列表，相关但暂不可存入项附带原因键。</summary>
internal sealed record GeneBankItemEligibility(
    bool Relevant,
    bool CanDeposit,
    string? ReasonKey);

/// <summary>
/// Base 只读材料资格映射：直接消费 Host 统一材料资格查询结果，仅将稳定原因码映射为既有本地化键；
/// 不重复实现 Host 角色/来源证明判定，不替代 Host 提交时的权威校验。
/// </summary>
internal static class MaterialEligibilityRules
{
    /// <summary>按 Host 育苗/亲本资格查询结果合并为育种工作台物品展示模型。</summary>
    internal static BreedingItemEligibility EvaluateBreedingItem(HostMaterialEligibility nursery,
        HostMaterialEligibility parent)
    {
        ArgumentNullException.ThrowIfNull(nursery);
        ArgumentNullException.ThrowIfNull(parent);
        bool relevant=nursery.Relevant||parent.Relevant;
        if(!relevant)return new(false,false,false,null,null);
        bool canNursery=nursery.Eligible;
        bool canParent=parent.Eligible;
        return new(true,canNursery,canParent,
            canNursery?null:BreedingReasonKey(nursery.ReasonCode,parent:false),
            canParent?null:BreedingReasonKey(parent.ReasonCode,parent:true));
    }

    /// <summary>将 Host 种质资源库存入资格查询结果映射为背包列表项。</summary>
    internal static GeneBankItemEligibility EvaluateGeneBankItem(HostMaterialEligibility eligibility)
    {
        ArgumentNullException.ThrowIfNull(eligibility);
        bool relevant=eligibility.Relevant;
        if(!relevant)return new(false,false,null);
        return new(true,eligibility.Eligible,
            eligibility.Eligible?null:GeneBankReasonKey(eligibility.ReasonCode));
    }

    internal static HostMaterialEligibility UnavailableResult(string reason)=>
        new(HostMaterialLookupStatus.Unavailable,false,false,reason,Array.Empty<string>(),null,
            new HostMaterialEntityLookup(HostMaterialLookupStatus.Unavailable));

    internal static string? BreedingReasonKey(string? code,bool parent)=>code switch
    {
        "host.material.unbound"=>"workbench.inventory.reason.unbound",
        "host.material.unsupported_item" or "host.material.unsupported_entity"=>
            "workbench.inventory.reason.unsupported-item",
        "host.material.unavailable" or "host.material.unauthorized" or "host.breeding.unavailable"=>
            "workbench.error.unavailable",
        "host.breeding.unsupported_species"=>"workbench.error.unsupported_species",
        "host.breeding.harvest_required"=>"workbench.error.harvest_required",
        "host.breeding.harvest_role_unproven"=>"workbench.error.harvest_role_unproven",
        "host.breeding.harvest_not_viable"=>"workbench.error.harvest_not_viable",
        "host.breeding.seedling_required"=>"workbench.error.seedling_required",
        "host.material.invalid_binding" or "host.material.foreign_save" or "host.material.missing" or
            "host.material.inactive" or "host.material.quantity_mismatch" or
            "host.material.mapping_mismatch" or "host.material.invalid" or
            "host.material.plant_not_allowed" or "host.material.not_individual" or
            "host.breeding.source_changed" or "host.breeding.unsupported_item"=>
            "workbench.inventory.reason.invalid-material",
        _=>parent?"workbench.error.seedling_required":"workbench.error.harvest_required"
    };

    internal static string GeneBankReasonKey(string? code)=>code switch
    {
        "host.material.unbound"=>"bank.inventory.reason.not-bound",
        "host.bank.blank_carrier"=>"bank.inventory.reason.blank-carrier",
        "host.bank.carrier_unavailable"=>"bank.inventory.reason.carrier-unavailable",
        "host.bank.seedling_not_allowed"=>"bank.inventory.reason.seedling-not-allowed",
        "host.bank.plant_not_allowed" or "host.material.plant_not_allowed"=>
            "bank.inventory.reason.plant-not-allowed",
        "host.bank.not_individual" or "host.material.not_individual"=>"bank.inventory.reason.not-individual",
        "host.bank.inactive"=>"bank.inventory.reason.inactive",
        "host.bank.unsupported_item" or "host.material.unsupported_item" or
            "host.material.unsupported_entity"=>"bank.inventory.reason.unsupported-item",
        "host.material.unavailable" or "host.material.unauthorized" or "host.bank.unavailable" or
            "host.bank.record_missing"=>"bank.inventory.reason.unavailable",
        "host.material.invalid_binding" or "host.material.foreign_save" or "host.material.missing" or
            "host.material.inactive" or "host.material.quantity_mismatch" or
            "host.material.mapping_mismatch" or "host.material.invalid"=>"bank.inventory.reason.invalid-material",
        _=>"bank.inventory.reason.invalid-material"
    };

    internal static string EngineeringReasonKey(string? code)=>code switch
    {
        "host.material.unbound" or "host.material.unrelated" or "host.material.unsupported_item" or
            "host.material.unsupported_entity"=>"engineering.picker.reason.not-genetic",
        "host.material.unavailable" or "host.material.unauthorized"=>"engineering.picker.reason.unavailable",
        "host.engineering.plant_not_allowed" or "host.material.plant_not_allowed"=>
            "engineering.picker.reason.plant-not-allowed",
        "host.engineering.no_extraction_capability"=>"engineering.picker.reason.no-extraction-capability",
        "host.engineering.role_not_extractable"=>"engineering.picker.reason.role-not-extractable",
        "host.engineering.no_edit_capability"=>"engineering.picker.reason.no-edit-capability",
        "host.engineering.not_individual" or "host.material.not_individual"=>
            "engineering.picker.reason.not-individual",
        "host.engineering.harvest_not_editable"=>"engineering.picker.reason.harvest-not-editable",
        "host.engineering.role_not_editable"=>"engineering.picker.reason.role-not-editable",
        "host.engineering.mapping_mismatch" or "host.material.mapping_mismatch"=>
            "engineering.picker.reason.mapping-mismatch",
        "host.material.invalid_binding" or "host.material.foreign_save" or
            "host.material.missing" or "host.material.inactive" or
            "host.material.quantity_mismatch" or "host.material.invalid" or
            "host.engineering.source_changed" or "host.engineering.target_changed" or
            "host.engineering.invalid_state"=>"engineering.picker.reason.invalid-material",
        _=>"engineering.picker.reason.invalid-material"
    };
}
