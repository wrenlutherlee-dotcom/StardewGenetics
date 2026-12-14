using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Operations;

namespace StardewGenetics.Tests;

public sealed class RequestFingerprintTests
{
    [Fact]
    public void DictionaryOrderIsIgnoredButPhaseAndRulesAreNot()
    {
        var identity=new GeneticIdentity("Pack.Plant",new SchemaReference("Pack.Schema",1));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"},["M"]=new[]{"B","b"}};
        var record=new GeneticRecord(1,new GeneticMaterial(identity,GeneticMaterialKind.Gamete,2,
            new Dictionary<int,int>{[1]=2},genes));
        string Hash(GeneticRecord r,string revision="1")=>RequestFingerprint.Compute("Pack.Operation",revision,new[]{r});
        var reordered=record with { Material=record.Material with {
            Genes=genes.Reverse().ToDictionary(p=>p.Key,p=>p.Value)
        }};
        Assert.Equal(Hash(record),Hash(reordered));
        var phase=record with { Material=record.Material with {
            Genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"},["M"]=new[]{"b","B"}}
        }};
        Assert.NotEqual(Hash(record),Hash(phase));
        Assert.NotEqual(Hash(record),Hash(record,"2"));
        Assert.NotEqual(Hash(record),Hash(record with { Lineage=new LineageReference("family",null,0,LineageStatus.Known) }));
    }
}
