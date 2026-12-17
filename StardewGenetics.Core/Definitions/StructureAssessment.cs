using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Definitions;

public sealed record StructureIssue(string Type,int Chromosome,string? Locus,long Count);
public sealed record StructureReport(bool Valid,bool Complete,bool PhaseKnown,
    IReadOnlyList<StructureIssue> Issues);

/// <summary>结构状态是派生数据，不写回历史异常记录。</summary>
public sealed class StructureAssessment
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    public StructureAssessment(DefinitionRegistry definitions)
    { this.definitions=definitions; validation=new(definitions); }

    public StructureReport Evaluate(GeneticRecord record)
    {
        if(validation.Validate(record).Count!=0 ||
            !definitions.TryGetSchema(record.Material.Identity.Schema,out var schema) ||
            !definitions.TryGetSpecies(record.Material.Identity.SpeciesId,out var species))
            return new(false,false,false,Array.Empty<StructureIssue>());
        return EvaluateValidated(record,schema!,species!);
    }

    internal StructureReport EvaluateValidated(GeneticRecord record,GenomeSchema schema,SpeciesDefinition species)
    {
        var m=record.Material;
        var issues=new List<StructureIssue>();
        bool phaseKnown=true;
        foreach(var chr in schema.Chromosomes.OrderBy(c=>c.Number))
        {
            int actual=m.Chromosomes.GetValueOrDefault(chr.Number,m.Ploidy);
            long delta=(long)actual-m.Ploidy;
            if(delta!=0) issues.Add(new(delta<0?"chromosome_loss":"chromosome_gain",chr.Number,null,Math.Abs(delta)));
            // 物种模板未启用的位点不是必需位点；实际存在的位点仍接受结构检查。
            foreach(var locus in schema.Loci.Where(l=>l.Chromosome==chr.Number &&
                (species.InitialGenes.ContainsKey(l.Id)||m.Genes.ContainsKey(l.Id))))
            {
                int copies=m.Genes.TryGetValue(locus.Id,out var alleles)?alleles.Count:0;
                long difference=(long)copies-actual;
                if(difference!=0) issues.Add(new(difference<0?"locus_copy_missing":"locus_copy_extra",
                    chr.Number,locus.Id,Math.Abs(difference)));
                if(!CopyPositions.TryGet(m,locus.Id,chr.Number,out _))
                { phaseKnown=false; issues.Add(new("phase_unknown",chr.Number,locus.Id,1)); }
            }
        }
        if(m.Ploidy==0 || m.Genes.Count==0) issues.Add(new("empty_material",0,null,1));
        return new(true,issues.Count==0,phaseKnown,issues.AsReadOnly());
    }
}
