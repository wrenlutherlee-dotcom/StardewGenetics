using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>远端普通田间生命周期操作白名单；客机只提交意图，不得决定遗传结果或材料身份。</summary>
internal static class HostRemoteFieldOperations
{
    internal const string FounderRegister="field.founder.register";
    internal const string Plant="field.plant";
    internal const string Harvest="field.harvest";
    internal const string Remove="field.remove";
    internal const string GroundPickup="ground.pickup";
    internal const string GroundDestroy="ground.destroy";

    internal static bool Allowed(string? operation)
        =>operation==FounderRegister||operation==Plant||operation==Harvest||
            operation==Remove||operation==GroundPickup||operation==GroundDestroy;

    internal static bool UsesGuestInventory(string? operation)
        =>operation==FounderRegister||operation==Plant||operation==GroundPickup||
            operation==Harvest;
}

/// <summary>
/// 客机远端普通田间操作意图。仅表达行动者槽位/目标位置、预期前态及合法操作类型；
/// 规范化内容为固定字段顺序的 UTF-8 JSON，SHA-256 与原文载荷一致。
/// </summary>
internal sealed record RemoteFieldRequest(
    string Operation,int SourceIndex,string SourceBinding,int SourceQuantity,string SourceFingerprint,
    string Location,int TileX,int TileY,int TargetIndex,string Mode,string ToolId)
{
    internal const int MaxLocation=128;

    internal bool Valid()
    {
        if(!HostRemoteFieldOperations.Allowed(Operation)||SourceBinding==null||
            SourceFingerprint==null||Location==null||Mode==null||ToolId==null||
            SourceIndex< -1||SourceIndex>=RemoteInventoryView.MaxSlots||
            TargetIndex< -1||TargetIndex>=RemoteInventoryView.MaxSlots||
            SourceQuantity<0||SourceQuantity>RemoteSlotExpectation.MaxStack||
            ToolId.Length>128||Mode.Length>64)return false;
        bool fp=SourceFingerprint.Length==0||RemoteSlotExpectation.IsFingerprint(SourceFingerprint);
        if(!fp)return false;
        return Operation switch
        {
            HostRemoteFieldOperations.FounderRegister=>SourceIndex>=0&&SourceBinding==""&&
                SourceQuantity>0&&RemoteSlotExpectation.IsFingerprint(SourceFingerprint)&&
                Location==""&&TileX==-1&&TileY==-1&&TargetIndex==-1&&Mode==""&&ToolId=="",
            HostRemoteFieldOperations.Plant=>SourceIndex>=0&&CanonicalBinding(SourceBinding)&&
                SourceQuantity>0&&RemoteSlotExpectation.IsFingerprint(SourceFingerprint)&&
                ValidLocation(Location)&&TileX>=0&&TileY>=0&&TargetIndex==-1&&Mode==""&&ToolId=="",
            HostRemoteFieldOperations.Harvest=>SourceIndex==-1&&CanonicalBinding(SourceBinding)&&
                SourceQuantity==1&&RemoteSlotExpectation.IsFingerprint(SourceFingerprint)&&
                ValidLocation(Location)&&TileX>=0&&TileY>=0&&TargetIndex==-1&&
                Mode is "grab" or "scythe" or "scythe.forced"&&
                (Mode=="grab"||ToolId.Length>0),
            HostRemoteFieldOperations.Remove=>SourceIndex==-1&&CanonicalBinding(SourceBinding)&&
                SourceQuantity==1&&RemoteSlotExpectation.IsFingerprint(SourceFingerprint)&&
                ValidLocation(Location)&&TileX>=0&&TileY>=0&&TargetIndex==-1&&
                Mode is "death" or "destruction",
            HostRemoteFieldOperations.GroundPickup=>SourceIndex==-1&&CanonicalBinding(SourceBinding)&&
                SourceQuantity>0&&RemoteSlotExpectation.IsFingerprint(SourceFingerprint)&&
                ValidLocation(Location)&&TileX==-1&&TileY==-1&&TargetIndex<RemoteInventoryView.MaxSlots&&
                Mode==""&&ToolId=="",
            HostRemoteFieldOperations.GroundDestroy=>SourceIndex==-1&&CanonicalBinding(SourceBinding)&&
                SourceQuantity>0&&RemoteSlotExpectation.IsFingerprint(SourceFingerprint)&&
                ValidLocation(Location)&&TileX==-1&&TileY==-1&&TargetIndex==-1&&Mode==""&&ToolId=="",
            _=>false
        };
    }

    internal static bool ValidLocation(string? location)
        =>location!=null&&location.Length>=1&&location.Length<=MaxLocation&&
            location.Trim().Length==location.Length;

    internal static bool CanonicalBinding(string? raw)
        =>raw!=null&&raw.Length is >=1 and <=RemoteSlotExpectation.MaxBindingBytes&&
            MaterialBindingCodec.TryDecode(raw,out var binding)&&binding!=null&&
            MaterialBindingCodec.Encode(binding)==raw;

    private byte[] CanonicalBytes()
    {
        if(!Valid())throw new InvalidOperationException("Invalid remote field request.");
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            Operation,SourceIndex,SourceBinding,SourceQuantity,SourceFingerprint,
            Location,TileX,TileY,TargetIndex,Mode,ToolId
        });
    }

    /// <summary>规范化请求内容的 SHA-256 十六进制摘要；任一字段变化都会改变摘要。</summary>
    internal string? ContentHash()
        =>Valid()?Convert.ToHexString(SHA256.HashData(CanonicalBytes())):null;

    internal string? Encode()
    {
        if(!Valid())return null;
        string raw=Encoding.UTF8.GetString(CanonicalBytes());
        return Encoding.UTF8.GetByteCount(raw)<=RemoteInventoryView.MaxPayloadBytes?raw:null;
    }

    internal static RemoteFieldRequest? Decode(string raw)
    {
        if(string.IsNullOrEmpty(raw)||Encoding.UTF8.GetByteCount(raw)>RemoteInventoryView.MaxPayloadBytes)return null;
        try
        {
            var value=JsonSerializer.Deserialize<RemoteFieldRequest>(raw);
            return value!=null&&value.Valid()&&value.Encode()==raw?value:null;
        }
        catch(JsonException){return null;}
        catch(NotSupportedException){return null;}
    }
}

/// <summary>Host 授权客机创建的新遗传物品规格；遗传身份、数量和原版属性均由 Host 决定。</summary>
internal sealed record RemoteFieldCreatedItem(int Index,string QualifiedItemId,int Quantity,int Quality,
    uint? PackedColor,string Binding)
{
    internal bool Valid()
        =>Index>=0&&Index<RemoteInventoryView.MaxSlots&&
            !string.IsNullOrWhiteSpace(QualifiedItemId)&&QualifiedItemId.Length<=128&&
            Quantity>0&&Quantity<=RemoteSlotExpectation.MaxStack&&
            Quality is 0 or 1 or 2 or 4&&RemoteFieldRequest.CanonicalBinding(Binding);
}

/// <summary>不依赖遗传身份绑定的新物品稳定属性指纹；与原生物品指纹算法保持一致。</summary>
internal static class RemoteFieldStableFingerprint
{
    internal static string ComputeItem(string qualifiedItemId,int quality,uint? packedColor)
    {
        if(string.IsNullOrWhiteSpace(qualifiedItemId)||quality is not (0 or 1 or 2 or 4))
            throw new ArgumentException("Invalid item stable fingerprint input.");
        var data=Array.Empty<string[]>();
        var bytes=JsonSerializer.SerializeToUtf8Bytes(new
        {
            QualifiedItemId=qualifiedItemId,
            Quality=quality,
            Color=packedColor,
            Data=data
        });
        return Convert.ToHexString(SHA256.HashData(bytes));
    }
}

/// <summary>
/// Host 对所属客机普通田间操作的受控授权：绑定请求内容摘要、目标地理位置、
/// 田间源身份预期及客机自身库存槽位前后态。客机只按授权执行自身库存变更。
/// </summary>
internal sealed record HostFieldAuthorization(
    string TransactionId,string RequestId,string Operation,long Actor,string RequestHash,
    string Location,int TileX,int TileY,string Mode,string ToolId,
    string FieldBinding,int FieldQuantity,string FieldFingerprint,
    IReadOnlyList<RemoteSlotExpectation> Before,IReadOnlyList<RemoteSlotExpectation> After,
    IReadOnlyList<RemoteFieldCreatedItem> Items) : IRemoteManagedAuthorization
{
    public bool Valid()
    {
        if(!HostInventoryAuthorization.ValidText(TransactionId,128)||
            !HostNetworkWire.Token(RequestId)||!HostRemoteFieldOperations.Allowed(Operation)||
            Actor<=0||!RemoteSlotExpectation.IsFingerprint(RequestHash)||
            Location==null||Mode==null||ToolId==null||FieldBinding==null||
            FieldFingerprint==null||FieldQuantity<0||Mode.Length>64||ToolId.Length>128||
            FieldFingerprint.Length!=0&&!RemoteSlotExpectation.IsFingerprint(FieldFingerprint))
            return false;
        if(TileX< -1||TileY< -1)return false;
        if(FieldBinding!=""&&!RemoteFieldRequest.CanonicalBinding(FieldBinding))return false;
        if(Before==null||After==null||Items==null||
            !ValidSlots(Before,requireFingerprint:true,allowUnbound:true)||
            !ValidSlots(After,requireFingerprint:false,allowUnbound:false))return false;
        if(Before.Count!=After.Count)return false;
        for(int i=0;i<Before.Count;i++)
            if(Before[i].Index!=After[i].Index)return false;
        if(Items.Any(item=>item==null||!item.Valid())||
            Items.Select(item=>item.Index).Distinct().Count()!=Items.Count)return false;

        switch(Operation)
        {
            case HostRemoteFieldOperations.FounderRegister:
                return Location==""&&TileX==-1&&TileY==-1&&Mode==""&&ToolId==""&&
                    FieldBinding==""&&FieldQuantity==0&&FieldFingerprint==""&&
                    Before.Count==1&&Before[0].Binding==null&&Before[0].Quantity>0&&
                    After[0].Binding!=null&&After[0].Quantity==Before[0].Quantity&&
                    After[0].Fingerprint==null&&After[0].StableFingerprint==Before[0].StableFingerprint&&
                    Items.Count==0;
            case HostRemoteFieldOperations.Plant:
                return RemoteFieldRequest.ValidLocation(Location)&&TileX>=0&&TileY>=0&&
                    Mode==""&&ToolId==""&&RemoteFieldRequest.CanonicalBinding(FieldBinding)&&
                    FieldQuantity==1&&RemoteSlotExpectation.IsFingerprint(FieldFingerprint)&&
                    Before.Count==1&&Before[0].Binding!=null&&Before[0].Quantity>0&&
                    Items.Count==0&&(After[0].Quantity==0
                        ?Before[0].Quantity==1&&After[0].Binding==null&&After[0].Fingerprint==null&&
                            After[0].StableFingerprint==null
                        :Before[0].Quantity-1==After[0].Quantity&&
                            After[0].Binding==Before[0].Binding&&
                            After[0].Fingerprint==Before[0].Fingerprint&&
                            After[0].StableFingerprint==Before[0].StableFingerprint);
            case HostRemoteFieldOperations.Harvest:
                if(!RemoteFieldRequest.ValidLocation(Location)||TileX<0||TileY<0||
                    Mode is not ("grab" or "scythe" or "scythe.forced")||
                    !RemoteFieldRequest.CanonicalBinding(FieldBinding)||
                    FieldQuantity!=1||!RemoteSlotExpectation.IsFingerprint(FieldFingerprint))return false;
                if(Mode=="grab")
                    return Before.Count==1&&After.Count==1&&Items.Count==1&&
                        Before[0].Quantity==0&&After[0].Quantity>0&&After[0].Binding!=null&&
                        After[0].Fingerprint==null&&RemoteSlotExpectation.IsFingerprint(After[0].StableFingerprint)&&
                        Items[0].Index==After[0].Index&&Items[0].Binding==After[0].Binding&&
                        Items[0].Quantity==After[0].Quantity&&
                        RemoteFieldStableFingerprint.ComputeItem(Items[0].QualifiedItemId,
                            Items[0].Quality,Items[0].PackedColor)==After[0].StableFingerprint;
                return ToolId.Length>0&&Before.Count==0&&After.Count==0&&Items.Count==0;
            case HostRemoteFieldOperations.Remove:
                return RemoteFieldRequest.ValidLocation(Location)&&TileX>=0&&TileY>=0&&
                    Mode is "death" or "destruction"&&
                    RemoteFieldRequest.CanonicalBinding(FieldBinding)&&FieldQuantity==1&&
                    RemoteSlotExpectation.IsFingerprint(FieldFingerprint)&&
                    Before.Count==0&&After.Count==0&&Items.Count==0;
            case HostRemoteFieldOperations.GroundPickup:
                return RemoteFieldRequest.ValidLocation(Location)&&TileX==-1&&TileY==-1&&
                    Mode==""&&ToolId==""&&
                    RemoteFieldRequest.CanonicalBinding(FieldBinding)&&FieldQuantity>0&&
                    RemoteSlotExpectation.IsFingerprint(FieldFingerprint)&&
                    Before.Count==1&&Before[0].Quantity==0&&After.Count==1&&Items.Count==0&&
                    After[0].Binding==FieldBinding&&After[0].Quantity==FieldQuantity&&
                    After[0].Fingerprint==FieldFingerprint&&
                    RemoteSlotExpectation.IsFingerprint(After[0].StableFingerprint);
            case HostRemoteFieldOperations.GroundDestroy:
                return RemoteFieldRequest.ValidLocation(Location)&&TileX==-1&&TileY==-1&&
                    Mode==""&&ToolId==""&&
                    RemoteFieldRequest.CanonicalBinding(FieldBinding)&&FieldQuantity>0&&
                    RemoteSlotExpectation.IsFingerprint(FieldFingerprint)&&
                    Before.Count==0&&After.Count==0&&Items.Count==0;
            default:return false;
        }
    }

    private static bool ValidSlots(IReadOnlyList<RemoteSlotExpectation>? slots,
        bool requireFingerprint,bool allowUnbound)
    {
        if(slots==null||slots.Count>RemoteInventoryView.MaxSlots)return false;
        int last=-1;
        foreach(var slot in slots)
        {
            if(slot==null||slot.Index<=last||!slot.Valid(requireFingerprint,allowUnbound)||
                slot.Binding!=null&&!RemoteFieldRequest.CanonicalBinding(slot.Binding)||
                slot.Quantity>0&&!RemoteSlotExpectation.IsFingerprint(slot.StableFingerprint))return false;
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

    internal static HostFieldAuthorization? Decode(string raw)
    {
        if(string.IsNullOrEmpty(raw)||Encoding.UTF8.GetByteCount(raw)>RemoteInventoryView.MaxPayloadBytes)return null;
        try
        {
            var value=JsonSerializer.Deserialize<HostFieldAuthorization>(raw);
            return value!=null&&value.Valid()&&value.Encode()==raw?value:null;
        }
        catch(JsonException){return null;}
        catch(NotSupportedException){return null;}
    }
}

/// <summary>字段授权与客机执行证据共用的槽位前后态规则。</summary>
internal static class RemoteFieldSlotRules
{
    internal static bool MatchesBefore(IReadOnlyList<RemoteSlotExpectation>? expected,
        IReadOnlyList<RemoteSlotExpectation>? actual)
    {
        if(expected==null||actual==null||expected.Count!=actual.Count)return false;
        for(int i=0;i<expected.Count;i++)
        {
            var e=expected[i];
            var a=actual[i];
            if(e==null||a==null||e.Index!=a.Index||e.Quantity!=a.Quantity||
                e.Binding!=a.Binding||e.Fingerprint!=a.Fingerprint||
                e.StableFingerprint!=a.StableFingerprint)return false;
        }
        return true;
    }

    internal static bool MatchesAfter(IReadOnlyList<RemoteSlotExpectation>? expected,
        IReadOnlyList<RemoteSlotExpectation>? actual)
    {
        if(expected==null||actual==null||expected.Count!=actual.Count)return false;
        for(int i=0;i<expected.Count;i++)
        {
            var e=expected[i];
            var a=actual[i];
            if(e==null||a==null||e.Index!=a.Index||e.Quantity!=a.Quantity||
                e.Binding!=a.Binding)return false;
            if(a.Quantity==0)
            {
                if(a.Fingerprint!=null||a.StableFingerprint!=null)return false;
                continue;
            }
            if(a.Fingerprint==null&&e.Fingerprint!=null)return false;
            if(e.Fingerprint!=null&&a.Fingerprint!=e.Fingerprint)return false;
            if(e.StableFingerprint!=null&&a.StableFingerprint!=e.StableFingerprint)return false;
        }
        return true;
    }
}
