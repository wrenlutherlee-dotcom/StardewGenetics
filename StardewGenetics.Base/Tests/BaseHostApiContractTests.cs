using StardewGenetics.Core.Api;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class BaseHostApiContractTests
{
    private sealed class StubHostApi : IGeneticsHostApi
    {
        public Func<string>? VersionProvider {get;init;}
        public Func<HostApiStatus>? StatusProvider {get;init;}
        public string ApiVersion=>VersionProvider?.Invoke()??GeneticsApiVersion.Current;
        public HostApiStatus GetStatus()=>StatusProvider?.Invoke()??
            new(ApiVersion,BaseHostApiContract.RequiredCapabilities,false,false,false,HostMultiplayerRole.Unknown,false);
        public bool RegisterStartup(string ownerId,Action<IGeneticsRegistry> register)=>false;
        public IGeneticsQuery? GetQuery()=>null;
        public IGeneticsResources? GetResources(string ownerId)=>null;
        public IReadOnlyList<SpeciesBinding>? GetMappings()=>null;
        public IGeneticsEvents? GetEvents(string ownerId)=>null;
        public HostOperationResult SubmitOperation(HostOperationRequest request)=>new(HostOperationStatus.Unsupported);
        public HostAuthorizedInventoryView? GetAuthorizedInventoryView()=>null;
        public bool RequestAuthorizedInventoryViewRefresh()=>false;
        public event Action? AuthorizedInventoryViewChanged {add{} remove{}}
        public event Action? RegistrationCompleted {add{} remove{}}
        public event Action<HostSaveSessionState>? SaveSessionChanged {add{} remove{}}
    }

    public static TheoryData<HostApiCapabilities> RequiredCapabilityBits=>new()
    {
        HostApiCapabilities.Query,
        HostApiCapabilities.Definitions,
        HostApiCapabilities.StartupRegistration,
        HostApiCapabilities.AuthorizedInventoryView,
        HostApiCapabilities.EventSubscription,
        HostApiCapabilities.SaveStatus,
        HostApiCapabilities.HostOperations,
        HostApiCapabilities.Resources,
        HostApiCapabilities.EntityInspection,
        HostApiCapabilities.GeneBank,
        HostApiCapabilities.Breeding,
        HostApiCapabilities.GameplayPolicies,
        HostApiCapabilities.Engineering,
        HostApiCapabilities.EngineeringCarrierProjection,
        HostApiCapabilities.EngineeringPhenotypePrediction,
        HostApiCapabilities.FounderSources,
        HostApiCapabilities.MarketPricing,
        HostApiCapabilities.HarvestTraits,
        HostApiCapabilities.MaterialEligibility,
        HostApiCapabilities.SeedPricing,
        HostApiCapabilities.GameteEngineering,
        HostApiCapabilities.CropEnvironment
    };

    [Fact]
    public void EvaluateAcceptsRealHostStartupApiContract()
    {
        var installed=new HashSet<string>{"StardewGenetics.Base"};
        var initialized=false;
        var saveAvailable=false;
        var api=new StartupApi(id=>installed.Contains(id),
            isInitialized:()=>initialized,saveSessionAvailable:()=>saveAvailable,
            canWrite:()=>true,role:()=>HostMultiplayerRole.SinglePlayer);

        var check=BaseHostApiContract.Evaluate(api);

        Assert.True(check.Success);
        Assert.Equal(BaseHostApiFailure.None,check.Failure);
        var status=Assert.IsType<HostApiStatus>(check.Status);
        Assert.Equal(GeneticsApiVersion.Current,status.ApiVersion);
        Assert.Equal(BaseHostApiContract.RequiredCapabilities,
            status.Capabilities&BaseHostApiContract.RequiredCapabilities);
        Assert.False(status.IsInitialized);
        Assert.False(status.IsSaveSessionAvailable);
        Assert.False(BaseHostApiContract.IsSaveSessionReady(status));

        initialized=true;
        saveAvailable=true;
        var ready=Assert.IsType<HostApiStatus>(BaseHostApiContract.Evaluate(api).Status);
        Assert.True(ready.IsInitialized);
        Assert.True(ready.IsSaveSessionAvailable);
        Assert.True(BaseHostApiContract.IsSaveSessionReady(ready));
    }

    [Fact]
    public void EngineeringCapabilityIsAdditiveAndRemoteWritesRemainDisabled()
    {
        var installed=new HashSet<string>{"StardewGenetics.Base"};
        var api=new StartupApi(id=>installed.Contains(id),isInitialized:()=>true,
            saveSessionAvailable:()=>true,canWrite:()=>true,role:()=>HostMultiplayerRole.SinglePlayer);
        var status=api.GetStatus();
        Assert.True(status.Capabilities.HasFlag(HostApiCapabilities.Engineering));
        Assert.True(status.Capabilities.HasFlag(HostApiCapabilities.EngineeringCarrierProjection));
        Assert.True(status.Capabilities.HasFlag(HostApiCapabilities.EngineeringPhenotypePrediction));
        Assert.True(status.Capabilities.HasFlag(HostApiCapabilities.MarketPricing));
        Assert.True(status.Capabilities.HasFlag(HostApiCapabilities.HarvestTraits));
        Assert.True(status.Capabilities.HasFlag(HostApiCapabilities.MaterialEligibility));
        Assert.True(BaseHostApiContract.RequiredCapabilities.HasFlag(HostApiCapabilities.MaterialEligibility));
        Assert.False(status.RemoteWritesEnabled);
        Assert.Equal(BaseHostApiContract.RequiredCapabilities,
            status.Capabilities&BaseHostApiContract.RequiredCapabilities);
        var request=new HostEngineeringRequest("base-min-request",HostEngineeringOperation.Extraction,0,
            new("player","0"),MaterialRoles.Harvest,"Growth",0,"Demo.Carrier");
        Assert.Equal(HostEngineeringPreviewStatus.Unavailable,
            api.PreviewEngineering("StardewGenetics.Base",request).Status);
        Assert.Equal(HostOperationStatus.Unsupported,
            api.ExecuteEngineering("StardewGenetics.Base",request).Status);
    }

    [Fact]
    public void EvaluateRejectsMissingHostApi()
    {
        var check=BaseHostApiContract.Evaluate(null);

        Assert.False(check.Success);
        Assert.Equal(BaseHostApiFailure.MissingApi,check.Failure);
        Assert.Contains("StardewGenetics.Host",check.Message,StringComparison.Ordinal);
        Assert.Null(check.Status);
    }

    [Fact]
    public void EvaluateRejectsDeclaredVersionMismatch()
    {
        var api=new StubHostApi
        {
            VersionProvider=()=>"0.1.0-alpha",
            StatusProvider=()=>new("0.1.0-alpha",BaseHostApiContract.RequiredCapabilities,
                false,false,false,HostMultiplayerRole.Unknown,false)
        };

        var check=BaseHostApiContract.Evaluate(api);

        Assert.False(check.Success);
        Assert.Equal(BaseHostApiFailure.IncompatibleVersion,check.Failure);
        Assert.Contains("0.1.0-alpha",check.Message,StringComparison.Ordinal);
        Assert.Contains(GeneticsApiVersion.Current,check.Message,StringComparison.Ordinal);
        Assert.Null(check.Status);
    }

    [Fact]
    public void EvaluateRejectsStatusVersionMismatch()
    {
        var api=new StubHostApi
        {
            StatusProvider=()=>new("9.9.9",
                BaseHostApiContract.RequiredCapabilities,false,false,false,HostMultiplayerRole.Unknown,false)
        };

        var check=BaseHostApiContract.Evaluate(api);

        Assert.False(check.Success);
        Assert.Equal(BaseHostApiFailure.IncompatibleVersion,check.Failure);
        Assert.Contains("9.9.9",check.Message,StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(RequiredCapabilityBits))]
    public void EvaluateRejectsMissingRequiredCapability(HostApiCapabilities missing)
    {
        var capabilities=BaseHostApiContract.RequiredCapabilities&~missing;
        var api=new StubHostApi
        {
            StatusProvider=()=>new(GeneticsApiVersion.Current,capabilities,
                false,false,false,HostMultiplayerRole.Unknown,false)
        };

        var check=BaseHostApiContract.Evaluate(api);

        Assert.False(check.Success);
        Assert.Equal(BaseHostApiFailure.IncompatibleCapabilities,check.Failure);
        Assert.Contains(missing.ToString(),check.Message,StringComparison.Ordinal);
        Assert.NotNull(check.Status);
    }

    [Fact]
    public void EvaluateReportsVersionReadFailure()
    {
        var api=new StubHostApi
        {
            VersionProvider=()=>throw new InvalidOperationException("version unavailable")
        };

        var check=BaseHostApiContract.Evaluate(api);

        Assert.False(check.Success);
        Assert.Equal(BaseHostApiFailure.StatusUnavailable,check.Failure);
        Assert.Contains("version unavailable",check.Message,StringComparison.Ordinal);
    }

    [Fact]
    public void EvaluateReportsStatusReadFailure()
    {
        var api=new StubHostApi
        {
            StatusProvider=()=>throw new InvalidOperationException("status unavailable")
        };

        var check=BaseHostApiContract.Evaluate(api);

        Assert.False(check.Success);
        Assert.Equal(BaseHostApiFailure.StatusUnavailable,check.Failure);
        Assert.Contains("status unavailable",check.Message,StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false,false,false)]
    [InlineData(false,true,false)]
    [InlineData(true,false,false)]
    [InlineData(true,true,true)]
    public void SaveSessionReadinessRequiresInitializedHostAndAvailableSave(bool initialized,bool saveAvailable,bool expected)
    {
        var status=new HostApiStatus(GeneticsApiVersion.Current,
            BaseHostApiContract.RequiredCapabilities,initialized,saveAvailable,false,
            HostMultiplayerRole.SinglePlayer,false);

        Assert.Equal(expected,BaseHostApiContract.IsSaveSessionReady(status));
    }
}
