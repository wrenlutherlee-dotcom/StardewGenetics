using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>
/// 对已存在的 HoeDirt / 花盆空槽和种子身份执行只读预检；不消耗种子、不创建 Crop、不写入遗传绑定。
/// </summary>
internal sealed record SmapiPlantingSlotProof(
    HostPlantingSlotEvidence Evidence,
    Farmer Player,
    GameLocation Location,
    Vector2 Tile,
    HoeDirt Dirt,
    StardewValley.Object Seed,
    InventoryAddress SeedAddress)
{
    internal bool IsPot {get;init;}
    /// <summary>仅在 Host 已验证目标季节与表型满足播种阈值时为 true；默认关闭。</summary>
    internal bool AllowSeasonExtension {get;init;}
}

internal static class SmapiPlantingSlotPreparation
{
    internal static SmapiPlantingSlotProof? Observe(Farmer player,GameLocation location,
        int tileX,int tileY,InventoryAddress seedAddress,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,bool pot=false)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !HostPlantSite.IsLoaded(location)||!ReferenceEquals(location,Game1.currentLocation)||
            tileX<0||tileY<0||
            !TryGetPlayerSeed(player,seedAddress,out var seed)||
            seed.Category!=-74)return null;

        var seedMapping=bindings.Find("stardew",seed.QualifiedItemId,MaterialRoles.Seed);
        var plantObjectId=seed.ItemId;
        var plantMapping=bindings.Find("stardew",plantObjectId,MaterialRoles.Plant);
        if(seedMapping==null||plantMapping==null||
            seedMapping.CarrierDefinitionId!=null||plantMapping.CarrierDefinitionId!=null||
            seedMapping.SpeciesId!=plantMapping.SpeciesId)return null;

        var material=SmapiMaterialBinding.Resolve(seed,saveId,find,seedMapping.SpeciesId,
            GeneticMaterialKind.Individual);
        if(material.Status!=MaterialBindingStatus.Resolved||
            material.Material?.State!="core.active")return null;

        var tile=new Vector2(tileX,tileY);
        if(!HostPlantSite.TryGetDirt(location,tileX,tileY,pot,out var dirt)||dirt==null||
            (!pot&&!ReferenceEquals(dirt.Location,location))||dirt.crop!=null)return null;

        var evidence=Capture(location,tileX,tileY,seed,dirt,seedMapping.SpeciesId,pot);
        return HostPlantingSlotGuard.IsValid(evidence)
            ?new(evidence,player,location,tile,dirt,seed,seedAddress){IsPot=pot}:null;
    }

    /// <summary>在实体写入前再次验证地图、土壤、种子引用及完整关键指纹。</summary>
    internal static bool Revalidate(SmapiPlantingSlotProof proof,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(proof==null||!Context.IsMainPlayer||
            !ReferenceEquals(proof.Player,Game1.player)||!HostPlantSite.IsLoaded(proof.Location)||
            !ReferenceEquals(proof.Location,Game1.currentLocation)||
            !TryGetPlayerSeed(proof.Player,proof.SeedAddress,out var seed)||
            !ReferenceEquals(seed,proof.Seed)||seed.Category!=-74||
            !HostPlantSite.Matches(proof.Location,proof.Tile,proof.Dirt,proof.IsPot)||
            proof.Dirt.crop!=null)return false;

        var mapping=bindings.Find("stardew",seed.QualifiedItemId,MaterialRoles.Seed);
        var plantMapping=bindings.Find("stardew",seed.ItemId,MaterialRoles.Plant);
        if(mapping==null||plantMapping==null||mapping.CarrierDefinitionId!=null||
            plantMapping.CarrierDefinitionId!=null||mapping.SpeciesId!=plantMapping.SpeciesId)return false;
        var material=SmapiMaterialBinding.Resolve(seed,saveId,find,mapping.SpeciesId,
            GeneticMaterialKind.Individual);
        if(material.Status!=MaterialBindingStatus.Resolved||material.Material?.State!="core.active")
            return false;

        var actual=Capture(proof.Location,(int)proof.Tile.X,(int)proof.Tile.Y,
            seed,proof.Dirt,mapping.SpeciesId,proof.IsPot);
        return HostPlantingSlotGuard.Matches(proof.Evidence,actual);
    }

    private static HostPlantingSlotEvidence Capture(GameLocation location,int x,int y,
        StardewValley.Object seed,HoeDirt dirt,string speciesId,bool pot)
    {
        var address=pot
            ?HostPlantSlotAddress.CreatePot(location.NameOrUniqueName,x,y)
            :HostPlantSlotAddress.Create(location.NameOrUniqueName,x,y);
        var dirtData=dirt.modData.Pairs.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>new[]{pair.Key,pair.Value}).ToArray();
        var payload=JsonSerializer.SerializeToUtf8Bytes(new {
            Location=location.NameOrUniqueName,TileX=x,TileY=y,Pot=pot,
            State=dirt.state.Value,Fertilizer=dirt.fertilizer.Value,ModData=dirtData
        });
        var fingerprint=Convert.ToHexString(SHA256.HashData(payload));
        return new(address,speciesId,seed.QualifiedItemId,
            SmapiItemFingerprint.Compute(seed),seed.Stack,fingerprint,
            TerrainFeatureExists:true,IsHoeDirt:true,HasCrop:dirt.crop!=null);
    }

    internal static bool TryGetPlayerSeed(Farmer player,InventoryAddress address,
        out StardewValley.Object seed)
    {
        seed=null!;
        if(address.AdapterId!=SmapiInventoryScanner.AdapterId||
            address.ContainerId!="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture)||
            !int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out var index)||
            index<0||index>=player.Items.Count||
            index.ToString(CultureInfo.InvariantCulture)!=address.SlotId||
            player.Items[index] is not StardewValley.Object item)return false;
        seed=item;
        return true;
    }
}
