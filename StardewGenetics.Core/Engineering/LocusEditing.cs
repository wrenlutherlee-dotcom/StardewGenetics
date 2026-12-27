using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;
using System.Globalization;

namespace StardewGenetics.Core.Engineering;

/// <summary>只替换已有副本，不压缩或重新排序连锁位点。</summary>
public sealed class LocusEditing
{
    public const string Replace="core.engineering.allele_replace";
    public const string Induce="core.engineering.induce";
    private readonly DefinitionRegistry definitions;
    private readonly MutationService mutations;
    private readonly GametePermissions permissions;
    public LocusEditing(DefinitionRegistry definitions,MutationService mutations,GametePermissions permissions)
    { this.definitions=definitions; this.mutations=mutations; this.permissions=permissions; }

    public void Register(OperationRegistry registry,Random random)
    {
        registry.Register(new(Replace,2,GeneticMaterialKind.Gamete,ReplaceCopy));
        registry.Register(new(Induce,1,GeneticMaterialKind.Gamete,r=>InduceCopy(r,r.CalculationRandom??random)));
    }

    private static OperationResult Reject(string error)=>new(false,Array.Empty<GeneticRecord>(),error);
    private static bool Index(IReadOnlyDictionary<string,string> p,string key,out int index)
    { index=-1; return p.TryGetValue(key,out var raw) && int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out index); }

    private bool Select(GeneticRecord record,IReadOnlyDictionary<string,string>? p,out string locus,out int index)
    {
        locus=""; index=-1;
        if(p==null || !p.TryGetValue("locus",out var id) || !Index(p,"index",out index) ||
            !definitions.TryGetSchema(record.Material.Identity.Schema,out var schema)) return false;
        var spec=schema!.Loci.FirstOrDefault(l=>l.Id==id);
        if(spec==null || !record.Material.Genes.TryGetValue(id,out var copies) ||
            copies.Count!=record.Material.Chromosomes.GetValueOrDefault(spec.Chromosome,record.Material.Ploidy) ||
            index>=copies.Count) return false;
        locus=id; return true;
    }

    private OperationResult ReplaceCopy(OperationRequest request)
    {
        var target=request.Inputs[0]; var donor=request.Inputs[1]; var p=request.Parameters;
        if(p==null || p.Count!=3 || !SelectReplacement(target,p,out var locus,out int index) ||
            !Index(p,"donorIndex",out int donorIndex) ||
            target.Material.Identity.Schema!=donor.Material.Identity.Schema ||
            !permissions.Has(donor,GametePermissions.IgnoreSpeciesRestriction) ||
            !definitions.TryGetSchema(target.Material.Identity.Schema,out var schema))
            return Reject("core.engineering.invalid_selection");
        var locusSpec=schema!.Loci.FirstOrDefault(l=>l.Id==locus);
        if(locusSpec==null || !donor.Material.Genes.TryGetValue(locus,out var source) ||
            !CopyPositions.TryGet(donor.Material,locus,locusSpec.Chromosome,out var donorPositions))
            return Reject("core.engineering.invalid_selection");
        int donorArrayIndex=-1;
        for(int i=0;i<donorPositions.Count;i++)
            if(donorPositions[i]==donorIndex){donorArrayIndex=i;break;}
        if(donorArrayIndex<0) return Reject("core.engineering.invalid_selection");
        var copies=target.Material.Genes[locus].ToArray();
        if(copies[index]==source[donorArrayIndex]) return Reject("core.engineering.no_change");
        copies[index]=source[donorArrayIndex];
        var genes=target.Material.Genes.ToDictionary(x=>x.Key,x=>x.Value,StringComparer.Ordinal);
        genes[locus]=Array.AsReadOnly(copies);
        return Product(target with { Material=target.Material with { Genes=genes }},Replace);
    }

    private bool SelectReplacement(GeneticRecord record,IReadOnlyDictionary<string,string>? p,
        out string locus,out int index)
    {
        locus=""; index=-1;
        if(p==null || !p.TryGetValue("locus",out var id) || !Index(p,"index",out int copyPosition) ||
            !definitions.TryGetSchema(record.Material.Identity.Schema,out var schema))return false;
        var spec=schema!.Loci.FirstOrDefault(l=>l.Id==id);
        if(spec==null || !record.Material.Genes.TryGetValue(id,out var copies) ||
            !CopyPositions.TryGet(record.Material,id,spec.Chromosome,out var positions) ||
            positions.Count!=copies.Count)return false;
        for(int i=0;i<positions.Count;i++)
            if(positions[i]==copyPosition){locus=id;index=i;return true;}
        return false;
    }

    private OperationResult InduceCopy(OperationRequest request,Random random)
    {
        var p=request.Parameters;
        if(p==null || p.Count!=3 || !Select(request.Inputs[0],p,out var locus,out int index) ||
            !p.TryGetValue("trigger",out var trigger) || string.IsNullOrWhiteSpace(trigger))
            return Reject("core.engineering.invalid_selection");
        var outcome=mutations.Induce(request.Inputs[0],trigger,locus,index,random);
        return outcome.Events.Count==0?Reject("core.engineering.no_mutation_direction"):Product(outcome.Record,Induce);
    }

    private static OperationResult Product(GeneticRecord record,string operation)=>new(true,new[]{
        record with { Annotations=record.Annotations with {
            Modifications=record.Annotations.Modifications.Append(new GeneticModification(operation)).ToArray()
        }}
    });
}
