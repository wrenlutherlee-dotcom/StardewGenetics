using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Tests;

public sealed class StructureAssessmentTests
{
    [Fact]
    public void RepairClearsDerivedIssueButPreservesHistory()
    {
        var defs=new DefinitionRegistry();
        var id=new SchemaReference("Pack.Schema",1);
        Assert.Empty(defs.RegisterSchema(new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})})));
        var genes=new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","A"}};
        Assert.Empty(defs.RegisterSpecies(new SpeciesDefinition("Pack.Plant",id,2,genes)));
        var source=new GeneticRecord(1,new GeneticMaterial(new GeneticIdentity("Pack.Plant",id),
            GeneticMaterialKind.Gamete,2,new Dictionary<int,int>{[1]=2},genes)) {
            Annotations=new GeneticAnnotations { Abnormalities=new[]{new GeneticAbnormality("Pack.History","historical","birth")} }
        };
        var assessment=new StructureAssessment(defs);
        Assert.True(assessment.Evaluate(source).Complete);
        var permissions=new GametePermissions();
        var ops=new OperationRegistry(defs);
        new SparseLocusEditing(defs,permissions).Register(ops);
        var p=new Dictionary<string,string>{["locus"]="L",["index"]="0"};
        var damaged=Assert.Single(ops.Execute(new(SparseLocusEditing.Delete,new[]{source},p)).Products);
        var report=assessment.Evaluate(damaged);
        Assert.True(report.Valid); Assert.True(report.PhaseKnown); Assert.False(report.Complete);
        Assert.Contains(report.Issues,i=>i.Type=="locus_copy_missing" && i.Count==1);
        var donor=permissions.Set(source,GametePermissions.IgnoreSpeciesRestriction,true,"test");
        p["donorIndex"]="0";
        var repaired=Assert.Single(ops.Execute(new(SparseLocusEditing.Insert,new[]{damaged,donor},p)).Products);
        Assert.True(assessment.Evaluate(repaired).Complete);
        Assert.Equal("historical",Assert.Single(repaired.Annotations.Abnormalities).Type);
    }
}
