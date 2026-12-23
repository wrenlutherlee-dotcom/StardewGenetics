using System.Reflection;
using System.Text;
using HarmonyLib;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Base;

/// <summary>
/// Base 侧 Harmony UI 补丁：仅向实际悬停绘制文本追加经过过滤的遗传摘要，并跟踪悬停引用供详情检视。
/// 不修改物品原始描述、库存、作物或遗传事务；世界作物摘要由 <see cref="WorldCropTooltipRuntime"/> 负责。
/// </summary>
internal static class SmapiTooltipHook
{
    private static HoverTracker? hoverTracker;
    private static Func<Item,string?>? suffixProvider;
    private static Action<string>? diagnosticLog;
    private static bool renderFailureLogged;
    private static readonly Dictionary<MethodBase,(int Index,bool IsBuilder)> textTargets=new();

    internal static bool Install(string modId,HoverTracker tracker,Func<Item,string?> provider,Action<string>? log)
    {
        hoverTracker=tracker;
        suffixProvider=provider;
        diagnosticLog=log;
        renderFailureLogged=false;
        textTargets.Clear();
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
                var parameters=method.GetParameters();
                if(!parameters.Any(parameter=>
                    parameter.ParameterType==typeof(Item)&&parameter.Name=="hoveredItem"))continue;
                // Only alter a recognized tooltip body, never the title or another string parameter.
                int textIndex=Array.FindIndex(parameters,parameter=>
                    (parameter.Name is "text" or "hoverText") &&
                    (parameter.ParameterType==typeof(string)||parameter.ParameterType==typeof(StringBuilder)));
                if(textIndex>=0)
                    textTargets[method]=(textIndex,parameters[textIndex].ParameterType==typeof(StringBuilder));
                patched.Add(method);
                harmony.Patch(method,prefix:hoverPrefix);
            }
            if(patched.Count==0)
            {
                log?.Invoke("Base hover tracking hook installed with limited targets (0); Genetic inspection hovered-item tracking may be unavailable.");
                return false;
            }
            if(textTargets.Count==0)
            {
                log?.Invoke("Base hover tracking installed; no compatible item tooltip body was found.");
                return false;
            }
            return true;
        }
        catch(Exception ex)
        {
            UnpatchInstalled(harmony,modId,patched);
            textTargets.Clear();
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

    private static void HoverPrefix(Item? hoveredItem,MethodBase __originalMethod,object[] __args)
    {
        if(hoveredItem==null)return;
        try
        {
            hoverTracker?.Set(hoveredItem,Game1.getMouseX(),Game1.getMouseY());
            if(suffixProvider==null||!textTargets.TryGetValue(__originalMethod,out var target)||
                target.Index>=__args.Length)return;
            var suffix=suffixProvider(hoveredItem);
            if(string.IsNullOrWhiteSpace(suffix))return;
            var original=__args[target.Index];
            if(original!=null&&original is not string&&original is not StringBuilder)return;
            var body=original?.ToString();
            var combined=GeneticTooltipRules.AppendSummary(body,suffix);
            if(string.Equals(body,combined,StringComparison.Ordinal))return;
            // Nested draw overloads can forward the already modified text. AppendSummary
            // is idempotent, and builders are copied instead of mutating another mod's text.
            __args[target.Index]=target.IsBuilder?(object)new StringBuilder(combined):combined;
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
