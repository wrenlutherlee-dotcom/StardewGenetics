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

    // 完整只表示实际携带位点的相位和副本位置明确，不要求 Schema 或物种模板中的全部可选位点出现。
    private bool Whole(GeneticRecord r,GenomeSchema schema)
    {
        if(validation.Validate(r).Count!=0 || r.Material.Kind!=GeneticMaterialKind.Gamete)return false;
        var m=r.Material;
        foreach(var pair in m.Genes)
        {
            var locus=schema.Loci.FirstOrDefault(l=>l.Id==pair.Key);
            if(locus==null || !CopyPositions.TryGet(m,pair.Key,locus.Chromosome,out var positions) ||
                positions.Count!=pair.Value.Count)return false;
            int copies=Count(m,locus.Chromosome);
            if(positions.Any(i=>i<0 || i>=copies))return false;
        }
        return true;
    }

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
        var positions=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        foreach(var chr in schema.Chromosomes)
        {
            int original=Count(m,chr.Number);
            var kept=Enumerable.Range(0,original)
                .Where(j=>cut?(chr.Number==number && j==index):!(chr.Number==number && j==index)).ToArray();
            counts[chr.Number]=kept.Length;
            var mapped=kept.Select((oldPosition,newPosition)=>(oldPosition,newPosition))
                .ToDictionary(p=>p.oldPosition,p=>p.newPosition);
            foreach(var locus in schema.Loci.Where(l=>l.Chromosome==chr.Number && m.Genes.ContainsKey(l.Id)))
            {
                if(!CopyPositions.TryGet(m,locus.Id,chr.Number,out var oldPositions))continue;
                var alleles=m.Genes[locus.Id];
                var selected=new List<(int Position,string Allele)>();
                for(int alleleIndex=0;alleleIndex<oldPositions.Count;alleleIndex++)
                    if(mapped.TryGetValue(oldPositions[alleleIndex],out int position))
                        selected.Add((position,alleles[alleleIndex]));
                if(selected.Count==0)continue;
                selected.Sort((a,b)=>a.Position.CompareTo(b.Position));
                genes[locus.Id]=selected.Select(p=>p.Allele).ToArray();
                var explicitPositions=selected.Select(p=>p.Position).ToArray();
                if(explicitPositions.Length!=kept.Length ||
                    !explicitPositions.SequenceEqual(Enumerable.Range(0,explicitPositions.Length)))
                    positions[locus.Id]=explicitPositions;
            }
        }
        return Product(source,counts,genes,positions,request.OperationId);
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
        var positions=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        foreach(var chr in schema!.Chromosomes)
        {
            long total=(long)Count(a,chr.Number)+Count(b,chr.Number);
            if(total>int.MaxValue) return Reject("core.engineering.capacity");
            counts[chr.Number]=(int)total;
            foreach(var locus in schema.Loci.Where(l=>l.Chromosome==chr.Number))
            {
                var combined=new List<(int Position,string Allele)>();
                if(a.Genes.TryGetValue(locus.Id,out var left))
                {
                    CopyPositions.TryGet(a,locus.Id,chr.Number,out var leftPositions);
                    combined.AddRange(left.Select((allele,i)=>(leftPositions[i],allele)));
                }
                if(b.Genes.TryGetValue(locus.Id,out var right))
                {
                    CopyPositions.TryGet(b,locus.Id,chr.Number,out var rightPositions);
                    int offset=Count(a,chr.Number);
                    combined.AddRange(right.Select((allele,i)=>(offset+rightPositions[i],allele)));
                }
                if(combined.Count==0)continue;
                combined.Sort((x,y)=>x.Position.CompareTo(y.Position));
                genes[locus.Id]=combined.Select(p=>p.Allele).ToArray();
                var explicitPositions=combined.Select(p=>p.Position).ToArray();
                if(explicitPositions.Length!=total ||
                    !explicitPositions.SequenceEqual(Enumerable.Range(0,explicitPositions.Length)))
                    positions[locus.Id]=explicitPositions;
            }
        }
        return Product(target,counts,genes,positions,request.OperationId);
    }

    private OperationResult Product(GeneticRecord source,Dictionary<int,int> counts,
        Dictionary<string,IReadOnlyList<string>> genes,
        Dictionary<string,IReadOnlyList<int>> positions,string operation)
    {
        bool empty=genes.Count==0;
        var result=source with { Material=source.Material with {
            Ploidy=empty?0:counts.Values.DefaultIfEmpty(0).Max(),
            Chromosomes=empty?new Dictionary<int,int>():counts, Genes=genes,
            CopyIndices=positions
        }, Annotations=source.Annotations with {
            Modifications=source.Annotations.Modifications.Append(new GeneticModification(operation)).ToArray()
        }};
        return validation.Validate(result).Count==0?new(true,new[]{result}):Reject("core.operation.invalid_output");
    }
}
