using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Production.Tests;

public sealed class Alpha5R1FinalSplitRulesTests
{
    private sealed record SplitFixture(GeneBankTestEnv Env,TrackedMaterial Before,
        TrackedMaterial Remaining,TrackedMaterial Output,GeneticInventorySlot OutSlot,string ItemId,GeneticMaterialKind Kind);

    private static SplitFixture CreateFixture(string itemId,GeneticMaterialKind kind,int original=7,int split=2)
    {
        var env=new GeneBankTestEnv(includeGameteMapping:true);
        var state=env.Restore(env.Store.Read())!;
        var record=env.Record();
        if(kind==GeneticMaterialKind.Gamete)
            record=record with { Material=record.Material with { Kind=kind } };
        state.Lifecycle.Track(record with { MaterialId=null },"split-source",original,GeneBankTestEnv.Time,
            "split:create");
        var before=state.Lifecycle.Find("split-source")!;
        var child=state.Lifecycle.SplitBatch("split-source","split-output",split,GeneBankTestEnv.Time,
            "split:source","split:output");
        Assert.NotNull(child);
        var remaining=state.Lifecycle.Find("split-source")!;
        var output=state.Lifecycle.Find("split-output")!;
        return new SplitFixture(env,before,remaining,output,new GeneticInventorySlot(env.PlayerSlot(1),
            "split-output",split),itemId,kind);
    }

    private static HostGeneticSplitValidation? Validate(SplitFixture fixture,
        Func<string,TrackedMaterial?>? current=null,Func<string,TrackedMaterial?>? candidate=null,
        string? itemId=null,int? original=null,GeneticInventorySlot? output=null)
    {
        current??=id=>id=="split-source"?fixture.Before:null;
        candidate??=id=>id=="split-source"?fixture.Remaining:
            id=="split-output"?fixture.Output:null;
        return HostGeneticSplitRules.Validate(GeneBankTestEnv.SaveId,"split-source",
            itemId??fixture.ItemId,GeneBankTestEnv.SpeciesId,original??fixture.Before.Quantity,
            output??fixture.OutSlot,fixture.Env.Core.Bindings,current,candidate);
    }

    private static TrackedMaterial MutateFirstAllele(TrackedMaterial tracked)
    {
        var genes=tracked.Record.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        string locus=genes.Keys.OrderBy(key=>key,StringComparer.Ordinal).First();
        var alleles=genes[locus].ToArray();
        alleles[0]=string.Equals(alleles[0],"A",StringComparison.Ordinal)?"a":"A";
        genes[locus]=Array.AsReadOnly(alleles);
        return tracked with
        {
            Record=tracked.Record with
            {
                Material=tracked.Record.Material with { Genes=genes }
            }
        };
    }

    [Theory]
    [InlineData("seed")]
    [InlineData("harvest")]
    [InlineData("gamete")]
    public void SplitAcceptsSeedHarvestAndCompleteGameteFromSeparateCurrentAndCandidateStates(string kindName)
    {
        var kind=kindName=="gamete"?GeneticMaterialKind.Gamete:GeneticMaterialKind.Individual;
        string itemId=kindName=="harvest"?GeneBankTestEnv.HarvestItemId:GeneBankTestEnv.SeedItemId;
        var fixture=CreateFixture(itemId,kind);
        var result=Validate(fixture);
        Assert.NotNull(result);
        Assert.Equal(kind,result!.Kind);
        Assert.Equal(fixture.Before.Quantity,result.CurrentSource.Quantity);
        Assert.Equal(fixture.Before.Quantity-fixture.OutSlot.Quantity,result.RemainingSource.Quantity);
        Assert.Equal(fixture.OutSlot.Quantity,result.Output.Quantity);
        Assert.Equal(fixture.Before.Record.Material.Genes,result.Output.Record.Material.Genes);
    }

    [Fact]
    public void SplitRejectsWrongCandidateQuantitiesMappingsInactiveOrTamperedRecords()
    {
        var fixture=CreateFixture(GeneBankTestEnv.HarvestItemId,GeneticMaterialKind.Individual);
        Func<string,TrackedMaterial?> CandidateWith(Func<TrackedMaterial,TrackedMaterial> remaining,
            Func<TrackedMaterial,TrackedMaterial>? output=null)=>id=>id=="split-source"
                ?remaining(fixture.Remaining):id=="split-output"
                    ?(output??(value=>value))(fixture.Output):null;

        Assert.NotNull(Validate(fixture));
        Assert.Null(Validate(fixture,original:fixture.Before.Quantity+1));
        Assert.Null(Validate(fixture,itemId:"(O)999"));
        Assert.Null(Validate(fixture,output:fixture.OutSlot with {Quantity=fixture.OutSlot.Quantity+1}));
        Assert.Null(Validate(fixture,candidate:CandidateWith(value=>value with {Quantity=value.Quantity+1})));
        Assert.Null(Validate(fixture,candidate:CandidateWith(value=>value,
            value=>value with {Quantity=value.Quantity+1})));
        Assert.Null(Validate(fixture,candidate:CandidateWith(value=>value with {State="core.stored"})));
        Assert.Null(Validate(fixture,candidate:CandidateWith(value=>value,
            value=>value with {State="core.consumed"})));
        Assert.Null(Validate(fixture,candidate:CandidateWith(MutateFirstAllele)));
        Assert.Null(Validate(fixture,candidate:CandidateWith(value=>value,MutateFirstAllele)));
        Assert.Null(Validate(fixture,candidate:CandidateWith(value=>value with
        {
            Record=value.Record with
            {
                Lineage=new LineageReference("tampered-family",null,1,LineageStatus.Unknown)
            }
        })));
        Assert.Null(Validate(fixture,candidate:CandidateWith(value=>value,
            value=>value with
            {
                Record=value.Record with
                {
                    Annotations=value.Record.Annotations with
                    {
                        Permissions=value.Record.Annotations.Permissions.Concat(new[]{"test.tamper"}).ToArray()
                    }
                }
            })));
        var missingOutput=(Func<string,TrackedMaterial?>)(id=>id=="split-source"?fixture.Remaining:null);
        Assert.Null(Validate(fixture,candidate:missingOutput));
    }

    [Fact]
    public void SplitRejectsUnmappedPhysicalItemForGamete()
    {
        var fixture=CreateFixture(GeneBankTestEnv.SeedItemId,GeneticMaterialKind.Gamete);
        Assert.NotNull(Validate(fixture));
        Assert.Null(Validate(fixture,itemId:"(O)999"));
    }

    [Fact]
    public void SplitPreparationAndFactoryWireSeparateCurrentAndCandidateLookups()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null&&!File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))
            directory=directory.Parent;
        Assert.NotNull(directory);
        string root=directory!.FullName;
        string preparation=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host",
            "SmapiPlayerInventoryPreparation.cs"));
        int call=preparation.IndexOf("SmapiGeneticItemFactory.CreateSplit(splitSourceItem,saveId,change.After,bindings,",
            StringComparison.Ordinal);
        Assert.True(call>=0);
        string callTail=preparation.Substring(call,Math.Min(260,preparation.Length-call));
        Assert.Contains("current,candidate",callTail,StringComparison.Ordinal);
        string factory=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host","SmapiGeneticItemFactory.cs"));
        Assert.Contains("HostGeneticSplitRules.Validate(saveId,sourceBinding.MaterialId,source.QualifiedItemId,",
            factory,StringComparison.Ordinal);
        Assert.Contains("originalQuantity,output,bindings,current,candidate)",factory,StringComparison.Ordinal);
    }
}
