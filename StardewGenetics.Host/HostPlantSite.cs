using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>统一解析已加载地图中的普通耕地与花盆作物位置，不创建或修复实体。</summary>
internal readonly record struct HostPlant(
    GameLocation Location,Vector2 Tile,HoeDirt Dirt,Crop Crop,bool IsPot);

internal static class HostPlantSite
{
    internal static IEnumerable<GameLocation> LoadedLocations()
    {
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        foreach(var location in Game1.locations)
            if(location!=null&&seen.Add(location))yield return location;
        var current=Game1.currentLocation;
        if(current!=null&&seen.Add(current))yield return current;
    }

    internal static GameLocation? FindUniqueLoaded(string locationName)
    {
        if(string.IsNullOrWhiteSpace(locationName))return null;
        var matches=LoadedLocations().Where(location=>location.NameOrUniqueName==locationName).ToArray();
        return matches.Length==1?matches[0]:null;
    }

    internal static bool IsLoaded(GameLocation? location)
    {
        if(location==null)return false;
        if(ReferenceEquals(Game1.currentLocation,location))return true;
        foreach(var candidate in Game1.locations)
            if(ReferenceEquals(candidate,location))return true;
        return false;
    }

    internal static GameLocation? FindLocation(HoeDirt? dirt)
    {
        if(dirt==null)return null;
        if(dirt.Location!=null&&IsLoaded(dirt.Location)&&
            Matches(dirt.Location,dirt.Tile,dirt,IsPotDirt(dirt.Location,dirt.Tile,dirt)))
            return dirt.Location;
        foreach(var location in LoadedLocations())
        {
            if(location.Objects==null)continue;
            foreach(var pair in location.Objects.Pairs)
                if(pair.Value is IndoorPot pot&&ReferenceEquals(pot.hoeDirt?.Value,dirt))
                    return location;
        }
        return null;
    }

    internal static IEnumerable<HostPlant> Enumerate(GameLocation? location)
    {
        if(location==null)yield break;
        if(location.terrainFeatures!=null)
            foreach(var pair in location.terrainFeatures.Pairs)
                if(pair.Value is HoeDirt dirt&&dirt.crop is Crop crop)
                    yield return new(location,pair.Key,dirt,crop,false);
        if(location.Objects!=null)
            foreach(var pair in location.Objects.Pairs)
                if(pair.Value is IndoorPot pot&&pot.hoeDirt?.Value is HoeDirt dirt&&dirt.crop is Crop crop)
                    yield return new(location,pair.Key,dirt,crop,true);
    }

    /// <summary>
    /// 仅识别有明确普通种子索引的作物（排除野种/采集作物等无 netSeedIndex 的实体），
    /// 避免把非遗传作物当作已管理植株扫描，也避免对空种子索引解引用。
    /// </summary>
    internal static bool TryGetRegularSeedId(Crop? crop,out string seedId)
    {
        seedId=string.Empty;
        if(crop==null||crop.forageCrop.Value||!string.IsNullOrWhiteSpace(crop.whichForageCrop.Value))
            return false;
        string? raw=crop.netSeedIndex.Value;
        if(string.IsNullOrWhiteSpace(raw)||raw=="0")return false;
        seedId=raw;
        return true;
    }

    internal static IEnumerable<HostPlant> EnumerateAllLoaded()
    {
        foreach(var location in LoadedLocations())
            foreach(var plant in Enumerate(location))
                yield return plant;
    }

    internal static bool TryGetDirt(GameLocation? location,int tileX,int tileY,bool pot,
        out HoeDirt? dirt)
    {
        dirt=null;
        if(location==null||tileX<0||tileY<0)return false;
        var tile=new Vector2(tileX,tileY);
        if(pot)
        {
            if(location.Objects.TryGetValue(tile,out var value)&&value is IndoorPot indoor&&
                indoor.hoeDirt?.Value is HoeDirt potDirt)
            {
                dirt=potDirt;
                return true;
            }
            return false;
        }
        if(location.terrainFeatures.TryGetValue(tile,out var feature)&&feature is HoeDirt field)
        {
            dirt=field;
            return true;
        }
        return false;
    }

    internal static bool TryGetCrop(GameLocation? location,int tileX,int tileY,bool pot,
        out HoeDirt? dirt,out Crop? crop)
    {
        crop=null;
        if(!TryGetDirt(location,tileX,tileY,pot,out dirt)||dirt==null)return false;
        crop=dirt.crop;
        return crop!=null;
    }

    internal static bool Matches(GameLocation? location,Vector2 tile,HoeDirt? dirt,bool pot)
    {
        if(location==null||dirt==null||!IsLoaded(location)||
            tile.X<0||tile.Y<0||tile.X!=(int)tile.X||tile.Y!=(int)tile.Y)return false;
        if(pot)
            return location.Objects.TryGetValue(tile,out var value)&&value is IndoorPot indoor&&
                ReferenceEquals(indoor.hoeDirt?.Value,dirt);
        return location.terrainFeatures.TryGetValue(tile,out var feature)&&
            ReferenceEquals(feature,dirt);
    }

    internal static bool IsPotDirt(GameLocation? location,Vector2 tile,HoeDirt dirt)
    {
        if(dirt.Pot!=null)return true;
        return location!=null&&tile.X==(int)tile.X&&tile.Y==(int)tile.Y&&
            location.Objects.TryGetValue(tile,out var value)&&value is IndoorPot indoor&&
            ReferenceEquals(indoor.hoeDirt?.Value,dirt);
    }

    internal static InventoryAddress Address(GameLocation location,Vector2 tile,HoeDirt dirt)
        =>IsPotDirt(location,tile,dirt)
            ?HostPlantSlotAddress.CreatePot(location.NameOrUniqueName,(int)tile.X,(int)tile.Y)
            :HostPlantSlotAddress.Create(location.NameOrUniqueName,(int)tile.X,(int)tile.Y);

    internal static bool TryResolveAddress(InventoryAddress? address,out GameLocation? location,
        out Vector2 tile,out HoeDirt? dirt,out bool pot)
    {
        location=null;tile=default;dirt=null;pot=false;
        if(!HostPlantSlotAddress.TryParse(address,out var name,out int x,out int y,out pot))
            return false;
        var found=FindUniqueLoaded(name);
        if(found==null||!TryGetDirt(found,x,y,pot,out var resolved)||resolved==null)return false;
        location=found;tile=new Vector2(x,y);dirt=resolved;
        return true;
    }
}
