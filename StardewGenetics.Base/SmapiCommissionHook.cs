using System.Reflection;
using HarmonyLib;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Quests;
using StardewValley.SpecialOrders;
using StardewValley.SpecialOrders.Objectives;

namespace StardewGenetics.Base;

/// <summary>
/// Alpha R6 育种委托最小 Harmony 接入：
/// 仅在原版日常任务生成后置、特别订单候选刷新、NPC 物品交付、DonateObjective 资格、
/// 特别订单完成更新以及任务/订单文本读取处接入；未命中育种委托时完全保持原版行为。
/// </summary>
internal static class SmapiCommissionHook
{
    private static CommissionRuntime? runtime;
    private static Action<string>? log;

    internal static bool Install(string modId,CommissionRuntime commissionRuntime,Action<string>? warn)
    {
        runtime=commissionRuntime??throw new ArgumentNullException(nameof(commissionRuntime));
        log=warn;
        var harmony=new Harmony(modId);
        var patched=new List<MethodInfo>();
        try
        {
            var daily=AccessTools.Method(typeof(Utility),nameof(Utility.getQuestOfTheDay),Type.EmptyTypes);
            if(!IsDeclaredPatchable(daily,typeof(Utility)))
                return Failure(harmony,modId,patched,"Utility.getQuestOfTheDay is unavailable.");
            patched.Add(daily!);
            harmony.Patch(daily!,postfix:new HarmonyMethod(Require(nameof(DailyQuestPostfix))));

            var refreshDaily=AccessTools.Method(typeof(Game1),nameof(Game1.RefreshQuestOfTheDay),Type.EmptyTypes);
            if(!IsDeclaredPatchable(refreshDaily,typeof(Game1)))
                return Failure(harmony,modId,patched,"Game1.RefreshQuestOfTheDay is unavailable.");
            patched.Add(refreshDaily!);
            harmony.Patch(refreshDaily!,postfix:new HarmonyMethod(Require(nameof(RefreshDailyPostfix))));

            var refresh=AccessTools.Method(typeof(SpecialOrder),nameof(SpecialOrder.UpdateAvailableSpecialOrders),
                new[]{typeof(string),typeof(bool)});
            if(!IsDeclaredPatchable(refresh,typeof(SpecialOrder)))
                return Failure(harmony,modId,patched,"SpecialOrder.UpdateAvailableSpecialOrders is unavailable.");
            patched.Add(refresh!);
            harmony.Patch(refresh!,prefix:new HarmonyMethod(Require(nameof(SpecialOrderRefreshPrefix)))
            {
                priority=Priority.Low
            },postfix:new HarmonyMethod(Require(nameof(SpecialOrderRefreshPostfix))));

            var create=AccessTools.Method(typeof(SpecialOrder),nameof(SpecialOrder.GetSpecialOrder),
                new[]{typeof(string),typeof(int?)});
            if(!IsDeclaredPatchable(create,typeof(SpecialOrder)))
                return Failure(harmony,modId,patched,"SpecialOrder.GetSpecialOrder is unavailable.");
            patched.Add(create!);
            harmony.Patch(create!,postfix:new HarmonyMethod(Require(nameof(SpecialOrderCreatedPostfix))));

            var npcOffer=AccessTools.Method(typeof(NPC),nameof(NPC.tryToReceiveActiveObject),
                new[]{typeof(Farmer),typeof(bool)});
            if(!IsDeclaredPatchable(npcOffer,typeof(NPC)))
                return Failure(harmony,modId,patched,"NPC.tryToReceiveActiveObject is unavailable.");
            patched.Add(npcOffer!);
            harmony.Patch(npcOffer!,prefix:new HarmonyMethod(Require(nameof(NpcOfferPrefix)))
            {
                priority=Priority.High
            });

            var donate=AccessTools.Method(typeof(DonateObjective),nameof(DonateObjective.IsValidItem),
                new[]{typeof(Item)});
            if(!IsDeclaredPatchable(donate,typeof(DonateObjective)))
                return Failure(harmony,modId,patched,"DonateObjective.IsValidItem is unavailable.");
            patched.Add(donate!);
            harmony.Patch(donate!,prefix:new HarmonyMethod(Require(nameof(DonateValidityPrefix))));

            var update=AccessTools.Method(typeof(SpecialOrder),nameof(SpecialOrder.Update),Type.EmptyTypes);
            if(!IsDeclaredPatchable(update,typeof(SpecialOrder)))
                return Failure(harmony,modId,patched,"SpecialOrder.Update is unavailable.");
            patched.Add(update!);
            harmony.Patch(update!,prefix:new HarmonyMethod(Require(nameof(SpecialOrderUpdatePrefix)))
            {
                priority=Priority.High
            });

            var questTitle=AccessTools.PropertyGetter(typeof(Quest),nameof(Quest.questTitle));
            var questDescription=AccessTools.PropertyGetter(typeof(Quest),nameof(Quest.questDescription));
            var questObjective=AccessTools.PropertyGetter(typeof(Quest),nameof(Quest.currentObjective));
            if(!IsDeclaredPatchable(questTitle,typeof(Quest))||
                !IsDeclaredPatchable(questDescription,typeof(Quest))||
                !IsDeclaredPatchable(questObjective,typeof(Quest)))
                return Failure(harmony,modId,patched,"Quest text getters are unavailable.");
            patched.Add(questTitle!);
            harmony.Patch(questTitle!,postfix:new HarmonyMethod(Require(nameof(QuestTitlePostfix))));
            patched.Add(questDescription!);
            harmony.Patch(questDescription!,postfix:new HarmonyMethod(Require(nameof(QuestDescriptionPostfix))));
            patched.Add(questObjective!);
            harmony.Patch(questObjective!,postfix:new HarmonyMethod(Require(nameof(QuestObjectivePostfix))));

            var orderName=AccessTools.Method(typeof(SpecialOrder),nameof(SpecialOrder.GetName),Type.EmptyTypes);
            var orderDescription=AccessTools.Method(typeof(SpecialOrder),nameof(SpecialOrder.GetDescription),Type.EmptyTypes);
            var orderObjectives=AccessTools.Method(typeof(SpecialOrder),nameof(SpecialOrder.GetObjectiveDescriptions),Type.EmptyTypes);
            if(!IsDeclaredPatchable(orderName,typeof(SpecialOrder))||
                !IsDeclaredPatchable(orderDescription,typeof(SpecialOrder))||
                !IsDeclaredPatchable(orderObjectives,typeof(SpecialOrder)))
                return Failure(harmony,modId,patched,"SpecialOrder text methods are unavailable.");
            patched.Add(orderName!);
            harmony.Patch(orderName!,postfix:new HarmonyMethod(Require(nameof(SpecialOrderNamePostfix))));
            patched.Add(orderDescription!);
            harmony.Patch(orderDescription!,postfix:new HarmonyMethod(Require(nameof(SpecialOrderDescriptionPostfix))));
            patched.Add(orderObjectives!);
            harmony.Patch(orderObjectives!,postfix:new HarmonyMethod(Require(nameof(SpecialOrderObjectivesPostfix))));

            var boardClick=AccessTools.Method(typeof(Billboard),nameof(Billboard.receiveLeftClick),
                new[]{typeof(int),typeof(int),typeof(bool)});
            if(!IsDeclaredPatchable(boardClick,typeof(Billboard)))
                return Failure(harmony,modId,patched,"Billboard.receiveLeftClick is unavailable.");
            patched.Add(boardClick!);
            harmony.Patch(boardClick!,postfix:new HarmonyMethod(Require(nameof(BillboardAcceptPostfix))));

            runtime.SetHooksInstalled(true);
            return true;
        }
        catch(Exception ex)
        {
            runtime.SetHooksInstalled(false);
            UnpatchInstalled(harmony,modId,patched);
            warn?.Invoke($"Base breeding commission hook installation failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static bool Failure(Harmony harmony,string modId,List<MethodInfo> patched,string message)
    {
        runtime?.SetHooksInstalled(false);
        UnpatchInstalled(harmony,modId,patched);
        log?.Invoke("Base breeding commission hook unavailable: "+message+" Commissions stay disabled.");
        return false;
    }

    private static bool IsDeclaredPatchable(MethodInfo? method,Type declaringType)
        =>method!=null&&method.DeclaringType==declaringType&&
          !method.IsAbstract&&!method.ContainsGenericParameters;

    private static void UnpatchInstalled(Harmony harmony,string modId,IEnumerable<MethodInfo> patched)
    {
        foreach(var method in patched.Distinct())
        {
            try{harmony.Unpatch(method,HarmonyPatchType.All,modId);}
            catch{}
        }
    }

    private static MethodInfo Require(string name)=>
        typeof(SmapiCommissionHook).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)
        ??throw new MissingMethodException(nameof(SmapiCommissionHook),name);

    private static void LogSafe(Exception ex,string scope)
    {
        try{log?.Invoke($"Base breeding commission {scope} failed safely: {ex.GetType().Name}");}
        catch{}
    }

    private static void DailyQuestPostfix(ref Quest? __result)
    {
        var current=runtime;
        if(current==null)return;
        try{__result=current.OfferDailyCommission(__result);}
        catch(Exception ex){LogSafe(ex,"daily generation");}
    }

    private static void RefreshDailyPostfix()
    {
        var current=runtime;
        if(current==null)return;
        try{current.OfferFestivalDailyCommission();}
        catch(Exception ex){LogSafe(ex,"festival daily generation");}
    }

    private static void BillboardAcceptPostfix()
    {
        var current=runtime;
        if(current==null)return;
        try{current.ApplyAcceptedNormalCommissionDeadline(Game1.questOfTheDay);}
        catch(Exception ex){LogSafe(ex,"daily commission deadline");}
    }

    private static void SpecialOrderRefreshPrefix(string orderType,bool forceRefresh,
        out CommissionRefreshObservation? __state)
    {
        __state=null;
        var current=runtime;
        if(current==null||!string.Equals(orderType,"",StringComparison.Ordinal))return;
        try{__state=current.ObserveSpecialOrderRefresh(forceRefresh);}
        catch(Exception ex){LogSafe(ex,"special order refresh observation");}
    }

    private static void SpecialOrderRefreshPostfix(CommissionRefreshObservation? __state)
    {
        var current=runtime;
        if(current==null||__state==null)return;
        try{current.InjectSpecialOrderCandidate(__state);}
        catch(Exception ex){LogSafe(ex,"special order candidate injection");}
    }

    private static void SpecialOrderCreatedPostfix(SpecialOrder? __result)
    {
        var current=runtime;
        if(current==null)return;
        try{current.OnSpecialOrderCreated(__result);}
        catch(Exception ex){LogSafe(ex,"special order metadata");}
    }

    private static bool NpcOfferPrefix(NPC __instance,Farmer who,bool probe,ref bool __result)
    {
        var current=runtime;
        if(current==null)return true;
        try{return !current.HandleNpcItemOffer(__instance,who,probe,ref __result);}
        catch(Exception ex){LogSafe(ex,"NPC delivery");__result=false;return true;}
    }

    private static bool DonateValidityPrefix(DonateObjective __instance,Item item,ref bool __result)
    {
        var current=runtime;
        if(current==null)return true;
        try
        {
            if(!current.HandleDonateValidity(__instance,item,out bool valid))return true;
            __result=valid;
            return false;
        }
        catch(Exception ex){LogSafe(ex,"donation validity");return true;}
    }

    private static bool SpecialOrderUpdatePrefix(SpecialOrder __instance)
    {
        var current=runtime;
        if(current==null)return true;
        try
        {
            if(current.ProcessCompletedOrder(__instance))return true;
            CommissionRuntime.ReleaseDonateMutex(__instance);
            return false;
        }
        catch(Exception ex){LogSafe(ex,"special order update");return true;}
    }

    private static void QuestTitlePostfix(Quest __instance,ref string __result)
    {
        try{var value=runtime?.FormatQuestTitle(__instance);if(value!=null)__result=value;}
        catch(Exception ex){LogSafe(ex,"quest title");}
    }

    private static void QuestDescriptionPostfix(Quest __instance,ref string __result)
    {
        try{var value=runtime?.FormatQuestDescription(__instance);if(value!=null)__result=value;}
        catch(Exception ex){LogSafe(ex,"quest description");}
    }

    private static void QuestObjectivePostfix(Quest __instance,ref string __result)
    {
        try{var value=runtime?.FormatQuestObjective(__instance);if(value!=null)__result=value;}
        catch(Exception ex){LogSafe(ex,"quest objective");}
    }

    private static void SpecialOrderNamePostfix(SpecialOrder __instance,ref string __result)
    {
        try{var value=runtime?.FormatSpecialOrderName(__instance);if(value!=null)__result=value;}
        catch(Exception ex){LogSafe(ex,"order name");}
    }

    private static void SpecialOrderDescriptionPostfix(SpecialOrder __instance,ref string __result)
    {
        try{var value=runtime?.FormatSpecialOrderDescription(__instance);if(value!=null)__result=value;}
        catch(Exception ex){LogSafe(ex,"order description");}
    }

    private static void SpecialOrderObjectivesPostfix(SpecialOrder __instance,ref List<string> __result)
    {
        try{var value=runtime?.FormatSpecialOrderObjectives(__instance);if(value!=null)__result=value;}
        catch(Exception ex){LogSafe(ex,"order objectives");}
    }
}
