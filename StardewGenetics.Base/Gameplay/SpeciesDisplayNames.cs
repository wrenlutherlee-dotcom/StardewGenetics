using StardewGenetics.Core.Api;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Base;

/// <summary>
/// 自动注册的第三方作物没有静态翻译键时，按其冻结目录中的显式 stardew 物品映射，
/// 从当前游戏物品本地化显示名派生物种显示名；不按名称推断物种，也不写入任何状态。
/// </summary>
internal static class SpeciesDisplayNames
{
    private static readonly string[] PreferredRoles=
    {
        MaterialRoles.Harvest,MaterialRoles.Item,MaterialRoles.Seed,"seedling",MaterialRoles.Plant,
        MaterialRoles.Vegetative,MaterialRoles.Spore
    };

    /// <summary>解析某物种的显示名后备；只接受目录显式映射且游戏提供非空显示名的物品。</summary>
    internal static string? Resolve(GeneticsCatalog? catalog,string? speciesId,
        Func<string,string?>? objectDisplayName)
    {
        if(catalog==null||string.IsNullOrWhiteSpace(speciesId)||objectDisplayName==null)return null;
        var bindings=catalog.Bindings;
        if(bindings==null)return null;
        foreach(var role in PreferredRoles)
        {
            foreach(var binding in bindings)
            {
                if(binding==null||!string.Equals(binding.AdapterId,"stardew",StringComparison.Ordinal)||
                    !string.Equals(binding.SpeciesId,speciesId,StringComparison.Ordinal)||
                    !string.Equals(binding.Role,role,StringComparison.Ordinal))continue;
                string? objectId=ObjectId(binding.ObjectId);
                if(objectId==null)continue;
                try
                {
                    var displayName=objectDisplayName("(O)"+objectId);
                    if(!string.IsNullOrWhiteSpace(displayName))return displayName.Trim();
                }
                catch(Exception){}
            }
        }
        return null;
    }

    private static string? ObjectId(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value!=value.Trim())return null;
        if(value.StartsWith("(O)",StringComparison.Ordinal))value=value[3..];
        else if(value.StartsWith("(",StringComparison.Ordinal))return null;
        return value.Length==0?null:value;
    }
}
