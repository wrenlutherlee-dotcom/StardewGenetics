using StardewModdingAPI;
using StardewValley;
using StardewValley.Menus;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>商店手势只观察玩家背包及当前地点地面；不扫描农场、机器、箱子和作物。</summary>
internal static class SmapiShopSeedGestureScanner
{
    internal static InventoryScanResult Scan(Farmer player,GameLocation? location,string saveId,long revision,
        SpeciesBindings bindings,Func<string,TrackedMaterial?> find,
        out IReadOnlyList<ObservedInventorySlot> observations,
        Func<string,TrackedCarrier?>? findCarrier=null,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null)
    {
        observations=Array.Empty<ObservedInventorySlot>();
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||location==null)
            return new(null,new[]{new InventoryScanIssue(
                new(SmapiInventoryScanner.AdapterId,"player:unavailable","0"),"not-main-player")});
        var observed=new List<ObservedInventorySlot>();
        observed.AddRange(SmapiItemContainer.Player(player,bindings).Read());
        foreach(var debris in location.debris)
        {
            if(debris?.item is not Item item||
                !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw))continue;
            if(!HostGroundSlotAddress.TryCreate(location.NameOrUniqueName,raw,out var address)||address==null)
                return new(null,new[]{new InventoryScanIssue(
                    new(SmapiInventoryScanner.AdapterId,"ground:unavailable","invalid"),"invalid-ground-identity")});
            observed.Add(SmapiItemContainer.ObserveItem(address,item,bindings));
        }
        observations=Array.AsReadOnly(observed.ToArray());
        return InventoryScan.Scan(SmapiInventoryScanner.AdapterId,revision,saveId,
            observations,find,null,findCarrier,inheritance);
    }
}

/// <summary>商店右键手势入包事务的玩家槽位与地面掉落适配器；单次手势一次物理批次。</summary>
internal sealed class SmapiShopSeedGestureInventory : IRecoverableGeneticInventoryAdapter
{
    private readonly Farmer player;
    private readonly GameLocation location;
    private readonly ShopMenu shop;
    private readonly string saveId;
    private readonly SpeciesBindings bindings;
    private readonly HostShopSeedGesturePlan plan;
    private readonly GeneticInventorySnapshot baseline;
    private readonly GeneticInventorySnapshot projected;
    private readonly Func<string,TrackedMaterial?> current;
    private readonly Func<string,TrackedMaterial?> candidate;
    private readonly Func<string,TrackedCarrier?>? carrierCurrent;
    private readonly Func<string,TrackedCarrier?>? carrierCandidate;
    private readonly StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance;
    private readonly HostJointInventoryAdapter joint;
    private readonly List<(int Index,Item Item)> playerItems=new();
    private bool physicalApplied;

    internal SmapiShopSeedGestureInventory(Farmer player,GameLocation location,ShopMenu shop,string saveId,
        SpeciesBindings bindings,HostJointRecoveryJournal journal,HostShopSeedGesturePlan plan,
        string checkpoint,Func<string,TrackedMaterial?> current,Func<string,TrackedMaterial?> candidate,
        Func<string,TrackedCarrier?>? carrierCurrent=null,Func<string,TrackedCarrier?>? carrierCandidate=null,
        StardewGenetics.Core.Inheritance.InheritanceDefinitionRegistry? inheritance=null)
    {
        this.player=player;this.location=location;this.shop=shop;this.saveId=saveId;this.bindings=bindings;
        this.plan=plan;this.current=current;this.candidate=candidate;
        this.carrierCurrent=carrierCurrent;this.carrierCandidate=carrierCandidate;this.inheritance=inheritance;
        baseline=plan.Baseline!;
        var expectedPlan=plan.InventoryPlan??throw new ArgumentException("Missing shop gesture inventory plan.");
        if(!GeneticInventoryValidation.TryProject(baseline,expectedPlan,out var next)||next==null)
            throw new ArgumentException("Invalid shop gesture inventory plan.");
        projected=next;
        foreach(var group in plan.Groups)
        {
            if(group.Dropped)continue;
            var slot=new GeneticInventorySlot(group.Address,group.MaterialId,group.Quantity);
            var item=SmapiGeneticItemFactory.Create(plan.QualifiedItemId,saveId,slot,bindings,candidate);
            if(item==null)throw new InvalidOperationException("Shop gesture output item creation failed.");
            if(group.Address.ContainerId!="player:"+player.UniqueMultiplayerID.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)||
                !int.TryParse(group.Address.SlotId,System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,out int index)||
                index<0||index>=player.Items.Count)
                throw new ArgumentException("Invalid shop gesture player slot.");
            playerItems.Add((index,item));
        }
        joint=new HostJointInventoryAdapter(baseline,expectedPlan,checkpoint,journal,ReadPhysical,ApplyPhysical);
    }

    private GeneticInventorySnapshot ReadPhysical()
    {
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            !ReferenceEquals(Game1.currentLocation,location)||!ReferenceEquals(Game1.activeClickableMenu,shop))
            throw new InvalidOperationException("Shop gesture session unavailable.");
        var scan=SmapiShopSeedGestureScanner.Scan(player,location,saveId,
            physicalApplied?projected.Revision:baseline.Revision,bindings,
            physicalApplied?candidate:current,out _,physicalApplied?carrierCandidate:carrierCurrent,inheritance);
        return scan.Snapshot??throw new InvalidOperationException("Invalid shop gesture inventory.");
    }

    private bool MatchesProjected()
    {
        try
        {
            var scan=SmapiShopSeedGestureScanner.Scan(player,location,saveId,projected.Revision,bindings,
                candidate,out _,carrierCandidate,inheritance);
            return scan.Snapshot!=null&&scan.Snapshot.Slots.ToHashSet().SetEquals(projected.Slots);
        }
        catch{return false;}
    }

    private bool CanApply()=>Context.IsMainPlayer&&ReferenceEquals(player,Game1.player)&&
        ReferenceEquals(Game1.currentLocation,location)&&ReferenceEquals(Game1.activeClickableMenu,shop);

    private PlayerSlotWriteStatus ApplyPhysical(GeneticInventoryPlan _)
    {
        var mutations=new List<HostSlotMutation>();
        foreach(var pair in playerItems)
        {
            int index=pair.Index;var item=pair.Item;
            var slot=SmapiPhysicalItemSlot.Player(player,index,()=>CanApply()&&ReferenceEquals(Game1.activeClickableMenu,shop));
            mutations.Add(new HostSlotMutation(
                ()=>{
                    if(!slot.Available()||slot.Read()!=null)return false;
                    slot.Write(item);
                    return slot.Available()&&ReferenceEquals(slot.Read(),item);
                },
                ()=>{
                    if(!slot.Available()||!ReferenceEquals(slot.Read(),item))return false;
                    slot.Write(null);
                    return slot.Available()&&slot.Read()==null;
                }));
        }
        foreach(var group in plan.Groups.Where(group=>group.Dropped))
        {
            var slot=new GeneticInventorySlot(group.Address,group.MaterialId,group.Quantity);
            var item=SmapiGeneticItemFactory.Create(plan.QualifiedItemId,saveId,slot,bindings,candidate);
            if(item==null)return PlayerSlotWriteStatus.Rejected;
            var dropGroup=group;Debris? created=null;
            mutations.Add(new HostSlotMutation(
                ()=>{
                    if(!CanApply()||location.debris.Contains(created!))return false;
                    var debris=Game1.createItemDebris(item,player.Position,-1,location);
                    created=debris;
                    if(created==null||created.item is not Item actual||actual.Stack!=dropGroup.Quantity||
                        SmapiMaterialBinding.Resolve(actual,saveId,candidate).Status!=
                            MaterialBindingStatus.Resolved)return false;
                    return location.debris.Any(value=>ReferenceEquals(value,created));
                },
                ()=>{
                    if(created==null)return true;
                    if(!location.debris.Any(value=>ReferenceEquals(value,created)))return false;
                    location.debris.Remove(created);
                    return !location.debris.Any(value=>ReferenceEquals(value,created));
                }));
        }
        mutations.Add(new HostSlotMutation(MatchesProjected,()=>true));
        var status=HostSlotMutationBatch.Apply(mutations.ToArray());
        if(status==PlayerSlotWriteStatus.Applied)physicalApplied=true;
        return status;
    }

    public string Id=>joint.Id;
    public GeneticInventorySnapshot Read()=>joint.Read();
    public InventoryApplyState GetApplyState(string transactionId)=>joint.GetApplyState(transactionId);
    public bool TryApply(GeneticInventoryPlan plan)=>joint.TryApply(plan);
    public bool WasRejectedCleanly(string transactionId)=>joint.WasRejectedCleanly(transactionId);
}
