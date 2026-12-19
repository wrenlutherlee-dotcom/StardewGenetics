using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using System.Globalization;

namespace StardewGenetics.Host;

internal sealed record PlayerSlotWrite(InventoryAddress Address,Item? ExpectedItem,
    string? ExpectedFingerprint,int ExpectedQuantity,Item? Replacement,
    string? BindSaveId=null,string? BindMaterialId=null,string? BindSpeciesId=null,
    GeneticMaterialKind? BindKind=null,string? ExpectedBinding=null,
    Func<string,TrackedMaterial?>? FindMaterial=null,PlayerSlotStateChange? StateChange=null,
    int? BindQuantity=null);

/// <summary>已验证的在位物品数量及身份变更，保留其他游戏属性；B6.3 支持材料绑定或载体绑定二选一。</summary>
internal sealed record PlayerSlotStateChange(int Quantity,string BeforeBinding,string AfterBinding,
    string StableFingerprint,bool IsCarrier=false);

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

    internal static PlayerSlotWriteStatus Apply(Farmer player,IReadOnlyList<PlayerSlotWrite> writes,
        Func<InventoryAddress,SmapiPhysicalItemSlot?>? resolveSlot=null,
        Func<bool>? verify=null,HostSlotMutation? sideEffect=null,Action<string>? diagnostic=null)
    {
        PlayerSlotWriteStatus Fail(string reason,[System.Runtime.CompilerServices.CallerLineNumber] int line=0)
        {
            diagnostic?.Invoke($"line {line}: {reason}");
            return PlayerSlotWriteStatus.Rejected;
        }
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||writes.Count==0)
            return Fail("apply-precondition-rejected");
        var container="player:"+player.UniqueMultiplayerID.ToString(CultureInfo.InvariantCulture);
        var addresses=new HashSet<InventoryAddress>();
        var prepared=new List<(SmapiPhysicalItemSlot Slot,PlayerSlotWrite Write)>();
        var replacements=new HashSet<Item>(ReferenceEqualityComparer.Instance);
        foreach(var write in writes)
        {
            if(write.Address.AdapterId!=SmapiInventoryScanner.AdapterId||
                !addresses.Add(write.Address))return Fail("slot-write-rejected");
            var slot=resolveSlot!=null?resolveSlot(write.Address):
                write.Address.ContainerId==container&&SmapiItemContainer.TryPlayerIndex(player,write.Address.SlotId,out int index)
                    ?SmapiPhysicalItemSlot.Player(player,index,()=>ReferenceEquals(player,Game1.player)):null;
            if(slot==null||slot.Address!=write.Address||!slot.Available())return Fail("slot-write-rejected");
            var actual=slot.Read();
            if(!ReferenceEquals(actual,write.ExpectedItem)||
                (actual==null?write.ExpectedQuantity!=0||write.ExpectedFingerprint!=null:
                    actual.Stack!=write.ExpectedQuantity||SmapiItemFingerprint.Compute(actual)!=write.ExpectedFingerprint))
                return Fail("slot-write-rejected");

            if(write.StateChange is { } update)
            {
                string stateKey=update.IsCarrier?SmapiInheritanceCarrierBinding.Key:SmapiMaterialBinding.Key;
                string otherKey=update.IsCarrier?SmapiMaterialBinding.Key:SmapiInheritanceCarrierBinding.Key;
                if(actual==null||write.Replacement!=null||write.BindMaterialId!=null||
                    write.BindSaveId!=null||write.BindSpeciesId!=null||write.BindKind!=null||
                    write.ExpectedBinding!=null||write.FindMaterial!=null||
                    update.Quantity<=0||update.Quantity>actual.maximumStackSize()||
                    actual.modData.ContainsKey(otherKey)||
                    !actual.modData.TryGetValue(stateKey,out var raw)||raw!=update.BeforeBinding||
                    SmapiItemFingerprint.Compute(actual,true)!=update.StableFingerprint||
                    (actual.Stack==update.Quantity&&raw==update.AfterBinding))
                    return Fail("slot-write-rejected");
                if(update.IsCarrier)
                {
                    if(!InheritanceCarrierBindingCodec.TryDecode(update.BeforeBinding,out var beforeCarrier)||
                        !InheritanceCarrierBindingCodec.TryDecode(update.AfterBinding,out var afterCarrier)||
                        beforeCarrier!.SaveId!=afterCarrier!.SaveId)return Fail("slot-write-rejected");
                }
                else
                {
                    if(!MaterialBindingCodec.TryDecode(update.BeforeBinding,out var beforeBinding)||
                        !MaterialBindingCodec.TryDecode(update.AfterBinding,out var afterBinding)||
                        beforeBinding!.SaveId!=afterBinding!.SaveId)return Fail("slot-write-rejected");
                }
            }
            else if(write.BindMaterialId!=null)
            {
                if(actual==null||write.Replacement!=null||string.IsNullOrWhiteSpace(write.BindSaveId)||
                    string.IsNullOrWhiteSpace(write.BindSpeciesId)||write.BindKind==null||
                    write.ExpectedBinding!=null||write.FindMaterial==null||write.StateChange!=null)
                    return Fail("slot-write-rejected");
                int targetQuantity=write.BindQuantity??write.ExpectedQuantity;
                if(write.BindQuantity is int bindQuantity&&
                    (bindQuantity<=write.ExpectedQuantity||bindQuantity>actual.maximumStackSize()||
                     actual.modData.ContainsKey(SmapiMaterialBinding.Key)))
                    return Fail("slot-write-rejected");
                var material=write.FindMaterial(write.BindMaterialId);
                if(material==null||material.Record.MaterialId!=write.BindMaterialId||
                    material.State!="core.active"||material.Quantity!=targetQuantity||
                    material.Record.Material.Identity.SpeciesId!=write.BindSpeciesId||
                    material.Record.Material.Kind!=write.BindKind)return Fail("slot-write-rejected");
            }
            else
            {
                if(write.BindSaveId!=null||write.BindSpeciesId!=null||write.BindKind!=null||
                    write.ExpectedBinding!=null||write.FindMaterial!=null)return Fail("slot-write-rejected");
                // 新物品必须是独立实例，不得引用背包中任何现有物品。
                if(write.Replacement!=null&&(write.Replacement.Stack<=0||
                    write.Replacement.Stack>write.Replacement.maximumStackSize()||
                    !replacements.Add(write.Replacement)||
                    (player.Items.Any(item=>ReferenceEquals(item,write.Replacement))||
                     ReferenceEquals(player.CursorSlotItem,write.Replacement))))
                    return Fail("slot-write-rejected");
            }
            prepared.Add((slot,write));
        }

        var mutations=new List<HostSlotMutation>();
        foreach(var entry in prepared)
        {
            var write=entry.Write;
            if(write.StateChange is { } update)
            {
                var item=write.ExpectedItem!;
                string stateKey=update.IsCarrier?SmapiInheritanceCarrierBinding.Key:SmapiMaterialBinding.Key;
                bool Available()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
                    entry.Slot.Available()&&ReferenceEquals(entry.Slot.Read(),item)&&
                    SmapiItemFingerprint.Compute(item,true)==update.StableFingerprint;
                (int Quantity,string? Binding) Read()=> (item.Stack,
                    item.modData.TryGetValue(stateKey,out var raw)?raw:null);
                (int Quantity,string? Binding) before=(write.ExpectedQuantity,update.BeforeBinding);
                (int Quantity,string? Binding) resized=(update.Quantity,update.BeforeBinding);
                (int Quantity,string? Binding) after=(update.Quantity,update.AfterBinding);
                if(before!=resized)
                    mutations.Add(HostSlotMutationBatch.CreateStateMutation(Available,Read,
                        state=>item.Stack=state.Quantity,before,resized));
                if(resized!=after)
                    mutations.Add(HostSlotMutationBatch.CreateStateMutation(Available,Read,
                        state=>item.modData[stateKey]=state.Binding!,resized,after));
                continue;
            }
            if(write.BindMaterialId!=null)
            {
                if(write.BindQuantity is int bindQuantity)
                {
                    var item=write.ExpectedItem!;
                    bool Available()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
                        entry.Slot.Available()&&ReferenceEquals(entry.Slot.Read(),item);
                    bool resizeAttempted=false;
                    var resize=new HostSlotMutation(
                        ()=>{
                            if(!Available()||item.Stack!=write.ExpectedQuantity||
                                item.modData.ContainsKey(SmapiMaterialBinding.Key)||
                                SmapiItemFingerprint.Compute(item)!=write.ExpectedFingerprint)
                                return false;
                            resizeAttempted=true;
                            item.Stack=bindQuantity;
                            return Available()&&item.Stack==bindQuantity;
                        },
                        ()=>{
                            if(!resizeAttempted)return true;
                            if(!Available()||SmapiItemFingerprint.Compute(item)!=write.ExpectedFingerprint)
                                return false;
                            if(item.Stack==write.ExpectedQuantity)return true;
                            if(item.Stack!=bindQuantity)return false;
                            item.Stack=write.ExpectedQuantity;
                            return item.Stack==write.ExpectedQuantity;
                        });
                    var bind=new HostSlotMutation(
                        ()=>Available()&&item.Stack==bindQuantity&&
                            SmapiMaterialBinding.TryBind(item,write.BindSaveId!,write.BindMaterialId,
                                bindQuantity,write.ExpectedFingerprint!,null,write.FindMaterial!,
                                write.BindSpeciesId!,write.BindKind!.Value)&&
                            Available()&&item.Stack==bindQuantity,
                        ()=>SmapiMaterialBinding.TryRollbackNewBinding(item,write.BindSaveId!,
                            write.BindMaterialId,null,write.ExpectedFingerprint!)&&
                            item.Stack==bindQuantity&&Available());
                    mutations.Add(HostSlotMutationBatch.Compose(resize,bind));
                }
                else
                {
                    mutations.Add(new HostSlotMutation(
                        ()=>SmapiMaterialBinding.TryBind(write.ExpectedItem!,write.BindSaveId!,
                            write.BindMaterialId,write.ExpectedQuantity,write.ExpectedFingerprint!,
                            write.ExpectedBinding,write.FindMaterial!,write.BindSpeciesId!,write.BindKind!.Value)&&
                            entry.Slot.Available()&&ReferenceEquals(entry.Slot.Read(),write.ExpectedItem),
                        ()=>SmapiMaterialBinding.TryRollbackNewBinding(write.ExpectedItem!,
                            write.BindSaveId!,write.BindMaterialId,write.ExpectedBinding,
                            write.ExpectedFingerprint!)&&
                            entry.Slot.Available()&&ReferenceEquals(entry.Slot.Read(),write.ExpectedItem)));
                }
                continue;
            }

            // 前序槽位写入可能触发实体变化。真实替换前后均核对实例、数量和指纹，
            // 补偿只处理本次尝试且前后态仍可证明的写入（包括未绑定出货结算载荷）。
            int replacementQuantity=write.Replacement?.Stack??0;
            string? replacementFingerprint=write.Replacement==null?null:SmapiItemFingerprint.Compute(write.Replacement);
            bool Matches(Item? item,int quantity,string? fingerprint)
                =>item==null?quantity==0&&fingerprint==null:
                    item.Stack==quantity&&SmapiItemFingerprint.Compute(item)==fingerprint;
            mutations.Add(HostSlotMutationBatch.CreateExactReplacement<Item>(entry.Slot.Available,
                entry.Slot.Read,entry.Slot.Write,write.ExpectedItem,write.Replacement,
                item=>Matches(item,write.ExpectedQuantity,write.ExpectedFingerprint),
                item=>Matches(item,replacementQuantity,replacementFingerprint)));
        }
        if(sideEffect!=null)mutations.Add(sideEffect);
        if(verify!=null)mutations.Add(new HostSlotMutation(verify,()=>true));
        return HostSlotMutationBatch.Apply(mutations);
    }
}
