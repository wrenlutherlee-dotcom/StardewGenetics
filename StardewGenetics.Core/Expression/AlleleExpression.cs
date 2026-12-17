using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Expression;

public enum AlleleExpressionMode { Dominance, Codominance, Dosage }
public enum DosageBasis { PresentCopies, ChromosomeCopies }
public sealed record AlleleDose(string AlleleId,int Copies,int Dominance,double Fraction,bool Expressed);
public sealed record LocusExpression(string LocusId,int ChromosomeCopies,int MissingCopies,
    IReadOnlyList<AlleleDose> Alleles);

/// <summary>通用位点表达；不绑定任何游戏性状。</summary>
public sealed class AlleleExpression
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    public AlleleExpression(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); }

    public LocusExpression Evaluate(GeneticRecord record,string locusId,
        AlleleExpressionMode mode=AlleleExpressionMode.Dominance,
        DosageBasis basis=DosageBasis.ChromosomeCopies)
    {
        if(validation.Validate(record).Count!=0 || record.Material.Kind!=GeneticMaterialKind.Individual ||
            !Enum.IsDefined(typeof(AlleleExpressionMode),mode) || !Enum.IsDefined(typeof(DosageBasis),basis) ||
            !definitions.TryGetSchema(record.Material.Identity.Schema,out var schema))
            throw new ArgumentException("Invalid expression input.");
        return EvaluateValidated(record,locusId,mode,basis,schema!);
    }

    internal LocusExpression EvaluateValidated(GeneticRecord record,string locusId,
        AlleleExpressionMode mode,DosageBasis basis,GenomeSchema schema)
    {
        var locus=schema.Loci.FirstOrDefault(l=>l.Id==locusId)
            ?? throw new ArgumentException("Unknown locus.",nameof(locusId));
        var m=record.Material;
        int expected=m.Chromosomes.GetValueOrDefault(locus.Chromosome,m.Ploidy);
        var copies=m.Genes.GetValueOrDefault(locusId)??Array.Empty<string>();
        var present=locus.Alleles.Where(a=>copies.Contains(a.Id)).ToArray();
        int highest=present.Select(a=>a.Dominance).DefaultIfEmpty(int.MinValue).Max();
        int denominator=basis==DosageBasis.PresentCopies?copies.Count:expected;
        var doses=locus.Alleles.OrderBy(a=>a.Id,StringComparer.Ordinal).Select(a=>{
            int count=copies.Count(c=>c==a.Id);
            return new AlleleDose(a.Id,count,a.Dominance,denominator==0?0:(double)count/denominator,
                count>0 && (mode!=AlleleExpressionMode.Dominance || a.Dominance==highest));
        }).ToArray();
        return new(locusId,expected,expected-copies.Count,Array.AsReadOnly(doses));
    }
}
