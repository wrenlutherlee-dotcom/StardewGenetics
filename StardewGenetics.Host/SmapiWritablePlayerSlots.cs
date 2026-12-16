using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using System.Globalization;

namespace StardewGenetics.Host;

internal sealed record PlayerSlotWrite(InventoryAddress Address,Item? ExpectedItem,
    string? ExpectedFingerprint,int ExpectedQuantity,Item? Replacement,
    string? BindSaveId=null,string? BindMaterialId=null,string? BindSpeciesId=null,
    GeneticMaterialKind? BindKind=null,string? ExpectedBinding=null,
    Func<string,TrackedMaterial?>? FindMaterial=null);

/// <summary>仅主机本地背包的同步槽位写入；支持原物品就地绑定及新物品替换。</summary>
internal static class SmapiWritablePlayerSlots
{
    /// <summary>为未绑定的普通收获物预留独立空槽；调用方传入本批次已预留的全部槽位。</summary>
    internal static (int Slot,HostExactEmptySlotWrite<Item> Write)? ReserveOrdinaryOutput(
        Farmer player,Item item,IReadOnlyCollection<int> reservedSlots)
    {
        if(player==null||item==null||reservedSlots==null||
            !Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))return null;
        for(int i=0;i<player.Items.Count;i++)
        {
            if(reservedSlots.Contains(i)||player.Items[i]!=null)continue;
            var reservation=ReserveEmptyOutput(player,i,item,requireUnbound:true);
            if(reservation!=null)return (i,reservation);
        }
        return null;
    }

    /// <summary>保留物品实例、数量与实体指纹；普通物品不调用遗传绑定或材料登记。</summary>
    internal static HostExactEmptySlotWrite<Item>? ReserveEmptyOutput(Farmer player,int index,
        Item item,bool requireUnbound,Func<bool>? canApply=null)
    {
        bool Available()=>player!=null&&Context.IsMainPlayer&&
            ReferenceEquals(player,Game1.player)&&index>=0&&index<player.Items.Count;
        if(!Available()||item==null||player.Items[index]!=null||item.Stack<=0||
            item.Stack>item.maximumStackSize()||
            (requireUnbound&&item.modData.ContainsKey(SmapiMaterialBinding.Key))||
            player.Items.Any(existing=>ReferenceEquals(existing,item)))return null;

        int quantity=item.Stack;
        string fingerprint=SmapiItemFingerprint.Compute(item);
        bool Matches(Item actual)=>actual.Stack==quantity&&
            SmapiItemFingerprint.Compute(actual)==fingerprint&&
            (!requireUnbound||!actual.modData.ContainsKey(SmapiMaterialBinding.Key))&&
            !player.Items.Where((_,slot)=>slot!=index).Any(other=>ReferenceEquals(other,actual));
        var reservation=new HostExactEmptySlotWrite<Item>(item,Available,
            ()=>player.Items[index],value=>player.Items[index]=value,Matches,
            ()=>canApply==null||canApply());
        return reservation.IsReady()?reservation:null;
    }

    internal static PlayerSlotWriteStatus Apply(Farmer player,IReadOnlyList<PlayerSlotWrite> writes)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||writes.Count==0)
            return PlayerSlotWriteStatus.Rejected;
        var container="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        var indices=new HashSet<int>();
        var prepared=new List<(int Index,PlayerSlotWrite Write)>();
        var replacements=new HashSet<Item>(ReferenceEqualityComparer.Instance);
        foreach(var write in writes)
        {
            if(write.Address.AdapterId!=SmapiInventoryScanner.AdapterId||write.Address.ContainerId!=container||
                !int.TryParse(write.Address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int index)||
                index<0||index>=player.Items.Count||index.ToString(CultureInfo.InvariantCulture)!=write.Address.SlotId||
                !indices.Add(index))return PlayerSlotWriteStatus.Rejected;
            var actual=player.Items[index];
            if(!ReferenceEquals(actual,write.ExpectedItem)||
                (actual==null?write.ExpectedQuantity!=0||write.ExpectedFingerprint!=null:
                    actual.Stack!=write.ExpectedQuantity||SmapiItemFingerprint.Compute(actual)!=write.ExpectedFingerprint))
                return PlayerSlotWriteStatus.Rejected;

            if(write.BindMaterialId!=null)
            {
                if(actual==null||write.Replacement!=null||string.IsNullOrWhiteSpace(write.BindSaveId)||
                    string.IsNullOrWhiteSpace(write.BindSpeciesId)||write.BindKind==null||
                    write.ExpectedBinding!=null||write.FindMaterial==null)return PlayerSlotWriteStatus.Rejected;
                var material=write.FindMaterial(write.BindMaterialId);
                if(material==null||material.Record.MaterialId!=write.BindMaterialId||
                    material.State!="core.active"||material.Quantity!=write.ExpectedQuantity||
                    material.Record.Material.Identity.SpeciesId!=write.BindSpeciesId||
                    material.Record.Material.Kind!=write.BindKind)return PlayerSlotWriteStatus.Rejected;
            }
            else
            {
                if(write.BindSaveId!=null||write.BindSpeciesId!=null||write.BindKind!=null||
                    write.ExpectedBinding!=null||write.FindMaterial!=null)return PlayerSlotWriteStatus.Rejected;
                // 新物品必须是独立实例，不得引用背包中任何现有物品。
                if(write.Replacement!=null&&(write.Replacement.Stack<=0||
                    write.Replacement.Stack>write.Replacement.maximumStackSize()||
                    !replacements.Add(write.Replacement)||
                    player.Items.Any(item=>ReferenceEquals(item,write.Replacement))))
                    return PlayerSlotWriteStatus.Rejected;
            }
            prepared.Add((index,write));
        }

        var mutations=prepared.Select(entry=>
        {
            var write=entry.Write;
            return new HostSlotMutation(
                ()=>
                {
                    if(write.BindMaterialId!=null)
                        return SmapiMaterialBinding.TryBind(write.ExpectedItem!,write.BindSaveId!,
                            write.BindMaterialId,write.ExpectedQuantity,write.ExpectedFingerprint!,
                            write.ExpectedBinding,write.FindMaterial!,write.BindSpeciesId!,write.BindKind!.Value)&&
                            ReferenceEquals(player.Items[entry.Index],write.ExpectedItem);
                    player.Items[entry.Index]=write.Replacement;
                    return ReferenceEquals(player.Items[entry.Index],write.Replacement);
                },
                ()=>
                {
                    if(write.BindMaterialId!=null)
                        return SmapiMaterialBinding.TryRollbackNewBinding(write.ExpectedItem!,
                            write.BindSaveId!,write.BindMaterialId,write.ExpectedBinding,
                            write.ExpectedFingerprint!)&&
                            ReferenceEquals(player.Items[entry.Index],write.ExpectedItem);
                    var current=player.Items[entry.Index];
                    if(!ReferenceEquals(current,write.Replacement)&&!ReferenceEquals(current,write.ExpectedItem))
                        return false;
                    player.Items[entry.Index]=write.ExpectedItem;
                    return ReferenceEquals(player.Items[entry.Index],write.ExpectedItem);
                });
        }).ToArray();
        return HostSlotMutationBatch.Apply(mutations);
    }
}
