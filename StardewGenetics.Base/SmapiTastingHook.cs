using System.Reflection;
using HarmonyLib;
using StardewValley;

namespace StardewGenetics.Base;

/// <summary>
/// Base 的品鉴观测 Harmony 补丁：
/// 仅在 Host 现有 eatHeldObject 消耗/原版食用补丁之前捕获只读快照，并在原版食用调用返回后确认消耗并完成品鉴展示；
/// doneEating 钩子仅记录完成事件诊断，不阻断或重复品鉴；
/// 不修改物品、库存、生命、体力或 Buff，不重复结算原版效果，不与 Host 消耗事务竞争写入。
/// </summary>
internal static class SmapiTastingHook
{
    private static TastingRuntime? runtime;
    private static Action<string>? log;

    internal static bool Install(string modId,TastingRuntime tastingRuntime,Action<string>? warn)
    {
        runtime=tastingRuntime;
        log=warn;
        var harmony=new Harmony(modId);
        var patched=new List<MethodInfo>();
        try
        {
            var eat=AccessTools.Method(typeof(Farmer),nameof(Farmer.eatHeldObject),Type.EmptyTypes);
            var done=AccessTools.Method(typeof(Farmer),nameof(Farmer.doneEating),Type.EmptyTypes);
            if(!IsDeclaredPatchable(eat,typeof(Farmer))||!IsDeclaredPatchable(done,typeof(Farmer)))
            {
                warn?.Invoke("Base tasting hook targets are unavailable; tasting observation is disabled.");
                return false;
            }
            var prefix=new HarmonyMethod(Require(nameof(EatHeldObjectPrefix)))
            {
                priority=Priority.First
            };
            var postfix=new HarmonyMethod(Require(nameof(EatHeldObjectPostfix)));
            var finalizer=new HarmonyMethod(Require(nameof(EatHeldObjectFinalizer)));
            patched.Add(eat!);
            harmony.Patch(eat!,prefix:prefix,postfix:postfix,finalizer:finalizer);
            patched.Add(done!);
            harmony.Patch(done!,postfix:new HarmonyMethod(Require(nameof(DoneEatingPostfix))));
            return true;
        }
        catch(Exception ex)
        {
            UnpatchInstalled(harmony,modId,patched);
            warn?.Invoke($"Base tasting hook installation failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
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
        typeof(SmapiTastingHook).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)
        ??throw new MissingMethodException(nameof(SmapiTastingHook),name);

    [HarmonyPriority(Priority.First)]
    private static void EatHeldObjectPrefix(Farmer __instance,out TastingEatCallState? __state)
    {
        __state=null;
        var current=runtime;
        if(current==null||__instance==null)return;
        try
        {
            __state=current.CaptureBeforeEating(__instance);
        }
        catch(Exception ex)
        {
            current.Pending.Cancel();
            log?.Invoke($"Base tasting pre-eat snapshot failed safely: {ex.GetType().Name}");
        }
    }

    private static void EatHeldObjectPostfix(Farmer __instance,TastingEatCallState? __state)
    {
        if(__state==null)return;
        var current=runtime;
        if(current==null)
        {
            __state.Completed=true;
            return;
        }
        try
        {
            current.OnEatingCallReturned(__instance,__state);
        }
        catch(Exception ex)
        {
            __state.Completed=true;
            current.Pending.Cancel();
            log?.Invoke($"Base tasting post-eat observation failed safely: {ex.GetType().Name}");
        }
    }

    private static Exception? EatHeldObjectFinalizer(Exception? __exception,TastingEatCallState? __state)
    {
        if(__exception!=null||__state!=null&&!__state.Completed)
        {
            try
            {
                if(__exception!=null)
                {
                    if(__state!=null)__state.Completed=true;
                    runtime?.OnEatingCallAborted(null);
                }
                else runtime?.OnEatingCallAborted(__state);
            }
            catch(Exception)
            {
            }
        }
        return __exception;
    }

    private static void DoneEatingPostfix(Farmer __instance)
    {
        var current=runtime;
        if(current==null||__instance==null)return;
        try
        {
            current.OnEatingCompleted(__instance);
        }
        catch(Exception ex)
        {
            log?.Invoke($"Base tasting completion observation failed safely: {ex.GetType().Name}");
        }
    }
}
