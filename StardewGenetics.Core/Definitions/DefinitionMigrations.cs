using StardewGenetics.Core.Contracts;
using System.Text.Json.Serialization;

namespace StardewGenetics.Core.Definitions;

/// <summary>
/// 一次性定义演进规则：声明明确支持的旧版本、该版本之后新增的位点，
/// 或仅旧模板默认等位基因发生变化的位点。旧指纹必须精确匹配推导结果，不接受任意历史或未知指纹。
/// </summary>
public sealed record DefinitionMigrationRule(
    string Id,
    string FromVersion,
    IReadOnlyList<string> AddedLoci)
{
    /// <summary>
    /// 仅模板默认基因型改变时的旧模板等位基因；键为位点，值为旧模板的统一等位基因，
    /// null 表示该位点在旧模板中不存在。与 AddedLoci 互斥。
    /// </summary>
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyDictionary<string,string?>? PreviousDefaults { get; init; }
}

/// <summary>已知旧定义演进规则的冻结注册表；按精确推导指纹识别可迁移材料。</summary>
internal sealed class DefinitionMigrationRegistry
{
    private readonly DefinitionRegistry definitions;
    private readonly List<DefinitionMigrationRule> rules=new();
    private readonly HashSet<string> byId=new(StringComparer.Ordinal);
    internal bool IsFrozen {get;private set;}
    internal bool HasAny=>rules.Count>0;

    internal DefinitionMigrationRegistry(DefinitionRegistry definitions)
    {
        this.definitions=definitions??throw new ArgumentNullException(nameof(definitions));
    }

    internal bool Register(string ownerId,DefinitionMigrationRule? rule)
    {
        if(IsFrozen||rule==null||string.IsNullOrWhiteSpace(ownerId)||
            string.IsNullOrWhiteSpace(rule.Id)||!rule.Id.StartsWith(ownerId+".",StringComparison.Ordinal)||
            string.IsNullOrWhiteSpace(rule.FromVersion)||rule.AddedLoci==null||
            rule.AddedLoci.Count==0&&(rule.PreviousDefaults==null||rule.PreviousDefaults.Count==0)||
            rule.AddedLoci.Count>0&&rule.PreviousDefaults!=null||
            rules.Count>=32||!byId.Add(rule.Id))
            return false;
        var schemas=definitions.ExportSchemas();
        var added=rule.AddedLoci.ToArray();
        if(added.Length>0)
        {
            if(added.Any(string.IsNullOrWhiteSpace)||
                added.Distinct(StringComparer.Ordinal).Count()!=added.Length)
                return false;
            foreach(var schema in schemas)
            {
                int present=added.Count(locusId=>schema.Loci.Any(locus=>
                    string.Equals(locus.Id,locusId,StringComparison.Ordinal)));
                if(present!=0&&present!=added.Length)return false;
            }
            if(schemas.Count==0||schemas.All(schema=>added.Any(locusId=>
                    schema.Loci.All(locus=>!string.Equals(locus.Id,locusId,StringComparison.Ordinal)))))
                return false;
            foreach(var species in definitions.ExportSpecies())
            {
                if(!definitions.TryGetSchema(species.Schema,out var schema)||schema==null)return false;
                foreach(var locusId in added)
                {
                    if(!species.InitialGenes.TryGetValue(locusId,out var template))continue;
                    var locus=schema.Loci.FirstOrDefault(item=>
                        string.Equals(item.Id,locusId,StringComparison.Ordinal));
                    if(locus==null||template==null||template.Count==0||
                        template.Any(allele=>!string.Equals(allele,template[0],StringComparison.Ordinal))||
                        !locus.Alleles.Any(allele=>string.Equals(allele.Id,template[0],StringComparison.Ordinal)))
                        return false;
                }
            }
            rules.Add(rule with { AddedLoci=Array.AsReadOnly(added) });
            return true;
        }

        var previous=new Dictionary<string,string?>(StringComparer.Ordinal);
        bool anyTemplate=false;
        foreach(var pair in rule.PreviousDefaults!.OrderBy(item=>item.Key,StringComparer.Ordinal))
        {
            if(string.IsNullOrWhiteSpace(pair.Key)||
                (pair.Value!=null&&string.IsNullOrWhiteSpace(pair.Value)))
                return false;
            if(!schemas.Any(schema=>schema.Loci.Any(locus=>
                    string.Equals(locus.Id,pair.Key,StringComparison.Ordinal))))
                return false;
            foreach(var species in definitions.ExportSpecies())
            {
                if(!definitions.TryGetSchema(species.Schema,out var schema)||schema==null)return false;
                var locus=schema.Loci.FirstOrDefault(item=>
                    string.Equals(item.Id,pair.Key,StringComparison.Ordinal));
                if(locus==null)continue;
                if(pair.Value!=null&&!locus.Alleles.Any(allele=>
                        string.Equals(allele.Id,pair.Value,StringComparison.Ordinal)))
                    return false;
                if(!species.InitialGenes.TryGetValue(pair.Key,out var template))continue;
                anyTemplate=true;
                // 旧模板不含该位点时，旧指纹推导不依赖当前模板等位基因；
                // 实际迁移阶段仍会严格校验当前模板具有确定性的纯合默认等位基因。
                if(pair.Value==null)continue;
                if(template==null||template.Count==0||
                    template.Any(allele=>!string.Equals(allele,template[0],StringComparison.Ordinal)))
                    return false;
            }
            previous.Add(pair.Key,pair.Value);
        }
        if(!anyTemplate)return false;
        rules.Add(rule with
        {
            AddedLoci=Array.AsReadOnly(Array.Empty<string>()),
            PreviousDefaults=new System.Collections.ObjectModel.ReadOnlyDictionary<string,string?>(previous)
        });
        return true;
    }

    internal bool TryFind(string speciesId,string? fingerprint,out DefinitionMigrationRule? rule)
    {
        rule=null;
        if(!IsFrozen||string.IsNullOrWhiteSpace(speciesId)||string.IsNullOrWhiteSpace(fingerprint)||
            !definitions.TryGetSpecies(speciesId,out var species)||species==null||
            !definitions.TryGetSchema(species.Schema,out var schema)||schema==null)
            return false;
        foreach(var candidate in rules)
        {
            if(candidate.PreviousDefaults is { Count: >0 } previous)
            {
                var previousGenes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
                bool changed=false;
                foreach(var pair in species.InitialGenes)
                {
                    if(previous.TryGetValue(pair.Key,out string? legacy))
                    {
                        if(legacy==null){changed=true;continue;}
                        if(pair.Value.Count==0)continue;
                        var replaced=Array.AsReadOnly(Enumerable.Repeat(legacy,pair.Value.Count).ToArray());
                        if(!pair.Value.SequenceEqual(replaced,StringComparer.Ordinal))changed=true;
                        previousGenes.Add(pair.Key,replaced);
                    }
                    else previousGenes.Add(pair.Key,pair.Value);
                }
                if(!changed)continue;
                var previousSpecies=species with
                {
                    InitialGenes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(previousGenes)
                };
                string previousFingerprint;
                try{previousFingerprint=DefinitionFingerprint.Compute(schema,previousSpecies);}
                catch(ArgumentException){continue;}
                if(!string.Equals(fingerprint,previousFingerprint,StringComparison.Ordinal))continue;
                rule=candidate;
                return true;
            }
            if(candidate.AddedLoci.Any(locusId=>schema.Loci.All(locus=>
                    !string.Equals(locus.Id,locusId,StringComparison.Ordinal))))
                continue;
            var oldSchema=new GenomeSchema(schema.Identity,schema.Chromosomes,
                Array.AsReadOnly(schema.Loci.Where(locus=>
                    !candidate.AddedLoci.Contains(locus.Id,StringComparer.Ordinal)).ToArray()));
            var oldGenes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach(var pair in species.InitialGenes)
            {
                if(candidate.AddedLoci.Contains(pair.Key,StringComparer.Ordinal))continue;
                oldGenes.Add(pair.Key,pair.Value);
            }
            var oldSpecies=species with
            {
                InitialGenes=new System.Collections.ObjectModel.ReadOnlyDictionary<string,IReadOnlyList<string>>(oldGenes)
            };
            string expected;
            try{expected=DefinitionFingerprint.Compute(oldSchema,oldSpecies);}
            catch(ArgumentException){continue;}
            if(!string.Equals(fingerprint,expected,StringComparison.Ordinal))continue;
            rule=candidate;
            return true;
        }
        return false;
    }

    internal IReadOnlyList<DefinitionMigrationRule> Export()=>Array.AsReadOnly(
        rules.OrderBy(rule=>rule.Id,StringComparer.Ordinal).Select(rule=>rule with
        {
            AddedLoci=Array.AsReadOnly(rule.AddedLoci.ToArray()),
            PreviousDefaults=rule.PreviousDefaults==null?null:
                new System.Collections.ObjectModel.ReadOnlyDictionary<string,string?>(
                    rule.PreviousDefaults.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal))
        }).ToArray());

    internal void Freeze()=>IsFrozen=true;
}
