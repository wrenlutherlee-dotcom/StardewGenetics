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

internal enum PlayerSlotWriteStatus { Applied, Rejected, RecoveryRequired }

/// <summary>仅主机本地背包的同步槽位写入；支持原物品就地绑定及新物品替换。</summary>
internal static class SmapiWritablePlayerSlots
{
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

        var attempted=new List<(int Index,PlayerSlotWrite Write)>();
        try
        {
            foreach(var entry in prepared)
            {
                attempted.Add(entry);
                var write=entry.Write;
                if(write.BindMaterialId!=null)
                {
                    if(!SmapiMaterialBinding.TryBind(write.ExpectedItem!,write.BindSaveId!,
                        write.BindMaterialId,write.ExpectedQuantity,write.ExpectedFingerprint!,
                        write.ExpectedBinding,write.FindMaterial!,write.BindSpeciesId!,write.BindKind!.Value)||
                        !ReferenceEquals(player.Items[entry.Index],write.ExpectedItem))
                        throw new InvalidOperationException("In-place material binding failed.");
                }
                else
                {
                    player.Items[entry.Index]=write.Replacement;
                    if(!ReferenceEquals(player.Items[entry.Index],write.Replacement))
                        throw new InvalidOperationException("Slot replacement not retained.");
                }
            }
            return PlayerSlotWriteStatus.Applied;
        }
        catch(Exception)
        {
            bool restored=true;
            foreach(var entry in attempted.AsEnumerable().Reverse())
            {
                try
                {
                    var write=entry.Write;
                    if(write.BindMaterialId!=null)
                    {
                        if(!SmapiMaterialBinding.TryRollbackNewBinding(write.ExpectedItem!,
                            write.BindSaveId!,write.BindMaterialId,write.ExpectedBinding!,
                            write.ExpectedFingerprint!))restored=false;
                        if(!ReferenceEquals(player.Items[entry.Index],write.ExpectedItem))restored=false;
                        continue;
                    }
                    var current=player.Items[entry.Index];
                    if(!ReferenceEquals(current,write.Replacement)&&!ReferenceEquals(current,write.ExpectedItem))
                    {restored=false;continue;}
                    player.Items[entry.Index]=write.ExpectedItem;
                    if(!ReferenceEquals(player.Items[entry.Index],write.ExpectedItem))restored=false;
                }
                catch(Exception){restored=false;}
            }
            return restored?PlayerSlotWriteStatus.Rejected:PlayerSlotWriteStatus.RecoveryRequired;
        }
    }
}
