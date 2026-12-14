using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Runtime;

/// <summary>实际注册的声明规则指纹，不序列化执行委托。宿主代码版本须另行纳入运行时指纹。</summary>
public static class EffectiveRuleRevision
{
    internal static string Compute(GeneticsCore core,EffectiveReproductionSettings settings)
    {
        var payload=new {
            Schemas=core.Definitions.ExportSchemas().Select(s=>s with {
                Chromosomes=s.Chromosomes.OrderBy(c=>c.Number).ToArray(),
                Loci=s.Loci.OrderBy(l=>l.Id,StringComparer.Ordinal).Select(l=>l with {
                    Alleles=l.Alleles.OrderBy(a=>a.Id,StringComparer.Ordinal).ToArray()
                }).ToArray()
            }).ToArray(),
            Species=core.Definitions.ExportSpecies(),
            Bindings=core.Bindings.Export(),
            Reproduction=core.ReproductionRules.Export().Select(r=>r with {
                CompatibleSpecies=Sorted(r.CompatibleSpecies)
            }).ToArray(),
            Development=core.Development.Export().Select(r=>r with {
                RequiredLoci=Sorted(r.RequiredLoci),LethalAbnormalityTypes=Sorted(r.LethalAbnormalityTypes),
                SterileAbnormalityTypes=Sorted(r.SterileAbnormalityTypes)
            }).ToArray(),
            Settings=settings,
            Mutations=core.Mutations.Export(),
            Interactions=core.Interactions.Export(),
            Traits=core.Traits.Export(),
            Dosage=core.Dosage.Export(),
            Effects=core.Phenotypes.Export(),
            Permissions=core.Permissions.Export(),
            Operations=core.Engineering.ExportSignatures(),
            Carriers=core.Carriers.Export().Select(c=>c with {AllowedKinds=c.AllowedKinds.OrderBy(k=>k).ToArray()}).ToArray(),
            Recipes=core.Recipes.Export().Select(r=>r with {Resources=r.Resources.OrderBy(x=>x.ResourceId,StringComparer.Ordinal).ToArray()}).ToArray()
        };
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream)) Write(writer,JsonSerializer.SerializeToElement(payload));
        return "sg-effective-v2:"+Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
    private static string[] Sorted(IEnumerable<string> values)=>values.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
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
