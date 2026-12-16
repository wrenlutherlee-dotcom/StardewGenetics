using StardewValley;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Host;

/// <summary>观察物品类型、品质及模组数据；不代表所有游戏内部状态。</summary>
internal static class SmapiItemFingerprint
{
    internal static string Compute(Item item,bool excludeMaterialBinding=false)
    {
        var data=item.modData.Pairs.Where(p=>!excludeMaterialBinding||p.Key!=SmapiMaterialBinding.Key)
            .OrderBy(p=>p.Key,StringComparer.Ordinal)
            .Select(p=>new[]{p.Key,p.Value}).ToArray();
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new {
            item.QualifiedItemId,
            Quality=item is StardewValley.Object obj?obj.Quality:0,
            Color=item is StardewValley.Objects.ColoredObject colored?colored.color.Value.PackedValue:(uint?)null,
            Data=data
        });
        return Convert.ToHexString(SHA256.HashData(bytes));
    }
}
