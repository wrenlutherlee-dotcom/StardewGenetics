using System.Globalization;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

internal static class B9VarietySupport
{
    internal static string VarietyId(int value)=>
        "var-"+value.ToString("x32",CultureInfo.InvariantCulture);

    internal static Func<string> IdGenerator(params int[] values)
    {
        int index=0;
        return ()=>VarietyId(values[Math.Min(index++,values.Length-1)]);
    }

    internal static (GeneticsCore Core,GeneticsCatalog Catalog) Official()=>B2TestSupport.LoadOfficial();

    internal static ResolvedVarietyIdentity Resolve(GeneticRecord record,GeneticsCatalog catalog,IGeneticsQuery query)
    {
        Assert.True(VarietyIdentityResolver.TryResolve(record,catalog,query,out var identity,out var error),
            error.ToString());
        return identity!;
    }

    internal static VarietyRecord Register(VarietyRegistry registry,GeneticRecord record,GeneticsCatalog catalog,
        IGeneticsQuery query,string name,int day,Func<string>? idGenerator=null)
    {
        var identity=Resolve(record,catalog,query);
        var result=registry.Register(identity,name,day,idGenerator??IdGenerator(1));
        Assert.Equal(VarietyMutationStatus.Registered,result.Status);
        return result.Record!;
    }

    internal static GeneticRecord MakeRecord(string speciesId,GenomeSchema schema,int ploidy,
        IReadOnlyDictionary<string,IReadOnlyList<string>> genes,string? ruleFingerprint=null,
        IReadOnlyDictionary<int,int>? chromosomes=null,IReadOnlyDictionary<string,IReadOnlyList<int>>? copyIndices=null,
        GeneticMaterialKind kind=GeneticMaterialKind.Individual)
    {
        var chromosomesCopy=new Dictionary<int,int>();
        if(chromosomes!=null)foreach(var pair in chromosomes)chromosomesCopy[pair.Key]=pair.Value;
        var copyIndicesCopy=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        if(copyIndices!=null)foreach(var pair in copyIndices)copyIndicesCopy[pair.Key]=pair.Value.ToArray();
        return new GeneticRecord(1,new GeneticMaterial(
            new GeneticIdentity(speciesId,schema.Identity,ruleFingerprint),
            kind,ploidy,chromosomesCopy,genes)
        {
            CopyIndices=copyIndicesCopy
        });
    }

    internal static GenotypeKnowledgeEntry MasterGenotype(GeneticsCore core,GeneticsCatalog catalog,CodexSaveState state,
        GeneticRecord record,string materialId)
    {
        var tracked=B2TestSupport.TrackMaterial(core,record,materialId);
        Assert.True(CodexDiscovery.RecordDetection(state,materialId,tracked,catalog,core.Query));
        return state.Genotypes.Single(entry=>string.Equals(entry.SpeciesId,
            record.Material.Identity.SpeciesId,StringComparison.Ordinal));
    }

    internal static HostMaterialEntityLookup Lookup(GeneticsCore core,GeneticsCatalog catalog,GeneticRecord record,
        string materialId="material-1",string itemId="(O)472")
    {
        var tracked=B2TestSupport.TrackMaterial(core,record,materialId);
        return B2TestSupport.Lookup(tracked,HostMaterialEntityKind.Item,"seed",itemId);
    }

    internal static string? FindRowValue(IReadOnlyList<PresentationSection> sections,string label)
    {
        foreach(var section in sections)
            foreach(var row in section.Rows)
                if(string.Equals(row.Label,label,StringComparison.Ordinal))return row.Value;
        return null;
    }

    internal static bool ContainsText(IReadOnlyList<PresentationSection> sections,string text)=>sections.Any(section=>
        section.Header.Contains(text,StringComparison.OrdinalIgnoreCase)||section.Rows.Any(row=>
            row.Label.Contains(text,StringComparison.OrdinalIgnoreCase)||
            row.Value.Contains(text,StringComparison.OrdinalIgnoreCase)));
}
