using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace StardewGenetics.Base;

/// <summary>
/// 通用悬停提示框避让运行时：收集本帧其他模组或原版经 <see cref="IClickableMenu.drawHoverText"/> 绘制的提示框矩形，
/// 在自绘世界作物遗传摘要前选择不重叠位置；不修改其他模组的文字、位置、尺寸或绘制结果。
/// 仅能避让本帧已先于本模组绘制的原版悬停框，无法识别完全绕过原版绘制入口的自定义 UI。
/// </summary>
internal static class TooltipAvoidance
{
    private static readonly List<UiTooltipBounds> occupied=new();
    private static bool trackingInstalled;
    private static int frameTick=int.MinValue;
    private static int hoverTextDepth;
    private static int ownDrawDepth;

    internal static bool TrackingInstalled=>trackingInstalled;
    internal static int ObservedCount=>occupied.Count;

    /// <summary>登记观察钩子是否安装成功；关闭或安装失败时清除所有占用并退回原版默认绘制。</summary>
    internal static void SetTrackingInstalled(bool installed)
    {
        trackingInstalled=installed;
        occupied.Clear();
        hoverTextDepth=0;
        ownDrawDepth=0;
        frameTick=int.MinValue;
    }

    /// <summary>每个渲染帧开始时清空上一帧的其他提示框占用，避免鼠标移动后沿用过期位置。</summary>
    internal static void BeginFrame()
    {
        occupied.Clear();
        // 绘制入口同步执行；每帧重置上下文深度可兜底第三方跳过原方法造成的异常残留。
        hoverTextDepth=0;
        ownDrawDepth=0;
        frameTick=Game1.ticks;
    }

    private static void EnsureFrame()
    {
        if(frameTick==Game1.ticks)return;
        occupied.Clear();
        frameTick=Game1.ticks;
    }

    /// <summary>由悬停文字观察前缀调用，标记当前正在绘制原版悬停文字框。</summary>
    internal static void BeginHoverText()
    {
        if(!trackingInstalled)return;
        EnsureFrame();
        hoverTextDepth++;
    }

    /// <summary>由悬停文字观察终结器调用，保证原方法异常时也退出提示框上下文。</summary>
    internal static void EndHoverText()
    {
        if(hoverTextDepth>0)hoverTextDepth--;
    }

    /// <summary>由提示框底图观察前缀调用；只记录其他调用者在本帧已绘制的提示框矩形。</summary>
    internal static void RecordTextureBox(int x,int y,int width,int height)
    {
        if(!trackingInstalled||hoverTextDepth<=0||ownDrawDepth>0||width<=0||height<=0)return;
        EnsureFrame();
        var bounds=new UiTooltipBounds(x,y,width,height);
        if(occupied.Contains(bounds)||occupied.Count>=TooltipAvoidanceLayout.MaxTrackedTooltips)return;
        occupied.Add(bounds);
    }

    /// <summary>
    /// 绘制世界悬停摘要：默认位置不重叠时保持原版位置；需要避让时使用原版悬停框按避让坐标绘制；
    /// 没有安全位置时本帧隐藏摘要，绝不覆盖已绘制的其他提示框。
    /// </summary>
    internal static void Draw(SpriteBatch batch,string text,SpriteFont font)
    {
        if(!trackingInstalled)
        {
            DrawBox(batch,text,font,null);
            return;
        }
        EnsureFrame();
        if(occupied.Count==0)
        {
            DrawBox(batch,text,font,null);
            return;
        }
        var textSize=font.MeasureString(text);
        int width=(int)textSize.X+32+4;
        int height=Math.Max(60,(int)textSize.Y+32);
        var safe=Utility.getSafeArea();
        var safeArea=new UiTooltipBounds(safe.X,safe.Y,safe.Width,safe.Height);
        var placement=TooltipAvoidanceLayout.FindPlacement(safeArea,Game1.getOldMouseX(),Game1.getOldMouseY(),
            width,height,occupied);
        if(!placement.CanDraw)return;
        DrawBox(batch,text,font,placement.Moved?placement.Bounds:null);
    }

    private static void DrawBox(SpriteBatch batch,string text,SpriteFont font,UiTooltipBounds? bounds)
    {
        ownDrawDepth++;
        try
        {
            if(bounds is { } value)
                IClickableMenu.drawHoverText(batch,text,font,overrideX:value.X,overrideY:value.Y);
            else
                IClickableMenu.drawHoverText(batch,text,font);
        }
        finally
        {
            if(ownDrawDepth>0)ownDrawDepth--;
        }
    }
}
