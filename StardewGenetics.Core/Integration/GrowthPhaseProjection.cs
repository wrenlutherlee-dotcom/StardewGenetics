namespace StardewGenetics.Core.Integration;

/// <summary>以宿主提供的非遗传阶段天数为基准，按比例分配目标天数；不修改成熟哨兵阶段。</summary>
public static class GrowthPhaseProjection
{
    public static IReadOnlyList<int>? Calculate(IReadOnlyList<int> baseline,double speedMultiplier)
    {
        if(baseline==null||baseline.Count==0||baseline.Any(x=>x<0)||
            !double.IsFinite(speedMultiplier)||speedMultiplier<=0)return null;
        long total=baseline.Sum(x=>(long)x);
        if(total>int.MaxValue)return null;
        int minimum=baseline.Count(x=>x>0);
        double requested=Math.Round(total/speedMultiplier,MidpointRounding.AwayFromZero);
        if(!double.IsFinite(requested)||requested>int.MaxValue)return null;
        int target=Math.Max(minimum,(int)requested);
        var result=baseline.Select(x=>x>0?1:0).ToArray();
        if(total==0)return Array.AsReadOnly(result);
        int remaining=target-minimum;
        long weight=total-minimum;
        var shares=baseline.Select((x,i)=>(Index:i,Share:weight>0?(double)Math.Max(0,x-1)/weight*remaining:(double)x/total*remaining)).ToArray();
        foreach(var share in shares)result[share.Index]+=(int)Math.Floor(share.Share);
        int left=target-result.Sum();
        foreach(var share in shares.Where(x=>baseline[x.Index]>0)
            .OrderByDescending(x=>x.Share-Math.Floor(x.Share)).ThenBy(x=>x.Index).Take(left))
            result[share.Index]++;
        return Array.AsReadOnly(result);
    }
}
