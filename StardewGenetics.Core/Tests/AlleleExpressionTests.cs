using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;

namespace StardewGenetics.Tests;

public sealed class AlleleExpressionTests
{
    [Fact]
    public void DominanceAndDosageDistinguishMissingCopies()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})})));
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,4,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a","a","a"}})));
        var record=new InitialMaterialFactory(defs).Create("Pack.Plant");
        var e=new AlleleExpression(defs);
        Assert.Equal("A",Assert.Single(e.Evaluate(record,"L").Alleles.Where(a=>a.Expressed)).AlleleId);
        var sparse=record with { Material=record.Material with {
            Genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"}},
            CopyIndices=new Dictionary<string,IReadOnlyList<int>>{["L"]=new[]{0,3}}
        }};
        var dose=e.Evaluate(sparse,"L",AlleleExpressionMode.Dosage);
        Assert.Equal(2,dose.MissingCopies);
        Assert.Equal(.25,dose.Alleles.Single(a=>a.AlleleId=="A").Fraction);
        Assert.Equal(.5,e.Evaluate(sparse,"L",AlleleExpressionMode.Dosage,DosageBasis.PresentCopies)
            .Alleles.Single(a=>a.AlleleId=="A").Fraction);
        var traits=new DosageTraits(defs);
        Assert.True(traits.Register(new("Pack.Dose",id,"L","Pack.Effect",AlleleExpressionMode.Dosage,
            DosageBasis.ChromosomeCopies,new Dictionary<string,double>{["A"]=1})));
        Assert.Equal(.25,Assert.Single(traits.Evaluate(sparse)).NumericValue);
    }
}
