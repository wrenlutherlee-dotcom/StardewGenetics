using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using System.Globalization;

namespace StardewGenetics.Host;

/// <summary>精确地面实体写入及全量拾取；掉落生成仍需调用方提供持久化与生命周期授权。</summary>
internal static class SmapiGroundSlotMutation
{
    private static IEnumerable<GameLocation> Loaded(Farmer player)
    {
        var seen=new HashSet<GameLocation>(ReferenceEqualityComparer.Instance);
        return Game1.locations.Append(player.currentLocation)
            .Where(location=>location!=null&&seen.Add(location));
    }

    private static bool IsCurrent(Farmer player,GameLocation location)
        =>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
            ReferenceEquals(location,player.currentLocation)&&ReferenceEquals(location,Game1.currentLocation)&&
            Loaded(player).Count(candidate=>candidate.NameOrUniqueName==location.NameOrUniqueName)==1;

    /// <summary>创建 Item 型 Debris 的空槽写入，复用收获批次；补偿只删除本次创建的精确 Debris。</summary>
    internal static HostExactEmptySlotWrite<Item>? ReserveCreatedOutput(Farmer player,
        GameLocation location,Vector2 origin,InventoryAddress address,Item item,
        string saveId,Func<string,TrackedMaterial?> find,Func<bool> canApply)
    {
        if(player==null||location==null||item==null||find==null||canApply==null||
            !HostGroundSlotAddress.TryParse(address,out var name,out var materialId)||
            name!=location.NameOrUniqueName||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null||
            binding.SaveId!=saveId||binding.MaterialId!=materialId||
            item.Stack<=0||item.Stack>item.maximumStackSize())return null;
        var resolved=SmapiMaterialBinding.Resolve(item,saveId,find);
        if(resolved.Status!=MaterialBindingStatus.Resolved||resolved.Material?.State!="core.active")return null;

        Debris? created=null;
        int quantity=item.Stack;
        string fingerprint=SmapiItemFingerprint.Compute(item);
        bool SameIdentity(Item other)
            =>ReferenceEquals(item,other)||
                (other.modData.TryGetValue(SmapiMaterialBinding.Key,out var value)&&
                 MaterialBindingCodec.TryDecode(value,out var identity)&&identity!=null&&
                 identity.SaveId==saveId&&identity.MaterialId==materialId);
        bool Available()
        {
            if(!IsCurrent(player,location)||Constants.SaveFolderName!=saveId||
                player.Items.Any(other=>other!=null&&SameIdentity(other)))return false;
            int ownCount=0;
            foreach(var map in Loaded(player))
                foreach(var debris in map.debris)
                {
                    if(ReferenceEquals(debris,created))
                    {
                        if(!ReferenceEquals(map,location)||++ownCount>1||
                            !ReferenceEquals(debris.item,item))return false;
                    }
                    else if(debris.item is Item existing&&SameIdentity(existing))return false;
                }
            return true;
        }
        Item? Read()=>created!=null&&location.debris.Any(value=>ReferenceEquals(value,created))
            ?created.item:null;
        bool Matches(Item actual)=>ReferenceEquals(actual,item)&&actual.Stack==quantity&&
            SmapiItemFingerprint.Compute(actual)==fingerprint;
        void Write(Item? value)
        {
            if(value!=null)
            {
                if(!ReferenceEquals(value,item)||created!=null)
                    throw new InvalidOperationException("Invalid ground output write.");
                created=new Debris(item,origin);
                location.debris.Add(created);
                return;
            }
            if(created==null)return;
            for(int i=0;i<location.debris.Count;i++)
                if(ReferenceEquals(location.debris[i],created))
                {
                    location.debris.RemoveAt(i);
                    return;
                }
        }
        var reservation=new HostExactEmptySlotWrite<Item>(item,Available,Read,Write,Matches,canApply);
        return reservation.IsReady()?reservation:null;
    }

    /// <summary>将现有遗传掉落完整移入主机空槽，不进行合并、拆分或始祖登记。</summary>
    internal static PlayerSlotWriteStatus TryPickup(Debris debris,Farmer player,string saveId,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find)
    {
        if(debris?.item is not Item item||player?.currentLocation is not GameLocation location||
            bindings==null||find==null||!IsCurrent(player,location)||Constants.SaveFolderName!=saveId||
            debris.Chunks.Count!=1||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !HostGroundSlotAddress.TryCreate(location.NameOrUniqueName,raw,out var address)||address==null)
            return PlayerSlotWriteStatus.Rejected;

        bool Available()=>IsCurrent(player,location)&&Constants.SaveFolderName==saveId&&
            location.debris.Count(value=>ReferenceEquals(value,debris))==1&&debris.Chunks.Count==1;
        if(!Available())return PlayerSlotWriteStatus.Rejected;
        var before=SmapiJointInventoryScanner.Scan(player,saveId,0,bindings,find,out _);
        if(before.Snapshot==null||before.Issues.Count!=0)return PlayerSlotWriteStatus.Rejected;
        var source=before.Snapshot.Slots.SingleOrDefault(slot=>slot.Address==address);
        if(source==null||source.Quantity!=item.Stack)return PlayerSlotWriteStatus.Rejected;

        string fingerprint=SmapiItemFingerprint.Compute(item);
        bool Matches(Item actual)=>actual.Stack==source.Quantity&&
            SmapiItemFingerprint.Compute(actual)==fingerprint&&
            SmapiMaterialBinding.Resolve(actual,saveId,find).Material?.Record.MaterialId==source.MaterialId;
        for(int index=0;index<player.Items.Count;index++)
        {
            if(player.Items[index]!=null)continue;
            var destination=SmapiWritablePlayerSlots.ReserveEmptyOutput(player,index,item,
                requireUnbound:false,canApply:Available);
            if(destination==null)continue;
            var targetAddress=new InventoryAddress(SmapiInventoryScanner.AdapterId,
                "player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture),
                index.ToString(CultureInfo.InvariantCulture));
            var expected=before.Snapshot.Slots.Where(slot=>slot.Address!=address)
                .Append(new GeneticInventorySlot(targetAddress,source.MaterialId,source.Quantity)).ToHashSet();
            bool Verify()
            {
                var after=SmapiJointInventoryScanner.Scan(player,saveId,0,bindings,find,out _);
                return after.Snapshot!=null&&after.Issues.Count==0&&
                    expected.SetEquals(after.Snapshot.Slots);
            }
            // 原版 collect 成功后由 updateChunks 清理动画及 Debris；此处只转移 Item 引用，
            // 不在原版迭代 Debris 集合期间删除集合元素。
            return HostExactSlotTransfer.Move(item,Available,()=>debris.item,
                value=>debris.item=value!,Matches,destination,Verify);
        }
        return PlayerSlotWriteStatus.Rejected;
    }
}
