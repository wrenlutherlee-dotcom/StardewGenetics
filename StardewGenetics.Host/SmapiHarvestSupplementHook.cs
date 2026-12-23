using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Host;

/// <summary>
/// Observe generic item creation and inventory ingress within an actual committed Crop.harvest invocation.
/// Third parties keep their own reward rolls and physical items; no patch owner or mod internals are consulted.
/// Pending references are session-local (ground debris itself is transient in vanilla).
/// </summary>
internal static class SmapiHarvestSupplementHook
{
    internal sealed record Source(string SaveId,string ParentId,long Cycle,string SpeciesId,string QualifiedItemId,
        TrackedMaterial? Parent,IReadOnlyDictionary<string,string> CultivatedHarvests);
    internal sealed record Pending(Source Source,string SpeciesId,string QualifiedItemId,int Quantity,string Fingerprint);
    internal sealed class Scope
    {
        internal readonly Crop Crop;
        internal Scope(Crop crop)=>Crop=crop;
        internal Source? Committed;
        internal HashSet<Item>? PreviousItems;
    }

    internal sealed record ScopeState(Scope? Previous);
    internal sealed record PickupState(Pending? Previous,Source? PreviousSource,HashSet<Item>? PreviousItems);

    [ThreadStatic] private static Scope? current;
    [ThreadStatic] private static Pending? pickup;
    [ThreadStatic] private static Source? pickupSource;
    private static ConditionalWeakTable<Debris,Source> pendingDebris=new();
    private static ConditionalWeakTable<Item,Pending> pending=new();
    internal static bool HasInventoryCandidates {get;private set;}

    internal static void Install(Harmony harmony,IMonitor? monitor)
    {
        const BindingFlags flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static|BindingFlags.DeclaredOnly;
        void Patch(MethodBase target,HarmonyMethod? prefix,HarmonyMethod? postfix)
        {
            try{harmony.Patch(target,prefix:prefix,postfix:postfix);}
            catch(Exception ex)
            {
                // An optional observation failure must not disable the authoritative harvest hook.
                monitor?.Log($"Supplemental harvest observer unavailable for {target.Name}: {ex.Message}",LogLevel.Warn);
            }
        }
        // All new Debris instances in this scope can be observed, including ID-based debris.
        foreach(var ctor in typeof(Debris).GetConstructors(flags).Where(method=>!method.IsStatic))
            Patch(ctor,null,new HarmonyMethod(typeof(SmapiHarvestSupplementHook),nameof(DebrisCreated)));
        foreach(var method in typeof(Game1).GetMethods(flags).Where(method=>
            method.IsStatic&&method.Name=="createItemDebris"&&
            method.GetParameters().FirstOrDefault()?.ParameterType==typeof(Item)))
            Patch(method,new HarmonyMethod(typeof(SmapiHarvestSupplementHook),nameof(ItemDebrisPrefix)),
                method.ReturnType==typeof(Debris)
                    ?new HarmonyMethod(typeof(SmapiHarvestSupplementHook),nameof(ItemDebrisPostfix)):null);
    }

    internal static ScopeState Begin(Crop crop,bool localRoute)
    {
        var previous=current;
        current=localRoute&&Context.IsMainPlayer&&crop.modData.ContainsKey(SmapiMaterialBinding.Key)
            ?new Scope(crop):null;
        return new(previous);
    }

    internal static void MarkCommitted(Crop crop,string saveId,string parentId,long cycle,
        string speciesId,string qualifiedItemId,TrackedMaterial? parent,IReadOnlyDictionary<string,string> cultivatedHarvests)
    {
        if(current==null||!ReferenceEquals(current.Crop,crop)||Game1.player==null)return;
        current.Committed=new(saveId,parentId,cycle,speciesId,qualifiedItemId,parent,cultivatedHarvests);
        // Small local backpack only, after the Host outputs are complete. No map/debris scans.
        try{current.PreviousItems=new HashSet<Item>(Game1.player.Items.OfType<Item>(),ReferenceEqualityComparer.Instance);}
        catch(Exception){PerformanceDiagnostics.Increment("host.harvest.supplement.observe_failed");}
    }

    internal static void End(ScopeState? state)
    {
        if(state==null)return;
        // Catch direct list insertion as well as the common Farmer inventory method.
        try
        {
            if(current is {Committed:{ } source,PreviousItems:{ } old}&&Game1.player!=null)
                foreach(var item in Game1.player.Items.OfType<Item>())
                    if(!old.Contains(item)&&Mark(item,source))HasInventoryCandidates=true;
        }
        catch(Exception){PerformanceDiagnostics.Increment("host.harvest.supplement.observe_failed");}
        finally{current=state.Previous;}
    }

    private static bool Matches(Item item,Source source)=>item is StardewValley.Object obj&&
        !obj.bigCraftable.Value&&source.CultivatedHarvests.ContainsKey(item.QualifiedItemId)&&item.Stack>0&&
        item.Stack<=item.maximumStackSize()&&!SmapiBatchHook.IsManaged(item);

    private static bool Mark(Item? item,Source source)
    {
        try
        {
            if(item==null||!Matches(item,source)||current?.PreviousItems?.Contains(item)==true)return false;
            if(pending.TryGetValue(item,out var previous))
                return ReferenceEquals(previous.Source,source)&&previous.Quantity==item.Stack&&
                    previous.Fingerprint==SmapiItemFingerprint.Compute(item);
            pending.Add(item,new(source,source.CultivatedHarvests[item.QualifiedItemId],item.QualifiedItemId,
                item.Stack,SmapiItemFingerprint.Compute(item)));
            return true;
        }
        catch(Exception){PerformanceDiagnostics.Increment("host.harvest.supplement.observe_failed");return false;}
    }

    private static void ItemDebrisPrefix(Item __0)
    {
        if(current?.Committed is { } source)Mark(__0,source);
    }
    private static void ItemDebrisPostfix(Debris? __result)
    {
        if(__result!=null)DebrisCreated(__result);
    }
    private static void DebrisCreated(Debris __instance)
    {
        if(current?.Committed is not { } source)return;
        pendingDebris.GetValue(__instance,_=>source);
        Mark(__instance.item,source);
    }

    internal static bool IsPending(Item? item)=>item!=null&&pending.TryGetValue(item,out var proof)&&
        item.Stack==proof.Quantity&&item.QualifiedItemId==proof.QualifiedItemId&&!SmapiBatchHook.IsManaged(item);

    internal static PickupState? BeginPickup(Debris debris,Farmer farmer)
    {
        if(pickup==null&&pickupSource==null&&!pendingDebris.TryGetValue(debris,out _)&&
            !IsPending(debris.item))return null;
        var previous=pickup;
        var previousSource=pickupSource;
        pickup=null;
        pickupSource=null;
        HashSet<Item>? before=null;
        try
        {
            if(!Context.IsMainPlayer||!ReferenceEquals(farmer,Game1.player))
                return new(previous,previousSource,null);
            if(debris.item is Item item&&pending.TryGetValue(item,out var proof)&&
                Matches(item,proof.Source)&&item.Stack==proof.Quantity&&
                SmapiItemFingerprint.Compute(item)==proof.Fingerprint)
            {
                pickup=proof;
                pickupSource=proof.Source;
            }
            // An ID-based Debris has no Item yet; its exact object was created in the committed scope.
            else if(debris.item==null&&pendingDebris.TryGetValue(debris,out var source))
                pickupSource=source;
            if(pickupSource!=null)
            {
                HasInventoryCandidates=true;
                before=new HashSet<Item>(farmer.Items.OfType<Item>(),ReferenceEqualityComparer.Instance);
            }
        }
        catch(Exception)
        {
            PerformanceDiagnostics.Increment("host.harvest.supplement.observe_failed");
            pickup=null;
            pickupSource=null;
        }
        return new(previous,previousSource,before);
    }
    internal static void EndPickup(PickupState? state)
    {
        if(state==null)return;
        try
        {
            if(state.PreviousItems!=null&&Game1.player!=null&&pickupSource is { } source)
                foreach(var item in Game1.player.Items.OfType<Item>())
                    if(!state.PreviousItems.Contains(item)&&
                        (pickup==null||item.Stack==pickup.Quantity&&
                            SmapiItemFingerprint.Compute(item)==pickup.Fingerprint)&&Mark(item,source))
                        HasInventoryCandidates=true;
        }
        catch(Exception){PerformanceDiagnostics.Increment("host.harvest.supplement.observe_failed");}
        finally{pickup=state.Previous;pickupSource=state.PreviousSource;}
    }

    internal static void ObserveIncoming(Farmer player,Item item)
    {
        if(current?.Committed==null&&pickupSource==null&&!IsPending(item))return;
        if(!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||item==null||
            player.Items.Any(existing=>ReferenceEquals(existing,item)))return;
        try
        {
            // When pickup clones the Item, attribute it only if its complete physical evidence matches.
            if(pickupSource is { } ground)
            {
                if(pickup==null||item.Stack==pickup.Quantity&&
                    Matches(item,ground)&&SmapiItemFingerprint.Compute(item)==pickup.Fingerprint)
                    Mark(item,ground);
            }
            else if(current?.Committed is { } source)Mark(item,source);
            if(IsPending(item))HasInventoryCandidates=true;
        }
        catch(Exception){PerformanceDiagnostics.Increment("host.harvest.supplement.observe_failed");}
    }

    internal static IReadOnlyList<(int Index,Item Item,Pending Proof)> InventoryCandidates(Farmer player)
    {
        if(!HasInventoryCandidates)return Array.Empty<(int,Item,Pending)>();
        var result=new List<(int,Item,Pending)>();
        for(int i=0;i<player.Items.Count;i++)
            if(player.Items[i] is Item item&&pending.TryGetValue(item,out var proof))
            {
                if(Matches(item,proof.Source)&&item.QualifiedItemId==proof.QualifiedItemId&&item.Stack==proof.Quantity&&
                    SmapiItemFingerprint.Compute(item)==proof.Fingerprint)
                    result.Add((i,item,proof));
                else pending.Remove(item);
            }
        return result;
    }
    internal static void CompleteInventoryCandidates(IEnumerable<Item> items)
    {
        foreach(var item in items)pending.Remove(item);
        HasInventoryCandidates=false;
    }
    internal static void Reset()
    {
        current=null;
        pickup=null;
        pickupSource=null;
        pendingDebris=new();
        pending=new();
        HasInventoryCandidates=false;
    }
}
