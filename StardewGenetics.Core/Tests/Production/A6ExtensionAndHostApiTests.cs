using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class A6ExtensionAndHostApiTests
{
    private static readonly SchemaReference SchemaId=new("ext.schema",1);
    private const string SpeciesId="ext.plant";

    private static GenomeSchema Schema()=>new(SchemaId,
        new[]{new ChromosomeSpec(1,100)},
        new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})});

    private static SpeciesDefinition Species()=>new(SpeciesId,SchemaId,2,
        new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}});

    private static GeneticRecord Individual(params string[] alleles)=>
        new(1,new GeneticMaterial(new GeneticIdentity(SpeciesId,SchemaId),GeneticMaterialKind.Individual,2,
            new Dictionary<int,int>{[1]=2},
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=alleles}));

    private static GeneticRecord Gamete(params string[] alleles)=>
        new(1,new GeneticMaterial(new GeneticIdentity(SpeciesId,SchemaId),GeneticMaterialKind.Gamete,1,
            new Dictionary<int,int>{[1]=1},
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=alleles}));

    private static GeneticsCore BuildCore(Action<GeneticsCore>? configure=null)
    {
        var core=new GeneticsCore(randomFactory:()=>new Random(1));
        Assert.Empty(core.Definitions.RegisterSchema(Schema()));
        Assert.Empty(core.Definitions.RegisterSpecies(Species()));
        Assert.Empty(core.ReproductionRules.Register(new("ext.cross",SpeciesId,
            ReproductionMode.CrossFertilization,TransferMode.Direct,Array.Empty<string>())));
        Assert.True(core.Development.Register(new(SpeciesId,1,4,1,4,
            new[]{"Color"},Array.Empty<string>(),Array.Empty<string>())));
        configure?.Invoke(core);
        core.FreezeRules();
        return core;
    }

    [Fact]
    public void ContentPackRegistersLifecycleDefinitionsAndRestoresWithDefinitions()
    {
        var packSchema=new SchemaReference("pack.a.schema",1);
        var packSpecies="pack.a.plant";
        var pack=new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId="pack.a",
            Version="1.0",
            Schemas=new[]{new GenomeSchema(packSchema,
                new[]{new ChromosomeSpec(1,100)},
                new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})},
            Species=new[]{new SpeciesDefinition(packSpecies,packSchema,2,
                new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})},
            LifecycleStates=new[]{new LifecycleState("pack.a.dormant",false)},
            LifecycleTransitions=new[]{
                new LifecycleTransition("core.active","pack.a.dormant"),
                new LifecycleTransition("pack.a.dormant","core.active")
            }
        };
        var json=JsonSerializer.Serialize(pack,new JsonSerializerOptions{
            Converters={new System.Text.Json.Serialization.JsonStringEnumConverter(null,false)}
        });
        var loaded=ContentPackLoader.Load(new[]{new ContentPackSource("pack.a",json)});
        Assert.Empty(loaded.Errors);
        Assert.NotNull(loaded.Core);
        var core=loaded.Core!;
        core.FreezeRules();
        Assert.Contains(core.LifecycleDefinitions.ExportStates(),s=>s.Id=="pack.a.dormant");
        Assert.Contains(core.LifecycleDefinitions.ExportTransitions(),
            t=>t.From=="core.active"&&t.To=="pack.a.dormant");

        var save=core.CreateSave("save");
        var record=core.InitialMaterials.Create(packSpecies);
        save.Lifecycle.Track(record,"material",2,new GeneticTime("game",1),"created");
        Assert.True(save.Lifecycle.ChangeState("material","pack.a.dormant",
            new GeneticTime("game",1),"moved","pack.a.move"));
        Assert.Equal("pack.a.dormant",save.Lifecycle.Find("material")!.State);
        var snapshot=save.Export(0);
        Assert.True(core.TryRestoreSave("save",snapshot,out var restored));
        Assert.Equal("pack.a.dormant",restored!.Lifecycle.Find("material")!.State);
        var without=new GeneticsCore();
        Assert.False(without.TryRestoreSave("save",snapshot,out _));
    }

    [Fact]
    public void RegistrationValidationReportsStagesResourceIdsAndRejectsInvalidResources()
    {
        var pack=new GeneticContentPack
        {
            FormatVersion=1,
            OwnerId="pack.bad",
            Version="1.0",
            LifecycleTransitions=new[]{new LifecycleTransition("pack.bad.dormant","pack.bad.missing")}
        };
        var json=JsonSerializer.Serialize(pack,new JsonSerializerOptions{
            Converters={new System.Text.Json.Serialization.JsonStringEnumConverter(null,false)}
        });
        var result=ContentPackLoader.Load(new[]{new ContentPackSource("pack.bad",json)});
        Assert.Null(result.Core);
        var error=Assert.Single(result.Errors);
        Assert.Equal("LifecycleTransitions",error.Stage);
        Assert.Equal("pack.bad.dormant->pack.bad.missing",error.ResourceId);
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate.ToString(),error.Code);

        var core=new GeneticsCore();
        var session=new RegistrationSession(core);
        var owner=session.ForOwner("pack.c");
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterLifecycleState(new("pack.c.dormant",false)));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate,owner.RegisterLifecycleState(new("pack.c.dormant",false)));
        Assert.Equal(RegistrationStatus.ForeignNamespace,owner.RegisterLifecycleState(new("core.extra",false)));
        Assert.Equal(RegistrationStatus.Registered,
            owner.RegisterLifecycleTransition(new("core.active","pack.c.dormant")));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate,
            owner.RegisterLifecycleTransition(new("core.active","pack.c.dormant")));
        Assert.Equal(RegistrationStatus.ForeignNamespace,
            owner.RegisterLifecycleTransition(new("core.active","core.stored")));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate,
            owner.RegisterLifecycleTransition(new("core.consumed","pack.c.dormant")));
        session.Close();
        Assert.Equal(RegistrationStatus.Closed,owner.RegisterLifecycleState(new("pack.c.other",false)));
        Assert.Equal(RegistrationStatus.Closed,owner.RegisterLifecycleTransition(new("core.active","pack.c.dormant")));
    }

    [Fact]
    public void SpeciesKernelStrategyUsesDefaultAlgorithmAndReportsPredictionLimit()
    {
        var calls=0;
        GeneticKernelContext? seen=null;
        var core=new GeneticsCore(randomFactory:()=>new Random(1));
        var session=new RegistrationSession(core);
        var owner=session.ForOwner("ext");
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterSchema(Schema()));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterSpecies(Species()));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterReproduction(new("ext.cross",SpeciesId,
            ReproductionMode.CrossFertilization,TransferMode.Direct,Array.Empty<string>())));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterReproduction(new("ext.clone",SpeciesId,
            ReproductionMode.Clonal,TransferMode.Direct,Array.Empty<string>())));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterDevelopment(new(SpeciesId,1,4,1,4,
            new[]{"Color"},Array.Empty<string>(),Array.Empty<string>())));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterSpeciesKernel(new(
            "ext.strategy",SpeciesId,"1.0",(random,context)=>{
                calls++;seen=context;
                return context.Default;
            })));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate,owner.RegisterSpeciesKernel(new(
            "ext.second",SpeciesId,"1.0",(_,context)=>context.Default)));
        Assert.Equal(RegistrationStatus.ForeignNamespace,owner.RegisterSpeciesKernel(
            new SpeciesKernelRegistration("ext.foreign","other.plant","1.0",(_,context)=>context.Default)));
        session.Close();
        core.FreezeRules();

        var catalog=core.Query.GetCatalog();
        Assert.Equal("ext.strategy",Assert.Single(catalog.SpeciesKernels).Id);
        var parent=Individual("A","a");
        var first=new ReproductionParent("first",parent);
        var second=new ReproductionParent("second",Individual("A","A"));
        var outcome=core.Query.SimulateReproduction("ext.cross",first,second,new Random(2));
        Assert.Equal(ReproductionStatus.Formed,outcome.Status);
        Assert.True(calls>0);
        Assert.Equal(SpeciesId,seen!.SpeciesId);
        Assert.Equal(SchemaId,seen.Schema.Identity);
        Assert.Equal(SpeciesId,seen.Species.Id);
        Assert.NotNull(seen.Default);
        var prediction=core.Query.PredictReproduction("ext.cross",first,second);
        Assert.Equal(ReproductionPredictionCapability.Unsupported,prediction.Capability);
        Assert.Equal("core.prediction.custom_kernel",prediction.Limitation);
        var clone=core.Query.PredictReproduction("ext.clone",first);
        Assert.Equal(ReproductionPredictionCapability.Unsupported,clone.Capability);
        Assert.Equal("core.prediction.custom_kernel",clone.Limitation);
    }

    [Fact]
    public void CustomLifecycleAndKernelParticipateInEffectiveRuleFingerprint()
    {
        var baseline=BuildCore();
        var custom=new GeneticsCore(randomFactory:()=>new Random(1));
        var session=new RegistrationSession(custom);
        var owner=session.ForOwner("ext");
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterSchema(Schema()));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterSpecies(Species()));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterReproduction(new("ext.cross",SpeciesId,
            ReproductionMode.CrossFertilization,TransferMode.Direct,Array.Empty<string>())));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterDevelopment(new(SpeciesId,1,4,1,4,
            new[]{"Color"},Array.Empty<string>(),Array.Empty<string>())));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterLifecycleState(new("ext.dormant",false)));
        Assert.Equal(RegistrationStatus.Registered,
            owner.RegisterLifecycleTransition(new("core.active","ext.dormant")));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterSpeciesKernel(new(
            "ext.strategy",SpeciesId,"1.0",(_,context)=>context.Default)));
        session.Close();
        custom.FreezeRules();
        Assert.NotEqual(baseline.EffectiveRuleFingerprint,custom.EffectiveRuleFingerprint);
        Assert.Contains(custom.Query.GetCatalog().LifecycleStates,s=>s.Id=="ext.dormant");
        Assert.Contains(custom.Query.GetCatalog().LifecycleTransitions,
            t=>t.From=="core.active"&&t.To=="ext.dormant");
    }

    [Fact]
    public void SimulatedExtensionUsesFormalCoreContractsWithoutBypassingSessionAuthority()
    {
        var core=BuildCore(candidate=>{
            Assert.True(candidate.Phenotypes.Register(new EffectDefinition("ext.effect",EffectAggregation.Sum,0,10)));
            Assert.True(candidate.Traits.Register(new TraitRule("ext.trait",SchemaId,"ext.effect",
                new[]{new AlleleCondition("Color","A",1)},0,NumericValue:2)));
            Assert.True(candidate.Mutations.Register(new("ext.mutation",SchemaId,"mature","Color","a","A",1,
                Array.Empty<AlleleCondition>())));
        });
        var save=core.CreateSave("save");
        var time=new GeneticTime("game",1);
        save.Lifecycle.Track(Individual("A","a"),"batch",4,time,"created");
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            core.TryRestoreSave("save",snapshot,out var state)?state:null;
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        var reader=new CommittedResourceReader(store,Restore);
        var transactions=new CoreTransactions(store,Restore);
        var batches=new BatchTransactionSession(transactions,core.Merge,core.EffectiveRuleFingerprint!,
            (owner,request)=>owner=="ext");
        var committed=new CommittedCalculations(store,Restore,()=>false);
        var dispatcher=new GeneticEventDispatcher();
        var apiSession=new GeneticsApiSession(core,save,core.EffectiveRuleFingerprint!,dispatcher,
            (owner,operation)=>owner=="ext",(owner,kind,id)=>owner=="ext",(owner,evt)=>owner=="ext",
            batches,reader.Read,committed,(owner,record)=>owner=="ext");
        var api=apiSession.ForOwner("ext");
        var record=api.Resources.FindMaterial("batch")!.Record;
        Assert.Equal("A",api.Resources.FindMaterial("batch")!.Record.Material.Genes["Color"][0]);
        Assert.NotEmpty(api.Resources.GetHistory("batch"));
        Assert.Empty(api.Resources.GetGeneticHistory("batch"));
        Assert.Contains(api.Resources.GetLifecycleStates(),s=>s.Id=="core.active");
        Assert.NotEmpty(api.Resources.GetLifecycleTransitions());
        Assert.Throws<NotSupportedException>(()=>
            ((IDictionary<string,IReadOnlyList<string>>)record.Material.Genes).Clear());
        var effects=Assert.Single(api.Genetics.EvaluatePhenotype(record));
        Assert.Equal(2,effects.NumericValue);
        Assert.True(api.Genetics.AssessStructure(record).Complete);
        Assert.True(api.Genetics.AssessDevelopment(record).Viable);
        Assert.NotNull(api.Genetics.GetCatalog());

        var copy=api.Operations.CalculateEngineering("copy-1",
            new OperationRequest(BasicOperations.Copy,new[]{Gamete("A")}));
        Assert.Equal(CalculationStatus.Calculated,copy.Status);
        Assert.Single(copy.Entry!.Result.Products);
        Assert.Throws<NotSupportedException>(()=>((IList<GeneticRecord>)copy.Entry.Result.Products).Clear());
        var induced=api.Operations.CalculateEngineering("induce-1",
            new OperationRequest(LocusEditing.Induce,new[]{Gamete("a")},
                new Dictionary<string,string>{["locus"]="Color",["index"]="0",["trigger"]="mature"}));
        Assert.Equal(CalculationStatus.Calculated,induced.Status);
        Assert.Equal("A",Assert.Single(Assert.Single(induced.Entry!.Result.Products).Material.Genes["Color"]));
        var reproduction=api.Operations.CalculateReproduction("rep-1","ext.cross",
            new ReproductionParent("first",Individual("A","a")),
            new ReproductionParent("second",Individual("A","A")));
        Assert.Equal(CalculationStatus.Calculated,reproduction.Status);
        Assert.Equal(ReproductionStatus.Formed,reproduction.Entry!.Result.Status);

        var seen=new List<GeneticEvent>();
        var subscriptionId="ext-sub";
        Assert.True(api.Events.Subscribe(subscriptionId,GeneticEventTypes.BatchSplit,seen.Add));
        var split=api.Operations.ExecuteBatch("split-1",store.Read().Revision,
            new BatchRequest(BatchAction.Split,"batch",2,time,OutputId:"split-batch"));
        Assert.Equal(TransactionStatus.Committed,split.Status);
        Assert.Empty(dispatcher.Dispatch(split));
        Assert.Equal(GeneticEventTypes.BatchSplit,Assert.Single(seen).Type);
        Assert.Equal(2,api.Resources.FindMaterial("split-batch")!.Quantity);
        var consume=api.Operations.ExecuteBatch("consume-1",store.Read().Revision,
            new BatchRequest(BatchAction.Consume,"split-batch",1,time));
        Assert.Equal(TransactionStatus.Committed,consume.Status);
        Assert.Equal(1,api.Resources.FindMaterial("split-batch")!.Quantity);

        var denied=apiSession.ForOwner("other");
        Assert.Throws<UnauthorizedAccessException>(()=>denied.Resources.FindMaterial("batch"));
        Assert.Throws<UnauthorizedAccessException>(()=>denied.Operations.CalculateEngineering("copy-2",
            new OperationRequest(BasicOperations.Copy,new[]{Gamete("A")})));
        Assert.Equal(RegistrationStatus.Closed,
            denied.Registry.RegisterLifecycleState(new("other.state",false)));
        apiSession.Close();
        Assert.Throws<InvalidOperationException>(()=>api.Resources.FindMaterial("batch"));
        Assert.False(api.Events.Subscribe("new",GeneticEventTypes.BatchSplit,seen.Add));
        Assert.Empty(api.Genetics.Validate(record));
    }

    [Fact]
    public void HostApiReportsInitializationStatusPermissionsAndIsolatesEvents()
    {
        var installed=new HashSet<string>{"ext","other"};
        var initialized=false;
        var saveAvailable=false;
        var canWrite=false;
        var role=HostMultiplayerRole.Unknown;
        HostOperationRequest? submitted=null;
        ResourceSession? resources=null;
        var api=new StartupApi(id=>installed.Contains(id),
            isInitialized:()=>initialized,
            saveSessionAvailable:()=>saveAvailable,
            canWrite:()=>canWrite,
            role:()=>role,
            submitOperation:request=>{submitted=request;return new HostOperationResult(HostOperationStatus.Completed);},
            resourcesForOwner:owner=>resources?.ForOwner(owner));
        var registrationCompleted=0;
        var states=new List<HostSaveSessionState>();
        api.RegistrationCompleted+=()=>registrationCompleted++;
        api.SaveSessionChanged+=_=>throw new InvalidOperationException("subscriber failure");
        api.SaveSessionChanged+=state=>states.Add(state);

        var before=api.GetStatus();
        Assert.False(before.IsInitialized);
        Assert.False(before.IsSaveSessionAvailable);
        Assert.False(before.CanWrite);
        Assert.False(before.RemoteWritesEnabled);
        Assert.Equal(GeneticsApiVersion.Current,before.ApiVersion);
        Assert.Null(api.GetQuery());
        Assert.Null(api.GetMappings());
        Assert.Null(api.GetEvents("ext"));
        Assert.Equal(HostOperationStatus.Uninitialized,
            api.SubmitOperation(new("req-0",HostOperationKind.RegisterInventoryFounder,0)).Status);
        Assert.False(api.RegisterStartup("missing",_=>{ }));
        Assert.True(api.RegisterStartup("ext",registry=>{
            Assert.Equal(RegistrationStatus.Registered,registry.RegisterSchema(Schema()));
            Assert.Equal(RegistrationStatus.Registered,registry.RegisterSpecies(Species()));
            Assert.Equal(RegistrationStatus.Registered,registry.RegisterBinding(new("stardew","(O)1","seed",SpeciesId)));
        }));
        Assert.False(api.RegisterStartup("ext",_=>{ }));
        var core=new GeneticsCore();
        api.Complete(core);
        Assert.Equal(1,registrationCompleted);
        Assert.NotNull(api.GetQuery());
        Assert.Single(api.GetMappings()!);
        Assert.Equal(GeneticsApiVersion.Current,api.GetQuery()!.Capabilities.ApiVersion);
        initialized=true;
        var resourceSave=core.CreateSave("save");
        resourceSave.Lifecycle.Track(core.InitialMaterials.Create(SpeciesId),"material",1,
            new GeneticTime("game",1),"created");
        resources=new ResourceSession(resourceSave,(owner,_,_)=>installed.Contains(owner));
        Assert.NotNull(api.GetResources("ext")!.FindMaterial("material"));
        Assert.Null(api.GetResources("missing"));
        role=HostMultiplayerRole.Host;
        saveAvailable=false;
        Assert.Equal(HostOperationStatus.Unavailable,
            api.SubmitOperation(new("req-1",HostOperationKind.RegisterInventoryFounder,0)).Status);
        saveAvailable=true;
        canWrite=false;
        Assert.Equal(HostOperationStatus.Unavailable,
            api.SubmitOperation(new("req-2",HostOperationKind.RegisterInventoryFounder,0)).Status);
        canWrite=true;
        role=HostMultiplayerRole.Guest;
        Assert.Equal(HostOperationStatus.Unauthorized,
            api.SubmitOperation(new("req-3",HostOperationKind.RegisterInventoryFounder,0)).Status);
        role=HostMultiplayerRole.Host;
        var request=new HostOperationRequest("req-4",HostOperationKind.RegisterInventoryFounder,0);
        Assert.Equal(HostOperationStatus.Completed,api.SubmitOperation(request).Status);
        Assert.Same(request,submitted);
        Assert.Equal(HostOperationStatus.Reused,api.SubmitOperation(request).Status);
        var conflict=api.SubmitOperation(request with {Quantity=2});
        Assert.Equal(HostOperationStatus.Rejected,conflict.Status);
        Assert.Equal("host.request.conflict",conflict.ErrorCode);
        Assert.Equal(HostOperationStatus.InvalidRequest,api.SubmitOperation(null!).Status);
        Assert.True(api.GetStatus().CanWrite);
        Assert.Equal(HostMultiplayerRole.Host,api.GetStatus().Role);

        Assert.True(api.OpenEvents("save"));
        var extEvents=api.GetEvents("ext");
        var otherEvents=api.GetEvents("other");
        Assert.NotNull(extEvents);
        Assert.NotNull(otherEvents);
        Assert.Null(api.GetEvents("missing"));
        var received=new List<GeneticEvent>();
        Assert.True(extEvents!.Subscribe("sub",GeneticEventTypes.Maturity,received.Add));
        Assert.True(otherEvents!.Subscribe("throw",GeneticEventTypes.Maturity,_=>throw new InvalidOperationException()));
        var receipt=new TransactionReceipt("tx","fp",1){
            Events=new[]{new GeneticEvent("tx",0,1,GeneticEventTypes.Maturity,"plant","{}")}
        };
        Assert.True(api.PublishCommitted(receipt));
        Assert.Single(received);
        Assert.False(api.PublishCommitted(new TransactionResult(TransactionStatus.Rejected,receipt)));
        api.CloseEvents();
        Assert.Null(api.GetEvents("ext"));
        Assert.False(api.PublishCommitted(receipt));
        api.NotifySaveSessionChanged(HostSaveSessionState.Available);
        api.NotifySaveSessionChanged(HostSaveSessionState.Saving);
        Assert.Equal(new[]{HostSaveSessionState.Available,HostSaveSessionState.Saving},states);
    }

    [Fact]
    public void HostApiImplementationTypeIsPubliclyVisibleWithInternalLifecycle()
    {
        var type=typeof(StartupApi);
        Assert.True(type.IsPublic);
        Assert.True(type.IsVisible);
        Assert.True(type.IsSealed);
        Assert.True(typeof(IGeneticsHostApi).IsAssignableFrom(type));
        Assert.Empty(type.GetConstructors(System.Reflection.BindingFlags.Public|
            System.Reflection.BindingFlags.Instance));
        var constructor=Assert.Single(type.GetConstructors(System.Reflection.BindingFlags.NonPublic|
            System.Reflection.BindingFlags.Instance));
        Assert.True(constructor.IsAssembly);
        Assert.False(constructor.IsPublic);
        var lifecycleNames=new[]
        {
            "NotifyAuthorizedInventoryViewChanged","NotifySaveSessionChanged",
            "NotifyRegistrationCompleted","OpenEvents","CloseEvents","PublishCommitted",
            "Complete","Abort"
        };
        var lifecycleMethods=type.GetMethods(System.Reflection.BindingFlags.Public|
                System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance)
            .Where(method=>!method.IsSpecialName&&lifecycleNames.Contains(method.Name))
            .ToArray();
        foreach(var name in lifecycleNames)
            Assert.Contains(lifecycleMethods,method=>method.Name==name);
        Assert.All(lifecycleMethods,method=>
        {
            Assert.False(method.IsPublic,method.Name);
            Assert.True(method.IsAssembly,method.Name);
        });
    }

    [Fact]
    public void HostApiReturnsUnsupportedWhenInitializedWithoutOperationHandler()
    {
        var initialized=true;
        var api=new StartupApi(_=>true,
            isInitialized:()=>initialized,
            saveSessionAvailable:()=>true,
            canWrite:()=>true,
            role:()=>HostMultiplayerRole.SinglePlayer);
        var core=new GeneticsCore();
        api.Complete(core);
        Assert.Equal(HostOperationStatus.Unsupported,
            api.SubmitOperation(new("req",HostOperationKind.SplitInventoryMaterial,0,1,1)).Status);
        var throwing=new StartupApi(_=>true,
            isInitialized:()=>true,
            saveSessionAvailable:()=>true,
            canWrite:()=>true,
            role:()=>HostMultiplayerRole.SinglePlayer,
            submitOperation:_=>throw new InvalidOperationException("extension failure"));
        throwing.Complete(new GeneticsCore());
        var failed=throwing.SubmitOperation(new("req-fail",HostOperationKind.SplitInventoryMaterial,0,1,1));
        Assert.Equal(HostOperationStatus.Rejected,failed.Status);
        Assert.Equal("host.operation.failed",failed.ErrorCode);
    }
}
