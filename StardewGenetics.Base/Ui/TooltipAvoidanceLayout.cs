namespace StardewGenetics.Base;

/// <summary>悬停提示框在 UI 像素坐标系中的矩形范围。</summary>
internal readonly record struct UiTooltipBounds(int X,int Y,int Width,int Height)
{
    internal int Left=>X;
    internal int Top=>Y;
    internal int Right=>X+Width;
    internal int Bottom=>Y+Height;

    /// <summary>判断两个矩形是否有面积重叠；仅边界相接不算重叠。</summary>
    internal bool Intersects(UiTooltipBounds other)=>
        X<other.Right&&other.X<Right&&Y<other.Bottom&&other.Y<Bottom;

    /// <summary>判断 UI 像素点是否落在矩形内。</summary>
    internal bool Contains(int pointX,int pointY)=>
        pointX>=X&&pointX<Right&&pointY>=Y&&pointY<Bottom;

    /// <summary>判断矩形是否完整位于外层矩形内。</summary>
    internal bool IsInside(UiTooltipBounds outer)=>
        X>=outer.X&&Y>=outer.Y&&Right<=outer.Right&&Bottom<=outer.Bottom;

    /// <summary>四周扩展指定像素，用于保留提示框间距。</summary>
    internal UiTooltipBounds Inflate(int amount)=>
        new(X-amount,Y-amount,Width+amount*2,Height+amount*2);
}

/// <summary>悬停提示框避让布局结果；<see cref="CanDraw"/> 为 false 表示没有不覆盖其他提示框的安全位置。</summary>
internal readonly record struct UiTooltipPlacement(bool CanDraw,bool Moved,UiTooltipBounds Bounds);

/// <summary>
/// 悬停提示框通用避让布局纯逻辑：沿用原版鼠标锚点与安全区边界规则；
/// 默认位置与其他已绘制提示框重叠时，在安全区内寻找不重叠且移动最少的位置。
/// </summary>
internal static class TooltipAvoidanceLayout
{
    /// <summary>原版悬停文字框相对鼠标的默认偏移。</summary>
    internal const int CursorOffset=32;
    /// <summary>与其他提示框保留的最小间距。</summary>
    internal const int Gap=8;
    /// <summary>单帧最多记录的其他提示框矩形数量，避免异常调用无限占用。</summary>
    internal const int MaxTrackedTooltips=32;
    private const int CursorPenalty=1_000_000;

    /// <summary>按原版 drawHoverText 的鼠标锚点、右/下边界回退与最终 4 像素加宽计算默认矩形。</summary>
    internal static UiTooltipBounds NaturalPlacement(UiTooltipBounds safeArea,int mouseX,int mouseY,int width,int height)
    {
        // 原版先按未含 4 像素边框的正文宽度判断边界，再在绘制前统一加宽 4 像素。
        int contentWidth=width-4;
        int x=mouseX+CursorOffset;
        int y=mouseY+CursorOffset;
        if(x+contentWidth>safeArea.Right)
        {
            x=safeArea.Right-contentWidth;
            y+=16;
        }
        if(y+height>safeArea.Bottom)
        {
            x+=16;
            if(x+contentWidth>safeArea.Right)x=safeArea.Right-contentWidth;
            y=safeArea.Bottom-height;
        }
        return new(x,y,width,height);
    }

    /// <summary>
    /// 计算本次提示框位置。默认矩形不与其他提示框（含间距）相交时保持原版位置；
    /// 否则在安全区内从鼠标四周、安全区边缘与已知提示框边缘候选坐标中选取不重叠且移动最少的位置；
    /// 找不到安全位置或提示框大于安全区时返回不可绘制，由调用方隐藏本次提示框。
    /// </summary>
    internal static UiTooltipPlacement FindPlacement(UiTooltipBounds safeArea,int mouseX,int mouseY,
        int width,int height,IReadOnlyList<UiTooltipBounds> occupied)
    {
        if(width<=0||height<=0)return default;
        var natural=NaturalPlacement(safeArea,mouseX,mouseY,width,height);
        if(occupied.Count==0)return new(true,false,natural);
        var obstacles=new List<UiTooltipBounds>();
        foreach(var rect in occupied)
        {
            if(rect.Width>0&&rect.Height>0)obstacles.Add(rect.Inflate(Gap));
        }
        bool blocked=false;
        foreach(var obstacle in obstacles)
        {
            if(natural.Intersects(obstacle))
            {
                blocked=true;
                break;
            }
        }
        if(!blocked)return new(true,false,natural);
        if(width>safeArea.Right-safeArea.Left||height>safeArea.Bottom-safeArea.Top)return default;

        var xs=new List<int>();
        var ys=new List<int>();
        void AddX(int value)
        {
            if(value>=safeArea.Left&&value+width<=safeArea.Right)xs.Add(value);
        }
        void AddY(int value)
        {
            if(value>=safeArea.Top&&value+height<=safeArea.Bottom)ys.Add(value);
        }
        // 鼠标四周、原版默认位置、安全区四边与每个已占用提示框的四边都是有效候选边界。
        AddX(natural.X);
        AddX(mouseX+CursorOffset);
        AddX(mouseX-CursorOffset-width);
        AddX(safeArea.Left);
        AddX(safeArea.Right-width);
        AddY(natural.Y);
        AddY(mouseY+CursorOffset);
        AddY(mouseY-CursorOffset-height);
        AddY(safeArea.Top);
        AddY(safeArea.Bottom-height);
        foreach(var obstacle in obstacles)
        {
            AddX(obstacle.Left-width);
            AddX(obstacle.Right);
            AddX(obstacle.Left);
            AddX(obstacle.Right-width);
            AddY(obstacle.Top-height);
            AddY(obstacle.Bottom);
            AddY(obstacle.Top);
            AddY(obstacle.Bottom-height);
        }

        long bestScore=long.MaxValue;
        UiTooltipBounds best=default;
        bool found=false;
        foreach(int x in xs.Distinct().OrderBy(value=>value))
        {
            foreach(int y in ys.Distinct().OrderBy(value=>value))
            {
                var candidate=new UiTooltipBounds(x,y,width,height);
                if(!candidate.IsInside(safeArea))continue;
                bool overlaps=false;
                foreach(var obstacle in obstacles)
                {
                    if(!candidate.Intersects(obstacle))continue;
                    overlaps=true;
                    break;
                }
                if(overlaps)continue;
                long score=Math.Abs((long)x-natural.X)+Math.Abs((long)y-natural.Y);
                // 尽量不遮挡鼠标指向位置，但不把它作为硬性条件，以免在空间有限时完全无法显示。
                if(candidate.Contains(mouseX,mouseY))score+=CursorPenalty;
                if(score<bestScore||(score==bestScore&&(y<best.Top||(y==best.Top&&x<best.X))))
                {
                    bestScore=score;
                    best=candidate;
                    found=true;
                }
            }
        }
        return found?new(true,true,best):default;
    }
}
