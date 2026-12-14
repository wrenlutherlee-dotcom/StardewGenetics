using StardewModdingAPI;
using StardewGenetics.Core.Diagnostics;

namespace StardewGenetics.Host;

/// <summary>将核心诊断输出转发至 SMAPI 日志。</summary>
internal sealed class SmapiGeneticsLogger : IGeneticsLogger
{
    private readonly IMonitor monitor;
    internal SmapiGeneticsLogger(IMonitor monitor)=>this.monitor=monitor;
    public bool IsEnabled(GeneticsLogLevel level)=>true;
    public void Log(GeneticsLogLevel level,string message,Exception? exception=null)
    {
        var target=level switch {
            GeneticsLogLevel.Trace=>LogLevel.Trace,
            GeneticsLogLevel.Debug=>LogLevel.Debug,
            GeneticsLogLevel.Info=>LogLevel.Info,
            GeneticsLogLevel.Warn=>LogLevel.Warn,
            GeneticsLogLevel.Error=>LogLevel.Error,
            GeneticsLogLevel.Alert=>LogLevel.Alert,
            _=>LogLevel.Trace
        };
        monitor.Log(exception==null?message:$"{message}\n{exception}",target);
    }
}
