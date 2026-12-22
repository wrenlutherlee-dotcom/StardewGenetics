using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace StardewGenetics.Core.Diagnostics;

/// <summary>
/// 默认关闭的聚合性能诊断：只累计调用次数与 Stopwatch 耗时，不记录逐帧、逐作物或逐事件日志，
/// 也不参与任何业务判断。设置环境变量 STARDENGENETICS_PERF_DIAGNOSTICS=1 后启用；
/// 由宿主在每日/保存等低频边界读取快照并写一条聚合日志。
/// </summary>
internal static class PerformanceDiagnostics
{
    private sealed class Counter
    {
        internal long Count;
        internal long Ticks;
    }

    private static readonly object gate=new();
    private static readonly Dictionary<string,Counter> counters=new(StringComparer.Ordinal);
    private static bool enabled=string.Equals(
        Environment.GetEnvironmentVariable("STARDENGENETICS_PERF_DIAGNOSTICS"),"1",StringComparison.Ordinal);

    internal static bool Enabled=>enabled;

    /// <summary>仅供诊断测试切换采集开关；关闭时清空累计值。</summary>
    internal static void SetEnabled(bool value)
    {
        lock(gate)
        {
            enabled=value;
            if(!value)counters.Clear();
        }
    }

    internal static long Start()=>enabled?Stopwatch.GetTimestamp():0;

    internal static void Increment(string name,long value=1)
    {
        if(!enabled||value==0)return;
        lock(gate)
        {
            if(!counters.TryGetValue(name,out var counter))counters[name]=counter=new();
            counter.Count+=value;
        }
    }

    /// <summary>完成一次计时：Count 增加一次，Ticks 累加自 startedAt 起的 Stopwatch ticks。</summary>
    internal static void Stop(string name,long startedAt)
    {
        if(!enabled)return;
        long elapsed=Stopwatch.GetTimestamp()-startedAt;
        lock(gate)
        {
            if(!counters.TryGetValue(name,out var counter))counters[name]=counter=new();
            counter.Count++;
            counter.Ticks+=elapsed;
        }
    }

    internal static string Snapshot(bool reset=false)
    {
        lock(gate)
        {
            if(counters.Count==0)return "genetics-perf: no samples";
            double frequency=Stopwatch.Frequency;
            var text=new StringBuilder("genetics-perf:");
            foreach(var pair in counters.OrderBy(pair=>pair.Key,StringComparer.Ordinal))
            {
                var counter=pair.Value;
                double milliseconds=counter.Ticks*1000.0/frequency;
                text.Append(' ').Append(pair.Key).Append("=n:").Append(counter.Count);
                if(counter.Ticks>0)
                    text.Append(CultureInfo.InvariantCulture,
                        $",ms:{milliseconds:0.###},avg-us:{(counter.Count==0?0:milliseconds*1000.0/counter.Count):0.##}");
                text.Append(';');
            }
            if(reset)counters.Clear();
            return text.ToString();
        }
    }

    internal static void Reset()
    {
        lock(gate)counters.Clear();
    }
}
