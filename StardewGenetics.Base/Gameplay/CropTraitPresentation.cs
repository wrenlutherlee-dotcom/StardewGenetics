using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>
/// Alpha.5-D 持续收获与抗鸟害的统一玩家展示。只读取已按科研难度过滤的表型和实际材料，
/// 不修改遗传数据；所有数值收益、携带状态、再生周期和工程潜力均遵守四档可见性。
/// </summary>
internal static class CropTraitPresentation
{
    internal static IReadOnlyList<PresentationSection> BuildMaterialSections(GeneticRecord record,
        GenomeSchema? schema, SpeciesDefinition? species, GeneticsCatalog? catalog,
        IReadOnlyList<PhenotypeEffect>? effects, ResearchDifficulty difficulty,
        GeneticsBrowserText text, CropNativeTiming? timing)
    {
        if(record?.Material==null||record.Material.Kind!=GeneticMaterialKind.Individual||
            effects==null||schema==null||species==null||catalog==null||
            !GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.PhenotypeValues))
            return Array.Empty<PresentationSection>();
        var sections=new List<PresentationSection>();
        bool hasContinuous=schema.Loci.Any(locus=>
            string.Equals(locus.Id,BaseOfficialContent.ContinuousHarvestLocusId,StringComparison.Ordinal));
        bool hasBird=schema.Loci.Any(locus=>
            string.Equals(locus.Id,BaseOfficialContent.BirdResistanceLocusId,StringComparison.Ordinal));
        if(hasContinuous)
            sections.Add(new(text.Text("material.section.continuous-harvest"),
                BuildContinuousRows(record,schema,species,catalog,effects,difficulty,text,timing)));
        if(hasBird)
            sections.Add(new(text.Text("material.section.bird-resistance"),
                BuildBirdRows(record,schema,species,catalog,effects,difficulty,text)));
        return sections.AsReadOnly();
    }

    /// <summary>图鉴性状规则段；只显示规则，不显示任何材料个体或隐藏基因。</summary>
    internal static PresentationSection? BuildCodexRuleSection(GenomeSchema? schema,
        GeneticInfoAccess access,GeneticsBrowserText text)
    {
        if(schema==null||!access.HasFlag(GeneticInfoAccess.TraitConditions))return null;
        var rows=new List<PresentationRow>();
        if(schema.Loci.Any(locus=>string.Equals(locus.Id,
                BaseOfficialContent.ContinuousHarvestLocusId,StringComparison.Ordinal)))
            rows.Add(new(text.EffectName(BaseOfficialContent.ContinuousHarvestEffectId),
                text.Text("trait.continuous_harvest.rule")));
        if(schema.Loci.Any(locus=>string.Equals(locus.Id,
                BaseOfficialContent.BirdResistanceLocusId,StringComparison.Ordinal)))
            rows.Add(new(text.EffectName(BaseOfficialContent.BirdResistanceEffectId),
                text.Text("trait.bird_resistance.rule")));
        return rows.Count==0?null:new(text.Text("codex.section.crop-trait-rules"),rows.AsReadOnly());
    }

    /// <summary>普通悬浮摘要补充；只使用已经通过可见性过滤的表型行。</summary>
    internal static string BuildHoverSummary(IReadOnlyList<CodexPresentation.VisiblePhenotypeRow>? details,
        GeneticsBrowserText text)
    {
        if(details==null||details.Count==0)return string.Empty;
        var parts=new List<string>();
        foreach(string effectId in new[]{
                    BaseOfficialContent.ContinuousHarvestEffectId,
                    BaseOfficialContent.BirdResistanceEffectId})
        {
            var row=details.FirstOrDefault(item=>
                string.Equals(item.EffectId,effectId,StringComparison.Ordinal));
            if(row!=null)parts.Add(string.Concat(row.Label," ",row.Value));
        }
        return string.Join(text.Text("tooltip.separator"),parts);
    }

    /// <summary>育种预测的亲本当前能力；只展示已可见的表型和周期信息。</summary>
    internal static IReadOnlyList<PresentationRow> BuildParentSummaryRows(GeneticRecord record,
        IReadOnlyList<PhenotypeEffect>? effects,ResearchDifficulty difficulty,GeneticsBrowserText text,
        CropNativeTiming? timing)
    {
        if(record?.Material==null||record.Material.Kind!=GeneticMaterialKind.Individual||
            effects==null||!GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.PhenotypeValues))
            return Array.Empty<PresentationRow>();
        var rows=new List<PresentationRow>();
        rows.AddRange(BuildContinuousStateRows(effects,timing,text));
        rows.AddRange(BuildBirdStateRows(effects,text));
        return rows.AsReadOnly();
    }

    /// <summary>工程预览只读取 Host 权威表型投影；不重新计算候选，也不把配子展示为成株。</summary>
    internal static string BuildEngineeringSummary(IReadOnlyList<HostEngineeringPhenotypeEffect>? effects,
        CropNativeTiming? timing,GeneticsBrowserText text)
    {
        if(effects==null||effects.Count==0)return string.Empty;
        var lines=new List<string>();
        double? continuous=EngineeringValue(effects,BaseOfficialContent.ContinuousHarvestEffectId);
        double? regrowth=EngineeringValue(effects,BaseOfficialContent.RegrowthSpeedEffectId);
        bool continuousActive=continuous is >=1d;
        bool nativeRepeat=timing?.HasNativeRegrowth==true;
        int? period=CropTraitRules.EffectiveRegrowthDays(timing,continuousActive,
            regrowth is >0?regrowth:null,out _);
        if(continuous.HasValue)
        {
            string status=nativeRepeat
                ?text.Text(continuousActive
                    ?"material.continuous.ability-native"
                    :"material.continuous.ability-native-inactive")
                :continuousActive
                    ?text.Text("material.continuous.ability-inherited")
                    :text.Text("material.continuous.ability-none");
            string value=period is int days&&continuousActive
                ?text.Format("material.continuous.preview-line",status,
                    days.ToString(CultureInfo.InvariantCulture))
                :status;
            lines.Add(string.Concat(text.EffectName(BaseOfficialContent.ContinuousHarvestEffectId),": ",value));
        }
        double? bird=EngineeringValue(effects,BaseOfficialContent.BirdResistanceEffectId);
        if(bird.HasValue)
        {
            string value=BirdStatusText((double)bird,text);
            lines.Add(string.Concat(text.EffectName(BaseOfficialContent.BirdResistanceEffectId),": ",value));
        }
        return string.Join("\n",lines);
    }

    private static IReadOnlyList<PresentationRow> BuildContinuousRows(GeneticRecord record,
        GenomeSchema schema,SpeciesDefinition species,GeneticsCatalog catalog,
        IReadOnlyList<PhenotypeEffect> effects,ResearchDifficulty difficulty,GeneticsBrowserText text,
        CropNativeTiming? timing)
    {
        var rows=new List<PresentationRow>();
        bool active=CropTraitRules.ContinuousHarvestActive(effects);
        bool nativeRepeat=timing?.HasNativeRegrowth==true;
        rows.Add(new(text.Text("material.continuous.original-label"),
            timing==null
                ?text.Text("material.continuous.original-unknown")
                :nativeRepeat
                    ?text.Text("material.continuous.original-repeat")
                    :text.Text("material.continuous.original-once")));
        rows.Add(new(text.Text("material.continuous.ability-label"),
            nativeRepeat
                ?text.Text(active
                    ?"material.continuous.ability-native"
                    :"material.continuous.ability-native-inactive")
                :active
                    ?text.Text("material.continuous.ability-inherited")
                    :text.Text("material.continuous.ability-none")));

        var access=GeneticsVisibility.AccessFor(difficulty);
        int? favorable=null;
        int? copies=null;
        bool hasLocus=schema.Loci.Any(locus=>
            string.Equals(locus.Id,BaseOfficialContent.ContinuousHarvestLocusId,StringComparison.Ordinal));
        if(hasLocus&&record.Material.Genes.TryGetValue(BaseOfficialContent.ContinuousHarvestLocusId,out var alleles))
        {
            favorable=alleles.Count(allele=>string.Equals(allele,
                BaseOfficialContent.ContinuousHarvestAlleleId,StringComparison.Ordinal));
            copies=alleles.Count;
        }
        int expectedCopies=hasLocus
            ?record.Material.Chromosomes.TryGetValue(
                schema.Loci.Single(locus=>string.Equals(locus.Id,
                    BaseOfficialContent.ContinuousHarvestLocusId,StringComparison.Ordinal)).Chromosome,
                out int chromosomeCopies)
                ?chromosomeCopies:record.Material.Ploidy
            :0;
        string expectedText=Math.Max(0,expectedCopies).ToString(CultureInfo.InvariantCulture);
        string carrierText;
        if(!access.HasFlag(GeneticInfoAccess.ActualGenotype)||
            !access.HasFlag(GeneticInfoAccess.ActualAlleles))
            carrierText=text.Text("codex.state.restricted");
        else if(copies==null)
            carrierText=text.Text("material.continuous.carrier-missing");
        else if(active)
            carrierText=text.Format("material.continuous.carrier-expressed",
                (favorable??0).ToString(CultureInfo.InvariantCulture),
                expectedText);
        else if((favorable??0)>0)
            carrierText=text.Format("material.continuous.carrier-not-expressed",
                (favorable??0).ToString(CultureInfo.InvariantCulture),
                expectedText);
        else
            carrierText=text.Format("material.continuous.carrier-unfavorable",
                expectedText);
        rows.Add(new(text.Text("material.continuous.carrier-label"),carrierText));

        double? speed=CropTraitRules.RegrowthSpeed(effects);
        int? period=CropTraitRules.EffectiveRegrowthDays(timing,active,speed,
            out string? unavailable);
        rows.Add(new(text.Text("material.continuous.period-label"),PeriodText(period,timing,active,
            nativeRepeat,unavailable,text)));
        rows.Add(new(text.Text("material.continuous.regrowth-label"),
            RegrowthImpactText(timing,active,nativeRepeat,period,speed,text)));
        if(!nativeRepeat&&active&&timing?.VanillaMatureDays is int mature)
            rows.Add(new(text.Text("material.continuous.base-label"),
                text.Format("material.continuous.base-value",mature.ToString(CultureInfo.InvariantCulture))));
        rows.Add(new(text.Text("material.continuous.potential-label"),
            ContinuousPotential(record,schema,species,catalog,access,nativeRepeat,active,favorable,copies,text)));
        return rows.AsReadOnly();
    }

    private static IReadOnlyList<PresentationRow> BuildBirdRows(GeneticRecord record,
        GenomeSchema schema,SpeciesDefinition species,GeneticsCatalog catalog,
        IReadOnlyList<PhenotypeEffect> effects,ResearchDifficulty difficulty,GeneticsBrowserText text)
    {
        var rows=new List<PresentationRow>();
        rows.Add(new(text.Text("material.bird.status-label"),
            BirdStatusText(CropTraitRules.BirdResistanceValue(effects),text)));
        var access=GeneticsVisibility.AccessFor(difficulty);
        bool hasLocus=schema.Loci.Any(locus=>
            string.Equals(locus.Id,BaseOfficialContent.BirdResistanceLocusId,StringComparison.Ordinal));
        int? favorable=null;
        bool present=false;
        if(hasLocus&&record.Material.Genes.TryGetValue(BaseOfficialContent.BirdResistanceLocusId,out var alleles))
        {
            present=true;
            favorable=alleles.Count(allele=>string.Equals(allele,
                BaseOfficialContent.BirdResistanceAlleleId,StringComparison.Ordinal));
        }
        rows.Add(new(text.Text("material.bird.potential-label"),
            BirdPotential(present,favorable,hasLocus,species,catalog,access,text)));
        return rows.AsReadOnly();
    }

    private static IReadOnlyList<PresentationRow> BuildContinuousStateRows(
        IReadOnlyList<PhenotypeEffect> effects,CropNativeTiming? timing,GeneticsBrowserText text)
    {
        bool active=CropTraitRules.ContinuousHarvestActive(effects);
        bool nativeRepeat=timing?.HasNativeRegrowth==true;
        int? period=CropTraitRules.EffectiveRegrowthDays(timing,active,
            CropTraitRules.RegrowthSpeed(effects),out string? unavailable);
        return new[]
        {
            new PresentationRow(text.Text("material.continuous.ability-label"),
                nativeRepeat
                    ?text.Text(active
                        ?"material.continuous.ability-native"
                        :"material.continuous.ability-native-inactive")
                    :active
                        ?text.Text("material.continuous.ability-inherited")
                        :text.Text("material.continuous.ability-none")),
            new PresentationRow(text.Text("material.continuous.period-label"),
                PeriodText(period,timing,active,nativeRepeat,unavailable,text))
        };
    }

    private static IReadOnlyList<PresentationRow> BuildBirdStateRows(
        IReadOnlyList<PhenotypeEffect> effects,GeneticsBrowserText text)=>
        new[]{new PresentationRow(text.Text("material.bird.status-label"),
            BirdStatusText(CropTraitRules.BirdResistanceValue(effects),text))};

    private static string PeriodText(int? period,CropNativeTiming? timing,bool active,
        bool nativeRepeat,string? unavailable,GeneticsBrowserText text)
    {
        if(period is int days)
            return text.Format(nativeRepeat
                ?"material.continuous.period-native"
                :"material.continuous.period-inherited",days.ToString(CultureInfo.InvariantCulture));
        if(!active)return text.Text("material.continuous.period-not-applicable");
        if(timing==null)return text.Text("material.continuous.period-unknown");
        return text.Format("material.continuous.period-unavailable",
            text.Text(unavailable switch
            {
                "unreliable-mature-days"=>"material.continuous.unavailable-mature",
                "unreliable-regrowth-period"=>"material.continuous.unavailable-period",
                _=>"material.continuous.unavailable-timing"
            }));
    }

    private static string RegrowthImpactText(CropNativeTiming? timing,bool active,bool nativeRepeat,
        int? period,double? speed,GeneticsBrowserText text)
    {
        if(!active)return text.Text("material.continuous.regrowth-inactive");
        if(timing==null||period is not int days)
            return text.Text("material.continuous.regrowth-unknown");
        int? baseDays=nativeRepeat?timing.VanillaRegrowDays:timing.VanillaMatureDays;
        if(speed is not double value||baseDays is not int baseline)
            return text.Text("material.continuous.regrowth-none");
        return text.Format("material.continuous.regrowth-impact",value.ToString("0.##",CultureInfo.InvariantCulture),
            baseline.ToString(CultureInfo.InvariantCulture),days.ToString(CultureInfo.InvariantCulture));
    }

    private static string ContinuousPotential(GeneticRecord record,GenomeSchema schema,
        SpeciesDefinition species,GeneticsCatalog catalog,GeneticInfoAccess access,bool nativeRepeat,
        bool active,int? favorable,int? copies,GeneticsBrowserText text)
    {
        if(!access.HasFlag(GeneticInfoAccess.ActualGenotype)||
            !access.HasFlag(GeneticInfoAccess.ActualAlleles))
            return text.Text("codex.state.restricted");
        if(active)return text.Text(nativeRepeat
            ?"material.continuous.potential-native"
            :"material.potential.expressed");
        if(copies!=null&&favorable>0)
            return text.Text("material.continuous.potential-carrier");
        if(copies!=null)
            return text.Text("material.continuous.potential-unfavorable");
        bool schemaHas=schema.Loci.Any(locus=>string.Equals(locus.Id,
            BaseOfficialContent.ContinuousHarvestLocusId,StringComparison.Ordinal));
        return MissingLocusPotential(schemaHas,species,catalog,text,"material.continuous.potential-engineering");
    }

    private static string BirdPotential(bool present,int? favorable,bool hasLocus,
        SpeciesDefinition species,GeneticsCatalog catalog,GeneticInfoAccess access,GeneticsBrowserText text)
    {
        if(!access.HasFlag(GeneticInfoAccess.ActualGenotype)||
            !access.HasFlag(GeneticInfoAccess.ActualAlleles))
            return text.Text("codex.state.restricted");
        if(present)
        {
            if((favorable??0)>=2)return text.Text("material.bird.potential-max");
            if((favorable??0)==1)return text.Text("material.bird.potential-partial");
            return text.Text("material.bird.potential-unfavorable");
        }
        return MissingLocusPotential(hasLocus,species,catalog,text,"material.bird.potential-engineering");
    }

    private static string MissingLocusPotential(bool schemaHasLocus,SpeciesDefinition species,
        GeneticsCatalog catalog,GeneticsBrowserText text,string engineeringKey)
    {
        if(!schemaHasLocus)return text.Text("material.potential.missing-schema");
        bool gameteEngineering=catalog.Bindings.Any(binding=>binding!=null&&
            binding.AdapterId=="stardew"&&binding.Role=="gamete"&&
            string.Equals(binding.SpeciesId,species.Id,StringComparison.Ordinal)&&
            binding.CarrierDefinitionId==null);
        return gameteEngineering?text.Text(engineeringKey):text.Text("material.potential.missing-no-gamete");
    }

    private static string BirdStatusText(double value,GeneticsBrowserText text)
    {
        if(value>=1d)return text.Text("material.bird.immune");
        if(value>0d)
        {
            string percent=CropTraitRules.PercentText(value);
            return text.Format("material.bird.partial",percent,percent);
        }
        return text.Text("material.bird.none");
    }

    private static double? EngineeringValue(IReadOnlyList<HostEngineeringPhenotypeEffect> effects,string effectId)
    {
        var match=effects.FirstOrDefault(effect=>effect!=null&&
            string.Equals(effect.EffectId,effectId,StringComparison.Ordinal));
        return match?.After is {Blocked:false,NumericValue:double value}&&double.IsFinite(value)
            ?value:null;
    }
}
