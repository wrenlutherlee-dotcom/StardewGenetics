using System.Globalization;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>Host 授权的槽位期望：材料绑定、数量、物理实体指纹与不含遗传身份的物品稳定属性指纹。
/// 空槽为 null 绑定、数量 0、无指纹。</summary>
internal sealed record RemoteSlotExpectation(int Index,string? Binding,int Quantity,string? Fingerprint,
    string? StableFingerprint=null)
{
    internal const int MaxStack=999;
    internal const int MaxBindingBytes=512;

    /// <summary>校验槽位结构；requireFingerprint 要求非空槽带物理指纹，allowUnbound 允许未绑定物品占据槽位。</summary>
    internal bool Valid(bool requireFingerprint,bool allowUnbound)
    {
        if(Index<0||Index>=RemoteInventoryView.MaxSlots||Quantity<0||Quantity>MaxStack)return false;
        if(Quantity==0)return Binding==null&&Fingerprint==null&&StableFingerprint==null;
        if(Binding!=null&&(Binding.Length>MaxBindingBytes||
            !MaterialBindingCodec.TryDecode(Binding,out _)))return false;
        if(Binding==null&&!allowUnbound)return false;
        if(requireFingerprint&&Fingerprint==null)return false;
        if(Fingerprint!=null&&!IsFingerprint(Fingerprint))return false;
        return StableFingerprint==null||IsFingerprint(StableFingerprint);
    }

    internal static bool IsFingerprint(string? value)=>value!=null&&value.Length==64&&value.All(Uri.IsHexDigit);
}

/// <summary>远端库存操作白名单；客机不得自行决定遗传结果或扩大授权操作范围。</summary>
internal static class HostRemoteTransactionOperations
{
    /// <summary>已授权拆分：来源槽减量、目标空槽获得新绑定材料；Core 提交由 Host 裁决。</summary>
    internal const string Split="inventory.split";

    internal static bool Allowed(string? operation)=>operation==Split;
}

/// <summary>
/// Host 对所属客机库存操作的受控授权。包含事务标识、目标玩家、涉及槽位、操作前预期状态、
/// 允许执行的操作及操作后预期状态；遗传规则、材料身份、数量与最终裁决权保留在 Host。
/// 事务标识复用网络请求标识映射（与 GeneticHostProtocol 同方案），不另建与 Core 回执平行的身份系统。
/// </summary>
internal sealed record HostInventoryAuthorization(string TransactionId,string RequestId,string Operation,long Actor,
    IReadOnlyList<RemoteSlotExpectation> Before,IReadOnlyList<RemoteSlotExpectation> After)
{
    /// <summary>由认证玩家与网络请求标识派生 Core 事务标识；重复请求映射同一回执。</summary>
    internal static string TransactionIdOf(long actor,string requestId)
    {
        var peer=actor.ToString(CultureInfo.InvariantCulture);
        return "peer:"+peer.Length.ToString(CultureInfo.InvariantCulture)+":"+peer+":"+requestId;
    }

    internal static bool ValidText(string? value,int max)=>value!=null&&value.Length>=1&&value.Length<=max;

    internal bool Valid()
        =>ValidText(TransactionId,128)&&HostNetworkWire.Token(RequestId)&&
            HostRemoteTransactionOperations.Allowed(Operation)&&Actor>0&&
            Slots(Before,requireFingerprint:true)&&Slots(After,requireFingerprint:false);

    private static bool Slots(IReadOnlyList<RemoteSlotExpectation>? slots,bool requireFingerprint)
    {
        if(slots==null||slots.Count is <1 or >RemoteInventoryView.MaxSlots)return false;
        int last=-1;
        foreach(var slot in slots)
        {
            if(slot==null||slot.Index<=last)return false;
            last=slot.Index;
            // 授权槽位只表达已绑定材料或真正空槽；原位保留实体继承前态指纹，
            // 新拆分材料的指纹由执行产生，Host 通过独立观察核验。
            if(!slot.Valid(requireFingerprint,allowUnbound:false))return false;
        }
        return true;
    }

    internal string? Encode()
    {
        if(!Valid())return null;
        string raw=JsonSerializer.Serialize(this);
        return Encoding.UTF8.GetByteCount(raw)<=RemoteInventoryView.MaxPayloadBytes?raw:null;
    }

    internal static HostInventoryAuthorization? Decode(string raw)
    {
        if(string.IsNullOrEmpty(raw)||Encoding.UTF8.GetByteCount(raw)>RemoteInventoryView.MaxPayloadBytes)return null;
        try
        {
            var value=JsonSerializer.Deserialize<HostInventoryAuthorization>(raw);
            return value!=null&&value.Valid()&&value.Encode()==raw?value:null;
        }
        catch(JsonException){return null;}
        catch(NotSupportedException){return null;}
    }
}

/// <summary>远端槽位期望的前后态一致性规则，供 Host 裁决与客机执行器共用。</summary>
internal static class RemoteSlotExpectationRules
{
    internal static bool SameList(IReadOnlyList<RemoteSlotExpectation>? left,
        IReadOnlyList<RemoteSlotExpectation>? right)
    {
        if(left==null||right==null)return left==null&&right==null;
        if(left.Count!=right.Count)return false;
        for(int i=0;i<left.Count;i++)
        {
            var a=left[i];
            var b=right[i];
            if(a==null||b==null||a.Index!=b.Index||a.Binding!=b.Binding||a.Quantity!=b.Quantity||
                a.Fingerprint!=b.Fingerprint||a.StableFingerprint!=b.StableFingerprint)return false;
        }
        return true;
    }

    /// <summary>验证 Host 独立观察或客机物理结果与授权后态一致；原位实体继承物理指纹，
    /// 新拆分材料只要求非空物理指纹，但必须继承授权来源的稳定属性指纹。</summary>
    internal static bool MatchesAfter(HostInventoryAuthorization authorization,
        IReadOnlyList<RemoteSlotExpectation>? result)
    {
        if(authorization==null||result==null||result.Count!=authorization.After.Count)return false;
        for(int i=0;i<result.Count;i++)
        {
            var expected=authorization.After[i];
            var actual=result[i];
            if(actual==null||actual.Index!=expected.Index||actual.Quantity!=expected.Quantity||
                actual.Binding!=expected.Binding)return false;
            if(actual.Quantity>0&&actual.Fingerprint==null)return false;
            if(actual.Quantity==0&&(actual.Fingerprint!=null||actual.StableFingerprint!=null))return false;
            // 原位实体后态物理指纹必须与授权继承的前态指纹一致；新拆分材料期望无物理指纹，仅要求非空。
            if(actual.Quantity>0&&expected.Fingerprint!=null&&actual.Fingerprint!=expected.Fingerprint)
                return false;
            // 新拆分材料必须满足 Host 由真实来源物品生成的稳定属性约束，拒绝品质、类型或非遗传属性篡改。
            if(actual.Quantity>0&&expected.StableFingerprint!=null&&
                actual.StableFingerprint!=expected.StableFingerprint)return false;
        }
        return true;
    }

    /// <summary>验证物理槽位与授权前态逐项一致，用于证明未执行或撤销已完成。</summary>
    internal static bool MatchesBefore(HostInventoryAuthorization authorization,
        IReadOnlyList<RemoteSlotExpectation>? result)
    {
        if(authorization==null||result==null||result.Count!=authorization.Before.Count)return false;
        for(int i=0;i<result.Count;i++)
        {
            var expected=authorization.Before[i];
            var actual=result[i];
            if(actual==null||actual.Index!=expected.Index||actual.Quantity!=expected.Quantity||
                actual.Binding!=expected.Binding||actual.Fingerprint!=expected.Fingerprint)return false;
            if(expected.StableFingerprint!=null&&actual.StableFingerprint!=expected.StableFingerprint)
                return false;
        }
        return true;
    }
}

/// <summary>客机受控执行器输出：成功、明确未执行或无法证明补偿结果的确定状态。</summary>
internal sealed record RemoteExecutionOutcome(bool Applied,bool Uncertain,
    IReadOnlyList<RemoteSlotExpectation>? Result)
{
    internal static RemoteExecutionOutcome Executed(IReadOnlyList<RemoteSlotExpectation> result)
        =>new(true,false,result);
    internal static RemoteExecutionOutcome NotExecuted()=>new(false,false,null);
    internal static RemoteExecutionOutcome Indeterminate()=>new(false,true,null);

    internal bool Valid()=>Uncertain?!Applied&&Result==null:Applied?Result!=null:Result==null;
}

/// <summary>
/// 所属客机的受控执行证据：仅报告实际读写到的槽位状态（Observed 为执行前、Result 为执行后），
/// 不自行判定遗传结果或事务终态；Host 必须独立观察验证后才裁决。
/// Uncertain 表示本地已知修改无法证明补偿成功，不得虚报为未执行。
/// </summary>
internal sealed record RemoteExecutionEvidence(string TransactionId,string Operation,long Actor,bool Applied,
    IReadOnlyList<RemoteSlotExpectation> Observed,IReadOnlyList<RemoteSlotExpectation>? Result)
{
    /// <summary>客机无法证明本地状态已恢复或完整应用时为真；必须由 Host 隔离而非拒绝。</summary>
    public bool Uncertain {get;init;}

    internal bool Valid()
    {
        if(!HostInventoryAuthorization.ValidText(TransactionId,128)||
            !HostInventoryAuthorization.ValidText(Operation,64)||Actor<=0)return false;
        if(!Expectations(Observed,requireFingerprint:true,allowUnbound:true))return false;
        if(Uncertain)return !Applied&&Result==null;
        if(!Applied)return Result==null;
        return Expectations(Result,requireFingerprint:true,allowUnbound:false);
    }

    private static bool Expectations(IReadOnlyList<RemoteSlotExpectation>? slots,bool requireFingerprint,
        bool allowUnbound)
    {
        if(slots==null||slots.Count is <1 or >RemoteInventoryView.MaxSlots)return false;
        int last=-1;
        foreach(var slot in slots)
        {
            if(slot==null||slot.Index<=last||!slot.Valid(requireFingerprint,allowUnbound))return false;
            last=slot.Index;
        }
        return true;
    }

    internal string? Encode()
    {
        if(!Valid())return null;
        string raw=JsonSerializer.Serialize(this);
        return Encoding.UTF8.GetByteCount(raw)<=RemoteInventoryView.MaxPayloadBytes?raw:null;
    }

    internal static RemoteExecutionEvidence? Decode(string raw)
    {
        if(string.IsNullOrEmpty(raw)||Encoding.UTF8.GetByteCount(raw)>RemoteInventoryView.MaxPayloadBytes)return null;
        try
        {
            var value=JsonSerializer.Deserialize<RemoteExecutionEvidence>(raw);
            return value!=null&&value.Valid()&&value.Encode()==raw?value:null;
        }
        catch(JsonException){return null;}
        catch(NotSupportedException){return null;}
    }
}
