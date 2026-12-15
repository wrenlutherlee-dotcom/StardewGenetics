namespace StardewGenetics.Host;

/// <summary>一个已确认属于待回滚事务的实体产物槽。</summary>
internal sealed record HostPartialHarvestOutputRollback(
    Func<bool> Revalidate,Func<bool> Remove);

/// <summary>按逆序移除已验证产物；中途失败时保留日志，下一次读档可幂等续做。</summary>
internal static class HostPartialHarvestOutputRollbackBatch
{
    internal static bool Apply(IReadOnlyList<HostPartialHarvestOutputRollback> outputs)
    {
        if(outputs==null||outputs.Count==0||outputs.Any(output=>
            output==null||output.Revalidate==null||output.Remove==null))return false;
        for(int i=outputs.Count-1;i>=0;i--)
        {
            try
            {
                if(!outputs[i].Revalidate()||!outputs[i].Remove())return false;
            }
            catch{return false;}
        }
        return true;
    }
}
