using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>材料资格只读查询的已冻结规则与当前存档只读访问委托；不包含写入或事务授权能力。</summary>
internal sealed record HostMaterialEligibilityEnvironment(
    GeneticsCatalog Catalog,
    IGeneticsQuery Query,
    HostBreedingBindingIndex Mappings,
    Func<string,IReadOnlyList<MaterialHistoryEntry>?> HistoryOf,
    Func<string,BatchOrigin?> FindOrigin,
    Func<string,TransactionReceipt?> FindReceipt);

/// <summary>
/// 材料资格统一只读判定纯逻辑：复用既有 Host 实体解析、绑定映射、育种/种质库/工程规则与
/// 收获来源证明，返回相关性、用途资格、已证明角色及稳定原因码；不修改实体、库存或核心状态。
/// </summary>
internal static class HostMaterialEligibilityLogic
{
    internal const string AdapterId="stardew";
    internal const string ReasonUnrelated="host.material.unrelated";
    internal const string ReasonUnavailable="host.material.unavailable";
    internal const string ReasonInvalid="host.material.invalid";
    internal const string ReasonInvalidRequest="host.material.invalid_request";
    internal const string ReasonUnsupportedEntity="host.material.unsupported_entity";
    internal const string ReasonUnauthorized="host.material.unauthorized";
    internal const string ReasonUnbound="host.material.unbound";
    internal const string ReasonInvalidBinding="host.material.invalid_binding";
    internal const string ReasonForeignSave="host.material.foreign_save";
    internal const string ReasonMissing="host.material.missing";
    internal const string ReasonInactive="host.material.inactive";
    internal const string ReasonQuantityMismatch="host.material.quantity_mismatch";
    internal const string ReasonMappingMismatch="host.material.mapping_mismatch";
    internal const string ReasonNotIndividual="host.material.not_individual";
    internal const string ReasonPlantNotAllowed="host.material.plant_not_allowed";
    internal const string ReasonUnsupportedItem="host.material.unsupported_item";
    internal const string ReasonBankBlankCarrier="host.bank.blank_carrier";
    internal const string ReasonBankCarrierUnavailable="host.bank.carrier_unavailable";
    internal const string ReasonBankSeedlingNotAllowed="host.bank.seedling_not_allowed";
    internal const string ReasonBankPlantNotAllowed="host.bank.plant_not_allowed";
    internal const string ReasonBankNotIndividual="host.bank.not_individual";
    internal const string ReasonBankInactive="host.bank.inactive";
    internal const string ReasonBankUnsupportedItem="host.bank.unsupported_item";
    internal const string ReasonEngineeringPlantNotAllowed="host.engineering.plant_not_allowed";
    internal const string ReasonEngineeringNoExtractionCapability="host.engineering.no_extraction_capability";
    internal const string ReasonEngineeringRoleNotExtractable="host.engineering.role_not_extractable";
    internal const string ReasonEngineeringNoEditCapability="host.engineering.no_edit_capability";
    internal const string ReasonEngineeringNotIndividual="host.engineering.not_individual";
    internal const string ReasonEngineeringHarvestNotEditable="host.engineering.harvest_not_editable";
    internal const string ReasonEngineeringRoleNotEditable="host.engineering.role_not_editable";
    internal const string ReasonEngineeringMappingMismatch="host.engineering.mapping_mismatch";

    private static readonly string[] RoleOrder=
    {
        MaterialRoles.Seed,MaterialRoles.Harvest,MaterialRoles.Vegetative,MaterialRoles.Spore,
        MaterialRoles.Item,HostBreeding.SeedlingRole
    };

    internal static HostMaterialEligibility Evaluate(HostMaterialUse use,string? qualifiedItemId,
        HostMaterialEntityLookup lookup,HostMaterialEligibilityEnvironment? environment)
    {
        lookup??=new HostMaterialEntityLookup(HostMaterialLookupStatus.Unavailable);
        if(!Enum.IsDefined(typeof(HostMaterialUse),use))
            return Fail(lookup,false,ReasonInvalidRequest);
        var itemBindings=FindItemBindings(environment?.Catalog,qualifiedItemId);
        bool carrierResource=IsCarrierResource(environment?.Catalog,qualifiedItemId,blank:false);
        bool blankCarrierResource=IsCarrierResource(environment?.Catalog,qualifiedItemId,blank:true);
        // 相关性只由显式目录映射/载体资源或 Host 已解析材料证明；损坏绑定、低层错误状态或宽泛类型
        // 不能让普通工具/无关物品进入遗传材料列表。
        bool explicitMaterialMapping=itemBindings.Length>0;
        bool resolvedMaterial=lookup.Resolved;
        bool relevant=use switch
        {
            HostMaterialUse.BreedingNursery or HostMaterialUse.BreedingParent=>
                explicitMaterialMapping||resolvedMaterial,
            HostMaterialUse.GeneBankDeposit=>
                explicitMaterialMapping||resolvedMaterial||carrierResource||blankCarrierResource,
            HostMaterialUse.EngineeringExtraction or HostMaterialUse.EngineeringGeneEditing=>
                explicitMaterialMapping||resolvedMaterial||carrierResource||blankCarrierResource,
            _=>false
        };
        if(!relevant)
            return Fail(lookup,false,ReasonUnrelated);

        if(environment==null||environment.Catalog==null||environment.Query==null||environment.Mappings==null)
            return Fail(lookup,true,ReasonUnavailable);

        if(lookup.Status==HostMaterialLookupStatus.Unbound)
        {
            if(use==HostMaterialUse.GeneBankDeposit)
            {
                if(blankCarrierResource)return Fail(lookup,true,ReasonBankBlankCarrier);
                if(carrierResource)return Fail(lookup,true,ReasonBankCarrierUnavailable);
            }
            return Fail(lookup,true,StatusReason(lookup.Status));
        }
        if(lookup.Status!=HostMaterialLookupStatus.Available||!lookup.Resolved)
        {
            if(lookup.Status==HostMaterialLookupStatus.Available)
                return Fail(lookup,true,ReasonInvalid);
            return Fail(lookup,true,StatusReason(lookup.Status));
        }

        var material=lookup.Material!;
        var record=material.Record;
        var definition=record?.Material;
        if(record==null||definition==null||string.IsNullOrWhiteSpace(record.MaterialId)||
            !string.Equals(record.MaterialId,lookup.MaterialId,StringComparison.Ordinal))
            return Fail(lookup,true,ReasonInvalid);
        var speciesId=lookup.SpeciesId??definition.Identity.SpeciesId;
        if(string.IsNullOrWhiteSpace(speciesId)||
            !string.Equals(definition.Identity.SpeciesId,speciesId,StringComparison.Ordinal))
            return Fail(lookup,true,ReasonMappingMismatch);

        string[] provenRoles=ProvenRoles(lookup,definition,material,qualifiedItemId,speciesId,itemBindings,environment);
        if(lookup.EntityKind==HostMaterialEntityKind.Plant)
        {
            string reason=use switch
            {
                HostMaterialUse.BreedingNursery or HostMaterialUse.BreedingParent=>ReasonInvalid,
                HostMaterialUse.GeneBankDeposit=>ReasonBankPlantNotAllowed,
                HostMaterialUse.EngineeringExtraction or HostMaterialUse.EngineeringGeneEditing=>
                    ReasonEngineeringPlantNotAllowed,
                _=>ReasonUnsupportedItem
            };
            return Fail(lookup,true,reason,provenRoles);
        }
        if(lookup.EntityKind!=HostMaterialEntityKind.Item||
            string.Equals(lookup.Role,MaterialRoles.Plant,StringComparison.Ordinal))
        {
            string reason=use switch
            {
                HostMaterialUse.GeneBankDeposit=>ReasonBankPlantNotAllowed,
                HostMaterialUse.EngineeringExtraction or HostMaterialUse.EngineeringGeneEditing=>
                    ReasonEngineeringPlantNotAllowed,
                _=>ReasonUnsupportedItem
            };
            return Fail(lookup,true,reason,provenRoles);
        }

        bool active=material.State=="core.active";
        bool usableState=active||material.State=="core.stored";
        return use switch
        {
            HostMaterialUse.BreedingNursery=>EvaluateBreedingNursery(lookup,material,definition,qualifiedItemId,
                speciesId,provenRoles,active,environment),
            HostMaterialUse.BreedingParent=>EvaluateBreedingParent(lookup,material,definition,qualifiedItemId,
                speciesId,provenRoles,active,environment),
            HostMaterialUse.GeneBankDeposit=>EvaluateGeneBankDeposit(lookup,material,definition,provenRoles,
                active,itemBindings,speciesId),
            HostMaterialUse.EngineeringExtraction=>EvaluateEngineeringExtraction(lookup,material,record,definition,
                speciesId,provenRoles,usableState,environment),
            HostMaterialUse.EngineeringGeneEditing=>EvaluateEngineeringGeneEditing(lookup,material,record,definition,
                speciesId,provenRoles,usableState,environment),
            _=>Fail(lookup,true,ReasonInvalidRequest,provenRoles)
        };
    }

    private static HostMaterialEligibility EvaluateBreedingNursery(HostMaterialEntityLookup lookup,
        TrackedMaterial material,GeneticMaterial definition,string? qualifiedItemId,string speciesId,
        string[] provenRoles,bool active,HostMaterialEligibilityEnvironment environment)
    {
        if(!active||definition.Kind!=GeneticMaterialKind.Individual)
            return Fail(lookup,true,"host.breeding.source_changed",provenRoles);
        string? uniqueSpecies=environment.Mappings.UniqueSpeciesForItem(qualifiedItemId);
        if(string.IsNullOrWhiteSpace(uniqueSpecies)||
            !string.Equals(uniqueSpecies,speciesId,StringComparison.Ordinal))
            return Fail(lookup,true,"host.breeding.unsupported_item",provenRoles);
        if(!environment.Mappings.SupportsExperimentalPlant(uniqueSpecies))
            return Fail(lookup,true,"host.breeding.unsupported_species",provenRoles);
        if(environment.Mappings.IsSeedlingItem(qualifiedItemId)||
            !environment.Mappings.HasHarvestRole(qualifiedItemId!,speciesId))
            return Fail(lookup,true,"host.breeding.harvest_required",provenRoles);
        if(environment.Mappings.HasSeedRole(qualifiedItemId!,speciesId)&&
            !provenRoles.Contains(MaterialRoles.Harvest,StringComparer.Ordinal))
            return Fail(lookup,true,"host.breeding.harvest_role_unproven",provenRoles);
        try
        {
            if(environment.Query.Validate(material.Record).Count!=0||
                !environment.Query.AssessDevelopment(material.Record).Viable)
                return Fail(lookup,true,"host.breeding.harvest_not_viable",provenRoles);
        }
        catch(Exception)
        {
            return Fail(lookup,true,"host.breeding.harvest_not_viable",provenRoles);
        }
        return Ok(lookup,provenRoles,MaterialRoles.Harvest);
    }

    private static HostMaterialEligibility EvaluateBreedingParent(HostMaterialEntityLookup lookup,
        TrackedMaterial material,GeneticMaterial definition,string? qualifiedItemId,string speciesId,
        string[] provenRoles,bool active,HostMaterialEligibilityEnvironment environment)
    {
        if(!active||definition.Kind!=GeneticMaterialKind.Individual)
            return Fail(lookup,true,"host.breeding.source_changed",provenRoles);
        string? uniqueSpecies=environment.Mappings.UniqueSpeciesForItem(qualifiedItemId);
        if(string.IsNullOrWhiteSpace(uniqueSpecies)||
            !string.Equals(uniqueSpecies,speciesId,StringComparison.Ordinal))
            return Fail(lookup,true,"host.breeding.unsupported_item",provenRoles);
        if(!environment.Mappings.SupportsExperimentalPlant(uniqueSpecies))
            return Fail(lookup,true,"host.breeding.unsupported_species",provenRoles);
        if(!environment.Mappings.IsSeedlingItem(qualifiedItemId)||
            !provenRoles.Contains(HostBreeding.SeedlingRole,StringComparer.Ordinal))
            return Fail(lookup,true,"host.breeding.seedling_required",provenRoles);
        return Ok(lookup,provenRoles,HostBreeding.SeedlingRole);
    }

    private static HostMaterialEligibility EvaluateGeneBankDeposit(HostMaterialEntityLookup lookup,
        TrackedMaterial material,GeneticMaterial definition,string[] provenRoles,bool active,
        SpeciesBinding[] itemBindings,string speciesId)
    {
        if(definition.Kind is not (GeneticMaterialKind.Individual or GeneticMaterialKind.Gamete))
            return Fail(lookup,true,ReasonBankNotIndividual,provenRoles);
        if(!active)
            return Fail(lookup,true,ReasonBankInactive,provenRoles);
        bool hasItemMapping=itemBindings.Any(binding=>
            string.Equals(binding.Role,MaterialRoles.Item,StringComparison.Ordinal)&&
            string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal));
        bool hasSeedlingMapping=itemBindings.Any(binding=>
            string.Equals(binding.Role,HostBreeding.SeedlingRole,StringComparison.Ordinal)&&
            string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal));
        bool hasGameteMapping=itemBindings.Any(binding=>
            string.Equals(binding.Role,MaterialRoles.Gamete,StringComparison.Ordinal)&&
            string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal));
        bool mapped=definition.Kind==GeneticMaterialKind.Gamete?hasGameteMapping:
            hasItemMapping||hasSeedlingMapping;
        if(material.Quantity<1||!mapped)
            return Fail(lookup,true,ReasonBankUnsupportedItem,provenRoles);
        // 实验植株与普通遗传材料同为个体材料，可按显式 seedling 角色存入/取出种质资源库。
        return Ok(lookup,provenRoles,definition.Kind==GeneticMaterialKind.Gamete?MaterialRoles.Gamete:
            hasSeedlingMapping?HostBreeding.SeedlingRole:MaterialRoles.Item);
    }

    private static HostMaterialEligibility EvaluateEngineeringExtraction(HostMaterialEntityLookup lookup,
        TrackedMaterial material,GeneticRecord record,GeneticMaterial definition,string speciesId,
        string[] provenRoles,bool usableState,HostMaterialEligibilityEnvironment environment)
    {
        if(!usableState||environment.Query.Validate(record).Count!=0)
            return Fail(lookup,true,ReasonInvalid,provenRoles);
        var capability=environment.Catalog.InheritanceCapabilities?.FirstOrDefault(item=>item!=null&&
            string.Equals(item.SpeciesId,speciesId,StringComparison.Ordinal));
        if(capability==null)
            return Fail(lookup,true,ReasonEngineeringNoExtractionCapability,provenRoles);
        string? role=SelectRole(lookup.Role,provenRoles,capability.ExtractionSourceRoles);
        if(role==null)
            return Fail(lookup,true,ReasonEngineeringRoleNotExtractable,provenRoles);
        return Ok(lookup,provenRoles,role);
    }

    private static HostMaterialEligibility EvaluateEngineeringGeneEditing(HostMaterialEntityLookup lookup,
        TrackedMaterial material,GeneticRecord record,GeneticMaterial definition,string speciesId,
        string[] provenRoles,bool usableState,HostMaterialEligibilityEnvironment environment)
    {
        if(!usableState||environment.Query.Validate(record).Count!=0)
            return Fail(lookup,true,ReasonInvalid,provenRoles);
        if(definition.Kind==GeneticMaterialKind.Gamete)
        {
            if(!provenRoles.Contains(MaterialRoles.Gamete,StringComparer.Ordinal))
                return Fail(lookup,true,ReasonEngineeringRoleNotEditable,provenRoles);
            return Ok(lookup,provenRoles,MaterialRoles.Gamete);
        }
        if(definition.Kind!=GeneticMaterialKind.Individual)
            return Fail(lookup,true,ReasonEngineeringNotIndividual,provenRoles);
        if(string.Equals(lookup.Role,MaterialRoles.Harvest,StringComparison.Ordinal))
            return Fail(lookup,true,ReasonEngineeringHarvestNotEditable,provenRoles);
        var capability=environment.Catalog.InheritanceCapabilities?.FirstOrDefault(item=>item!=null&&
            string.Equals(item.SpeciesId,speciesId,StringComparison.Ordinal));
        if(capability==null)
            return Fail(lookup,true,ReasonEngineeringNoEditCapability,provenRoles);
        var editableRoles=capability.EditableRoles?
            .Where(role=>role!=null&&role!=MaterialRoles.Harvest&&role!=MaterialRoles.Plant).ToArray()??
            Array.Empty<string>();
        string? editable=SelectRole(lookup.Role,provenRoles,editableRoles);
        if(editable==null)
            return Fail(lookup,true,ReasonEngineeringRoleNotEditable,provenRoles);
        return Ok(lookup,provenRoles,editable);
    }

    private static string? SelectRole(string? preferred,IReadOnlyList<string> provenRoles,
        IReadOnlyList<string>? allowedRoles)
    {
        if(allowedRoles==null||allowedRoles.Count==0||provenRoles.Count==0)return null;
        if(!string.IsNullOrWhiteSpace(preferred)&&provenRoles.Contains(preferred,StringComparer.Ordinal)&&
            allowedRoles.Contains(preferred,StringComparer.Ordinal)&&
            !string.Equals(preferred,MaterialRoles.Plant,StringComparison.Ordinal))
            return preferred;
        foreach(var role in provenRoles)
            if(allowedRoles.Contains(role,StringComparer.Ordinal)&&
                !string.Equals(role,MaterialRoles.Plant,StringComparison.Ordinal))
                return role;
        return null;
    }

    private static string[] ProvenRoles(HostMaterialEntityLookup lookup,GeneticMaterial definition,
        TrackedMaterial material,string? qualifiedItemId,string speciesId,SpeciesBinding[] itemBindings,
        HostMaterialEligibilityEnvironment environment)
    {
        if(lookup.EntityKind==HostMaterialEntityKind.Plant)
            return string.Equals(lookup.Role,MaterialRoles.Plant,StringComparison.Ordinal)
                ?new[]{MaterialRoles.Plant}:Array.Empty<string>();
        if(lookup.EntityKind!=HostMaterialEntityKind.Item)
            return Array.Empty<string>();
        var roles=new List<string>();
        foreach(var binding in itemBindings)
        {
            if(!string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal))continue;
            var expected=MaterialRoles.ExpectedKind(binding.Role);
            if(expected.HasValue&&expected.Value!=definition.Kind)continue;
            if(!roles.Contains(binding.Role,StringComparer.Ordinal))roles.Add(binding.Role);
        }
        var ordered=roles.OrderBy(RoleRank).ThenBy(role=>role,StringComparer.Ordinal).ToList();
        if(ordered.Contains(MaterialRoles.Seed,StringComparer.Ordinal)&&
            ordered.Contains(MaterialRoles.Harvest,StringComparer.Ordinal))
        {
            string? materialId=material.Record.MaterialId;
            bool proven=!string.IsNullOrWhiteSpace(materialId)&&
                environment.FindReceipt!=null&&
                HostBreedingEligibility.HasHarvestProvenance(materialId!,
                    environment.HistoryOf?.Invoke(materialId!),environment.FindReceipt,
                    environment.HistoryOf,environment.FindOrigin);
            if(!proven)ordered.RemoveAll(role=>string.Equals(role,MaterialRoles.Harvest,StringComparison.Ordinal));
        }
        return ordered.Count==0?Array.Empty<string>():ordered.ToArray();
    }

    private static int RoleRank(string role)
    {
        int index=Array.IndexOf(RoleOrder,role);
        return index>=0?index:RoleOrder.Length;
    }

    private static SpeciesBinding[] FindItemBindings(GeneticsCatalog? catalog,string? qualifiedItemId)
    {
        if(catalog?.Bindings==null||string.IsNullOrWhiteSpace(qualifiedItemId))
            return Array.Empty<SpeciesBinding>();
        return catalog.Bindings.Where(binding=>binding!=null&&
                string.Equals(binding.AdapterId,AdapterId,StringComparison.Ordinal)&&
                string.Equals(binding.ObjectId,qualifiedItemId,StringComparison.Ordinal)&&
                binding.CarrierDefinitionId==null)
            .ToArray();
    }

    private static bool IsCarrierResource(GeneticsCatalog? catalog,string? qualifiedItemId,bool blank)
    {
        if(catalog?.InheritanceCarriers==null||string.IsNullOrWhiteSpace(qualifiedItemId))return false;
        return catalog.InheritanceCarriers.Any(carrier=>carrier!=null&&
            string.Equals(blank?carrier.BlankResourceId:carrier.ResourceId,qualifiedItemId,StringComparison.Ordinal));
    }

    private static string StatusReason(HostMaterialLookupStatus status)=>status switch
    {
        HostMaterialLookupStatus.Unbound=>ReasonUnbound,
        HostMaterialLookupStatus.InvalidBinding=>ReasonInvalidBinding,
        HostMaterialLookupStatus.ForeignSave=>ReasonForeignSave,
        HostMaterialLookupStatus.MissingMaterial=>ReasonMissing,
        HostMaterialLookupStatus.InactiveMaterial=>ReasonInactive,
        HostMaterialLookupStatus.QuantityMismatch=>ReasonQuantityMismatch,
        HostMaterialLookupStatus.MappingMismatch=>ReasonMappingMismatch,
        HostMaterialLookupStatus.Unauthorized=>ReasonUnauthorized,
        HostMaterialLookupStatus.UnsupportedEntity=>ReasonUnsupportedEntity,
        HostMaterialLookupStatus.Unavailable=>ReasonUnavailable,
        HostMaterialLookupStatus.Available=>ReasonInvalid,
        _=>ReasonUnavailable
    };

    internal static HostMaterialEligibility Fail(HostMaterialEntityLookup lookup,bool relevant,string reason,
        IEnumerable<string>? roles=null)=>
        new(lookup.Status,relevant,false,reason,
            roles==null?Array.Empty<string>():Array.AsReadOnly(roles.Distinct(StringComparer.Ordinal).ToArray()),
            null,lookup);

    private static HostMaterialEligibility Ok(HostMaterialEntityLookup lookup,IEnumerable<string> roles,
        string operationRole)=>
        new(lookup.Status,true,true,null,Array.AsReadOnly(roles.Distinct(StringComparer.Ordinal).ToArray()),
            operationRole,lookup);
}
