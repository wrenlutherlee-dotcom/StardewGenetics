using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Operations;

/// <summary>宿主稳定秘密派生请求级随机源。相同输入在相同运行时版本下重试得到相同随机序列。</summary>
public sealed class CalculationRandom
{
    private readonly byte[] key;
    public CalculationRandom(byte[] secret)
    {
        if(secret==null||secret.Length<32)throw new ArgumentException("At least 32 secret bytes required.",nameof(secret));
        key=secret.ToArray();
    }
    public Random Create(string saveId,string domain,string id,string fingerprint)
    {
        if(new[]{saveId,domain,id,fingerprint}.Any(string.IsNullOrWhiteSpace))throw new ArgumentException("Invalid random identity.");
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new[]{"sg-calculation-random-v1",saveId,domain,id,fingerprint});
        using var hmac=new HMACSHA256(key);
        var hash=hmac.ComputeHash(bytes);
        return new Random(BinaryPrimitives.ReadInt32LittleEndian(hash)&int.MaxValue);
    }
}
