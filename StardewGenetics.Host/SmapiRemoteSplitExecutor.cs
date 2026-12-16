using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>
/// 所属客机真实 Farmer.Inventory 的最小受控拆分配置：不替换 Game1.player 或伪造上下文，
/// 仅在当前本机客机玩家背包上执行 Host 授权，复用通用撤销补偿逻辑；生产接线保持门禁关闭。
/// </summary>
internal static class SmapiRemoteSplitExecutor
{
    internal static RemoteExecutionOutcome Execute(HostInventoryAuthorization? authorization,long actor,Farmer? player)
    {
        if(authorization==null||player==null||actor<=0||
            Context.ScreenId!=0||!Context.IsWorldReady||Context.IsMainPlayer||
            !ReferenceEquals(player,Game1.player)||player.UniqueMultiplayerID!=actor||
            player.Items==null||player.Items.Count is <1 or >RemoteInventoryView.MaxSlots)
            return RemoteExecutionOutcome.NotExecuted();
        return HostRemoteSplitExecution.Execute(authorization,actor,new PlayerInventorySlots(player,actor));
    }

    private sealed class PlayerInventorySlots : IRemoteSplitSlotStore<Item>
    {
        private readonly Farmer player;
        private readonly long actor;
        internal PlayerInventorySlots(Farmer player,long actor)
        {this.player=player;this.actor=actor;}

        public bool SessionValid()
            =>Context.ScreenId==0&&Context.IsWorldReady&&!Context.IsMainPlayer&&
                ReferenceEquals(player,Game1.player)&&player.UniqueMultiplayerID==actor&&
                player.Items!=null&&player.Items.Count is >=1 and <=RemoteInventoryView.MaxSlots;

        public bool InRange(int index)
            =>SessionValid()&&index>=0&&index<player.Items.Count;

        public Item? Read(int index)=>InRange(index)?player.Items[index]:null;

        public void Write(int index,Item? item)
        {
            if(!InRange(index))throw new InvalidOperationException("Guest inventory slot unavailable.");
            player.Items[index]=item;
        }

        public bool IsSupportedSource(Item item)=>SmapiGeneticItemFactory.SupportsBatchItem(item);

        public bool IsSameItemType(Item left,Item right)
            =>left.GetType()==right.GetType()&&left.QualifiedItemId==right.QualifiedItemId;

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

        public Item? CloneOne(Item source)
        {
            if(!SessionValid()||!IsSupportedSource(source))return null;
            string stable=StableFingerprint(source);
            var clone=source.getOne();
            if(clone==null||ReferenceEquals(clone,source)||!IsSupportedSource(clone)||
                !IsSameItemType(source,clone)||ReferenceEquals(clone.modData,source.modData)||
                StableFingerprint(clone)!=stable)return null;
            return clone;
        }
    }
}
