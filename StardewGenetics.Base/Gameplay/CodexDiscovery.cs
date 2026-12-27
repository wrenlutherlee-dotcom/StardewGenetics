using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;

namespace StardewGenetics.Base;

/// <summary>接触或观察遗传材料时产生的自动发现方式。</summary>
internal enum ObserveMode
{
    Encounter,
    Observe
}

/// <summary>自动发现处理结果。</summary>
internal enum DiscoveryOutcome
{
    InvalidMaterial,
    Unchanged,
    Changed
}

/// <summary>规范化基因型签名；与 Core 遗传等价语义保持一致，不依赖材料身份。</summary>
internal static class GenotypeSignature
{
    internal static string? Compute(GeneticRecord? record,GenomeSchema? schema)
    {
        if(record?.Material==null||schema==null)return null;
        var material=record.Material;
        if(material.Identity.Schema!=schema.Identity)return null;
        if(material.Ploidy<0)return null;
        return ComputeLayout(material.Identity.SpeciesId,schema,material.Kind,material.Ploidy,
            material.Chromosomes,material.Genes,material.CopyIndices);
    }

    /// <summary>
    /// 以已分离的基因、染色体副本数与副本位置直接计算同一规范化签名，避免迁移布局搜索为每次尝试
    /// 构造完整材料对象与包装字典；不写材料、不改规则。
    /// </summary>
    internal static string? ComputeLayout(string? speciesId,GenomeSchema? schema,GeneticMaterialKind kind,
        int ploidy,IReadOnlyDictionary<int,int>? chromosomes,
        IReadOnlyDictionary<string,IReadOnlyList<string>>? genes,
        IReadOnlyDictionary<string,IReadOnlyList<int>>? copyIndices)
    {
        if(string.IsNullOrWhiteSpace(speciesId)||schema==null||schema.Identity==null||
            chromosomes==null||genes==null||copyIndices==null||ploidy<0)return null;
        var builder=new StringBuilder();
        builder.Append(speciesId).Append('|')
            .Append(schema.Identity.Id).Append('|')
            .Append(schema.Identity.Version).Append('|')
            .Append((int)kind).Append('|')
            .Append(ploidy);
        foreach(var chromosome in schema.Chromosomes.OrderBy(item=>item.Number))
        {
            int copies=chromosomes.GetValueOrDefault(chromosome.Number,ploidy);
            if(copies<0)return null;
            var loci=schema.Loci.Where(locus=>locus.Chromosome==chromosome.Number)
                .OrderBy(locus=>locus.Id,StringComparer.Ordinal).ToArray();
            var slots=Enumerable.Range(0,copies).Select(_=>new string?[loci.Length]).ToArray();
            for(int j=0;j<loci.Length;j++)
            {
                var locus=loci[j];
                if(!genes.TryGetValue(locus.Id,out var alleles))continue;
                if(!copyIndices.TryGetValue(locus.Id,out var indices)||indices==null)
                {
                    if(alleles.Count!=copies)return null;
                    indices=Enumerable.Range(0,copies).ToArray();
                }
                for(int k=0;k<indices.Count;k++)
                {
                    if(k>=alleles.Count)return null;
                    int slot=indices[k];
                    if(slot<0||slot>=slots.Length)return null;
                    slots[slot][j]=alleles[k];
                }
            }
            var signatures=slots.Select(SlotSignature).OrderBy(value=>value,StringComparer.Ordinal).ToArray();
            builder.Append("|c").Append(chromosome.Number).Append(':')
                .Append(string.Join("/",signatures));
        }
        var bytes=SHA256.HashData(Encoding.UTF8.GetBytes(builder.ToString()));
        return Convert.ToHexString(bytes);
    }

    private static string SlotSignature(string?[] alleles)
    {
        var builder=new StringBuilder();
        foreach(var allele in alleles)
        {
            if(allele==null){builder.Append("!;");continue;}
            builder.Append(allele.Length).Append(':').Append(allele).Append(';');
        }
        return builder.ToString();
    }
}

/// <summary>一次自动发现产生的知识变化增量：仅用于真实玩法事件的科研贡献分析，不包含材料实例身份。</summary>
internal sealed record DiscoveryChange(
    DiscoveryOutcome Outcome,
    bool SpeciesDiscovered,
    string? SpeciesId,
    string? SchemaId,
    int SchemaVersion,
    IReadOnlyList<string> TraitsAdded)
{
    internal static readonly DiscoveryChange Invalid=new(DiscoveryOutcome.InvalidMaterial,false,null,null,0,
        Array.Empty<string>());
}

/// <summary>自动发现与知识继承规则：不伪造未检测等位基因/基因型发现，不删除已获知识。</summary>
internal static class CodexDiscovery
{
    internal static DiscoveryOutcome Observe(CodexSaveState? state,TrackedMaterial? material,ObserveMode mode,
        ResearchDifficulty difficulty,GeneticsCatalog? catalog,IGeneticsQuery? query)=>
        ObserveTracked(state,material,mode,difficulty,catalog,query).Outcome;

    internal static DiscoveryChange ObserveTracked(CodexSaveState? state,TrackedMaterial? material,ObserveMode mode,
        ResearchDifficulty difficulty,GeneticsCatalog? catalog,IGeneticsQuery? query)
    {
        if(state==null||material?.Record?.Material==null||string.IsNullOrWhiteSpace(material.Record.MaterialId)||
            catalog==null||!catalog.RulesFrozen||query==null)return DiscoveryChange.Invalid;
        if(mode!=ObserveMode.Encounter&&mode!=ObserveMode.Observe)return DiscoveryChange.Invalid;
        if(material.State is not ("core.active" or "core.stored"))return DiscoveryChange.Invalid;
        var record=material.Record;
        var genetic=record.Material;
        if(string.IsNullOrWhiteSpace(genetic.Identity.SpeciesId)||genetic.Identity.Schema==null)
            return DiscoveryChange.Invalid;
        var species=catalog.Species.FirstOrDefault(item=>
            string.Equals(item.Id,genetic.Identity.SpeciesId,StringComparison.Ordinal));
        if(species==null||species.Schema!=genetic.Identity.Schema)return DiscoveryChange.Invalid;
        if(!catalog.Schemas.Any(schema=>schema.Identity==species.Schema))return DiscoveryChange.Invalid;
        try
        {
            if(query.Validate(record).Count!=0)return DiscoveryChange.Invalid;
        }
        catch(Exception)
        {
            return DiscoveryChange.Invalid;
        }
        var genotypeSchema=catalog.Schemas.FirstOrDefault(item=>item!=null&&item.Identity==species.Schema);
        if(genotypeSchema==null)return DiscoveryChange.Invalid;
        bool legacyChanged=mode==ObserveMode.Observe&&
            DefinitionKeyMigration.TryResolveObservedLegacy(state,record,species,genotypeSchema);
        var phenotype=new List<string>();
        if(mode==ObserveMode.Observe&&genetic.Kind==GeneticMaterialKind.Individual)
        {
            try
            {
                foreach(var effect in query.EvaluatePhenotype(record)
                    .Where(effect=>!string.IsNullOrWhiteSpace(effect.EffectId)&&!effect.Blocked&&
                        (effect.NumericValue.HasValue||effect.DiscreteValues.Count>0))
                    .Select(effect=>effect.EffectId)
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(id=>id,StringComparer.Ordinal))
                    phenotype.Add(effect);
            }
            catch(Exception)
            {
                return DiscoveryChange.Invalid;
            }
        }
        bool changed=legacyChanged;
        bool speciesDiscovered=false;
        var traitsAdded=new List<string>();
        var entry=state.Species.FirstOrDefault(item=>
            string.Equals(item.SpeciesId,genetic.Identity.SpeciesId,StringComparison.Ordinal)&&
            string.Equals(item.SchemaId,genetic.Identity.Schema.Id,StringComparison.Ordinal)&&
            item.SchemaVersion==genetic.Identity.Schema.Version);
        if(entry==null)
        {
            entry=new SpeciesKnowledgeEntry
            {
                SpeciesId=genetic.Identity.SpeciesId,
                SchemaId=genetic.Identity.Schema.Id,
                SchemaVersion=genetic.Identity.Schema.Version,
                Level=mode==ObserveMode.Observe?KnowledgeLevel.Observed:KnowledgeLevel.Encountered
            };
            state.Species.Add(entry);
            changed=true;
            speciesDiscovered=true;
        }
        else if(mode==ObserveMode.Observe&&entry.Level<KnowledgeLevel.Observed)
        {
            entry.Level=KnowledgeLevel.Observed;
            changed=true;
            // 初始化/库存接触仅产生 Encountered；首次真实玩法观察或种植才构成科研发现事实。
            speciesDiscovered=true;
        }
        if(mode==ObserveMode.Observe)
        {
            if(GeneticsVisibility.CanObservePloidy(difficulty)&&genetic.Ploidy>0&&
                !entry.ObservedPloidies.Contains(genetic.Ploidy))
            {
                entry.ObservedPloidies.Add(genetic.Ploidy);
                changed=true;
            }
            // 当前难度允许完整查看实际基因型与等位基因时，合法观察同步掌握完整基因型知识，
            // 使详情展示、图鉴知识与品种登记共享同一可见性与知识契约；困难/硬核不写入。
            if(genetic.Kind==GeneticMaterialKind.Individual&&
                GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualGenotype)&&
                GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualAlleles))
            {
                var genotypeKey=GenotypeSignature.Compute(record,genotypeSchema);
                if(!string.IsNullOrWhiteSpace(genotypeKey)&&
                    RecordGenotypeKnowledge(state,genetic.Identity.SpeciesId,genetic.Identity.Schema,
                        genetic.Ploidy,genotypeKey!,genetic.Genes))
                    changed=true;
                if(RecordAlleleKnowledge(state,genetic.Identity.SpeciesId,genetic.Identity.Schema,genetic.Genes))
                    changed=true;
            }
            foreach(var effectId in phenotype)
            {
                var trait=state.Traits.FirstOrDefault(item=>
                    string.Equals(item.SpeciesId,genetic.Identity.SpeciesId,StringComparison.Ordinal)&&
                    string.Equals(item.SchemaId,genetic.Identity.Schema.Id,StringComparison.Ordinal)&&
                    item.SchemaVersion==genetic.Identity.Schema.Version&&
                    string.Equals(item.EffectId,effectId,StringComparison.Ordinal));
                if(trait==null)
                {
                    state.Traits.Add(new TraitKnowledgeEntry
                    {
                        SpeciesId=genetic.Identity.SpeciesId,
                        SchemaId=genetic.Identity.Schema.Id,
                        SchemaVersion=genetic.Identity.Schema.Version,
                        EffectId=effectId,
                        Level=KnowledgeLevel.Observed
                    });
                    traitsAdded.Add(effectId);
                    changed=true;
                }
                else if(trait.Level<KnowledgeLevel.Observed)
                {
                    trait.Level=KnowledgeLevel.Observed;
                    changed=true;
                }
            }
        }
        return new DiscoveryChange(changed?DiscoveryOutcome.Changed:DiscoveryOutcome.Unchanged,speciesDiscovered,
            genetic.Identity.SpeciesId,genetic.Identity.Schema.Id,genetic.Identity.Schema.Version,
            traitsAdded.AsReadOnly());
    }

    internal static bool RecordDetection(CodexSaveState? state,string? materialId,TrackedMaterial? material,
        GeneticsCatalog? catalog,IGeneticsQuery? query)
    {
        if(state==null||string.IsNullOrWhiteSpace(materialId)||material?.Record?.Material==null||
            catalog==null||!catalog.RulesFrozen||query==null)return false;
        if(material.State is not ("core.active" or "core.stored"))return false;
        var record=material.Record;
        var genetic=record.Material;
        if(genetic.Kind!=GeneticMaterialKind.Individual)return false;
        var species=catalog.Species.FirstOrDefault(item=>
            string.Equals(item.Id,genetic.Identity.SpeciesId,StringComparison.Ordinal));
        if(species==null||species.Schema!=genetic.Identity.Schema)return false;
        var schema=catalog.Schemas.FirstOrDefault(item=>item.Identity==species.Schema);
        if(schema==null)return false;
        bool legacyChanged=DefinitionKeyMigration.TryResolveObservedLegacy(state,record,species,schema);
        string? key;
        try
        {
            if(query.Validate(record).Count!=0)return false;
            key=GenotypeSignature.Compute(record,schema);
        }
        catch(Exception)
        {
            return false;
        }
        if(string.IsNullOrWhiteSpace(key))return false;
        bool changed=legacyChanged;
        if(RecordGenotypeKnowledge(state,genetic.Identity.SpeciesId,genetic.Identity.Schema,genetic.Ploidy,key,
            genetic.Genes))
            changed=true;
        if(RecordAlleleKnowledge(state,genetic.Identity.SpeciesId,genetic.Identity.Schema,genetic.Genes))
            changed=true;
        var detection=state.Detections.FirstOrDefault(item=>
            string.Equals(item.MaterialId,materialId,StringComparison.Ordinal));
        if(detection==null)
        {
            state.Detections.Add(new MaterialDetectionEntry
            {
                MaterialId=materialId,
                SpeciesId=genetic.Identity.SpeciesId,
                SchemaId=genetic.Identity.Schema.Id,
                SchemaVersion=genetic.Identity.Schema.Version,
                GenotypeKey=key,
                Level=KnowledgeLevel.Mastered
            });
            changed=true;
        }
        else if(!string.Equals(detection.GenotypeKey,key,StringComparison.Ordinal)||
            !string.Equals(detection.SchemaId,genetic.Identity.Schema.Id,StringComparison.Ordinal)||
            detection.SchemaVersion!=genetic.Identity.Schema.Version)
        {
            detection.SpeciesId=genetic.Identity.SpeciesId;
            detection.SchemaId=genetic.Identity.Schema.Id;
            detection.SchemaVersion=genetic.Identity.Schema.Version;
            detection.GenotypeKey=key;
            detection.Level=KnowledgeLevel.Mastered;
            changed=true;
        }
        return changed;
    }

    internal static bool InheritCloneDetection(CodexSaveState? state,string? parentMaterialId,string? cloneMaterialId,
        TrackedMaterial? cloneMaterial,GeneticsCatalog? catalog,IGeneticsQuery? query)
    {
        if(state==null||string.IsNullOrWhiteSpace(parentMaterialId)||string.IsNullOrWhiteSpace(cloneMaterialId)||
            cloneMaterial?.Record?.Material==null||catalog==null||!catalog.RulesFrozen||query==null)return false;
        if(cloneMaterial.State is not ("core.active" or "core.stored"))return false;
        var parent=state.Detections.FirstOrDefault(item=>
            string.Equals(item.MaterialId,parentMaterialId,StringComparison.Ordinal));
        if(parent==null||parent.Level!=KnowledgeLevel.Mastered||string.IsNullOrWhiteSpace(parent.GenotypeKey))
            return false;
        var record=cloneMaterial.Record;
        var genetic=record.Material;
        if(genetic.Kind!=GeneticMaterialKind.Individual||
            !string.Equals(genetic.Identity.SpeciesId,parent.SpeciesId,StringComparison.Ordinal)||
            !string.Equals(genetic.Identity.Schema.Id,parent.SchemaId,StringComparison.Ordinal)||
            genetic.Identity.Schema.Version!=parent.SchemaVersion)return false;
        var species=catalog.Species.FirstOrDefault(item=>item!=null&&
            string.Equals(item.Id,genetic.Identity.SpeciesId,StringComparison.Ordinal));
        if(species==null||species.Schema!=genetic.Identity.Schema)return false;
        var schema=catalog.Schemas.FirstOrDefault(item=>item.Identity==genetic.Identity.Schema);
        if(schema==null)return false;
        bool legacyChanged=DefinitionKeyMigration.TryResolveObservedLegacy(state,record,species,schema);
        string? key;
        try
        {
            if(query.Validate(record).Count!=0)return false;
            key=GenotypeSignature.Compute(record,schema);
        }
        catch(Exception)
        {
            return false;
        }
        if(string.IsNullOrWhiteSpace(key)||!string.Equals(key,parent.GenotypeKey,StringComparison.Ordinal))
            return false;
        bool changed=legacyChanged;
        if(RecordGenotypeKnowledge(state,genetic.Identity.SpeciesId,genetic.Identity.Schema,genetic.Ploidy,key,
            genetic.Genes))changed=true;
        if(RecordAlleleKnowledge(state,genetic.Identity.SpeciesId,genetic.Identity.Schema,genetic.Genes))
            changed=true;
        var detection=state.Detections.FirstOrDefault(item=>
            string.Equals(item.MaterialId,cloneMaterialId,StringComparison.Ordinal));
        if(detection==null)
        {
            state.Detections.Add(new MaterialDetectionEntry
            {
                MaterialId=cloneMaterialId,
                SpeciesId=parent.SpeciesId,
                SchemaId=parent.SchemaId,
                SchemaVersion=parent.SchemaVersion,
                GenotypeKey=parent.GenotypeKey,
                Level=KnowledgeLevel.Mastered
            });
            changed=true;
        }
        return changed;
    }

    internal static bool InheritSexualOffspringDetection(CodexSaveState? state,string? parentMaterialId,
        string? offspringMaterialId,TrackedMaterial? offspringMaterial,GeneticsCatalog? catalog,IGeneticsQuery? query)=>
        false;

    internal static MaterialDetectionEntry? FindDetection(CodexSaveState? state,string? materialId)=>
        state==null||string.IsNullOrWhiteSpace(materialId)
            ?null
            :state.Detections.FirstOrDefault(item=>
                string.Equals(item.MaterialId,materialId,StringComparison.Ordinal));

    private static bool RecordGenotypeKnowledge(CodexSaveState state,string speciesId,SchemaReference schema,
        int ploidy,string key,IReadOnlyDictionary<string,IReadOnlyList<string>> genes)
    {
        var existing=state.Genotypes.FirstOrDefault(item=>
            string.Equals(item.SpeciesId,speciesId,StringComparison.Ordinal)&&
            string.Equals(item.SchemaId,schema.Id,StringComparison.Ordinal)&&
            item.SchemaVersion==schema.Version&&
            string.Equals(item.GenotypeKey,key,StringComparison.Ordinal));
        if(existing!=null)return false;
        state.Genotypes.Add(new GenotypeKnowledgeEntry
        {
            SpeciesId=speciesId,
            SchemaId=schema.Id,
            SchemaVersion=schema.Version,
            Ploidy=ploidy,
            GenotypeKey=key,
            Level=KnowledgeLevel.Mastered,
            Genes=genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
                .Select(pair=>new GenotypeGeneEntry
                {
                    LocusId=pair.Key,
                    Alleles=pair.Value.ToList()
                }).ToList()
        });
        return true;
    }

    private static bool RecordAlleleKnowledge(CodexSaveState state,string speciesId,SchemaReference schema,
        IReadOnlyDictionary<string,IReadOnlyList<string>> genes)
    {
        bool changed=false;
        foreach(var pair in genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal))
        {
            foreach(var allele in pair.Value.Distinct(StringComparer.Ordinal)
                .OrderBy(value=>value,StringComparer.Ordinal))
            {
                if(state.Alleles.Any(item=>
                    string.Equals(item.SpeciesId,speciesId,StringComparison.Ordinal)&&
                    string.Equals(item.SchemaId,schema.Id,StringComparison.Ordinal)&&
                    item.SchemaVersion==schema.Version&&
                    string.Equals(item.LocusId,pair.Key,StringComparison.Ordinal)&&
                    string.Equals(item.AlleleId,allele,StringComparison.Ordinal)))continue;
                state.Alleles.Add(new AlleleKnowledgeEntry
                {
                    SpeciesId=speciesId,
                    SchemaId=schema.Id,
                    SchemaVersion=schema.Version,
                    LocusId=pair.Key,
                    AlleleId=allele,
                    Level=KnowledgeLevel.Mastered
                });
                changed=true;
            }
        }
        return changed;
    }
}
