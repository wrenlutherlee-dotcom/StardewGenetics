using StardewGenetics.Core.Api;

namespace StardewGenetics.Host;

/// <summary>开发阶段启动 API；尚不开放存档级操作。</summary>
public interface IGeneticsHostApi
{
    string ApiVersion {get;}
    bool RegisterStartup(string ownerId,Action<IGeneticsRegistry> register);
    IGeneticsQuery? GetQuery();
}
