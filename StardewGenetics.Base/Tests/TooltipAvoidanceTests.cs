using Xunit;

namespace StardewGenetics.Base.Tests;

/// <summary>通用悬停提示框避让布局与运行时接线的回归测试。</summary>
public sealed class TooltipAvoidanceTests
{
    [Fact]
    public void NaturalPlacementPreservesVanillaAnchorAndBoundaryFallback()
    {
        var safe=new UiTooltipBounds(0,0,1280,720);
        Assert.Equal(new UiTooltipBounds(132,132,300,200),
            TooltipAvoidanceLayout.NaturalPlacement(safe,100,100,300,200));

        var clamped=TooltipAvoidanceLayout.NaturalPlacement(safe,1200,650,300,200);
        Assert.Equal(new UiTooltipBounds(984,520,300,200),clamped);

        // 没有其他提示框时必须保持原版位置与尺寸，不触发避让分支。
        var placement=TooltipAvoidanceLayout.FindPlacement(safe,1200,650,300,200,Array.Empty<UiTooltipBounds>());
        Assert.True(placement.CanDraw);
        Assert.False(placement.Moved);
        Assert.Equal(clamped,placement.Bounds);
    }

    [Fact]
    public void PlacementAvoidsUiInfoSuiteStyleOverlapAndStaysInsideSafeArea()
    {
        var safe=new UiTooltipBounds(0,0,1280,720);
        var natural=TooltipAvoidanceLayout.NaturalPlacement(safe,600,420,360,260);
        var otherModTooltip=new UiTooltipBounds(632,452,220,92);
        Assert.True(natural.Intersects(otherModTooltip));

        var placement=TooltipAvoidanceLayout.FindPlacement(safe,600,420,360,260,
            new[]{otherModTooltip});
        Assert.True(placement.CanDraw);
        Assert.True(placement.Moved);
        Assert.Equal(360,placement.Bounds.Width);
        Assert.Equal(260,placement.Bounds.Height);
        Assert.True(placement.Bounds.IsInside(safe));
        Assert.False(placement.Bounds.Intersects(otherModTooltip));
        Assert.False(placement.Bounds.Intersects(otherModTooltip.Inflate(TooltipAvoidanceLayout.Gap)));
        Assert.NotEqual(natural,placement.Bounds);
        Assert.False(placement.Bounds.Contains(600,420));
    }

    [Fact]
    public void PlacementAvoidsEveryObservedTooltipAndKeepsGap()
    {
        var safe=new UiTooltipBounds(0,0,800,600);
        var first=new UiTooltipBounds(232,232,200,90);
        var second=new UiTooltipBounds(420,232,180,90);
        var placement=TooltipAvoidanceLayout.FindPlacement(safe,200,200,250,150,
            new[]{first,second});
        Assert.True(placement.CanDraw);
        Assert.True(placement.Moved);
        Assert.True(placement.Bounds.IsInside(safe));
        foreach(var occupied in new[]{first,second})
        {
            Assert.False(placement.Bounds.Intersects(occupied));
            Assert.False(placement.Bounds.Intersects(occupied.Inflate(TooltipAvoidanceLayout.Gap)));
        }
    }

    [Fact]
    public void PlacementRefusesToOverlapWhenNoSafePositionExists()
    {
        var safe=new UiTooltipBounds(0,0,400,300);
        var covered=TooltipAvoidanceLayout.FindPlacement(safe,120,120,360,260,
            new[]{new UiTooltipBounds(0,0,400,300)});
        Assert.False(covered.CanDraw);

        var tooLarge=TooltipAvoidanceLayout.FindPlacement(safe,120,120,500,300,
            new[]{new UiTooltipBounds(152,152,200,90)});
        Assert.False(tooLarge.CanDraw);

        var available=TooltipAvoidanceLayout.FindPlacement(safe,120,120,160,100,
            new[]{new UiTooltipBounds(152,152,120,60)});
        Assert.True(available.CanDraw);
        Assert.True(available.Bounds.IsInside(safe));
        Assert.False(available.Bounds.Intersects(new UiTooltipBounds(152,152,120,60)));
    }

    [Fact]
    public void TooltipLayoutObservationHookCannotCancelForeignDrawsAndCleansPartialInstall()
    {
        string hook=ReadFile("StardewGenetics.Base","Ui","TooltipLayoutHook.cs");
        Assert.Contains("HarmonyLib",hook,StringComparison.Ordinal);
        Assert.Contains("method.Name==\"drawHoverText\"",hook,StringComparison.Ordinal);
        Assert.Contains("method.Name==\"drawTextureBox\"",hook,StringComparison.Ordinal);
        Assert.Contains("HasParameter(method,\"text\",typeof(StringBuilder))",hook,StringComparison.Ordinal);
        Assert.Contains("HasParameter(method,\"hoveredItem\",typeof(Item))",hook,StringComparison.Ordinal);
        Assert.Contains("HasIntParameter(method,\"x\")",hook,StringComparison.Ordinal);
        Assert.Contains("HasIntParameter(method,\"y\")",hook,StringComparison.Ordinal);
        Assert.Contains("HasIntParameter(method,\"width\")",hook,StringComparison.Ordinal);
        Assert.Contains("HasIntParameter(method,\"height\")",hook,StringComparison.Ordinal);
        Assert.Contains("IsDeclaredPatchable(method,typeof(IClickableMenu))",hook,StringComparison.Ordinal);
        Assert.Contains("!method.IsAbstract&&!method.ContainsGenericParameters",hook,StringComparison.Ordinal);
        Assert.Contains("BindingFlags.DeclaredOnly",hook,StringComparison.Ordinal);
        Assert.Contains("prefix:hoverPrefixInfo,finalizer:hoverFinalizerInfo",hook,StringComparison.Ordinal);
        Assert.Contains("HoverTextPrefix()=>TooltipAvoidance.BeginHoverText()",hook,StringComparison.Ordinal);
        Assert.Contains("HoverTextFinalizer()=>TooltipAvoidance.EndHoverText()",hook,StringComparison.Ordinal);
        Assert.Contains("TextureBoxPrefix(int x,int y,int width,int height)",hook,StringComparison.Ordinal);
        Assert.Contains("Priority.First",hook,StringComparison.Ordinal);
        Assert.Contains("Harmony.GetPatchInfo(method)",hook,StringComparison.Ordinal);
        Assert.Contains("patch.owner==modId&&patch.PatchMethod==patchMethod",hook,StringComparison.Ordinal);
        Assert.Contains("harmony.Unpatch(target,patchMethod)",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("HarmonyPatchType.All",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("UnpatchAll",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("ref StringBuilder",hook,StringComparison.Ordinal);
        Assert.DoesNotContain("return false;",hook[hook.IndexOf("private static void HoverTextPrefix",StringComparison.Ordinal)..],
            StringComparison.Ordinal);
        int zero=hook.IndexOf("if(hoverTargets.Count==0||boxTargets.Count==0)",StringComparison.Ordinal);
        Assert.True(zero>=0);
        int handler=hook.IndexOf("catch(Exception ex)",StringComparison.Ordinal);
        Assert.True(handler>zero);
        Assert.True(hook.IndexOf("UnpatchInstalled(harmony,installedPatches);",handler,StringComparison.Ordinal)>handler);
        Assert.Contains("TooltipAvoidance.SetTrackingInstalled(false)",hook,StringComparison.Ordinal);
        Assert.Contains("TooltipAvoidance.SetTrackingInstalled(true)",hook,StringComparison.Ordinal);
    }

    [Fact]
    public void TooltipAvoidanceIsWiredIntoWorldCropSummaryWithoutChangingOtherMods()
    {
        string runtime=ReadFile("StardewGenetics.Base","Ui","TooltipAvoidance.cs");
        Assert.Contains("RecordTextureBox(int x,int y,int width,int height)",runtime,StringComparison.Ordinal);
        Assert.Contains("ownDrawDepth>0",runtime,StringComparison.Ordinal);
        Assert.Contains("hoverTextDepth<=0",runtime,StringComparison.Ordinal);
        Assert.Contains("if(!placement.CanDraw)return;",runtime,StringComparison.Ordinal);
        Assert.Contains("TooltipAvoidanceLayout.FindPlacement",runtime,StringComparison.Ordinal);
        Assert.Contains("overrideX:value.X,overrideY:value.Y",runtime,StringComparison.Ordinal);
        Assert.Contains("Game1.getOldMouseX()",runtime,StringComparison.Ordinal);
        Assert.Contains("Utility.getSafeArea()",runtime,StringComparison.Ordinal);
        Assert.Contains("MaxTrackedTooltips",runtime,StringComparison.Ordinal);
        foreach(string forbidden in new[]{"SubmitOperation","modData[","WriteSaveData","File.Write","ObserveMaterial"})
            Assert.DoesNotContain(forbidden,runtime,StringComparison.Ordinal);

        string world=ReadFile("StardewGenetics.Base","Ui","WorldCropTooltipRuntime.cs");
        Assert.Contains("TooltipAvoidance.Draw(e.SpriteBatch,activeSuffix,Game1.smallFont)",world,
            StringComparison.Ordinal);
        Assert.DoesNotContain("IClickableMenu.drawHoverText(e.SpriteBatch,activeSuffix,Game1.smallFont)",world,
            StringComparison.Ordinal);

        string entry=ReadFile("StardewGenetics.Base","ModEntry.cs");
        Assert.Contains("TooltipLayoutHook.Install(BaseOfficialContent.OwnerId,",entry,StringComparison.Ordinal);
        Assert.Contains("message=>Monitor.Log(message,LogLevel.Warn),message=>Monitor.Log(message,LogLevel.Debug)",
            entry,StringComparison.Ordinal);
        Assert.Contains("helper.Events.Display.Rendering+=OnRendering;",entry,StringComparison.Ordinal);
        Assert.Contains("private void OnRendering(object? sender,RenderingEventArgs e)=>TooltipAvoidance.BeginFrame();",
            entry,StringComparison.Ordinal);
        Assert.Contains("helper.Events.Display.RenderedHud+=OnRenderedHud;",entry,StringComparison.Ordinal);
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
