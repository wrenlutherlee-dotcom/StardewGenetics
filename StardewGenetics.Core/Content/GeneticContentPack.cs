using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Core.Content;

public sealed record GeneticContentPack
{
    public int FormatVersion {get;init;}
    public string OwnerId {get;init;}="";
    public string Version {get;init;}="";
    public IReadOnlyList<string> Dependencies {get;init;}=Array.Empty<string>();
    public IReadOnlyList<GenomeSchema> Schemas {get;init;}=Array.Empty<GenomeSchema>();
    public IReadOnlyList<SpeciesDefinition> Species {get;init;}=Array.Empty<SpeciesDefinition>();
    public IReadOnlyList<SpeciesBinding> Bindings {get;init;}=Array.Empty<SpeciesBinding>();
    public IReadOnlyList<EffectDefinition> Effects {get;init;}=Array.Empty<EffectDefinition>();
    public IReadOnlyList<DevelopmentRule> Development {get;init;}=Array.Empty<DevelopmentRule>();
    public IReadOnlyList<ReproductionDefinition> Reproduction {get;init;}=Array.Empty<ReproductionDefinition>();
    public IReadOnlyList<MutationDefinition> Mutations {get;init;}=Array.Empty<MutationDefinition>();
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<MutationStabilityRule>? MutationGates {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<LifecycleState>? LifecycleStates {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<LifecycleTransition>? LifecycleTransitions {get;init;}
    public IReadOnlyList<GeneInteractionRule> Interactions {get;init;}=Array.Empty<GeneInteractionRule>();
    public IReadOnlyList<TraitRule> Traits {get;init;}=Array.Empty<TraitRule>();
    public IReadOnlyList<DosageTraitRule> Dosage {get;init;}=Array.Empty<DosageTraitRule>();
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<DefinitionMigrationRule>? DefinitionMigrations {get;init;}
    public IReadOnlyList<CarrierDefinition> Carriers {get;init;}=Array.Empty<CarrierDefinition>();
    public IReadOnlyList<OperationRecipe> Recipes {get;init;}=Array.Empty<OperationRecipe>();
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<InheritanceCarrierDefinition>? InheritanceCarriers {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<SpeciesInheritanceCapability>? InheritanceCapabilities {get;init;}
    [JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<CrossSpeciesInheritanceRule>? InheritanceCompatibility {get;init;}
}

public sealed record ContentPackSource(string OwnerId,string Json);
public sealed record ContentPackError(string OwnerId,string Stage,int Index,string Code)
{
    public string? ResourceId {get;init;}
}
public sealed record ContentLoadResult(GeneticsCore? Core,IReadOnlyList<ContentPackError> Errors)
{
    public string? ContentRevision {get;init;}
}

/// <summary>在新核心中加载整组内容包；失败时不发布候选核心。</summary>
public static class ContentPackLoader
{
    private static readonly JsonSerializerOptions Options=new(){
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    public static ContentLoadResult Load(IEnumerable<ContentPackSource> sources,Func<GeneticsCore>? createCore=null)
    {
        var errors=new List<ContentPackError>();
        ContentLoadResult Fail()=>new(null,errors.AsReadOnly());
        var packs=new Dictionary<string,GeneticContentPack>(StringComparer.Ordinal);
        foreach(var source in sources)
        {
            GeneticContentPack? pack;
            try{pack=JsonSerializer.Deserialize<GeneticContentPack>(source.Json,Options);}
            catch(JsonException){errors.Add(new(source.OwnerId,"parse",-1,"invalid_json"));continue;}
            catch(NotSupportedException){errors.Add(new(source.OwnerId,"parse",-1,"unsupported_json"));continue;}
            if(pack==null || pack.FormatVersion!=1 || pack.OwnerId!=source.OwnerId ||
                string.IsNullOrWhiteSpace(pack.OwnerId)||!System.Version.TryParse(pack.Version,out _) ||
                pack.Dependencies==null || pack.Dependencies.Any(string.IsNullOrWhiteSpace) ||
                pack.Dependencies.Distinct(StringComparer.Ordinal).Count()!=pack.Dependencies.Count ||
                pack.Schemas==null || pack.Species==null || pack.Bindings==null || pack.Effects==null || pack.Development==null || pack.Reproduction==null || pack.Mutations==null || pack.Interactions==null || pack.Traits==null || pack.Dosage==null || pack.Carriers==null || pack.Recipes==null ||
                !packs.TryAdd(pack.OwnerId,pack))
                errors.Add(new(source.OwnerId,"manifest",-1,"invalid_or_duplicate"));
        }
        if(errors.Count!=0)return Fail();
        foreach(var pack in packs.Values.OrderBy(p=>p.OwnerId,StringComparer.Ordinal))
            foreach(var dep in pack.Dependencies)
                if(!packs.ContainsKey(dep)) errors.Add(new(pack.OwnerId,"dependencies",-1,"missing:"+dep));
        if(errors.Count!=0)return Fail();
        var ordered=new List<GeneticContentPack>();
        var remaining=new HashSet<string>(packs.Keys,StringComparer.Ordinal);
        while(remaining.Count!=0)
        {
            var ready=remaining.Where(id=>packs[id].Dependencies.All(d=>!remaining.Contains(d)))
                .OrderBy(id=>id,StringComparer.Ordinal).ToArray();
            if(ready.Length==0){errors.Add(new("","dependencies",-1,"cycle"));return Fail();}
            foreach(var id in ready){ordered.Add(packs[id]);remaining.Remove(id);}
        }
        var core=createCore?.Invoke()??new GeneticsCore();
        var session=new RegistrationSession(core);
        var registries=new Dictionary<string,IGeneticsRegistry>(StringComparer.Ordinal);
        foreach(var pack in ordered)
        {
            try{registries.Add(pack.OwnerId,session.ForOwner(pack.OwnerId));}
            catch(ArgumentException){errors.Add(new(pack.OwnerId,"manifest",-1,"invalid_owner"));}
        }
        if(errors.Count!=0){session.Close();return Fail();}
        static string? ResourceIdOf(object? value)=>value switch
        {
            GenomeSchema schema=>schema.Identity?.Id,
            SpeciesDefinition species=>species.Id,
            SpeciesBinding binding=>binding.ObjectId,
            DevelopmentRule rule=>rule.SpeciesId,
            ReproductionDefinition rule=>rule.Id,
            MutationDefinition rule=>rule.Id,
            MutationStabilityRule rule=>rule.Id,
            LifecycleState state=>state.Id,
            LifecycleTransition transition=>transition.From+"->"+transition.To,
            GeneInteractionRule rule=>rule.Id,
            TraitRule rule=>rule.Id,
            DosageTraitRule rule=>rule.Id,
            EffectDefinition effect=>effect.Id,
            CarrierDefinition definition=>definition.Id,
            OperationRecipe recipe=>recipe.Id,
            InheritanceCarrierDefinition definition=>definition.Id,
            SpeciesInheritanceCapability capability=>capability.SpeciesId,
            CrossSpeciesInheritanceRule rule=>rule.Id,
            _=>null
        };
        void Stage<T>(string name,Func<GeneticContentPack,IReadOnlyList<T>> select,
            Func<IGeneticsRegistry,T,RegistrationStatus> register)
        {
            foreach(var pack in ordered)
            {
                var list=select(pack);
                for(int i=0;i<list.Count;i++)
                {
                    var resourceId=ResourceIdOf(list[i]);
                    try
                    {
                        var status=register(registries[pack.OwnerId],list[i]);
                        if(status!=RegistrationStatus.Registered)
                            errors.Add(new(pack.OwnerId,name,i,status.ToString()){ResourceId=resourceId});
                    }
                    catch(ArgumentException){errors.Add(new(pack.OwnerId,name,i,"invalid_definition"){ResourceId=resourceId});}
                    catch(InvalidOperationException){errors.Add(new(pack.OwnerId,name,i,"invalid_definition"){ResourceId=resourceId});}
                }
            }
        }
        try
        {
            Stage("Schemas",p=>p.Schemas,(r,v)=>r.RegisterSchema(v));
            if(errors.Count!=0)return Fail();
            Stage("Species",p=>p.Species,(r,v)=>r.RegisterSpecies(v));
            if(errors.Count!=0)return Fail();
            foreach(var pack in ordered)
            {
                var migrations=pack.DefinitionMigrations??Array.Empty<DefinitionMigrationRule>();
                for(int i=0;i<migrations.Count;i++)
                {
                    if(core.DefinitionMigrations.Register(pack.OwnerId,migrations[i]))continue;
                    errors.Add(new(pack.OwnerId,"DefinitionMigrations",i,"invalid_definition")
                    {
                        ResourceId=migrations[i]?.Id
                    });
                }
            }
            if(errors.Count!=0)return Fail();
            Stage("Effects",p=>p.Effects,(r,v)=>r.RegisterEffect(v));
            if(errors.Count!=0)return Fail();
            Stage("Development",p=>p.Development,(r,v)=>r.RegisterDevelopment(v));
            if(errors.Count!=0)return Fail();
            Stage("Reproduction",p=>p.Reproduction,(r,v)=>r.RegisterReproduction(v));
            if(errors.Count!=0)return Fail();
            Stage("Mutations",p=>p.Mutations,(r,v)=>r.RegisterMutation(v));
            if(errors.Count!=0)return Fail();
            Stage("MutationGates",p=>p.MutationGates??Array.Empty<MutationStabilityRule>(),(r,v)=>r.RegisterMutationGate(v));
            if(errors.Count!=0)return Fail();
            Stage("LifecycleStates",p=>p.LifecycleStates??Array.Empty<LifecycleState>(),(r,v)=>r.RegisterLifecycleState(v));
            if(errors.Count!=0)return Fail();
            Stage("LifecycleTransitions",p=>p.LifecycleTransitions??Array.Empty<LifecycleTransition>(),(r,v)=>r.RegisterLifecycleTransition(v));
            if(errors.Count!=0)return Fail();
            Stage("Interactions",p=>p.Interactions,(r,v)=>r.RegisterInteraction(v));
            if(errors.Count!=0)return Fail();
            Stage("Traits",p=>p.Traits,(r,v)=>r.RegisterTrait(v));
            if(errors.Count!=0)return Fail();
            Stage("Dosage",p=>p.Dosage,(r,v)=>r.RegisterDosage(v));
            if(errors.Count!=0)return Fail();
            Stage("Carriers",p=>p.Carriers,(r,v)=>r.RegisterCarrier(v));
            if(errors.Count!=0)return Fail();
            Stage("InheritanceCarriers",p=>p.InheritanceCarriers??Array.Empty<InheritanceCarrierDefinition>(),(r,v)=>r.RegisterInheritanceCarrier(v));
            if(errors.Count!=0)return Fail();
            Stage("InheritanceCapabilities",p=>p.InheritanceCapabilities??Array.Empty<SpeciesInheritanceCapability>(),(r,v)=>r.RegisterInheritanceCapability(v));
            if(errors.Count!=0)return Fail();
            Stage("InheritanceCompatibility",p=>p.InheritanceCompatibility??Array.Empty<CrossSpeciesInheritanceRule>(),(r,v)=>r.RegisterInheritanceCompatibility(v));
            if(errors.Count!=0)return Fail();
            Stage("Bindings",p=>p.Bindings,(r,v)=>r.RegisterBinding(v));
            if(errors.Count!=0)return Fail();
            Stage("Recipes",p=>p.Recipes,(r,v)=>r.RegisterRecipe(v));
            if(errors.Count!=0)return Fail();
            return new(core,Array.Empty<ContentPackError>()) {ContentRevision=ContentFingerprint.Compute(ordered)};
        }
        finally{session.Close();}
    }
}
