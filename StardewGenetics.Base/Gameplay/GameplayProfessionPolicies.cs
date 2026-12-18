using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>
/// Base 官方玩法基础规则与职业调整策略的纯数据/纯计算注册契约：
/// 基础费用由 Base 最终配置决定并在启动窗口注册为 Host 权威基础规则；
/// 职业策略只读取 Host 权威上下文中的玩家身份并经可信回调确认真实 SpaceCore 职业状态，
/// 返回受约束倍率，不直接修改任何物品、金币、遗传材料或存档。
/// </summary>
internal static class GameplayProfessionPolicies
{
    internal const string BaseRulePrefix=BaseOfficialContent.OwnerId+".rule.";
    internal const string PolicyPrefix=BaseOfficialContent.OwnerId+".policy.";
    internal const string NurseryGoldFeeRuleId=BaseRulePrefix+"nursery.gold_fee";
    internal const string NurseryConsumptionRuleId=BaseRulePrefix+"nursery.material_consumption";
    internal const string NurseryOutputRuleId=BaseRulePrefix+"nursery.output_quantity";
    internal const string HybridizationGoldFeeRuleId=BaseRulePrefix+"hybridization.gold_fee";
    internal const string BreederNurseryFeePolicyId=PolicyPrefix+"breeder.nursery_fee";
    internal const string BreederHybridizationFeePolicyId=PolicyPrefix+"breeder.hybridization_fee";
    internal const string PropagationClonalOutputPolicyId=PolicyPrefix+"propagation_expert.clonal_output";
    internal const string PropagationNurseryResourcePolicyId=PolicyPrefix+"propagation_expert.nursery_resource";

    internal const string RuleNurseryGoldNameKey="gameplay.rule.nursery.gold_fee";
    internal const string RuleNurseryConsumptionNameKey="gameplay.rule.nursery.material_consumption";
    internal const string RuleNurseryOutputNameKey="gameplay.rule.nursery.output_quantity";
    internal const string RuleHybridizationGoldNameKey="gameplay.rule.hybridization.gold_fee";
    internal const string BreederNurseryFeeNameKey="gameplay.policy.breeder.nursery_fee.name";
    internal const string BreederNurseryFeeDescriptionKey="gameplay.policy.breeder.nursery_fee.description";
    internal const string BreederHybridizationFeeNameKey="gameplay.policy.breeder.hybridization_fee.name";
    internal const string BreederHybridizationFeeDescriptionKey="gameplay.policy.breeder.hybridization_fee.description";
    internal const string PropagationClonalOutputNameKey="gameplay.policy.propagation_expert.clonal_output.name";
    internal const string PropagationClonalOutputDescriptionKey="gameplay.policy.propagation_expert.clonal_output.description";
    internal const string PropagationNurseryResourceNameKey="gameplay.policy.propagation_expert.nursery_resource.name";
    internal const string PropagationNurseryResourceDescriptionKey="gameplay.policy.propagation_expert.nursery_resource.description";

    internal static decimal ToHostMultiplier(double value,double minimum,double maximum)
    {
        if(!double.IsFinite(value))return 1m;
        double clamped=Math.Clamp(value,minimum,maximum);
        return decimal.Round((decimal)clamped,4,MidpointRounding.AwayFromZero);
    }

    internal static IReadOnlyList<HostGameplayBaseRuleDefinition> BuildBaseRules(BreedingContentPack? breeding,
        Func<string,string>? localize=null)
    {
        var config=breeding!=null&&breeding.Valid()?breeding:BaseBreedingConfig.Default();
        localize??=(key=>key);
        return new[]
        {
            new HostGameplayBaseRuleDefinition(NurseryGoldFeeRuleId,HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.Nursery),config.NurseryFee,
                localize(RuleNurseryGoldNameKey),1,localize(RuleNurseryGoldNameKey)),
            new HostGameplayBaseRuleDefinition(NurseryConsumptionRuleId,HostGameplayPolicyKind.MaterialConsumption,
                new HostGameplayPolicyScope(HostGameplayOperationKind.Nursery),1,
                localize(RuleNurseryConsumptionNameKey),1,localize(RuleNurseryConsumptionNameKey)),
            new HostGameplayBaseRuleDefinition(NurseryOutputRuleId,HostGameplayPolicyKind.OutputQuantity,
                new HostGameplayPolicyScope(HostGameplayOperationKind.Nursery),1,
                localize(RuleNurseryOutputNameKey),1,localize(RuleNurseryOutputNameKey)),
            new HostGameplayBaseRuleDefinition(HybridizationGoldFeeRuleId,HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.ArtificialHybridization),
                config.HybridizationFee,localize(RuleHybridizationGoldNameKey),1,
                localize(RuleHybridizationGoldNameKey))
        };
    }

    internal static bool Register(IGeneticsHostPolicyRegistry? registry,BreedingContentPack? breeding,
        GeneticsSkillConfig? skill,Func<HostGameplayPolicyContext,string,bool>? hasProfession,
        Func<string,string>? localize=null)
    {
        if(registry==null||hasProfession==null)return false;
        var config=breeding!=null&&breeding.Valid()?breeding:BaseBreedingConfig.Default();
        var skillConfig=skill!=null&&skill.Valid()?skill:GeneticsSkillConfig.Default();
        var effects=skillConfig.Effects;
        localize??=(key=>key);
        bool success=true;
        foreach(var rule in BuildBaseRules(config,localize))
            success&=registry.RegisterBaseRule(rule)==HostGameplayPolicyRegistrationStatus.Registered;

        decimal costMultiplier=ToHostMultiplier(effects.TraditionalBreedingCostMultiplier,
            GeneticsProfessionEffectConfig.MinimumCostMultiplier,GeneticsProfessionEffectConfig.MaximumCostMultiplier);
        decimal propagationMultiplier=ToHostMultiplier(effects.PropagationEfficiencyMultiplier,
            GeneticsProfessionEffectConfig.MinimumEfficiencyMultiplier,
            GeneticsProfessionEffectConfig.MaximumEfficiencyMultiplier);
        decimal nurseryResourceMultiplier=ToHostMultiplier(effects.NurseryResourceCostMultiplier,
            GeneticsProfessionEffectConfig.MinimumCostMultiplier,GeneticsProfessionEffectConfig.MaximumCostMultiplier);

        HostGameplayPolicyAdjustment BreederAdjustment(HostGameplayPolicyContext context)=>
            hasProfession(context,"breeder")
                ?new HostGameplayPolicyAdjustment(costMultiplier,true)
                :new HostGameplayPolicyAdjustment(1m,false);
        HostGameplayPolicyAdjustment PropagationOutputAdjustment(HostGameplayPolicyContext context)=>
            hasProfession(context,"propagation_expert")
                ?new HostGameplayPolicyAdjustment(propagationMultiplier,true)
                :new HostGameplayPolicyAdjustment(1m,false);
        HostGameplayPolicyAdjustment PropagationResourceAdjustment(HostGameplayPolicyContext context)=>
            hasProfession(context,"propagation_expert")
                ?new HostGameplayPolicyAdjustment(nurseryResourceMultiplier,true)
                :new HostGameplayPolicyAdjustment(1m,false);

        success&=registry.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(BreederNurseryFeePolicyId,HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.Nursery),
                localize(BreederNurseryFeeNameKey),1,localize(BreederNurseryFeeDescriptionKey)),
            BreederAdjustment)==HostGameplayPolicyRegistrationStatus.Registered;
        success&=registry.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(BreederHybridizationFeePolicyId,HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.ArtificialHybridization),
                localize(BreederHybridizationFeeNameKey),1,localize(BreederHybridizationFeeDescriptionKey)),
            BreederAdjustment)==HostGameplayPolicyRegistrationStatus.Registered;
        success&=registry.RegisterOutputQuantityPolicy(
            new HostGameplayPolicyDefinition(PropagationClonalOutputPolicyId,
                HostGameplayPolicyKind.OutputQuantity,
                new HostGameplayPolicyScope(HostGameplayOperationKind.ClonalProduction),
                localize(PropagationClonalOutputNameKey),1,localize(PropagationClonalOutputDescriptionKey)),
            PropagationOutputAdjustment)==HostGameplayPolicyRegistrationStatus.Registered;
        success&=registry.RegisterMaterialConsumptionPolicy(
            new HostGameplayPolicyDefinition(PropagationNurseryResourcePolicyId,
                HostGameplayPolicyKind.MaterialConsumption,
                new HostGameplayPolicyScope(HostGameplayOperationKind.Nursery),
                localize(PropagationNurseryResourceNameKey),1,localize(PropagationNurseryResourceDescriptionKey)),
            PropagationResourceAdjustment)==HostGameplayPolicyRegistrationStatus.Registered;
        return success;
    }

    /// <summary>构造仅用于 Base 界面本地降级/测试的静态报价（无第三方策略时与宿主基础规则一致）。</summary>
    internal static HostGameplayQuote BuildNeutralQuote(HostGameplayOperationKind operation,int quantity,
        int nurseryFee,int hybridizationFee)
    {
        int fee=operation==HostGameplayOperationKind.Nursery?Math.Max(0,nurseryFee):Math.Max(0,hybridizationFee);
        int baseCost=fee*Math.Max(1,quantity);
        int? materialBase=operation==HostGameplayOperationKind.Nursery?quantity:null;
        int? outputBase=operation==HostGameplayOperationKind.Nursery?quantity:null;
        return new HostGameplayQuote(operation,Math.Max(1,quantity),fee,baseCost,baseCost,1m,
            materialBase,materialBase,1m,outputBase,outputBase,1m,Array.Empty<HostGameplayPolicyLine>());
    }
}
