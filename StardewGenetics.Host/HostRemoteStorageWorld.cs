using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>Host 观察到的受支持容器/库存快照：完整槽位、访问权限、互斥锁、钱包与位置。</summary>
internal sealed record RemoteStorageContainerSnapshot(
    bool Valid,string Kind,string Location,int TileX,int TileY,long Owner,
    bool LocationLoaded,bool Accessible,bool MutexHeld,bool SeparateWallet,bool Open,
    int Capacity,int LastShippedIndex,
    IReadOnlyList<RemoteFieldSlotObservation>? Slots,object? WorldToken=null)
{
    internal RemoteFieldSlotObservation? Slot(int index)
        =>Slots!=null&&index>=0&&index<Slots.Count?Slots[index]:null;

    internal int FindDestinationSlot(int requested)
    {
        if(requested>=0)return Slot(requested) is {IsEmpty:true}?requested:-1;
        if(Slots==null)return -1;
        for(int i=0;i<Slots.Count;i++)
            if(Slots[i] is {IsEmpty:true})return i;
        return Slots.Count<Capacity?Slots.Count:-1;
    }
}

/// <summary>Host 观察到的普通 NPC 赠礼目标；仅用于普通赠礼，不含特殊任务/交付。</summary>
internal sealed record RemoteStorageGiftTargetSnapshot(
    bool Valid,string Location,int TileX,int TileY,bool CanReceiveGifts,bool Eligible,object? WorldToken=null);

/// <summary>Host 驱动对权威实体/经济副作用的单步可逆变更描述。</summary>
internal enum RemoteStorageHostMutationKind
{
    None,SetContainerSlot,ClearContainerSlot,AddGround,ApplyWallet,ConsumeEffect
}

internal sealed record RemoteStorageHostMutation(
    RemoteStorageHostMutationKind Kind,int ContainerSlot,
    string? Binding,string? QualifiedItemId,string? ItemId,int Quantity,int Quality,uint? PackedColor,
    int MoneyDelta);

/// <summary>Host 已校验并准备执行的 A3.5 变更计划；驱动只执行并验证本计划。</summary>
internal sealed record RemoteStorageMutationPlan(
    string Operation,string SaveId,string Mode,long Actor,
    RemoteStorageContainerSnapshot? Container,
    int ContainerSlot,
    RemoteStorageHostMutation? HostMutation,
    RemoteStorageGiftTargetSnapshot? GiftTarget,
    string Location,int TileX,int TileY,
    int GuestSlot,
    string? GuestMaterialId,
    string? SourceMaterialId,
    string? OutputMaterialId,
    string? TargetMaterialId,
    bool SeparateWallet,
    Func<string,TrackedMaterial?> Current,
    Func<string,TrackedMaterial?> Candidate);

/// <summary>Host 容器/商店/出货/消耗观察与变更边界；生产实现受真实权限与副作用门禁约束。</summary>
internal interface IHostRemoteStorageWorld
{
    RemoteFieldPlayerSnapshot? ObservePlayer(long actor);
    RemoteStorageContainerSnapshot? ObserveContainer(string kind,long actor,string location,int tileX,int tileY);
    RemoteStorageGiftTargetSnapshot? ObserveGiftTarget(long actor,string location,int tileX,int tileY);
    bool GroundSlotAvailable(InventoryAddress address);
    bool TryQuoteSell(long actor,string mode,RemoteFieldSlotObservation item,int quantity,out int amount);
    bool TryQuoteBuy(long actor,string mode,RemoteFieldSlotObservation item,int quantity,out int amount);
    bool CanPay(long actor,int amount);
    IRemoteFieldDriver? CreateDriver(RemoteStorageMutationPlan plan);
}

/// <summary>
/// 生产占位实现：当前无法证明远端原版容器互斥锁/访问权、客机本地菜单与钱包/商店副作用、
/// 以及远端游标可观察性，全部新请求在门禁关闭期间保持拒绝，不伪造闭环。
/// </summary>
internal sealed class BlockedRemoteStorageWorld : IHostRemoteStorageWorld
{
    internal static readonly BlockedRemoteStorageWorld Instance=new();
    private BlockedRemoteStorageWorld(){}
    public RemoteFieldPlayerSnapshot? ObservePlayer(long actor)=>null;
    public RemoteStorageContainerSnapshot? ObserveContainer(string kind,long actor,string location,int tileX,int tileY)=>null;
    public RemoteStorageGiftTargetSnapshot? ObserveGiftTarget(long actor,string location,int tileX,int tileY)=>null;
    public bool GroundSlotAvailable(InventoryAddress address)=>false;
    public bool TryQuoteSell(long actor,string mode,RemoteFieldSlotObservation item,int quantity,out int amount)
    {amount=0;return false;}
    public bool TryQuoteBuy(long actor,string mode,RemoteFieldSlotObservation item,int quantity,out int amount)
    {amount=0;return false;}
    public bool CanPay(long actor,int amount)=>false;
    public IRemoteFieldDriver? CreateDriver(RemoteStorageMutationPlan plan)=>null;
}

/// <summary>容器/商店/出货/消耗快照的基本一致性规则；无法证明的观察一律拒绝。</summary>
internal static class RemoteStorageObservationRules
{
    internal static bool ValidContainer(RemoteStorageContainerSnapshot? snapshot,string kind,
        string location,int tileX,int tileY,bool requireMutex,bool requireOpen)
        =>snapshot!=null&&snapshot.Valid&&snapshot.Kind==kind&&snapshot.Location==location&&
            snapshot.TileX==tileX&&snapshot.TileY==tileY&&snapshot.Owner>0&&
            snapshot.LocationLoaded&&snapshot.Accessible&&(!requireMutex||snapshot.MutexHeld)&&
            (!requireOpen||snapshot.Open)&&snapshot.Capacity>=0&&
            snapshot.Capacity<=HostRemoteStorageOperations.MaxContainerSlots&&
            snapshot.Slots!=null&&snapshot.Slots.Count<=snapshot.Capacity&&
            snapshot.LastShippedIndex>= -1&&snapshot.LastShippedIndex<snapshot.Slots.Count&&
            snapshot.Slots.Select((slot,index)=>slot!=null&&slot.Index==index&&
                slot.ValidContainer(snapshot.Capacity)).All(ok=>ok);

    internal static bool ValidGiftTarget(RemoteStorageGiftTargetSnapshot? snapshot,
        string location,int tileX,int tileY)
        =>snapshot!=null&&snapshot.Valid&&snapshot.Location==location&&
            snapshot.TileX==tileX&&snapshot.TileY==tileY&&snapshot.CanReceiveGifts&&snapshot.Eligible;

    internal static bool MatchesBoundSlot(RemoteFieldSlotObservation? actual,string binding,int quantity,
        string fingerprint)
        =>actual!=null&&!actual.IsEmpty&&actual.Binding==binding&&actual.Quantity==quantity&&
            actual.Fingerprint==fingerprint;
}
