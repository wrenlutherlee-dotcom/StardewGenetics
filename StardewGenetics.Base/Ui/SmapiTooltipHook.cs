using HarmonyLib;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Base;

/// <summary>记录最近由原版悬停绘制逻辑指向的物品；用于详情快捷键入口，不修改游戏实体。</summary>
internal sealed class HoverTracker
{
    internal Item? Item {get;private set;}
    private long tick;

    internal void Set(Item? item)
    {
        if(item==null)return;
        Item=item;
        tick=Environment.TickCount64;
    }

    internal void Clear()
    {
        Item=null;
        tick=0;
    }

    internal Item? Recent(int maximumAgeMilliseconds=800)
    {
        if(Item==null)return null;
        return Environment.TickCount64-tick<=maximumAgeMilliseconds?Item:null;
    }
}

/// <summary>
/// Base 侧 Harmony UI 补丁：仅在物品描述悬停文本追加过滤后的遗传摘要，并记录最近悬停物品；
/// 不接管物品、库存、作物或遗传事务，与 Host 现有补丁职责分离。
/// </summary>
internal static class SmapiTooltipHook
{
    private static Func<Item,string?>? suffixProvider;
    private static HoverTracker? hoverTracker;

    internal static bool Install(string modId,Func<Item,string?> provider,HoverTracker tracker,Action<string>? log)
    {
        suffixProvider=provider;
        hoverTracker=tracker;
        try
        {
            var harmony=new Harmony(modId);
            int patches=0;
            var description=AccessTools.Method(typeof(StardewValley.Object),"getDescription");
            if(description!=null)
            {
                harmony.Patch(description,postfix:new HarmonyMethod(
                    typeof(SmapiTooltipHook).GetMethod(nameof(DescriptionPostfix),
                        System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)));
                patches++;
            }
            var hoverPrefix=new HarmonyMethod(typeof(SmapiTooltipHook).GetMethod(nameof(HoverPrefix),
                System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic));
            foreach(var method in typeof(IClickableMenu).GetMethods(
                System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic|
                System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.Instance))
            {
                if(method.Name is not ("drawHoverText" or "drawToolTip"))continue;
                if(!method.GetParameters().Any(parameter=>
                    parameter.ParameterType==typeof(Item)&&parameter.Name=="hoveredItem"))continue;
                harmony.Patch(method,prefix:hoverPrefix);
                patches++;
            }
            if(patches<2)
            {
                log?.Invoke($"Base tooltip hook installed with limited targets ({patches}); item tooltip support may be unavailable.");
                return false;
            }
            return true;
        }
        catch(Exception ex)
        {
            log?.Invoke($"Base tooltip hook installation failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static void DescriptionPostfix(StardewValley.Object __instance,ref string __result)
    {
        if(suffixProvider==null)return;
        try
        {
            var suffix=suffixProvider(__instance);
            if(string.IsNullOrWhiteSpace(suffix))return;
            __result=string.IsNullOrEmpty(__result)?suffix:__result+"\n"+suffix;
        }
        catch(Exception)
        {
        }
    }

    private static void HoverPrefix(Item hoveredItem)
    {
        if(hoveredItem!=null)hoverTracker?.Set(hoveredItem);
    }
}
