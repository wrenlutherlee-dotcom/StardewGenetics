using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Definitions;

/// <summary>当前已注册结构与初始模板的确定性指纹；未来规则另行纳入版本化算法。</summary>
public static class DefinitionFingerprint
{
    public static string Compute(GenomeSchema schema, SpeciesDefinition species)
    {
        if (schema.Identity != species.Schema) throw new ArgumentException("Schema reference mismatch.");
        var canonical = new
        {
            Format = "sg-definition-v1",
            Schema = schema.Identity,
            Species = species.Id,
            Chromosomes = schema.Chromosomes.OrderBy(c => c.Number).ToArray(),
            Loci = schema.Loci.OrderBy(l => l.Id, StringComparer.Ordinal).Select(l => new
            {
                l.Id, l.Chromosome, l.Position,
                Alleles = l.Alleles.OrderBy(a => a.Id, StringComparer.Ordinal).ToArray()
            }).ToArray(),
            species.InitialPloidy,
            InitialGenes = species.InitialGenes.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => new { Locus = p.Key, Copies = p.Value.ToArray() }).ToArray()
        };
        return "sg-definition-v1:" + Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(canonical)));
    }
}
