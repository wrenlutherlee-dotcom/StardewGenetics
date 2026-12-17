using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Integration;

/// <summary>繁殖材料角色与遗传材料类型分离；角色不决定生殖方式。</summary>
public static class MaterialRoles
{
    public const string Item="item";
    public const string Seed="seed";
    public const string Plant="plant";
    public const string Harvest="harvest";
    public const string Gamete="gamete";
    public const string Spore="spore";
    public const string Vegetative="vegetative";

    /// <summary>内置材料角色稳定标识集合；扩展映射可声明自有角色字符串。</summary>
    public static IReadOnlyList<string> All {get;}=Array.AsReadOnly(new[]{
        Item,Seed,Plant,Harvest,Gamete,Spore,Vegetative
    });

    /// <summary>返回角色所要求的材料类型；孢子及通用物品不预设类型。</summary>
    public static GeneticMaterialKind? ExpectedKind(string role)=>role switch
    {
        Seed or Plant or Harvest or Vegetative=>GeneticMaterialKind.Individual,
        Gamete=>GeneticMaterialKind.Gamete,
        _=>null
    };
}
