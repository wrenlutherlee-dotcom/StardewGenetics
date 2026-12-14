using System.Globalization;
using System.Text.Json;
namespace StardewGenetics.Core.Integration;

public sealed record FlowerColor(byte Red,byte Green,byte Blue);
/// <summary>花色动作采用明确的 RGB 十六进制值；不隐式混合冲突动作。</summary>
public static class FlowerColorSelection
{
    public const string Trigger="stardew.flower-color";
    public const string Action="stardew.flower.color";
    public static FlowerColor? Select(PhenotypeEffectPlan plan)
    {
        if(plan==null||!plan.CanApply||plan.TriggerId!=Trigger)return null;
        var actions=plan.Intents.Where(i=>i.ActionId==Action).ToArray();
        if(actions.Length!=1||actions[0].SubjectId!=plan.MaterialId)return null;
        try
        {
            using var json=JsonDocument.Parse(actions[0].Payload);
            if(json.RootElement.ValueKind!=JsonValueKind.String)return null;
            var value=json.RootElement.GetString();
            if(value==null||value.Length!=7||value[0]!='#'||
                !uint.TryParse(value.Substring(1),NumberStyles.AllowHexSpecifier,CultureInfo.InvariantCulture,out var rgb))return null;
            return new((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb);
        }
        catch(JsonException){return null;}
    }
}
