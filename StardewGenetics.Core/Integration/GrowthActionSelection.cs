using System.Text.Json;
namespace StardewGenetics.Core.Integration;

/// <summary>从可信性状计划选取宿主生长动作；不接受重复动作或非法倍率。</summary>
public static class GrowthActionSelection
{
    public const string Trigger="stardew.initial-growth";
    public const string Action="stardew.growth.multiplier";
    public static double? Select(PhenotypeEffectPlan plan)
    {
        if(plan==null||!plan.CanApply||plan.TriggerId!=Trigger)return null;
        var actions=plan.Intents.Where(i=>i.ActionId==Action).ToArray();
        if(actions.Length==0)return 1d;
        if(actions.Length!=1||actions[0].SubjectId!=plan.MaterialId)return null;
        try
        {
            using var json=JsonDocument.Parse(actions[0].Payload);
            return json.RootElement.ValueKind==JsonValueKind.Number&&
                json.RootElement.TryGetDouble(out var value)&&double.IsFinite(value)&&value>0?value:null;
        }
        catch(JsonException){return null;}
    }
}
