using System.Reflection;
using System.Text;
using HarmonyLib;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Base;

/// <summary>
/// 只在原版最终文字悬停绘制入口追加遗传摘要。直接以引用传递正文，
/// 让原版使用追加后的正文计算尺寸并绘制；不修改原始描述、物品或遗传事务。
/// </summary>
internal static class SmapiTooltipHook
{
    private static HoverTracker? hoverTracker;
    private static Func<Item,string?>? suffixProvider;
    private static Func<Item?>? inventoryHoverProvider;
    private static Action<string>? diagnosticLog;
    private static Action<string>? traceLog;
    private static bool renderFailureLogged;
    private static readonly HashSet<string> loggedBoundItemIds=new(StringComparer.Ordinal);

    internal static bool Install(string modId,HoverTracker tracker,Func<Item,string?> provider,
        Func<Item?> resolveInventoryHover,Action<string>? log,Action<string>? trace)
    {
        hoverTracker=tracker;
        suffixProvider=provider;
        inventoryHoverProvider=resolveInventoryHover;
        diagnosticLog=log;
        traceLog=trace;
        renderFailureLogged=false;
        loggedBoundItemIds.Clear();
        var harmony=new Harmony(modId);
        var patched=new List<MethodInfo>();
        try
        {
            var prefix=typeof(SmapiTooltipHook).GetMethod(nameof(HoverPrefix),
                BindingFlags.Static|BindingFlags.NonPublic)
                ??throw new MissingMethodException(nameof(SmapiTooltipHook),nameof(HoverPrefix));
            var hoverPrefix=new HarmonyMethod(prefix){priority=Priority.Last};
            foreach(var method in typeof(IClickableMenu).GetMethods(
                BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly))
            {
                // drawToolTip and the string overload of drawHoverText forward to this
                // StringBuilder overload, which measures and renders the actual body.
                if(method.Name!="drawHoverText"||!IsDeclaredPatchable(method,typeof(IClickableMenu))||
                    method.ReturnType!=typeof(void))continue;
                var parameters=method.GetParameters();
                if(!parameters.Any(parameter=>parameter.Name=="text"&&
                    parameter.ParameterType==typeof(StringBuilder))||
                    !parameters.Any(parameter=>parameter.Name=="hoveredItem"&&
                        parameter.ParameterType==typeof(Item)))continue;
                patched.Add(method);
                harmony.Patch(method,prefix:hoverPrefix);
            }
            if(patched.Count==0)
            {
                UnpatchInstalled(harmony,modId,patched);
                log?.Invoke("Base genetic item hover hook could not find the final StringBuilder tooltip renderer.");
                return false;
            }
            if(patched.Any(method=>Harmony.GetPatchInfo(method)?.Prefixes.Any(patch=>
                patch.owner==modId&&patch.PatchMethod==prefix)!=true))
                throw new InvalidOperationException("Base genetic item hover prefix was not registered on every selected renderer.");
            trace?.Invoke($"Base genetic item hover: installed {patched.Count} final StringBuilder tooltip renderer(s).");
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

    private static void HoverPrefix(ref StringBuilder text,Item? hoveredItem)
    {
        try
        {
            var body=text?.ToString();
            if(hoveredItem==null&&!string.IsNullOrWhiteSpace(body))
            {
                // Third-party text-only calls must match the description of a live,
                // currently hovered inventory slot. Do not guess from the held item.
                var candidate=inventoryHoverProvider?.Invoke();
                if(candidate!=null&&GeneticTooltipRules.MatchesDescription(body,candidate.getDescription()))
                    hoveredItem=candidate;
            }
            if(hoveredItem==null)return;
            hoverTracker?.Set(hoveredItem,Game1.getMouseX(),Game1.getMouseY());
            var suffix=suffixProvider?.Invoke(hoveredItem);
            var combined=GeneticTooltipRules.AppendSummary(body,suffix);
            if(loggedBoundItemIds.Count<32&&
                (hoveredItem.modData.ContainsKey(TastingContract.MaterialBindingKey)||
                    hoveredItem.modData.ContainsKey(TastingContract.CarrierBindingKey))&&
                loggedBoundItemIds.Add(hoveredItem.QualifiedItemId))
            {
                traceLog?.Invoke($"Base genetic item hover: reached renderer for {hoveredItem.QualifiedItemId}; summary length={suffix?.Length??0}, body length={body?.Length??0}->{combined.Length}.");
            }
            if(string.IsNullOrWhiteSpace(suffix))return;
            if(string.Equals(body,combined,StringComparison.Ordinal))return;
            // The game's string overload can reuse a shared StringBuilder. Replace the
            // actual final render parameter, never mutate that shared builder.
            text=new StringBuilder(combined);
        }
        catch(Exception ex)
        {
            if(!renderFailureLogged)
            {
                renderFailureLogged=true;
                diagnosticLog?.Invoke($"Base genetic hover text unavailable: {ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
