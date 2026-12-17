using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class B03TargetedConvergenceTests
{
    private static readonly SchemaReference InvalidSchemaId=new("B03.Invalid.Schema",1);
    private const string Owner="B03.Owner";

    private sealed class FakeContentPatcherApi : ContentPatcher.IContentPatcherAPI
    {
        public Func<bool>? ReadyProvider {get;init;}
        public bool IsConditionsApiReady=>ReadyProvider?.Invoke()??false;
    }

    private static GeneticsCore InvalidFreezeCore()
    {
        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(InvalidSchemaId,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("B03.Plant",InvalidSchemaId,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        Assert.True(core.Traits.Register(new TraitRule("B03.Trait",InvalidSchemaId,"B03.Missing",
            Array.Empty<AlleleCondition>(),0,NumericValue:1)));
        return core;
    }

    [Fact]
    public void ContentPatcherReadinessProbeDoesNotCacheTemporaryUnavailability()
    {
        var ready=false;
        var apiAvailable=false;
        var throwOnRead=true;
        var probe=new ContentPatcherReadinessProbe(
            ()=>true,
            ()=>apiAvailable
                ?new FakeContentPatcherApi{ReadyProvider=()=>
                {
                    if(throwOnRead)throw new InvalidOperationException("read failed");
                    return ready;
                }}
                :null);

        var missingApi=probe.Probe();
        Assert.Equal(ContentPatcherReadiness.Unavailable,missingApi.Readiness);
        Assert.Contains("not available",missingApi.Detail,StringComparison.OrdinalIgnoreCase);

        apiAvailable=true;
        var readFailure=probe.Probe();
        Assert.Equal(ContentPatcherReadiness.Unavailable,readFailure.Readiness);
        Assert.Contains("IsConditionsApiReady",readFailure.Detail,StringComparison.Ordinal);
        Assert.Contains("read failed",readFailure.Detail,StringComparison.Ordinal);

        throwOnRead=false;
        var notReady=probe.Probe();
        Assert.Equal(ContentPatcherReadiness.NotReady,notReady.Readiness);
        Assert.Contains("false",notReady.Detail,StringComparison.Ordinal);

        ready=true;
        var readyResult=probe.Probe();
        Assert.Equal(ContentPatcherReadiness.Ready,readyResult.Readiness);
        Assert.Null(readyResult.Detail);
    }

    [Fact]
    public void ContentPatcherReadinessProbeHandlesMissingModAndProbeFailures()
    {
        var apiRequested=false;
        var missing=new ContentPatcherReadinessProbe(()=>false,()=>
        {
            apiRequested=true;
            return new FakeContentPatcherApi{ReadyProvider=()=>true};
        });
        var missingResult=missing.Probe();
        Assert.Equal(ContentPatcherReadiness.NotInstalled,missingResult.Readiness);
        Assert.Null(missingResult.Detail);
        Assert.False(apiRequested);

        var installProbeFailure=new ContentPatcherReadinessProbe(
            ()=>throw new InvalidOperationException("install probe failed"),
            ()=>null);
        var installFailureResult=installProbeFailure.Probe();
        Assert.Equal(ContentPatcherReadiness.Unavailable,installFailureResult.Readiness);
        Assert.Contains("install probe failed",installFailureResult.Detail,StringComparison.Ordinal);

        var acquisitionFailure=new ContentPatcherReadinessProbe(
            ()=>true,
            ()=>throw new InvalidOperationException("api acquisition failed"));
        var acquisitionFailureResult=acquisitionFailure.Probe();
        Assert.Equal(ContentPatcherReadiness.Unavailable,acquisitionFailureResult.Readiness);
        Assert.Contains("api acquisition failed",acquisitionFailureResult.Detail,StringComparison.Ordinal);

        var propertyFailure=new ContentPatcherReadinessProbe(
            ()=>true,
            ()=>new FakeContentPatcherApi{ReadyProvider=()=>throw new InvalidOperationException("property failed")});
        var propertyFailureResult=propertyFailure.Probe();
        Assert.Equal(ContentPatcherReadiness.Unavailable,propertyFailureResult.Readiness);
        Assert.Contains("IsConditionsApiReady",propertyFailureResult.Detail,StringComparison.Ordinal);
        Assert.Contains("property failed",propertyFailureResult.Detail,StringComparison.Ordinal);
    }

    [Fact]
    public void StartupGateWaitsForTemporaryContentPatcherUnavailabilityThenProceeds()
    {
        var gate=new HostStartupGate(maxWaitTicks:5);

        Assert.Equal(HostStartupGateDecision.Wait,gate.Evaluate(ContentPatcherReadiness.Unavailable,"API temporarily unavailable"));
        Assert.Equal(1,gate.WaitedTicks);
        Assert.Equal(HostStartupGateDecision.Wait,gate.Evaluate(ContentPatcherReadiness.NotReady,"not ready"));
        Assert.Equal(2,gate.WaitedTicks);
        Assert.Equal(HostStartupGateDecision.Proceed,gate.Evaluate(ContentPatcherReadiness.Ready));
        Assert.Equal(2,gate.WaitedTicks);
        Assert.True(gate.Completed);
        Assert.Equal(ContentPatcherReadiness.Ready,gate.LastReadiness);
        Assert.Null(gate.LastDetail);
        Assert.Equal(HostStartupGateDecision.AlreadyCompleted,gate.Evaluate(ContentPatcherReadiness.NotReady));
        Assert.Equal(2,gate.WaitedTicks);
    }

    [Fact]
    public void StartupGateTimesOutOnPersistentContentPatcherUnavailabilityWithDiagnostic()
    {
        var gate=new HostStartupGate(maxWaitTicks:2);

        Assert.Equal(HostStartupGateDecision.Wait,gate.Evaluate(ContentPatcherReadiness.Unavailable,"readiness API missing"));
        Assert.Equal(HostStartupGateDecision.TimedOut,gate.Evaluate(ContentPatcherReadiness.Unavailable,"readiness API missing"));
        Assert.Equal(2,gate.WaitedTicks);
        Assert.True(gate.Completed);
        Assert.Equal(ContentPatcherReadiness.Unavailable,gate.LastReadiness);
        Assert.Equal("readiness API missing",gate.LastDetail);
        Assert.Equal(HostStartupGateDecision.AlreadyCompleted,gate.Evaluate(ContentPatcherReadiness.Ready));
        Assert.Equal(2,gate.WaitedTicks);
    }

    [Fact]
    public void StartupGateAllowsMissingContentPatcherImmediately()
    {
        var gate=new HostStartupGate(maxWaitTicks:3);

        Assert.Equal(HostStartupGateDecision.Proceed,gate.Evaluate(ContentPatcherReadiness.NotInstalled));
        Assert.Equal(0,gate.WaitedTicks);
        Assert.True(gate.Completed);
        Assert.Equal(HostStartupGateDecision.AlreadyCompleted,gate.Evaluate(ContentPatcherReadiness.Unavailable,"late detail"));
        Assert.Equal(0,gate.WaitedTicks);
        Assert.Equal(ContentPatcherReadiness.NotInstalled,gate.LastReadiness);
    }

    [Fact]
    public void StartupCompletionSeparatesFreezeFromRuntimeReadyAndNotifiesOnce()
    {
        var api=new StartupApi(owner=>owner==Owner);
        var order=new List<string>();
        var notifications=0;
        Assert.True(api.RegisterStartup(Owner,_=>order.Add("registration-callback")));
        api.RegistrationCompleted+=()=>
        {
            notifications++;
            order.Add("completion-notification");
            Assert.True(api.GetStatus().IsInitialized);
            Assert.NotNull(api.GetQuery());
        };
        var core=new GeneticsCore();

        api.Complete(core,()=>
        {
            order.Add("runtime-initialization");
            Assert.True(core.RulesFrozen);
            Assert.False(api.GetStatus().IsInitialized);
            Assert.Null(api.GetQuery());
            Assert.Null(api.GetMappings());
            Assert.Null(api.GetEvents(Owner));
        });

        Assert.Equal(new[]{"registration-callback","runtime-initialization","completion-notification"},order);
        Assert.Equal(1,notifications);
        Assert.True(api.GetStatus().IsInitialized);
        Assert.NotNull(api.GetQuery());
        Assert.NotNull(api.GetMappings());
        Assert.Throws<InvalidOperationException>(()=>api.Complete(core));
        Assert.Equal(1,notifications);
        Assert.False(api.RegisterStartup(Owner,_=>{ }));
    }

    [Fact]
    public void StartupFreezeFailureDoesNotRunRuntimeStepOrNotify()
    {
        var api=new StartupApi(owner=>owner==Owner);
        var order=new List<string>();
        var notifications=0;
        Assert.True(api.RegisterStartup(Owner,_=>order.Add("registration-callback")));
        api.RegistrationCompleted+=()=>notifications++;
        var runtimeCalled=0;
        var core=InvalidFreezeCore();

        var error=Assert.Throws<InvalidOperationException>(()=>api.Complete(core,()=>runtimeCalled++));

        Assert.Contains("B03.Trait",error.Message,StringComparison.Ordinal);
        Assert.Equal(new[]{"registration-callback"},order);
        Assert.Equal(0,runtimeCalled);
        Assert.Equal(0,notifications);
        Assert.False(core.RulesFrozen);
        Assert.Null(api.GetQuery());
        Assert.Null(api.GetMappings());
        Assert.Null(api.GetEvents(Owner));
        Assert.False(api.GetStatus().IsInitialized);
        Assert.False(api.RegisterStartup(Owner,_=>{ }));
        Assert.Throws<InvalidOperationException>(()=>api.Complete(core));
        Assert.Equal(0,notifications);
    }

    [Fact]
    public void StartupRuntimeFailureAfterFreezeLeavesNoPublishedState()
    {
        var api=new StartupApi(owner=>owner==Owner);
        var notifications=0;
        api.RegistrationCompleted+=()=>notifications++;
        Assert.True(api.RegisterStartup(Owner,_=>{ }));
        var runtimeCalled=0;
        var core=new GeneticsCore();

        var error=Assert.Throws<InvalidOperationException>(()=>api.Complete(core,()=>
        {
            runtimeCalled++;
            Assert.True(core.RulesFrozen);
            Assert.False(api.GetStatus().IsInitialized);
            Assert.Null(api.GetQuery());
            throw new InvalidOperationException("runtime setup failed");
        }));

        Assert.Equal("runtime setup failed",error.Message);
        Assert.Equal(1,runtimeCalled);
        Assert.True(core.RulesFrozen);
        Assert.Equal(0,notifications);
        Assert.Null(api.GetQuery());
        Assert.Null(api.GetMappings());
        Assert.Null(api.GetResources(Owner));
        Assert.Null(api.GetEvents(Owner));
        Assert.False(api.GetStatus().IsInitialized);
        Assert.False(api.GetStatus().IsSaveSessionAvailable);
        Assert.Equal(HostOperationStatus.Uninitialized,
            api.SubmitOperation(new("runtime-failure",HostOperationKind.SplitInventoryMaterial,0,1,1)).Status);
        Assert.False(api.RegisterStartup(Owner,_=>{ }));
        api.Abort();
        Assert.Null(api.GetQuery());
        Assert.False(api.GetStatus().IsInitialized);
        Assert.Equal(0,notifications);
        Assert.Throws<InvalidOperationException>(()=>api.Complete(core));
    }

    [Fact]
    public void StartupCompletionIsolatesSubscriberFailuresAndNotifiesEachHandlerOnce()
    {
        var api=new StartupApi(_=>true);
        var first=0;
        var second=0;
        api.RegistrationCompleted+=()=>throw new InvalidOperationException("subscriber failure");
        api.RegistrationCompleted+=()=>first++;
        api.RegistrationCompleted+=()=>second++;

        api.Complete(new GeneticsCore());

        Assert.Equal(1,first);
        Assert.Equal(1,second);
        Assert.Throws<InvalidOperationException>(()=>api.Complete(new GeneticsCore()));
        Assert.Equal(1,first);
        Assert.Equal(1,second);
    }
}
