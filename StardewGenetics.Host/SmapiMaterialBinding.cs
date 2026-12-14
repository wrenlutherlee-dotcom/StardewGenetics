using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>只读物品绑定解析；真实写入须经后续库存事务协调器。</summary>
internal static class SmapiMaterialBinding
{
    internal const string Key="StardewGenetics.Host/material";
    internal static MaterialBindingResult Resolve(Item item,string saveId,
        Func<string,TrackedMaterial?> find,string? speciesId=null,GeneticMaterialKind? kind=null)
    {
        var raw=item.modData.TryGetValue(Key,out var value)?value:null;
        return MaterialBindingCodec.Resolve(raw,saveId,item.Stack,find,speciesId,kind);
    }
}
