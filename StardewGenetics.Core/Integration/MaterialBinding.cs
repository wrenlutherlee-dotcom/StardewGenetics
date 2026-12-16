using System.Text.Json;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Integration;

public sealed record MaterialBinding(int Version,string SaveId,string MaterialId);
public enum MaterialBindingStatus { Unbound, Invalid, ForeignSave, Missing, Inactive, QuantityMismatch, SpeciesMismatch, KindMismatch, Resolved }
public sealed record MaterialBindingResult(MaterialBindingStatus Status,TrackedMaterial? Material=null);

/// <summary>物品只保存身份引用；解析时核验权威材料，不自动修复或生成遗传信息。</summary>
public static class MaterialBindingCodec
{
    private static bool Valid(MaterialBinding? value)=>value!=null&&value.Version==1&&
        !string.IsNullOrWhiteSpace(value.SaveId)&&!string.IsNullOrWhiteSpace(value.MaterialId);
    public static string Encode(MaterialBinding value)=>Valid(value)?JsonSerializer.Serialize(value):
        throw new ArgumentException("Invalid material binding.");
    /// <summary>只解析版本化身份引用，不代表权威材料已授权或有效。</summary>
    public static bool TryDecode(string? raw,out MaterialBinding? binding)
    {
        binding=null;
        if(string.IsNullOrWhiteSpace(raw))return false;
        try
        {
            var decoded=JsonSerializer.Deserialize<MaterialBinding>(raw);
            if(!Valid(decoded))return false;
            binding=decoded;
            return true;
        }
        catch(JsonException){return false;}
    }

    public static MaterialBindingResult Resolve(string? raw,string saveId,int quantity,
        Func<string,TrackedMaterial?> find,string? speciesId=null,GeneticMaterialKind? kind=null)
    {
        if(raw==null)return new(MaterialBindingStatus.Unbound);
        if(!TryDecode(raw,out var binding))return new(MaterialBindingStatus.Invalid);
        if(binding!.SaveId!=saveId)return new(MaterialBindingStatus.ForeignSave);
        var material=find(binding.MaterialId);
        if(material==null||material.Record.MaterialId!=binding.MaterialId)return new(MaterialBindingStatus.Missing);
        if(material.State!="core.active"&&material.State!="core.stored")return new(MaterialBindingStatus.Inactive);
        if(quantity<=0||material.Quantity!=quantity)return new(MaterialBindingStatus.QuantityMismatch);
        if(speciesId!=null&&material.Record.Material.Identity.SpeciesId!=speciesId)return new(MaterialBindingStatus.SpeciesMismatch);
        if(kind!=null&&material.Record.Material.Kind!=kind)return new(MaterialBindingStatus.KindMismatch);
        return new(MaterialBindingStatus.Resolved,material);
    }
}
