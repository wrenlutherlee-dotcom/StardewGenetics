using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Base;

/// <summary>
/// 品种登记领域状态：维护按品种 ID 与 (物种, 规范基因型键) 的稳定索引，
/// 提供无侧作用的登记、查询、改名与注销；不修改遗传材料、物品、库存、金币或科研进度。
/// </summary>
internal sealed class VarietyRegistry
{
    private readonly Dictionary<string,VarietyRecord> byId=new(StringComparer.Ordinal);
    private readonly Dictionary<(string SpeciesId,string GenotypeKey),VarietyRecord> byIdentity=
        new(IdentityComparer.Instance);
    private readonly VarietySaveState state;

    internal VarietyRegistry(VarietySaveState state)
    {
        this.state=state??throw new ArgumentNullException(nameof(state));
        if(state.Version!=VarietyContract.SaveSchemaVersion||state.Varieties==null)
            throw new ArgumentException("Invalid variety save state.",nameof(state));
        var identities=new HashSet<(string,string)>(IdentityComparer.Instance);
        foreach(var record in state.Varieties)
        {
            if(!VarietySaveStateCodec.ValidRecord(record))
                throw new ArgumentException("Invalid variety record.",nameof(state));
            if(!byId.TryAdd(record.VarietyId,record))
                throw new ArgumentException("Duplicate variety ID.",nameof(state));
            if(!identities.Add((record.SpeciesId,record.GenotypeKey)))
                throw new ArgumentException("Duplicate variety identity.",nameof(state));
            byIdentity[(record.SpeciesId,record.GenotypeKey)]=record;
        }
    }

    internal VarietySaveState State=>state;
    internal IReadOnlyList<VarietyRecord> Records=>state.Varieties.AsReadOnly();
    internal int Count=>state.Varieties.Count;

    internal VarietyRecord? FindById(string? varietyId)=>
        !string.IsNullOrWhiteSpace(varietyId)&&byId.TryGetValue(varietyId!,out var record)?record:null;

    internal VarietyRecord? FindByGenotype(string? speciesId,string? genotypeKey)=>
        !string.IsNullOrWhiteSpace(speciesId)&&!string.IsNullOrWhiteSpace(genotypeKey)&&
        byIdentity.TryGetValue((speciesId!,genotypeKey!),out var record)?record:null;

    internal VarietyMutationResult Register(ResolvedVarietyIdentity? identity,string? name,int registeredDay,
        Func<string>? idGenerator=null)
    {
        if(identity==null||!VarietyGenotypeIdentity.TryParse(identity.GenotypeKey,out var descriptor)||
            descriptor==null||descriptor.Kind!=GeneticMaterialKind.Individual||
            !string.Equals(descriptor.SpeciesId,identity.SpeciesId,StringComparison.Ordinal)||
            !string.Equals(descriptor.SchemaId,identity.SchemaId,StringComparison.Ordinal)||
            descriptor.SchemaVersion!=identity.SchemaVersion||descriptor.Ploidy!=identity.Ploidy||
            !VarietySaveStateCodec.ValidSpeciesId(identity.SpeciesId)||registeredDay<0)
            return new(VarietyMutationStatus.InvalidMaterial);
        if(!VarietyNameRules.TryNormalize(name,out var normalized,out var nameError))
            return new(VarietyNameRules.ToMutationStatus(nameError));
        if(byIdentity.TryGetValue((identity.SpeciesId,identity.GenotypeKey),out var existing))
            return new(VarietyMutationStatus.Duplicate,existing);
        if(state.Varieties.Count>=VarietyContract.MaxVarieties)
            return new(VarietyMutationStatus.CapacityExceeded);
        string? varietyId=null;
        for(int attempt=0;attempt<8;attempt++)
        {
            string candidate=(idGenerator!=null?idGenerator():null)??NewVarietyId();
            if(!VarietySaveStateCodec.ValidVarietyId(candidate)||byId.ContainsKey(candidate))continue;
            varietyId=candidate;
            break;
        }
        if(varietyId==null)return new(VarietyMutationStatus.Unavailable);
        var record=new VarietyRecord(varietyId,identity.SpeciesId,identity.GenotypeKey,normalized,registeredDay);
        if(!VarietySaveStateCodec.ValidRecord(record))return new(VarietyMutationStatus.InvalidMaterial);
        var candidateState=new VarietySaveState
        {
            Version=VarietyContract.SaveSchemaVersion,
            Varieties=new List<VarietyRecord>(state.Varieties){record}
        };
        var encode=VarietySaveStateCodec.TryEncode(candidateState,out _);
        if(encode==VarietyEncodeStatus.SizeLimitExceeded)return new(VarietyMutationStatus.SizeLimitExceeded);
        if(encode!=VarietyEncodeStatus.Ok)return new(VarietyMutationStatus.Unavailable);
        state.Varieties.Add(record);
        byId.Add(varietyId,record);
        byIdentity[(record.SpeciesId,record.GenotypeKey)]=record;
        return new(VarietyMutationStatus.Registered,record);
    }

    internal VarietyMutationResult Rename(string? varietyId,string? name)
    {
        var existing=FindById(varietyId);
        if(existing==null)return new(VarietyMutationStatus.NotFound);
        if(!VarietyNameRules.TryNormalize(name,out var normalized,out var nameError))
            return new(VarietyNameRules.ToMutationStatus(nameError));
        if(string.Equals(existing.Name,normalized,StringComparison.Ordinal))
            return new(VarietyMutationStatus.NoChange,existing);
        var updated=existing with {Name=normalized};
        if(!VarietySaveStateCodec.ValidRecord(updated))return new(VarietyMutationStatus.NameInvalidCharacters);
        var candidateState=new VarietySaveState
        {
            Version=VarietyContract.SaveSchemaVersion,
            Varieties=state.Varieties.Select(record=>ReferenceEquals(record,existing)?updated:record).ToList()
        };
        var encode=VarietySaveStateCodec.TryEncode(candidateState,out _);
        if(encode==VarietyEncodeStatus.SizeLimitExceeded)return new(VarietyMutationStatus.SizeLimitExceeded);
        if(encode!=VarietyEncodeStatus.Ok)return new(VarietyMutationStatus.Unavailable);
        int index=state.Varieties.FindIndex(record=>ReferenceEquals(record,existing));
        if(index<0)return new(VarietyMutationStatus.NotFound);
        state.Varieties[index]=updated;
        byId[existing.VarietyId]=updated;
        byIdentity[(updated.SpeciesId,updated.GenotypeKey)]=updated;
        return new(VarietyMutationStatus.Renamed,updated);
    }

    internal VarietyMutationResult Unregister(string? varietyId)
    {
        var existing=FindById(varietyId);
        if(existing==null)return new(VarietyMutationStatus.NotFound);
        int index=state.Varieties.FindIndex(record=>ReferenceEquals(record,existing));
        if(index<0)return new(VarietyMutationStatus.NotFound);
        state.Varieties.RemoveAt(index);
        byId.Remove(existing.VarietyId);
        byIdentity.Remove((existing.SpeciesId,existing.GenotypeKey));
        return new(VarietyMutationStatus.Removed,existing);
    }

    internal static string NewVarietyId()=>VarietyContract.VarietyIdPrefix+Guid.NewGuid().ToString("N");

    private sealed class IdentityComparer : IEqualityComparer<(string SpeciesId,string GenotypeKey)>
    {
        internal static readonly IdentityComparer Instance=new();

        public bool Equals((string SpeciesId,string GenotypeKey) x,(string SpeciesId,string GenotypeKey) y)=>
            string.Equals(x.SpeciesId,y.SpeciesId,StringComparison.Ordinal)&&
            string.Equals(x.GenotypeKey,y.GenotypeKey,StringComparison.Ordinal);

        public int GetHashCode((string SpeciesId,string GenotypeKey) obj)=>HashCode.Combine(
            StringComparer.Ordinal.GetHashCode(obj.SpeciesId??string.Empty),
            StringComparer.Ordinal.GetHashCode(obj.GenotypeKey??string.Empty));
    }
}
