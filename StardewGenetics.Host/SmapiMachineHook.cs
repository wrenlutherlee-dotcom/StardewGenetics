using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.Objects;

namespace StardewGenetics.Host;

/// <summary>
/// 拦截受管理遗传材料进入原版机器的消耗路径：输入消耗统一经宿主联合事务，
/// 种子制造机正常种子产物按已注册克隆规则绑定；不可证明的路径阻止原版绕过。
/// </summary>
internal static class SmapiMachineHook
{
    internal sealed record MachinePrestate(
        StardewValley.Object? Held,int MinutesUntilReady,bool Ready,Item? LastInput,
        string? LastRule,bool ShowNextIndex,int ParentSheetIndex,Microsoft.Xna.Framework.Vector2 Scale,
        int ShakeTimer);

    internal sealed class MachineScope
    {
        internal MachineScope(StardewValley.Object machine,Farmer who,Item input,int index)
        {
            Machine=machine;Who=who;Input=input;Index=index;
            Before=new MachinePrestate(machine.heldObject?.Value,machine.MinutesUntilReady,
                machine.readyForHarvest.Value,machine.lastInputItem?.Value,
                machine.lastOutputRuleId?.Value,machine.showNextIndex.Value,
                machine.ParentSheetIndex,machine.scale,machine.shakeTimer);
        }
        internal StardewValley.Object Machine {get;}
        internal Farmer Who {get;}
        internal Item Input {get;}
        internal int Index {get;}
        internal MachinePrestate Before {get;}
        internal bool Consumed;
        internal bool Failed;
    }

    internal sealed class MachineDropState
    {
        internal MachineScope? Scope;
    }

    [ThreadStatic] private static MachineScope? active;
    private static Func<StardewValley.Object,Farmer,Item,int,int,bool>? consume;
    private static Func<Item,bool>? track;
    private static Func<bool>? ordinaryInterceptionAvailable;
    private static Action<string>? log;
    private static Action? uncertain;

    internal static void Install(Harmony harmony,
        Func<StardewValley.Object,Farmer,Item,int,int,bool> executeConsumption,
        Action<string>? report,Func<Item,bool>? shouldTrack=null,Action? onUncertain=null,
        Func<bool>? ordinaryAvailable=null)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        consume=executeConsumption??throw new ArgumentNullException(nameof(executeConsumption));
        log=report;track=shouldTrack;uncertain=onUncertain;
        ordinaryInterceptionAvailable=ordinaryAvailable;
        var drop=SmapiHarmonyTargets.Declared(typeof(StardewValley.Object),nameof(StardewValley.Object.performObjectDropInAction),
            new[]{typeof(Item),typeof(bool),typeof(Farmer),typeof(bool)});
        var take=SmapiHarmonyTargets.Declared(typeof(StardewValley.Object),nameof(StardewValley.Object.ConsumeInventoryItem),
            new[]{typeof(Farmer),typeof(Item),typeof(int)});
        var place=SmapiHarmonyTargets.Declared(typeof(StardewValley.Object),nameof(StardewValley.Object.PlaceInMachine),
            new[]{typeof(StardewValley.GameData.Machines.MachineData),typeof(Item),typeof(bool),
                typeof(Farmer),typeof(bool),typeof(bool)});
        harmony.Patch(drop,
            prefix:new HarmonyMethod(typeof(SmapiMachineHook),nameof(DropInPrefix)),
            postfix:new HarmonyMethod(typeof(SmapiMachineHook),nameof(DropInPostfix)));
        harmony.Patch(take,prefix:new HarmonyMethod(typeof(SmapiMachineHook),nameof(ConsumePrefix)));
        harmony.Patch(place,prefix:new HarmonyMethod(typeof(SmapiMachineHook),nameof(PlacePrefix)));
    }

    private static bool Tracked(Item? item)
        =>item!=null&&(SmapiBatchHook.IsManaged(item)||
            (track?.Invoke(item)==true&&ordinaryInterceptionAvailable?.Invoke()!=false));

    private static int FindPlayerSlot(Farmer player,Item item)
    {
        if(player?.Items==null)return -1;
        for(int i=0;i<player.Items.Count;i++)
            if(ReferenceEquals(player.Items[i],item))return i;
        return -1;
    }

    private static bool DropInPrefix(StardewValley.Object __instance,Item dropInItem,bool probe,
        Farmer who,bool returnFalseIfItemConsumed,ref bool __result,out MachineDropState? __state)
    {
        __state=null;
        if(probe||!Tracked(dropInItem)||__instance is IndoorPot or Chest)return true;
        if(__instance.GetMachineData()==null&&__instance.QualifiedItemId!="(BC)25"&&
            __instance is not WoodChipper)return true;
        if(!Context.IsMainPlayer||who==null||!ReferenceEquals(who,Game1.player))
        {
            __result=false;
            log?.Invoke($"Managed machine input blocked outside host player: {dropInItem.QualifiedItemId}.");
            return false;
        }
        int index=FindPlayerSlot(who,dropInItem);
        if(index<0)
        {
            __result=false;
            log?.Invoke($"Managed machine input has no proven player source slot: {dropInItem.QualifiedItemId}.");
            return false;
        }
        var scope=new MachineScope(__instance,who,dropInItem,index);
        __state=new MachineDropState{Scope=scope};
        active=scope;
        return true;
    }

    private static void DropInPostfix(MachineDropState? __state,StardewValley.Object __instance,ref bool __result)
    {
        var scope=__state?.Scope;
        if(scope==null)return;
        if(ReferenceEquals(active,scope))active=null;
        if(scope.Consumed)return;
        bool changed=scope.Failed||!SameMachineState(scope.Before,__instance);
        if(!changed)return;
        if(!Restore(scope.Before,__instance))
        {
            log?.Invoke("Machine input rollback could not be proven; host writes require recovery.");
            scope.Failed=true;
            uncertain?.Invoke();
        }
        __result=false;
    }

    private static bool PlacePrefix(Item inputItem)
    {
        if(!Tracked(inputItem))return true;
        if(active!=null&&ReferenceEquals(active.Input,inputItem))return true;
        log?.Invoke("Managed machine input blocked without an active host transaction scope.");
        return false;
    }

    private static bool ConsumePrefix(Farmer who,Item drop_in,int amount)
    {
        var scope=active;
        if(scope==null||!ReferenceEquals(scope.Who,who)||!ReferenceEquals(scope.Input,drop_in))
        {
            if(Tracked(drop_in))
            {
                log?.Invoke("Managed inventory consumption blocked outside a tracked machine transaction.");
                return false;
            }
            return true;
        }
        bool result=false;
        try{result=consume?.Invoke(scope.Machine,who,drop_in,scope.Index,amount)??false;}
        catch(Exception ex){log?.Invoke($"Managed machine consumption failed: {ex.Message}");}
        if(result)scope.Consumed=true;
        else scope.Failed=true;
        return false;
    }

    private static bool SameMachineState(MachinePrestate before,StardewValley.Object machine)
        =>ReferenceEquals(before.Held,machine.heldObject?.Value)&&
            before.MinutesUntilReady==machine.MinutesUntilReady&&
            before.Ready==machine.readyForHarvest.Value&&
            ReferenceEquals(before.LastInput,machine.lastInputItem?.Value)&&
            before.LastRule==machine.lastOutputRuleId?.Value&&
            before.ShowNextIndex==machine.showNextIndex.Value;

    private static bool Restore(MachinePrestate before,StardewValley.Object machine)
    {
        try
        {
            if(!ReferenceEquals(before.Held,machine.heldObject?.Value))machine.heldObject!.Value=before.Held;
            machine.MinutesUntilReady=before.MinutesUntilReady;
            machine.readyForHarvest!.Value=before.Ready;
            if(!ReferenceEquals(before.LastInput,machine.lastInputItem?.Value))machine.lastInputItem!.Value=before.LastInput;
            if(before.LastRule!=machine.lastOutputRuleId?.Value)machine.lastOutputRuleId!.Value=before.LastRule;
            if(before.ShowNextIndex!=machine.showNextIndex.Value)machine.showNextIndex!.Value=before.ShowNextIndex;
            if(before.ParentSheetIndex!=machine.ParentSheetIndex)machine.ParentSheetIndex=before.ParentSheetIndex;
            machine.scale=before.Scale;
            machine.shakeTimer=before.ShakeTimer;
            return SameMachineState(before,machine);
        }
        catch{return false;}
    }
}
