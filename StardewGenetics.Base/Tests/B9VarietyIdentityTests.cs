using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Base.Tests;

public sealed class B9VarietyIdentityTests
{
    private static (GeneticRecord Left,GeneticRecord Swap,GeneticRecord PhaseChanged,Dictionary<string,string> Alleles,
        int Chromosome,GeneticsCatalog Catalog,GeneticsCore Core,GenomeSchema Schema,string SpeciesId) BuildFixtures()
    {
        var (core,catalog)=B9VarietySupport.Official();
        string speciesId=B2TestSupport.SpeciesId("parsnip");
        var species=catalog.Species.Single(item=>item.Id==speciesId);
        var schema=catalog.Schemas.Single(item=>item.Identity==species.Schema);
        var group=schema.Loci.GroupBy(locus=>locus.Chromosome)
            .First(items=>items.Count()>=2&&items.All(locus=>locus.Alleles.Count>=2));
        var loci=group.OrderBy(locus=>locus.Id,StringComparer.Ordinal).Take(2).ToArray();
        var first=loci[0];
        var second=loci[1];
        string a0=first.Alleles[0].Id,a1=first.Alleles[1].Id;
        string b0=second.Alleles[0].Id,b1=second.Alleles[1].Id;
        GeneticRecord Make(params (string Locus,string[] Alleles)[] overrides)=>
            B9VarietySupport.MakeRecord(speciesId,schema,2,ToGenes(overrides));
        var left=Make((first.Id,new[]{a0,a1}),(second.Id,new[]{b0,b1}));
        var swap=Make((first.Id,new[]{a1,a0}),(second.Id,new[]{b1,b0}));
        var phase=Make((first.Id,new[]{a0,a1}),(second.Id,new[]{b1,b0}));
        return (left,swap,phase,new Dictionary<string,string>
        {
            ["first"]=first.Id,["second"]=second.Id,["a0"]=a0,["a1"]=a1,["b0"]=b0,["b1"]=b1
        },group.Key,catalog,core,schema,speciesId);
    }

    private static IReadOnlyDictionary<string,IReadOnlyList<string>> ToGenes(
        params (string Locus,string[] Alleles)[] overrides)
    {
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        foreach(var pair in overrides)genes[pair.Locus]=pair.Alleles.ToArray();
        return genes;
    }

    [Fact]
    public void CanonicalIdentityMatchesCoreEquivalenceForPhasePloidyStructureAndSpecies()
    {
        var f=BuildFixtures();
        Assert.Empty(f.Core.Query.Validate(f.Left));
        Assert.Empty(f.Core.Query.Validate(f.Swap));
        Assert.Empty(f.Core.Query.Validate(f.PhaseChanged));

        var keyLeft=Key(f.Left,f.Schema);
        var keySwap=Key(f.Swap,f.Schema);
        var keyPhase=Key(f.PhaseChanged,f.Schema);
        Assert.True(f.Core.Query.Equivalent(f.Left,f.Swap));
        Assert.Equal(keyLeft,keySwap);
        Assert.False(f.Core.Query.Equivalent(f.Left,f.PhaseChanged));
        Assert.NotEqual(keyLeft,keyPhase);

        var first=f.Alleles["first"];
        var second=f.Alleles["second"];
        var a0=f.Alleles["a0"];var a1=f.Alleles["a1"];var b0=f.Alleles["b0"];var b1=f.Alleles["b1"];

        var ploidy4=B9VarietySupport.MakeRecord(f.SpeciesId,f.Schema,4,ToGenes(
            (first,new[]{a0,a0,a1,a1}),(second,new[]{b0,b0,b1,b1})));
        Assert.Empty(f.Core.Query.Validate(ploidy4));
        Assert.False(f.Core.Query.Equivalent(f.Left,ploidy4));
        Assert.NotEqual(keyLeft,Key(ploidy4,f.Schema));

        var copyCount=B9VarietySupport.MakeRecord(f.SpeciesId,f.Schema,2,ToGenes(
                (first,new[]{a0,a0,a1,a1}),(second,new[]{b0,b0,b1,b1})),
            chromosomes:new Dictionary<int,int>{[f.Chromosome]=4});
        Assert.Empty(f.Core.Query.Validate(copyCount));
        Assert.False(f.Core.Query.Equivalent(ploidy4,copyCount));
        Assert.NotEqual(Key(ploidy4,f.Schema),Key(copyCount,f.Schema));

        var sparseAligned=B9VarietySupport.MakeRecord(f.SpeciesId,f.Schema,4,
            ToGenes((first,new[]{a0,a1}),(second,new[]{b0,b1})),
            chromosomes:new Dictionary<int,int>{[f.Chromosome]=4},
            copyIndices:new Dictionary<string,IReadOnlyList<int>>{[first]=new[]{0,2},[second]=new[]{0,2}});
        var sparseCrossed=B9VarietySupport.MakeRecord(f.SpeciesId,f.Schema,4,
            ToGenes((first,new[]{a0,a1}),(second,new[]{b0,b1})),
            chromosomes:new Dictionary<int,int>{[f.Chromosome]=4},
            copyIndices:new Dictionary<string,IReadOnlyList<int>>{[first]=new[]{0,2},[second]=new[]{1,3}});
        Assert.Empty(f.Core.Query.Validate(sparseAligned));
        Assert.Empty(f.Core.Query.Validate(sparseCrossed));
        Assert.False(f.Core.Query.Equivalent(sparseAligned,sparseCrossed));
        Assert.NotEqual(Key(sparseAligned,f.Schema),Key(sparseCrossed,f.Schema));
        Assert.True(f.Core.Query.Equivalent(sparseAligned,sparseAligned with {MaterialId="another-instance"}));

        var missingLocus=B9VarietySupport.MakeRecord(f.SpeciesId,f.Schema,2,ToGenes((first,new[]{a0,a1})));
        Assert.Empty(f.Core.Query.Validate(missingLocus));
        Assert.False(f.Core.Query.Equivalent(f.Left,missingLocus));
        Assert.NotEqual(keyLeft,Key(missingLocus,f.Schema));

        var otherSpecies=f.Catalog.Species.First(item=>item.Id!=f.SpeciesId&&item.Schema==f.Schema.Identity);
        var otherRecord=B9VarietySupport.MakeRecord(otherSpecies.Id,f.Schema,2,ToGenes(
            (first,new[]{a0,a1}),(second,new[]{b0,b1})));
        Assert.Empty(f.Core.Query.Validate(otherRecord));
        Assert.False(f.Core.Query.Equivalent(f.Left,otherRecord));
        Assert.NotEqual(keyLeft,Key(otherRecord,f.Schema));

        var individual=B9VarietySupport.MakeRecord(f.SpeciesId,f.Schema,2,ToGenes(
            (first,new[]{a0,a1}),(second,new[]{b0,b1})),kind:GeneticMaterialKind.Individual);
        var gamete=B9VarietySupport.MakeRecord(f.SpeciesId,f.Schema,0,
            new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal),kind:GeneticMaterialKind.Gamete);
        Assert.Empty(f.Core.Query.Validate(gamete));
        Assert.False(f.Core.Query.Equivalent(individual,gamete));
        var gameteKey=Key(gamete,f.Schema);
        Assert.NotEqual(keyLeft,gameteKey);
        Assert.True(VarietyGenotypeIdentity.TryParse(gameteKey,out var gameteDescriptor));
        Assert.Equal(GeneticMaterialKind.Gamete,gameteDescriptor!.Kind);
    }

    [Fact]
    public void IdentityIgnoresMaterialInstanceLineageAnnotationsRuleFingerprintAndLocalOrdering()
    {
        var f=BuildFixtures();
        string key=Key(f.Left,f.Schema);
        var renamedOrder=B9VarietySupport.MakeRecord(f.SpeciesId,f.Schema,2,
            new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                [f.Alleles["second"]]=new[]{f.Alleles["b0"],f.Alleles["b1"]},
                [f.Alleles["first"]]=new[]{f.Alleles["a0"],f.Alleles["a1"]}
            },
            ruleFingerprint:"different-rule-fingerprint",
            chromosomes:new Dictionary<int,int>{[f.Chromosome]=2});
        Assert.Equal(key,Key(renamedOrder,f.Schema));
        var withMetadata=f.Left with
        {
            MaterialId="instance-999",
            Lineage=new LineageReference("family-x","node-4",3,LineageStatus.Known)
        };
        Assert.Equal(key,Key(withMetadata,f.Schema));
        Assert.True(VarietyGenotypeIdentity.TryParse(key,out var descriptor));
        Assert.Equal(f.SpeciesId,descriptor!.SpeciesId);
        Assert.Equal(f.Schema.Identity.Id,descriptor.SchemaId);
        Assert.Equal(f.Schema.Identity.Version,descriptor.SchemaVersion);
        Assert.Equal(2,descriptor.Ploidy);
        Assert.Equal(GeneticMaterialKind.Individual,descriptor.Kind);
        // 重新编码/解码不改变身份键；规则指纹与本地化/表型配置不参与键。
        var variety=B9VarietySupport.Register(new VarietyRegistry(new VarietySaveState()),f.Left,f.Catalog,
            f.Core.Query,"Parsnip Prime",7);
        Assert.Equal(VarietyEncodeStatus.Ok,VarietySaveStateCodec.TryEncode(
            new VarietySaveState{Varieties=new List<VarietyRecord>{variety}},out var json));
        Assert.True(VarietySaveStateCodec.TryDecode(json,out var decoded));
        Assert.Equal(key,decoded!.Varieties.Single().GenotypeKey);
    }

    [Fact]
    public void SchemaVersionAndCorruptedIdentityKeysAreRejectedOrDistinct()
    {
        var f=BuildFixtures();
        string key=Key(f.Left,f.Schema);
        var newerSchema=f.Schema with
        {
            Identity=new SchemaReference(f.Schema.Identity.Id,f.Schema.Identity.Version+1)
        };
        var newerRecord=f.Left with
        {
            Material=f.Left.Material with
            {
                Identity=f.Left.Material.Identity with {Schema=newerSchema.Identity}
            }
        };
        var newerKey=Key(newerRecord,newerSchema);
        Assert.NotEqual(key,newerKey);
        Assert.False(f.Core.Query.Equivalent(f.Left,newerRecord));

        Assert.True(VarietyGenotypeIdentity.TryParse(key,out _));
        foreach(var corrupted in new[]
                {
                    key[..^1],
                    key+"0:;",
                    "wrong-prefix;"+key.Substring(VarietyContract.GenotypeKeyPrefix.Length),
                    key.Replace("1:1;","1:01;"),
                    key+"\n",
                    string.Empty,
                    new string('x',VarietyContract.MaxGenotypeKeyLength+1)
                })
        {
            Assert.False(VarietyGenotypeIdentity.TryParse(corrupted,out _),corrupted.Length.ToString());
        }
    }

    private static string Key(GeneticRecord record,GenomeSchema schema)
    {
        Assert.True(VarietyGenotypeIdentity.TryCreate(record,schema,out var key));
        Assert.NotNull(key);
        return key!;
    }
}
