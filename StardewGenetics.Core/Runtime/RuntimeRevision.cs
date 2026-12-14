using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Runtime;

public sealed record RuntimeComponent(string Id,string Version,string Fingerprint);

/// <summary>宿主声明运行时组件版本；必须包含代码、配置、执行器及适配器的有效规则。</summary>
public static class RuntimeRevision
{
    public static string Compute(string contentRevision,IEnumerable<RuntimeComponent> components)
    {
        if(string.IsNullOrWhiteSpace(contentRevision))throw new ArgumentException("Content revision required.");
        var items=components.ToArray();
        if(items.Length==0 || items.Any(c=>c==null || string.IsNullOrWhiteSpace(c.Id) ||
            string.IsNullOrWhiteSpace(c.Version)||string.IsNullOrWhiteSpace(c.Fingerprint)) ||
            items.Select(c=>c.Id).Distinct(StringComparer.Ordinal).Count()!=items.Length)
            throw new ArgumentException("Invalid runtime components.");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new {
            Content=contentRevision,Components=items.OrderBy(c=>c.Id,StringComparer.Ordinal).ToArray()
        });
        return "sg-runtime-v1:"+Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    }
}
