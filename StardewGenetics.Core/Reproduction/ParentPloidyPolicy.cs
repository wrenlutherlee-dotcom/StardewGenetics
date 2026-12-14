namespace StardewGenetics.Core.Reproduction;

public enum ParentPloidyReference { First, Second, Minimum, Maximum, Mean, Both, Either }

/// <summary>相对亲本倍性窗口，独立于固定物种存活范围。</summary>
public sealed record ParentPloidyPolicy(int Below=1,int Above=1,ParentPloidyReference Reference=ParentPloidyReference.Both)
{
    public bool IsValid => Below>=0 && Above>=0 && Enum.IsDefined(typeof(ParentPloidyReference),Reference);
    public bool Allows(int child,int first,int second)
    {
        if(!IsValid || child<=0 || first<=0 || second<=0) return false;
        bool Within(double reference)=>child>=reference-Below && child<=reference+Above;
        return Reference switch {
            ParentPloidyReference.First=>Within(first),
            ParentPloidyReference.Second=>Within(second),
            ParentPloidyReference.Minimum=>Within(Math.Min(first,second)),
            ParentPloidyReference.Maximum=>Within(Math.Max(first,second)),
            ParentPloidyReference.Mean=>Within(((double)first+second)/2),
            ParentPloidyReference.Both=>Within(first)&&Within(second),
            ParentPloidyReference.Either=>Within(first)||Within(second),
            _=>false
        };
    }
}
