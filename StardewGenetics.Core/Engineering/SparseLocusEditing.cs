using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;
using System.Globalization;

namespace StardewGenetics.Core.Engineering;

/// <summary>以真实同源副本位置进行局部编辑，不移动其他位点。</summary>
public sealed class SparseLocusEditing
{
    public const string Cut="core.engineering.allele_cut";
    public const string Delete="core.engineering.allele_delete";
    public const string Insert="core.engineering.allele_insert";
    private readonly DefinitionRegistry definitions;
    private readonly GametePermissions permissions;
    public SparseLocusEditing(DefinitionRegistry definitions,GametePermissions permissions)
    { this.definitions=definitions; this.permissions=permissions; }

    public void Register(OperationRegistry registry)
    {
        registry.Register(new(Cut,1,GeneticMaterialKind.Gamete,r=>Remove(r,true)));
        registry.Register(new(Delete,1,GeneticMaterialKind.Gamete,r=>Remove(r,false)));
        registry.Register(new(Insert,2,GeneticMaterialKind.Gamete,Fill));
    }

    private static OperationResult Reject()=>new(false,Array.Empty<GeneticRecord>(),"core.engineering.invalid_selection");
    private static bool Index(IReadOnlyDictionary<string,string> p,string key,out int index)
    { index=-1; return p.TryGetValue(key,out var raw) && int.TryParse(raw,NumberStyles.None,CultureInfo.InvariantCulture,out index); }

    private bool Read(GeneticRecord r,string locus,out int chromosome,out SortedDictionary<int,string> slots)
    {
        chromosome=0; slots=new();
        var m=r.Material;
        if(!definitions.TryGetSchema(m.Identity.Schema,out var schema)) return false;
        var spec=schema!.Loci.FirstOrDefault(l=>l.Id==locus);
        if(spec==null) return false;
        chromosome=spec.Chromosome;
        if(!m.Genes.TryGetValue(locus,out var copies)||copies==null||copies.Count==0)
            return true;
        if(!CopyPositions.TryGet(m,locus,chromosome,out var positions)) return false;
        if(positions.Count!=copies.Count) return false;
        for(int i=0;i<copies.Count;i++) slots.Add(positions[i],copies[i]);
        return true;
    }

    private static GeneticRecord Write(GeneticRecord source,string locus,int chromosome,SortedDictionary<int,string> slots,string operation)
    {
        var m=source.Material;
        var genes=m.Genes.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        var positions=m.CopyIndices.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        genes.Remove(locus); positions.Remove(locus);
        if(slots.Count>0)
        {
            genes[locus]=slots.Values.ToArray();
            if(slots.Count!=m.Chromosomes.GetValueOrDefault(chromosome,m.Ploidy))
                positions[locus]=slots.Keys.ToArray();
        }
        var material=genes.Count==0
            ?m with { Ploidy=0,Chromosomes=new Dictionary<int,int>(),Genes=genes,CopyIndices=positions }
            :m with { Genes=genes,CopyIndices=positions };
        return source with { Material=material,
            Annotations=source.Annotations with {
                Modifications=source.Annotations.Modifications.Append(new GeneticModification(operation)).ToArray()
            }};
    }

    private OperationResult Remove(OperationRequest request,bool cut)
    {
        var source=request.Inputs[0]; var p=request.Parameters;
        if(p==null || p.Count!=2 || !p.TryGetValue("locus",out var locus) || !Index(p,"index",out int index) ||
            !Read(source,locus,out int chromosome,out var slots) || !slots.TryGetValue(index,out var allele))
            return Reject();
        slots.Remove(index);
        var remainder=Write(source,locus,chromosome,slots,request.OperationId);
        if(!cut) return new(true,new[]{remainder});
        // 片段保留来源身份与原副本位置；不自动授予万能权限。
        var fragment=source with { Material=source.Material with {
            Genes=new Dictionary<string,IReadOnlyList<string>>(),
            CopyIndices=new Dictionary<string,IReadOnlyList<int>>()
        }};
        fragment=Write(fragment,locus,chromosome,new SortedDictionary<int,string>{{index,allele}},request.OperationId);
        return new(true,new[]{fragment});
    }

    private OperationResult Fill(OperationRequest request)
    {
        var target=request.Inputs[0]; var donor=request.Inputs[1]; var p=request.Parameters;
        if(p==null || p.Count!=3 || !p.TryGetValue("locus",out var locus) ||
            !Index(p,"index",out int index) || !Index(p,"donorIndex",out int donorIndex) ||
            target.Material.Identity.Schema!=donor.Material.Identity.Schema ||
            !permissions.Has(donor,GametePermissions.IgnoreSpeciesRestriction) ||
            !Read(target,locus,out int chromosome,out var slots) ||
            !Read(donor,locus,out _,out var donorSlots) || !donorSlots.TryGetValue(donorIndex,out var allele) ||
            index<0 || index>=target.Material.Chromosomes.GetValueOrDefault(chromosome,target.Material.Ploidy) ||
            slots.ContainsKey(index)) return Reject();
        slots.Add(index,allele);
        return new(true,new[]{Write(target,locus,chromosome,slots,Insert)});
    }
}
