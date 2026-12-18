using StardewGenetics.Core.Events;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Core.Api;

/// <summary>当前候选公共 API 版本标识；不是存档或规则指纹版本。</summary>
public static class GeneticsApiVersion
{
    public const string Current="0.3.0-alpha";
    /// <summary>纯繁殖精确预测的默认组合上限；调用方可请求更小上限。</summary>
    public const int DefaultMaxPredictionCombinations=4096;
}

/// <summary>Alpha 能力集合；版本号不代表正式兼容承诺。</summary>
public interface IStardewGeneticsApi
{
    string ApiVersion {get;}
    IGeneticsQuery Genetics {get;}
    IGeneticsRegistry Registry {get;}
    IGeneticsOperations Operations {get;}
    IGeneticsResources Resources {get;}
    IGeneticsEvents Events {get;}
}

internal sealed record ScopedGeneticsApi(IGeneticsQuery Genetics,IGeneticsRegistry Registry,
    IGeneticsOperations Operations,IGeneticsResources Resources,IGeneticsEvents Events):IStardewGeneticsApi
{
    public string ApiVersion=>GeneticsApiVersion.Current;
}

/// <summary>可信宿主组装存档级能力；注册能力须在启动注册阶段预先取得。</summary>
public sealed class GeneticsApiSession
{
    private readonly GeneticsCore core;
    private readonly OperationSession operations;
    private readonly ResourceSession resources;
    private readonly EventSession events;
    public bool IsClosed {get;private set;}
    public GeneticsApiSession(GeneticsCore core,CoreSaveState save,string rulesRevision,
        GeneticEventDispatcher dispatcher,Func<string,string,bool> authorizeOperation,
        Func<string,string,string,bool> authorizeResource,Func<string,GeneticEvent,bool> authorizeEvent,
        BatchTransactionSession? batches=null,Func<CoreSaveState>? readCommitted=null,CommittedCalculations? committed=null,
        Func<string,Contracts.GeneticRecord,bool>? authorizeMaterial=null)
    {
        this.core=core;
        operations=new(core,save,rulesRevision,authorizeOperation,batches,committed,authorizeMaterial);
        resources=readCommitted==null?new(save,authorizeResource):new(readCommitted,authorizeResource);
        events=new(dispatcher,authorizeEvent);
    }
    public IStardewGeneticsApi ForOwner(string owner)
    {
        if(IsClosed) throw new InvalidOperationException("API session closed.");
        // 存档运行期不再发放注册权限，启动注册由独立 RegistrationSession 完成。
        return new ScopedGeneticsApi(core.Query,ClosedRegistry.Instance,
            operations.ForOwner(owner),resources.ForOwner(owner),events.ForOwner(owner));
    }
    public void Close()
    {
        IsClosed=true;operations.Close();resources.Close();events.Close();
    }

    private sealed class ClosedRegistry:IGeneticsRegistry
    {
        public static readonly ClosedRegistry Instance=new();
        public RegistrationStatus RegisterSchema(Definitions.GenomeSchema schema)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterSpecies(Definitions.SpeciesDefinition definition)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterBinding(Integration.SpeciesBinding binding)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterReproduction(Reproduction.ReproductionDefinition rule)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterDevelopment(Reproduction.DevelopmentRule rule)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterMutation(Expression.MutationDefinition rule)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterMutationGate(Expression.MutationStabilityRule rule)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterInteraction(Expression.GeneInteractionRule rule)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterTrait(Expression.TraitRule rule)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterDosage(Expression.DosageTraitRule rule)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterEffect(Expression.EffectDefinition effect)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterCarrier(Engineering.CarrierDefinition definition)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterRecipe(Engineering.OperationRecipe recipe)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterSpeciesKernel(Reproduction.SpeciesKernelRegistration registration)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterLifecycleState(History.LifecycleState state)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterLifecycleTransition(History.LifecycleTransition transition)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterInheritanceCarrier(Inheritance.InheritanceCarrierDefinition definition)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterInheritanceCapability(Inheritance.SpeciesInheritanceCapability capability)=>RegistrationStatus.Closed;
        public RegistrationStatus RegisterInheritanceCompatibility(Inheritance.CrossSpeciesInheritanceRule rule)=>RegistrationStatus.Closed;
    }
}
