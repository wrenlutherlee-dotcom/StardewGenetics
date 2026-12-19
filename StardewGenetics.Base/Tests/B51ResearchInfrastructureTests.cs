using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.History;

namespace StardewGenetics.Base.Tests;

public sealed class B51ResearchInfrastructureTests
{
    private const string LegacyV1Json=
        "{\"Version\":1,\"Difficulty\":\"Hard\",\"Species\":[{\"SpeciesId\":\"sp.parsnip\",\"SchemaId\":\"schema.standard\",\"SchemaVersion\":1,\"Level\":\"Observed\",\"ObservedPloidies\":[4,2,2]}],\"Traits\":[{\"SpeciesId\":\"sp.parsnip\",\"SchemaId\":\"schema.standard\",\"SchemaVersion\":1,\"EffectId\":\"effect.yield\",\"Level\":\"Observed\"}],\"Alleles\":[{\"SpeciesId\":\"sp.parsnip\",\"SchemaId\":\"schema.standard\",\"SchemaVersion\":1,\"LocusId\":\"Yield\",\"AlleleId\":\"A\",\"Level\":\"Mastered\"}],\"Genotypes\":[{\"SpeciesId\":\"sp.parsnip\",\"SchemaId\":\"schema.standard\",\"SchemaVersion\":1,\"Ploidy\":2,\"GenotypeKey\":\"KEY1\",\"Level\":\"Mastered\",\"Genes\":[{\"LocusId\":\"Yield\",\"Alleles\":[\"A\",\"A\"]}]}],\"Detections\":[{\"MaterialId\":\"mat-1\",\"SpeciesId\":\"sp.parsnip\",\"SchemaId\":\"schema.standard\",\"SchemaVersion\":1,\"GenotypeKey\":\"KEY1\",\"Level\":\"Mastered\"}]}";

    private sealed class SaveStore
    {
        internal Dictionary<string,string> Values=new(StringComparer.Ordinal);
        internal int Writes;
        internal bool FailWrite;
        internal bool CorruptWrite;
        internal bool ThrowReadCurrent;
        internal bool ThrowReadLegacy;
        internal bool ThrowReadBack;
        internal bool CorruptReadBack;

        internal CodexLoadResult Load()=>CodexSaveMigration.Load(
            ()=>{
                if(ThrowReadCurrent)throw new IOException("current read failed");
                return Values.TryGetValue(CodexSaveMigration.CurrentSaveDataKey,out var value)?value:null;
            },
            ()=>{
                if(ThrowReadLegacy)throw new IOException("legacy read failed");
                return Values.TryGetValue(CodexSaveMigration.LegacySaveDataKey,out var value)?value:null;
            },
            encoded=>{
                Writes++;
                if(FailWrite)throw new IOException("write failed");
                Values[CodexSaveMigration.CurrentSaveDataKey]=CorruptWrite?"{corrupt":encoded;
            },
            ()=>{
                if(ThrowReadBack)throw new IOException("readback failed");
                if(CorruptReadBack)return "{corrupt";
                return Values.TryGetValue(CodexSaveMigration.CurrentSaveDataKey,out var value)?value:null;
            });
    }

    private static string MinimalV2(string contributions)=>
        "{\"Version\":2,\"Difficulty\":\"Normal\",\"Species\":[],\"Traits\":[],\"Alleles\":[],\"Genotypes\":[],\"Detections\":[],\"Contributions\":"+contributions+"}";

    [Fact]
    public void CodecV2RoundTripsContributionsDeterministicallyAndRejectsInvalidData()
    {
        var state=new CodexSaveState {Difficulty=ResearchDifficulty.Hard};
        var reference=ContributionIdentity.DetectionReference("mat-1");
        Assert.Equal(ContributionOutcome.Added,ContributionLedger.Record(state,"1001",ContributionKind.Detection,
            reference,7,null,out var record));
        Assert.NotNull(record);
        Assert.StartsWith("sgce1-",record!.EventId,StringComparison.Ordinal);

        string first=CodexSaveStateCodec.Encode(state);
        string second=CodexSaveStateCodec.Encode(state);
        Assert.Equal(first,second);
        Assert.Contains("\"Version\":2",first,StringComparison.Ordinal);
        Assert.Contains("\"Contributions\":[{",first,StringComparison.Ordinal);
        Assert.True(CodexSaveStateCodec.TryDecode(first,out var decoded));
        Assert.NotNull(decoded);
        Assert.Equal(first,CodexSaveStateCodec.Encode(decoded!));
        var decodedRecord=Assert.Single(decoded!.Contributions);
        Assert.Equal(record.EventId,decodedRecord.EventId);
        Assert.Equal("1001",decodedRecord.PlayerId);
        Assert.Equal(ContributionKind.Detection,decodedRecord.Kind);
        Assert.Equal(reference,decodedRecord.ReferenceKey);
        Assert.Equal(7,decodedRecord.GameDay);

        Assert.False(CodexSaveStateCodec.TryDecode(MinimalV2("[]").Replace("\"Version\":2","\"Version\":3",
            StringComparison.Ordinal),out _));
        Assert.False(CodexSaveStateCodec.TryDecode(
            "{\"Version\":2,\"Difficulty\":\"Normal\",\"Species\":[],\"Traits\":[],\"Alleles\":[],\"Genotypes\":[],\"Detections\":[]}",
            out _));
        Assert.False(CodexSaveStateCodec.TryDecode(first.Replace("\"GameDay\":7","\"GameDay\":-1",
            StringComparison.Ordinal),out _));
        Assert.False(CodexSaveStateCodec.TryDecode(first.Replace("\"PlayerId\":\"1001\"","\"PlayerId\":\"\"",
            StringComparison.Ordinal),out _));
        Assert.False(CodexSaveStateCodec.TryDecode(first.Replace("\"Kind\":\"Detection\"","\"Kind\":\"Unknown\"",
            StringComparison.Ordinal),out _));
        Assert.False(CodexSaveStateCodec.TryDecode(first.Replace("\"GameDay\":7",
            "\"GameDay\":7,\"FutureField\":true",StringComparison.Ordinal),out _));
        Assert.False(CodexSaveStateCodec.TryDecode(first.Replace("{\"Version\":2",
            "{\"FutureField\":true,\"Version\":2",StringComparison.Ordinal),out _));
        Assert.False(CodexSaveStateCodec.TryDecode(MinimalV2(
            "[{\"EventId\":\"same\",\"PlayerId\":\"1\",\"Kind\":\"Detection\",\"ReferenceKey\":\"ref\",\"GameDay\":1},"+
            "{\"EventId\":\"same\",\"PlayerId\":\"2\",\"Kind\":\"Detection\",\"ReferenceKey\":\"ref\",\"GameDay\":1}]"),
            out _));

        var invalid=new CodexSaveState();
        invalid.Contributions.Add(new ContributionRecord
        {
            EventId="sgce1-a",PlayerId="1",Kind=ContributionKind.Detection,ReferenceKey="ref",GameDay=1
        });
        invalid.Contributions.Add(new ContributionRecord
        {
            EventId="sgce1-a",PlayerId="2",Kind=ContributionKind.Detection,ReferenceKey="ref",GameDay=1
        });
        Assert.Throws<InvalidOperationException>(()=>CodexSaveStateCodec.Encode(invalid));

        var properties=typeof(ContributionRecord).GetProperties()
            .Select(property=>property.Name).ToArray();
        foreach(var forbidden in new[]{"Xp","Experience","Level","Profession","Reward"})
        {
            Assert.DoesNotContain(properties,name=>name.Contains(forbidden,StringComparison.OrdinalIgnoreCase));
        }
    }

    [Fact]
    public void ContributionLedgerDeduplicatesEventsAllowsMultiplePlayersAndNeverStoresExperience()
    {
        var state=new CodexSaveState();
        var detectionReference=ContributionIdentity.DetectionReference("mat-1");
        Assert.Equal(ContributionOutcome.Added,ContributionLedger.Record(state,"1001",
            ContributionKind.Detection,detectionReference,5,null,out var first));
        string expectedEventId=ContributionIdentity.CreateEventId(ContributionKind.Detection,"1001",detectionReference);
        Assert.Equal(expectedEventId,first!.EventId);
        Assert.Equal(ContributionOutcome.Duplicate,ContributionLedger.Record(state,"1001",
            ContributionKind.Detection,detectionReference,5,null,out var duplicate));
        Assert.Null(duplicate);
        Assert.Single(state.Contributions);
        Assert.Equal(ContributionOutcome.Added,ContributionLedger.Record(state,"2002",
            ContributionKind.Detection,detectionReference,6,null,out var second));
        Assert.NotEqual(first.EventId,second!.EventId);
        Assert.Equal("2002",second.PlayerId);
        Assert.Equal(ContributionOutcome.Added,ContributionLedger.Record(state,"1001",
            ContributionKind.Experiment,detectionReference,7,"experiment-1",out var experimentEvent));
        Assert.NotEqual(first.EventId,experimentEvent!.EventId);
        Assert.Equal(ContributionOutcome.Duplicate,ContributionLedger.Record(state,"1001",
            ContributionKind.Experiment,detectionReference,8,"experiment-1",out _));
        Assert.Equal(3,state.Contributions.Count);

        Assert.Equal(ContributionOutcome.Invalid,ContributionLedger.Record(state,null,
            ContributionKind.Detection,detectionReference,1,null,out _));
        Assert.Equal(ContributionOutcome.Invalid,ContributionLedger.Record(state,"bad player",
            ContributionKind.Detection,detectionReference,1,null,out _));
        Assert.Equal(ContributionOutcome.Invalid,ContributionLedger.Record(state,"1001",
            ContributionKind.Detection,detectionReference,-1,null,out _));
        Assert.Equal(ContributionOutcome.Invalid,ContributionLedger.Record(state,"1001",
            (ContributionKind)99,detectionReference,1,null,out _));
        Assert.Equal(ContributionOutcome.Invalid,ContributionLedger.Record(state,"1001",
            ContributionKind.Detection," ",1,null,out _));
        Assert.Equal(3,state.Contributions.Count);

        string speciesReference=ContributionIdentity.SpeciesReference("sp","schema",1);
        string traitReference=ContributionIdentity.TraitReference("sp","schema",1,"effect");
        string alleleReference=ContributionIdentity.AlleleReference("sp","schema",1,"locus","allele");
        string genotypeReference=ContributionIdentity.GenotypeReference("sp","schema",1,"KEY1");
        Assert.NotEqual(speciesReference,traitReference);
        Assert.NotEqual(traitReference,alleleReference);
        Assert.NotEqual(alleleReference,genotypeReference);
        Assert.DoesNotContain("Alleles",genotypeReference,StringComparison.Ordinal);
        Assert.Equal(genotypeReference,ContributionIdentity.GenotypeReference("sp","schema",1,"KEY1"));

        foreach(var difficulty in GeneticsVisibility.All)
        {
            var atMaxLevel=new CodexSaveState {Difficulty=difficulty};
            Assert.Equal(ContributionOutcome.Added,ContributionLedger.Record(atMaxLevel,"1001",
                ContributionKind.Discovery,speciesReference,10,null,out _));
            Assert.Single(atMaxLevel.Contributions);
        }
    }

    [Fact]
    public void MigrationFromV1PreservesKnowledgeLeavesLegacyUntouchedAndIsIdempotent()
    {
        var store=new SaveStore();
        store.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        var first=store.Load();

        Assert.Equal(CodexLoadStatus.Migrated,first.Status);
        Assert.True(first.Writable);
        Assert.Equal(1,store.Writes);
        Assert.Equal(LegacyV1Json,store.Values[CodexSaveMigration.LegacySaveDataKey]);
        Assert.True(store.Values.ContainsKey(CodexSaveMigration.CurrentSaveDataKey));
        Assert.Equal(2,first.State.Version);
        Assert.Equal(ResearchDifficulty.Hard,first.State.Difficulty);
        var species=Assert.Single(first.State.Species);
        Assert.Equal(new[]{2,4},species.ObservedPloidies);
        Assert.Single(first.State.Traits);
        Assert.Single(first.State.Alleles);
        Assert.Single(first.State.Genotypes);
        Assert.Single(first.State.Detections);
        Assert.Empty(first.State.Contributions);
        string migratedJson=store.Values[CodexSaveMigration.CurrentSaveDataKey];
        Assert.Equal(migratedJson,CodexSaveStateCodec.Encode(first.State));

        var second=store.Load();
        Assert.Equal(CodexLoadStatus.LoadedCurrent,second.Status);
        Assert.True(second.Writable);
        Assert.Equal(1,store.Writes);
        Assert.Equal(migratedJson,CodexSaveStateCodec.Encode(second.State));
        Assert.Equal(LegacyV1Json,store.Values[CodexSaveMigration.LegacySaveDataKey]);

        var retryStore=new SaveStore();
        retryStore.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        var repeated=retryStore.Load();
        Assert.Equal(CodexLoadStatus.Migrated,repeated.Status);
        Assert.Equal(migratedJson,retryStore.Values[CodexSaveMigration.CurrentSaveDataKey]);

        var emptyLegacyStore=new SaveStore();
        emptyLegacyStore.Values[CodexSaveMigration.LegacySaveDataKey]=
            "{\"Version\":1,\"Difficulty\":\"Casual\",\"Species\":[],\"Traits\":[],\"Alleles\":[],\"Genotypes\":[],\"Detections\":[]}";
        var emptyLegacy=emptyLegacyStore.Load();
        Assert.Equal(CodexLoadStatus.Migrated,emptyLegacy.Status);
        Assert.True(emptyLegacy.Writable);
        Assert.Equal(ResearchDifficulty.Casual,emptyLegacy.State.Difficulty);
        Assert.Empty(emptyLegacy.State.Species);
        Assert.Empty(emptyLegacy.State.Contributions);
    }

    [Fact]
    public void MigrationHandlesEmptySaveAndPrefersValidCurrentV2OverLegacy()
    {
        var store=new SaveStore();
        var fresh=store.Load();
        Assert.Equal(CodexLoadStatus.Fresh,fresh.Status);
        Assert.True(fresh.Writable);
        Assert.Equal(0,store.Writes);
        Assert.Equal(2,fresh.State.Version);
        Assert.Empty(fresh.State.Contributions);
        Assert.Empty(store.Values);

        string current=CodexSaveStateCodec.Encode(fresh.State);
        store.Values[CodexSaveMigration.CurrentSaveDataKey]=current;
        store.Values[CodexSaveMigration.LegacySaveDataKey]="{broken";
        var loaded=store.Load();
        Assert.Equal(CodexLoadStatus.LoadedCurrent,loaded.Status);
        Assert.True(loaded.Writable);
        Assert.Equal(0,store.Writes);
        Assert.Equal(current,CodexSaveStateCodec.Encode(loaded.State));
        Assert.Equal("{broken",store.Values[CodexSaveMigration.LegacySaveDataKey]);
    }

    [Fact]
    public void MigrationRejectsCorruptUnknownFutureAndIllegalDataWithoutOverwriting()
    {
        var corruptLegacy=new SaveStore();
        corruptLegacy.Values[CodexSaveMigration.LegacySaveDataKey]="{broken";
        AssertInvalid(corruptLegacy,CodexLoadStatus.LegacyInvalid);

        var unknownLegacy=new SaveStore();
        unknownLegacy.Values[CodexSaveMigration.LegacySaveDataKey]=
            LegacyV1Json.Replace("\"Version\":1","\"Version\":99",StringComparison.Ordinal);
        AssertInvalid(unknownLegacy,CodexLoadStatus.LegacyInvalid);

        var unknownFieldLegacy=new SaveStore();
        unknownFieldLegacy.Values[CodexSaveMigration.LegacySaveDataKey]=
            LegacyV1Json.Substring(0,LegacyV1Json.Length-1)+",\"FutureField\":true}";
        AssertInvalid(unknownFieldLegacy,CodexLoadStatus.LegacyInvalid);

        var corruptCurrent=new SaveStore();
        corruptCurrent.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        corruptCurrent.Values[CodexSaveMigration.CurrentSaveDataKey]="{broken";
        AssertInvalid(corruptCurrent,CodexLoadStatus.CurrentInvalid);

        var futureCurrent=new SaveStore();
        futureCurrent.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        futureCurrent.Values[CodexSaveMigration.CurrentSaveDataKey]=
            CodexSaveStateCodec.Encode(new CodexSaveState()).Replace("\"Version\":2","\"Version\":99",
                StringComparison.Ordinal);
        AssertInvalid(futureCurrent,CodexLoadStatus.CurrentInvalid);

        var legacyShapedCurrent=new SaveStore();
        legacyShapedCurrent.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        legacyShapedCurrent.Values[CodexSaveMigration.CurrentSaveDataKey]=LegacyV1Json;
        AssertInvalid(legacyShapedCurrent,CodexLoadStatus.CurrentInvalid);

        var readCurrentFailure=new SaveStore {ThrowReadCurrent=true};
        AssertInvalid(readCurrentFailure,CodexLoadStatus.StorageReadFailed);

        var readLegacyFailure=new SaveStore {ThrowReadLegacy=true};
        AssertInvalid(readLegacyFailure,CodexLoadStatus.StorageReadFailed);
    }

    private static void AssertInvalid(SaveStore store,CodexLoadStatus expected)
    {
        var before=store.Values.ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
        var result=store.Load();
        Assert.Equal(expected,result.Status);
        Assert.False(result.Writable);
        Assert.Equal(0,store.Writes);
        Assert.Empty(result.State.Species);
        Assert.Empty(result.State.Traits);
        Assert.Empty(result.State.Alleles);
        Assert.Empty(result.State.Genotypes);
        Assert.Empty(result.State.Detections);
        Assert.Empty(result.State.Contributions);
        Assert.Equal(before.Count,store.Values.Count);
        foreach(var pair in before)
            Assert.Equal(pair.Value,store.Values[pair.Key]);
    }

    [Fact]
    public void MigrationWriteOrVerificationFailureKeepsLegacyAndCanRetry()
    {
        var writeFailure=new SaveStore {FailWrite=true};
        writeFailure.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        var failed=writeFailure.Load();
        Assert.Equal(CodexLoadStatus.MigrationWriteFailed,failed.Status);
        Assert.False(failed.Writable);
        Assert.Equal(1,writeFailure.Writes);
        Assert.Single(failed.State.Species);
        Assert.Empty(failed.State.Contributions);
        Assert.Equal(LegacyV1Json,writeFailure.Values[CodexSaveMigration.LegacySaveDataKey]);
        Assert.False(writeFailure.Values.ContainsKey(CodexSaveMigration.CurrentSaveDataKey));

        writeFailure.FailWrite=false;
        var retried=writeFailure.Load();
        Assert.Equal(CodexLoadStatus.Migrated,retried.Status);
        Assert.True(retried.Writable);
        Assert.Equal(2,writeFailure.Writes);
        Assert.Equal(CodexSaveStateCodec.Encode(failed.State),
            writeFailure.Values[CodexSaveMigration.CurrentSaveDataKey]);
        Assert.Equal(LegacyV1Json,writeFailure.Values[CodexSaveMigration.LegacySaveDataKey]);

        var badWrite=new SaveStore {CorruptWrite=true};
        badWrite.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        var mismatch=badWrite.Load();
        Assert.Equal(CodexLoadStatus.MigrationVerificationFailed,mismatch.Status);
        Assert.False(mismatch.Writable);
        Assert.Single(mismatch.State.Species);
        Assert.Equal(LegacyV1Json,badWrite.Values[CodexSaveMigration.LegacySaveDataKey]);
        Assert.Equal("{corrupt",badWrite.Values[CodexSaveMigration.CurrentSaveDataKey]);
        var blockedOnReload=badWrite.Load();
        Assert.Equal(CodexLoadStatus.CurrentInvalid,blockedOnReload.Status);
        Assert.False(blockedOnReload.Writable);
        Assert.Equal(LegacyV1Json,badWrite.Values[CodexSaveMigration.LegacySaveDataKey]);
        Assert.Equal("{corrupt",badWrite.Values[CodexSaveMigration.CurrentSaveDataKey]);

        var badReadBack=new SaveStore {CorruptReadBack=true};
        badReadBack.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        var readBackFailure=badReadBack.Load();
        Assert.Equal(CodexLoadStatus.MigrationVerificationFailed,readBackFailure.Status);
        Assert.False(readBackFailure.Writable);
        Assert.Single(readBackFailure.State.Species);
        Assert.Equal(LegacyV1Json,badReadBack.Values[CodexSaveMigration.LegacySaveDataKey]);

        var thrownReadBack=new SaveStore {ThrowReadBack=true};
        thrownReadBack.Values[CodexSaveMigration.LegacySaveDataKey]=LegacyV1Json;
        var thrown=thrownReadBack.Load();
        Assert.Equal(CodexLoadStatus.MigrationVerificationFailed,thrown.Status);
        Assert.False(thrown.Writable);
        Assert.Single(thrown.State.Species);
        Assert.Equal(LegacyV1Json,thrownReadBack.Values[CodexSaveMigration.LegacySaveDataKey]);
    }

    [Fact]
    public void SessionsEnforceContributionAuthorityDedupAndGuestReadOnlySnapshots()
    {
        var reference=ContributionIdentity.DetectionReference("mat-1");
        var host=new CodexSession();
        host.LoadHost(new CodexSaveState(),true,"session-host");
        Assert.Equal(CodexMutationResult.Applied,host.RecordContribution("1001",
            ContributionKind.Detection,reference,1));
        Assert.Equal(2,host.Revision);
        Assert.Equal(CodexMutationResult.NoChange,host.RecordContribution("1001",
            ContributionKind.Detection,reference,2));
        Assert.Equal(2,host.Revision);
        Assert.Single(host.State!.Contributions);
        Assert.Equal(CodexMutationResult.Applied,host.RecordContribution("2002",
            ContributionKind.Detection,reference,2));
        Assert.Equal(2,host.State.Contributions.Count);
        Assert.Equal(CodexMutationResult.Invalid,host.RecordContribution(null,
            ContributionKind.Detection,reference,2));
        Assert.Equal(2,host.State.Contributions.Count);

        string eventId=host.State.Contributions[0].EventId;
        var snapshot=host.CreateHostSnapshot();
        Assert.NotNull(snapshot);
        Assert.Equal(2,snapshot!.Version);
        Assert.DoesNotContain(eventId,snapshot.StateJson,StringComparison.Ordinal);
        Assert.Contains("\"Contributions\":[]",snapshot.StateJson,StringComparison.Ordinal);
        Assert.Equal(2,host.State.Contributions.Count);

        var readOnly=new CodexSession();
        var readOnlyState=new CodexSaveState();
        readOnly.LoadHost(readOnlyState,false,"session-readonly");
        Assert.Equal(CodexMutationResult.DeniedUnavailable,readOnly.RecordContribution("1001",
            ContributionKind.Detection,reference,1));
        Assert.Empty(readOnlyState.Contributions);

        var guest=new CodexSession();
        guest.LoadGuest();
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,guest.RecordContribution("1001",
            ContributionKind.Detection,reference,1));
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(snapshot));
        Assert.NotNull(guest.State);
        Assert.Empty(guest.State!.Contributions);
        Assert.Equal(CodexMutationResult.DeniedGuestReadOnly,guest.RecordContribution("1001",
            ContributionKind.Detection,reference,1));
        Assert.Empty(guest.State.Contributions);
        Assert.Equal(CodexMutationResult.Invalid,guest.ApplyGuestSnapshot(snapshot with {Version=1}));

        var tampered=snapshot with
        {
            Revision=snapshot.Revision+1,
            StateJson=CodexSaveStateCodec.Encode(host.State)
        };
        Assert.Equal(CodexMutationResult.Applied,guest.ApplyGuestSnapshot(tampered));
        Assert.Empty(guest.State!.Contributions);
        Assert.Equal(2,host.State.Contributions.Count);
    }

    [Fact]
    public void MigratedV2StateKeepsFourTierVisibilityAndExistingCodexRegression()
    {
        var (core,catalog)=B2TestSupport.LoadOfficial();
        var text=B2TestSupport.EnglishText();
        var state=new CodexSaveState();
        var parsnip=B2TestSupport.TrackMaterial(core,core.InitialMaterials.Create(B2TestSupport.SpeciesId("parsnip")),
            "parsnip-1",1);
        var tulipRecord=core.InitialMaterials.Create(B2TestSupport.SpeciesId("tulip"));
        var tulip=B2TestSupport.TrackMaterial(core,tulipRecord,"tulip-1",1);
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,parsnip,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.Equal(DiscoveryOutcome.Changed,CodexDiscovery.Observe(state,tulip,ObserveMode.Observe,
            ResearchDifficulty.Normal,catalog,core.Query));
        Assert.True(CodexDiscovery.RecordDetection(state,"tulip-1",tulip,catalog,core.Query));
        string contributionReference=ContributionIdentity.DetectionReference("tulip-1");
        Assert.Equal(ContributionOutcome.Added,ContributionLedger.Record(state,"1001",
            ContributionKind.Detection,contributionReference,3,null,out var contribution));
        string contributionEventId=contribution!.EventId;
        string encoded=CodexSaveStateCodec.Encode(state);
        Assert.True(CodexSaveStateCodec.TryDecode(encoded,out var decoded));
        var restored=decoded!;
        Assert.Single(restored.Contributions);
        // R05：普通难度观察 parsnip 与 tulip 各自掌握基因型；仅 tulip 存在检测记录。
        Assert.Equal(2,restored.Genotypes.Count);
        Assert.Single(restored.Detections);
        var lookup=B2TestSupport.Lookup(tulip);

        foreach(var difficulty in GeneticsVisibility.All)
        {
            var entries=CodexPresentation.BuildCodexEntries(catalog,core.Query,restored,difficulty,text);
            var allText=string.Join("\n",entries.SelectMany(entry=>new[]
            {
                entry.Title,entry.Subtitle,entry.StatusLabel,entry.SearchText
            }.Concat(entry.Sections.SelectMany(section=>new[]{section.Header}.Concat(
                section.Rows.SelectMany(row=>new[]{row.Label,row.Value}))))));
            Assert.DoesNotContain(contributionEventId,allText,StringComparison.Ordinal);
            Assert.DoesNotContain(contributionReference,allText,StringComparison.Ordinal);
            Assert.Contains(entries,entry=>entry.Kind==CodexEntryKind.Species);
            Assert.Contains(entries,entry=>entry.Kind==CodexEntryKind.Trait);
            bool actualGenotype=difficulty is ResearchDifficulty.Casual or ResearchDifficulty.Normal;
            bool ploidy=difficulty!=ResearchDifficulty.Hardcore;
            bool hardcore=difficulty==ResearchDifficulty.Hardcore;
            Assert.Equal(actualGenotype,entries.Any(entry=>entry.Kind==CodexEntryKind.Genotype));
            Assert.Equal(actualGenotype,entries.Any(entry=>entry.Kind==CodexEntryKind.Allele));
            Assert.Equal(ploidy,entries.Any(entry=>entry.Kind==CodexEntryKind.Ploidy));
            var material=CodexPresentation.BuildMaterial(lookup,"Tulip Seeds",catalog,core.Query,restored,
                difficulty,text,"F8");
            Assert.True(material.Available);
            string detailText=string.Join("\n",material.Detail.Sections.SelectMany(section=>
                new[]{section.Header}.Concat(section.Rows.SelectMany(row=>new[]{row.Label,row.Value}))));
            if(actualGenotype)
            {
                Assert.Contains("F/F",detailText,StringComparison.Ordinal);
                Assert.DoesNotContain("Flower Color: F / F",detailText,StringComparison.Ordinal);
                Assert.Contains("Genotype: Known",material.TooltipSuffix,StringComparison.Ordinal);
                Assert.DoesNotContain("Not yet mastered",detailText,StringComparison.Ordinal);
            }
            else
            {
                Assert.DoesNotContain("Flower Color: F / F",detailText,StringComparison.Ordinal);
                Assert.DoesNotContain("F/F",detailText,StringComparison.Ordinal);
                Assert.DoesNotContain("F / F",material.TooltipSuffix,StringComparison.Ordinal);
                Assert.Contains("Genotype: Restricted by research difficulty",material.TooltipSuffix,
                    StringComparison.Ordinal);
            }
            if(hardcore)
            {
                Assert.DoesNotContain("2n",detailText,StringComparison.Ordinal);
                Assert.Contains("Restricted by research difficulty",detailText,StringComparison.Ordinal);
            }
        }

        var session=new CodexSession();
        session.LoadHost(restored,true,"session-vis");
        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Hardcore));
        Assert.Equal(2,session.State!.Genotypes.Count);
        Assert.Single(session.State.Detections);
        Assert.Single(session.State.Contributions);
        Assert.Equal(ResearchDifficulty.Hardcore,session.State.Difficulty);
        Assert.Equal(CodexMutationResult.Applied,session.SetDifficulty(ResearchDifficulty.Casual));
        Assert.True(CodexSaveStateCodec.TryDecode(CodexSaveStateCodec.Encode(session.State!),out var resealed));
        Assert.Equal(ResearchDifficulty.Casual,resealed!.Difficulty);
        Assert.Equal(2,resealed.Genotypes.Count);
        Assert.Single(resealed.Detections);
        Assert.Single(resealed.Contributions);
    }

    [Fact]
    public void ExperienceSettlementRemainsClosedAndPackageExcludesThirdPartyAssemblies()
    {
        string root=B2TestSupport.RepoRoot();
        var baseSources=Directory.GetFiles(Path.Combine(root,"StardewGenetics.Base"),"*.cs",
                SearchOption.AllDirectories)
            .Where(path=>!path.Contains(Path.Combine("Tests",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("bin",string.Empty),StringComparison.Ordinal))
            .Where(path=>!path.Contains(Path.Combine("obj",string.Empty),StringComparison.Ordinal))
            .ToArray();
        Assert.NotEmpty(baseSources);
        int skillCallSites=0;
        foreach(var source in baseSources)
        {
            string content=File.ReadAllText(source);
            bool adapter=source.EndsWith(Path.Combine("Gameplay","SpaceCoreGeneticsSkillAdapter.cs"),
                StringComparison.Ordinal);
            Assert.DoesNotContain("AddExperienceForCustomSkill",content,StringComparison.Ordinal);
            Assert.DoesNotContain("Skills.AddExperience",content,StringComparison.Ordinal);
            if(adapter)
            {
                Assert.Equal(1,content.Split("AddCustomSkillExperience(",StringSplitOptions.None).Length-1);
                skillCallSites++;
            }
            else
            {
                Assert.DoesNotContain("AddCustomSkillExperience",content,StringComparison.Ordinal);
                foreach(var forbidden in new[]{"using SpaceCore","Skills.RegisterSkill","Skills.Skill","SpaceCore."})
                    Assert.DoesNotContain(forbidden,content,StringComparison.Ordinal);
            }
        }
        Assert.Equal(1,skillCallSites);
        var breeding=BaseBreedingConfig.ParseSingle(File.ReadAllText(Path.Combine(root,"StardewGenetics.Base",
            "assets","breeding.json")));
        Assert.False(breeding.Progression.RealExperienceSettlementEnabled);
        Assert.False(breeding.Progression.DailyPracticeSummaryEnabled);

        string script=File.ReadAllText(Path.Combine(root,"scripts","package-dev.ps1"));
        foreach(var forbiddenDll in new[]
                {
                    "SpaceCore.dll","StardewUI.dll","ContentPatcher.dll","GenericModConfigMenu.dll",
                    "StardewValley.dll","StardewModdingAPI.dll","0Harmony.dll"
                })
        {
            Assert.Contains("'"+forbiddenDll+"'",script,StringComparison.Ordinal);
        }
    }
}
