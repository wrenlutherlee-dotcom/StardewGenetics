using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Operations;
namespace StardewGenetics.Tests;
public sealed class MaterialAuthorizationTests
{
    [Fact]
    public void DeniedMaterialDoesNotEnterCalculationJournal()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var record=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("pack.plant",schema),
            GeneticMaterialKind.Gamete,1,new Dictionary<int,int>{[1]=1},
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a"}})){MaterialId="owned"};
        var save=core.CreateSave("save");
        var session=new OperationSession(core,save,"rules",(_,_)=>true,
            authorizeMaterial:(owner,material)=>owner=="alice"&&material.MaterialId=="owned");
        var request=new OperationRequest(BasicOperations.Copy,new[]{record});
        Assert.Throws<UnauthorizedAccessException>(()=>session.ForOwner("bob").CalculateEngineering("1",request));
        Assert.Empty(save.Operations!.Export());
        Assert.Equal(CalculationStatus.Calculated,session.ForOwner("alice").CalculateEngineering("1",request).Status);
    }
}
