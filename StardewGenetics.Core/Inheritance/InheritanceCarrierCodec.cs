using System.Security.Cryptography;
using System.Text.Json;
using StardewGenetics.Core.Content;

namespace StardewGenetics.Core.Inheritance;

/// <summary>已装载遗传承载物的版本化稳定序列化；不解释宿主物品或存档格式。</summary>
public static class InheritanceCarrierCodec
{
    public static string Encode(InheritanceCarrier carrier)
    {
        if (InheritanceCarrierValidation.Validate(carrier).Count != 0 || string.IsNullOrWhiteSpace(carrier.MaterialId))
            throw new ArgumentException("Invalid inheritance carrier.", nameof(carrier));
        return JsonSerializer.Serialize(carrier);
    }

    public static bool TryDecode(string? raw, out InheritanceCarrier? carrier)
    {
        carrier = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            var decoded = JsonSerializer.Deserialize<InheritanceCarrier>(raw);
            if (decoded == null || InheritanceCarrierValidation.Validate(decoded).Count != 0 ||
                string.IsNullOrWhiteSpace(decoded.MaterialId)) return false;
            carrier = decoded;
            return true;
        }
        catch (JsonException) { return false; }
        catch (NotSupportedException) { return false; }
    }
}

/// <summary>承载物不可变载荷指纹；不包含材料身份，用于等价/溯源与堆叠比对。</summary>
public static class InheritanceCarrierFingerprint
{
    public static string Compute(InheritanceCarrier? carrier)
    {
        if (carrier == null || carrier.Payload == null ||
            InheritanceCarrierValidation.Validate(carrier, requireMaterialId: false).Count != 0)
            throw new ArgumentException("Invalid inheritance carrier.", nameof(carrier));
        return Compute(carrier.Payload);
    }

    public static string Compute(InheritanceCarrierPayload? payload)
    {
        if (payload == null) throw new ArgumentException("Carrier payload required.", nameof(payload));
        var element = JsonSerializer.SerializeToElement(new
        {
            Format = "sg-inheritance-carrier-v1",
            payload.DefinitionId,
            payload.ResourceId,
            payload.SourceSpeciesId,
            Schema = payload.SourceSchema,
            payload.LocusId,
            payload.SourceCopyPosition,
            payload.AlleleId,
            payload.SourceMaterialId,
            payload.ExtractedAt,
            payload.TraceId
        });
        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream)) CanonicalJson.Write(writer, element);
        return "sg-inheritance-carrier-v1:" +
            Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
}
