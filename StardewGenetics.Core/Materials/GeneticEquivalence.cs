using System.Text;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Materials;

/// <summary>比较完整同源染色体单元，忽略副本编号而保留连锁相位及缺失位置。</summary>
public sealed class GeneticEquivalence
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    public GeneticEquivalence(DefinitionRegistry definitions)
    {this.definitions=definitions;validation=new(definitions);}

    public bool Equivalent(GeneticRecord first,GeneticRecord second)
    {
        if(validation.Validate(first).Count!=0 || validation.Validate(second).Count!=0) return false;
        var a=first.Material;var b=second.Material;
        if(a.Identity.SpeciesId!=b.Identity.SpeciesId || a.Identity.Schema!=b.Identity.Schema ||
            a.Kind!=b.Kind || a.Ploidy!=b.Ploidy ||
            !definitions.TryGetSchema(a.Identity.Schema,out var schema)) return false;
        foreach(var c in schema!.Chromosomes)
        {
            int n=a.Chromosomes.GetValueOrDefault(c.Number,a.Ploidy);
            if(n!=b.Chromosomes.GetValueOrDefault(c.Number,b.Ploidy)) return false;
            var loci=schema.Loci.Where(l=>l.Chromosome==c.Number).OrderBy(l=>l.Id,StringComparer.Ordinal).ToArray();
            if(loci.Length==0) continue;
            var left=Signatures(a,c.Number,n,loci);var right=Signatures(b,c.Number,n,loci);
            if(left==null || right==null || !left.SequenceEqual(right,StringComparer.Ordinal)) return false;
        }
        return true;
    }

    private static string[]? Signatures(GeneticMaterial m,int chromosome,int n,LocusSpec[] loci)
    {
        var slots=Enumerable.Range(0,n).Select(_=>new string?[loci.Length]).ToArray();
        for(int j=0;j<loci.Length;j++)
        {
            var l=loci[j];
            if(!CopyPositions.TryGet(m,l.Id,chromosome,out var indices)) return null;
            if(!m.Genes.TryGetValue(l.Id,out var values)) continue;
            for(int k=0;k<indices.Count;k++) slots[indices[k]][j]=values[k];
        }
        return slots.Select(Signature).OrderBy(v=>v,StringComparer.Ordinal).ToArray();
    }

    private static string Signature(string?[] alleles)
    {
        var builder=new StringBuilder();
        foreach(var allele in alleles)
        {
            if(allele==null){builder.Append("!;");continue;}
            builder.Append(allele.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
            builder.Append(':').Append(allele).Append(';');
        }
        return builder.ToString();
    }
}
