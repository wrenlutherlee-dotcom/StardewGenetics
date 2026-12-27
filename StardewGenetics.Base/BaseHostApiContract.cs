using StardewGenetics.Core.Api;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>Base 获取并校验 Host 公共 API 时的失败类别。</summary>
internal enum BaseHostApiFailure
{
    None,
    MissingApi,
    IncompatibleVersion,
    IncompatibleCapabilities,
    StatusUnavailable
}

/// <summary>Host 公共 API 兼容性检查结果。</summary>
internal sealed record BaseHostApiCheck(BaseHostApiFailure Failure,string Message,HostApiStatus? Status)
{
    /// <summary>是否满足 Base 运行基础的 API 契约。</summary>
    public bool Success=>Failure==BaseHostApiFailure.None&&Status!=null;
}

/// <summary>Base 运行基础依赖的 Host 公共 API 契约与生命周期判定。</summary>
internal static class BaseHostApiContract
{
    /// <summary>Base 必需依赖的 Host 模组唯一标识。</summary>
    internal const string HostModId="StardewGenetics.Host";

    /// <summary>Base 运行基础需要的 Host API 能力位。</summary>
    internal const HostApiCapabilities RequiredCapabilities=
        HostApiCapabilities.Query|HostApiCapabilities.Definitions|
        HostApiCapabilities.StartupRegistration|HostApiCapabilities.AuthorizedInventoryView|
        HostApiCapabilities.EventSubscription|HostApiCapabilities.SaveStatus|
        HostApiCapabilities.HostOperations|HostApiCapabilities.Resources|
        HostApiCapabilities.EntityInspection|HostApiCapabilities.GeneBank|HostApiCapabilities.Breeding|
        HostApiCapabilities.GameplayPolicies|HostApiCapabilities.Engineering|
        HostApiCapabilities.EngineeringCarrierProjection|HostApiCapabilities.EngineeringPhenotypePrediction|
        HostApiCapabilities.FounderSources|HostApiCapabilities.MarketPricing|HostApiCapabilities.HarvestTraits|
        HostApiCapabilities.MaterialEligibility|HostApiCapabilities.SeedPricing|HostApiCapabilities.Commissions|
        HostApiCapabilities.GameteEngineering|HostApiCapabilities.CropEnvironment;

    /// <summary>校验 Host 公共 API 是否可用且与当前公共契约兼容。</summary>
    internal static BaseHostApiCheck Evaluate(IGeneticsHostApi? api)
    {
        if(api==null)
            return new(BaseHostApiFailure.MissingApi,
                $"Host API '{HostModId}' is unavailable. Install and enable the Host mod.",null);
        string? version;
        try
        {
            version=api.ApiVersion;
        }
        catch(Exception ex)
        {
            return new(BaseHostApiFailure.StatusUnavailable,
                $"Reading Host API version failed: {ex.GetType().Name}: {ex.Message}",null);
        }
        if(!string.Equals(version,GeneticsApiVersion.Current,StringComparison.Ordinal))
            return new(BaseHostApiFailure.IncompatibleVersion,
                $"Host API version '{version??"<null>"}' does not match expected '{GeneticsApiVersion.Current}'.",null);
        HostApiStatus? status;
        try
        {
            status=api.GetStatus();
        }
        catch(Exception ex)
        {
            return new(BaseHostApiFailure.StatusUnavailable,
                $"Reading Host API status failed: {ex.GetType().Name}: {ex.Message}",null);
        }
        if(status==null)
            return new(BaseHostApiFailure.StatusUnavailable,"Host API returned no status snapshot.",null);
        if(!string.Equals(status.ApiVersion,GeneticsApiVersion.Current,StringComparison.Ordinal))
            return new(BaseHostApiFailure.IncompatibleVersion,
                $"Host status API version '{status.ApiVersion}' does not match expected '{GeneticsApiVersion.Current}'.",status);
        var missing=RequiredCapabilities&~status.Capabilities;
        if(missing!=HostApiCapabilities.None)
            return new(BaseHostApiFailure.IncompatibleCapabilities,
                $"Host API is missing required capabilities: {missing}.",status);
        return new(BaseHostApiFailure.None,"Host API contract is compatible.",status);
    }

    /// <summary>判定 Host 是否已进入可提供当前存档领域能力的生命周期状态。</summary>
    internal static bool IsSaveSessionReady(HostApiStatus status)=>
        status.IsInitialized&&status.IsSaveSessionAvailable;
}
