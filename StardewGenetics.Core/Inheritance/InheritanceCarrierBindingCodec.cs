using System.Text.Json;
using StardewGenetics.Core.History;

namespace StardewGenetics.Core.Inheritance;

/// <summary>已装载承载物物品堆叠的版本化身份引用；与旧 MaterialBinding v1 分离，不解析整份遗传材料。</summary>
public sealed record InheritanceCarrierBinding(int Version, string SaveId, string CarrierMaterialId);

public enum InheritanceCarrierBindingStatus
{
    Unbound, Invalid, ForeignSave, Missing, Inactive, QuantityMismatch, ResourceMismatch,
    PayloadMismatch, Resolved
}

public sealed record InheritanceCarrierBindingResult(
    InheritanceCarrierBindingStatus Status,
    TrackedCarrier? Carrier = null);

/// <summary>承载物绑定编解码与解析；一叠等价载体对应一个受管载体批次身份与精确数量。</summary>
public static class InheritanceCarrierBindingCodec
{
    private static bool Valid(InheritanceCarrierBinding? value) => value != null && value.Version == 1 &&
        !string.IsNullOrWhiteSpace(value.SaveId) && !string.IsNullOrWhiteSpace(value.CarrierMaterialId);

    public static string Encode(InheritanceCarrierBinding value) => Valid(value)
        ? JsonSerializer.Serialize(value) : throw new ArgumentException("Invalid carrier binding.");

    public static bool TryDecode(string? raw, out InheritanceCarrierBinding? binding)
    {
        binding = null;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        try
        {
            var decoded = JsonSerializer.Deserialize<InheritanceCarrierBinding>(raw);
            if (!Valid(decoded)) return false;
            binding = decoded;
            return true;
        }
        catch (JsonException) { return false; }
        catch (NotSupportedException) { return false; }
    }

    /// <summary>解析并核验权威载体、数量、资源与可选载荷指纹；不自动修复或生成载荷。</summary>
    public static InheritanceCarrierBindingResult Resolve(string? raw, string saveId, int quantity,
        Func<string, TrackedCarrier?> find, string? resourceId = null, string? payloadFingerprint = null)
    {
        if (raw == null) return new(InheritanceCarrierBindingStatus.Unbound);
        if (!TryDecode(raw, out var binding)) return new(InheritanceCarrierBindingStatus.Invalid);
        if (binding!.SaveId != saveId) return new(InheritanceCarrierBindingStatus.ForeignSave);
        var carrier = find(binding.CarrierMaterialId);
        if (carrier?.Carrier == null || carrier.Carrier.MaterialId != binding.CarrierMaterialId)
            return new(InheritanceCarrierBindingStatus.Missing);
        if (carrier.State != "core.active" && carrier.State != "core.stored")
            return new(InheritanceCarrierBindingStatus.Inactive);
        if (quantity <= 0 || carrier.Quantity != quantity)
            return new(InheritanceCarrierBindingStatus.QuantityMismatch);
        if (resourceId != null && carrier.Carrier.Payload?.ResourceId != resourceId)
            return new(InheritanceCarrierBindingStatus.ResourceMismatch);
        if (payloadFingerprint != null &&
            InheritanceCarrierFingerprint.Compute(carrier.Carrier.Payload) != payloadFingerprint)
            return new(InheritanceCarrierBindingStatus.PayloadMismatch);
        return new(InheritanceCarrierBindingStatus.Resolved, carrier);
    }
}
