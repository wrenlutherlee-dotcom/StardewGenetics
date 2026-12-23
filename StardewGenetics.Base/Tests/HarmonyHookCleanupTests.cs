using Xunit;

namespace StardewGenetics.Base.Tests;

/// <summary>Base Harmony 入口的声明目标校验与部分安装失败清理回归审计。</summary>
public sealed class HarmonyHookCleanupTests
{
    [Fact]
    public void TooltipHookRejectsInheritedOrAbstractTargetsAndCleansPartialInstall()
    {
        string hook=ReadFile("StardewGenetics.Base","Ui","SmapiTooltipHook.cs");
        Assert.DoesNotContain("DescriptionPostfix",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("__args",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("__state",hook,StringComparison.Ordinal);
        Assert.Contains("HoverPrefix(ref StringBuilder text,Item? hoveredItem)",hook,StringComparison.Ordinal);
        Assert.Contains("text=new StringBuilder(combined);",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("summaryModifier",hook,StringComparison.Ordinal);
        Assert.Contains("IsDeclaredPatchable(method,typeof(IClickableMenu))",hook,StringComparison.Ordinal);
        Assert.Contains("method.DeclaringType==declaringType",hook,StringComparison.Ordinal);
        Assert.Contains("!method.IsAbstract&&!method.ContainsGenericParameters",hook,StringComparison.Ordinal);
        Assert.Contains("harmony.Unpatch(method,HarmonyPatchType.All,modId)",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("UnpatchAll",hook,StringComparison.Ordinal);
        Assert.True(hook.IndexOf("patched.Add(method)",StringComparison.Ordinal)<
            hook.IndexOf("harmony.Patch(method,prefix:hoverPrefix)",StringComparison.Ordinal));
        Assert.Contains("BindingFlags.DeclaredOnly",hook,StringComparison.Ordinal);
        Assert.Contains("parameter.ParameterType==typeof(StringBuilder)",hook,StringComparison.Ordinal);
        Assert.Contains("parameter.ParameterType==typeof(Item)",hook,StringComparison.Ordinal);
        Assert.Contains("Harmony.GetPatchInfo(method)",hook,StringComparison.Ordinal);
        Assert.Contains("patch.owner==modId&&patch.PatchMethod==prefix",hook,StringComparison.Ordinal);
        int limited=hook.IndexOf("if(patched.Count==0)",StringComparison.Ordinal);
        Assert.True(limited>=0);
        Assert.True(hook.IndexOf("UnpatchInstalled(harmony,modId,patched);",limited,StringComparison.Ordinal)>
            limited);
        int handler=hook.IndexOf("catch(Exception ex)",StringComparison.Ordinal);
        Assert.True(handler>=0);
        Assert.True(hook.IndexOf("UnpatchInstalled(harmony,modId,patched);",handler,StringComparison.Ordinal)>handler);
    }

    [Fact]
    public void TastingHookValidatesDeclaredTargetsAndCleansPartialInstall()
    {
        string hook=ReadFile("StardewGenetics.Base","SmapiTastingHook.cs");
        Assert.Contains("IsDeclaredPatchable(eat,typeof(Farmer))",hook,StringComparison.Ordinal);
        Assert.Contains("IsDeclaredPatchable(done,typeof(Farmer))",hook,StringComparison.Ordinal);
        Assert.Contains("method.DeclaringType==declaringType",hook,StringComparison.Ordinal);
        Assert.Contains("!method.IsAbstract&&!method.ContainsGenericParameters",hook,StringComparison.Ordinal);
        Assert.Contains("harmony.Unpatch(method,HarmonyPatchType.All,modId)",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("UnpatchAll",hook,StringComparison.Ordinal);
        Assert.True(hook.IndexOf("patched.Add(eat!)",StringComparison.Ordinal)<
            hook.IndexOf("harmony.Patch(eat!,",StringComparison.Ordinal));
        Assert.True(hook.IndexOf("patched.Add(done!)",StringComparison.Ordinal)<
            hook.IndexOf("harmony.Patch(done!,",StringComparison.Ordinal));
        int handler=hook.IndexOf("catch(Exception ex)",StringComparison.Ordinal);
        Assert.True(handler>=0);
        Assert.True(hook.IndexOf("UnpatchInstalled(harmony,modId,patched);",handler,StringComparison.Ordinal)>handler);
        Assert.Contains("return __exception;",hook,StringComparison.Ordinal);
        Assert.Contains("Priority.First",hook,StringComparison.Ordinal);
    }

    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string ReadFile(params string[] relativeParts)=>
        File.ReadAllText(Path.Combine(new[]{RepoRoot()}.Concat(relativeParts).ToArray()));
}
