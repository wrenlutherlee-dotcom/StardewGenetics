using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Definitions;

/// <summary>
/// 一次性定义演进规则：声明明确支持的旧版本和该版本之后新增的位点。
/// 旧指纹必须精确等于当前物种定义移除这些新增位点后的定义指纹，不接受任意历史或未知指纹。
/// </summary>
public sealed record DefinitionMigrationRule(
    string Id,
    string FromVersion,
    IReadOnlyList<string> AddedLoci);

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
            rule.AddedLoci.Count==0||rules.Count>=32||!byId.Add(rule.Id))
            return false;
        var added=rule.AddedLoci.ToArray();
        if(added.Any(string.IsNullOrWhiteSpace)||
            added.Distinct(StringComparer.Ordinal).Count()!=added.Length)
            return false;
        var schemas=definitions.ExportSchemas();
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
                    !locus.Alleles.Any(allele=>string.Equals(allele.Id,template[0],StringComparison.Ordinal)&&
                        allele.Dominance<=0))
                    return false;
            }
        }
        rules.Add(rule with { AddedLoci=Array.AsReadOnly(added) });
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
            AddedLoci=Array.AsReadOnly(rule.AddedLoci.ToArray())
        }).ToArray());

    internal void Freeze()=>IsFrozen=true;
}
