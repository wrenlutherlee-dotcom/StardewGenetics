using StardewValley;
using StardewModdingAPI;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Host;

/// <summary>
/// 将玩家背包、普通地图箱子、商店实际库存、待结算出货箱、已加载地图的田间作物与已绑定地面掉落合并为只读遗传库存视图。
/// 该扫描不代表覆盖未加载容器，也不授权实体写入或证明临时掉落已持久化。
/// </summary>
internal static class SmapiJointInventoryScanner
{
    /// <summary>
    /// 构造玩家背包中新建遗传产物槽位的逆向补偿。仅支持回滚计划中
    /// Before 为当前新增物品、After 为空槽的完整新增槽位；不处理堆叠合并、部分数量、
    /// 消耗槽位及非玩家容器，避免将不同库存变更误当作可删除的新增物品。
    /// </summary>
    internal static HostJointCompensationBatch.Step? CreateCreatedPlayerSlotRemovalStep(
        InventorySlotChange change,Farmer player,string saveId,
        Func<string,TrackedMaterial?> find)
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            change?.Address==null||change.Before==null||change.After!=null||
            change.Address.AdapterId!=SmapiInventoryScanner.AdapterId||
            change.Address.ContainerId!="player:"+player.UniqueMultiplayerID.ToString(
                System.Globalization.CultureInfo.InvariantCulture)||
            !int.TryParse(change.Address.SlotId,System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture,out int index)||
            index<0||index>=player.Items.Count||string.IsNullOrWhiteSpace(saveId)||find==null)
            return null;

        var expected=change.Before;
        var observedItem=index<player.Items.Count?player.Items[index]:null;
        var observedFingerprint=observedItem==null?null:SmapiItemFingerprint.Compute(observedItem);
        bool SessionMatches()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
            Constants.SaveFolderName==saveId&&
            player.UniqueMultiplayerID.ToString(System.Globalization.CultureInfo.InvariantCulture)==
                change.Address.ContainerId.Substring("player:".Length);
        // 槽位索引消失不等于槽位已恢复为空；容器尺寸变化必须拒绝而非误判成功。
        bool IsAbsent()=>SessionMatches()&&index<player.Items.Count&&player.Items[index]==null;
        bool IsExpected()
        {
            if(!SessionMatches()||observedItem==null||observedFingerprint==null||
                index>=player.Items.Count||player.Items[index] is not Item item||
                !ReferenceEquals(item,observedItem)||item.Stack!=expected.Quantity||
                SmapiItemFingerprint.Compute(item)!=observedFingerprint)return false;
            var resolved=SmapiMaterialBinding.Resolve(item,saveId,find);
            return resolved.Status==MaterialBindingStatus.Resolved&&
                resolved.Material?.Record.MaterialId==expected.MaterialId;
        }
        return new HostJointCompensationBatch.Step(
            ()=>IsAbsent()||IsExpected(),
            ()=>{
                if(IsAbsent())return true;
                if(!IsExpected())return false;
                // 保留槽位索引，不调用 RemoveAt，避免改变后续事务记录的槽位地址。
                player.Items[index]=null;
                return IsAbsent();
            });
    }

    internal static InventoryScanResult Scan(Farmer player,string saveId,long revision,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        out IReadOnlyList<ObservedInventorySlot> observations,
        IReadOnlyList<ObservedInventorySlot>? additionalSlots=null,
        Func<string,TrackedCarrier?>? findCarrier=null,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null,
        HostCropFingerprintCache? cropFingerprints=null)
    {
        if(!PerformanceDiagnostics.Enabled)
            return ScanCore(player,saveId,revision,bindings,find,out observations,additionalSlots,
                findCarrier,inheritance,cropFingerprints);
        long started=PerformanceDiagnostics.Start();
        try{return ScanCore(player,saveId,revision,bindings,find,out observations,additionalSlots,
            findCarrier,inheritance,cropFingerprints);}
        finally
        {
            PerformanceDiagnostics.Increment("host.inventory.scan");
            PerformanceDiagnostics.Stop("host.inventory.scan.ms",started);
        }
    }

    /// <summary>
    /// 仅扫描主玩家背包槽并合并调用方提供的虚拟容器槽位；用于只读写玩家背包的联合事务，
    /// 避免每次都遍历已加载地图、机器、作物和地面掉落。观察范围不包含游标与地图容器。
    /// </summary>
    internal static InventoryScanResult ScanPlayerInventory(Farmer player,string saveId,long revision,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        out IReadOnlyList<ObservedInventorySlot> observations,
        IReadOnlyList<ObservedInventorySlot>? additionalSlots=null,
        Func<string,TrackedCarrier?>? findCarrier=null,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null)
    {
        if(!PerformanceDiagnostics.Enabled)
            return ScanPlayerInventoryCore(player,saveId,revision,bindings,find,out observations,
                additionalSlots,findCarrier,inheritance);
        long started=PerformanceDiagnostics.Start();
        try{return ScanPlayerInventoryCore(player,saveId,revision,bindings,find,out observations,
            additionalSlots,findCarrier,inheritance);}
        finally
        {
            PerformanceDiagnostics.Increment("host.inventory.scan.player");
            PerformanceDiagnostics.Stop("host.inventory.scan.player.ms",started);
        }
    }

    private static InventoryScanResult ScanPlayerInventoryCore(Farmer player,string saveId,long revision,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        out IReadOnlyList<ObservedInventorySlot> observations,
        IReadOnlyList<ObservedInventorySlot>? additionalSlots,
        Func<string,TrackedCarrier?>? findCarrier,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance)
    {
        observations=Array.Empty<ObservedInventorySlot>();
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
            return new(null,new[]{new InventoryScanIssue(
                new(SmapiInventoryScanner.AdapterId,"player:unavailable","0"),"not-main-player")});

        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(find);

        var observed=new List<ObservedInventorySlot>();
        observed.AddRange(SmapiItemContainer.Player(player,bindings).Read());
        if(additionalSlots!=null)observed.AddRange(additionalSlots);
        observations=Array.AsReadOnly(observed
            .OrderBy(slot=>slot.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(slot=>slot.Address.SlotId,StringComparer.Ordinal)
            .ToArray());

        return InventoryScan.Scan(SmapiInventoryScanner.AdapterId,revision,saveId,
            observations,find,null,findCarrier,inheritance);
    }

    private static InventoryScanResult ScanCore(Farmer player,string saveId,long revision,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        out IReadOnlyList<ObservedInventorySlot> observations,
        IReadOnlyList<ObservedInventorySlot>? additionalSlots,
        Func<string,TrackedCarrier?>? findCarrier,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance,
        HostCropFingerprintCache? cropFingerprints)
    {
        observations=Array.Empty<ObservedInventorySlot>();
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player))
            return new(null,new[]{new InventoryScanIssue(
                new(SmapiInventoryScanner.AdapterId,"player:unavailable","0"),"not-main-player")});

        ArgumentNullException.ThrowIfNull(bindings);
        ArgumentNullException.ThrowIfNull(find);

        var loaded=Game1.locations.Where(location=>location!=null).ToList();
        if(player.currentLocation!=null&&
            !loaded.Any(location=>ReferenceEquals(location,player.currentLocation)))
            loaded.Add(player.currentLocation);

        var observed=new List<ObservedInventorySlot>();
        observed.AddRange(SmapiItemContainer.Player(player,bindings).Read());
        if(player.CursorSlotItem is Item cursor)
            observed.Add(SmapiItemContainer.ObserveItem(SmapiItemContainer.CursorAddress(player),cursor,bindings));
        observed.AddRange(SmapiContainerDiscovery.ReadStorage(player,bindings));
        observed.AddRange(SmapiMachineInventoryScanner.ReadLoadedLocations(loaded,bindings));
        observed.AddRange(SmapiCropInventoryScanner.ReadLoadedLocations(loaded,bindings,cropFingerprints));
        var ground=SmapiGroundInventoryScanner.ReadLoadedLocations(loaded,bindings,out var groundIssues);
        if(groundIssues.Count!=0)return new(null,groundIssues);
        observed.AddRange(ground);
        if(additionalSlots!=null)observed.AddRange(additionalSlots);
        observations=Array.AsReadOnly(observed
            .OrderBy(slot=>slot.Address.ContainerId,StringComparer.Ordinal)
            .ThenBy(slot=>slot.Address.SlotId,StringComparer.Ordinal)
            .ToArray());

        return InventoryScan.Scan(SmapiInventoryScanner.AdapterId,revision,saveId,
            observations,find,null,findCarrier,inheritance);
    }
}
