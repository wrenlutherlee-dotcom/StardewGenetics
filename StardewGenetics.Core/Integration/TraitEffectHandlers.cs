using StardewGenetics.Core.Expression;

namespace StardewGenetics.Core.Integration;

public sealed record TraitEffectContext(string SubjectId,string TriggerId,PhenotypeEffect Effect);
public sealed record TraitEffectIntent(string EffectId,string ActionId,string SubjectId,string Payload);
public interface ITraitEffectHandler
{
    string EffectId {get;}
    // 仅生成宿主可验证的执行意图，不直接修改游戏。
    IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context);
}
public sealed class TraitEffectHandlers
{
    private readonly Dictionary<string,ITraitEffectHandler> handlers=new(StringComparer.Ordinal);
    public bool IsFrozen {get;private set;}
    public bool Register(ITraitEffectHandler handler)=>!IsFrozen && handler!=null &&
        !string.IsNullOrWhiteSpace(handler.EffectId)&&handlers.TryAdd(handler.EffectId,handler);
    public bool Contains(string effectId)=>handlers.ContainsKey(effectId);
    public void Freeze()=>IsFrozen=true;
    public bool TryPlan(TraitEffectContext context,out IReadOnlyList<TraitEffectIntent> intents)
    {
        intents=Array.Empty<TraitEffectIntent>();
        if(context==null || context.Effect==null || string.IsNullOrWhiteSpace(context.SubjectId) ||
            string.IsNullOrWhiteSpace(context.TriggerId))return false;
        if(context.Effect.Blocked)return true;
        if(!handlers.TryGetValue(context.Effect.EffectId,out var handler))return false;
        var planned=handler.Plan(context);
        if(planned==null || planned.Any(i=>i==null || i.EffectId!=context.Effect.EffectId ||
            i.SubjectId!=context.SubjectId || string.IsNullOrWhiteSpace(i.ActionId)||i.Payload==null))return false;
        intents=Array.AsReadOnly(planned.ToArray());
        return true;
    }
}
