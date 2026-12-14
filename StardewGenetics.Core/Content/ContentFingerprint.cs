using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Content;

/// <summary>内容包声明指纹；不是运行时全部规则的指纹。保留数组顺序及染色体相位。</summary>
public static class ContentFingerprint
{
    public static string Compute(IEnumerable<GeneticContentPack> packs)
    {
        var ordered=packs.OrderBy(p=>p.OwnerId,StringComparer.Ordinal).Select(p=>p with {
            Dependencies=p.Dependencies.OrderBy(d=>d,StringComparer.Ordinal).ToArray()
        }).ToArray();
        var element=JsonSerializer.SerializeToElement(ordered);
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream)) Write(writer,element);
        return "sg-content-v1:"+Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
    private static void Write(Utf8JsonWriter writer,JsonElement element)
    {
        switch(element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach(var p in element.EnumerateObject().OrderBy(p=>p.Name,StringComparer.Ordinal))
                {writer.WritePropertyName(p.Name);Write(writer,p.Value);}
                writer.WriteEndObject();break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach(var item in element.EnumerateArray())Write(writer,item);
                writer.WriteEndArray();break;
            default:element.WriteTo(writer);break;
        }
    }
}
