using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Host;

/// <summary>把原版作物数据、地点季节与精确播种/生长上下文映射到统一抗逆规则。</summary>
internal static class SmapiCropEnvironment
{
    internal static HostCropSeason? ToHost(Season season)=>season switch
    {
        Season.Spring=>HostCropSeason.Spring,
        Season.Summer=>HostCropSeason.Summer,
        Season.Fall=>HostCropSeason.Fall,
        Season.Winter=>HostCropSeason.Winter,
        _=>null
    };

    internal static IReadOnlyList<HostCropSeason> ToHost(IEnumerable<Season>? seasons)
    {
        if(seasons==null)return Array.Empty<HostCropSeason>();
        return seasons.Select(ToHost).Where(season=>season.HasValue)
            .Select(season=>season!.Value).Distinct().OrderBy(season=>(int)season).ToArray();
    }

    /// <summary>是否处于需要扩展季节才可播种的原版位置；原版限季环境与不限季节环境保持原规则。</summary>
    internal static bool RequiresSeasonExtension(GameLocation location,string seedId,bool pot)
    {
        if(location==null||pot&&!location.IsOutdoors||location.SeedsIgnoreSeasonsHere())return false;
        if(!Crop.TryGetData(seedId,out var data)||data?.Seasons==null||data.Seasons.Count==0)return false;
        var target=ToHost(location.GetSeason());
        if(target==null)return false;
        return !data.Seasons.Any(season=>ToHost(season)==target);
    }

    /// <summary>原版季节检查已确定目标不在种子适宜季节时，按已注册规则判断是否允许播种。</summary>
    internal static bool CanExtendPlanting(GeneticsCore? core,GeneticRecord? record,GameLocation location,
        string seedId,bool pot,IReadOnlyList<HostCropEnvironmentPolicyDefinition> policies)
    {
        if(location==null||!RequiresSeasonExtension(location,seedId,pot))return true;
        if(record?.Material==null||record.Material.Kind!=GeneticMaterialKind.Individual||
            !Crop.TryGetData(seedId,out var data)||data?.Seasons==null)return false;
        var native=ToHost(data.Seasons);
        var target=ToHost(location.GetSeason());
        if(target==null||native.Count==0)return false;
        var readings=HostCropEnvironment.ReadValues(core?.Phenotypes,record,policies);
        return readings.Count>0&&HostCropEnvironment.AllowsSeason(readings,native,target.Value,
            forPlanting:true,ignoreSeasons:false);
    }

    /// <summary>原版 Crop.IsInSeason 返回 false 后，以已绑定个体表型和正式规则判断生长/存活季节扩展。</summary>
    internal static bool AllowsGrowth(GeneticsCore? core,GeneticRecord? record,Crop crop,GameLocation location,
        IReadOnlyList<HostCropEnvironmentPolicyDefinition> policies)
    {
        if(crop==null||location==null||location.SeedsIgnoreSeasonsHere()||
            record?.Material==null||record.Material.Kind!=GeneticMaterialKind.Individual)return false;
        var data=crop.GetData();
        if(data?.Seasons==null||data.Seasons.Count==0)return false;
        var native=ToHost(data.Seasons);
        var target=ToHost(location.GetSeason());
        if(target==null||native.Count==0)return false;
        var readings=HostCropEnvironment.ReadValues(core?.Phenotypes,record,policies);
        return readings.Count>0&&HostCropEnvironment.AllowsSeason(readings,native,target.Value,
            forPlanting:false,ignoreSeasons:false);
    }
}
