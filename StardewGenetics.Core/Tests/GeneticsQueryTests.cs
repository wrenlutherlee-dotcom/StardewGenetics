using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Api;

namespace StardewGenetics.Tests;

public sealed class GeneticsQueryTests
{
    [Fact]
    public void QueryUsesRegisteredDefinitionsWithoutSaveMutation()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}})));
        var material=core.InitialMaterials.Create("pack.plant");
        IGeneticsQuery query=core.Query;
        Assert.Empty(query.Validate(material));
        Assert.True(query.Equivalent(material,material));
        Assert.Empty(query.EvaluatePhenotype(material));
    }
}
