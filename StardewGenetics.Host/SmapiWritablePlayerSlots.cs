using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;
using System.Globalization;

namespace StardewGenetics.Host;

internal sealed record PlayerSlotWrite(InventoryAddress Address,Item? ExpectedItem,
    string? ExpectedFingerprint,int ExpectedQuantity,Item? Replacement);

internal enum PlayerSlotWriteStatus { Applied, Rejected, RecoveryRequired }

/// <summary>仅主机本地背包的同步槽位替换；不负责持久化或核心提交。</summary>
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
            // 新物品必须是独立实例，不得引用背包中任何现有物品。
            if(write.Replacement!=null&&(write.Replacement.Stack<=0||
                write.Replacement.Stack>write.Replacement.maximumStackSize()||
                !replacements.Add(write.Replacement)||
                player.Items.Any(item=>ReferenceEquals(item,write.Replacement))))
                return PlayerSlotWriteStatus.Rejected;
            prepared.Add((index,write));
        }
        var attempted=new List<(int Index,PlayerSlotWrite Write)>();
        try
        {
            foreach(var entry in prepared)
            {
                attempted.Add(entry);
                player.Items[entry.Index]=entry.Write.Replacement;
                if(!ReferenceEquals(player.Items[entry.Index],entry.Write.Replacement))
                    throw new InvalidOperationException("Slot replacement not retained.");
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
                    var current=player.Items[entry.Index];
                    if(!ReferenceEquals(current,entry.Write.Replacement)&&!ReferenceEquals(current,entry.Write.ExpectedItem))
                    {restored=false;continue;}
                    player.Items[entry.Index]=entry.Write.ExpectedItem;
                    if(!ReferenceEquals(player.Items[entry.Index],entry.Write.ExpectedItem))restored=false;
                }
                catch(Exception){restored=false;}
            }
            return restored?PlayerSlotWriteStatus.Rejected:PlayerSlotWriteStatus.RecoveryRequired;
        }
    }
}
