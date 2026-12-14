using System.Security.Cryptography;
using System.Text.Json;
using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Operations;

/// <summary>规范化字典顺序，保留遗传副本、输入及历史记录顺序。</summary>
public static class RequestFingerprint
{
    public static string Compute(string operationId,string rulesRevision,IReadOnlyList<GeneticRecord> inputs,
        IReadOnlyDictionary<string,string>? parameters=null,IReadOnlyList<string>? inputIdentities=null)
    {
        if(string.IsNullOrWhiteSpace(operationId)||string.IsNullOrWhiteSpace(rulesRevision)||inputs==null ||
            inputs.Any(r=>ContractValidation.Validate(r).Count!=0 || r.Material.CopyIndices==null) ||
            inputIdentities!=null && (inputIdentities.Count!=inputs.Count || inputIdentities.Any(string.IsNullOrWhiteSpace)))
            throw new ArgumentException("Invalid fingerprint input.");
        var payload=new {
            Format="sg-request-v2",Operation=operationId,Rules=rulesRevision,
            Inputs=inputs.Select(r=>new {
                r.DataVersion,r.MaterialId,r.Material.Identity,r.Material.Kind,r.Material.Ploidy,
                Chromosomes=r.Material.Chromosomes.OrderBy(p=>p.Key).ToArray(),
                Genes=r.Material.Genes.OrderBy(p=>p.Key,StringComparer.Ordinal).ToArray(),
                CopyIndices=r.Material.CopyIndices.OrderBy(p=>p.Key,StringComparer.Ordinal).ToArray(),
                r.Lineage,r.Annotations
            }).ToArray(),
            InputIdentities=inputIdentities?.ToArray(),
            Parameters=parameters?.OrderBy(p=>p.Key,StringComparer.Ordinal).ToArray()
        };
        return "sg-request-v2:"+Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(payload)));
    }
}
