using System.Text.Json;

namespace StardewGenetics.Core.Content;

/// <summary>跨内容与规则指纹共用的规范化 JSON 递归写入；对象属性按 Ordinal 排序并保留数组顺序。</summary>
internal static class CanonicalJson
{
    internal static void Write(Utf8JsonWriter writer,JsonElement element)
    {
        switch(element.ValueKind)
        {
            case JsonValueKind.Object:
                writer.WriteStartObject();
                foreach(var p in element.EnumerateObject().OrderBy(p=>p.Name,StringComparer.Ordinal))
                {
                    writer.WritePropertyName(p.Name);
                    Write(writer,p.Value);
                }
                writer.WriteEndObject();
                break;
            case JsonValueKind.Array:
                writer.WriteStartArray();
                foreach(var item in element.EnumerateArray())Write(writer,item);
                writer.WriteEndArray();
                break;
            default:
                element.WriteTo(writer);
                break;
        }
    }
}
