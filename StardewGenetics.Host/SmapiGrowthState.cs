using StardewValley;
using StardewGenetics.Core.Integration;
namespace StardewGenetics.Host;

/// <summary>仅供宿主确认身份及初始生长时机后调用；异常须停止写入并对账。</summary>
internal static class SmapiGrowthState
{
    internal const string Key="StardewGenetics.Host/growth";
    internal static bool TryApply(Crop crop,string saveId,string materialId,double multiplier)
    {
        var observed=SmapiGrowthBaseline.Capture(crop);
        if(observed==null)return false;
        if(!crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var binding)||
            binding!=MaterialBindingCodec.Encode(new(1,saveId,materialId)))return false;
        GrowthBaselineState? state;
        if(crop.modData.TryGetValue(Key,out var raw))
            state=GrowthBaselineStateCodec.Decode(raw,saveId,materialId);
        else
            // 首次调用必须在原版非遗传速度计算结束后进行。
            state=new(1,saveId,materialId,observed,observed);
        if(state==null)return false;
        var next=GrowthBaselineStateCodec.Prepare(state,observed,multiplier);
        if(next==null)return false;
        var encoded=GrowthBaselineStateCodec.Encode(next);
        try
        {
            for(int i=0;i<observed.Count;i++)
                if(observed[i]!=next.LastApplied[i])crop.phaseDays[i]=next.LastApplied[i];
            if(!crop.phaseDays.Take(observed.Count).SequenceEqual(next.LastApplied))
                throw new InvalidOperationException("Growth phase verification failed.");
            crop.modData[Key]=encoded;
            return true;
        }
        catch(Exception error)
        {
            try
            {
                for(int i=0;i<observed.Count;i++)crop.phaseDays[i]=observed[i];
                if(raw!=null)crop.modData[Key]=raw;else crop.modData.Remove(Key);
            }
            catch(Exception rollback){throw new AggregateException("Growth reconciliation required.",error,rollback);}
            throw new InvalidOperationException("Growth reconciliation required.",error);
        }
    }
}
