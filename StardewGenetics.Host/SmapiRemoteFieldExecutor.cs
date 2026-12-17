using Microsoft.Xna.Framework;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>
/// 所属客机真实 Farmer.Inventory 的普通田间受控执行适配：不替换 Game1.player 或伪造主机身份，
/// 仅操作当前本机客机真实背包与本地地面掉落；真实写入门禁关闭时生产接线不使用此执行器。
/// </summary>
internal static class SmapiRemoteFieldExecutor
{
    internal static RemoteExecutionOutcome Execute(HostFieldAuthorization? authorization,long actor,Farmer? player)
    {
        if(authorization==null||player==null||actor<=0||
            Context.ScreenId!=0||!Context.IsWorldReady||Context.IsMainPlayer||
            !ReferenceEquals(player,Game1.player)||player.UniqueMultiplayerID!=actor||
            player.Items==null||player.Items.Count is <1 or >RemoteInventoryView.MaxSlots)
            return RemoteExecutionOutcome.NotExecuted();
        return HostRemoteFieldExecution.Execute(authorization,actor,new PlayerFieldSlots(player,actor));
    }

    private sealed class GuestGroundToken
    {
        internal readonly GameLocation Location;
        internal readonly Debris Debris;
        internal readonly Item Item;
        internal GuestGroundToken(GameLocation location,Debris debris,Item item)
        {Location=location;Debris=debris;Item=item;}
    }

    private sealed class PlayerFieldSlots : IRemoteFieldInventoryStore<Item>
    {
        private readonly Farmer player;
        private readonly long actor;
        internal PlayerFieldSlots(Farmer player,long actor)
        {this.player=player;this.actor=actor;}

        public bool SessionValid()
            =>Context.ScreenId==0&&Context.IsWorldReady&&!Context.IsMainPlayer&&
                ReferenceEquals(player,Game1.player)&&player.UniqueMultiplayerID==actor&&
                player.Items!=null&&player.Items.Count is >=1 and <=RemoteInventoryView.MaxSlots&&
                player.currentLocation!=null;

        public bool InRange(int index)
            =>SessionValid()&&index>=0&&index<player.Items.Count;

        public Item? Read(int index)=>InRange(index)?player.Items[index]:null;

        public void Write(int index,Item? item)
        {
            if(!InRange(index))throw new InvalidOperationException("Guest inventory slot unavailable.");
            player.Items[index]=item;
        }

        public bool IsSupportedItem(Item item)=>SmapiGeneticItemFactory.SupportsBatchItem(item);

        public bool IsOnlyAt(Item item,int index)
            =>InRange(index)&&ReferenceEquals(player.Items[index],item)&&
                !player.Items.Where((_,slot)=>slot!=index).Any(other=>ReferenceEquals(other,item))&&
                !ReferenceEquals(player.CursorSlotItem,item);

        public bool IsDetached(Item item)
            =>!player.Items.Any(other=>ReferenceEquals(other,item))&&
                !ReferenceEquals(player.CursorSlotItem,item);

        public int Quantity(Item item)=>item.Stack;

        public void SetQuantity(Item item,int quantity)=>item.Stack=quantity;

        public string? Binding(Item item)
            =>item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)?raw:null;

        public void SetBinding(Item item,string? binding)
        {
            if(binding==null)item.modData.Remove(SmapiMaterialBinding.Key);
            else item.modData[SmapiMaterialBinding.Key]=binding;
        }

        public string Fingerprint(Item item)=>SmapiItemFingerprint.Compute(item);

        public string StableFingerprint(Item item)=>SmapiItemFingerprint.Compute(item,true);

        public Item? CreateItem(string qualifiedItemId,int quantity,int quality,uint? packedColor)
        {
            if(!SessionValid()||string.IsNullOrWhiteSpace(qualifiedItemId)||quantity<=0||
                quality is not (0 or 1 or 2 or 4))return null;
            try
            {
                var item=ItemRegistry.Create(qualifiedItemId,quantity,quality);
                if(item==null||item.QualifiedItemId!=qualifiedItemId||item.Stack!=quantity||
                    item.Stack>item.maximumStackSize())return null;
                if(packedColor is { } packed)
                {
                    if(item is not StardewValley.Object obj)return null;
                    var target=new Color((byte)(packed&0xFF),(byte)((packed>>8)&0xFF),
                        (byte)((packed>>16)&0xFF));
                    var colored=new ColoredObject(obj.ItemId,quantity,target){Quality=quality};
                    if(colored.QualifiedItemId!=qualifiedItemId||colored.Stack!=quantity||
                        colored.color.Value!=target)return null;
                    item=colored;
                }
                if(item.modData.ContainsKey(SmapiMaterialBinding.Key))item.modData.Remove(SmapiMaterialBinding.Key);
                return item;
            }
            catch
            {
                return null;
            }
        }

        public object? LocateGround(string location,string binding,int quantity,string fingerprint)
        {
            if(!SessionValid()||string.IsNullOrWhiteSpace(location)||player.currentLocation is not { } map||
                map.NameOrUniqueName!=location)return null;
            GuestGroundToken? match=null;
            foreach(var debris in map.debris)
            {
                if(debris?.item is not Item item||debris.Chunks.Count!=1||
                    !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||raw!=binding||
                    item.Stack!=quantity||SmapiItemFingerprint.Compute(item)!=fingerprint)continue;
                if(match!=null)return null;
                match=new GuestGroundToken(map,debris,item);
            }
            return match;
        }

        public Item? ReadGround(object token)
            =>token is GuestGroundToken ground?ground.Debris.item as Item:null;

        public bool ClearGround(object token)
        {
            if(token is not GuestGroundToken ground||!SessionValid()||
                !ReferenceEquals(player.currentLocation,ground.Location)||
                !ground.Location.debris.Any(value=>ReferenceEquals(value,ground.Debris))||
                !ReferenceEquals(ground.Debris.item,ground.Item))return false;
            ground.Debris.item=null!;
            return ground.Debris.item==null;
        }

        public void AttachGround(object token,Item item)
        {
            if(token is not GuestGroundToken ground||!SessionValid()||
                !ReferenceEquals(player.currentLocation,ground.Location)||
                !ground.Location.debris.Any(value=>ReferenceEquals(value,ground.Debris))||
                ground.Debris.item!=null)
                throw new InvalidOperationException("Guest ground item cannot be restored.");
            ground.Debris.item=item;
            if(!ReferenceEquals(ground.Debris.item,item))
                throw new InvalidOperationException("Guest ground item restore failed.");
        }
    }
}
