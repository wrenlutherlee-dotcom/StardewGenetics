using StardewGenetics.Core.Diagnostics;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Core.Integration;

public enum EffectValueKind { Numeric, Discrete }
public enum EffectPlanStatus { Planned, Blocked, NotTriggered, MissingContract, MissingHandler, InvalidValue, HandlerFailed }
public sealed record EffectExecutionDefinition(string EffectId,EffectValueKind Kind,
    IReadOnlyList<string> Triggers,double? Minimum=null,double? Maximum=null,
    IReadOnlyList<string>? AllowedValues=null);
public sealed record EffectPlanResult(EffectPlanStatus Status,IReadOnlyList<TraitEffectIntent> Intents);

/// <summary>效果执行契约独立于遗传表达规则；仅在指定触发时机生成意图。</summary>
public sealed class EffectExecution
{
    private readonly TraitEffectHandlers handlers;
    private readonly IGeneticsLogger logger;
    private readonly Dictionary<string,EffectExecutionDefinition> definitions=new(StringComparer.Ordinal);
    private readonly HashSet<string> warned=new(StringComparer.Ordinal);
    public bool IsFrozen {get;private set;}
    public EffectExecution(TraitEffectHandlers handlers,IGeneticsLogger? logger=null)
    {this.handlers=handlers;this.logger=logger??NullGeneticsLogger.Instance;}
    public bool Register(EffectExecutionDefinition definition)
    {
        if(IsFrozen || definition==null || string.IsNullOrWhiteSpace(definition.EffectId) ||
            !Enum.IsDefined(typeof(EffectValueKind),definition.Kind) ||
            definition.Triggers==null || definition.Triggers.Count==0 ||
            definition.Triggers.Any(string.IsNullOrWhiteSpace) ||
            definition.Triggers.Distinct(StringComparer.Ordinal).Count()!=definition.Triggers.Count ||
            definition.Minimum is double min && !double.IsFinite(min) ||
            definition.Maximum is double max && !double.IsFinite(max) ||
            definition.Minimum>definition.Maximum ||
            definition.Kind==EffectValueKind.Discrete && (definition.Minimum!=null||definition.Maximum!=null) ||
            definition.Kind==EffectValueKind.Numeric && definition.AllowedValues!=null ||
            definition.AllowedValues!=null && (definition.AllowedValues.Any(string.IsNullOrWhiteSpace) ||
                definition.AllowedValues.Distinct(StringComparer.Ordinal).Count()!=definition.AllowedValues.Count))
            return false;
        return definitions.TryAdd(definition.EffectId,definition with {
            Triggers=Array.AsReadOnly(definition.Triggers.ToArray()),
            AllowedValues=definition.AllowedValues==null?null:Array.AsReadOnly(definition.AllowedValues.ToArray())
        });
    }
    public void Freeze(){IsFrozen=true;handlers.Freeze();}
    public IReadOnlyList<EffectExecutionDefinition> Export()=>Array.AsReadOnly(definitions.Values.OrderBy(d=>d.EffectId,StringComparer.Ordinal).ToArray());
    public EffectPlanResult Plan(TraitEffectContext context)
    {
        EffectPlanResult Empty(EffectPlanStatus status)=>new(status,Array.Empty<TraitEffectIntent>());
        if(context==null || context.Effect==null || string.IsNullOrWhiteSpace(context.SubjectId) ||
            string.IsNullOrWhiteSpace(context.TriggerId))return Empty(EffectPlanStatus.InvalidValue);
        var effect=context.Effect;
        if(effect.Blocked)return Empty(EffectPlanStatus.Blocked);
        if(string.IsNullOrWhiteSpace(effect.EffectId))return Empty(EffectPlanStatus.InvalidValue);
        if(!definitions.TryGetValue(effect.EffectId,out var definition))return Empty(EffectPlanStatus.MissingContract);
        if(!definition.Triggers.Contains(context.TriggerId,StringComparer.Ordinal))return Empty(EffectPlanStatus.NotTriggered);
        if(effect.DiscreteValues==null)return Empty(EffectPlanStatus.InvalidValue);
        bool valid=definition.Kind==EffectValueKind.Numeric?
            effect.NumericValue is double n && double.IsFinite(n) && n>=(definition.Minimum??double.MinValue) &&
                n<=(definition.Maximum??double.MaxValue) && effect.DiscreteValues.Count==0:
            effect.NumericValue==null && effect.DiscreteValues.Count>0 &&
                effect.DiscreteValues.All(v=>!string.IsNullOrWhiteSpace(v) &&
                    (definition.AllowedValues==null||definition.AllowedValues.Contains(v,StringComparer.Ordinal)));
        if(!valid)return Empty(EffectPlanStatus.InvalidValue);
        if(!handlers.Contains(effect.EffectId))
        {
            if(warned.Add(effect.EffectId))logger.Write(GeneticsLogLevel.Warn,"Missing effect handler: "+effect.EffectId);
            return Empty(EffectPlanStatus.MissingHandler);
        }
        try
        {
            return handlers.TryPlan(context,out var intents)?new(EffectPlanStatus.Planned,intents):Empty(EffectPlanStatus.HandlerFailed);
        }
        catch(Exception)
        {
            logger.Write(GeneticsLogLevel.Error,"Effect handler failed: "+effect.EffectId);
            return Empty(EffectPlanStatus.HandlerFailed);
        }
    }
}
