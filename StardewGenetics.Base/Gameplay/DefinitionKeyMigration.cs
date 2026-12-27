using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Base;

/// <summary>Base 定义键迁移结果；失败时必须保留原状态且不得单独持久化。</summary>
internal sealed record DefinitionKeyMigrationOutcome(bool Success,bool Changed,string? Error,
    int PreservedLegacy=0);

/// <summary>单个图鉴旧键条目的迁移判定：当前已匹配、已成功迁移或需要保留等待后续物证。</summary>
internal enum CodexKeyEntryStatus
{
    Current,
    Migrated,
    Preserved
}

/// <summary>
/// Alpha.5-D 品种完整基因型键与图鉴基因型/检测键的一次性迁移：
/// 只识别当前 Schema 移除正式新增位点后可精确验证的旧结构；保留品种身份、知识等级和可见性。
/// </summary>
internal static class DefinitionKeyMigration
{
    private const string VarietyPrefix=VarietyContract.GenotypeKeyPrefix;
    // 旧哈希只提供规范化签名；单条布局搜索保持有界，整次图鉴迁移另设总预算，超出后保留待物证。
    private const int MaximumSearchAttempts=8192;
    private const int MaximumTotalSearchAttempts=32768;
    private const int CurrentProbeAttempts=256;
    private static readonly string[] AddedLoci=
    {
        BaseOfficialContent.ContinuousHarvestLocusId,
        BaseOfficialContent.BirdResistanceLocusId
    };

    internal static DefinitionKeyMigrationOutcome MigrateVariety(VarietySaveState? source,
        GeneticsCatalog? catalog,out VarietySaveState? migrated)
    {
        migrated=null;
        if(source==null||catalog==null||!catalog.RulesFrozen)
            return new(false,false,"Variety migration requires frozen current content.");
        try
        {
            if(VarietySaveStateCodec.TryEncode(source,out var encoded)!=VarietyEncodeStatus.Ok||
                encoded==null||!VarietySaveStateCodec.TryDecode(encoded,out var clone)||clone==null)
                return new(false,false,"Variety save state cannot be cloned safely.");
            bool changed=false;
            for(int recordIndex=0;recordIndex<clone.Varieties.Count;recordIndex++)
            {
                var record=clone.Varieties[recordIndex];
                if(!TryResolve(catalog,record.SpeciesId,out var species,out var schema)||
                    species==null||schema==null)
                    return new(false,false,$"Variety species '{record.SpeciesId}' is unavailable.");
                if(!TryMigrateVarietyKey(record.GenotypeKey,species,schema,out string key,out bool recordChanged,
                        out string? error))
                    return new(false,false,error);
                if(!recordChanged)continue;
                if(!VarietySaveStateCodec.ValidRecord(record with { GenotypeKey=key }))
                    return new(false,false,$"Migrated variety '{record.VarietyId}' is invalid.");
                clone.Varieties[recordIndex]=record with { GenotypeKey=key };
                changed=true;
            }
            if(VarietySaveStateCodec.TryEncode(clone,out var verified)!=VarietyEncodeStatus.Ok||
                verified==null||!VarietySaveStateCodec.TryDecode(verified,out var readBack)||readBack==null||
                !string.Equals(VarietySaveStateCodec.Encode(readBack),verified,StringComparison.Ordinal))
                return new(false,false,"Variety key migration could not be verified.");
            migrated=changed?readBack:source;
            return new(true,changed,null);
        }
        catch(Exception ex)
        {
            return new(false,false,$"Variety key migration failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    internal static DefinitionKeyMigrationOutcome MigrateCodex(CodexSaveState? source,
        GeneticsCatalog? catalog,out CodexSaveState? migrated)=>
        MigrateCodex(source,catalog,null,null,out migrated);

    /// <summary>
    /// 迁移图鉴基因型/检测键；可用真实宿主材料与既有品种记录作为旧哈希布局的权威旁证。
    /// 无法立即还原的旧哈希条目原样保留，不阻断整个图鉴或存档加载。
    /// </summary>
    internal static DefinitionKeyMigrationOutcome MigrateCodex(CodexSaveState? source,
        GeneticsCatalog? catalog,IReadOnlyList<GeneticRecord>? materialEvidence,VarietySaveState? varietyEvidence,
        out CodexSaveState? migrated)
    {
        migrated=null;
        if(source==null||catalog==null||!catalog.RulesFrozen)
            return new(false,false,"Codex migration requires frozen current content.");
        try
        {
            string encoded=CodexSaveStateCodec.Encode(source);
            if(!CodexSaveStateCodec.TryDecode(encoded,out var clone)||clone==null)
                return new(false,false,"Codex save state cannot be cloned safely.");
            bool changed=false;
            int preserved=0;
            int searchBudget=MaximumTotalSearchAttempts;
            var keyMap=new Dictionary<(string SpeciesId,string Key),string>();
            var migratedTargets=new HashSet<(string SpeciesId,string Key)>();
            var sourceKeys=new HashSet<(string SpeciesId,string Key)>();
            var evidence=CodexEvidenceIndex.Build(catalog,materialEvidence,varietyEvidence);
            foreach(var entry in clone.Genotypes)
            {
                if(!sourceKeys.Add((entry.SpeciesId,entry.GenotypeKey)))
                    return new(false,false,$"Codex genotype key '{entry.GenotypeKey}' is ambiguous.");
                if(!TryResolve(catalog,entry.SpeciesId,out var species,out var schema,entry.SchemaId,
                        entry.SchemaVersion)||species==null||schema==null)
                    return new(false,false,$"Codex genotype species '{entry.SpeciesId}' is unavailable.");
                if(!TryMigrateCodexEntry(entry,species,schema,evidence,ref searchBudget,out string key,out var genes,out bool entryChanged,
                        out bool preservedEntry,out string? error))
                    return new(false,false,error);
                if(preservedEntry)
                {
                    preserved++;
                    continue;
                }
                if(!entryChanged)continue;
                if(!keyMap.TryAdd((entry.SpeciesId,entry.GenotypeKey),key))
                    return new(false,false,$"Codex genotype key '{entry.GenotypeKey}' is ambiguous.");
                entry.GenotypeKey=key;
                entry.Genes=genes;
                migratedTargets.Add((entry.SpeciesId,key));
                changed=true;
            }
            if(migratedTargets.Count>0)
            {
                // 旧条目可能解析到既有当前键；合并时只保留更高的既有知识等级，不降低科研进度。
                var mergedEntries=new List<GenotypeKnowledgeEntry>();
                var byKey=new Dictionary<(string SpeciesId,string SchemaId,int SchemaVersion,string Key),
                    GenotypeKnowledgeEntry>();
                foreach(var entry in clone.Genotypes)
                {
                    var identity=(entry.SpeciesId,entry.SchemaId,entry.SchemaVersion,entry.GenotypeKey);
                    if(byKey.TryGetValue(identity,out var existing))
                    {
                        if(existing.Level<entry.Level)existing.Level=entry.Level;
                        changed=true;
                        continue;
                    }
                    byKey.Add(identity,entry);
                    mergedEntries.Add(entry);
                }
                clone.Genotypes=mergedEntries;
                foreach(var entry in clone.Genotypes)
                {
                    if(!migratedTargets.Contains((entry.SpeciesId,entry.GenotypeKey)))continue;
                    if(!TryResolve(catalog,entry.SpeciesId,out var species,out var schema,entry.SchemaId,
                            entry.SchemaVersion)||species==null||schema==null)continue;
                    AddNewAlleleKnowledge(clone,entry,species,schema);
                }
            }
            var currentKeys=new HashSet<(string SpeciesId,string Key)>(
                clone.Genotypes.Select(entry=>(entry.SpeciesId,entry.GenotypeKey)));
            foreach(var detection in clone.Detections)
            {
                if(keyMap.TryGetValue((detection.SpeciesId,detection.GenotypeKey),out var key))
                {
                    detection.GenotypeKey=key;
                    changed=true;
                    continue;
                }
                if(currentKeys.Contains((detection.SpeciesId,detection.GenotypeKey)))continue;
                return new(false,false,
                    $"Codex detection '{detection.MaterialId}' references an unknown genotype key.");
            }
            string verified=CodexSaveStateCodec.Encode(clone);
            if(!CodexSaveStateCodec.TryDecode(verified,out var readBack)||readBack==null||
                !string.Equals(CodexSaveStateCodec.Encode(readBack),verified,StringComparison.Ordinal))
                return new(false,false,"Codex key migration could not be verified.");
            migrated=changed?readBack:source;
            return new(true,changed,null,preserved);
        }
        catch(Exception ex)
        {
            return new(false,false,$"Codex key migration failed: {ex.GetType().Name}: {ex.Message}");
        }
    }

    private static void AddNewAlleleKnowledge(CodexSaveState state,GenotypeKnowledgeEntry entry,
        SpeciesDefinition species,GenomeSchema schema)
    {
        var targetSpecies=species;
        var targetSchema=schema;
        foreach(var added in AddedLoci)
        {
            if(!targetSpecies.InitialGenes.TryGetValue(added,out var template)||template==null||template.Count==0)
                continue;
            var gene=entry.Genes.FirstOrDefault(item=>
                string.Equals(item.LocusId,added,StringComparison.Ordinal));
            if(gene==null)continue;
            foreach(string allele in gene.Alleles.Distinct(StringComparer.Ordinal).OrderBy(value=>value,StringComparer.Ordinal))
            {
                if(state.Alleles.Any(item=>item!=null&&
                    string.Equals(item.SpeciesId,targetSpecies.Id,StringComparison.Ordinal)&&
                    string.Equals(item.SchemaId,targetSchema.Identity.Id,StringComparison.Ordinal)&&
                    item.SchemaVersion==targetSchema.Identity.Version&&
                    string.Equals(item.LocusId,added,StringComparison.Ordinal)&&
                    string.Equals(item.AlleleId,allele,StringComparison.Ordinal)))continue;
                state.Alleles.Add(new AlleleKnowledgeEntry
                {
                    SpeciesId=targetSpecies.Id,
                    SchemaId=targetSchema.Identity.Id,
                    SchemaVersion=targetSchema.Identity.Version,
                    LocusId=added,
                    AlleleId=allele,
                    Level=KnowledgeLevel.Mastered
                });
            }
        }
    }

    private static bool TryResolve(GeneticsCatalog catalog,string speciesId,out SpeciesDefinition? species,
        out GenomeSchema? schema,string? expectedSchemaId=null,int? expectedSchemaVersion=null)
    {
        species=catalog.Species.FirstOrDefault(item=>item!=null&&
            string.Equals(item.Id,speciesId,StringComparison.Ordinal));
        schema=null;
        if(species==null)return false;
        var foundSpecies=species;
        if(expectedSchemaId!=null&&!string.Equals(foundSpecies.Schema.Id,expectedSchemaId,StringComparison.Ordinal))
            return false;
        if(expectedSchemaVersion is int version&&foundSpecies.Schema.Version!=version)return false;
        schema=catalog.Schemas.FirstOrDefault(item=>item!=null&&item.Identity==foundSpecies.Schema);
        return schema!=null;
    }

    private static bool TryMigrateCodexEntry(GenotypeKnowledgeEntry entry,SpeciesDefinition species,
        GenomeSchema schema,CodexEvidenceIndex evidence,ref int searchBudget,out string key,out List<GenotypeGeneEntry> genes,
        out bool changed,out bool preserved,out string? error)
    {
        key=entry.GenotypeKey;genes=entry.Genes;changed=false;preserved=false;error=null;
        var currentGenes=ReadGenes(entry.Genes,out string? geneError);
        if(currentGenes==null)
        {
            error=$"Codex genotype '{entry.GenotypeKey}' is invalid: {geneError}.";
            return false;
        }
        bool hasAddedLoci=currentGenes.Keys.Any(locus=>AddedLoci.Contains(locus,StringComparer.Ordinal));
        if(hasAddedLoci)
        {
            if(!ValidateGenes(currentGenes,schema,out geneError))
            {
                error=$"Codex genotype '{entry.GenotypeKey}' is invalid: {geneError}.";
                return false;
            }
            if(TryCurrentMatch(currentGenes,schema,species.Id,entry.Ploidy,entry.GenotypeKey,ref searchBudget))
                return true;
            error=$"Codex genotype '{entry.GenotypeKey}' is neither current nor a legacy record without added loci.";
            return false;
        }
        var oldSchema=WithoutAddedLoci(schema);
        if(!ValidateGenes(currentGenes,oldSchema,out geneError))
        {
            error=$"Codex genotype '{entry.GenotypeKey}' is invalid: {geneError}.";
            return false;
        }
        if(TryCurrentMatch(currentGenes,schema,species.Id,entry.Ploidy,entry.GenotypeKey,ref searchBudget))
            return true;

        GeneticRecord? oldRecord=null;
        if(TryInferCompleteRecord(currentGenes,oldSchema,species.Id,entry.Ploidy,out oldRecord)&&
            oldRecord!=null&&string.Equals(GenotypeSignature.Compute(oldRecord,oldSchema),
                entry.GenotypeKey,StringComparison.Ordinal))
        {
            if(TryBuildMigratedCodexResult(entry,oldRecord,oldSchema,schema,species,out key,out genes,
                    out changed,out error))
                return true;
            key=entry.GenotypeKey;genes=entry.Genes;changed=false;error=null;
        }
        if(evidence.TryResolve(species.Id,entry.GenotypeKey,out oldRecord)&&oldRecord!=null)
        {
            if(TryBuildMigratedCodexResult(entry,oldRecord,oldSchema,schema,species,out key,out genes,
                    out changed,out error))
                return true;
            key=entry.GenotypeKey;genes=entry.Genes;changed=false;error=null;
        }
        int allowed=Math.Min(MaximumSearchAttempts,searchBudget);
        Dictionary<int,int> oldCounts=new();
        Dictionary<string,IReadOnlyList<int>> oldCopyIndices=
            new(StringComparer.Ordinal);
        int searchUsed=0;
        bool foundOldLayout=allowed>0&&TryFindLayout(currentGenes,oldSchema,species.Id,entry.Ploidy,
            entry.GenotypeKey,out oldCounts,out oldCopyIndices,allowed,out searchUsed);
        searchBudget=Math.Max(0,searchBudget-searchUsed);
        if(foundOldLayout)
        {
            oldRecord=new GeneticRecord(1,BuildLayout(currentGenes,oldSchema,species.Id,
                entry.Ploidy,oldCounts,oldCopyIndices));
            if(TryBuildMigratedCodexResult(entry,oldRecord,oldSchema,schema,species,out key,out genes,
                    out changed,out error))
                return true;
            key=entry.GenotypeKey;genes=entry.Genes;changed=false;error=null;
        }

        // 旧哈希只含规范化签名，缺少染色体副本数/稀疏相位；无法由真实物证或有限搜索还原时，
        // 保留原键与知识等级，等待以后观察到等价个体时再建立新旧键关联；不得猜测或删除。
        if(entry.GenotypeKey.Length!=64||!entry.GenotypeKey.All(Uri.IsHexDigit))
        {
            error=$"Codex genotype '{entry.GenotypeKey}' does not match the supported previous definition.";
            return false;
        }
        preserved=true;
        return true;
    }

    private static bool TryBuildMigratedCodexResult(GenotypeKnowledgeEntry entry,GeneticRecord oldRecord,
        GenomeSchema oldSchema,GenomeSchema schema,SpeciesDefinition species,out string key,
        out List<GenotypeGeneEntry> genes,out bool changed,out string? error)
    {
        key=entry.GenotypeKey;genes=entry.Genes;changed=false;error=null;
        if(!TryBuildMigratedFromOldRecord(oldRecord,oldSchema,schema,species,entry.GenotypeKey,out string newKey,
                out var newGenes,out error))
            return false;
        key=newKey;genes=newGenes;
        changed=!string.Equals(newKey,entry.GenotypeKey,StringComparison.Ordinal)||
            !GenesEqual(newGenes,entry.Genes);
        return true;
    }

    private static bool GenesEqual(IReadOnlyList<GenotypeGeneEntry>? first,
        IReadOnlyList<GenotypeGeneEntry>? second)
    {
        if(first==null||second==null||first.Count!=second.Count)return false;
        for(int index=0;index<first.Count;index++)
        {
            if(first[index]==null||second[index]==null||
                !string.Equals(first[index].LocusId,second[index].LocusId,StringComparison.Ordinal)||
                !first[index].Alleles.SequenceEqual(second[index].Alleles))return false;
        }
        return true;
    }

    private static bool TryCurrentMatch(IReadOnlyDictionary<string,IReadOnlyList<string>> genes,
        GenomeSchema schema,string speciesId,int ploidy,string targetKey,ref int searchBudget)
    {
        if(TryInferCompleteRecord(genes,schema,speciesId,ploidy,out var record)&&record!=null)
            return string.Equals(GenotypeSignature.Compute(record,schema),targetKey,StringComparison.Ordinal);
        int allowed=Math.Min(CurrentProbeAttempts,searchBudget);
        if(allowed<=0)return false;
        bool found=TryFindLayout(genes,schema,speciesId,ploidy,targetKey,out _,out _,allowed,out int used);
        searchBudget=Math.Max(0,searchBudget-used);
        return found;
    }

    private static bool ValidateGenes(IReadOnlyDictionary<string,IReadOnlyList<string>>? genes,
        GenomeSchema schema,out string? error)
    {
        error=null;
        if(genes==null)
        {
            error="gene list is missing";
            return false;
        }
        foreach(var pair in genes)
        {
            var locus=schema.Loci.FirstOrDefault(item=>
                string.Equals(item.Id,pair.Key,StringComparison.Ordinal));
            if(locus==null||pair.Value==null||pair.Value.Count==0||pair.Value.Count>16||
                pair.Value.Any(allele=>allele==null||
                    !locus.Alleles.Any(item=>string.Equals(item.Id,allele,StringComparison.Ordinal))))
            {
                error=$"locus '{pair.Key}' is unknown or has invalid alleles";
                return false;
            }
        }
        return true;
    }

    private static bool TryInferCompleteRecord(IReadOnlyDictionary<string,IReadOnlyList<string>> genes,
        GenomeSchema schema,string speciesId,int ploidy,out GeneticRecord? record)
    {
        record=null;
        if(!ValidateGenes(genes,schema,out _)||schema.Chromosomes.Count==0)
            return false;
        var chromosomes=schema.Chromosomes.OrderBy(item=>item.Number).ToArray();
        var counts=new Dictionary<int,int>();
        var positions=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        foreach(var chromosome in chromosomes)
        {
            var onChromosome=genes.Keys.Where(locus=>schema.Loci.Any(item=>
                string.Equals(item.Id,locus,StringComparison.Ordinal)&&
                item.Chromosome==chromosome.Number)).ToArray();
            if(onChromosome.Length==0)
            {
                if(ploidy<=0||ploidy>1024)return false;
                counts[chromosome.Number]=ploidy;
                continue;
            }
            int copies=genes[onChromosome[0]].Count;
            if(copies<=0||copies>1024||
                onChromosome.Any(locus=>genes[locus].Count!=copies))return false;
            counts[chromosome.Number]=copies;
            foreach(string locus in onChromosome)
                positions[locus]=Array.AsReadOnly(Enumerable.Range(0,copies).ToArray());
        }
        record=new GeneticRecord(1,BuildLayout(genes,schema,speciesId,ploidy,counts,positions));
        return true;
    }

    private static bool TryExtractLayout(GeneticRecord? record,GenomeSchema schema,
        out Dictionary<int,int> counts,out Dictionary<string,IReadOnlyList<int>> positions,
        out Dictionary<string,IReadOnlyList<string>> genes)
    {
        counts=new();
        positions=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        var material=record?.Material;
        if(material==null||material.Identity==null||material.Kind!=GeneticMaterialKind.Individual||
            material.Identity.Schema!=schema.Identity||material.Genes==null||material.CopyIndices==null||
            material.Chromosomes==null)return false;
        var chromosomes=schema.Chromosomes.OrderBy(item=>item.Number).ToArray();
        if(chromosomes.Length==0)return false;
        foreach(var chromosome in chromosomes)
        {
            int copies=material.Chromosomes.TryGetValue(chromosome.Number,out int explicitCopies)
                ?explicitCopies:material.Ploidy;
            if(copies<0||copies>1024)return false;
            counts[chromosome.Number]=copies;
        }
        var knownChromosomes=counts;
        if(material.Chromosomes.Any(pair=>!knownChromosomes.ContainsKey(pair.Key)))return false;
        foreach(var pair in material.Genes)
        {
            var locus=schema.Loci.FirstOrDefault(item=>
                string.Equals(item.Id,pair.Key,StringComparison.Ordinal));
            if(locus==null||pair.Value==null||pair.Value.Count==0||pair.Value.Count>16||
                pair.Value.Any(allele=>allele==null||
                    !locus.Alleles.Any(item=>string.Equals(item.Id,allele,StringComparison.Ordinal)))||
                !CopyPositions.TryGet(material,pair.Key,locus.Chromosome,out var indices)||
                indices.Count!=pair.Value.Count)return false;
            int copies=counts[locus.Chromosome];
            int previous=-1;
            var seen=new HashSet<int>();
            foreach(int slot in indices)
            {
                if(slot<0||slot>=copies||slot<=previous||!seen.Add(slot))return false;
                previous=slot;
            }
            genes.Add(pair.Key,Array.AsReadOnly(pair.Value.ToArray()));
            positions.Add(pair.Key,Array.AsReadOnly(indices.ToArray()));
        }
        var knownGenes=genes;
        return material.CopyIndices.All(pair=>knownGenes.ContainsKey(pair.Key));
    }

    private static bool TryProjectToOldSchema(GeneticRecord? record,GenomeSchema oldSchema,
        out GeneticRecord? oldRecord)
    {
        oldRecord=null;
        var material=record?.Material;
        if(material?.Identity==null||material.Identity.Schema==null||material.Genes==null||
            material.CopyIndices==null||material.Chromosomes==null||
            !string.Equals(material.Identity.Schema.Id,oldSchema.Identity.Id,StringComparison.Ordinal)||
            material.Identity.Schema.Version!=oldSchema.Identity.Version)return false;
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var pair in material.Genes)
        {
            if(AddedLoci.Contains(pair.Key,StringComparer.Ordinal))continue;
            if(!oldSchema.Loci.Any(locus=>string.Equals(locus.Id,pair.Key,StringComparison.Ordinal))||
                pair.Value==null)return false;
            genes.Add(pair.Key,Array.AsReadOnly(pair.Value.ToArray()));
        }
        var indices=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        foreach(var pair in material.CopyIndices)
        {
            if(AddedLoci.Contains(pair.Key,StringComparer.Ordinal))continue;
            if(!genes.ContainsKey(pair.Key)||pair.Value==null)return false;
            indices.Add(pair.Key,Array.AsReadOnly(pair.Value.ToArray()));
        }
        oldRecord=record! with
        {
            Material=material with
            {
                Identity=material.Identity with { Schema=oldSchema.Identity },
                Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(indices)
            }
        };
        return true;
    }

    private static bool TryBuildMigratedFromOldRecord(GeneticRecord oldRecord,GenomeSchema oldSchema,
        GenomeSchema schema,SpeciesDefinition species,string oldKey,out string newKey,
        out List<GenotypeGeneEntry> genes,out string? error)
    {
        newKey=string.Empty;genes=new List<GenotypeGeneEntry>();error=null;
        if(!TryExtractLayout(oldRecord,oldSchema,out var counts,out var positions,out var oldGenes))
        {
            error="Old genotype layout is invalid or ambiguous.";
            return false;
        }
        string? oldSignature=GenotypeSignature.Compute(oldRecord,oldSchema);
        if(!string.Equals(oldSignature,oldKey,StringComparison.Ordinal))
        {
            error="Old genotype signature does not match the historical key.";
            return false;
        }
        var newGenes=new Dictionary<string,IReadOnlyList<string>>(oldGenes,StringComparer.Ordinal);
        var newPositions=new Dictionary<string,IReadOnlyList<int>>(positions,StringComparer.Ordinal);
        foreach(string added in AddedLoci)
        {
            var locus=schema.Loci.FirstOrDefault(item=>
                string.Equals(item.Id,added,StringComparison.Ordinal));
            if(locus==null)continue;
            if(!species.InitialGenes.TryGetValue(added,out var template)||template==null||template.Count==0)
                continue;
            if(template.Any(allele=>!string.Equals(allele,template[0],StringComparison.Ordinal)))
            {
                error=$"Added locus '{added}' has no deterministic unfavorable default template.";
                return false;
            }
            if(newGenes.ContainsKey(added))
            {
                error=$"Old genotype unexpectedly contains added locus '{added}'.";
                return false;
            }
            int copies=counts.TryGetValue(locus.Chromosome,out int chromosomeCopies)
                ?chromosomeCopies:oldRecord.Material.Ploidy;
            if(copies<=0)continue;
            newGenes.Add(added,Array.AsReadOnly(Enumerable.Repeat(template[0],copies).ToArray()));
            newPositions.Add(added,Array.AsReadOnly(Enumerable.Range(0,copies).ToArray()));
        }
        var record=BuildLayout(newGenes,schema,species.Id,oldRecord.Material.Ploidy,counts,newPositions);
        string? signature=GenotypeSignature.Compute(new GeneticRecord(1,record),schema);
        if(string.IsNullOrWhiteSpace(signature))
        {
            error=$"Codex genotype '{oldKey}' cannot be reconstructed under the current definition.";
            return false;
        }
        newKey=signature!;
        genes=newGenes.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new GenotypeGeneEntry
        {
            LocusId=pair.Key,
            Alleles=pair.Value.ToList()
        }).ToList();
        return true;
    }

    /// <summary>
    /// 以后观察到合法个体时，以其旧版投影计算历史签名；仅在旧键精确命中时把旧知识迁移到
    /// “旧等位基因 + 每个实际染色体副本的已确认默认等位基因”的当前键。含新有利等位基因的个体
    /// 当前签名不同，旧知识不会误授予该个体；检测引用同步改键，重复执行幂等。
    /// </summary>
    internal static bool TryResolveObservedLegacy(CodexSaveState? state,GeneticRecord? record,
        SpeciesDefinition? species,GenomeSchema? schema)
    {
        if(state==null||record?.Material==null||species==null||schema==null||
            record.Material.Kind!=GeneticMaterialKind.Individual||
            !string.Equals(record.Material.Identity?.SpeciesId,species.Id,StringComparison.Ordinal)||
            record.Material.Identity?.Schema!=schema.Identity)return false;
        var oldSchema=WithoutAddedLoci(schema);
        if(!TryProjectToOldSchema(record,oldSchema,out var oldProjection)||oldProjection==null)
            return false;
        string? oldSignature=GenotypeSignature.Compute(oldProjection,oldSchema);
        if(string.IsNullOrWhiteSpace(oldSignature))return false;
        var entry=state.Genotypes.FirstOrDefault(item=>item!=null&&
            string.Equals(item.SpeciesId,species.Id,StringComparison.Ordinal)&&
            string.Equals(item.SchemaId,schema.Identity.Id,StringComparison.Ordinal)&&
            item.SchemaVersion==schema.Identity.Version&&
            string.Equals(item.GenotypeKey,oldSignature,StringComparison.Ordinal)&&
            !item.Genes.Any(gene=>gene!=null&&AddedLoci.Contains(gene.LocusId,StringComparer.Ordinal)));
        if(entry==null)return false;
        if(!TryBuildMigratedFromOldRecord(oldProjection,oldSchema,schema,species,oldSignature,
                out string newKey,out var newGenes,out _))return false;
        if(string.Equals(newKey,entry.GenotypeKey,StringComparison.Ordinal))return false;
        bool changed=false;
        var existing=state.Genotypes.FirstOrDefault(item=>item!=null&&!ReferenceEquals(item,entry)&&
            string.Equals(item.SpeciesId,species.Id,StringComparison.Ordinal)&&
            string.Equals(item.SchemaId,schema.Identity.Id,StringComparison.Ordinal)&&
            item.SchemaVersion==schema.Identity.Version&&
            string.Equals(item.GenotypeKey,newKey,StringComparison.Ordinal));
        if(existing!=null)
        {
            if(existing.Level<entry.Level)
            {
                existing.Level=entry.Level;
                changed=true;
            }
            if(state.Genotypes.Remove(entry))changed=true;
            AddNewAlleleKnowledge(state,existing,species,schema);
        }
        else
        {
            entry.GenotypeKey=newKey;
            entry.Genes=newGenes;
            AddNewAlleleKnowledge(state,entry,species,schema);
            changed=true;
        }
        foreach(var detection in state.Detections)
        {
            if(detection==null||
                !string.Equals(detection.SpeciesId,species.Id,StringComparison.Ordinal)||
                !string.Equals(detection.SchemaId,schema.Identity.Id,StringComparison.Ordinal)||
                detection.SchemaVersion!=schema.Identity.Version||
                !string.Equals(detection.GenotypeKey,oldSignature,StringComparison.Ordinal))continue;
            detection.GenotypeKey=newKey;
            changed=true;
        }
        return changed;
    }

    private sealed class CodexEvidenceIndex
    {
        private readonly Dictionary<(string SpeciesId,string Signature),GeneticRecord> records;

        private CodexEvidenceIndex(Dictionary<(string SpeciesId,string Signature),GeneticRecord> records)=>
            this.records=records;

        internal static CodexEvidenceIndex Build(GeneticsCatalog catalog,
            IReadOnlyList<GeneticRecord>? materials,VarietySaveState? varieties)
        {
            var records=new Dictionary<(string SpeciesId,string Signature),GeneticRecord>();
            void Add(SpeciesDefinition species,GenomeSchema oldSchema,GeneticRecord? record)
            {
                if(record?.Material==null)return;
                if(!TryProjectToOldSchema(record,oldSchema,out var oldRecord)||oldRecord==null)return;
                if(!TryExtractLayout(oldRecord,oldSchema,out _,out _,out _))return;
                string? signature=GenotypeSignature.Compute(oldRecord,oldSchema);
                if(string.IsNullOrWhiteSpace(signature))return;
                records.TryAdd((species.Id,signature!),oldRecord);
            }
            if(materials!=null)
            {
                foreach(var record in materials)
                {
                    if(record?.Material?.Identity==null)continue;
                    var species=catalog.Species.FirstOrDefault(item=>item!=null&&
                        string.Equals(item.Id,record.Material.Identity.SpeciesId,StringComparison.Ordinal));
                    if(species==null||record.Material.Identity.Schema!=species.Schema)continue;
                    var schema=catalog.Schemas.FirstOrDefault(item=>item!=null&&item.Identity==species.Schema);
                    if(schema==null)continue;
                    Add(species,WithoutAddedLoci(schema),record);
                }
            }
            if(varieties?.Varieties!=null)
            {
                foreach(var variety in varieties.Varieties)
                {
                    if(variety==null)continue;
                    var species=catalog.Species.FirstOrDefault(item=>item!=null&&
                        string.Equals(item.Id,variety.SpeciesId,StringComparison.Ordinal));
                    if(species==null)continue;
                    var schema=catalog.Schemas.FirstOrDefault(item=>item!=null&&item.Identity==species.Schema);
                    if(schema==null)continue;
                    var oldSchema=WithoutAddedLoci(schema);
                    GeneticRecord? oldRecord=null;
                    if(TryDecodeVarietyKey(variety.GenotypeKey,species,oldSchema,out var parsedOld)&&
                        parsedOld!=null)
                        oldRecord=parsedOld;
                    else if(TryDecodeVarietyKey(variety.GenotypeKey,species,schema,out var parsedCurrent)&&
                        parsedCurrent!=null&&
                        TryProjectToOldSchema(parsedCurrent,oldSchema,out var projected)&&projected!=null)
                        oldRecord=projected;
                    if(oldRecord==null)continue;
                    Add(species,oldSchema,oldRecord);
                }
            }
            return new(records);
        }

        internal bool TryResolve(string speciesId,string signature,out GeneticRecord? record)=>
            records.TryGetValue((speciesId,signature),out record);
    }

    private static bool TryDecodeVarietyKey(string? source,SpeciesDefinition species,GenomeSchema schema,
        out GeneticRecord? record)
    {
        record=null;
        if(string.IsNullOrWhiteSpace(source)||!source.StartsWith(VarietyPrefix,StringComparison.Ordinal))
            return false;
        int position=VarietyPrefix.Length;
        if(!ReadField(source,ref position,out string speciesId)||
            !ReadField(source,ref position,out string schemaId)||
            !ReadInt(source,ref position,out int version)||
            !ReadInt(source,ref position,out int kind)||
            !ReadInt(source,ref position,out int ploidy)||
            !ReadInt(source,ref position,out int chromosomeCount))
            return false;
        if(!string.Equals(speciesId,species.Id,StringComparison.Ordinal)||
            !string.Equals(schemaId,schema.Identity.Id,StringComparison.Ordinal)||
            version!=schema.Identity.Version||kind!=(int)GeneticMaterialKind.Individual||ploidy<0||
            chromosomeCount!=schema.Chromosomes.Count)return false;
        var ordered=schema.Chromosomes.OrderBy(item=>item.Number).ToArray();
        var counts=new Dictionary<int,int>();
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        var positions=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        for(int chromosomeIndex=0;chromosomeIndex<chromosomeCount;chromosomeIndex++)
        {
            if(!ReadInt(source,ref position,out int number)||
                !ReadInt(source,ref position,out int copies)||copies<0||copies>1024||
                number!=ordered[chromosomeIndex].Number)return false;
            var slots=new string[copies];
            for(int copy=0;copy<copies;copy++)
            {
                if(!ReadField(source,ref position,out string slot))return false;
                slots[copy]=slot;
            }
            counts[number]=copies;
            var loci=schema.Loci.Where(locus=>locus.Chromosome==number)
                .OrderBy(locus=>locus.Id,StringComparer.Ordinal).ToArray();
            var alleleValues=new List<string>?[loci.Length];
            var positionValues=new List<int>?[loci.Length];
            for(int copy=0;copy<copies;copy++)
            {
                if(!TryParseSlot(slots[copy],loci.Length,out var slotAlleles))return false;
                for(int locusIndex=0;locusIndex<loci.Length;locusIndex++)
                {
                    string? allele=slotAlleles[locusIndex];
                    if(allele==null)continue;
                    alleleValues[locusIndex]??=new List<string>();
                    positionValues[locusIndex]??=new List<int>();
                    alleleValues[locusIndex]!.Add(allele);
                    positionValues[locusIndex]!.Add(copy);
                }
            }
            for(int locusIndex=0;locusIndex<loci.Length;locusIndex++)
            {
                if(alleleValues[locusIndex]==null||positionValues[locusIndex]==null)continue;
                genes.Add(loci[locusIndex].Id,Array.AsReadOnly(alleleValues[locusIndex]!.ToArray()));
                positions.Add(loci[locusIndex].Id,Array.AsReadOnly(positionValues[locusIndex]!.ToArray()));
            }
        }
        if(position!=source.Length)return false;
        var material=new GeneticMaterial(new GeneticIdentity(species.Id,schema.Identity,null),
            GeneticMaterialKind.Individual,ploidy,
            new ReadOnlyDictionary<int,int>(counts),new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes))
        {
            CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(positions)
        };
        record=new GeneticRecord(1,material);
        return true;
    }

    /// <summary>
    /// 用旧基因型键作为唯一线索重建真实染色体副本数和稀疏相位。先尝试常见完整布局，再在明确
    /// 有界范围内穷举；只有计算结果精确命中目标键才返回，超限、非法或歧义均失败闭锁。
    /// </summary>
    private static bool TryFindLayout(IReadOnlyDictionary<string,IReadOnlyList<string>> genes,
        GenomeSchema schema,string speciesId,int ploidy,string targetKey,
        out Dictionary<int,int> counts,out Dictionary<string,IReadOnlyList<int>> copyIndices,
        int maximumAttempts,out int attemptsUsed)
    {
        counts=new();
        copyIndices=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        attemptsUsed=0;
        if(genes.Count==0||ploidy<=0||maximumAttempts<=0||string.IsNullOrWhiteSpace(targetKey)||targetKey.Length!=64||
            !targetKey.All(Uri.IsHexDigit))
            return false;
        int maximumAlleles=0;
        foreach(var pair in genes)
        {
            var locus=schema.Loci.FirstOrDefault(item=>string.Equals(item.Id,pair.Key,StringComparison.Ordinal));
            if(locus==null||pair.Value==null||pair.Value.Count==0||
                pair.Value.Any(allele=>!locus.Alleles.Any(item=>string.Equals(item.Id,allele,StringComparison.Ordinal))))
                return false;
            maximumAlleles=Math.Max(maximumAlleles,pair.Value.Count);
        }
        var chromosomes=schema.Chromosomes.OrderBy(item=>item.Number).ToArray();
        if(chromosomes.Length==0)return false;
        int limit=Math.Max(8,Math.Max(ploidy+4,maximumAlleles));
        var candidates=new List<int>[chromosomes.Length];
        for(int index=0;index<chromosomes.Length;index++)
        {
            var chromosome=chromosomes[index];
            int required=genes.Where(pair=>schema.Loci.Any(locus=>
                    string.Equals(locus.Id,pair.Key,StringComparison.Ordinal)&&
                    locus.Chromosome==chromosome.Number))
                .Select(pair=>pair.Value.Count).DefaultIfEmpty(0).Max();
            var values=new List<int>();
            void Add(int value)
            {
                if(value>=required&&value>=0&&value<=limit&&!values.Contains(value))values.Add(value);
            }
            Add(ploidy);
            Add(required);
            for(int value=required;value<=limit;value++)Add(value);
            if(values.Count==0)return false;
            candidates[index]=values;
        }
        var loci=schema.Loci.Where(locus=>genes.ContainsKey(locus.Id))
            .OrderBy(locus=>locus.Chromosome).ThenBy(locus=>locus.Id,StringComparer.Ordinal).ToArray();
        var chromosomeIndexes=chromosomes.Select((chromosome,index)=>(chromosome.Number,index))
            .ToDictionary(item=>item.Number,item=>item.index);
        int[] chosen=new int[chromosomes.Length];
        int attempts=0;
        bool found=false;
        Dictionary<int,int>? foundCounts=null;
        Dictionary<string,IReadOnlyList<int>>? foundPositions=null;
        var positions=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);

        void SearchPositions(int index,IReadOnlyDictionary<int,int> map)
        {
            if(found||attempts>=maximumAttempts)return;
            if(index==loci.Length)
            {
                attempts++;
                string? signature=GenotypeSignature.ComputeLayout(speciesId,schema,
                    GeneticMaterialKind.Individual,ploidy,map,genes,positions);
                if(string.Equals(signature,targetKey,StringComparison.Ordinal))
                {
                    found=true;
                    foundCounts=map.ToDictionary(pair=>pair.Key,pair=>pair.Value);
                    foundPositions=positions.ToDictionary(pair=>pair.Key,
                        pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),
                        StringComparer.Ordinal);
                }
                return;
            }
            var locus=loci[index];
            int copies=chosen[chromosomeIndexes[locus.Chromosome]];
            int alleleCount=genes[locus.Id].Count;
            if(alleleCount>copies)return;
            foreach(int[] combination in Combinations(copies,alleleCount))
            {
                positions[locus.Id]=combination;
                SearchPositions(index+1,map);
                if(found||attempts>=maximumAttempts)return;
            }
        }

        void SearchCounts(int index)
        {
            if(found||attempts>=maximumAttempts)return;
            if(index==chromosomes.Length)
            {
                var map=chromosomes.Select((chromosome,position)=>
                    (chromosome.Number,Copies:chosen[position])).ToDictionary(item=>item.Number,item=>item.Copies);
                SearchPositions(0,map);
                return;
            }
            foreach(int value in candidates[index])
            {
                chosen[index]=value;
                SearchCounts(index+1);
                if(found||attempts>=maximumAttempts)return;
            }
        }

        SearchCounts(0);
        attemptsUsed=attempts;
        if(!found||foundCounts==null||foundPositions==null)return false;
        counts=foundCounts;
        copyIndices=foundPositions;
        return true;
    }

    private static GeneticMaterial BuildLayout(IReadOnlyDictionary<string,IReadOnlyList<string>> genes,
        GenomeSchema schema,string speciesId,int ploidy,IReadOnlyDictionary<int,int> chromosomes,
        IReadOnlyDictionary<string,IReadOnlyList<int>> copyIndices)
    {
        var cleanGenes=genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var cleanIndices=copyIndices.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<int>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        return new GeneticMaterial(new GeneticIdentity(speciesId,schema.Identity,null),
            GeneticMaterialKind.Individual,ploidy,
            new ReadOnlyDictionary<int,int>(chromosomes.ToDictionary(pair=>pair.Key,pair=>pair.Value)),
            new ReadOnlyDictionary<string,IReadOnlyList<string>>(cleanGenes))
        {
            CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(cleanIndices)
        };
    }

    private static IEnumerable<int[]> Combinations(int total,int count)
    {
        if(count<0||count>total)yield break;
        if(count==0)
        {
            yield return Array.Empty<int>();
            yield break;
        }
        int[] indices=Enumerable.Range(0,count).ToArray();
        while(true)
        {
            yield return indices.ToArray();
            int position=count-1;
            while(position>=0&&indices[position]==total-count+position)position--;
            if(position<0)yield break;
            indices[position]++;
            for(int index=position+1;index<count;index++)indices[index]=indices[index-1]+1;
        }
    }

    private static Dictionary<string,IReadOnlyList<string>>? ReadGenes(IReadOnlyList<GenotypeGeneEntry>? entries,
        out string? error)
    {
        error=null;
        if(entries==null)
        {
            error="gene list is missing";
            return null;
        }
        var result=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var entry in entries)
        {
            if(entry==null||string.IsNullOrWhiteSpace(entry.LocusId)||entry.Alleles==null||entry.Alleles.Count==0)
            {
                error="gene entry is empty or invalid";
                return null;
            }
            if(!result.TryAdd(entry.LocusId,Array.AsReadOnly(entry.Alleles.ToArray())))
            {
                error="duplicate locus";
                return null;
            }
        }
        return result;
    }

    private static GenomeSchema WithoutAddedLoci(GenomeSchema schema)=>new(schema.Identity,schema.Chromosomes,
        Array.AsReadOnly(schema.Loci.Where(locus=>
            !AddedLoci.Contains(locus.Id,StringComparer.Ordinal)).ToArray()));

    private static bool TryMigrateVarietyKey(string? source,SpeciesDefinition species,GenomeSchema schema,
        out string migrated,out bool changed,out string? error)
    {
        migrated=source??string.Empty;changed=false;error=null;
        if(string.IsNullOrWhiteSpace(source)||!source.StartsWith(VarietyPrefix,StringComparison.Ordinal))
        {
            error="Variety genotype key has an unsupported prefix.";
            return false;
        }
        int position=VarietyPrefix.Length;
        if(!ReadField(source,ref position,out string speciesId)||
            !ReadField(source,ref position,out string schemaId)||
            !ReadInt(source,ref position,out int version)||
            !ReadInt(source,ref position,out int kind)||
            !ReadInt(source,ref position,out int ploidy)||
            !ReadInt(source,ref position,out int chromosomeCount))
        {
            error="Variety genotype key has an invalid header.";
            return false;
        }
        if(!string.Equals(speciesId,species.Id,StringComparison.Ordinal)||
            !string.Equals(schemaId,schema.Identity.Id,StringComparison.Ordinal)||
            version!=schema.Identity.Version||kind!=(int)GeneticMaterialKind.Individual||ploidy<0||
            chromosomeCount!=schema.Chromosomes.Count)
        {
            error="Variety genotype key does not match the current species or Schema.";
            return false;
        }
        var chromosomes=new List<(int Number,int Copies,string[] Slots)>();
        for(int index=0;index<chromosomeCount;index++)
        {
            if(!ReadInt(source,ref position,out int number)||!ReadInt(source,ref position,out int copies)||
                copies<0||copies>1024)
            {
                error="Variety genotype key has invalid chromosome copy data.";
                return false;
            }
            var slots=new string[copies];
            for(int copy=0;copy<copies;copy++)
            {
                if(!ReadField(source,ref position,out string slot))
                {
                    error="Variety genotype key is truncated.";
                    return false;
                }
                slots[copy]=slot;
            }
            chromosomes.Add((number,copies,slots));
        }
        if(position!=source.Length)
        {
            error="Variety genotype key has trailing data.";
            return false;
        }
        var orderedChromosomes=schema.Chromosomes.OrderBy(item=>item.Number).ToArray();
        if(chromosomes.Count!=orderedChromosomes.Length)
        {
            error="Variety genotype key chromosome count is invalid.";
            return false;
        }
        bool oldPossible=true,currentPossible=true;
        var oldFields=new Dictionary<int,string?[][]>();
        for(int chromosomeIndex=0;chromosomeIndex<orderedChromosomes.Length;chromosomeIndex++)
        {
            var chromosome=orderedChromosomes[chromosomeIndex];
            var decoded=chromosomes[chromosomeIndex];
            if(decoded.Number!=chromosome.Number||decoded.Copies<0)
            {
                error="Variety genotype key chromosome order is invalid.";
                return false;
            }
            var currentLoci=schema.Loci.Where(locus=>locus.Chromosome==chromosome.Number)
                .OrderBy(locus=>locus.Id,StringComparer.Ordinal).ToArray();
            var oldLoci=currentLoci.Where(locus=>!AddedLoci.Contains(locus.Id,StringComparer.Ordinal)).ToArray();
            bool chromosomeOld=true,chromosomeCurrent=true;
            var oldRows=new string?[decoded.Copies][];
            for(int slot=0;slot<decoded.Copies;slot++)
            {
                bool parsedOld=TryParseSlot(decoded.Slots[slot],oldLoci.Length,out var oldAlleles);
                bool parsedCurrent=TryParseSlot(decoded.Slots[slot],currentLoci.Length,out _);
                chromosomeOld&=parsedOld;
                chromosomeCurrent&=parsedCurrent;
                if(parsedOld)oldRows[slot]=oldAlleles;
            }
            oldPossible&=chromosomeOld;
            currentPossible&=chromosomeCurrent;
            if(chromosomeOld)oldFields[chromosome.Number]=oldRows;
        }
        if(currentPossible)
        {
            migrated=source;
            changed=false;
            return true;
        }
        if(!oldPossible||!oldFields.TryGetValue(orderedChromosomes[0].Number,out _))
        {
            error="Variety genotype key does not match the supported previous definition.";
            return false;
        }
        var builder=new StringBuilder(VarietyPrefix);
        AppendField(builder,species.Id);
        AppendField(builder,schema.Identity.Id);
        AppendInt(builder,schema.Identity.Version);
        AppendInt(builder,(int)GeneticMaterialKind.Individual);
        AppendInt(builder,ploidy);
        AppendInt(builder,orderedChromosomes.Length);
        for(int chromosomeIndex=0;chromosomeIndex<orderedChromosomes.Length;chromosomeIndex++)
        {
            var chromosome=orderedChromosomes[chromosomeIndex];
            var decoded=chromosomes[chromosomeIndex];
            var currentLoci=schema.Loci.Where(locus=>locus.Chromosome==chromosome.Number)
                .OrderBy(locus=>locus.Id,StringComparer.Ordinal).ToArray();
            var oldLoci=currentLoci.Where(locus=>!AddedLoci.Contains(locus.Id,StringComparer.Ordinal)).ToArray();
            var oldRows=oldFields[chromosome.Number];
            var oldIndex=oldLoci.Select((locus,index)=>(locus.Id,index))
                .ToDictionary(item=>item.Id,item=>item.index,StringComparer.Ordinal);
            var newSlots=new List<string>(decoded.Copies);
            for(int slot=0;slot<decoded.Copies;slot++)
            {
                var slotBuilder=new StringBuilder();
                foreach(var locus in currentLoci)
                {
                    string? allele;
                    if(oldIndex.TryGetValue(locus.Id,out int previous))
                        allele=oldRows[slot][previous];
                    else if(species.InitialGenes.TryGetValue(locus.Id,out var template)&&
                        template!=null&&template.Count>0)
                        allele=template[0];
                    else allele=null;
                    if(allele==null)slotBuilder.Append("!;");
                    else slotBuilder.Append(allele.Length.ToString(CultureInfo.InvariantCulture))
                        .Append(':').Append(allele).Append(';');
                }
                newSlots.Add(slotBuilder.ToString());
            }
            newSlots.Sort(StringComparer.Ordinal);
            AppendInt(builder,chromosome.Number);
            AppendInt(builder,decoded.Copies);
            foreach(string slot in newSlots)AppendField(builder,slot);
        }
        migrated=builder.ToString();
        if(!VarietyGenotypeIdentity.TryParse(migrated,out _))
        {
            error="Migrated variety genotype key is not canonical.";
            return false;
        }
        changed=!string.Equals(migrated,source,StringComparison.Ordinal);
        return true;
    }

    private static bool TryParseSlot(string? slot,int locusCount,out string?[] alleles)
    {
        alleles=Array.Empty<string?>();
        if(slot==null||locusCount<0)return false;
        var values=new string?[locusCount];
        int position=0;
        for(int index=0;index<locusCount;index++)
        {
            if(position+1<slot.Length&&slot[position]=='!'&&slot[position+1]==';')
            {
                values[index]=null;
                position+=2;
                continue;
            }
            int colon=slot.IndexOf(':',position);
            if(colon<=position)return false;
            int length=0;
            for(int digitIndex=position;digitIndex<colon;digitIndex++)
            {
                char digit=slot[digitIndex];
                if(digit<'0'||digit>'9'||length>(int.MaxValue-digit-'0')/10)return false;
                length=length*10+(digit-'0');
            }
            int start=colon+1;
            if(length<0||start+length>=slot.Length||slot[start+length]!=';')return false;
            values[index]=slot.Substring(start,length);
            position=start+length+1;
        }
        if(position!=slot.Length)return false;
        alleles=values;
        return true;
    }

    private static void AppendField(StringBuilder builder,string value)=>builder
        .Append(value.Length.ToString(CultureInfo.InvariantCulture)).Append(':').Append(value).Append(';');

    private static void AppendInt(StringBuilder builder,int value)=>
        AppendField(builder,value.ToString(CultureInfo.InvariantCulture));

    private static bool ReadField(string key,ref int position,out string value)
    {
        value=string.Empty;
        int colon=key.IndexOf(':',position);
        if(colon<=position)return false;
        int length=0;
        for(int index=position;index<colon;index++)
        {
            char digit=key[index];
            if(digit<'0'||digit>'9'||length>(int.MaxValue-digit-'0')/10)return false;
            length=length*10+(digit-'0');
        }
        int start=colon+1;
        if(length<0||start+length>=key.Length||key[start+length]!=';')return false;
        value=key.Substring(start,length);
        position=start+length+1;
        return true;
    }

    private static bool ReadInt(string key,ref int position,out int value)
    {
        value=0;
        if(!ReadField(key,ref position,out string text)||text.Length==0||
            text.Length>1&&text[0]=='0'||!int.TryParse(text,NumberStyles.None,CultureInfo.InvariantCulture,out value))
            return false;
        return string.Equals(value.ToString(CultureInfo.InvariantCulture),text,StringComparison.Ordinal);
    }
}
