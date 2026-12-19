using System.Reflection;
using System.Text.Json;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B72TastingPersistenceTests
{
    private static TastingKnowledge MakeKnowledge(int seed)
    {
        var observations=new List<SensoryObservation>
        {
            new("Example.effect.taste_"+seed.ToString("D5"),(SensoryBand)(seed%5))
        };
        observations.Sort((left,right)=>StringComparer.Ordinal.Compare(left.EffectId,right.EffectId));
        var conclusion=(TastingConclusion)(seed%6);
        string id=TastingKnowledgeFingerprint.Compute(observations,conclusion);
        return new TastingKnowledge(id,Array.AsReadOnly(observations.ToArray()),conclusion);
    }

    private static TastingStackIdentity Identity(int seed)=>
        new(TastingContract.StackFingerprintVersion,((uint)seed).ToString("X64"));

    private static TastingMutationResult Record(TastingPersistenceController controller,string playerId,
        int day,TastingStackIdentity identity,TastingKnowledge knowledge,int maxRecords=16384)=>
        controller.TryRecord(playerId,day,maxRecords,identity,knowledge);

    private static string Encode(TastingSaveState state)=>TastingSaveStateCodec.Encode(state);

    private static TastingSaveState Decode(string json)
    {
        Assert.True(TastingSaveStateCodec.TryDecode(json,out var state));
        return state!;
    }

    [Fact]
    public void PersonalRecordsArePerPlayerAndSharedSensoryKnowledgeIsDeduplicated()
    {
        var controller=B72TestSupport.LoadedHostController(out var writes);
        var knowledgeA=MakeKnowledge(1);
        var identityA=Identity(1);
        var first=Record(controller,"1001",5,identityA,knowledgeA);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,first.Status);
        Assert.True(first.AddedSharedKnowledge);
        Assert.Equal(5,controller.State!.Players.Single().Records.Single().FirstTastedDay);
        Assert.Single(controller.State.SharedKnowledge);
        Assert.True(controller.Dirty);

        var duplicate=Record(controller,"1001",9,identityA,knowledgeA);
        Assert.Equal(TastingOutcomeStatus.Duplicate,duplicate.Status);
        Assert.Null(duplicate.Candidate);
        Assert.Single(controller.State.Players.Single().Records);

        var otherPlayer=Record(controller,"1002",8,identityA,knowledgeA);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,otherPlayer.Status);
        Assert.False(otherPlayer.AddedSharedKnowledge);
        Assert.Single(controller.State.SharedKnowledge);
        Assert.Equal(2,controller.State.Players.Count);
        Assert.Single(controller.State.Players.Single(player=>player.PlayerId=="1002").Records);
        Assert.Equal(8,controller.State.Players.Single(player=>player.PlayerId=="1002").Records.Single().FirstTastedDay);

        var sameSensoryDifferentClass=Record(controller,"1002",10,Identity(2),knowledgeA);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,sameSensoryDifferentClass.Status);
        Assert.False(sameSensoryDifferentClass.AddedSharedKnowledge);
        Assert.Single(controller.State.SharedKnowledge);
        Assert.Equal(2,controller.State.Players.Single(player=>player.PlayerId=="1002").Records.Count);

        var knowledgeC=MakeKnowledge(2);
        var newSensory=Record(controller,"1001",11,Identity(3),knowledgeC);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,newSensory.Status);
        Assert.True(newSensory.AddedSharedKnowledge);
        Assert.Equal(2,controller.State.SharedKnowledge.Count);
        foreach(var player in controller.State.Players)
        {
            foreach(var record in player.Records)
                Assert.Contains(controller.State.SharedKnowledge,item=>item.KnowledgeId==record.KnowledgeId);
        }

        controller.OnSaving();
        var saved=Assert.Single(writes);
        var decoded=Decode(saved);
        Assert.Equal(saved,Encode(decoded));
        var reloaded=B72TestSupport.LoadedHostController(out var noWrites,raw:saved);
        var afterReload=Record(reloaded,"1001",12,identityA,knowledgeA);
        Assert.Equal(TastingOutcomeStatus.Duplicate,afterReload.Status);
        Assert.Empty(noWrites);
        Assert.Equal(0,reloaded.SuccessfulWrites);
    }

    [Fact]
    public void CapacityLimitsAreBoundedWithoutDeletingHistoryOrCreatingDanglingReferences()
    {
        var controller=B72TestSupport.LoadedHostController(out _);
        var knowledgeA=MakeKnowledge(1);
        var knowledgeB=MakeKnowledge(2);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,
            Record(controller,"1001",1,Identity(1),knowledgeA,maxRecords:1).Status);
        controller.OnSaving();
        string beforeFailure=Encode(controller.State!);
        var playerFull=Record(controller,"1001",2,Identity(2),knowledgeB,maxRecords:1);
        Assert.Equal(TastingOutcomeStatus.CapacityExceeded,playerFull.Status);
        Assert.Null(playerFull.Candidate);
        Assert.Equal(beforeFailure,Encode(controller.State!));
        Assert.Single(controller.State!.Players.Single().Records);
        Assert.Equal(TastingOutcomeStatus.Duplicate,
            Record(controller,"1001",3,Identity(1),knowledgeA,maxRecords:1).Status);
        var otherPlayer=Record(controller,"1002",4,Identity(2),knowledgeB,maxRecords:1);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,otherPlayer.Status);
        Assert.True(otherPlayer.AddedSharedKnowledge);
        Assert.Equal(2,controller.State.SharedKnowledge.Count);

        var sharedState=new TastingSaveState();
        for(int index=0;index<TastingContract.SharedKnowledgeCapacity;index++)
            sharedState.SharedKnowledge.Add(MakeKnowledge(index+100));
        var sharedJson=Encode(sharedState);
        var sharedController=B72TestSupport.LoadedHostController(out _,raw:sharedJson);
        var existingKnowledge=sharedState.SharedKnowledge[0];
        var existingAllowed=Record(sharedController,"2001",1,Identity(50),existingKnowledge);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,existingAllowed.Status);
        Assert.False(existingAllowed.AddedSharedKnowledge);
        Assert.Equal(TastingContract.SharedKnowledgeCapacity,sharedController.State!.SharedKnowledge.Count);
        string beforeSharedFailure=Encode(sharedController.State);
        var newKnowledge=MakeKnowledge(9999);
        var sharedFull=Record(sharedController,"2001",2,Identity(51),newKnowledge);
        Assert.Equal(TastingOutcomeStatus.CapacityExceeded,sharedFull.Status);
        Assert.Null(sharedFull.Candidate);
        Assert.Equal(beforeSharedFailure,Encode(sharedController.State));
        Assert.Single(sharedController.State.Players.Single().Records);
        var stillConsistent=Record(sharedController,"2002",3,Identity(51),existingKnowledge);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,stillConsistent.Status);
        foreach(var player in sharedController.State.Players)
            foreach(var record in player.Records)
                Assert.Contains(sharedController.State.SharedKnowledge,item=>item.KnowledgeId==record.KnowledgeId);
    }

    [Fact]
    public void SerializationSizeAndDefaultCapacityBoundsAreEnforced()
    {
        Assert.Equal(16384,TastingContract.DefaultMaxRecordsPerPlayer);
        Assert.Equal(32768,TastingContract.HardMaxRecordsPerPlayer);
        Assert.Equal(16384,TastingLedger.NormalizeMaxRecordsPerPlayer(0));
        Assert.Equal(100,TastingLedger.NormalizeMaxRecordsPerPlayer(100));
        Assert.Equal(32768,TastingLedger.NormalizeMaxRecordsPerPlayer(int.MaxValue));

        var knowledge=MakeKnowledge(1);
        var maxDefault=new TastingSaveState();
        maxDefault.SharedKnowledge.Add(knowledge);
        var records=new List<TastingRecord>();
        for(int index=0;index<TastingContract.DefaultMaxRecordsPerPlayer;index++)
            records.Add(new TastingRecord(1,((ulong)index+1).ToString("X64"),index,knowledge.KnowledgeId));
        maxDefault.Players.Add(new PlayerTastingState("1001",Array.AsReadOnly(records.ToArray())));
        Assert.Equal(TastingEncodeStatus.Ok,TastingSaveStateCodec.TryEncode(maxDefault,out var encoded));
        Assert.NotNull(encoded);
        Assert.True(encoded!.Length<=TastingContract.MaximumJsonLength);
        Assert.True(encoded.Length<TastingContract.MaximumPlayerRecordsJsonLength);
        var decoded=Decode(encoded);
        Assert.Equal(TastingContract.DefaultMaxRecordsPerPlayer,decoded.Players.Single().Records.Count);
        Assert.Equal(encoded,Encode(decoded));

        var overHard=new TastingSaveState {SharedKnowledge=new List<TastingKnowledge>{knowledge}};
        var hardRecords=new List<TastingRecord>();
        for(int index=0;index<=TastingContract.HardMaxRecordsPerPlayer;index++)
            hardRecords.Add(new TastingRecord(1,((ulong)index+1).ToString("X64"),index,knowledge.KnowledgeId));
        overHard.Players.Add(new PlayerTastingState("1001",Array.AsReadOnly(hardRecords.ToArray())));
        Assert.Equal(TastingEncodeStatus.Invalid,TastingSaveStateCodec.TryEncode(overHard,out _));

        var oversizedShared=new TastingSaveState();
        for(int entry=0;entry<1200;entry++)
        {
            string longEffect="e."+entry.ToString("D4")+"."+new string('a',108);
            var observations=Enumerable.Range(0,40)
                .Select(index=>new SensoryObservation(longEffect+index.ToString("D3"),
                    (SensoryBand)((entry+index)%5))).ToArray();
            string id=TastingKnowledgeFingerprint.Compute(observations,(TastingConclusion)(entry%6));
            oversizedShared.SharedKnowledge.Add(new TastingKnowledge(id,
                Array.AsReadOnly(observations),(TastingConclusion)(entry%6)));
        }
        Assert.Equal(TastingEncodeStatus.SizeLimitExceeded,
            TastingSaveStateCodec.TryEncode(oversizedShared,out var rejected));
        Assert.Null(rejected);
        Assert.False(TastingSaveStateCodec.TryDecode(new string('x',TastingContract.MaximumJsonLength+1),out _));
    }

    [Fact]
    public void CorruptAndUnknownVersionDataPreserveOriginalAndDisableWrites()
    {
        var validState=new TastingSaveState();
        var knowledge=MakeKnowledge(1);
        validState.SharedKnowledge.Add(knowledge);
        validState.Players.Add(new PlayerTastingState("1001",Array.AsReadOnly(new[]
        {
            new TastingRecord(1,Identity(1).Fingerprint,1,knowledge.KnowledgeId)
        })));
        string valid=Encode(validState);
        Assert.True(TastingSaveStateCodec.TryDecode(valid,out _));

        var malformed=new List<string>
        {
            "{",
            "[]",
            "null",
            valid.Replace("\"Version\":1","\"Version\":2"),
            valid.Replace("\"Version\":1","\"Version\":1,\"Unknown\":true"),
            "{\"Version\":1,\"SharedKnowledge\":[],\"Players\":[{\"PlayerId\":\"1\",\"Records\":[{\"FingerprintVersion\":1,\"StackFingerprint\":\""+
                Identity(1).Fingerprint+"\",\"FirstTastedDay\":1,\"KnowledgeId\":\""+new string('A',64)+"\"}]}]}",
            "{\"Version\":1,\"SharedKnowledge\":[{\"KnowledgeId\":\""+new string('A',64)+
                "\",\"Sensory\":[],\"Conclusion\":0}],\"Players\":[]}",
            "{\"Version\":1,\"Version\":1,\"SharedKnowledge\":[],\"Players\":[]}",
            "{\"Version\":1,\"SharedKnowledge\":[],\"Players\":[{\"PlayerId\":\"001\",\"Records\":[]}]}",
            "{\"Version\":1,\"SharedKnowledge\":[],\"Players\":[{\"PlayerId\":\"1\",\"Records\":[{\"FingerprintVersion\":2,\"StackFingerprint\":\""+
                Identity(1).Fingerprint+"\",\"FirstTastedDay\":-1,\"KnowledgeId\":\""+new string('A',64)+"\"}]}]}"
        };
        foreach(var raw in malformed)
            Assert.False(TastingSaveStateCodec.TryDecode(raw,out _));

        var dangling=new TastingSaveState();
        dangling.Players.Add(new PlayerTastingState("1001",Array.AsReadOnly(new[]
        {
            new TastingRecord(1,Identity(1).Fingerprint,1,new string('A',64))
        })));
        Assert.Equal(TastingEncodeStatus.Invalid,TastingSaveStateCodec.TryEncode(dangling,out _));

        int writes=0;
        var controller=new TastingPersistenceController(2);
        var status=controller.LoadHost(()=>valid.Replace("\"Version\":1","\"Version\":99"),
            _=>writes++,out var diagnostic);
        Assert.Equal(TastingLoadStatus.Invalid,status);
        Assert.False(controller.IsWritable);
        Assert.Contains("preserved",diagnostic,StringComparison.OrdinalIgnoreCase);
        var result=Record(controller,"1001",1,Identity(2),MakeKnowledge(2));
        Assert.Equal(TastingOutcomeStatus.PersistenceUnavailable,result.Status);
        controller.OnSaving();
        controller.OnUpdateTicked();
        Assert.Equal(0,writes);
        Assert.Empty(controller.State!.Players);

        var readFailure=new TastingPersistenceController(2);
        Assert.Equal(TastingLoadStatus.ReadFailed,
            readFailure.LoadHost(()=>throw new InvalidOperationException("read failed"),_=>writes++,out _));
        Assert.False(readFailure.IsWritable);
        Assert.Equal(TastingOutcomeStatus.PersistenceUnavailable,
            Record(readFailure,"1001",1,Identity(1),knowledge).Status);
        readFailure.OnSaving();
        Assert.Equal(0,writes);
    }

    [Fact]
    public void PersistenceRetryIsBoundedAndRuntimeRecordIsDistinctFromDiskPersistence()
    {
        int attempts=0;
        bool fail=true;
        string? stored=null;
        var controller=new TastingPersistenceController(3);
        Assert.Equal(TastingLoadStatus.Fresh,
            controller.LoadHost(()=>null,encoded=>
            {
                attempts++;
                if(fail)throw new IOException("disk unavailable");
                stored=encoded;
            },out _));
        var knowledge=MakeKnowledge(1);
        var result=Record(controller,"1001",1,Identity(1),knowledge);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,result.Status);
        Assert.Single(controller.State!.Players.Single().Records);
        Assert.Equal(0,attempts);
        Assert.Equal(0,controller.SuccessfulWrites);
        Assert.True(controller.Dirty);

        controller.OnUpdateTicked();
        Assert.Equal(1,attempts);
        Assert.True(controller.Dirty);
        Assert.Equal(1,controller.PersistenceFailureCount);
        Assert.Equal(0,controller.SuccessfulWrites);
        Assert.Null(stored);
        Assert.Single(controller.State.Players.Single().Records);

        controller.OnUpdateTicked();
        controller.OnUpdateTicked();
        Assert.Equal(1,attempts);
        fail=false;
        controller.OnUpdateTicked();
        Assert.Equal(2,attempts);
        Assert.False(controller.Dirty);
        Assert.Equal(1,controller.SuccessfulWrites);
        Assert.NotNull(stored);
        Assert.Single(Decode(stored!).Players.Single().Records);

        controller.OnSaving();
        Assert.Equal(2,attempts);
    }

    [Fact]
    public void SaveSwitchClearsStateAndDifferentSavesAreIsolated()
    {
        var writesA=new List<string>();
        var controller=new TastingPersistenceController();
        controller.LoadHost(()=>null,encoded=>writesA.Add(encoded),out _);
        var knowledge=MakeKnowledge(1);
        var identity=Identity(1);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,
            Record(controller,"1001",1,identity,knowledge).Status);
        controller.OnSaving();
        string rawA=Assert.Single(writesA);
        Assert.Single(Decode(rawA).Players);

        controller.Close();
        Assert.Null(controller.State);
        Assert.Equal(TastingSessionRole.None,controller.Role);
        Assert.False(controller.IsLoaded);
        Assert.False(controller.Dirty);

        var writesB=new List<string>();
        controller.LoadHost(()=>null,encoded=>writesB.Add(encoded),out _);
        Assert.Empty(controller.State!.Players);
        Assert.Empty(controller.State.SharedKnowledge);
        var inB=Record(controller,"1001",2,identity,knowledge);
        Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,inB.Status);
        controller.OnSaving();
        string rawB=Assert.Single(writesB);
        Assert.NotEqual(rawA,rawB);
        Assert.Single(Decode(rawB).Players);

        controller.Close();
        controller.LoadHost(()=>rawA,encoded=>writesA.Add(encoded),out _);
        Assert.Equal(TastingOutcomeStatus.Duplicate,
            Record(controller,"1001",2,identity,knowledge).Status);
        Assert.Equal(1,controller.State!.Players.Single().Records.Count);
    }

    [Fact]
    public void GuestAndUnconfirmedAuthorityNeverWriteAuthoritativeRecords()
    {
        var writes=new List<string>();
        var guest=new TastingPersistenceController();
        guest.LoadGuest();
        Assert.Equal(TastingSessionRole.Guest,guest.Role);
        Assert.False(guest.IsWritable);
        Assert.Null(guest.State);
        Assert.Equal(TastingOutcomeStatus.PersistenceUnavailable,
            Record(guest,"1001",1,Identity(1),MakeKnowledge(1)).Status);
        guest.OnSaving();
        Assert.Empty(writes);

        Assert.True(TastingAuthority.CanWriteHostRecord(true,true,true,HostMultiplayerRole.SinglePlayer));
        Assert.True(TastingAuthority.CanWriteHostRecord(true,true,true,HostMultiplayerRole.Host));
        Assert.False(TastingAuthority.CanWriteHostRecord(false,true,true,HostMultiplayerRole.Host));
        Assert.False(TastingAuthority.CanWriteHostRecord(true,false,true,HostMultiplayerRole.Host));
        Assert.False(TastingAuthority.CanWriteHostRecord(true,true,false,HostMultiplayerRole.Host));
        Assert.False(TastingAuthority.CanWriteHostRecord(true,true,true,HostMultiplayerRole.Guest));
        Assert.False(TastingAuthority.CanWriteHostRecord(true,true,true,HostMultiplayerRole.Unknown));
    }

    [Fact]
    public void InvalidInputsAndConfigAreNormalizedSafely()
    {
        var controller=B72TestSupport.LoadedHostController(out _);
        var knowledge=MakeKnowledge(1);
        Assert.Equal(TastingOutcomeStatus.Invalid,
            Record(controller,"not-a-player",1,Identity(1),knowledge).Status);
        Assert.Equal(TastingOutcomeStatus.Invalid,
            Record(controller,"-0",1,Identity(1),knowledge).Status);
        Assert.Equal(TastingOutcomeStatus.Invalid,
            Record(controller,"1001",-1,Identity(1),knowledge).Status);
        Assert.Equal(TastingOutcomeStatus.UntrustedInput,
            Record(controller,"1001",1,null!,knowledge).Status);
        Assert.Equal(TastingOutcomeStatus.UntrustedInput,
            Record(controller,"1001",1,new TastingStackIdentity(99,Identity(1).Fingerprint),knowledge).Status);
        Assert.Equal(TastingOutcomeStatus.UntrustedInput,
            Record(controller,"1001",1,Identity(1),null!).Status);
        var tamperedKnowledge=knowledge with {Conclusion=(TastingConclusion)(((int)knowledge.Conclusion+1)%6)};
        Assert.Equal(TastingOutcomeStatus.UntrustedInput,
            Record(controller,"1001",1,Identity(1),tamperedKnowledge).Status);
        Assert.Empty(controller.State!.Players);
        Assert.Empty(controller.State.SharedKnowledge);
        Assert.False(controller.Dirty);

        var config=new BaseConfig();
        Assert.True(config.ShowTastingFeedback);
        Assert.Equal(TastingContract.DefaultMaxRecordsPerPlayer,config.MaxTastingRecordsPerPlayer);
        config.MaxTastingRecordsPerPlayer=0;
        config.ShowTastingFeedback=false;
        config.Normalize();
        Assert.Equal(TastingContract.DefaultMaxRecordsPerPlayer,config.MaxTastingRecordsPerPlayer);
        Assert.False(config.ShowTastingFeedback);
        config.MaxTastingRecordsPerPlayer=int.MaxValue;
        config.Normalize();
        Assert.Equal(TastingContract.HardMaxRecordsPerPlayer,config.MaxTastingRecordsPerPlayer);
        config.MaxTastingRecordsPerPlayer=64;
        config.Normalize();
        Assert.Equal(64,config.MaxTastingRecordsPerPlayer);
        var keyedProperties=typeof(BaseConfig).GetProperties(BindingFlags.Public|BindingFlags.Instance)
            .Where(property=>property.Name.Contains("Tasting",StringComparison.Ordinal)&&
                property.Name.Contains("Key",StringComparison.Ordinal)).ToArray();
        Assert.Empty(keyedProperties);
    }
}
