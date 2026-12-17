using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>Host 对远端玩家背包单个槽位的只读观察；空槽以数量 0 表示。</summary>
internal sealed record RemoteFieldSlotObservation(
    int Index,string? Binding,int Quantity,string? Fingerprint,string? StableFingerprint,
    string? QualifiedItemId,string? ItemId,int Category,uint? PackedColor,int Quality=0)
{
    internal bool IsEmpty=>Quantity==0;

    /// <summary>玩家背包槽位观察校验；保持 48 槽玩家上限，不复用容器更大容量。</summary>
    internal bool Valid()=>Valid(RemoteInventoryView.MaxSlots);

    internal bool ValidPlayer()=>Valid(RemoteInventoryView.MaxSlots);

    /// <summary>容器槽位观察校验：仅在该容器已证明的容量范围内合法，并保留容器总容量上限。</summary>
    internal bool ValidContainer(int capacity)
        =>capacity>0&&capacity<=HostRemoteStorageOperations.MaxContainerSlots&&Valid(capacity);

    private bool Valid(int capacity)
    {
        if(capacity<=0||capacity>HostRemoteStorageOperations.MaxContainerSlots||
            Index<0||Index>=capacity||Quantity<0||
            Quantity>RemoteSlotExpectation.MaxStack)return false;
        if(Quantity==0)
            return Binding==null&&Fingerprint==null&&StableFingerprint==null&&
                QualifiedItemId==null&&ItemId==null&&Category==0&&PackedColor==null&&Quality==0;
        return !string.IsNullOrWhiteSpace(QualifiedItemId)&&QualifiedItemId!.Length<=128&&
            !string.IsNullOrWhiteSpace(ItemId)&&ItemId!.Length<=128&&
            Quality is 0 or 1 or 2 or 4&&
            RemoteSlotExpectation.IsFingerprint(Fingerprint)&&
            RemoteSlotExpectation.IsFingerprint(StableFingerprint)&&
            (Binding==null||RemoteFieldRequest.CanonicalBinding(Binding));
    }

    internal RemoteSlotExpectation ToExpectation()
        =>new(Index,Binding,Quantity,Fingerprint,StableFingerprint);
}

/// <summary>Host 观察到的远端玩家当前地图、位置、手持工具及完整背包槽位。</summary>
internal sealed record RemoteFieldPlayerSnapshot(
    long Actor,bool Valid,string? LocationName,int TileX,int TileY,
    string? HeldToolId,bool HeldToolIsScythe,bool HeldToolDestructive,
    IReadOnlyList<RemoteFieldSlotObservation> Slots,object? WorldToken=null,
    bool SeparateWallet=false)
{
    internal RemoteFieldSlotObservation? FindSlot(int index)
        =>Slots==null?null:Slots.FirstOrDefault(slot=>slot!=null&&slot.Index==index);
}

/// <summary>Host 观察到的普通种植目标地块状态。</summary>
internal sealed record RemoteFieldPlantSiteSnapshot(
    bool Valid,string LocationName,int TileX,int TileY,
    bool LocationLoaded,bool SiteExists,bool IsHoeDirt,bool HasCrop,
    string? DirtFingerprint,object? WorldToken=null);

/// <summary>Host 观察到的成熟/可收获/可移除普通田间植株状态。</summary>
internal sealed record RemoteFieldCropSnapshot(
    bool Valid,string LocationName,int TileX,int TileY,
    bool LocationLoaded,bool Exists,bool IsHoeDirt,bool HasCrop,
    string? CropBinding,string? CropFingerprint,
    string? SeedPlantObjectId,string? SpeciesId,string? HarvestObjectId,
    long MaturityCycle,bool Dead,bool Mature,bool Regrows,int RegrowDays,
    bool IsFlower,bool ScytheCrop,
    int OutputQuantity,int OutputQuality,int MaximumStackSize,
    string? OrdinarySideProductId,object? WorldToken=null);

/// <summary>Host 观察到的已绑定地面遗传掉落（以地图与材料身份定位）。</summary>
internal sealed record RemoteFieldGroundSnapshot(
    bool Valid,string LocationName,string MaterialId,string Binding,int Quantity,
    string Fingerprint,string StableFingerprint,string QualifiedItemId,string ItemId,
    int Category,uint? PackedColor,bool Essential,object? WorldToken=null);

/// <summary>Host 物理批次在指定地址创建的地面遗传产物。</summary>
internal sealed record RemoteFieldGroundOutput(InventoryAddress Address,string MaterialId,
    string QualifiedItemId,int Quantity,int Quality,uint? PackedColor);

/// <summary>原版普通副产物交付；不创建 Core 材料身份，但参与同一物理补偿。</summary>
internal sealed record RemoteFieldOrdinaryOutput(InventoryAddress Address,string QualifiedItemId,int Quantity);

/// <summary>已由 Host 验证并准备执行的田间实体变更计划；驱动仅执行并验证本计划。</summary>
internal sealed record RemoteFieldMutationPlan(
    string Operation,string SaveId,
    RemoteFieldPlayerSnapshot Player,
    RemoteFieldPlantSiteSnapshot? Site,
    RemoteFieldCropSnapshot? Crop,
    RemoteFieldGroundSnapshot? Ground,
    string Location,int TileX,int TileY,
    string? MaterialId,string? SpeciesId,long Cycle,
    bool Regrows,int RegrowDays,
    string? SeedItemId,string? SeedPlantObjectId,string? HarvestObjectId,
    IReadOnlyList<RemoteFieldGroundOutput> GroundOutputs,
    RemoteFieldOrdinaryOutput? OrdinaryOutput,
    Func<string,TrackedMaterial?> Current,Func<string,TrackedMaterial?> Candidate);

internal enum RemoteFieldMutationStatus { Applied, Rejected, RecoveryRequired }

/// <summary>Host 权威田间实体变更的受控驱动：应用、独立后态验证、可证明补偿与提交后收尾。</summary>
internal interface IRemoteFieldDriver
{
    RemoteFieldMutationStatus ApplyHostField();
    bool VerifyHostAfter();
    bool TryRollbackHost();
    bool Complete();
}

/// <summary>Host 观测与物理变更边界；纯逻辑服务不依赖游戏类型，SMAPI 适配与测试替身分别实现。</summary>
internal interface IHostRemoteFieldWorld
{
    RemoteFieldPlayerSnapshot? ObservePlayer(long actor);
    RemoteFieldPlantSiteSnapshot? ObservePlantSite(string location,int tileX,int tileY);
    RemoteFieldCropSnapshot? ObserveCrop(long actor,string location,int tileX,int tileY,
        bool forcedScythe=false);
    RemoteFieldGroundSnapshot? ObserveGround(string location,string materialId);
    bool GroundSlotAvailable(InventoryAddress address);
    bool EnsureHarvestCycle(long actor,RemoteFieldCropSnapshot crop);
    IRemoteFieldDriver CreateDriver(RemoteFieldMutationPlan plan);
}

/// <summary>远端田间观察的基本一致性规则；无法完整证明的观察一律拒绝。</summary>
internal static class RemoteFieldObservationRules
{
    internal static bool ValidPlayer(RemoteFieldPlayerSnapshot? player,long actor)
        =>player!=null&&player.Valid&&player.Actor==actor&&player.Slots!=null&&
            player.Slots.Count is >=1 and <=RemoteInventoryView.MaxSlots&&
            player.Slots.Select((slot,index)=>slot!=null&&slot.Index==index&&slot.Valid()).All(ok=>ok);

    internal static bool ValidCrop(RemoteFieldCropSnapshot? crop,string location,int tileX,int tileY)
        =>crop!=null&&crop.Valid&&crop.LocationLoaded&&crop.Exists&&crop.IsHoeDirt&&crop.HasCrop&&
            crop.LocationName==location&&crop.TileX==tileX&&crop.TileY==tileY&&
            RemoteFieldRequest.CanonicalBinding(crop.CropBinding)&&
            RemoteSlotExpectation.IsFingerprint(crop.CropFingerprint)&&
            !string.IsNullOrWhiteSpace(crop.SeedPlantObjectId)&&
            !string.IsNullOrWhiteSpace(crop.HarvestObjectId)&&crop.MaturityCycle>=0;

    internal static bool SameLocationMap(RemoteFieldPlayerSnapshot player,string location)
        =>player.Valid&&player.LocationName==location;

    internal static bool WithinRange(RemoteFieldPlayerSnapshot player,int tileX,int tileY,int maxTiles=3)
        =>Math.Max(Math.Abs(player.TileX-tileX),Math.Abs(player.TileY-tileY))<=maxTiles;
}
