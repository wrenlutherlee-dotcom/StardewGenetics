using System.Collections.ObjectModel;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Core.Persistence;

/// <summary>加载期定义迁移结果；InvalidData 与 UnsupportedFingerprint 均应阻止继续打开可写存档。</summary>
internal enum DefinitionMigrationStatus
{
    Current,
    Prepared,
    UnsupportedFingerprint,
    InvalidData
}

/// <summary>纯内存候选迁移结果；原快照和任何恢复证据均不被本方法修改。</summary>
internal sealed record DefinitionMigrationResult(
    DefinitionMigrationStatus Status,
    CoreSaveSnapshot Snapshot,
    int MigratedRecords,
    int AddedLoci,
    string? Reason)
{
    internal bool CanOpen=>Status is DefinitionMigrationStatus.Current or DefinitionMigrationStatus.Prepared;
}

/// <summary>
/// 只识别已登记旧定义指纹的一次性加载迁移：按真实染色体副本补入本次新增位点的不利默认等位基因，
/// 保留旧位点、等位基因、相位、身份、家系与权限；当前指纹记录绝不自动补位点。
/// </summary>
internal static class DefinitionSaveMigration
{
    internal static DefinitionMigrationResult Apply(GeneticsCore core,string saveId,CoreSaveSnapshot snapshot)
    {
        if(core==null||!core.RulesFrozen)return Invalid(snapshot,"Rules are not frozen.");
        if(snapshot==null||snapshot.SaveId!=saveId||!CoreSaveCodec.Valid(snapshot))
            return Invalid(snapshot,"Core snapshot is invalid.");
        if(!core.TryRestoreSave(saveId,snapshot,out _))
            return Invalid(snapshot,"Core snapshot does not restore under current definitions.");

        var migratedRecords=0;
        var addedLoci=0;
        string? reason=null;
        var failureStatus=DefinitionMigrationStatus.InvalidData;
        var materials=new List<TrackedMaterial>(snapshot.Lifecycle.Materials.Count);
        foreach(var tracked in snapshot.Lifecycle.Materials)
        {
            if(tracked?.Record==null)
            {
                reason="Lifecycle material record is missing.";
                break;
            }
            if(!TryMigrateRecord(core,tracked.Record,out var migrated,out bool changed,out int added,
                    out DefinitionMigrationStatus status,out reason))
            {
                failureStatus=status;
                if(reason==null)reason=status==DefinitionMigrationStatus.UnsupportedFingerprint
                    ?$"Unsupported historical definition fingerprint on material '{tracked.Record.MaterialId}'."
                    :$"Material '{tracked.Record.MaterialId}' cannot be migrated safely.";
                break;
            }
            if(changed)
            {
                migratedRecords++;
                addedLoci+=added;
                materials.Add(tracked with { Record=migrated });
            }
            else materials.Add(tracked);
        }
        PollinationSnapshot? pollination=null;
        if(reason==null&&snapshot.Pollination!=null)
        {
            var pending=new List<PollenTransfer>(snapshot.Pollination.Pending.Count);
            foreach(var transfer in snapshot.Pollination.Pending)
            {
                if(transfer?.Pollen==null)
                {
                    reason="Pending pollination pollen is missing.";
                    break;
                }
                if(!TryMigrateRecord(core,transfer.Pollen,out var migrated,out bool changed,out int added,
                        out DefinitionMigrationStatus status,out reason))
                {
                    failureStatus=status;
                    if(reason==null)reason=status==DefinitionMigrationStatus.UnsupportedFingerprint
                        ?$"Unsupported historical definition fingerprint on pending pollen '{transfer.Id}'."
                        :$"Pending pollen '{transfer.Id}' cannot be migrated safely.";
                    break;
                }
                if(changed)
                {
                    migratedRecords++;
                    addedLoci+=added;
                    pending.Add(transfer with { Pollen=migrated });
                }
                else pending.Add(transfer);
            }
            if(reason==null)
                pollination=snapshot.Pollination with { Pending=Array.AsReadOnly(pending.ToArray()) };
        }
        if(reason!=null)
            return new(failureStatus,snapshot,0,0,reason);

        var candidate=snapshot with
        {
            Lifecycle=snapshot.Lifecycle with { Materials=Array.AsReadOnly(materials.ToArray()) },
            Pollination=pollination??snapshot.Pollination
        };
        if(!core.TryRestoreSave(saveId,candidate,out _))
            return Invalid(snapshot,"Migrated Core candidate does not restore under current definitions.");
        return migratedRecords==0
            ?new(DefinitionMigrationStatus.Current,candidate,0,0,null)
            :new(DefinitionMigrationStatus.Prepared,candidate,migratedRecords,addedLoci,null);
    }

    private static bool TryMigrateRecord(GeneticsCore core,GeneticRecord record,out GeneticRecord migrated,
        out bool changed,out int addedLoci,out DefinitionMigrationStatus status,out string? reason)
    {
        migrated=record;changed=false;addedLoci=0;status=DefinitionMigrationStatus.InvalidData;reason=null;
        if(core.Validation.Validate(record).Count!=0)
        {
            reason="Historical material fails current structural validation.";
            return false;
        }
        if(!core.Definitions.TryGetSpecies(record.Material.Identity.SpeciesId,out var species)||species==null||
            !core.Definitions.TryGetSchema(species.Schema,out var schema)||schema==null||
            species.Schema!=record.Material.Identity.Schema)
        {
            reason="Historical material species or schema is unavailable.";
            return false;
        }
        string currentFingerprint;
        try{currentFingerprint=DefinitionFingerprint.Compute(schema,species);}
        catch(ArgumentException){return false;}
        if(string.Equals(record.Material.Identity.RuleFingerprint,currentFingerprint,StringComparison.Ordinal))
        {
            migrated=record;
            status=DefinitionMigrationStatus.Current;
            return true;
        }
        if(!core.DefinitionMigrations.TryFind(species.Id,record.Material.Identity.RuleFingerprint,out var rule)||
            rule==null)
        {
            status=DefinitionMigrationStatus.UnsupportedFingerprint;
            return false;
        }

        var material=record.Material;
        var genes=material.Genes.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        var copyIndices=material.CopyIndices.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        int added=0;
        if(rule.PreviousDefaults is { Count: >0 } previous)
        {
            foreach(var (locusId,legacy) in previous.OrderBy(pair=>pair.Key,StringComparer.Ordinal))
            {
                if(!species.InitialGenes.TryGetValue(locusId,out var template)||template==null||template.Count==0)
                    continue;
                var locus=schema.Loci.FirstOrDefault(item=>
                    string.Equals(item.Id,locusId,StringComparison.Ordinal));
                if(locus==null||template.Any(allele=>!string.Equals(allele,template[0],StringComparison.Ordinal))||
                    !locus.Alleles.Any(allele=>string.Equals(allele.Id,template[0],StringComparison.Ordinal)))
                {
                    reason=$"Normalized locus '{locusId}' has no deterministic current default template.";
                    return false;
                }
                if(legacy!=null&&!locus.Alleles.Any(allele=>
                        string.Equals(allele.Id,legacy,StringComparison.Ordinal)))
                {
                    reason=$"Historical default allele '{legacy}' for locus '{locusId}' is unavailable.";
                    return false;
                }
                int copies=material.Chromosomes.TryGetValue(locus.Chromosome,out int chromosomeCopies)
                    ?chromosomeCopies:material.Ploidy;
                if(copies<=0)continue;
                bool existed=genes.ContainsKey(locusId);
                genes[locusId]=Array.AsReadOnly(Enumerable.Repeat(template[0],copies).ToArray());
                if(!copyIndices.TryGetValue(locusId,out var indices)||indices.Count!=copies)
                    copyIndices[locusId]=Array.AsReadOnly(Enumerable.Range(0,copies).ToArray());
                if(!existed)added++;
            }
        }
        else
        {
            foreach(var locusId in rule.AddedLoci)
            {
                if(!species.InitialGenes.TryGetValue(locusId,out var template)||template==null||template.Count==0)
                    continue;
                if(genes.ContainsKey(locusId))
                {
                    // 已知旧指纹只描述尚未包含新增位点的旧定义；夹带新增位点说明记录并非该旧模型。
                    reason=$"Legacy record unexpectedly contains added locus '{locusId}'.";
                    return false;
                }
                var locus=schema.Loci.FirstOrDefault(item=>
                    string.Equals(item.Id,locusId,StringComparison.Ordinal));
                if(locus==null||template.Any(allele=>!string.Equals(allele,template[0],StringComparison.Ordinal))||
                    !locus.Alleles.Any(allele=>string.Equals(allele.Id,template[0],StringComparison.Ordinal)))
                {
                    reason=$"New locus '{locusId}' has no deterministic default template.";
                    return false;
                }
                int copies=material.Chromosomes.TryGetValue(locus.Chromosome,out int chromosomeCopies)
                    ?chromosomeCopies:material.Ploidy;
                if(copies<=0)continue;
                genes.Add(locusId,Array.AsReadOnly(Enumerable.Repeat(template[0],copies).ToArray()));
                copyIndices.Add(locusId,Array.AsReadOnly(Enumerable.Range(0,copies).ToArray()));
                added++;
            }
        }

        var migratedMaterial=material with
        {
            Identity=material.Identity with { RuleFingerprint=currentFingerprint },
            Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
            CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(copyIndices)
        };
        migrated=record with { Material=migratedMaterial };
        if(core.Validation.Validate(migrated,RuleCompatibility.Strict).Count!=0)
        {
            reason="Migrated material fails strict current-definition validation.";
            return false;
        }
        changed=true;
        addedLoci=added;
        status=DefinitionMigrationStatus.Prepared;
        return true;
    }

    private static DefinitionMigrationResult Invalid(CoreSaveSnapshot? snapshot,string reason)=>new(
        DefinitionMigrationStatus.InvalidData,snapshot!,0,0,reason);
}
