using System.Reflection;
using HarmonyLib;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Base;

/// <summary>
/// Base 侧 Harmony UI 补丁：仅在物品描述悬停文本追加过滤后的遗传摘要，并记录最近悬停物品；
/// 不接管物品、库存、作物或遗传事务，与 Host 现有补丁职责分离。
/// </summary>
internal static class SmapiTooltipHook
{
    private static Func<Item,string?>? suffixProvider;
    private static HoverTracker? hoverTracker;
    private static Func<bool>? summaryModifier;
    private static Action<string>? diagnosticLog;
    private static bool modifierFailureLogged;
    private static bool renderFailureLogged;

    internal static bool Install(string modId,Func<Item,string?> provider,HoverTracker tracker,Action<string>? log,
        Func<bool>? modifierDown=null)
    {
        suffixProvider=provider;
        hoverTracker=tracker;
        summaryModifier=modifierDown;
        diagnosticLog=log;
        modifierFailureLogged=false;
        renderFailureLogged=false;
        var harmony=new Harmony(modId);
        var patched=new List<MethodInfo>();
        try
        {
            int patches=0;
            var description=AccessTools.Method(typeof(StardewValley.Object),"getDescription",Type.EmptyTypes);
            if(IsDeclaredPatchable(description,typeof(StardewValley.Object)))
            {
                var method=typeof(SmapiTooltipHook).GetMethod(nameof(DescriptionPostfix),
                    BindingFlags.Static|BindingFlags.NonPublic)
                    ??throw new MissingMethodException(nameof(SmapiTooltipHook),nameof(DescriptionPostfix));
                patched.Add(description!);
                harmony.Patch(description!,postfix:new HarmonyMethod(method));
                patches++;
            }
            var hoverMethod=typeof(SmapiTooltipHook).GetMethod(nameof(HoverPrefix),
                BindingFlags.Static|BindingFlags.NonPublic)
                ??throw new MissingMethodException(nameof(SmapiTooltipHook),nameof(HoverPrefix));
            var hoverPrefix=new HarmonyMethod(hoverMethod);
            foreach(var method in typeof(IClickableMenu).GetMethods(
                BindingFlags.Public|BindingFlags.NonPublic|
                BindingFlags.Static|BindingFlags.Instance))
            {
                if(method.Name is not ("drawHoverText" or "drawToolTip"))continue;
                if(!IsDeclaredPatchable(method,typeof(IClickableMenu)))continue;
                if(!method.GetParameters().Any(parameter=>
                    parameter.ParameterType==typeof(Item)&&parameter.Name=="hoveredItem"))continue;
                patched.Add(method);
                harmony.Patch(method,prefix:hoverPrefix);
                patches++;
            }
            if(patches<2)
            {
                UnpatchInstalled(harmony,modId,patched);
                log?.Invoke($"Base tooltip hook installed with limited targets ({patches}); item tooltip support may be unavailable.");
                return false;
            }
            return true;
        }
        catch(Exception ex)
        {
            UnpatchInstalled(harmony,modId,patched);
            log?.Invoke($"Base tooltip hook installation failed: {ex.GetType().Name}: {ex.Message}");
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

    private static bool ModifierDown()
    {
        var probe=summaryModifier;
        if(probe==null)return false;
        try
        {
            bool down=probe();
            modifierFailureLogged=false;
            return down;
        }
        catch(Exception ex)
        {
            if(!modifierFailureLogged)
            {
                modifierFailureLogged=true;
                diagnosticLog?.Invoke($"Base tooltip modifier input could not be recognized: {ex.GetType().Name}: {ex.Message}");
            }
            return false;
        }
    }

    private static void DescriptionPostfix(StardewValley.Object __instance,ref string __result)
    {
        if(suffixProvider==null||!ModifierDown())return;
        try
        {
            var suffix=suffixProvider(__instance);
            if(string.IsNullOrWhiteSpace(suffix))return;
            __result=string.IsNullOrEmpty(__result)?suffix:__result+"\n"+suffix;
        }
        catch(Exception ex)
        {
            if(!renderFailureLogged)
            {
                renderFailureLogged=true;
                diagnosticLog?.Invoke($"Base genetic tooltip could not be rendered: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }

    private static void HoverPrefix(Item hoveredItem)
    {
        if(hoveredItem!=null)hoverTracker?.Set(hoveredItem);
    }
}
