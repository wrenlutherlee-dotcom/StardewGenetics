using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Content;

namespace StardewGenetics.Base;

/// <summary>Base 官方遗传资源资产的解析与目录校验；正式校验和注册仍由 Host/Core 完成。</summary>
internal static class BaseOfficialContent
{
    internal const string OwnerId="StardewGenetics.Base";
    internal const string RelativePath="assets/genetics.json";
    internal const string SchemaId="StardewGenetics.Base.schema.crop.v1";
    internal const string ParsnipSpeciesId="StardewGenetics.Base.species.crop.parsnip";
    internal const string PotatoSpeciesId="StardewGenetics.Base.species.crop.potato";
    internal const string SampleEffectId="StardewGenetics.Base.effect.sample_vigor";
    internal const string SampleTraitId="StardewGenetics.Base.trait.sample_vigor";

    private static readonly JsonSerializerOptions Options=new()
    {
        PropertyNameCaseInsensitive=true,
        Converters={new JsonStringEnumConverter(null,false)}
    };

    /// <summary>从 Base 模组目录加载官方资产，并包装为正式最终资产所需的按所有者索引字典。</summary>
    internal static Dictionary<string,GeneticContentPack> LoadAsset(string modDirectory)
    {
        if(string.IsNullOrWhiteSpace(modDirectory))
            throw new ArgumentException("Mod directory required.",nameof(modDirectory));
        return ParseAsset(File.ReadAllText(Path.Combine(modDirectory,"assets","genetics.json")));
    }

    /// <summary>解析官方声明式内容；完整领域校验仍由 Host 调用现有 ContentPackLoader 完成。</summary>
    internal static Dictionary<string,GeneticContentPack> ParseAsset(string json)
    {
        var pack=JsonSerializer.Deserialize<GeneticContentPack>(json,Options)
            ??throw new InvalidDataException("Base official genetic content is empty.");
        if(!string.Equals(pack.OwnerId,OwnerId,StringComparison.Ordinal))
            throw new InvalidDataException(
                $"Base official genetic content owner '{pack.OwnerId}' does not match '{OwnerId}'.");
        return new Dictionary<string,GeneticContentPack>(StringComparer.Ordinal){[OwnerId]=pack};
    }

    /// <summary>校验冻结后的公共目录包含 Base 官方样本资源；缺失时返回诊断信息。</summary>
    internal static string? ValidateCatalog(GeneticsCatalog? catalog)
    {
        if(catalog==null)return "Host query catalog is unavailable after registration completion.";
        if(!catalog.RulesFrozen||string.IsNullOrWhiteSpace(catalog.EffectiveRuleFingerprint))
            return "Host rules are not frozen with an effective fingerprint.";
        var missing=new List<string>();
        if(!catalog.Schemas.Any(schema=>schema.Identity.Id==SchemaId))
            missing.Add($"schema '{SchemaId}'");
        foreach(var species in new[]{ParsnipSpeciesId,PotatoSpeciesId})
            if(!catalog.Species.Any(definition=>definition.Id==species))
                missing.Add($"species '{species}'");
        if(!catalog.Effects.Any(effect=>effect.Id==SampleEffectId))
            missing.Add($"effect '{SampleEffectId}'");
        if(!catalog.Traits.Any(trait=>trait.Id==SampleTraitId))
            missing.Add($"trait '{SampleTraitId}'");
        return missing.Count==0
            ?null
            :"Base official genetic content is missing from the frozen catalog: "+string.Join(", ",missing)+".";
    }
}
