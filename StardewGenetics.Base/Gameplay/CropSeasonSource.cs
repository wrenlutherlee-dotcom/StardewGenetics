using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>
/// 运行时原版适宜季节解析入口：由 Base 从最终 Data/Crops 与冻结目录映射读取，供 Host 规则展示；
/// 纯逻辑展示测试可显式传入季节，不依赖游戏对象或静态配置。
/// </summary>
internal static class CropSeasonSource
{
    private static Func<string,IReadOnlyList<HostCropSeason>?>? resolver;

    internal static void Configure(Func<string,IReadOnlyList<HostCropSeason>?>? value)=>resolver=value;

    internal static IReadOnlyList<HostCropSeason>? Resolve(string? speciesId)
    {
        if(string.IsNullOrWhiteSpace(speciesId)||resolver==null)return null;
        try
        {
            var seasons=resolver(speciesId!);
            if(seasons==null||seasons.Count==0)return null;
            return seasons.Where(season=>Enum.IsDefined(typeof(HostCropSeason),season))
                .Distinct().OrderBy(season=>(int)season).ToArray();
        }
        catch(Exception)
        {
            return null;
        }
    }
}
