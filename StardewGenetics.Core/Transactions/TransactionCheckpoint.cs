using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Core.Transactions;

public sealed record TransactionCheckpoint(int Version,CoreSaveSnapshot State,IReadOnlyList<TransactionReceipt> Receipts);

/// <summary>统一快照与回执的持久化格式。宿主负责原子写入及完整状态验证。</summary>
public static class TransactionCheckpointCodec
{
    private static readonly ConditionalWeakTable<TransactionCheckpoint,string> EncodedCheckpoints=new();
    private static readonly ConditionalWeakTable<TransactionReceipt,string> EncodedReceipts=new();

    public static string Encode(TransactionCheckpoint checkpoint)
    {
        if(!Valid(checkpoint))throw new ArgumentException("Invalid checkpoint.");
        if(!PerformanceDiagnostics.Enabled)return JsonSerializer.Serialize(checkpoint);
        long started=PerformanceDiagnostics.Start();
        try{return JsonSerializer.Serialize(checkpoint);}
        finally
        {
            PerformanceDiagnostics.Increment("checkpoint.encode");
            PerformanceDiagnostics.Stop("checkpoint.encode.ms",started);
        }
    }
    /// <summary>
    /// 按检查点对象实例复用编码结果。调用方必须保证检查点、权威快照与回执在缓存期间不再被修改；
    /// 适用于会话内不可变内存值对象，磁盘恢复或外部反序列化结果仍应使用逐次编码。
    /// </summary>
    public static string EncodeCached(TransactionCheckpoint checkpoint)
    {
        if(!Valid(checkpoint))throw new ArgumentException("Invalid checkpoint.");
        return EncodedCheckpoints.GetValue(checkpoint,EncodeCachedCore);
    }
    private static string EncodeCachedCore(TransactionCheckpoint checkpoint)
    {
        bool perf=PerformanceDiagnostics.Enabled;
        long started=perf?PerformanceDiagnostics.Start():0;
        try
        {
            var builder=new StringBuilder(256);
            builder.Append("{\"Version\":");
            builder.Append(checkpoint.Version.ToString(CultureInfo.InvariantCulture));
            builder.Append(",\"State\":");
            builder.Append(CoreSaveCodec.EncodeCached(checkpoint.State));
            builder.Append(",\"Receipts\":[");
            for(int i=0;i<checkpoint.Receipts.Count;i++)
            {
                if(i>0)builder.Append(',');
                builder.Append(EncodedReceipts.GetValue(checkpoint.Receipts[i],
                    static receipt=>JsonSerializer.Serialize(receipt)));
            }
            builder.Append("]}");
            return builder.ToString();
        }
        finally
        {
            if(perf)
            {
                PerformanceDiagnostics.Increment("checkpoint.encode");
                PerformanceDiagnostics.Stop("checkpoint.encode.ms",started);
            }
        }
    }
    public static bool TryDecode(string json,out TransactionCheckpoint? checkpoint)
    {
        checkpoint=null;
        bool perf=PerformanceDiagnostics.Enabled;
        long started=perf?PerformanceDiagnostics.Start():0;
        try
        {
            var value=JsonSerializer.Deserialize<TransactionCheckpoint>(json);
            if(!Valid(value))return false;
            checkpoint=value;return true;
        }
        catch(JsonException){return false;}
        catch(ArgumentException){return false;}
        catch(NotSupportedException){return false;}
        finally
        {
            if(perf)
            {
                PerformanceDiagnostics.Increment("checkpoint.decode");
                PerformanceDiagnostics.Stop("checkpoint.decode.ms",started);
            }
        }
    }
    internal static bool Valid(TransactionCheckpoint? value)
    {
        if(value==null||value.Version!=1||!CoreSaveCodec.Valid(value.State)||value.Receipts==null)
            return false;
        var ids=new HashSet<string>(StringComparer.Ordinal);
        var revisions=new HashSet<long>();
        foreach(var receipt in value.Receipts)
        {
            if(receipt==null||string.IsNullOrWhiteSpace(receipt.Id)||string.IsNullOrWhiteSpace(receipt.Fingerprint)||
                receipt.Revision<=0||receipt.Revision>value.State.Revision||!ids.Add(receipt.Id)||
                !revisions.Add(receipt.Revision)||receipt.Events==null)return false;
            for(int i=0;i<receipt.Events.Count;i++)
            {
                var e=receipt.Events[i];
                if(e==null||e.TransactionId!=receipt.Id||e.Index!=i||e.Revision!=receipt.Revision||
                    string.IsNullOrWhiteSpace(e.Type)||string.IsNullOrWhiteSpace(e.SubjectId)||e.Payload==null)return false;
            }
        }
        return true;
    }
}
