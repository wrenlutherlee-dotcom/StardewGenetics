using System.Text.Json;

namespace StardewGenetics.Core.Integration;

public sealed record EffectActionDefinition(string Id,IReadOnlyList<string> Roles,
    IReadOnlyList<string> Triggers,Func<JsonElement,bool> ValidatePayload);
public sealed record ValidatedEffectAction(string EffectId,string ActionId,string SubjectId,string Payload);
public sealed record ValidatedEffectBatch(string SubjectId,string Role,string TriggerId,long Revision,
    IReadOnlyList<ValidatedEffectAction> Actions);

/// <summary>宿主动作白名单及参数验证；不调用游戏写入，不信任外部提交的执行计划。</summary>
public sealed class EffectActionRegistry
{
    private readonly Dictionary<string,EffectActionDefinition> definitions=new(StringComparer.Ordinal);
    public bool IsFrozen {get;private set;}
    public void Freeze()=>IsFrozen=true;
    public bool Register(EffectActionDefinition definition)
    {
        if(IsFrozen||definition==null||string.IsNullOrWhiteSpace(definition.Id)||
            !ValidNames(definition.Roles)||!ValidNames(definition.Triggers)||definition.ValidatePayload==null)return false;
        return definitions.TryAdd(definition.Id,definition with {
            Roles=Array.AsReadOnly(definition.Roles.ToArray()),
            Triggers=Array.AsReadOnly(definition.Triggers.ToArray())
        });
    }
    private static bool ValidNames(IReadOnlyList<string>? names)=>names!=null&&names.Count>0&&
        names.All(n=>!string.IsNullOrWhiteSpace(n))&&names.Distinct(StringComparer.Ordinal).Count()==names.Count;

    public ValidatedEffectBatch? Validate(PhenotypeEffectPlan plan,string subjectId,string role,
        string triggerId,long expectedRevision,long actualRevision)
    {
        if(!IsFrozen||plan==null||!plan.CanApply||string.IsNullOrWhiteSpace(subjectId)||
            string.IsNullOrWhiteSpace(role)||string.IsNullOrWhiteSpace(triggerId)||
            plan.MaterialId!=subjectId||plan.TriggerId!=triggerId||expectedRevision<0||
            expectedRevision!=actualRevision)return null;
        var actions=new List<ValidatedEffectAction>();
        foreach(var intent in plan.Intents)
        {
            if(intent.SubjectId!=subjectId||!definitions.TryGetValue(intent.ActionId,out var definition)||
                !definition.Roles.Contains(role,StringComparer.Ordinal)||
                !definition.Triggers.Contains(triggerId,StringComparer.Ordinal)||
                intent.Payload==null||intent.Payload.Length>16384)return null;
            try
            {
                using var document=JsonDocument.Parse(intent.Payload,new JsonDocumentOptions {MaxDepth=32});
                if(!definition.ValidatePayload(document.RootElement))return null;
            }
            catch(Exception){return null;}
            actions.Add(new(intent.EffectId,intent.ActionId,subjectId,intent.Payload));
        }
        return new(subjectId,role,triggerId,actualRevision,actions.AsReadOnly());
    }
}
