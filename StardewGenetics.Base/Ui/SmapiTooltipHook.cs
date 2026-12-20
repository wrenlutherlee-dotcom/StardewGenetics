using System.Reflection;
using HarmonyLib;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Base;

/// <summary>
/// Base 侧 Harmony UI 补丁：仅记录最近悬停物品引用供遗传检视目标解析，不向物品描述追加 Shift 摘要、
/// 不接管物品、库存、作物或遗传事务，与 Host 现有补丁职责分离。
/// 世界已种植作物的 Shift 遗传摘要由 <see cref="WorldCropTooltipRuntime"/> 基于 SMAPI 输入与世界坐标处理。
/// </summary>
internal static class SmapiTooltipHook
{
    private static HoverTracker? hoverTracker;

    internal static bool Install(string modId,HoverTracker tracker,Action<string>? log)
    {
        hoverTracker=tracker;
        var harmony=new Harmony(modId);
        var patched=new List<MethodInfo>();
        try
        {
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
            }
            if(patched.Count==0)
            {
                log?.Invoke("Base hover tracking hook installed with limited targets (0); Genetic inspection hovered-item tracking may be unavailable.");
                return false;
            }
            return true;
        }
        catch(Exception ex)
        {
            UnpatchInstalled(harmony,modId,patched);
            log?.Invoke($"Base hover tracking hook installation failed: {ex.GetType().Name}: {ex.Message}");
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

    private static void HoverPrefix(Item hoveredItem)
    {
        if(hoveredItem!=null)hoverTracker?.Set(hoveredItem);
    }
}
