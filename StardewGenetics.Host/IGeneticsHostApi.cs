using StardewGenetics.Core.Api;

namespace StardewGenetics.Host;

/// <summary>客机授权背包视图中的只读材料投影；只含所属玩家材料身份、数量与指纹，不含基因组或完整核心状态。</summary>
public sealed record HostAuthorizedMaterial(int Index,string MaterialId,int Quantity,string Fingerprint);

/// <summary>客机当前授权背包视图的只读快照；Core/物理/视图修订彼此独立。</summary>
public sealed record HostAuthorizedInventoryView(long CoreRevision,long PhysicalRevision,long ViewRevision,
    IReadOnlyList<HostAuthorizedMaterial> Materials);

/// <summary>开发阶段启动 API；只读授权视图不授予任何写入权限。</summary>
public interface IGeneticsHostApi
{
    string ApiVersion {get;}
    bool RegisterStartup(string ownerId,Action<IGeneticsRegistry> register);
    IGeneticsQuery? GetQuery();
    /// <summary>取得当前仍有效的客机只读授权视图；未初始化、过期或无效时返回 null。</summary>
    HostAuthorizedInventoryView? GetAuthorizedInventoryView();
    /// <summary>请求一次有界只读视图刷新；不触发任何遗传写入或事务授权。</summary>
    bool RequestAuthorizedInventoryViewRefresh();
    /// <summary>授权视图变化、清空或过期时触发的最小通知。</summary>
    event Action? AuthorizedInventoryViewChanged;
}
