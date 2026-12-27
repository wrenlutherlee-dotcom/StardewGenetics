using System.Collections.ObjectModel;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Core.Definitions;

/// <summary>从注册模板创建初始个体，不执行突变或生成家系。</summary>
public sealed class InitialMaterialFactory
{
    private const int MaxConditionalDistributionCandidates=100000;
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    public InitialMaterialFactory(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); }

    public GeneticRecord CreateFounder(string speciesId,LineageService lineage,string nodeId,string familyId)
        =>lineage.Found(Create(speciesId),nodeId,familyId);

    /// <summary>按显式命名始祖群与随机源生成初始个体并登记始祖；未指定群体时使用原有默认入口。</summary>
    public GeneticRecord CreateFounder(string speciesId,LineageService lineage,string nodeId,string familyId,
        string populationName,Random random)
        =>lineage.Found(Create(speciesId,populationName,random),nodeId,familyId);

    public GeneticRecord Create(string speciesId) => CreateTemplate(speciesId, null);

    /// <summary>按显式命名始祖群与随机源生成初始个体；不登记材料身份或家系。</summary>
    public GeneticRecord Create(string speciesId,string populationName,Random random)
    {
        ArgumentNullException.ThrowIfNull(random);
        if(string.IsNullOrWhiteSpace(populationName))
            throw new ArgumentException("Invalid founder population name.",nameof(populationName));
        return Select(speciesId,random,null,populationName)
            ?? throw new InvalidOperationException("No valid initial population candidate.");
    }

    /// <summary>
    /// 在候选存档状态中创建并登记初始始祖；重复请求返回已登记材料，不重新抽取基因型。
    /// 调用方应在可丢弃的事务候选状态中执行，成功后再提交存档与实体物品绑定。
    /// 可选筛选器用于按已观察到的表型约束初始群体候选，不匹配时不登记材料。
    /// </summary>
    public GeneticRecord CreateTrackedFounder(
        CoreSaveState save,
        string speciesId,
        string materialId,
        int quantity,
        GeneticTime time,
        string eventId,
        string nodeId,
        string familyId,
        Random random,
        HistoryLevel historyLevel = HistoryLevel.Basic,
        Func<GeneticRecord,bool>? candidatePredicate = null)
        => CreateTrackedFounder(save,speciesId,materialId,quantity,time,eventId,nodeId,familyId,random,
            null,historyLevel,candidatePredicate);

    /// <summary>
    /// 在候选存档状态中按可选命名始祖群创建并登记初始始祖；显式群体不存在时明确失败，
    /// 不静默回退到默认群体。已登记且一致的材料直接返回，不因配置变化重抽。
    /// </summary>
    public GeneticRecord CreateTrackedFounder(
        CoreSaveState save,
        string speciesId,
        string materialId,
        int quantity,
        GeneticTime time,
        string eventId,
        string nodeId,
        string familyId,
        Random random,
        string? populationName,
        HistoryLevel historyLevel = HistoryLevel.Basic,
        Func<GeneticRecord,bool>? candidatePredicate = null)
    {
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(random);
        if (string.IsNullOrWhiteSpace(materialId) || quantity <= 0 ||
            string.IsNullOrWhiteSpace(nodeId) || string.IsNullOrWhiteSpace(familyId) ||
            string.IsNullOrWhiteSpace(eventId))
            throw new ArgumentException("Invalid founder registration identity.");
        // 显式群体名必须在写入前校验；null 表示原有默认行为。
        if (populationName != null)
            ResolvePopulation(speciesId, populationName, out _);

        var existing = save.Lifecycle.Find(materialId);
        if (existing != null)
        {
            var reference = existing.Record.Lineage;
            if (existing.State == "core.active" && existing.Quantity == quantity &&
                existing.Record.Material.Identity.SpeciesId == speciesId &&
                reference?.NodeId == nodeId && reference.FamilyId == familyId)
                return existing.Record;
            throw new InvalidOperationException("Material ID is already registered with different founder data.");
        }
        if (save.Lineage.TryGet(nodeId, out _))
            throw new InvalidOperationException("Founder lineage node is already registered.");

        // 此方法通常运行于 CoreTransactions.Prepare 创建的隔离候选状态。
        // 任一步失败时，调用方丢弃候选状态，不会污染当前存档。
        var selected = Select(speciesId, random, candidatePredicate, populationName)
            ?? throw new InvalidOperationException("No valid initial population candidate.");
        var founder = save.Lineage.Found(selected, nodeId, familyId);
        return save.Lifecycle.Track(founder, materialId, quantity, time, eventId, historyLevel);
    }

    /// <summary>
    /// 在候选存档状态中登记已经由当前内容选中、尚未绑定身份的始祖；不重新抽样、不枚举条件分布，
    /// 仅复现有普通始祖登记的结构、身份与生命周期校验。用于已先按既有随机路径确定基因型的渠道，
    /// 避免再次以完整基因型谓词枚举高倍性/多位点命名群体时触及有界候选上限。
    /// </summary>
    internal GeneticRecord CreateTrackedFounder(
        CoreSaveState save,
        GeneticRecord selected,
        string speciesId,
        string materialId,
        int quantity,
        GeneticTime time,
        string eventId,
        string nodeId,
        string familyId,
        HistoryLevel historyLevel = HistoryLevel.Basic)
    {
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(selected);
        if (string.IsNullOrWhiteSpace(materialId) || quantity <= 0 ||
            string.IsNullOrWhiteSpace(nodeId) || string.IsNullOrWhiteSpace(familyId) ||
            string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(speciesId))
            throw new ArgumentException("Invalid founder registration identity.");
        if (!definitions.TryGetSpecies(speciesId, out var species) || species == null ||
            !definitions.TryGetSchema(species.Schema, out var schema) || schema == null)
            throw new ArgumentException("Unknown species or schema.", nameof(speciesId));
        var material = selected.Material;
        if (selected.MaterialId != null || selected.Lineage != null || material?.Identity == null ||
            material.Kind != GeneticMaterialKind.Individual ||
            !string.Equals(material.Identity.SpeciesId, speciesId, StringComparison.Ordinal) ||
            material.Identity.Schema != schema.Identity)
            throw new ArgumentException("Selected founder does not match the requested species.", nameof(selected));
        string currentFingerprint;
        try { currentFingerprint = DefinitionFingerprint.Compute(schema, species); }
        catch (ArgumentException) { throw new ArgumentException("Invalid species definition.", nameof(speciesId)); }
        if (!string.Equals(material.Identity.RuleFingerprint, currentFingerprint, StringComparison.Ordinal) ||
            validation.Validate(selected, RuleCompatibility.Strict).Count != 0)
            throw new ArgumentException("Selected founder is not valid current content.", nameof(selected));
        var existing = save.Lifecycle.Find(materialId);
        if (existing != null)
        {
            var reference = existing.Record.Lineage;
            if (existing.State == "core.active" && existing.Quantity == quantity &&
                existing.Record.Material.Identity.SpeciesId == speciesId &&
                reference?.NodeId == nodeId && reference.FamilyId == familyId)
                return existing.Record;
            throw new InvalidOperationException("Material ID is already registered with different founder data.");
        }
        if (save.Lineage.TryGet(nodeId, out _))
            throw new InvalidOperationException("Founder lineage node is already registered.");
        var founder = save.Lineage.Found(selected, nodeId, familyId);
        return save.Lifecycle.Track(founder, materialId, quantity, time, eventId, historyLevel);
    }



    /// <summary>Choose an untracked founder using relative weights after optional filtering.</summary>
    public GeneticRecord? Select(string speciesId, Random random, Func<GeneticRecord,bool>? predicate = null)
        => SelectCore(speciesId,random,predicate,null);

    /// <summary>
    /// 按可选命名始祖群选择未登记初始个体；populationName 为 null 时沿用原有默认群体逻辑，
    /// 显式名称不存在、为空或筛选后无有效候选时明确失败或返回 null（不静默回退）。
    /// </summary>
    public GeneticRecord? Select(string speciesId,Random random,Func<GeneticRecord,bool>? predicate,
        string? populationName)
        => SelectCore(speciesId,random,predicate,populationName);

    private GeneticRecord? SelectCore(string speciesId,Random random,Func<GeneticRecord,bool>? predicate,
        string? populationName)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (!definitions.TryGetSpecies(speciesId, out var species))
            throw new ArgumentException("Unknown species.", nameof(speciesId));
        if (populationName != null)
        {
            var population=ResolvePopulation(speciesId,populationName,out _);
            return population.WeightedGenotypes != null
                ? SelectWeightedPool(speciesId,population.WeightedGenotypes,random,predicate)
                : SelectAlleleDistribution(species!,population.AlleleDistribution!,random,predicate);
        }
        if (species!.InitialPopulation.Count == 0)
        {
            var fallback = Create(speciesId);
            return predicate == null || predicate(fallback) ? fallback : null;
        }
        return SelectWeightedPool(speciesId,species.InitialPopulation,random,predicate);
    }

    private GeneticRecord? SelectWeightedPool(string speciesId,IReadOnlyList<InitialPopulationEntry> population,
        Random random,Func<GeneticRecord,bool>? predicate)
    {
        var candidates = new List<(GeneticRecord Record, int Weight)>();
        long total = 0;
        foreach (var entry in population)
        {
            var record = CreateTemplate(speciesId, entry.Genes);
            if (predicate != null && !predicate(record)) continue;
            candidates.Add((record, entry.Weight));
            if (total > long.MaxValue - entry.Weight)
                throw new InvalidOperationException("Invalid population weight.");
            total += entry.Weight;
        }
        if (candidates.Count == 0) return null;
        if (candidates.Count == 1) return candidates[0].Record;
        if (total <= 0) throw new InvalidOperationException("Invalid population weight.");
        long ticket = random.NextInt64(total);
        foreach (var candidate in candidates)
        {
            if (ticket < candidate.Weight) return candidate.Record;
            ticket -= candidate.Weight;
        }
        throw new InvalidOperationException("Invalid population weight.");
    }

    private GeneticRecord? SelectAlleleDistribution(SpeciesDefinition species,
        IReadOnlyDictionary<string,IReadOnlyList<AlleleWeightEntry>> distribution,
        Random random,Func<GeneticRecord,bool>? predicate)
    {
        if (predicate != null)
            return SelectEnumeratedDistribution(species,distribution,random,predicate);
        var orderedLoci=species.InitialGenes.Keys.OrderBy(key=>key,StringComparer.Ordinal).ToArray();
        var template=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach (var locusId in orderedLoci)
        {
            if (!distribution.TryGetValue(locusId,out var alleles))
            {
                template[locusId]=species.InitialGenes[locusId];
                continue;
            }
            if (alleles.Count == 1)
            {
                template[locusId]=Copies(alleles[0].Allele,species.InitialPloidy);
                continue;
            }
            long total=WeightTotal(alleles);
            var copies=new string[species.InitialPloidy];
            for (int copy=0;copy<copies.Length;copy++)
                copies[copy]=DrawAllele(alleles,total,random);
            template[locusId]=copies;
        }
        return CreateTemplate(species.Id,template);
    }

    private GeneticRecord? SelectEnumeratedDistribution(SpeciesDefinition species,
        IReadOnlyDictionary<string,IReadOnlyList<AlleleWeightEntry>> distribution,
        Random random,Func<GeneticRecord,bool> predicate)
    {
        var orderedLoci=species.InitialGenes.Keys.OrderBy(key=>key,StringComparer.Ordinal).ToArray();
        var active=new List<(string Locus, IReadOnlyList<AlleleWeightEntry> Alleles)>();
        long combinations=1;
        foreach (var locusId in orderedLoci)
        {
            if (!distribution.TryGetValue(locusId,out var alleles) || alleles.Count <= 1) continue;
            for (int copy=0;copy<species.InitialPloidy;copy++)
            {
                if (combinations > MaxConditionalDistributionCandidates / alleles.Count)
                    throw new InvalidOperationException("Allele distribution candidate space exceeds conditional selection limit.");
                combinations *= alleles.Count;
            }
            active.Add((locusId,alleles));
        }
        var activeIndex=active.Select((item,index)=>(item.Locus,index))
            .ToDictionary(item=>item.Locus,item=>item.index,StringComparer.Ordinal);
        var options=active.Select(item=>BuildAlleleSequences(item.Alleles,species.InitialPloidy)).ToArray();
        var selected=new string[]?[active.Count];
        var candidates=new List<(GeneticRecord Record, long Weight)>();
        long total=0;
        void Visit(int depth,long weight)
        {
            if (depth == active.Count)
            {
                var template=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
                foreach (var locusId in orderedLoci)
                {
                    if (activeIndex.TryGetValue(locusId,out int index))
                        template[locusId]=selected[index]!;
                    else if (distribution.TryGetValue(locusId,out var alleles) && alleles.Count == 1)
                        template[locusId]=Copies(alleles[0].Allele,species.InitialPloidy);
                    else
                        template[locusId]=species.InitialGenes[locusId];
                }
                var record=CreateTemplate(species.Id,template);
                if (!predicate(record)) return;
                if (total > long.MaxValue - weight)
                    throw new InvalidOperationException("Allele distribution weight overflow.");
                total += weight;
                candidates.Add((record,weight));
                return;
            }
            foreach (var option in options[depth])
            {
                selected[depth]=option.Copies;
                Visit(depth+1,CheckedWeight(weight,option.Weight));
            }
        }
        Visit(0,1);
        if (candidates.Count == 0) return null;
        if (candidates.Count == 1) return candidates[0].Record;
        long ticket=random.NextInt64(total);
        foreach (var candidate in candidates)
        {
            if (ticket < candidate.Weight) return candidate.Record;
            ticket -= candidate.Weight;
        }
        throw new InvalidOperationException("Invalid allele distribution weight.");
    }

    private static IReadOnlyList<(string[] Copies, long Weight)> BuildAlleleSequences(
        IReadOnlyList<AlleleWeightEntry> alleles,int ploidy)
    {
        var result=new List<(string[] Copies, long Weight)>();
        var copies=new string[ploidy];
        void Visit(int index,long weight)
        {
            if (index == ploidy)
            {
                result.Add(((string[])copies.Clone(),weight));
                return;
            }
            foreach (var entry in alleles)
            {
                copies[index]=entry.Allele;
                Visit(index+1,CheckedWeight(weight,entry.Weight));
            }
        }
        Visit(0,1);
        return result;
    }

    private static IReadOnlyList<string> Copies(string allele,int ploidy) =>
        Enumerable.Repeat(allele,ploidy).ToArray();

    private static long WeightTotal(IReadOnlyList<AlleleWeightEntry> alleles)
    {
        long total=0;
        foreach (var entry in alleles)
        {
            if (entry.Weight <= 0 || total > long.MaxValue - entry.Weight)
                throw new InvalidOperationException("Invalid allele distribution weight.");
            total += entry.Weight;
        }
        if (total <= 0) throw new InvalidOperationException("Invalid allele distribution weight.");
        return total;
    }

    private static string DrawAllele(IReadOnlyList<AlleleWeightEntry> alleles,long total,Random random)
    {
        long ticket=random.NextInt64(total);
        foreach (var entry in alleles)
        {
            if (ticket < entry.Weight) return entry.Allele;
            ticket -= entry.Weight;
        }
        throw new InvalidOperationException("Invalid allele distribution weight.");
    }

    private static long CheckedWeight(long left,long right)
    {
        if (left <= 0 || right <= 0)
            throw new InvalidOperationException("Invalid allele distribution weight.");
        if (left > long.MaxValue / right)
            throw new InvalidOperationException("Allele distribution weight overflow.");
        return left * right;
    }

    private FounderPopulationDefinition ResolvePopulation(string speciesId,string populationName,
        out SpeciesDefinition species)
    {
        if (string.IsNullOrWhiteSpace(speciesId) || !definitions.TryGetSpecies(speciesId,out var found))
            throw new ArgumentException("Unknown species.",nameof(speciesId));
        species=found!;
        if (string.IsNullOrWhiteSpace(populationName))
            throw new ArgumentException("Invalid founder population name.",nameof(populationName));
        var population=species.FounderPopulations?.FirstOrDefault(item=>
            string.Equals(item.Name,populationName,StringComparison.Ordinal));
        if (population == null)
            throw new ArgumentException("Unknown founder population.",nameof(populationName));
        return population;
    }

    private GeneticRecord CreateTemplate(string speciesId,
        IReadOnlyDictionary<string,IReadOnlyList<string>>? template)
    {
        if(string.IsNullOrWhiteSpace(speciesId) ||
            !definitions.TryGetSpecies(speciesId,out var species) ||
            !definitions.TryGetSchema(species!.Schema,out var schema))
            throw new ArgumentException("Unknown species or schema.",nameof(speciesId));
        var counts=schema!.Chromosomes.OrderBy(c=>c.Number).ToDictionary(c=>c.Number,c=>species.InitialPloidy);
        var genes=(template ?? species.InitialGenes).OrderBy(p=>p.Key,StringComparer.Ordinal).ToDictionary(p=>p.Key,
            p=>(IReadOnlyList<string>)Array.AsReadOnly(p.Value.ToArray()),StringComparer.Ordinal);
        var material=new GeneticMaterial(
            new GeneticIdentity(species.Id,species.Schema,DefinitionFingerprint.Compute(schema,species)),
            GeneticMaterialKind.Individual,species.InitialPloidy,
            new ReadOnlyDictionary<int,int>(counts),
            new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes));
        var record=new GeneticRecord(1,material);
        if(validation.Validate(record,RuleCompatibility.Strict).Count!=0)
            throw new InvalidOperationException("Registered template produced invalid material.");
        return record;
    }
}
