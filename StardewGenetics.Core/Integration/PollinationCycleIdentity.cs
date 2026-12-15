using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

/// <summary>自然授粉的稳定业务身份，不受日期、供粉候选及随机结果影响。</summary>
public static class PollinationCycleIdentity
{
    /// <summary>为指定植株成熟周期生成唯一的自然授粉事务标识。</summary>
    public static string Create(string materialId,long cycle)
    {
        if(string.IsNullOrWhiteSpace(materialId))
            throw new ArgumentException("Plant material identity is required.",nameof(materialId));
        if(cycle<0)
            throw new ArgumentOutOfRangeException(nameof(cycle));
        return "core.pollination:"+Convert.ToHexString(
            SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {materialId,cycle})));
    }
}
