using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>
/// 抗逆性状的统一玩家展示：所有阈值与收益判定均调用 CropResistanceRules/Host 纯规则，
/// 按四档科研权限决定是否展示数值收益、育种潜力和下一阈值，绝不在 UI 中另行判定或四舍五入。
/// </summary>
internal static class CropResistancePresentation
{
    private static readonly HostCropSeason[] SeasonOrder=
    {
        HostCropSeason.Spring,HostCropSeason.Summer,HostCropSeason.Fall,HostCropSeason.Winter
    };

    /// <summary>为材料/品种/种质库详情构建抗逆收益与育种潜力段落；缺少原版季节数据或权限不足时返回空。</summary>
    internal static IReadOnlyList<PresentationSection> BuildMaterialSections(GeneticRecord record,
        GenomeSchema? schema,SpeciesDefinition? species,GeneticsCatalog? catalog,
        IReadOnlyList<PhenotypeEffect>? effects,ResearchDifficulty difficulty,GeneticsBrowserText text,
        IReadOnlyList<HostCropSeason>? nativeSeasons)
    {
        if(nativeSeasons==null||nativeSeasons.Count==0||record.Material==null||
            record.Material.Kind!=GeneticMaterialKind.Individual||
            !GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.PhenotypeValues))return Array.Empty<PresentationSection>();
        var values=CropResistanceRules.ReadValues(effects);
        var sections=new List<PresentationSection>
        {
            new(text.Text("material.section.resistance"),
                BuildSeasonRows(values,nativeSeasons,text))
        };
        var potential=BuildPotentialRows(record,schema,species,catalog,values,nativeSeasons,difficulty,text);
        if(potential.Count>0)
            sections.Add(new(text.Text("material.section.resistance-potential"),potential));
        return sections.AsReadOnly();
    }

    /// <summary>抗逆效果的通用规则段（图鉴性状条目）；仅在允许查看性状条件的科研难度显示。</summary>
    internal static PresentationSection? BuildCodexRuleSection(SpeciesDefinition? species,
        HostCropEnvironmentPolicyDefinition? policy,GeneticInfoAccess access,GeneticsBrowserText text,
        IReadOnlyList<HostCropSeason>? nativeSeasons)
    {
        if(species==null||nativeSeasons==null||nativeSeasons.Count==0||
            !access.HasFlag(GeneticInfoAccess.TraitConditions))return null;
        var effective=policy!=null&&HostCropEnvironmentRules.IsValidPolicy(policy)
            ?policy:CropResistanceRules.OfficialPolicy;
        var native=HostCropEnvironmentRules.NativeMask(nativeSeasons);
        var rows=new List<PresentationRow>();
        foreach(var rule in effective.SeasonRules)
        {
            if((rule.NativeSeasons&native)==HostCropSeasonMask.None||
                (rule.TargetSeasons&native)!=HostCropSeasonMask.None)continue;
            foreach(var target in SeasonOrder)
            {
                if((rule.TargetSeasons&HostCropEnvironmentRules.MaskFor(target))==HostCropSeasonMask.None)continue;
                rows.Add(new(SeasonName(target,text),
                    text.Format("resistance.rules.season",
                        CropResistanceRules.PercentText(rule.GrowthThreshold),
                        CropResistanceRules.PercentText(rule.PlantingThreshold),
                        RequiredName(rule.RequiredTolerances,text))));
            }
        }
        if(effective.DroughtProtectionRules.Count>0)
        {
            string protections=string.Join(text.Text("tooltip.separator"),
                effective.DroughtProtectionRules.OrderBy(rule=>rule.MinimumResistance)
                    .Select(rule=>text.Format("resistance.rules.drought",
                        CropResistanceRules.PercentText(rule.MinimumResistance),
                        DaysText(rule.ProtectedDays,text))));
            rows.Add(new(text.EffectName(BaseOfficialContent.DroughtResistanceEffectId),protections));
        }
        return rows.Count==0?null:new(text.Text("codex.section.resistance-rules"),rows.AsReadOnly());
    }

    /// <summary>普通悬浮摘要中的简短抗性数字；只使用已按可见性过滤的表型行，不额外泄露信息。</summary>
    internal static string BuildHoverResistanceSummary(
        IReadOnlyList<CodexPresentation.VisiblePhenotypeRow>? details,GeneticsBrowserText text)
    {
        if(details==null||details.Count==0)return string.Empty;
        var parts=new List<string>();
        foreach(var definition in CropResistanceRules.Definitions)
        {
            var row=details.FirstOrDefault(item=>
                string.Equals(item.EffectId,definition.EffectId,StringComparison.Ordinal));
            if(row!=null)parts.Add(string.Concat(row.Label," ",row.Value));
        }
        return string.Join(text.Text("tooltip.separator"),parts);
    }

    /// <summary>
    /// 工程预览中基于 Host 权威表型投影生成抗逆收益摘要；只读取预测值，
    /// 不重新计算候选基因型，也不把配子本身误述为已表达植株能力。
    /// </summary>
    internal static string BuildEngineeringSummary(IReadOnlyList<HostEngineeringPhenotypeEffect>? effects,
        IReadOnlyList<HostCropSeason>? nativeSeasons,GeneticsBrowserText text)
    {
        if(effects==null||effects.Count==0||nativeSeasons==null||nativeSeasons.Count==0)return string.Empty;
        var values=new HostCropToleranceValues(
            EngineeringValue(effects,BaseOfficialContent.ColdResistanceEffectId),
            EngineeringValue(effects,BaseOfficialContent.HeatResistanceEffectId),
            EngineeringValue(effects,BaseOfficialContent.DroughtResistanceEffectId));
        if(values.ColdTolerance==null&&values.HeatTolerance==null&&values.DroughtTolerance==null)
            return string.Empty;
        var rows=BuildSeasonRows(values,nativeSeasons,text);
        return string.Join("\n",rows.Select(row=>string.Concat(row.Label,": ",row.Value)));
    }

    /// <summary>育种预测的亲本当前能力行；仅展示已可见表型值对应的实际能力，不把后代概率描述为既成能力。</summary>
    internal static IReadOnlyList<PresentationRow> BuildParentSummaryRows(GeneticRecord record,
        IReadOnlyList<PhenotypeEffect>? effects,ResearchDifficulty difficulty,GeneticsBrowserText text,
        IReadOnlyList<HostCropSeason>? nativeSeasons)
    {
        if(nativeSeasons==null||nativeSeasons.Count==0||record.Material==null||
            record.Material.Kind!=GeneticMaterialKind.Individual||
            !GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.PhenotypeValues))
            return Array.Empty<PresentationRow>();
        var values=CropResistanceRules.ReadValues(effects);
        var environmentLabel=text.Text("material.resistance.environment-label");
        return BuildSeasonRows(values,nativeSeasons,text)
            .Where(row=>!string.Equals(row.Label,environmentLabel,StringComparison.Ordinal)).ToArray();
    }

    /// <summary>易读的耐旱状态文本，供预览与详情共用。</summary>
    internal static string BuildDroughtText(HostCropToleranceValues values,GeneticsBrowserText text,
        HostCropEnvironmentPolicyDefinition? policy=null)
    {
        var effective=policy!=null&&HostCropEnvironmentRules.IsValidPolicy(policy)
            ?policy:CropResistanceRules.OfficialPolicy;
        double current=values.DroughtTolerance is double raw&&double.IsFinite(raw)?Math.Max(0,raw):0;
        string currentText=CropResistanceRules.PercentText(current);
        int days=HostCropEnvironmentRules.DroughtProtectionDays(effective,values);
        string status=days<=0
            ?text.Format("resistance.drought.none",currentText)
            :days==1
                ?text.Format("resistance.drought.one",currentText)
                :text.Format("resistance.drought.many",currentText,days.ToString(CultureInfo.InvariantCulture));
        var next=effective.DroughtProtectionRules
            .Where(rule=>rule.MinimumResistance>current)
            .OrderBy(rule=>rule.MinimumResistance).FirstOrDefault();
        if(next==null)return status;
        string points=CropResistanceRules.PointsText(next.MinimumResistance-current);
        string threshold=CropResistanceRules.PercentText(next.MinimumResistance);
        return status+(next.ProtectedDays==1
            ?text.Format("resistance.drought.next.one",threshold,points)
            :text.Format("resistance.drought.next.many",threshold,
                next.ProtectedDays.ToString(CultureInfo.InvariantCulture),points));
    }

    private static IReadOnlyList<PresentationRow> BuildSeasonRows(HostCropToleranceValues values,
        IReadOnlyList<HostCropSeason> nativeSeasons,GeneticsBrowserText text)
    {
        var policy=CropResistanceRules.OfficialPolicy;
        var native=HostCropEnvironmentRules.NativeMask(nativeSeasons);
        var grow=HostCropEnvironmentRules.AllowedSeasons(policy,nativeSeasons,values,false,false);
        var plant=HostCropEnvironmentRules.AllowedSeasons(policy,nativeSeasons,values,true,false);
        var rows=new List<PresentationRow>
        {
            new(text.Text("material.resistance.native"),SeasonList(native,text)),
            new(text.Text("material.resistance.grow"),SeasonList(grow,text)),
            new(text.Text("material.resistance.plant"),SeasonList(plant,text))
        };
        foreach(var target in SeasonOrder)
        {
            var targetBit=HostCropEnvironmentRules.MaskFor(target);
            if((native&targetBit)!=HostCropSeasonMask.None)continue;
            bool canGrow=(grow&targetBit)!=HostCropSeasonMask.None;
            bool canPlant=(plant&targetBit)!=HostCropSeasonMask.None;
            if(!canGrow)
            {
                var step=NextStep(native,target,policy,values,false);
                if(step!=null)rows.Add(NextStepRow(target,false,step.Value,text));
            }
            if(!canPlant)
            {
                var step=NextStep(native,target,policy,values,true);
                if(step!=null)rows.Add(NextStepRow(target,true,step.Value,text));
            }
        }
        rows.Add(new(text.Text("material.resistance.environment-label"),
            text.Text("material.resistance.environment-note")));
        rows.Add(new(text.EffectName(BaseOfficialContent.DroughtResistanceEffectId),
            BuildDroughtText(values,text,policy)));
        return rows.AsReadOnly();
    }

    private static (HostCropSeasonExtensionRule Rule,double Current,double Improvement)? NextStep(
        HostCropSeasonMask native,HostCropSeason target,HostCropEnvironmentPolicyDefinition policy,
        HostCropToleranceValues values,bool planting)
    {
        var targetMask=HostCropEnvironmentRules.MaskFor(target);
        (HostCropSeasonExtensionRule Rule,double Current,double Improvement)? best=null;
        foreach(var rule in policy.SeasonRules)
        {
            if((rule.NativeSeasons&native)==HostCropSeasonMask.None||
                (rule.TargetSeasons&targetMask)==HostCropSeasonMask.None)continue;
            double threshold=planting?rule.PlantingThreshold:rule.GrowthThreshold;
            double current=RequiredValue(values,rule.RequiredTolerances);
            double improvement=threshold-current;
            if(improvement<=0)continue;
            if(best==null||improvement<best.Value.Improvement)
                best=(rule,current,improvement);
        }
        return best;
    }

    private static PresentationRow NextStepRow(HostCropSeason target,bool planting,
        (HostCropSeasonExtensionRule Rule,double Current,double Improvement) step,GeneticsBrowserText text)
    {
        string capability=text.Format(planting
            ?"material.resistance.capability.plant":"material.resistance.capability.grow",SeasonName(target,text));
        string label=text.Format("material.resistance.next-label",
            RequiredName(step.Rule.RequiredTolerances,text),capability);
        string value=text.Format("material.resistance.next-value",
            CropResistanceRules.PointsText(step.Improvement),
            CropResistanceRules.PercentText(step.Current),
            CropResistanceRules.PercentText(planting?step.Rule.PlantingThreshold:step.Rule.GrowthThreshold));
        return new(label,value);
    }

    private static IReadOnlyList<PresentationRow> BuildPotentialRows(GeneticRecord record,GenomeSchema? schema,
        SpeciesDefinition? species,GeneticsCatalog? catalog,HostCropToleranceValues values,
        IReadOnlyList<HostCropSeason> nativeSeasons,ResearchDifficulty difficulty,GeneticsBrowserText text)
    {
        var access=GeneticsVisibility.AccessFor(difficulty);
        if(schema==null||species==null||catalog==null||
            !access.HasFlag(GeneticInfoAccess.ActualGenotype)||
            !access.HasFlag(GeneticInfoAccess.ActualAlleles))
            return new[]{new PresentationRow(text.Text("material.resistance.potential-field"),
                text.Text("codex.state.restricted"))};
        IReadOnlyList<GenotypeGeneEntry> genes;
        if(!CodexPresentation.TryGetActualGenes(record,out genes,preservePhase:false))
            return new[]{new PresentationRow(text.Text("material.resistance.potential-field"),
                text.Text("codex.state.unknown"))};
        var present=genes.Select(gene=>gene.LocusId).ToHashSet(StringComparer.Ordinal);
        bool gameteEngineering=catalog.Bindings.Any(binding=>binding!=null&&
            binding.AdapterId=="stardew"&&binding.Role=="gamete"&&
            string.Equals(binding.SpeciesId,species.Id,StringComparison.Ordinal)&&
            binding.CarrierDefinitionId==null);
        var native=HostCropEnvironmentRules.NativeMask(nativeSeasons);
        var rows=new List<PresentationRow>();
        foreach(var definition in CropResistanceRules.Definitions)
        {
            bool hasLocus=present.Contains(definition.LocusId);
            bool schemaHasLocus=schema.Loci.Any(locus=>
                string.Equals(locus.Id,definition.LocusId,StringComparison.Ordinal));
            double? numeric=CropResistanceRules.ValueFor(values,definition);
            string key;
            if(!hasLocus)
            {
                key=!schemaHasLocus
                    ?"resistance.potential.missing-schema"
                    :gameteEngineering
                        ?"resistance.potential.missing-engineering"
                        :"resistance.potential.missing-no-gamete";
            }
            else if(numeric is not double value||!double.IsFinite(value)||value<=0)
                key="resistance.potential.present-silent";
            else
            {
                double? minimum=definition.IsDrought
                    ?CropResistanceRules.OfficialPolicy.DroughtProtectionRules
                        .OrderBy(rule=>rule.MinimumResistance)
                        .Select(rule=>(double?)rule.MinimumResistance).FirstOrDefault()
                    :CropResistanceRules.MinimumGrowthThreshold(definition,native);
                if(minimum.HasValue&&value<minimum.Value)
                    key="resistance.potential.present-below";
                else if(!minimum.HasValue&&!definition.IsDrought)
                    key="resistance.potential.present-no-benefit";
                else key="resistance.potential.present-effective";
            }
            rows.Add(new(text.EffectName(definition.EffectId),text.Text(key)));
        }
        return rows.AsReadOnly();
    }

    private static double? EngineeringValue(IReadOnlyList<HostEngineeringPhenotypeEffect> effects,string effectId)
    {
        var match=effects.FirstOrDefault(effect=>effect!=null&&
            string.Equals(effect.EffectId,effectId,StringComparison.Ordinal));
        return match?.After is {Blocked:false,NumericValue:double value}&&double.IsFinite(value)
            ?value:null;
    }

    private static double RequiredValue(HostCropToleranceValues values,HostCropToleranceKind required)
    {
        double cold=values.ColdTolerance is double c&&double.IsFinite(c)?c:0;
        double heat=values.HeatTolerance is double h&&double.IsFinite(h)?h:0;
        return required switch
        {
            HostCropToleranceKind.Cold=>cold,
            HostCropToleranceKind.Heat=>heat,
            HostCropToleranceKind.Cold|HostCropToleranceKind.Heat=>Math.Max(cold,heat),
            _=>0
        };
    }

    private static string RequiredName(HostCropToleranceKind kind,GeneticsBrowserText text)=>
        kind switch
        {
            HostCropToleranceKind.Cold=>text.EffectName(BaseOfficialContent.ColdResistanceEffectId),
            HostCropToleranceKind.Heat=>text.EffectName(BaseOfficialContent.HeatResistanceEffectId),
            HostCropToleranceKind.Cold|HostCropToleranceKind.Heat=>text.Text("resistance.kind.cold_heat"),
            _=>text.Text("resistance.kind.unknown")
        };

    private static string SeasonName(HostCropSeason season,GeneticsBrowserText text)=>text.Text(season switch
    {
        HostCropSeason.Spring=>"season.spring",
        HostCropSeason.Summer=>"season.summer",
        HostCropSeason.Fall=>"season.fall",
        _=>"season.winter"
    });

    private static string SeasonList(HostCropSeasonMask mask,GeneticsBrowserText text)
    {
        var names=new List<string>();
        foreach(var season in SeasonOrder)
            if((mask&HostCropEnvironmentRules.MaskFor(season))!=HostCropSeasonMask.None)
                names.Add(SeasonName(season,text));
        return names.Count==0?text.Text("codex.value.none"):
            string.Join(text.Text("tooltip.separator"),names);
    }

    private static string DaysText(int days,GeneticsBrowserText text)=>
        days==1?text.Text("resistance.rules.day.one"):
            text.Format("resistance.rules.day.many",days.ToString(CultureInfo.InvariantCulture));
}
