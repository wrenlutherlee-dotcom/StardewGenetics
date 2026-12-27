using System.Globalization;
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
    internal const string EngineeringExtractionGoldFeeRuleId=BaseRulePrefix+"engineering.extraction.gold_fee";
    internal const string EngineeringEditGoldFeeRuleId=BaseRulePrefix+"engineering.gene_editing.gold_fee";
    internal const string EngineeringEditSurchargeRuleId=BaseRulePrefix+"engineering.gene_editing.modification_surcharge";
    internal const string EngineeringExtractionUnlockId=BaseRulePrefix+"engineering.unlock.extraction";
    internal const string EngineeringEditUnlockId=BaseRulePrefix+"engineering.unlock.gene_editing";
    internal const string NurseryUnlockId=BaseRulePrefix+"breeding.unlock.nursery";
    internal const string HybridizationUnlockId=BaseRulePrefix+"breeding.unlock.artificial_hybridization";
    internal const string BatchClaimUnlockId=BaseRulePrefix+"breeding.unlock.batch_claim";
    internal const string UprootUnlockId=BaseRulePrefix+"breeding.unlock.uproot";
    internal const string ExperimentalPlantingUnlockId=BaseRulePrefix+"breeding.unlock.experimental_planting";
    internal const string BreederNurseryFeePolicyId=PolicyPrefix+"breeder.nursery_fee";
    internal const string BreederHybridizationFeePolicyId=PolicyPrefix+"breeder.hybridization_fee";
    internal const string PropagationClonalOutputPolicyId=PolicyPrefix+"propagation_expert.clonal_output";
    internal const string PropagationNurseryResourcePolicyId=PolicyPrefix+"propagation_expert.nursery_resource";
    internal const string GeneEngineerExtractionFeePolicyId=PolicyPrefix+"gene_engineer.extraction_fee";
    internal const string GeneEngineerEditFeePolicyId=PolicyPrefix+"gene_engineer.gene_editing_fee";

    internal const string RuleNurseryGoldNameKey="gameplay.rule.nursery.gold_fee";
    internal const string RuleNurseryConsumptionNameKey="gameplay.rule.nursery.material_consumption";
    internal const string RuleNurseryOutputNameKey="gameplay.rule.nursery.output_quantity";
    internal const string RuleHybridizationGoldNameKey="gameplay.rule.hybridization.gold_fee";
    internal const string RuleEngineeringExtractionGoldNameKey="gameplay.rule.engineering.extraction.gold_fee";
    internal const string RuleEngineeringEditGoldNameKey="gameplay.rule.engineering.gene_editing.gold_fee";
    internal const string RuleEngineeringEditSurchargeNameKey="gameplay.rule.engineering.gene_editing.modification_surcharge";
    internal const string RuleEngineeringExtractionUnlockNameKey="gameplay.rule.engineering.unlock.extraction";
    internal const string RuleEngineeringEditUnlockNameKey="gameplay.rule.engineering.unlock.gene_editing";
    internal const string RuleNurseryUnlockNameKey="gameplay.rule.breeding.unlock.nursery";
    internal const string RuleHybridizationUnlockNameKey="gameplay.rule.breeding.unlock.artificial_hybridization";
    internal const string RuleBatchClaimUnlockNameKey="gameplay.rule.breeding.unlock.batch_claim";
    internal const string RuleUprootUnlockNameKey="gameplay.rule.breeding.unlock.uproot";
    internal const string RuleExperimentalPlantingUnlockNameKey="gameplay.rule.breeding.unlock.experimental_planting";
    internal const string BreederNurseryFeeNameKey="gameplay.policy.breeder.nursery_fee.name";
    internal const string BreederNurseryFeeDescriptionKey="gameplay.policy.breeder.nursery_fee.description";
    internal const string BreederHybridizationFeeNameKey="gameplay.policy.breeder.hybridization_fee.name";
    internal const string BreederHybridizationFeeDescriptionKey="gameplay.policy.breeder.hybridization_fee.description";
    internal const string PropagationClonalOutputNameKey="gameplay.policy.propagation_expert.clonal_output.name";
    internal const string PropagationClonalOutputDescriptionKey="gameplay.policy.propagation_expert.clonal_output.description";
    internal const string PropagationNurseryResourceNameKey="gameplay.policy.propagation_expert.nursery_resource.name";
    internal const string PropagationNurseryResourceDescriptionKey="gameplay.policy.propagation_expert.nursery_resource.description";
    internal const string GeneEngineerExtractionFeeNameKey="gameplay.policy.gene_engineer.extraction_fee.name";
    internal const string GeneEngineerExtractionFeeDescriptionKey="gameplay.policy.gene_engineer.extraction_fee.description";
    internal const string GeneEngineerEditFeeNameKey="gameplay.policy.gene_engineer.gene_editing_fee.name";
    internal const string GeneEngineerEditFeeDescriptionKey="gameplay.policy.gene_engineer.gene_editing_fee.description";
    internal const string ProfessionRequiredReasonKey="gameplay.policy.reason.profession_required";
    internal const string ProfessionRequiredReasonFallback="Requires the {0} profession.";
    internal const string BreederProfessionNameKey="skill.genetics.profession.breeder.name";
    internal const string PropagationExpertProfessionNameKey="skill.genetics.profession.propagation_expert.name";
    internal const string GeneEngineerProfessionNameKey="skill.genetics.profession.gene_engineer.name";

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
                localize(RuleHybridizationGoldNameKey)),
            new HostGameplayBaseRuleDefinition(EngineeringExtractionGoldFeeRuleId,HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                config.ExtractionFee,localize(RuleEngineeringExtractionGoldNameKey),1,
                localize(RuleEngineeringExtractionGoldNameKey)),
            new HostGameplayBaseRuleDefinition(EngineeringEditGoldFeeRuleId,HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.GeneEditing),
                config.GeneEditingFee,localize(RuleEngineeringEditGoldNameKey),1,
                localize(RuleEngineeringEditGoldNameKey)),
            new HostGameplayBaseRuleDefinition(EngineeringEditSurchargeRuleId,
                HostGameplayPolicyKind.ModificationSurcharge,
                new HostGameplayPolicyScope(HostGameplayOperationKind.GeneEditing),
                config.GeneEditingModificationSurcharge,localize(RuleEngineeringEditSurchargeNameKey),1,
                localize(RuleEngineeringEditSurchargeNameKey))
        };
    }

    /// <summary>B6.3 工程操作解锁所需技能等级：提取与制备 Lv.5，精准编辑 Lv.8；无效配置回退官方默认。</summary>
    internal static int RequiredEngineeringLevel(BreedingContentPack? breeding,HostEngineeringOperation operation)
    {
        var config=breeding!=null&&breeding.Valid()?breeding:BaseBreedingConfig.Default();
        return TechnologyUnlockResolver.ConfiguredLevel(config.Progression,
            HostEngineeringOperationTaxonomy.IsAdvancedGamete(operation)||
            operation==HostEngineeringOperation.GeneEditing
                ?TechnologyKey.GeneEngineeringAdvanced
                :TechnologyKey.GeneEngineeringBasic);
    }

    internal static bool Register(IGeneticsHostPolicyRegistry? registry,BreedingContentPack? breeding,
        GeneticsSkillConfig? skill,Func<HostGameplayPolicyContext,string,bool>? hasProfession,
        Func<string,string>? localize=null,Func<HostEngineeringUnlockContext,int?>? skillLevelProvider=null,
        Func<BreedingContentPack?>? liveConfigProvider=null,
        Func<HostGameplayPolicyContext,int?>? gameplaySkillLevelProvider=null)
    {
        if(registry==null||hasProfession==null)return false;
        var config=breeding!=null&&breeding.Valid()?breeding:BaseBreedingConfig.Default();
        var skillConfig=skill!=null&&skill.Valid()?skill:GeneticsSkillConfig.Default();
        var effects=skillConfig.Effects;
        localize??=(key=>key);
        BreedingContentPack EffectiveLiveConfig()
        {
            var live=liveConfigProvider?.Invoke();
            return live!=null&&live.Valid()?live:config;
        }
        int? ReadGameplaySkillLevel(HostGameplayPolicyContext context)
        {
            if(gameplaySkillLevelProvider!=null)return gameplaySkillLevelProvider(context);
            return skillLevelProvider?.Invoke(new HostEngineeringUnlockContext(context.PlayerId,context.SaveId,
                HostEngineeringOperation.Extraction,null,null,null,null,null,context.GameDay,context.TimeOfDay,
                context.Season));
        }
        bool RegisterGameplayUnlockRule(HostGameplayOperationKind operation,TechnologyKey key,string id,
            string nameKey)
        {
            string name=localize(nameKey);
            return registry.RegisterGameplayUnlock(
                new HostGameplayUnlockDefinition(id,new HostGameplayPolicyScope(operation),name,1,name),
                context=>EvaluateGameplayUnlock(context,operation,key,EffectiveLiveConfig().Progression,
                    ReadGameplaySkillLevel))==HostGameplayPolicyRegistrationStatus.Registered;
        }

        // 先注册全部工程与育种玩法解锁规则；任一失败时不注册费用基础规则，Host 将因 BaseMissing 拒绝工程操作，
        // 避免部分注册失败后缺失解锁规则而绕过 Base 解锁。Host 无 Base 的第三方“无规则默认开放”语义不变。
        bool extractionUnlock=registry.RegisterEngineeringUnlock(
            new HostEngineeringUnlockDefinition(EngineeringExtractionUnlockId,
                new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                localize(RuleEngineeringExtractionUnlockNameKey),1,
                localize(RuleEngineeringExtractionUnlockNameKey)),
            context=>EvaluateEngineeringUnlock(context,HostEngineeringOperation.Extraction,
                RequiredEngineeringLevel(EffectiveLiveConfig(),HostEngineeringOperation.Extraction),
                skillLevelProvider))
            ==HostGameplayPolicyRegistrationStatus.Registered;
        if(!extractionUnlock)return false;
        bool editUnlock=registry.RegisterEngineeringUnlock(
            new HostEngineeringUnlockDefinition(EngineeringEditUnlockId,
                new HostGameplayPolicyScope(HostGameplayOperationKind.GeneEditing),
                localize(RuleEngineeringEditUnlockNameKey),1,
                localize(RuleEngineeringEditUnlockNameKey)),
            context=>EvaluateEngineeringUnlock(context,HostEngineeringOperation.GeneEditing,
                RequiredEngineeringLevel(EffectiveLiveConfig(),HostEngineeringOperation.GeneEditing),
                skillLevelProvider))
            ==HostGameplayPolicyRegistrationStatus.Registered;
        if(!editUnlock)return false;
        if(!RegisterGameplayUnlockRule(HostGameplayOperationKind.Nursery,TechnologyKey.BreedingWorkbench,
                NurseryUnlockId,RuleNurseryUnlockNameKey))return false;
        if(!RegisterGameplayUnlockRule(HostGameplayOperationKind.ArtificialHybridization,
                TechnologyKey.ArtificialHybridization,HybridizationUnlockId,RuleHybridizationUnlockNameKey))return false;
        if(!RegisterGameplayUnlockRule(HostGameplayOperationKind.BatchClaim,TechnologyKey.ArtificialHybridization,
                BatchClaimUnlockId,RuleBatchClaimUnlockNameKey))return false;
        if(!RegisterGameplayUnlockRule(HostGameplayOperationKind.UprootPlant,TechnologyKey.BreedingWorkbench,
                UprootUnlockId,RuleUprootUnlockNameKey))return false;
        if(!RegisterGameplayUnlockRule(HostGameplayOperationKind.ExperimentalPlanting,
                TechnologyKey.BreedingWorkbench,ExperimentalPlantingUnlockId,
                RuleExperimentalPlantingUnlockNameKey))return false;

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
        decimal engineeringCostMultiplier=ToHostMultiplier(effects.GeneEngineeringCostMultiplier,
            GeneticsProfessionEffectConfig.MinimumCostMultiplier,GeneticsProfessionEffectConfig.MaximumCostMultiplier);
        string SafeLocalize(string key,string fallback)
        {
            string value=localize(key);
            return string.IsNullOrWhiteSpace(value)||string.Equals(value,key,StringComparison.Ordinal)||
                value.StartsWith("(no translation:",StringComparison.Ordinal)?fallback:value;
        }
        string InactiveProfessionReason(string professionNameKey,string professionKey)
        {
            string template=SafeLocalize(ProfessionRequiredReasonKey,ProfessionRequiredReasonFallback);
            try{return string.Format(CultureInfo.InvariantCulture,template,SafeLocalize(professionNameKey,professionKey));}
            catch(FormatException){return template;}
        }
        string breederInactiveReason=InactiveProfessionReason(BreederProfessionNameKey,"Breeder");
        string propagationInactiveReason=InactiveProfessionReason(PropagationExpertProfessionNameKey,
            "Propagation Expert");
        string geneEngineerInactiveReason=InactiveProfessionReason(GeneEngineerProfessionNameKey,"Gene Engineer");

        HostGameplayPolicyAdjustment BreederAdjustment(HostGameplayPolicyContext context)=>
            hasProfession(context,"breeder")
                ?new HostGameplayPolicyAdjustment(costMultiplier,true)
                :new HostGameplayPolicyAdjustment(1m,false,breederInactiveReason);
        HostGameplayPolicyAdjustment PropagationOutputAdjustment(HostGameplayPolicyContext context)=>
            hasProfession(context,"propagation_expert")
                ?new HostGameplayPolicyAdjustment(propagationMultiplier,true)
                :new HostGameplayPolicyAdjustment(1m,false,propagationInactiveReason);
        HostGameplayPolicyAdjustment PropagationResourceAdjustment(HostGameplayPolicyContext context)=>
            hasProfession(context,"propagation_expert")
                ?new HostGameplayPolicyAdjustment(nurseryResourceMultiplier,true)
                :new HostGameplayPolicyAdjustment(1m,false,propagationInactiveReason);
        HostGameplayPolicyAdjustment GeneEngineerAdjustment(HostGameplayPolicyContext context)=>
            hasProfession(context,"gene_engineer")
                ?new HostGameplayPolicyAdjustment(engineeringCostMultiplier,true)
                :new HostGameplayPolicyAdjustment(1m,false,geneEngineerInactiveReason);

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
        success&=registry.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(GeneEngineerExtractionFeePolicyId,
                HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                localize(GeneEngineerExtractionFeeNameKey),1,
                localize(GeneEngineerExtractionFeeDescriptionKey)),
            GeneEngineerAdjustment)==HostGameplayPolicyRegistrationStatus.Registered;
        success&=registry.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(GeneEngineerEditFeePolicyId,
                HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.GeneEditing),
                localize(GeneEngineerEditFeeNameKey),1,
                localize(GeneEngineerEditFeeDescriptionKey)),
            GeneEngineerAdjustment)==HostGameplayPolicyRegistrationStatus.Registered;
        return success;
    }

    /// <summary>
    /// 工程解锁判定（fail-closed）：技能提供器缺失/异常/返回非法等级、上下文操作不匹配或等级不足均拒绝；
    /// 不读取客户端 UI 声明，等级由 Base 经唯一 SpaceCore 适配边界按 Host 上下文玩家读取。
    /// </summary>
    internal static bool EvaluateEngineeringUnlock(HostEngineeringUnlockContext? context,
        HostEngineeringOperation operation,int requiredLevel,Func<HostEngineeringUnlockContext,int?>? skillLevelProvider)
    {
        if(context==null||!Enum.IsDefined(typeof(HostEngineeringOperation),context.Operation)||
            !Enum.IsDefined(typeof(HostEngineeringOperation),operation)||string.IsNullOrWhiteSpace(context.SaveId)||
            requiredLevel<0||requiredLevel>GeneticsSkillConfig.MaximumLevel||skillLevelProvider==null)return false;
        bool wantsAdvanced=operation==HostEngineeringOperation.GeneEditing||
            HostEngineeringOperationTaxonomy.IsAdvancedGamete(operation);
        bool actualAdvanced=context.Operation==HostEngineeringOperation.GeneEditing||
            HostEngineeringOperationTaxonomy.IsAdvancedGamete(context.Operation);
        if(wantsAdvanced!=actualAdvanced)return false;
        int? level;
        try{level=skillLevelProvider(context);}
        catch(Exception){return false;}
        return level is int value&&value>=requiredLevel&&value<=GeneticsSkillConfig.MaximumLevel;
    }

    /// <summary>
    /// Alpha.2 通用玩法解锁判定（fail-closed）：上下文/操作匹配、存档有效且技能提供器可用，
    /// 通过统一 TechnologyUnlockResolver 判定配置等级；未知/异常/越界/等级不足均拒绝。
    /// </summary>
    internal static bool EvaluateGameplayUnlock(HostGameplayPolicyContext? context,
        HostGameplayOperationKind operation,TechnologyKey key,ProgressionConfig? progression,
        Func<HostGameplayPolicyContext,int?>? skillLevelProvider)
    {
        if(context==null||!Enum.IsDefined(typeof(HostGameplayOperationKind),context.Operation)||
            context.Operation!=operation||string.IsNullOrWhiteSpace(context.SaveId)||skillLevelProvider==null)
            return false;
        int? level;
        try{level=skillLevelProvider(context);}
        catch(Exception){return false;}
        return TechnologyUnlockResolver.IsUnlocked(progression,level,key);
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
