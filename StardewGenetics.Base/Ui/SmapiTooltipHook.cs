using System.Reflection;
using System.Text;
using HarmonyLib;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Objects;

namespace StardewGenetics.Base;

/// <summary>
/// Base 侧只读遗传摘要：覆盖带物品引用的绘制、原版库存悬停正文及绘制内部重新读取的物品描述。
/// 描述补丁仅在实际物品提示绘制作用域生效；不修改物品、遗传身份或事务。
/// </summary>
internal static class SmapiTooltipHook
{
    private readonly record struct TooltipScope(Item? Item,string? Suffix);
    [ThreadStatic]
    private static TooltipScope currentTooltip;
    private static HoverTracker? hoverTracker;
    private static Func<Item,string?>? suffixProvider;
    private static Func<Item?>? inventoryHoverProvider;
    private static Action<string>? diagnosticLog;
    private static bool renderFailureLogged;
    private static readonly Dictionary<MethodBase,(int ItemIndex,int Index,bool IsBuilder)> textTargets=new();

    internal static bool Install(string modId,HoverTracker tracker,Func<Item,string?> provider,
        Func<Item?> resolveInventoryHover,Action<string>? log)
    {
        hoverTracker=tracker;
        suffixProvider=provider;
        inventoryHoverProvider=resolveInventoryHover;
        diagnosticLog=log;
        renderFailureLogged=false;
        textTargets.Clear();
        var harmony=new Harmony(modId);
        var patched=new List<MethodInfo>();
        try
        {
            HarmonyMethod PatchMethod(string name)=>new(typeof(SmapiTooltipHook).GetMethod(name,
                BindingFlags.Static|BindingFlags.NonPublic)
                ??throw new MissingMethodException(nameof(SmapiTooltipHook),name));
            var hoverPrefix=PatchMethod(nameof(HoverPrefix));
            var hoverFinalizer=PatchMethod(nameof(HoverFinalizer));
            foreach(var method in typeof(IClickableMenu).GetMethods(
                BindingFlags.Public|BindingFlags.NonPublic|
                BindingFlags.Static|BindingFlags.Instance))
            {
                if(method.Name is not ("drawHoverText" or "drawToolTip"))continue;
                if(!IsDeclaredPatchable(method,typeof(IClickableMenu)))continue;
                var parameters=method.GetParameters();
                int itemIndex=Array.FindIndex(parameters,parameter=>
                    (parameter.Name is "hoveredItem" or "item")&&
                    (typeof(Item).IsAssignableFrom(parameter.ParameterType)||
                        parameter.ParameterType.IsAssignableFrom(typeof(Item))));
                if(itemIndex<0)
                {
                    var itemParameters=parameters.Select((parameter,index)=>(parameter,index))
                        .Where(entry=>typeof(Item).IsAssignableFrom(entry.parameter.ParameterType)).ToArray();
                    if(itemParameters.Length==1)itemIndex=itemParameters[0].index;
                }
                // Only alter a recognized tooltip body, never the title or another string parameter.
                int textIndex=Array.FindIndex(parameters,parameter=>
                    (parameter.Name is "text" or "hoverText") &&
                    (parameter.ParameterType==typeof(string)||parameter.ParameterType==typeof(StringBuilder)));
                if(itemIndex<0&&textIndex<0)continue;
                textTargets[method]=(itemIndex,textIndex,
                    textIndex>=0&&parameters[textIndex].ParameterType==typeof(StringBuilder));
                patched.Add(method);
                harmony.Patch(method,prefix:hoverPrefix,finalizer:hoverFinalizer);
            }
            if(patched.Count==0)
            {
                UnpatchInstalled(harmony,modId,patched);
                textTargets.Clear();
                log?.Invoke("Base hover tracking hook installed with limited targets (0); Genetic inspection hovered-item tracking may be unavailable.");
                return false;
            }
            // Host-managed material items use Object and ColoredObject. The latter may inherit
            // the former's implementation. Patch only actual declarations, exactly once each.
            var descriptionPostfix=PatchMethod(nameof(DescriptionPostfix));
            foreach(var type in new[]{typeof(Item),typeof(StardewValley.Object),typeof(ColoredObject)})
            {
                var method=type.GetMethod("getDescription",
                    BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly,
                    null,Type.EmptyTypes,null);
                if(method==null||!IsDeclaredPatchable(method,type)||method.ReturnType!=typeof(string))continue;
                patched.Add(method);
                harmony.Patch(method,postfix:descriptionPostfix);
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

    private static void HoverPrefix(MethodBase __originalMethod,object[] __args,out TooltipScope __state)
    {
        __state=currentTooltip;
        try
        {
            if(!textTargets.TryGetValue(__originalMethod,out var target))return;
            var hoveredItem=target.ItemIndex>=0&&target.ItemIndex<__args.Length
                ?__args[target.ItemIndex] as Item:null;
            bool hasBody=target.Index>=0&&target.Index<__args.Length;
            var original=hasBody?__args[target.Index]:null;
            if(original!=null&&original is not string&&original is not StringBuilder)return;
            var body=original?.ToString();

            if(hoveredItem==null)
            {
                // An outer vanilla draw overload can carry the actual item into a text-only overload.
                hoveredItem=__state.Item;
                if(hoveredItem==null&&hasBody&&!string.IsNullOrWhiteSpace(body))
                {
                    // No item argument: resolve the live hovered slot, and only accept its own
                    // native description. Never guess by name, use the held item or recent hover.
                    var candidate=inventoryHoverProvider?.Invoke();
                    if(candidate!=null&&GeneticTooltipRules.MatchesDescription(body,candidate.getDescription()))
                        hoveredItem=candidate;
                }
            }
            if(hoveredItem==null)return;
            hoverTracker?.Set(hoveredItem,Game1.getMouseX(),Game1.getMouseY());
            var suffix=ReferenceEquals(__state.Item,hoveredItem)?__state.Suffix:
                suffixProvider?.Invoke(hoveredItem);
            currentTooltip=new(hoveredItem,suffix);
            if(!hasBody||string.IsNullOrWhiteSpace(suffix))return;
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

    private static void DescriptionPostfix(Item __instance,ref string __result)
    {
        // Some Object tooltips reread the description instead of using the supplied text.
        // Do not decorate normal description queries, caches, or other items in the same draw.
        if(!ReferenceEquals(currentTooltip.Item,__instance)||string.IsNullOrWhiteSpace(currentTooltip.Suffix))return;
        __result=GeneticTooltipRules.AppendSummary(__result,currentTooltip.Suffix);
    }

    private static Exception? HoverFinalizer(Exception? __exception,TooltipScope __state)
    {
        // Restore the enclosing tooltip, including when vanilla or another mod throws.
        currentTooltip=__state;
        return __exception;
    }
}
