using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Host;

/// <summary>使用安装级秘密为存档内材料和事务派生不可预测且可重试的稳定身份。</summary>
internal static class HostStableIdentity
{
    internal static string Derive(byte[] secret,string domain,params string[] parts)
    {
        if(secret==null||secret.Length<32||string.IsNullOrWhiteSpace(domain)||
            parts==null||parts.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Invalid stable identity input.");
        var payload=JsonSerializer.SerializeToUtf8Bytes(new object[]{"stardew-genetics-host-id-v1",domain,parts});
        using var hmac=new HMACSHA256(secret);
        return "host."+domain+"."+Convert.ToHexString(hmac.ComputeHash(payload));
    }

    internal static string Fingerprint(params string[] parts)
    {
        if(parts==null||parts.Any(string.IsNullOrWhiteSpace))
            throw new ArgumentException("Invalid fingerprint input.");
        return Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(parts)));
    }
}
