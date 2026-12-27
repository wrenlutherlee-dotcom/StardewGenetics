using System.Security.Cryptography;
using System.Text.Json;
using StardewGenetics.Core.Content;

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
        var element=JsonSerializer.SerializeToElement(payload);
        var node=default(System.Text.Json.Nodes.JsonObject);
        System.Text.Json.Nodes.JsonObject Node()=>node??=System.Text.Json.Nodes.JsonNode.Parse(element.GetRawText())!.AsObject();
        var stability=core.Mutations.ExportStabilityRules();
        if(stability.Count>0)Node()["MutationGates"]=JsonSerializer.SerializeToNode(stability);
        if(core.LifecycleDefinitions.HasCustom)
        {
            Node()["LifecycleStates"]=JsonSerializer.SerializeToNode(core.LifecycleDefinitions.ExportStates());
            Node()["LifecycleTransitions"]=JsonSerializer.SerializeToNode(core.LifecycleDefinitions.ExportTransitions());
        }
        var kernels=core.ExportSpeciesKernels();
        if(kernels.Count>0)Node()["SpeciesKernels"]=JsonSerializer.SerializeToNode(kernels);
        if(core.InheritanceDefinitions.AnyRegistered)
        {
            Node()["InheritanceCarriers"]=JsonSerializer.SerializeToNode(core.InheritanceDefinitions.ExportCarriers());
            Node()["InheritanceCapabilities"]=JsonSerializer.SerializeToNode(core.InheritanceDefinitions.ExportCapabilities());
            Node()["InheritanceCompatibility"]=JsonSerializer.SerializeToNode(core.InheritanceDefinitions
                .ExportCompatibility().Select(r=>new {
                    r.Id,r.DonorSpeciesId,r.DonorLocusId,r.RecipientSpeciesId,r.RecipientLocusId,
                    AlleleMapping=r.AlleleMapping?.OrderBy(p=>p.Key,StringComparer.Ordinal)
                        .Select(p=>new{p.Key,p.Value}).ToArray()
                }).ToArray());
        }
        if(core.DefinitionMigrations.HasAny)
            Node()["DefinitionMigrations"]=JsonSerializer.SerializeToNode(core.DefinitionMigrations.Export());
        if(node!=null)element=JsonSerializer.SerializeToElement(node);
        using var stream=new MemoryStream();
        using(var writer=new Utf8JsonWriter(stream))
            CanonicalJson.Write(writer,element);
        return "sg-effective-v2:"+Convert.ToHexString(SHA256.HashData(stream.ToArray())).ToLowerInvariant();
    }
    private static string[] Sorted(IEnumerable<string> values)=>values.OrderBy(x=>x,StringComparer.Ordinal).ToArray();
}
