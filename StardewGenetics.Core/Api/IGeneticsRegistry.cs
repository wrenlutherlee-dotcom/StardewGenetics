using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Core.Api;

public enum RegistrationStatus { Registered, Closed, ForeignNamespace, InvalidOrDuplicate }

/// <summary>绑定宿主确认的拓展身份；仅允许注册自身命名空间中的定义。</summary>
public interface IGeneticsRegistry
{
    RegistrationStatus RegisterSchema(GenomeSchema schema);
    RegistrationStatus RegisterSpecies(SpeciesDefinition definition);
    RegistrationStatus RegisterBinding(SpeciesBinding binding);
    RegistrationStatus RegisterReproduction(ReproductionDefinition rule);
    RegistrationStatus RegisterDevelopment(DevelopmentRule rule);
    RegistrationStatus RegisterMutation(MutationDefinition rule);
    RegistrationStatus RegisterMutationGate(MutationStabilityRule rule);
    RegistrationStatus RegisterInteraction(GeneInteractionRule rule);
    RegistrationStatus RegisterTrait(TraitRule rule);
    RegistrationStatus RegisterDosage(DosageTraitRule rule);
    RegistrationStatus RegisterEffect(EffectDefinition effect);
    RegistrationStatus RegisterCarrier(CarrierDefinition definition);
    RegistrationStatus RegisterRecipe(OperationRecipe recipe);
    /// <summary>注册物种特定的配子形成/克隆策略；需在规则冻结前完成。</summary>
    RegistrationStatus RegisterSpeciesKernel(SpeciesKernelRegistration registration);
    /// <summary>注册扩展生命周期状态；状态 ID 须位于调用者命名空间。</summary>
    RegistrationStatus RegisterLifecycleState(LifecycleState state);
    /// <summary>注册扩展生命周期转换；转换至少一端须位于调用者命名空间，且起始状态须为非终止状态。</summary>
    RegistrationStatus RegisterLifecycleTransition(LifecycleTransition transition);
    /// <summary>注册单等位基因遗传承载物定义；定义 ID 须位于调用者命名空间。</summary>
    RegistrationStatus RegisterInheritanceCarrier(InheritanceCarrierDefinition definition);
    /// <summary>注册物种级工程能力契约；物种 ID 须位于调用者命名空间。</summary>
    RegistrationStatus RegisterInheritanceCapability(SpeciesInheritanceCapability capability);
    /// <summary>注册显式跨物种单等位基因兼容规则；规则 ID 须位于调用者命名空间。</summary>
    RegistrationStatus RegisterInheritanceCompatibility(CrossSpeciesInheritanceRule rule);
}

/// <summary>宿主控制注册阶段；关闭后所有已发出的注册能力同时失效。</summary>
public sealed class RegistrationSession
{
    private readonly GeneticsCore core;
    public bool IsClosed {get;private set;}
    public RegistrationSession(GeneticsCore core)=>this.core=core;
    public IGeneticsRegistry ForOwner(string ownerId)
    {
        if(IsClosed) throw new InvalidOperationException("Registration closed.");
        if(string.IsNullOrWhiteSpace(ownerId) || ownerId.Split('.').Any(p=>p.Length==0 ||
            p.Any(c=>!((c>='a'&&c<='z'||c>='A'&&c<='Z'||c>='0'&&c<='9')||c=='_'||c=='-'))) ||
            ownerId.Equals("core",StringComparison.OrdinalIgnoreCase) ||
            ownerId.StartsWith("core.",StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Invalid or reserved owner ID.",nameof(ownerId));
        return new ScopedRegistry(this,ownerId);
    }
    public void Close()=>IsClosed=true;

    private sealed class ScopedRegistry : IGeneticsRegistry
    {
        private readonly RegistrationSession session;
        private readonly string prefix;
        private GeneticsCore core=>session.core;
        public ScopedRegistry(RegistrationSession session,string owner){this.session=session;prefix=owner+".";}
        private bool Owns(string? id)=>id!=null && id.Length>prefix.Length && id.StartsWith(prefix,StringComparison.Ordinal);
        private RegistrationStatus Add(string? id,Func<bool> register,string? target=null,bool requireTarget=false)
        {
            if(session.IsClosed) return RegistrationStatus.Closed;
            if(string.IsNullOrWhiteSpace(id)) return RegistrationStatus.InvalidOrDuplicate;
            if(!Owns(id)) return RegistrationStatus.ForeignNamespace;
            if(requireTarget)
            {
                if(string.IsNullOrWhiteSpace(target)) return RegistrationStatus.InvalidOrDuplicate;
                if(!Owns(target)) return RegistrationStatus.ForeignNamespace;
            }
            return register()?RegistrationStatus.Registered:RegistrationStatus.InvalidOrDuplicate;
        }
        public RegistrationStatus RegisterSchema(GenomeSchema schema)=>Add(schema?.Identity?.Id,()=>core.Definitions.RegisterSchema(schema).Count==0);
        public RegistrationStatus RegisterSpecies(SpeciesDefinition definition)=>Add(definition?.Id,()=>core.Definitions.RegisterSpecies(definition).Count==0);
        public RegistrationStatus RegisterBinding(SpeciesBinding binding)=>Add(binding?.CarrierDefinitionId??binding?.SpeciesId,()=>core.Bindings.Register(binding!));
        public RegistrationStatus RegisterReproduction(ReproductionDefinition rule)=>Add(rule?.Id,()=>core.ReproductionRules.Register(rule!).Count==0,rule?.SpeciesId,true);
        public RegistrationStatus RegisterDevelopment(DevelopmentRule rule)=>Add(rule?.SpeciesId,()=>core.Development.Register(rule!));
        public RegistrationStatus RegisterMutation(MutationDefinition rule)=>Add(rule?.Id,()=>core.Mutations.Register(rule!),rule?.Schema?.Id,true);
        public RegistrationStatus RegisterMutationGate(MutationStabilityRule rule)=>Add(rule?.Id,()=>core.Mutations.RegisterStability(rule!),rule?.Schema?.Id,true);
        public RegistrationStatus RegisterInteraction(GeneInteractionRule rule)=>Add(rule?.Id,()=>core.Interactions.Register(rule!),rule?.Schema?.Id,true);
        public RegistrationStatus RegisterTrait(TraitRule rule)=>Add(rule?.Id,()=>core.Traits.Register(rule!),rule?.Schema?.Id,true);
        public RegistrationStatus RegisterDosage(DosageTraitRule rule)=>Add(rule?.Id,()=>core.Dosage.Register(rule!),rule?.Schema?.Id,true);
        public RegistrationStatus RegisterEffect(EffectDefinition effect)=>Add(effect?.Id,()=>core.Phenotypes.Register(effect!));
        public RegistrationStatus RegisterCarrier(CarrierDefinition definition)=>Add(definition?.Id,()=>core.Carriers.Register(definition!));
        public RegistrationStatus RegisterRecipe(OperationRecipe recipe)=>Add(recipe?.Id,()=>core.Recipes.Register(recipe!));
        public RegistrationStatus RegisterSpeciesKernel(SpeciesKernelRegistration registration)=>
            Add(registration?.Id,()=>core.RegisterSpeciesKernel(registration),registration?.SpeciesId,true);
        public RegistrationStatus RegisterLifecycleState(LifecycleState state)=>
            Add(state?.Id,()=>core.LifecycleDefinitions.RegisterState(state));
        public RegistrationStatus RegisterLifecycleTransition(LifecycleTransition transition)
        {
            if(session.IsClosed)return RegistrationStatus.Closed;
            if(transition==null||string.IsNullOrWhiteSpace(transition.From)||
                string.IsNullOrWhiteSpace(transition.To))return RegistrationStatus.InvalidOrDuplicate;
            if(!Owns(transition.From)&&!Owns(transition.To))return RegistrationStatus.ForeignNamespace;
            return core.LifecycleDefinitions.RegisterTransition(transition)
                ?RegistrationStatus.Registered:RegistrationStatus.InvalidOrDuplicate;
        }
        public RegistrationStatus RegisterInheritanceCarrier(InheritanceCarrierDefinition definition)=>
            Add(definition?.Id,()=>core.InheritanceDefinitions.RegisterCarrier(definition!));
        public RegistrationStatus RegisterInheritanceCapability(SpeciesInheritanceCapability capability)=>
            Add(capability?.SpeciesId,()=>core.InheritanceDefinitions.RegisterCapability(capability!));
        public RegistrationStatus RegisterInheritanceCompatibility(CrossSpeciesInheritanceRule rule)=>
            Add(rule?.Id,()=>core.InheritanceDefinitions.RegisterCompatibility(rule!));
    }
}
