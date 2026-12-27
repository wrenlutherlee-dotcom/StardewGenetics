using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Base;

/// <summary>Base 定义键迁移结果；失败时必须保留原状态且不得单独持久化。</summary>
internal sealed record DefinitionKeyMigrationOutcome(bool Success,bool Changed,string? Error);

/// <summary>
/// Alpha.5-D 品种完整基因型键与图鉴基因型/检测键的一次性迁移：
/// 只识别当前 Schema 移除正式新增位点后可精确验证的旧结构；保留品种身份、知识等级和可见性。
/// </summary>
internal static class DefinitionKeyMigration
{
    private const string VarietyPrefix=VarietyContract.GenotypeKeyPrefix;
    private const int MaximumSearchAttempts=65536;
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
        GeneticsCatalog? catalog,out CodexSaveState? migrated)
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
            var keyMap=new Dictionary<(string SpeciesId,string Key),string>();
            var currentKeys=new HashSet<(string SpeciesId,string Key)>();
            foreach(var entry in clone.Genotypes)
            {
                if(!TryResolve(catalog,entry.SpeciesId,out var species,out var schema,entry.SchemaId,
                        entry.SchemaVersion)||species==null||schema==null)
                    return new(false,false,$"Codex genotype species '{entry.SpeciesId}' is unavailable.");
                if(!TryMigrateCodexEntry(entry,species,schema,out string key,out var genes,out bool entryChanged,
                        out string? error))
                    return new(false,false,error);
                currentKeys.Add((entry.SpeciesId,key));
                if(!entryChanged)
                {
                    currentKeys.Add((entry.SpeciesId,entry.GenotypeKey));
                    continue;
                }
                if(!keyMap.TryAdd((entry.SpeciesId,entry.GenotypeKey),key))
                    return new(false,false,$"Codex genotype key '{entry.GenotypeKey}' is ambiguous.");
                entry.GenotypeKey=key;
                entry.Genes=genes;
                AddNewAlleleKnowledge(clone,entry,species,schema);
                changed=true;
            }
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
            return new(true,changed,null);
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
        GenomeSchema schema,out string key,out List<GenotypeGeneEntry> genes,out bool changed,out string? error)
    {
        key=entry.GenotypeKey;genes=entry.Genes;changed=false;error=null;
        var currentGenes=ReadGenes(entry.Genes,out string? geneError);
        if(currentGenes==null)
        {
            error=$"Codex genotype '{entry.GenotypeKey}' is invalid: {geneError}.";
            return false;
        }
        bool hasAddedLoci=currentGenes.Keys.Any(locus=>AddedLoci.Contains(locus,StringComparer.Ordinal));
        if(hasAddedLoci&&TryFindLayout(currentGenes,schema,species.Id,entry.Ploidy,entry.GenotypeKey,
                out _,out _))
        {
            key=entry.GenotypeKey;
            genes=entry.Genes;
            return true;
        }
        if(hasAddedLoci)
        {
            error=$"Codex genotype '{entry.GenotypeKey}' is neither current nor a legacy record without added loci.";
            return false;
        }
        if(!hasAddedLoci&&TryFindLayout(currentGenes,schema,species.Id,entry.Ploidy,entry.GenotypeKey,
                out _,out _,CurrentProbeAttempts))
        {
            key=entry.GenotypeKey;
            genes=entry.Genes;
            return true;
        }

        var oldSchema=WithoutAddedLoci(schema);
        var oldGenes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var pair in currentGenes)
        {
            if(AddedLoci.Contains(pair.Key,StringComparer.Ordinal))continue;
            oldGenes.Add(pair.Key,pair.Value);
        }
        if(!TryFindLayout(oldGenes,oldSchema,species.Id,entry.Ploidy,entry.GenotypeKey,
                out var oldCounts,out var oldCopyIndices))
        {
            if(TryFindLayout(currentGenes,schema,species.Id,entry.Ploidy,entry.GenotypeKey,
                    out _,out _))
            {
                key=entry.GenotypeKey;
                genes=entry.Genes;
                return true;
            }
            error=$"Codex genotype '{entry.GenotypeKey}' does not match the supported previous definition.";
            return false;
        }
        var newGenes=new Dictionary<string,IReadOnlyList<string>>(oldGenes,StringComparer.Ordinal);
        var newCopyIndices=oldCopyIndices.ToDictionary(pair=>pair.Key,pair=>pair.Value,
            StringComparer.Ordinal);
        foreach(string added in AddedLoci)
        {
            if(!schema.Loci.Any(locus=>string.Equals(locus.Id,added,StringComparison.Ordinal)))continue;
            if(!species.InitialGenes.TryGetValue(added,out var template)||template==null||template.Count==0)
                continue;
            var locus=schema.Loci.First(item=>string.Equals(item.Id,added,StringComparison.Ordinal));
            int copies=oldCounts.TryGetValue(locus.Chromosome,out int count)?count:entry.Ploidy;
            if(copies<=0)continue;
            newGenes.Add(added,Array.AsReadOnly(Enumerable.Repeat(template[0],copies).ToArray()));
            newCopyIndices.Add(added,Array.AsReadOnly(Enumerable.Range(0,copies).ToArray()));
        }
        string? newKey=GenotypeSignature.Compute(new GeneticRecord(1,
            BuildLayout(genes:newGenes,schema,species.Id,entry.Ploidy,oldCounts,newCopyIndices)),schema);
        if(string.IsNullOrWhiteSpace(newKey))
        {
            error=$"Codex genotype '{entry.GenotypeKey}' cannot be reconstructed under the current definition.";
            return false;
        }
        key=newKey;
        genes=newGenes.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new GenotypeGeneEntry
        {
            LocusId=pair.Key,
            Alleles=pair.Value.ToList()
        }).ToList();
        changed=true;
        return true;
    }

    /// <summary>
    /// 用旧基因型键作为唯一线索重建真实染色体副本数和稀疏相位。先尝试常见完整布局，再在明确
    /// 有界范围内穷举；只有计算结果精确命中目标键才返回，超限、非法或歧义均失败闭锁。
    /// </summary>
    private static bool TryFindLayout(IReadOnlyDictionary<string,IReadOnlyList<string>> genes,
        GenomeSchema schema,string speciesId,int ploidy,string targetKey,
        out Dictionary<int,int> counts,out Dictionary<string,IReadOnlyList<int>> copyIndices,
        int maximumAttempts=MaximumSearchAttempts)
    {
        counts=new();
        copyIndices=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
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

        void SearchPositions(int index)
        {
            if(found||attempts>=maximumAttempts)return;
            if(index==loci.Length)
            {
                attempts++;
                var map=chromosomes.Select((chromosome,position)=>
                    (chromosome.Number,Copies:chosen[position])).ToDictionary(item=>item.Number,item=>item.Copies);
                var material=BuildLayout(genes,schema,speciesId,ploidy,map,positions);
                string? signature=GenotypeSignature.Compute(new GeneticRecord(1,material),schema);
                if(string.Equals(signature,targetKey,StringComparison.Ordinal))
                {
                    found=true;
                    foundCounts=map;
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
                positions[locus.Id]=Array.AsReadOnly(combination);
                SearchPositions(index+1);
                if(found||attempts>=maximumAttempts)return;
            }
        }

        void SearchCounts(int index)
        {
            if(found||attempts>=maximumAttempts)return;
            if(index==chromosomes.Length)
            {
                SearchPositions(0);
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
