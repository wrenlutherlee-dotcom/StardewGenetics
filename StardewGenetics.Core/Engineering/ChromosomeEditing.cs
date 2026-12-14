using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;
using System.Globalization;

namespace StardewGenetics.Core.Engineering;

/// <summary>整条染色体编辑保留所有连锁位点的副本顺序；不接受相位不完整的材料。</summary>
public sealed class ChromosomeEditing
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly GametePermissions permissions;
    public ChromosomeEditing(DefinitionRegistry definitions,GametePermissions permissions)
    { this.definitions=definitions; validation=new(definitions); this.permissions=permissions; }

    public const string Cut="core.engineering.chromosome_cut";
    public const string Delete="core.engineering.chromosome_delete";
    public const string Insert="core.engineering.chromosome_insert";

    public void Register(OperationRegistry registry)
    {
        registry.Register(new(Cut,1,GeneticMaterialKind.Gamete,r=>Select(r,true)));
        registry.Register(new(Delete,1,GeneticMaterialKind.Gamete,r=>Select(r,false)));
        registry.Register(new(Insert,2,GeneticMaterialKind.Gamete,Merge));
    }

    private static OperationResult Reject(string error)=>new(false,Array.Empty<GeneticRecord>(),error);
    private static int Count(GeneticMaterial m,int chromosome)=>m.Chromosomes.GetValueOrDefault(chromosome,m.Ploidy);

    private bool Whole(GeneticRecord r,GenomeSchema schema)=>
        validation.Validate(r).Count==0 && r.Material.Kind==GeneticMaterialKind.Gamete &&
        schema.Loci.All(l=> (r.Material.Genes.TryGetValue(l.Id,out var copies)?copies.Count:0)==Count(r.Material,l.Chromosome));

    private OperationResult Select(OperationRequest request,bool cut)
    {
        var source=request.Inputs[0];
        var m=source.Material;
        if(!definitions.TryGetSchema(m.Identity.Schema,out var schema) || !Whole(source,schema!))
            return Reject("core.engineering.incomplete_phase");
        var p=request.Parameters;
        if(p==null || p.Count!=2 || !p.TryGetValue("chromosome",out var c) || !p.TryGetValue("index",out var i) ||
            !int.TryParse(c,NumberStyles.None,CultureInfo.InvariantCulture,out int number) ||
            !int.TryParse(i,NumberStyles.None,CultureInfo.InvariantCulture,out int index) ||
            !schema!.Chromosomes.Any(x=>x.Number==number) || index>=Count(m,number))
            return Reject("core.engineering.invalid_selection");
        var counts=new Dictionary<int,int>();
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var chr in schema.Chromosomes)
        {
            var indices=Enumerable.Range(0,Count(m,chr.Number))
                .Where(j=>(chr.Number==number && j==index)==cut).ToArray();
            counts[chr.Number]=indices.Length;
            foreach(var locus in schema.Loci.Where(l=>l.Chromosome==chr.Number))
                if(indices.Length>0) genes[locus.Id]=indices.Select(j=>m.Genes[locus.Id][j]).ToArray();
        }
        return Product(source,counts,genes,request.OperationId);
    }

    private OperationResult Merge(OperationRequest request)
    {
        var target=request.Inputs[0]; var donor=request.Inputs[1];
        var a=target.Material; var b=donor.Material;
        if(a.Identity.Schema!=b.Identity.Schema || !definitions.TryGetSchema(a.Identity.Schema,out var schema) ||
            !Whole(target,schema!) || !Whole(donor,schema!) ||
            !permissions.Has(donor,GametePermissions.IgnoreSpeciesRestriction))
            return Reject("core.engineering.incompatible_donor");
        if(request.Parameters is { Count:>0 }) return Reject("core.operation.invalid_parameter");
        var counts=new Dictionary<int,int>();
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var chr in schema!.Chromosomes)
        {
            long total=(long)Count(a,chr.Number)+Count(b,chr.Number);
            if(total>int.MaxValue) return Reject("core.engineering.capacity");
            counts[chr.Number]=(int)total;
            foreach(var locus in schema.Loci.Where(l=>l.Chromosome==chr.Number))
                if(total>0) genes[locus.Id]=(a.Genes.GetValueOrDefault(locus.Id)??Array.Empty<string>())
                    .Concat(b.Genes.GetValueOrDefault(locus.Id)??Array.Empty<string>()).ToArray();
        }
        return Product(target,counts,genes,request.OperationId);
    }

    private OperationResult Product(GeneticRecord source,Dictionary<int,int> counts,
        Dictionary<string,IReadOnlyList<string>> genes,string operation)
    {
        var result=source with { Material=source.Material with {
            Ploidy=counts.Values.DefaultIfEmpty(0).Max(), Chromosomes=counts, Genes=genes,
            CopyIndices=new Dictionary<string,IReadOnlyList<int>>()
        }, Annotations=source.Annotations with {
            Modifications=source.Annotations.Modifications.Append(new GeneticModification(operation)).ToArray()
        }};
        return validation.Validate(result).Count==0?new(true,new[]{result}):Reject("core.operation.invalid_output");
    }
}
