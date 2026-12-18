using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.Persistence;

public enum ProtectedLoadStatus { Ready, MissingDefinitions, InvalidData, WrongSave }
public sealed record DefinitionProblem(string Location,string SpeciesId,IReadOnlyList<MaterialError> Errors)
{
    public IReadOnlyList<InheritanceCarrierError>? InheritanceErrors {get;init;}
}
public sealed record ProtectedLoadResult(ProtectedLoadStatus Status,string Original,
    CoreSaveState? State=null,IReadOnlyList<DefinitionProblem>? Problems=null);

/// <summary>缺失定义时保留完整原始存档并阻止覆盖；不构造部分可写核心。</summary>
public static class ProtectedSaveLoader
{
    public static ProtectedLoadResult Load(DefinitionRegistry definitions,string saveId,string raw,
        Action<LifecycleService>? configureLifecycle=null,Func<PollinationService>? createPollination=null,
        Func<JournaledOperations>? createOperations=null,Func<JournaledReproduction>? createReproduction=null)=>
        Load(definitions,saveId,raw,configureLifecycle,createPollination,createOperations,createReproduction,null);

    public static ProtectedLoadResult Load(DefinitionRegistry definitions,string saveId,string raw,
        Action<LifecycleService>? configureLifecycle,Func<PollinationService>? createPollination,
        Func<JournaledOperations>? createOperations,Func<JournaledReproduction>? createReproduction,
        InheritanceDefinitionRegistry? inheritance)
    {
        if(!CoreSaveCodec.TryDecode(raw,out var snapshot))
            return new(ProtectedLoadStatus.InvalidData,raw);
        if(snapshot!.SaveId!=saveId) return new(ProtectedLoadStatus.WrongSave,raw);
        if(snapshot.Lineage.Nodes==null || snapshot.Lifecycle.Materials==null ||
            snapshot.Lifecycle.GeneticChanges==null) return new(ProtectedLoadStatus.InvalidData,raw);
        var problems=new List<DefinitionProblem>();
        var validator=new MaterialValidation(definitions);
        bool invalid=false;
        void Check(string location,GeneticRecord? record)
        {
            if(record==null || ContractValidation.Validate(record).Count!=0){invalid=true;return;}
            var errors=validator.Validate(record);
            if(errors.Count==0) return;
            if(errors.Any(e=>e is MaterialError.UnknownSpecies or MaterialError.UnknownSchema or
                MaterialError.SpeciesSchemaMismatch or MaterialError.UnknownChromosome or
                MaterialError.UnknownLocus or MaterialError.UnknownAllele))
                problems.Add(new(location,record.Material.Identity.SpeciesId,errors));
            else invalid=true;
        }
        foreach(var n in snapshot.Lineage.Nodes)
        {
            if(n==null || string.IsNullOrWhiteSpace(n.SpeciesId)){invalid=true;continue;}
            if(!definitions.TryGetSpecies(n.SpeciesId,out _))
                problems.Add(new("lineage:"+n.Id,n.SpeciesId,new[]{MaterialError.UnknownSpecies}));
        }
        foreach(var m in snapshot.Lifecycle.Materials)
            Check("material:"+m?.Record?.MaterialId,m?.Record);
        foreach(var c in snapshot.Lifecycle.Carriers??Array.Empty<TrackedCarrier>())
        {
            if(c?.Carrier==null || c.Carrier.Payload==null){invalid=true;continue;}
            var location="carrier:"+c.Carrier.MaterialId;
            var speciesId=c.Carrier.Payload.SourceSpeciesId;
            if(inheritance==null)
            {
                problems.Add(new(location,speciesId,Array.Empty<MaterialError>())
                {
                    InheritanceErrors=new[]{InheritanceCarrierError.UnknownDefinition}
                });
                continue;
            }
            var errors=InheritanceCarrierValidation.Validate(c.Carrier,inheritance);
            if(errors.Count==0) continue;
            if(errors.Any(e=>e is InheritanceCarrierError.UnknownDefinition or InheritanceCarrierError.UnknownSpecies
                or InheritanceCarrierError.UnknownSchema or InheritanceCarrierError.SpeciesSchemaMismatch
                or InheritanceCarrierError.UnknownLocus or InheritanceCarrierError.UnknownAllele))
            {
                var mapped=errors.Where(e=>e is InheritanceCarrierError.UnknownSpecies or InheritanceCarrierError.UnknownSchema
                    or InheritanceCarrierError.UnknownLocus or InheritanceCarrierError.UnknownAllele or
                    InheritanceCarrierError.SpeciesSchemaMismatch).Select(e=>e switch
                {
                    InheritanceCarrierError.UnknownSpecies=>MaterialError.UnknownSpecies,
                    InheritanceCarrierError.UnknownSchema=>MaterialError.UnknownSchema,
                    InheritanceCarrierError.SpeciesSchemaMismatch=>MaterialError.SpeciesSchemaMismatch,
                    InheritanceCarrierError.UnknownLocus=>MaterialError.UnknownLocus,
                    _=>MaterialError.UnknownAllele
                }).Distinct().ToArray();
                problems.Add(new(location,speciesId,Array.AsReadOnly(mapped))
                {
                    InheritanceErrors=errors
                });
            }
            else invalid=true;
        }
        foreach(var e in snapshot.Lifecycle.GeneticChanges)
        {
            Check("before:"+e?.EventId,e?.Before);
            Check("after:"+e?.EventId,e?.After);
        }
        if(snapshot.Pollination!=null)
        {
            if(snapshot.Pollination.Pending==null) invalid=true;
            else foreach(var t in snapshot.Pollination.Pending)
            {
                Check("pollen:"+t?.Id,t?.Pollen);
                if(t!=null && !string.IsNullOrWhiteSpace(t.RecipientSpecies) && !definitions.TryGetSpecies(t.RecipientSpecies,out _))
                    problems.Add(new("recipient:"+t.Id,t.RecipientSpecies,new[]{MaterialError.UnknownSpecies}));
            }
        }
        foreach(var record in JournalSaveValidation.Records(snapshot)) Check("journal",record);
        if(invalid) return new(ProtectedLoadStatus.InvalidData,raw,Problems:problems.AsReadOnly());
        if(problems.Count!=0) return new(ProtectedLoadStatus.MissingDefinitions,raw,Problems:problems.AsReadOnly());
        return CoreSaveState.TryRestore(definitions,saveId,snapshot,out var state,configureLifecycle,createPollination,createOperations,createReproduction,inheritance)
            ?new(ProtectedLoadStatus.Ready,raw,state)
            :new(ProtectedLoadStatus.InvalidData,raw);
    }
}
