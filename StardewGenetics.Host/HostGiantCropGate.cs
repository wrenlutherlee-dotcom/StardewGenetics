namespace StardewGenetics.Host;

/// <summary>初版巨型作物安全门禁的纯逻辑判定；只检查候选矩形内是否存在受遗传管理的植株。</summary>
internal static class HostGiantCropGate
{
    /// <summary>
    /// 检查以候选植株为左上角、指定尺寸的候选范围内是否存在受管理作物。
    /// 参数无效时按 fail-closed 阻止；未受管理候选返回 false 以保留原版巨型作物行为。
    /// </summary>
    internal static bool ShouldBlock(int width,int height,Func<int,int,bool>? isManaged)
    {
        if(width<=0||height<=0||isManaged==null)return true;
        for(int y=0;y<height;y++)
            for(int x=0;x<width;x++)
                if(isManaged(x,y))return true;
        return false;
    }
}
