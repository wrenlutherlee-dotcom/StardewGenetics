namespace StardewGenetics.Core.Diagnostics;

public enum GeneticsLogLevel { Trace, Debug, Info, Warn, Error, Alert }
public interface IGeneticsLogger
{
    bool IsEnabled(GeneticsLogLevel level);
    void Log(GeneticsLogLevel level,string message,Exception? exception=null);
}
public sealed class NullGeneticsLogger:IGeneticsLogger
{
    public static NullGeneticsLogger Instance {get;}=new();
    private NullGeneticsLogger(){}
    public bool IsEnabled(GeneticsLogLevel level)=>false;
    public void Log(GeneticsLogLevel level,string message,Exception? exception=null){}
}
internal static class GeneticsLogging
{
    // 诊断输出不能改变遗传运算或提交结果。
    internal static void Write(this IGeneticsLogger logger,GeneticsLogLevel level,string message)
    {
        try{if(logger.IsEnabled(level)) logger.Log(level,message);}
        catch(Exception){ }
    }
}
