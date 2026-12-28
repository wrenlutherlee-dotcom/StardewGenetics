using System.Reflection;
using System.Text;
using HarmonyLib;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Base;

/// <summary>
/// 悬停提示框观察钩子：只读取原版悬停文字框的最终矩形并交给避让布局，
/// 不拦截、修改、替换或取消任何调用者的文字与绘制。
/// </summary>
internal static class TooltipLayoutHook
{
    /// <summary>
    /// 安装最终 StringBuilder 悬停文字入口与底图绘制入口的观察补丁。
    /// 任一目标缺失或注册后校验失败时撤回本次已安装补丁并返回 false，避免半安装状态。
    /// </summary>
    internal static bool Install(string modId,Action<string>? log,Action<string>? trace)
    {
        TooltipAvoidance.SetTrackingInstalled(false);
        var harmony=new Harmony(modId);
        var installedPatches=new List<(MethodInfo Target,MethodInfo Patch)>();
        try
        {
            var hoverPrefix=RequireMethod(nameof(HoverTextPrefix));
            var hoverFinalizer=RequireMethod(nameof(HoverTextFinalizer));
            var boxPrefix=RequireMethod(nameof(TextureBoxPrefix));
            var hoverTargets=typeof(IClickableMenu).GetMethods(
                    BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly)
                .Where(method=>method.Name=="drawHoverText"&&IsDeclaredPatchable(method,typeof(IClickableMenu))&&
                    method.ReturnType==typeof(void)&&HasParameter(method,"text",typeof(StringBuilder))&&
                    HasParameter(method,"hoveredItem",typeof(Item)))
                .ToList();
            var boxTargets=typeof(IClickableMenu).GetMethods(
                    BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Static|BindingFlags.DeclaredOnly)
                .Where(method=>method.Name=="drawTextureBox"&&IsDeclaredPatchable(method,typeof(IClickableMenu))&&
                    method.ReturnType==typeof(void)&&HasIntParameter(method,"x")&&HasIntParameter(method,"y")&&
                    HasIntParameter(method,"width")&&HasIntParameter(method,"height"))
                .ToList();
            if(hoverTargets.Count==0||boxTargets.Count==0)
            {
                log?.Invoke("Base tooltip layout hook could not find the final hover text and tooltip box renderers.");
                return false;
            }
            var hoverPrefixInfo=new HarmonyMethod(hoverPrefix){priority=Priority.First};
            var hoverFinalizerInfo=new HarmonyMethod(hoverFinalizer){priority=Priority.First};
            var boxPrefixInfo=new HarmonyMethod(boxPrefix){priority=Priority.First};
            foreach(var target in hoverTargets)
            {
                installedPatches.Add((target,hoverPrefix));
                installedPatches.Add((target,hoverFinalizer));
                harmony.Patch(target,prefix:hoverPrefixInfo,finalizer:hoverFinalizerInfo);
            }
            foreach(var target in boxTargets)
            {
                installedPatches.Add((target,boxPrefix));
                harmony.Patch(target,prefix:boxPrefixInfo);
            }
            bool allInstalled=hoverTargets.All(target=>HasPatch(target,modId,hoverPrefix,prefix:true)&&
                    HasPatch(target,modId,hoverFinalizer,prefix:false))&&
                boxTargets.All(target=>HasPatch(target,modId,boxPrefix,prefix:true));
            if(!allInstalled)
                throw new InvalidOperationException("Base tooltip layout observation patches were not registered on every selected renderer.");
            TooltipAvoidance.SetTrackingInstalled(true);
            trace?.Invoke($"Base tooltip layout observation installed: {hoverTargets.Count} hover text renderer(s), {boxTargets.Count} box renderer(s).");
            return true;
        }
        catch(Exception ex)
        {
            TooltipAvoidance.SetTrackingInstalled(false);
            UnpatchInstalled(harmony,installedPatches);
            log?.Invoke($"Base tooltip layout hook installation failed: {ex.GetType().Name}: {ex.Message}");
            return false;
        }
    }

    private static MethodInfo RequireMethod(string name)=>
        typeof(TooltipLayoutHook).GetMethod(name,BindingFlags.Static|BindingFlags.NonPublic)
        ??throw new MissingMethodException(nameof(TooltipLayoutHook),name);

    private static bool IsDeclaredPatchable(MethodInfo? method,Type declaringType)=>
        method!=null&&method.DeclaringType==declaringType&&
          !method.IsAbstract&&!method.ContainsGenericParameters;

    private static bool HasParameter(MethodInfo method,string name,Type parameterType)=>
        method.GetParameters().Any(parameter=>parameter.Name==name&&parameter.ParameterType==parameterType);

    private static bool HasIntParameter(MethodInfo method,string name)=>
        HasParameter(method,name,typeof(int));

    private static bool HasPatch(MethodInfo method,string modId,MethodInfo patchMethod,bool prefix)
    {
        var info=Harmony.GetPatchInfo(method);
        if(info==null)return false;
        var patches=prefix?info.Prefixes:info.Finalizers;
        return patches.Any(patch=>patch.owner==modId&&patch.PatchMethod==patchMethod);
    }

    private static void UnpatchInstalled(Harmony harmony,IEnumerable<(MethodInfo Target,MethodInfo Patch)> installed)
    {
        // 只撤回本钩子的补丁，不能按所有者清理而误删同一模组在悬停文字入口上的其他补丁。
        foreach(var (target,patchMethod) in installed.Distinct())
        {
            try{harmony.Unpatch(target,patchMethod);}
            catch{}
        }
    }

    private static void HoverTextPrefix()=>TooltipAvoidance.BeginHoverText();

    private static void HoverTextFinalizer()=>TooltipAvoidance.EndHoverText();

    private static void TextureBoxPrefix(int x,int y,int width,int height)=>
        TooltipAvoidance.RecordTextureBox(x,y,width,height);
}
