using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Reproduction;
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
/// Base 只读材料资格判定：复用 Host 实体检查结果与已冻结目录映射，按各玩法入口的真实规则
/// 预先筛选可用列表；只用于界面展示与交互前拒止，不替代 Host 提交时的权威校验。
/// </summary>
internal static class MaterialEligibilityRules
{
    private const string AdapterId="stardew";
    private const string SeedlingRole="seedling";

    /// <summary>按育种操作（育苗/亲本）评估已检查物品；只隐藏与育种完全无关的普通物品。</summary>
    internal static BreedingItemEligibility EvaluateBreedingItem(GeneticsCatalog? catalog,
        IGeneticsQuery? query,HostMaterialEntityLookup? lookup,string? qualifiedItemId)
    {
        lookup??=new HostMaterialEntityLookup(HostMaterialLookupStatus.Unavailable);
        SpeciesBinding[] bindings=FindBindings(catalog,qualifiedItemId);
        bool bindingRelated=bindings.Length>0;
        bool invalidMaterialStatus=lookup.Status is HostMaterialLookupStatus.InvalidBinding or
            HostMaterialLookupStatus.ForeignSave or HostMaterialLookupStatus.MissingMaterial or
            HostMaterialLookupStatus.InactiveMaterial or HostMaterialLookupStatus.QuantityMismatch or
            HostMaterialLookupStatus.MappingMismatch;
        if(!bindingRelated&&!invalidMaterialStatus&&lookup.Status!=HostMaterialLookupStatus.Available)
            return new(false,false,false,null,null);
        if(catalog==null)
            return new(true,false,false,"workbench.error.unavailable","workbench.error.unavailable");
        if(lookup.Status==HostMaterialLookupStatus.Available&&!lookup.Resolved)
            return new(true,false,false,"workbench.inventory.reason.invalid-material",
                "workbench.inventory.reason.invalid-material");

        string? speciesId=!string.IsNullOrWhiteSpace(lookup.SpeciesId)?lookup.SpeciesId:
            UniqueSpecies(bindings);
        TrackedMaterial? material=lookup.Material;
        bool valid=lookup.Resolved&&material?.Record?.Material!=null&&
            material.State=="core.active"&&
            material.Record.Material.Kind==GeneticMaterialKind.Individual&&
            !string.IsNullOrWhiteSpace(speciesId)&&
            string.Equals(material.Record.Material.Identity.SpeciesId,speciesId,StringComparison.Ordinal)&&
            !string.Equals(lookup.Role,MaterialRoles.Plant,StringComparison.Ordinal);
        if(!valid||material?.Record?.Material==null)
        {
            string reason=lookup.Status switch
            {
                HostMaterialLookupStatus.Unbound=>"workbench.inventory.reason.unbound",
                HostMaterialLookupStatus.Available=>"workbench.inventory.reason.invalid-material",
                HostMaterialLookupStatus.InvalidBinding or HostMaterialLookupStatus.ForeignSave or
                    HostMaterialLookupStatus.MissingMaterial or HostMaterialLookupStatus.InactiveMaterial or
                    HostMaterialLookupStatus.QuantityMismatch or HostMaterialLookupStatus.MappingMismatch=>
                    "workbench.inventory.reason.invalid-material",
                _=>"workbench.inventory.reason.unsupported-item"
            };
            return new(true,false,false,reason,reason);
        }

        bool supportsExperimental=SupportsExperimentalPlant(catalog,speciesId!,out bool isSeedlingForSpecies);
        bool isSeedling=isSeedlingForSpecies&&bindings.Any(binding=>
            binding.Role==SeedlingRole&&
            string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal));
        bool hasHarvest=bindings.Any(binding=>
            binding.Role==MaterialRoles.Harvest&&
            string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal));
        bool hasSeed=bindings.Any(binding=>
            binding.Role==MaterialRoles.Seed&&
            string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal));

        bool canParent=supportsExperimental&&isSeedling;
        string? parentReason=null;
        if(!canParent)
        {
            parentReason=!supportsExperimental?"workbench.error.unsupported_species":
                !isSeedling?"workbench.error.seedling_required":
                "workbench.inventory.reason.invalid-material";
        }

        bool canNursery=false;
        string? nurseryReason=null;
        if(!supportsExperimental)
            nurseryReason="workbench.error.unsupported_species";
        else if(isSeedling)
            nurseryReason="workbench.error.harvest_required";
        else if(!hasHarvest)
            nurseryReason="workbench.error.harvest_required";
        else if(hasSeed)
            // 兼用种子物品需要 Host 收获事务回执证明收获角色；Base 公共只读接口无法核验回执，界面保守禁用，由 Host 保持最终权威。
            nurseryReason="workbench.error.harvest_role_unproven";
        else if(query==null)
            nurseryReason="workbench.error.unavailable";
        else
        {
            try
            {
                bool validRecord=query.Validate(material!.Record).Count==0;
                bool viable=validRecord&&query.AssessDevelopment(material.Record).Viable;
                if(viable)canNursery=true;
                else nurseryReason="workbench.error.harvest_not_viable";
            }
            catch(Exception)
            {
                nurseryReason="workbench.error.harvest_not_viable";
            }
        }

        return new(true,canNursery,canParent,
            canNursery?null:nurseryReason??"workbench.inventory.reason.invalid-material",
            canParent?null:parentReason??"workbench.inventory.reason.invalid-material");
    }

    /// <summary>评估种质资源库背包物品资格；与 Host 存入规则保持一致且不把未绑定普通物品列为候选。</summary>
    internal static GeneBankItemEligibility EvaluateGeneBankItem(GeneticsCatalog? catalog,
        HostMaterialEntityLookup? lookup,string? qualifiedItemId,int quantity)
    {
        lookup??=new HostMaterialEntityLookup(HostMaterialLookupStatus.Unavailable);
        SpeciesBinding[] bindings=FindBindings(catalog,qualifiedItemId);
        bool isBlankCarrier=IsCarrierItem(catalog,qualifiedItemId,blank:true);
        bool isLoadedCarrier=IsCarrierItem(catalog,qualifiedItemId,blank:false);
        bool isSeedlingMapping=bindings.Any(binding=>binding.Role==SeedlingRole);
        bool bindingRelated=bindings.Length>0;
        bool invalidMaterialStatus=lookup.Status is HostMaterialLookupStatus.InvalidBinding or
            HostMaterialLookupStatus.ForeignSave or HostMaterialLookupStatus.MissingMaterial or
            HostMaterialLookupStatus.InactiveMaterial or HostMaterialLookupStatus.QuantityMismatch or
            HostMaterialLookupStatus.MappingMismatch;
        if(!bindingRelated&&!isBlankCarrier&&!isLoadedCarrier&&!invalidMaterialStatus&&
            lookup.Status!=HostMaterialLookupStatus.Available)
            return new(false,false,null);
        if(catalog==null)
            return new(true,false,"bank.inventory.reason.unavailable");
        if(lookup.Resolved)
        {
            TrackedMaterial? material=lookup.Material;
            string? speciesId=lookup.SpeciesId??material?.Record?.Material?.Identity.SpeciesId;
            bool individual=material?.Record?.Material?.Kind==GeneticMaterialKind.Individual;
            bool active=material?.State=="core.active";
            bool itemKind=lookup.EntityKind==HostMaterialEntityKind.Item;
            bool plantRole=string.Equals(lookup.Role,MaterialRoles.Plant,StringComparison.Ordinal);
            bool hasItemMapping=!string.IsNullOrWhiteSpace(speciesId)&&bindings.Any(binding=>
                binding.Role==MaterialRoles.Item&&
                string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal));
            if(!itemKind||plantRole||isSeedlingMapping)
                return new(true,false,isSeedlingMapping||isLoadedCarrier
                    ?"bank.inventory.reason.seedling-not-allowed":"bank.inventory.reason.plant-not-allowed");
            if(!individual)
                return new(true,false,"bank.inventory.reason.not-individual");
            if(!active)
                return new(true,false,"bank.inventory.reason.inactive");
            if(quantity<1||!hasItemMapping)
                return new(true,false,"bank.inventory.reason.unsupported-item");
            return new(true,true,null);
        }
        if(invalidMaterialStatus)
            return new(true,false,"bank.inventory.reason.invalid-material");
        if(lookup.Status==HostMaterialLookupStatus.Unbound)
        {
            if(isBlankCarrier)
                return new(true,false,"bank.inventory.reason.blank-carrier");
            if(isLoadedCarrier)
                return new(true,false,"bank.inventory.reason.carrier-unavailable");
            if(bindingRelated)
                return new(true,false,"bank.inventory.reason.not-bound");
            return new(false,false,null);
        }
        return new(true,false,"bank.inventory.reason.unavailable");
    }

    private static SpeciesBinding[] FindBindings(GeneticsCatalog? catalog,string? qualifiedItemId)
    {
        if(catalog?.Bindings==null||string.IsNullOrWhiteSpace(qualifiedItemId))return Array.Empty<SpeciesBinding>();
        return catalog.Bindings.Where(binding=>binding!=null&&
                string.Equals(binding.AdapterId,AdapterId,StringComparison.Ordinal)&&
                string.Equals(binding.ObjectId,qualifiedItemId,StringComparison.Ordinal)&&
                binding.CarrierDefinitionId==null)
            .ToArray();
    }

    private static string? UniqueSpecies(IReadOnlyList<SpeciesBinding> bindings)
    {
        string[] species=bindings.Select(binding=>binding.SpeciesId)
            .Where(id=>!string.IsNullOrWhiteSpace(id)).Distinct(StringComparer.Ordinal).ToArray();
        return species.Length==1?species[0]:null;
    }

    private static bool IsCarrierItem(GeneticsCatalog? catalog,string? qualifiedItemId,bool blank)
    {
        if(catalog?.InheritanceCarriers==null||string.IsNullOrWhiteSpace(qualifiedItemId))return false;
        return catalog.InheritanceCarriers.Any(carrier=>carrier!=null&&
            string.Equals(blank?carrier.BlankResourceId:carrier.ResourceId,qualifiedItemId,StringComparison.Ordinal));
    }

    private static bool SupportsExperimentalPlant(GeneticsCatalog catalog,string speciesId,out bool isSeedlingForSpecies)
    {
        isSeedlingForSpecies=false;
        if(string.IsNullOrWhiteSpace(speciesId)||catalog.Bindings==null||catalog.ReproductionRules==null)
            return false;
        bool sexual=catalog.ReproductionRules.Any(rule=>rule!=null&&
            string.Equals(rule.SpeciesId,speciesId,StringComparison.Ordinal)&&
            rule.Mode is ReproductionMode.SelfFertilization or ReproductionMode.CrossFertilization);
        if(!sexual)return false;
        SpeciesBinding[] all=catalog.Bindings.Where(binding=>binding!=null&&
            string.Equals(binding.AdapterId,AdapterId,StringComparison.Ordinal)&&
            binding.CarrierDefinitionId==null).ToArray();
        HashSet<string> seedlingObjectIds=new(all.Where(binding=>binding.Role==SeedlingRole&&
            !string.IsNullOrWhiteSpace(binding.SpeciesId)&&!string.IsNullOrWhiteSpace(binding.ObjectId))
            .Select(binding=>binding.ObjectId),StringComparer.Ordinal);
        string[] speciesSeedlings=all.Where(binding=>binding.Role==SeedlingRole&&
                string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal)&&
                !string.IsNullOrWhiteSpace(binding.ObjectId))
            .Select(binding=>binding.ObjectId).Distinct(StringComparer.Ordinal).ToArray();
        if(speciesSeedlings.Length!=1||!speciesSeedlings[0].StartsWith("(O)",StringComparison.Ordinal))
            return false;
        string unqualified=speciesSeedlings[0]["(O)".Length..];
        string[] plant=all.Where(binding=>binding.Role==MaterialRoles.Plant&&
                string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal)&&
                string.Equals(binding.ObjectId,unqualified,StringComparison.Ordinal))
            .Select(binding=>binding.ObjectId).Distinct(StringComparer.Ordinal).ToArray();
        if(plant.Length!=1)return false;
        string[] canonicalSeeds=all.Where(binding=>binding.Role==MaterialRoles.Seed&&
                string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal)&&
                !seedlingObjectIds.Contains(binding.ObjectId))
            .Select(binding=>binding.ObjectId).Distinct(StringComparer.Ordinal).ToArray();
        if(canonicalSeeds.Length!=1)return false;
        isSeedlingForSpecies=true;
        return true;
    }
}
