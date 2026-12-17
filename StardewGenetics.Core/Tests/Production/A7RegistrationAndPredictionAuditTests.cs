using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class A7RegistrationAndPredictionAuditTests
{
    private static GenomeSchema AuditSchema()=>new(new SchemaReference("audit.schema",1),
        new[]{new ChromosomeSpec(1,100)},
        new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)})});

    private static GeneticsCore RegisteredCore()
    {
        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(AuditSchema()));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("audit.plant",
            new SchemaReference("audit.schema",1),2,
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"}})));
        core.FreezeRules();
        return core;
    }

    private static GeneticRecord Individual(string first,string second)=>new(1,
        new GeneticMaterial(new GeneticIdentity("audit.plant",new SchemaReference("audit.schema",1)),
            GeneticMaterialKind.Individual,2,new Dictionary<int,int>{[1]=2},
            new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{first,second}}));

    [Fact]
    public void RegistrationRejectsMissingSchemaWithoutThrowing()
    {
        var core=new GeneticsCore();
        var session=new RegistrationSession(core);
        try
        {
            var owner=session.ForOwner("audit");
            Assert.Equal(RegistrationStatus.Registered,
                owner.RegisterSchema(AuditSchema()));
            Assert.Equal(RegistrationStatus.Registered,
                owner.RegisterSpecies(new SpeciesDefinition("audit.plant",
                    new SchemaReference("audit.schema",1),2,
                    new Dictionary<string,IReadOnlyList<string>>{["L"]=new[]{"A","a"}})));
            Assert.Equal(RegistrationStatus.InvalidOrDuplicate,owner.RegisterMutation(
                new MutationDefinition("audit.mutation",null!,"mature","L","a","A",1,
                    Array.Empty<AlleleCondition>())));
            Assert.Equal(RegistrationStatus.InvalidOrDuplicate,owner.RegisterMutationGate(
                new MutationStabilityRule("audit.gate",null!,"mature","L","A","a",0.5)));
            Assert.Equal(RegistrationStatus.InvalidOrDuplicate,owner.RegisterInteraction(
                new GeneInteractionRule("audit.interaction",null!,"phenotype","E",
                    Array.Empty<AlleleCondition>(),Array.Empty<PhaseCondition>(),InteractionAction.Add,1)));
            Assert.Equal(RegistrationStatus.InvalidOrDuplicate,owner.RegisterTrait(
                new TraitRule("audit.trait",null!,"E",Array.Empty<AlleleCondition>(),0,NumericValue:1)));
            Assert.Equal(RegistrationStatus.InvalidOrDuplicate,owner.RegisterDosage(
                new DosageTraitRule("audit.dosage",null!,"L","E",AlleleExpressionMode.Codominance,
                    DosageBasis.ChromosomeCopies,new Dictionary<string,double>())));
            Assert.Equal(RegistrationStatus.InvalidOrDuplicate,owner.RegisterDevelopment(
                new DevelopmentRule("audit.missing",1,4,1,4,Array.Empty<string>(),
                    Array.Empty<string>(),Array.Empty<string>())));
        }
        finally
        {
            session.Close();
        }
    }

    [Fact]
    public void PredictionOfUnknownRuleReportsUnknownRuleLimitation()
    {
        var core=new GeneticsCore();
        var first=new ReproductionParent("first",Individual("A","a"));
        var second=new ReproductionParent("second",Individual("a","a"));
        var prediction=core.Query.PredictReproduction("audit.missing",first,second);
        Assert.Equal(ReproductionPredictionCapability.Unsupported,prediction.Capability);
        Assert.Equal("core.prediction.unknown_rule",prediction.Limitation);
        Assert.Empty(prediction.Outcomes);
        Assert.Equal(0,prediction.TotalCombinations);
        var compatibility=core.Query.CheckReproduction("audit.missing",first,second);
        Assert.False(compatibility.Compatible);
        Assert.Equal(ReproductionError.UnknownRule,Assert.Single(compatibility.Errors));
    }

    [Fact]
    public void GeneticHistoryAuthorizesDonorMaterialsAndLineageReferences()
    {
        var core=RegisteredCore();
        var save=core.CreateSave("audit-save");
        var time=new GeneticTime("audit.clock",1);
        var before=Individual("A","A");
        var after=Individual("A","a");
        save.Lifecycle.Track(before,"donor",1,time,"track-donor");
        save.Lifecycle.Track(before,"child",1,time,"track-child");
        Assert.True(save.Lifecycle.ChangeGenetics("child",after,time,"change-genetics",
            "audit.change",new[]{"donor"}));
        var restricted=new ResourceSession(save,(owner,kind,id)=>!(owner=="limited"&&id=="donor"));
        Assert.Throws<UnauthorizedAccessException>(()=>
            restricted.ForOwner("limited").GetGeneticHistory("child"));
        Assert.Single(restricted.ForOwner("all").GetGeneticHistory("child"));

        var lineage=save.Lineage.Found(before,"lineage-node","lineage-family");
        save.Lifecycle.Track(lineage,"lineage-material",1,new GeneticTime("audit.clock",2),"track-lineage");
        Assert.True(save.Lifecycle.ChangeGenetics("lineage-material",
            lineage with { Material=after.Material },new GeneticTime("audit.clock",2),
            "change-lineage","audit.change"));
        var lineageRestricted=new ResourceSession(save,
            (owner,kind,id)=>!(owner=="lineage-limited"&&kind=="lineage"&&id=="lineage-node"));
        Assert.Throws<UnauthorizedAccessException>(()=>
            lineageRestricted.ForOwner("lineage-limited").GetGeneticHistory("lineage-material"));
    }
}
