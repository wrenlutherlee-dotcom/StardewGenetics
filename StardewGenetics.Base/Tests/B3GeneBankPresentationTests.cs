using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B3GeneBankPresentationTests
{
    private sealed record Fixture(GeneticsCore Core,GeneticsCatalog Catalog,CodexSaveState State,
        GeneticsBrowserText Text);

    private static string Species(string slug)=>BaseOfficialContent.SpeciesIdFor(slug);

    private static Fixture BuildTulipFixture(ResearchDifficulty difficulty,bool mastered,string saveId="b3-save")
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var state=new CodexSaveState {Difficulty=difficulty};
        var record=core.InitialMaterials.Create(Species("tulip"));
        var tracked=Track(core,record,"tulip-mastered",1,saveId);
        _=CodexDiscovery.Observe(state,tracked,ObserveMode.Observe,difficulty,catalog,core.Query);
        if(mastered)Assert.True(CodexDiscovery.RecordDetection(state,"tulip-mastered",tracked,catalog,core.Query));
        return new(core,catalog,state,B2TestSupport.EnglishText());
    }

    private static TrackedMaterial Track(GeneticsCore core,GeneticRecord record,string id,int quantity,
        string saveId)
    {
        var save=core.CreateSave(saveId);
        save.Lifecycle.Track(record with {MaterialId=null,Lineage=record.Lineage??new LineageReference("family-1","node-1",2,LineageStatus.Known)},
            id,quantity,new GeneticTime("game",1),"created-"+id);
        return save.Lifecycle.Find(id)??throw new InvalidOperationException("Missing tracked material.");
    }

    private static HostGeneBankRecord HostRecord(TrackedMaterial material,string id,int qty=1,int quality=0,
        bool protectedFlag=false,string itemName="Tulip Seeds",string itemId="(O)477")
    {
        var lookup=new HostMaterialEntityLookup(HostMaterialLookupStatus.Available,
            material.Record.MaterialId,material.Record.Material.Identity.SpeciesId,itemId,"seed",
            HostMaterialEntityKind.Item,material);
        return new HostGeneBankRecord(id,material.Record.MaterialId!,qty,itemId,itemName,quality,null,protectedFlag,
            lookup);
    }

    [Fact]
    public void NormalRecordWithoutDetectionExposesVisiblePhenotypePloidyGenotypeAndLineage()
    {
        var fixture=BuildTulipFixture(ResearchDifficulty.Normal,mastered:false);
        var save=fixture.Core.CreateSave("b3-view");
        save.Lifecycle.Track(fixture.Core.InitialMaterials.Create(Species("tulip")) with
        {
            MaterialId=null,
            Lineage=new LineageReference("family-1","node-1",2,LineageStatus.Known)
        },"tulip-view",1,new GeneticTime("game",1),"e0");
        var tracked=save.Lifecycle.Find("tulip-view")!;
        var state=fixture.State;
        Assert.Empty(state.Detections);
        // R05：普通难度合法观察已同步掌握基因型，但本用例仍不产生检测记录。
        Assert.Single(state.Genotypes);
        var host=HostRecord(tracked,"tulip-view",1,2,false,"Tulip Seeds");
        var view=Assert.Single(GeneBankPresentation.BuildRecords(new[]{host},fixture.Catalog,fixture.Core.Query,
            state,ResearchDifficulty.Normal,fixture.Text));

        Assert.Equal("Tulip Seeds",view.ItemName);
        Assert.Equal("Gold",view.QualityLabel);
        Assert.Equal("Tulip",view.SpeciesName);
        Assert.True(view.PloidyVisible);
        Assert.Equal(2,view.VisiblePloidy);
        Assert.Equal("2n",view.VisiblePloidyText);
        Assert.True(view.GenotypeAllowed);
        Assert.True(view.GenotypeVisible);
        Assert.NotNull(view.VisibleGenotypeKey);
        Assert.True(CodexPresentation.TryGetActualGenes(tracked.Record,out var actualGenes));
        var genotypeText=CodexPresentation.FormatGenotype(actualGenes,fixture.Text);
        var alleleText=CodexPresentation.FormatAlleleSymbols(actualGenes);
        Assert.Equal(genotypeText,view.VisibleGenotypeText);
        Assert.Equal(alleleText,view.VisibleAlleleText);
        Assert.True(view.LineageAllowed);
        Assert.Equal("known",view.VisibleLineageKey);
        Assert.Equal(2,view.VisibleGeneration);
        Assert.Contains("F2",view.VisibleGenerationText,StringComparison.Ordinal);
        Assert.Contains(view.VisibleTraits,trait=>trait.EffectId.EndsWith("flower_color",StringComparison.Ordinal));
        Assert.Contains("Flower Color",view.SearchText,StringComparison.Ordinal);
        Assert.Contains("Orange Red",view.SearchText,StringComparison.Ordinal);
        Assert.Contains(genotypeText,view.SearchText,StringComparison.Ordinal);
        Assert.Contains(alleleText,view.SearchText,StringComparison.Ordinal);
        Assert.DoesNotContain("Not yet mastered",view.SearchText,StringComparison.Ordinal);
        Assert.True(view.Detail.HasSections);
        Assert.NotEmpty(view.Detail.Sections);
        Assert.Empty(state.Detections);
        Assert.Single(state.Genotypes);
    }

    [Fact]
    public void HardcoreRecordHidesGenotypePloidyLineageAndExactPhenotypeValues()
    {
        var fixture=BuildTulipFixture(ResearchDifficulty.Normal,mastered:true);
        var save=fixture.Core.CreateSave("hc-view");
        save.Lifecycle.Track(fixture.Core.InitialMaterials.Create(Species("tulip")) with
        {
            MaterialId=null,
            Lineage=new LineageReference("family-1","node-1",2,LineageStatus.Known)
        },"tulip-hc",1,new GeneticTime("game",1),"e0");
        var tracked=save.Lifecycle.Find("tulip-hc")!;
        Assert.True(CodexDiscovery.RecordDetection(fixture.State,"tulip-hc",tracked,fixture.Catalog,fixture.Core.Query));
        var host=HostRecord(tracked,"tulip-hc",1,0);
        var normal=Assert.Single(GeneBankPresentation.BuildRecords(new[]{host},fixture.Catalog,fixture.Core.Query,
            fixture.State,ResearchDifficulty.Normal,fixture.Text));
        var hiddenGenotype=normal.VisibleGenotypeText;
        fixture.State.Difficulty=ResearchDifficulty.Hardcore;
        var view=Assert.Single(GeneBankPresentation.BuildRecords(new[]{host},fixture.Catalog,fixture.Core.Query,
            fixture.State,ResearchDifficulty.Hardcore,fixture.Text));

        Assert.False(view.PloidyVisible);
        Assert.Null(view.VisiblePloidy);
        Assert.Equal("Restricted by research difficulty",view.VisiblePloidyText);
        Assert.False(view.GenotypeAllowed);
        Assert.False(view.GenotypeVisible);
        Assert.Null(view.VisibleGenotypeKey);
        Assert.Equal("Restricted by research difficulty",view.VisibleGenotypeText);
        Assert.Equal("Restricted by research difficulty",view.VisibleAlleleText);
        Assert.False(view.LineageAllowed);
        Assert.Null(view.VisibleGeneration);
        Assert.Equal("Restricted by research difficulty",view.VisibleLineageText);
        Assert.Equal("Restricted by research difficulty",view.VisibleGenerationText);
        Assert.Contains(view.VisibleTraits,trait=>trait.Label=="Flower Color");
        Assert.DoesNotContain("2n",view.SearchText,StringComparison.Ordinal);
        Assert.DoesNotContain(hiddenGenotype,view.SearchText,StringComparison.Ordinal);
        Assert.DoesNotContain("F2",view.SearchText,StringComparison.Ordinal);
        Assert.Contains("Orange Red",view.SearchText,StringComparison.Ordinal);
        var detailText=string.Join("\n",view.Detail.Sections.SelectMany(section=>
            new[]{section.Header}.Concat(section.Rows.SelectMany(row=>new[]{row.Label,row.Value}))));
        Assert.DoesNotContain("2n",detailText,StringComparison.Ordinal);
        Assert.DoesNotContain(hiddenGenotype,detailText,StringComparison.Ordinal);
        Assert.DoesNotContain("F2",detailText,StringComparison.Ordinal);
    }

    [Fact]
    public void MissingOrRestrictedGenotypeIsNotUsedForSearchGroupingOrCompare()
    {
        var fixture=BuildTulipFixture(ResearchDifficulty.Normal,mastered:false);
        var save=fixture.Core.CreateSave("missing-view");
        save.Lifecycle.Track(fixture.Core.InitialMaterials.Create(Species("tulip")) with {MaterialId=null},
            "tulip-missing",1,new GeneticTime("game",1),"e0");
        var tracked=save.Lifecycle.Find("tulip-missing")!;
        var host=HostRecord(tracked,"tulip-missing",1);
        var view=Assert.Single(GeneBankPresentation.BuildRecords(new[]{host},fixture.Catalog,fixture.Core.Query,
            fixture.State,ResearchDifficulty.Normal,fixture.Text));
        Assert.True(view.GenotypeAllowed);
        Assert.True(view.GenotypeVisible);
        Assert.NotNull(view.VisibleGenotypeKey);
        Assert.DoesNotContain("Not yet mastered",view.SearchText,StringComparison.Ordinal);

        // 权限允许但实际基因型数据缺失时进入 Unknown 安全桶，不伪造“尚未掌握”。
        var missing=new GeneBankRecordView
        {
            RecordId="r1",MaterialId="r1",ItemName="Parsnip Seeds",Quantity=1,Quality=0,QualityLabel="Normal",
            SpeciesId="species.x",SpeciesName="Parsnip",GenotypeAllowed=true,GenotypeVisible=false,
            VisibleGenotypeKey=null,PhenotypeSignature="growth=strong",
            VisiblePloidyText="2n",VisibleGenotypeText="Unknown",VisibleAlleleText="Unknown"
        };
        var missingSecond=new GeneBankRecordView
        {
            RecordId="r2",MaterialId="r2",ItemName="Parsnip Seeds",Quantity=1,Quality=0,QualityLabel="Normal",
            SpeciesId="species.x",SpeciesName="Parsnip",GenotypeAllowed=true,GenotypeVisible=false,
            VisibleGenotypeKey=null,PhenotypeSignature="growth=strong",
            VisiblePloidyText="2n",VisibleGenotypeText="Unknown",VisibleAlleleText="Unknown"
        };
        var missingKey=GeneBankGrouping.GroupKey(missing,GeneBankGroupMode.Genotype);
        Assert.Contains("genotype-unknown",missingKey,StringComparison.Ordinal);
        Assert.Equal(missingKey,GeneBankGrouping.GroupKey(missingSecond,GeneBankGroupMode.Genotype));
        Assert.Equal("species|species.x",GeneBankGrouping.GroupKey(missing,GeneBankGroupMode.Species));
        Assert.Contains("phenotype|species.x|growth=strong",
            GeneBankGrouping.GroupKey(missing,GeneBankGroupMode.VisiblePhenotype),StringComparison.Ordinal);
        var missingRows=GeneBankPresentation.BuildComparison(new[]{missing,missing},fixture.Text);
        Assert.Contains(missingRows,row=>row.Label=="Genotype"&&row.Values.All(value=>value=="Unknown"));

        // 权限受限时进入 restricted 安全桶，比较与分组均不携带隐藏基因型。
        var restricted=new GeneBankRecordView
        {
            RecordId="r3",MaterialId="r3",ItemName="Parsnip Seeds",Quantity=1,Quality=0,QualityLabel="Normal",
            SpeciesId="species.x",SpeciesName="Parsnip",GenotypeAllowed=false,GenotypeVisible=false,
            VisibleGenotypeKey=null,PhenotypeSignature="growth=strong",
            VisiblePloidyText="2n",VisibleGenotypeText="Restricted by research difficulty",
            VisibleAlleleText="Restricted by research difficulty"
        };
        var restrictedSecond=new GeneBankRecordView
        {
            RecordId="r4",MaterialId="r4",ItemName="Parsnip Seeds",Quantity=1,Quality=0,QualityLabel="Normal",
            SpeciesId="species.x",SpeciesName="Parsnip",GenotypeAllowed=false,GenotypeVisible=false,
            VisibleGenotypeKey=null,PhenotypeSignature="growth=strong",
            VisiblePloidyText="2n",VisibleGenotypeText="Restricted by research difficulty",
            VisibleAlleleText="Restricted by research difficulty"
        };
        var restrictedKey=GeneBankGrouping.GroupKey(restricted,GeneBankGroupMode.Genotype);
        Assert.StartsWith("genotype-restricted|species.x",restrictedKey,StringComparison.Ordinal);
        Assert.Equal(restrictedKey,GeneBankGrouping.GroupKey(restrictedSecond,GeneBankGroupMode.Genotype));
        var restrictedRows=GeneBankPresentation.BuildComparison(new[]{restricted,restricted},fixture.Text);
        Assert.All(restrictedRows,row=>Assert.Single(row.Values.Distinct(StringComparer.Ordinal)));
    }

    [Fact]
    public void FourDifficultyLevelsFilterVisibleFieldsConsistently()
    {
        var fixture=BuildTulipFixture(ResearchDifficulty.Normal,mastered:true);
        var save=fixture.Core.CreateSave("levels-view");
        save.Lifecycle.Track(fixture.Core.InitialMaterials.Create(Species("tulip")) with
        {
            MaterialId=null,
            Lineage=new LineageReference("family-1","node-1",2,LineageStatus.Known)
        },"tulip-levels",1,new GeneticTime("game",1),"e0");
        var tracked=save.Lifecycle.Find("tulip-levels")!;
        Assert.True(CodexDiscovery.RecordDetection(fixture.State,"tulip-levels",tracked,fixture.Catalog,
            fixture.Core.Query));
        var host=HostRecord(tracked,"tulip-levels",1);
        foreach(var difficulty in GeneticsVisibility.All)
        {
            var view=Assert.Single(GeneBankPresentation.BuildRecords(new[]{host},fixture.Catalog,
                fixture.Core.Query,fixture.State,difficulty,fixture.Text));
            bool ploidy=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.MaterialPloidy);
            bool genotype=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualGenotype);
            bool alleles=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.ActualAlleles);
            bool lineage=GeneticsVisibility.Allows(difficulty,GeneticInfoAccess.LineageAndGeneration);
            Assert.Equal(ploidy,view.PloidyVisible);
            Assert.Equal(genotype,view.GenotypeAllowed);
            Assert.Equal(genotype,view.GenotypeVisible);
            Assert.Equal(lineage,view.LineageAllowed);
            if(!ploidy)
            {
                Assert.Null(view.VisiblePloidy);
                Assert.DoesNotContain("2n",view.SearchText,StringComparison.Ordinal);
                Assert.DoesNotContain("2n",view.VisiblePloidyText,StringComparison.Ordinal);
            }
            if(!genotype)
            {
                Assert.Null(view.VisibleGenotypeKey);
                Assert.DoesNotContain("F / F",view.SearchText,StringComparison.Ordinal);
                Assert.DoesNotContain("F / F",view.VisibleGenotypeText,StringComparison.Ordinal);
            }
            if(!alleles)
                Assert.DoesNotContain("F / F",view.VisibleAlleleText,StringComparison.Ordinal);
            if(!lineage)
            {
                Assert.Null(view.VisibleGeneration);
                Assert.DoesNotContain("F2",view.SearchText,StringComparison.Ordinal);
            }
            if(difficulty==ResearchDifficulty.Casual)
                Assert.NotNull(view.Detail.Sections);
        }
    }

    [Fact]
    public void GuestSharedSnapshotSynchronizesOnlyFilteredPresentation()
    {
        var fixture=BuildTulipFixture(ResearchDifficulty.Normal,mastered:true);
        var save=fixture.Core.CreateSave("guest-view");
        save.Lifecycle.Track(fixture.Core.InitialMaterials.Create(Species("tulip")) with
        {
            MaterialId=null,
            Lineage=new LineageReference("family-1","node-1",2,LineageStatus.Known)
        },"tulip-guest",1,new GeneticTime("game",1),"e0");
        var tracked=save.Lifecycle.Find("tulip-guest")!;
        Assert.True(CodexDiscovery.RecordDetection(fixture.State,"tulip-guest",tracked,fixture.Catalog,
            fixture.Core.Query));
        var host=HostRecord(tracked,"tulip-guest",1,1,true,"Tulip Seeds");
        var view=Assert.Single(GeneBankPresentation.BuildRecords(new[]{host},fixture.Catalog,
            fixture.Core.Query,fixture.State,ResearchDifficulty.Normal,fixture.Text));
        var message=GeneBankSharedSync.CreateMessage("session-1",1,new[]{view});
        Assert.Single(message.Records!);
        var shared=message.Records![0];
        Assert.True(GeneBankSharedSync.Valid(shared));
        Assert.True(shared.Protected);
        Assert.Equal("Silver",shared.QualityLabel);
        Assert.NotNull(shared.GenotypeKey);
        Assert.Equal(view.VisibleGenotypeText,shared.GenotypeText);
        Assert.NotEmpty(shared.Sections);

        var hardcore=Assert.Single(GeneBankPresentation.BuildRecords(new[]{host},fixture.Catalog,
            fixture.Core.Query,fixture.State,ResearchDifficulty.Hardcore,fixture.Text));
        var hardcoreMessage=GeneBankSharedSync.CreateMessage("session-1",2,new[]{hardcore},
            ResearchDifficulty.Hardcore,2);
        var hardcoreShared=hardcoreMessage.Records![0];
        Assert.Null(hardcoreShared.GenotypeKey);
        Assert.False(hardcoreShared.GenotypeAllowed);
        Assert.False(hardcoreShared.GenotypeVisible);
        Assert.Null(hardcoreShared.VisiblePloidy);
        Assert.Null(hardcoreShared.VisibleGeneration);
        Assert.DoesNotContain(view.VisibleGenotypeText,System.Text.Json.JsonSerializer.Serialize(hardcoreShared),
            StringComparison.Ordinal);
        Assert.DoesNotContain("2n",System.Text.Json.JsonSerializer.Serialize(hardcoreShared),
            StringComparison.Ordinal);

        var guest=new GeneBankGuestSession();
        Assert.Equal(ResearchDifficulty.Normal,message.Difficulty);
        Assert.Equal(0,message.CodexRevision);
        Assert.False(guest.Apply(null));
        Assert.False(guest.Apply(message with {Version=2}));
        Assert.False(guest.Apply(message,ResearchDifficulty.Hardcore,message.CodexRevision));
        Assert.False(guest.Apply(message with {CodexRevision=1},ResearchDifficulty.Normal,0));
        Assert.False(guest.Apply(message with {Difficulty=(ResearchDifficulty)99},
            ResearchDifficulty.Normal,0));
        Assert.True(guest.Apply(message));
        Assert.True(guest.IsSynchronized);
        Assert.Equal("session-1",guest.SessionId);
        Assert.Equal(1,guest.Revision);
        Assert.False(guest.Apply(message));
        Assert.False(guest.Apply(message with {Revision=0}));
        Assert.False(guest.Apply(message with {SessionId="other"}));
        Assert.False(guest.Apply(hardcoreMessage with {Revision=1}));
        Assert.False(guest.Apply(hardcoreMessage with {Revision=3},ResearchDifficulty.Normal,0));
        var hardcoreAtRevision=hardcoreMessage with {Revision=3,CodexRevision=2};
        Assert.False(guest.Apply(hardcoreAtRevision,ResearchDifficulty.Normal,2));
        Assert.False(guest.Apply(hardcoreAtRevision,ResearchDifficulty.Hardcore,3));
        Assert.True(guest.Apply(hardcoreAtRevision,ResearchDifficulty.Hardcore,2));
        Assert.Equal(3,guest.Revision);
        Assert.Equal(ResearchDifficulty.Hardcore,guest.Difficulty);
        Assert.Equal(2,guest.CodexRevision);
        Assert.True(guest.MatchesCodexState(ResearchDifficulty.Hardcore,2));
        Assert.False(guest.MatchesCodexState(ResearchDifficulty.Normal,2));
        Assert.False(guest.MatchesCodexState(ResearchDifficulty.Hardcore,3));
        Assert.True(guest.Apply(message with {Revision=4}));
        Assert.Equal(4,guest.Revision);
        var duplicate=hardcoreMessage with
        {
            Revision=5,
            Records=new List<GeneBankSharedRecord>{hardcoreShared,hardcoreShared}
        };
        Assert.False(guest.Apply(duplicate));
        var large=new GeneBankGuestSession();
        var many=Enumerable.Range(0,10_001).Select(index=>new GeneBankSharedRecord
        {
            RecordId="r-"+index,
            MaterialId="m-"+index,
            Quantity=1
        }).ToList();
        Assert.Equal(50_000,GeneBankGuestSession.MaximumRecords);
        Assert.True(large.Apply(new GeneBankGuestSyncMessage
        {
            SessionId="large-session",
            Revision=1,
            Records=many
        }));
        Assert.Equal(10_001,large.Records.Count);
        var guestView=GeneBankSharedSync.ToView(hardcoreShared,"","Genetic Details","Help",fixture.Text);
        Assert.Equal("tulip-guest",guestView.RecordId);
        Assert.False(guestView.GenotypeAllowed);
        Assert.False(guestView.GenotypeVisible);
        Assert.Null(guestView.VisibleGenotypeKey);
        Assert.DoesNotContain(view.VisibleGenotypeText,guestView.SearchText,StringComparison.Ordinal);
    }

    [Fact]
    public void FavoritesRuntimeMaintenanceOnlyPrunesFromFullyValidAuthoritativeSnapshots()
    {
        static HostGeneBankRecord HostBankRecord(string id,int quantity=1,string? materialId=null)=>
            new(id,materialId??id,quantity,"(O)100","Seed",0,null,false,
                new HostMaterialEntityLookup(HostMaterialLookupStatus.Unavailable));

        var state=new GeneBankFavoritesState();
        state.Toggle("player-a","keep");
        state.Toggle("player-a","gone-a");
        state.Toggle("player-b","gone-b");
        int callbacks=0;
        void Changed()=>callbacks++;

        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",
            new HostGeneBankSnapshot(HostGeneBankReadStatus.Unavailable),true,Changed));
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",
            new HostGeneBankSnapshot(HostGeneBankReadStatus.Corrupt),true,Changed));
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",
            new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,Records:null),true,Changed));
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",
            new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,
                Records:new[]{HostBankRecord("keep"),HostBankRecord("dup"),HostBankRecord("dup")}),
            true,Changed));
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",
            new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,
                Records:new[]{HostBankRecord("keep"),HostBankRecord("bad id")}),true,Changed));
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",
            new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,
                Records:new[]{HostBankRecord("keep"),HostBankRecord("zero",quantity:0)}),true,Changed));
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",
            new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,
                Records:new[]{HostBankRecord("keep"),HostBankRecord("empty-material",materialId:"")}),
            true,Changed));
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromHost(state,"bad player",
            new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,
                Records:new[]{HostBankRecord("keep")}),true,Changed));
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",
            new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,
                Records:new[]{HostBankRecord("keep")}),false,Changed));
        Assert.Equal(0,callbacks);
        Assert.True(state.Contains("player-a","gone-a"));

        var valid=new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,
            Records:new[]{HostBankRecord("keep")});
        Assert.Equal(1,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",valid,true,Changed));
        Assert.Equal(1,callbacks);
        Assert.False(state.Contains("player-a","gone-a"));
        Assert.True(state.Contains("player-a","keep"));
        Assert.True(state.Contains("player-b","gone-b"));
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",valid,true,Changed));
        Assert.Equal(1,callbacks);

        var guestFavorites=new GeneBankFavoritesState();
        guestFavorites.Toggle("player-a","keep");
        guestFavorites.Toggle("player-a","gone-guest");
        var guest=new GeneBankGuestSession();
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromGuest(guestFavorites,"player-a",
            guest,true,Changed));
        Assert.True(guestFavorites.Contains("player-a","gone-guest"));
        Assert.True(guest.Apply(new GeneBankGuestSyncMessage
        {
            SessionId="favorites-session",
            Revision=1,
            Records=new List<GeneBankSharedRecord>
            {
                new(){RecordId="keep",MaterialId="keep",Quantity=1}
            }
        }));
        Assert.Equal(1,GeneBankFavoritesMaintenance.MaintainFromGuest(guestFavorites,"player-a",
            guest,true,Changed));
        Assert.Equal(2,callbacks);
        Assert.False(guestFavorites.Contains("player-a","gone-guest"));
        Assert.True(guestFavorites.Contains("player-a","keep"));
        Assert.Equal(0,GeneBankFavoritesMaintenance.MaintainFromGuest(guestFavorites,"player-a",
            guest,false,Changed));

        var emptySnapshot=new HostGeneBankSnapshot(HostGeneBankReadStatus.Available,
            Records:Array.Empty<HostGeneBankRecord>());
        Assert.Equal(1,GeneBankFavoritesMaintenance.MaintainFromHost(state,"player-a",emptySnapshot,
            true,Changed));
        Assert.Equal(3,callbacks);
        Assert.Empty(state.ForPlayer("player-a"));
    }

    [Fact]
    public void FavoritesStateIsPersonalSaveScopedAndHandlesStaleRecords()
    {
        var state=new GeneBankFavoritesState();
        Assert.True(state.Toggle("player-a","record-1"));
        Assert.True(state.Toggle("player-a","record-2"));
        Assert.False(state.Toggle("player-a","record-1"));
        Assert.True(state.Toggle("player-b","record-2"));
        Assert.True(state.Contains("player-a","record-2"));
        Assert.False(state.Contains("player-a","record-1"));
        Assert.False(state.Contains("player-b","record-1"));
        Assert.Equal(new[]{"record-2"},state.ForPlayer("player-a"));
        Assert.Equal(new[]{"record-2"},state.ForPlayer("player-b"));
        var encoded=GeneBankFavoritesCodec.Encode(state);
        Assert.Equal(encoded,GeneBankFavoritesCodec.Encode(state));
        Assert.True(GeneBankFavoritesCodec.TryDecode(encoded,out var decoded));
        Assert.NotNull(decoded);
        Assert.Equal(encoded,GeneBankFavoritesCodec.Encode(decoded!));
        Assert.Single(decoded!.Players["player-a"]);
        Assert.Single(decoded.Players["player-b"]);

        Assert.False(GeneBankFavoritesCodec.TryDecode(null,out _));
        Assert.False(GeneBankFavoritesCodec.TryDecode("{}",out _));
        Assert.False(GeneBankFavoritesCodec.TryDecode(encoded.Replace("\"Version\":1","\"Version\":2",
            StringComparison.Ordinal),out _));
        Assert.False(GeneBankFavoritesCodec.TryDecode(
            "{\"Version\":1,\"Players\":{\"player-a\":[\"record-1\",\"record-1\"]}}",out _));
        Assert.False(GeneBankFavoritesCodec.Valid(new GeneBankFavoritesState
        {
            Players=new Dictionary<string,List<string>>(StringComparer.Ordinal)
            {
                ["p"]=new List<string>{"bad id"}
            }
        }));

        var staleState=new GeneBankFavoritesState();
        staleState.Toggle("player-a","missing");
        staleState.Toggle("player-a","existing");
        Assert.Equal(1,staleState.PruneMissing("player-a",new HashSet<string>(StringComparer.Ordinal){"existing"}));
        Assert.Equal(new[]{"existing"},staleState.ForPlayer("player-a"));
        staleState.Remove("player-a","existing");
        Assert.Empty(staleState.ForPlayer("player-a"));
        Assert.Empty(staleState.Players);

        var otherSave=new GeneBankFavoritesState();
        otherSave.Toggle("player-a","record-x");
        Assert.False(otherSave.Contains("player-a","existing"));
        Assert.True(state.Contains("player-a","record-2"));
    }
}


