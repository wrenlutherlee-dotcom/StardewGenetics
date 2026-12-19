using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using StardewGenetics.Host;
using Xunit.Abstractions;

namespace StardewGenetics.Base.Tests;

/// <summary>
/// B7.2-R1 品鉴持久化容量与性能压力测试：
/// 覆盖小规模、4096、16384、32768 合法上限、多玩家共享知识、重复查询、容量拒绝与序列化读回；
/// 每次实测记录耗时与当前线程分配字节数，并以宽松阈值防止历史全量复制/排序/序列化回退。
/// </summary>
public sealed class B72R1TastingPersistencePerformanceTests
{
    private readonly ITestOutputHelper output;

    public B72R1TastingPersistencePerformanceTests(ITestOutputHelper output)=>this.output=output;

    private static TastingKnowledge MakeKnowledge(int seed)
    {
        var observations=new List<SensoryObservation>
        {
            new("Example.perf.effect_"+seed.ToString("D4"),(SensoryBand)(seed%5)),
            new("Example.perf.other_"+(seed%17).ToString("D3"),(SensoryBand)((seed+2)%5))
        };
        observations.Sort((left,right)=>StringComparer.Ordinal.Compare(left.EffectId,right.EffectId));
        var conclusion=(TastingConclusion)(seed%6);
        string id=TastingKnowledgeFingerprint.Compute(observations,conclusion);
        return new TastingKnowledge(id,Array.AsReadOnly(observations.ToArray()),conclusion);
    }

    private static TastingStackIdentity Identity(int seed)=>
        new(TastingContract.StackFingerprintVersion,((ulong)seed).ToString("X64"));

    private static (double Milliseconds,long AllocatedBytes) Measure(Action action)
    {
        long allocatedBefore=GC.GetAllocatedBytesForCurrentThread();
        long started=Stopwatch.GetTimestamp();
        action();
        long finished=Stopwatch.GetTimestamp();
        long allocatedAfter=GC.GetAllocatedBytesForCurrentThread();
        return ((finished-started)*1000.0/Stopwatch.Frequency,allocatedAfter-allocatedBefore);
    }

    private static T Measure<T>(Func<T> action,out double milliseconds,out long allocatedBytes)
    {
        long allocatedBefore=GC.GetAllocatedBytesForCurrentThread();
        long started=Stopwatch.GetTimestamp();
        T result=action();
        long finished=Stopwatch.GetTimestamp();
        long allocatedAfter=GC.GetAllocatedBytesForCurrentThread();
        milliseconds=(finished-started)*1000.0/Stopwatch.Frequency;
        allocatedBytes=allocatedAfter-allocatedBefore;
        return result;
    }

    private static double Median(params double[] values)
    {
        var ordered=values.OrderBy(value=>value).ToArray();
        return ordered[ordered.Length/2];
    }

    private static TastingPersistenceController FillController(string playerId,int count,int startIdentity,
        TastingKnowledge knowledge,int maxRecords)
    {
        var controller=B72TestSupport.LoadedHostController(out _);
        for(int index=0;index<count;index++)
        {
            var result=controller.TryRecord(playerId,index%100000,maxRecords,
                Identity(startIdentity+index),knowledge);
            if(result.Status!=TastingOutcomeStatus.RecordedFirstTime)
                throw new InvalidOperationException($"Unexpected fill status {result.Status} at {index}.");
        }
        return controller;
    }

    private void WriteEnvironment(string scenario)
    {
        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[{scenario}] runtime={RuntimeInformation.FrameworkDescription}; os={RuntimeInformation.OSDescription}; arch={RuntimeInformation.ProcessArchitecture}; cores={Environment.ProcessorCount}; stopwatchHz={Stopwatch.Frequency}"));
    }

    [Fact]
    public void SmallBaselineDistinguishesInsertDuplicateSaveAndLoadCosts()
    {
        WriteEnvironment("small-64");
        var knowledge=MakeKnowledge(1);
        var controller=FillController("1001",63,1,knowledge,16384);

        int inserted=0;
        var insert=Measure(()=>
        {
            var result=controller.TryRecord("1001",63,16384,Identity(64),knowledge);
            if(result.Status==TastingOutcomeStatus.RecordedFirstTime)inserted++;
        });
        Assert.Equal(1,inserted);
        Assert.Equal(64,controller.State!.Players.Single().RecordCount);

        TastingOutcomeStatus duplicateStatus=TastingOutcomeStatus.RecordedFirstTime;
        var duplicate=Measure(()=>
        {
            duplicateStatus=controller.TryRecord("1001",99,16384,Identity(1),knowledge).Status;
        });
        Assert.Equal(TastingOutcomeStatus.Duplicate,duplicateStatus);

        string? encoded=null;
        var save=Measure(()=>
        {
            Assert.Equal(TastingEncodeStatus.Ok,TastingSaveStateCodec.TryEncode(controller.State,out encoded));
        });
        Assert.NotNull(encoded);
        TastingSaveState? decoded=null;
        var load=Measure(()=>
        {
            Assert.True(TastingSaveStateCodec.TryDecode(encoded,out decoded));
        });
        Assert.NotNull(decoded);
        Assert.Equal(64,decoded!.Players.Single().RecordCount);
        Assert.Equal(encoded,TastingSaveStateCodec.Encode(decoded));

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[small-64] insert(64th) {insert.Milliseconds:F3} ms / {insert.AllocatedBytes} B; duplicate {duplicate.Milliseconds:F3} ms / {duplicate.AllocatedBytes} B; save(64) {save.Milliseconds:F3} ms / {save.AllocatedBytes} B; load(64) {load.Milliseconds:F3} ms / {load.AllocatedBytes} B; json={encoded!.Length} chars"));
        Assert.True(insert.AllocatedBytes<128*1024);
        Assert.True(duplicate.AllocatedBytes<64*1024);
    }

    [Fact]
    public void Capacity4096RecordsRoundTripsWithSmallPerInsertCost()
    {
        WriteEnvironment("records-4096");
        var knowledge=MakeKnowledge(2);
        var controller=B72TestSupport.LoadedHostController(out _);
        int recorded=0;
        var fill=Measure(()=>
        {
            for(int index=0;index<4096;index++)
            {
                if(controller.TryRecord("1001",index%100000,16384,Identity(index+1),knowledge).Status==
                    TastingOutcomeStatus.RecordedFirstTime)
                    recorded++;
            }
        });
        Assert.Equal(4096,recorded);
        Assert.Equal(4096,controller.State!.Players.Single().RecordCount);

        int tailInserted=0;
        var tail=Measure(()=>
        {
            var result=controller.TryRecord("1001",4096,16384,Identity(4097),knowledge);
            if(result.Status==TastingOutcomeStatus.RecordedFirstTime)tailInserted++;
        });
        Assert.Equal(1,tailInserted);
        Assert.Equal(4097,controller.State.Players.Single().RecordCount);

        TastingOutcomeStatus duplicateStatus=TastingOutcomeStatus.RecordedFirstTime;
        var duplicate=Measure(()=>
        {
            duplicateStatus=controller.TryRecord("1001",1,16384,Identity(2048),knowledge).Status;
        });
        Assert.Equal(TastingOutcomeStatus.Duplicate,duplicateStatus);

        string? encoded=null;
        var save=Measure(()=>Assert.Equal(TastingEncodeStatus.Ok,
            TastingSaveStateCodec.TryEncode(controller.State,out encoded)));
        Assert.NotNull(encoded);
        TastingSaveState? decoded=null;
        var load=Measure(()=>Assert.True(TastingSaveStateCodec.TryDecode(encoded,out decoded)));
        Assert.NotNull(decoded);
        Assert.Equal(4097,decoded!.Players.Single().RecordCount);
        Assert.Equal(encoded,TastingSaveStateCodec.Encode(decoded));
        long encodedLength=encoded!.Length;

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[records-4096] fill(4096) {fill.Milliseconds:F2} ms / {fill.AllocatedBytes} B; insert(4097th) {tail.Milliseconds:F3} ms / {tail.AllocatedBytes} B; duplicate {duplicate.Milliseconds:F3} ms / {duplicate.AllocatedBytes} B; save(4097) {save.Milliseconds:F2} ms / {save.AllocatedBytes} B; load(4097) {load.Milliseconds:F2} ms / {load.AllocatedBytes} B; json={encodedLength} chars"));
        Assert.True(tail.AllocatedBytes<128*1024);
        Assert.True(duplicate.AllocatedBytes<64*1024);
        Assert.True(tail.Milliseconds<1000);
    }

    [Fact]
    public void DefaultCapacity16384InsertsRejectsAndRoundTrips()
    {
        WriteEnvironment("records-16384-default");
        var knowledge=MakeKnowledge(3);
        var controller=FillController("1001",TastingContract.DefaultMaxRecordsPerPlayer-1,1,
            knowledge,TastingContract.DefaultMaxRecordsPerPlayer);
        int inserted=0;
        var tail=Measure(()=>
        {
            var result=controller.TryRecord("1001",16383,TastingContract.DefaultMaxRecordsPerPlayer,
                Identity(TastingContract.DefaultMaxRecordsPerPlayer),knowledge);
            if(result.Status==TastingOutcomeStatus.RecordedFirstTime)inserted++;
        });
        Assert.Equal(1,inserted);
        Assert.Equal(TastingContract.DefaultMaxRecordsPerPlayer,
            controller.State!.Players.Single().RecordCount);

        TastingOutcomeStatus duplicateStatus=TastingOutcomeStatus.RecordedFirstTime;
        var duplicate=Measure(()=>
        {
            duplicateStatus=controller.TryRecord("1001",0,TastingContract.DefaultMaxRecordsPerPlayer,
                Identity(8080),knowledge).Status;
        });
        Assert.Equal(TastingOutcomeStatus.Duplicate,duplicateStatus);

        TastingOutcomeStatus capacityStatus=TastingOutcomeStatus.RecordedFirstTime;
        var rejected=Measure(()=>
        {
            capacityStatus=controller.TryRecord("1001",16384,TastingContract.DefaultMaxRecordsPerPlayer,
                Identity(999999),knowledge).Status;
        });
        Assert.Equal(TastingOutcomeStatus.CapacityExceeded,capacityStatus);
        Assert.Equal(TastingContract.DefaultMaxRecordsPerPlayer,
            controller.State.Players.Single().RecordCount);
        Assert.Single(controller.State.SharedKnowledge);

        string? encoded=null;
        var save=Measure(()=>Assert.Equal(TastingEncodeStatus.Ok,
            TastingSaveStateCodec.TryEncode(controller.State,out encoded)));
        Assert.NotNull(encoded);
        TastingSaveState? decoded=null;
        var load=Measure(()=>Assert.True(TastingSaveStateCodec.TryDecode(encoded,out decoded)));
        Assert.NotNull(decoded);
        Assert.Equal(TastingContract.DefaultMaxRecordsPerPlayer,
            decoded!.Players.Single().RecordCount);
        Assert.Equal(encoded,TastingSaveStateCodec.Encode(decoded));
        long encodedLength=encoded!.Length;

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[records-16384-default] insert(16384th) {tail.Milliseconds:F3} ms / {tail.AllocatedBytes} B; duplicate {duplicate.Milliseconds:F3} ms / {duplicate.AllocatedBytes} B; capacity-reject {rejected.Milliseconds:F3} ms / {rejected.AllocatedBytes} B; save(16384) {save.Milliseconds:F2} ms / {save.AllocatedBytes} B; load(16384) {load.Milliseconds:F2} ms / {load.AllocatedBytes} B; json={encodedLength} chars"));
        Assert.True(tail.AllocatedBytes<2*1024*1024);
        Assert.True(duplicate.AllocatedBytes<64*1024);
        Assert.True(rejected.AllocatedBytes<64*1024);
        Assert.True(encodedLength<=TastingContract.MaximumJsonLength);
        Assert.True(encodedLength<=TastingContract.MaximumPlayerRecordsJsonLength);
    }

    [Fact]
    public void HardCapacity32768BoundaryAndSerializationRoundTrip()
    {
        WriteEnvironment("records-32768-hard-limit");
        var knowledge=MakeKnowledge(4);
        var controller=FillController("1001",TastingContract.HardMaxRecordsPerPlayer-1,1,
            knowledge,TastingContract.HardMaxRecordsPerPlayer);
        int inserted=0;
        var tail=Measure(()=>
        {
            var result=controller.TryRecord("1001",32767,TastingContract.HardMaxRecordsPerPlayer,
                Identity(TastingContract.HardMaxRecordsPerPlayer),knowledge);
            if(result.Status==TastingOutcomeStatus.RecordedFirstTime)inserted++;
        });
        Assert.Equal(1,inserted);
        Assert.Equal(TastingContract.HardMaxRecordsPerPlayer,
            controller.State!.Players.Single().RecordCount);

        string beforeReject=TastingSaveStateCodec.Encode(controller.State);
        TastingOutcomeStatus overflowStatus=TastingOutcomeStatus.RecordedFirstTime;
        var overflow=Measure(()=>
        {
            overflowStatus=controller.TryRecord("1001",32768,TastingContract.HardMaxRecordsPerPlayer,
                Identity(TastingContract.HardMaxRecordsPerPlayer+1),knowledge).Status;
        });
        Assert.Equal(TastingOutcomeStatus.CapacityExceeded,overflowStatus);
        Assert.Equal(TastingContract.HardMaxRecordsPerPlayer,
            controller.State.Players.Single().RecordCount);
        Assert.Equal(beforeReject,TastingSaveStateCodec.Encode(controller.State));

        // 32,768 是硬上限；即使配置更大也必须安全拒绝而不是删除或覆盖历史。
        Assert.Equal(TastingOutcomeStatus.CapacityExceeded,
            controller.TryRecord("1001",32769,int.MaxValue,
                Identity(TastingContract.HardMaxRecordsPerPlayer+2),knowledge).Status);

        string? encoded=null;
        var save=Measure(()=>Assert.Equal(TastingEncodeStatus.Ok,
            TastingSaveStateCodec.TryEncode(controller.State,out encoded)));
        Assert.NotNull(encoded);
        TastingSaveState? decoded=null;
        var load=Measure(()=>Assert.True(TastingSaveStateCodec.TryDecode(encoded,out decoded)));
        Assert.NotNull(decoded);
        Assert.Equal(TastingContract.HardMaxRecordsPerPlayer,
            decoded!.Players.Single().RecordCount);
        Assert.Equal(encoded,TastingSaveStateCodec.Encode(decoded));
        long encodedLength=encoded!.Length;

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[records-32768-hard-limit] insert(32768th) {tail.Milliseconds:F3} ms / {tail.AllocatedBytes} B; capacity-reject {overflow.Milliseconds:F3} ms / {overflow.AllocatedBytes} B; save(32768) {save.Milliseconds:F2} ms / {save.AllocatedBytes} B; load(32768) {load.Milliseconds:F2} ms / {load.AllocatedBytes} B; json={encodedLength} chars"));
        Assert.True(tail.AllocatedBytes<2*1024*1024);
        Assert.True(overflow.AllocatedBytes<64*1024);
        Assert.True(encodedLength<=TastingContract.MaximumJsonLength);
        Assert.True(encodedLength<=TastingContract.MaximumPlayerRecordsJsonLength);
    }

    [Fact]
    public void MultiplePlayersShareKnowledgeWithoutFullHistoryCopies()
    {
        WriteEnvironment("multiplayer-shared");
        var knowledgeA=MakeKnowledge(5);
        var knowledgeB=MakeKnowledge(6);
        var controller=B72TestSupport.LoadedHostController(out _);
        int nextIdentity=1;
        int recorded=0;
        var fill=Measure(()=>
        {
            for(int player=0;player<4;player++)
            {
                string playerId=(1001+player).ToString(CultureInfo.InvariantCulture);
                var knowledge=player==2?knowledgeB:knowledgeA;
                for(int index=0;index<1024;index++)
                {
                    var result=controller.TryRecord(playerId,index%100000,16384,
                        Identity(nextIdentity++),knowledge);
                    if(result.Status==TastingOutcomeStatus.RecordedFirstTime)recorded++;
                }
            }
        });
        Assert.Equal(4096,recorded);
        Assert.Equal(4,controller.State!.Players.Count);
        Assert.Equal(1024,controller.State.Players[0].RecordCount);
        Assert.Equal(1024,controller.State.Players[3].RecordCount);
        Assert.Equal(2,controller.State.SharedKnowledge.Count);
        foreach(var player in controller.State.Players)
        {
            Assert.All(player.Records,record=>Assert.Contains(controller.State.SharedKnowledge,
                knowledge=>knowledge.KnowledgeId==record.KnowledgeId));
        }

        TastingOutcomeStatus duplicateStatus=TastingOutcomeStatus.RecordedFirstTime;
        var duplicate=Measure(()=>
        {
            duplicateStatus=controller.TryRecord("1002",0,16384,Identity(1025),knowledgeA).Status;
        });
        Assert.Equal(TastingOutcomeStatus.Duplicate,duplicateStatus);

        string? encoded=null;
        var save=Measure(()=>Assert.Equal(TastingEncodeStatus.Ok,
            TastingSaveStateCodec.TryEncode(controller.State,out encoded)));
        Assert.NotNull(encoded);
        TastingSaveState? decoded=null;
        var load=Measure(()=>Assert.True(TastingSaveStateCodec.TryDecode(encoded,out decoded)));
        Assert.NotNull(decoded);
        Assert.Equal(4,decoded!.Players.Count);
        Assert.Equal(2,decoded.SharedKnowledge.Count);
        Assert.Equal(encoded,TastingSaveStateCodec.Encode(decoded));

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[multiplayer-shared] fill(4x1024) {fill.Milliseconds:F2} ms / {fill.AllocatedBytes} B; cross-player duplicate {duplicate.Milliseconds:F3} ms / {duplicate.AllocatedBytes} B; save(4x1024) {save.Milliseconds:F2} ms / {save.AllocatedBytes} B; load(4x1024) {load.Milliseconds:F2} ms / {load.AllocatedBytes} B; shared={decoded.SharedKnowledge.Count}; json={encoded!.Length} chars"));
        Assert.True(duplicate.AllocatedBytes<64*1024);
    }

    [Fact]
    public void SingleInsertAllocationStaysBoundedIndependentlyOfHistoryLength()
    {
        WriteEnvironment("incremental-allocation");
        var knowledge=MakeKnowledge(7);
        var small=FillController("1001",63,1,knowledge,16384);
        var large=FillController("1001",16383,1,knowledge,32768);
        var tailAllocations=new List<long>();
        var tailMilliseconds=new List<double>();
        for(int index=0;index<8;index++)
        {
            var identity=Identity(20000+index);
            var measurement=Measure(()=>
            {
                Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,
                    large.TryRecord("1001",16384,32768,identity,knowledge).Status);
            });
            tailAllocations.Add(measurement.AllocatedBytes);
            tailMilliseconds.Add(measurement.Milliseconds);
        }
        long largeMedianAllocation=(long)Median(tailAllocations.Select(value=>(double)value).ToArray());
        double largeMedianMilliseconds=Median(tailMilliseconds.ToArray());
        var smallMeasurement=Measure(()=>
        {
            Assert.Equal(TastingOutcomeStatus.RecordedFirstTime,
                small.TryRecord("1001",64,16384,Identity(30001),knowledge).Status);
        });

        output.WriteLine(string.Create(CultureInfo.InvariantCulture,
            $"[incremental-allocation] small-tail insertion {smallMeasurement.Milliseconds:F3} ms / {smallMeasurement.AllocatedBytes} B; large-tail (16384+) insertion median {largeMedianMilliseconds:F3} ms / {largeMedianAllocation} B; samples allocation=[{string.Join(",",tailAllocations)}] ms=[{string.Join(",",tailMilliseconds.Select(value=>value.ToString("F3",CultureInfo.InvariantCulture)))}]"));
        Assert.True(largeMedianAllocation<256*1024,
            $"Expected bounded incremental allocation, got median {largeMedianAllocation} B.");
        Assert.True(largeMedianMilliseconds<1000);
        Assert.Equal(16383+8,large.State!.Players.Single().RecordCount);
    }
}
