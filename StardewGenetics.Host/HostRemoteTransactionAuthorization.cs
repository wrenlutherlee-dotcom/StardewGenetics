using System.Globalization;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>Host 授权的槽位期望：材料绑定、数量与物理指纹。空槽为 null 绑定、数量 0、无指纹。</summary>
internal sealed record RemoteSlotExpectation(int Index,string? Binding,int Quantity,string? Fingerprint)
{
    internal const int MaxStack=999;
    internal const int MaxBindingBytes=512;

    /// <summary>校验槽位结构；requireFingerprint 要求非空槽带物理指纹，allowUnbound 允许未绑定物品占据槽位。</summary>
    internal bool Valid(bool requireFingerprint,bool allowUnbound)
    {
        if(Index<0||Index>=RemoteInventoryView.MaxSlots||Quantity<0||Quantity>MaxStack)return false;
        if(Quantity==0)return Binding==null&&Fingerprint==null;
        if(Binding!=null&&(Binding.Length>MaxBindingBytes||
            !MaterialBindingCodec.TryDecode(Binding,out _)))return false;
        if(Binding==null&&!allowUnbound)return false;
        if(requireFingerprint&&Fingerprint==null)return false;
        return Fingerprint==null||IsFingerprint(Fingerprint);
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
            // 授权槽位只表达已绑定材料或真正空槽；操作后指纹由执行产生，Host 通过独立观察核验。
            if(!slot.Valid(requireFingerprint,allowUnbound:false)||!requireFingerprint&&slot.Fingerprint!=null)
                return false;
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

/// <summary>
/// 所属客机的受控执行证据：仅报告实际读写到的槽位状态（Observed 为执行前、Result 为执行后），
/// 不自行判定遗传结果或事务终态；Host 必须独立观察验证后才裁决。
/// </summary>
internal sealed record RemoteExecutionEvidence(string TransactionId,string Operation,long Actor,bool Applied,
    IReadOnlyList<RemoteSlotExpectation> Observed,IReadOnlyList<RemoteSlotExpectation>? Result)
{
    internal bool Valid()
    {
        if(!HostInventoryAuthorization.ValidText(TransactionId,128)||
            !HostInventoryAuthorization.ValidText(Operation,64)||Actor<=0)return false;
        if(!Expectations(Observed,requireFingerprint:true,allowUnbound:true))return false;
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
