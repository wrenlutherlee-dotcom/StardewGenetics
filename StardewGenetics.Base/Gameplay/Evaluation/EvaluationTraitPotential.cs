using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Base;

/// <summary>
/// 评价准则对应的性状可得性分类：区分物种确实不具备、物种具备但当前未表达、
/// 当前已表达，以及性状/评价配置不完整；仅用于展示投影，不修改遗传数据或评价数值。
/// </summary>
internal enum EvaluationTraitAvailability
{
    Unknown=0,
    SpeciesLacks=1,
    ExistsNotExpressed=2,
    ExistsExpressed=3,
    ConfigIncomplete=4
}

/// <summary>根据冻结目录、物种模板位点与当前材料实际位点计算评价准则的性状可得性。</summary>
internal static class EvaluationTraitPotential
{
    internal static IReadOnlyDictionary<string,EvaluationTraitAvailability> Build(GeneticsCatalog? catalog,
        GeneticRecord? record)
    {
        var result=new Dictionary<string,EvaluationTraitAvailability>(StringComparer.Ordinal);
        if(catalog==null||!catalog.RulesFrozen||record?.Material?.Identity==null)return result;
        var material=record.Material;
        var species=catalog.Species?.FirstOrDefault(item=>item!=null&&
            string.Equals(item.Id,material.Identity.SpeciesId,StringComparison.Ordinal));
        if(species==null||species.Schema!=material.Identity.Schema)return result;
        var schema=catalog.Schemas?.FirstOrDefault(item=>item!=null&&item.Identity==species.Schema);
        if(schema==null)return result;
        var loci=new HashSet<string>(StringComparer.Ordinal);
        if(species.InitialGenes!=null)
            foreach(var key in species.InitialGenes.Keys)
                if(!string.IsNullOrWhiteSpace(key))loci.Add(key);
        if(material.Genes!=null)
            foreach(var key in material.Genes.Keys)
                if(!string.IsNullOrWhiteSpace(key))loci.Add(key);
        var effects=new HashSet<string>(StringComparer.Ordinal);
        foreach(var effect in catalog.Effects??Array.Empty<EffectDefinition>())
            if(!string.IsNullOrWhiteSpace(effect?.Id))effects.Add(effect.Id);
        foreach(var rule in catalog.Traits??Array.Empty<TraitRule>())
            if(!string.IsNullOrWhiteSpace(rule?.EffectId))effects.Add(rule.EffectId);
        foreach(var rule in catalog.DosageTraits??Array.Empty<DosageTraitRule>())
            if(!string.IsNullOrWhiteSpace(rule?.EffectId))effects.Add(rule.EffectId);
        foreach(var effectId in effects)
        {
            var traitRules=(catalog.Traits??Array.Empty<TraitRule>())
                .Where(rule=>rule!=null&&string.Equals(rule.EffectId,effectId,StringComparison.Ordinal)&&
                    rule.Schema==species.Schema).ToArray();
            var dosageRules=(catalog.DosageTraits??Array.Empty<DosageTraitRule>())
                .Where(rule=>rule!=null&&string.Equals(rule.EffectId,effectId,StringComparison.Ordinal)&&
                    rule.Schema==species.Schema).ToArray();
            if(traitRules.Length==0&&dosageRules.Length==0)
            {
                result[effectId]=EvaluationTraitAvailability.ConfigIncomplete;
                continue;
            }
            bool applies=false;
            foreach(var rule in traitRules)
            {
                if(rule.SpeciesId!=null&&!string.Equals(rule.SpeciesId,species.Id,StringComparison.Ordinal))continue;
                if(rule.Conditions==null)continue;
                bool allLoci=true;
                foreach(var condition in rule.Conditions)
                {
                    if(condition==null||!loci.Contains(condition.LocusId)){allLoci=false;break;}
                }
                if(allLoci){applies=true;break;}
            }
            if(!applies)
            {
                foreach(var rule in dosageRules)
                {
                    if(rule.SpeciesId!=null&&!string.Equals(rule.SpeciesId,species.Id,StringComparison.Ordinal))continue;
                    if(loci.Contains(rule.LocusId)){applies=true;break;}
                }
            }
            result[effectId]=applies?EvaluationTraitAvailability.ExistsNotExpressed:
                EvaluationTraitAvailability.SpeciesLacks;
        }
        return result;
    }
}
