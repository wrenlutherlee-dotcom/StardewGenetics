using System.Collections.ObjectModel;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;

namespace StardewGenetics.Core.Definitions;

/// <summary>从注册模板创建初始个体，不执行突变或生成家系。</summary>
public sealed class InitialMaterialFactory
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    public InitialMaterialFactory(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); }

    public GeneticRecord CreateFounder(string speciesId,Lineage.LineageService lineage,string nodeId,string familyId)
        =>lineage.Found(Create(speciesId),nodeId,familyId);

    public GeneticRecord Create(string speciesId) => CreateTemplate(speciesId, null);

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
    {
        ArgumentNullException.ThrowIfNull(save);
        ArgumentNullException.ThrowIfNull(random);
        if (string.IsNullOrWhiteSpace(materialId) || quantity <= 0 ||
            string.IsNullOrWhiteSpace(nodeId) || string.IsNullOrWhiteSpace(familyId) ||
            string.IsNullOrWhiteSpace(eventId))
            throw new ArgumentException("Invalid founder registration identity.");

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
        var selected = Select(speciesId, random, candidatePredicate)
            ?? throw new InvalidOperationException("No valid initial population candidate.");
        var founder = save.Lineage.Found(selected, nodeId, familyId);
        return save.Lifecycle.Track(founder, materialId, quantity, time, eventId, historyLevel);
    }



    /// <summary>Choose an untracked founder using relative weights after optional filtering.</summary>
    public GeneticRecord? Select(string speciesId, Random random, Func<GeneticRecord,bool>? predicate = null)
    {
        ArgumentNullException.ThrowIfNull(random);
        if (!definitions.TryGetSpecies(speciesId, out var species))
            throw new ArgumentException("Unknown species.", nameof(speciesId));
        if (species!.InitialPopulation.Count == 0)
        {
            var fallback = Create(speciesId);
            return predicate == null || predicate(fallback) ? fallback : null;
        }
        var candidates = new List<(GeneticRecord Record, int Weight)>();
        long total = 0;
        foreach (var entry in species.InitialPopulation)
        {
            var record = CreateTemplate(speciesId, entry.Genes);
            if (predicate != null && !predicate(record)) continue;
            candidates.Add((record, entry.Weight));
            total += entry.Weight;
        }
        if (candidates.Count == 0) return null;
        if (candidates.Count == 1) return candidates[0].Record;
        long ticket = random.NextInt64(total);
        foreach (var candidate in candidates)
        {
            if (ticket < candidate.Weight) return candidate.Record;
            ticket -= candidate.Weight;
        }
        throw new InvalidOperationException("Invalid population weight.");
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
