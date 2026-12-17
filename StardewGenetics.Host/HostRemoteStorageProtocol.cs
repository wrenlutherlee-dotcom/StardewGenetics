using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>
/// A3.5 现有 A2 容器、商店/出货与消耗路径的远端操作白名单。
/// 仅表达意图；材料身份、数量、金额、出生材料与最终裁决均由 Host 生成。
/// </summary>
internal static class HostRemoteStorageOperations
{
    internal const string ContainerTransfer="storage.container.transfer";
    internal const string ShippingDeposit="storage.shipping.deposit";
    internal const string ShippingWithdraw="storage.shipping.withdraw";
    internal const string ShopSell="storage.shop.sell";
    internal const string ShopBuy="storage.shop.buy";
    internal const string ConsumeFood="consume.food";
    internal const string ConsumeGift="consume.gift";
    internal const string ConsumeDrop="consume.drop";
    internal const string ConsumeDestroy="consume.destroy";
    internal const string ShippingSettle="storage.shipping.settle";
    internal const string BuybackRetire="storage.shop.retire";

    internal const string Chest="chest",BigChest="big-chest",MiniShipping="mini-shipping",
        MainShipping="main-shipping",ShopBuyback="shop-buyback",ShopResale="shop-resale";
    internal const int MaxContainerSlots=128;

    internal static bool Allowed(string? operation)
        =>operation==ContainerTransfer||operation==ShippingDeposit||operation==ShippingWithdraw||
            operation==ShopSell||operation==ShopBuy||operation==ConsumeFood||operation==ConsumeGift||
            operation==ConsumeDrop||operation==ConsumeDestroy;

    internal static bool HostOnly(string? operation)
        =>operation==ShippingSettle||operation==BuybackRetire;

    internal static bool Managed(string? operation)=>Allowed(operation)||HostOnly(operation);

    internal static bool ValidContainerKind(string? kind)
        =>kind==Chest||kind==BigChest||kind==MiniShipping||kind==MainShipping||
            kind==ShopBuyback||kind==ShopResale;
}

/// <summary>
/// 客机远端容器/商店/出货/消耗意图。固定字段顺序的 UTF-8 JSON 规范化内容与 SHA-256 摘要绑定；
/// 客机只提交槽位、目标地址、数量与预期前态，不提交材料身份、价格、金额或候选结果。
/// </summary>
internal sealed record RemoteStorageRequest(
    string Operation,
    int SourceIndex,string SourceBinding,int SourceQuantity,string SourceFingerprint,
    int DestinationIndex,string DestinationBinding,int DestinationQuantity,string DestinationFingerprint,
    string Location,int TileX,int TileY,
    string ContainerKind,int ContainerSlot,
    string ContainerBinding,int ContainerQuantity,string ContainerFingerprint,
    int Quantity,string Mode)
{
    internal const int MaxLocation=128;

    private static bool EmptySlot(int index,string? binding,int quantity,string? fingerprint)
        =>index==-1&&binding==""&&quantity==0&&fingerprint=="";

    private static bool EmptyDestination(int index,string? binding,int quantity,string? fingerprint)
        =>index>=0&&index<RemoteInventoryView.MaxSlots&&
            binding==""&&quantity==0&&fingerprint=="";

    private static bool BoundSlot(int index,string? binding,int quantity,string? fingerprint)
        =>index>=0&&index<RemoteInventoryView.MaxSlots&&
            HostRemoteFieldProtocolRules.CanonicalBinding(binding)&&
            quantity>0&&quantity<=RemoteSlotExpectation.MaxStack&&
            RemoteSlotExpectation.IsFingerprint(fingerprint);

    private static bool ContainerEmpty(int slot,string? binding,int quantity,string? fingerprint)
        =>slot==-1&&binding==""&&quantity==0&&fingerprint=="";

    private static bool ContainerFieldsEmpty(string? binding,int quantity,string? fingerprint)
        =>binding==""&&quantity==0&&fingerprint=="";

    private static bool ContainerSlotValid(int slot,string? binding,int quantity,string? fingerprint)
        =>slot>=0&&slot<HostRemoteStorageOperations.MaxContainerSlots&&
            HostRemoteFieldProtocolRules.CanonicalBinding(binding)&&
            quantity>0&&quantity<=RemoteSlotExpectation.MaxStack&&
            RemoteSlotExpectation.IsFingerprint(fingerprint);

    internal bool Valid()
    {
        if(!HostRemoteStorageOperations.Allowed(Operation)||SourceBinding==null||
            SourceFingerprint==null||DestinationBinding==null||DestinationFingerprint==null||
            Location==null||ContainerKind==null||ContainerBinding==null||ContainerFingerprint==null||
            Mode==null||SourceIndex< -1||SourceIndex>=RemoteInventoryView.MaxSlots||
            DestinationIndex< -1||DestinationIndex>=RemoteInventoryView.MaxSlots||
            ContainerSlot< -1||ContainerSlot>=HostRemoteStorageOperations.MaxContainerSlots||
            Quantity<=0||Quantity>RemoteSlotExpectation.MaxStack||Mode.Length>64)
            return false;
        bool emptySource=EmptySlot(SourceIndex,SourceBinding,SourceQuantity,SourceFingerprint);
        bool boundSource=BoundSlot(SourceIndex,SourceBinding,SourceQuantity,SourceFingerprint);
        bool emptyDestination=EmptySlot(DestinationIndex,DestinationBinding,DestinationQuantity,
            DestinationFingerprint);
        bool validDestination=EmptyDestination(DestinationIndex,DestinationBinding,DestinationQuantity,
            DestinationFingerprint)||
            BoundSlot(DestinationIndex,DestinationBinding,DestinationQuantity,DestinationFingerprint);
        bool emptyContainer=ContainerEmpty(ContainerSlot,ContainerBinding,ContainerQuantity,
            ContainerFingerprint);
        bool boundContainer=ContainerSlotValid(ContainerSlot,ContainerBinding,ContainerQuantity,
            ContainerFingerprint);
        switch(Operation)
        {
            case HostRemoteStorageOperations.ContainerTransfer:
                return (ContainerKind==HostRemoteStorageOperations.Chest||
                        ContainerKind==HostRemoteStorageOperations.BigChest)&&
                    RemoteFieldRequest.ValidLocation(Location)&&TileX>=0&&TileY>=0&&
                    (Mode switch
                    {
                        "deposit"=>boundSource&&emptyDestination&&ContainerSlot>=0&&
                            (ContainerFieldsEmpty(ContainerBinding,ContainerQuantity,ContainerFingerprint)||
                                boundContainer)&&Quantity<=SourceQuantity&&
                            (ContainerFieldsEmpty(ContainerBinding,ContainerQuantity,ContainerFingerprint)||
                                (long)ContainerQuantity+Quantity<=RemoteSlotExpectation.MaxStack),
                        "withdraw"=>emptySource&&DestinationIndex>=0&&validDestination&&boundContainer&&
                            Quantity<=ContainerQuantity&&
                            (emptyDestination||(long)DestinationQuantity+Quantity<=RemoteSlotExpectation.MaxStack),
                        _=>false
                    });
            case HostRemoteStorageOperations.ShippingDeposit:
                return (Mode is "main" or "mini")&&ContainerKind==""&&
                    RemoteFieldRequest.ValidLocation(Location)&&
                    (Mode=="main"?(TileX==-1&&TileY==-1):(TileX>=0&&TileY>=0))&&
                    boundSource&&emptyDestination&&ContainerSlot==-1&&emptyContainer&&
                    Quantity<=SourceQuantity;
            case HostRemoteStorageOperations.ShippingWithdraw:
                return (Mode is "main" or "mini")&&ContainerKind==""&&
                    RemoteFieldRequest.ValidLocation(Location)&&
                    (Mode=="main"?(TileX==-1&&TileY==-1):(TileX>=0&&TileY>=0))&&
                    emptySource&&DestinationIndex>=0&&validDestination&&boundContainer&&
                    Quantity<=ContainerQuantity&&
                    (emptyDestination||(long)DestinationQuantity+Quantity<=RemoteSlotExpectation.MaxStack)&&
                    (Mode!="main"||(Quantity==ContainerQuantity&&DestinationQuantity==0));
            case HostRemoteStorageOperations.ShopSell:
                return (Mode is "buyback" or "resale" or "retire")&&ContainerKind==""&&
                    RemoteFieldRequest.ValidLocation(Location)&&TileX==-1&&TileY==-1&&
                    boundSource&&emptyDestination&&ContainerSlot==-1&&emptyContainer&&
                    Quantity<=SourceQuantity;
            case HostRemoteStorageOperations.ShopBuy:
                return (Mode is "buyback" or "resale")&&ContainerKind==""&&
                    RemoteFieldRequest.ValidLocation(Location)&&TileX==-1&&TileY==-1&&
                    emptySource&&DestinationIndex>=0&&validDestination&&boundContainer&&
                    Quantity<=ContainerQuantity&&
                    (emptyDestination||(long)DestinationQuantity+Quantity<=RemoteSlotExpectation.MaxStack);
            case HostRemoteStorageOperations.ConsumeFood:
                return Mode==""&&ContainerKind==""&&RemoteFieldRequest.ValidLocation(Location)&&
                    TileX==-1&&TileY==-1&&boundSource&&Quantity==1&&emptyDestination&&
                    ContainerSlot==-1&&emptyContainer;
            case HostRemoteStorageOperations.ConsumeGift:
                return Mode==""&&ContainerKind==""&&RemoteFieldRequest.ValidLocation(Location)&&
                    TileX>=0&&TileY>=0&&boundSource&&Quantity==1&&emptyDestination&&
                    ContainerSlot==-1&&emptyContainer;
            case HostRemoteStorageOperations.ConsumeDrop:
                return Mode==""&&ContainerKind==""&&RemoteFieldRequest.ValidLocation(Location)&&
                    TileX==-1&&TileY==-1&&boundSource&&Quantity<=SourceQuantity&&
                    emptyDestination&&ContainerSlot==-1&&emptyContainer;
            case HostRemoteStorageOperations.ConsumeDestroy:
                return Mode=="trash"&&ContainerKind==""&&RemoteFieldRequest.ValidLocation(Location)&&
                    TileX==-1&&TileY==-1&&boundSource&&Quantity==SourceQuantity&&
                    emptyDestination&&ContainerSlot==-1&&emptyContainer;
            default:return false;
        }
    }

    private byte[] CanonicalBytes()
    {
        if(!Valid())throw new InvalidOperationException("Invalid remote storage request.");
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            Operation,SourceIndex,SourceBinding,SourceQuantity,SourceFingerprint,
            DestinationIndex,DestinationBinding,DestinationQuantity,DestinationFingerprint,
            Location,TileX,TileY,ContainerKind,ContainerSlot,
            ContainerBinding,ContainerQuantity,ContainerFingerprint,Quantity,Mode
        });
    }

    internal string? ContentHash()
        =>Valid()?Convert.ToHexString(SHA256.HashData(CanonicalBytes())):null;

    internal string? Encode()
    {
        if(!Valid())return null;
        string raw=Encoding.UTF8.GetString(CanonicalBytes());
        return Encoding.UTF8.GetByteCount(raw)<=RemoteInventoryView.MaxPayloadBytes?raw:null;
    }

    internal static RemoteStorageRequest? Decode(string raw)
    {
        if(string.IsNullOrEmpty(raw)||Encoding.UTF8.GetByteCount(raw)>RemoteInventoryView.MaxPayloadBytes)return null;
        try
        {
            var value=JsonSerializer.Deserialize<RemoteStorageRequest>(raw);
            return value!=null&&value.Valid()&&value.Encode()==raw?value:null;
        }
        catch(JsonException){return null;}
        catch(NotSupportedException){return null;}
    }
}

/// <summary>与字段协议共用的绑定前置规则适配（保持字段授权编码边界不变）。</summary>
internal static class HostRemoteFieldProtocolRules
{
    internal static bool CanonicalBinding(string? raw)=>RemoteFieldRequest.CanonicalBinding(raw);
}

/// <summary>不依赖遗传身份的物理指纹辅助；与宿主物品指纹算法一致，仅用于无额外 ModData 的受支持物品。</summary>
internal static class RemoteStorageFingerprint
{
    internal const string BindingKey="StardewGenetics.Host/material";

    internal static bool HasOnlyMaterialModData(string qualifiedItemId,int quality,uint? packedColor,
        string stableFingerprint)
        =>stableFingerprint==RemoteFieldStableFingerprint.ComputeItem(qualifiedItemId,quality,packedColor);
}

/// <summary>
/// Host 对所属客机容器/商店/出货/消耗操作的受控授权：绑定请求摘要与客机自身槽位前后态；
/// 由共享字段账本承载隔离、墓碑、历史查询、证据裁决、串行与保存冻结。
/// </summary>
internal sealed record HostStorageAuthorization(
    string TransactionId,string RequestId,string Operation,long Actor,string RequestHash,
    IReadOnlyList<RemoteSlotExpectation> Before,IReadOnlyList<RemoteSlotExpectation> After,
    IReadOnlyList<RemoteFieldCreatedItem> Items) : IRemoteManagedAuthorization
{
    public bool Valid()
    {
        if(!HostInventoryAuthorization.ValidText(TransactionId,128)||
            !HostNetworkWire.Token(RequestId)||!HostRemoteStorageOperations.Managed(Operation)||
            Actor<=0||!RemoteSlotExpectation.IsFingerprint(RequestHash)||
            Before==null||After==null||Items==null)return false;
        if(HostRemoteStorageOperations.HostOnly(Operation))
            return Before.Count==0&&After.Count==0&&Items.Count==0;
        if(!HostRemoteStorageOperations.Allowed(Operation)||
            Before.Count!=1||After.Count!=1||
            Before[0]==null||After[0]==null||Before[0].Index!=After[0].Index||
            !Before[0].Valid(requireFingerprint:true,allowUnbound:false)||
            !After[0].Valid(requireFingerprint:false,allowUnbound:false)||
            Before[0].Binding!=null&&!RemoteFieldRequest.CanonicalBinding(Before[0].Binding)||
            After[0].Binding!=null&&!RemoteFieldRequest.CanonicalBinding(After[0].Binding)||
            Items.Count>1)return false;
        int index=Before[0].Index;
        foreach(var item in Items)
        {
            if(item==null||!item.Valid()||item.Index!=index)return false;
            if(!RemoteSlotExpectation.IsFingerprint(After[0].StableFingerprint)||
                After[0].StableFingerprint!=RemoteFieldStableFingerprint.ComputeItem(
                    item.QualifiedItemId,item.Quality,item.PackedColor))return false;
        }
        if(Items.Count==1)
        {
            var item=Items[0];
            if(Before[0].Quantity!=0||After[0].Quantity!=item.Quantity||
                After[0].Binding!=item.Binding||After[0].Fingerprint!=null)return false;
        }
        // 无新建物品时，后态必须保持稳定属性并按既有实体原位变更或移除。
        if(Items.Count==0&&After[0].Quantity>0)
        {
            if(Before[0].Quantity==0||
                After[0].StableFingerprint!=Before[0].StableFingerprint)return false;
            if(After[0].Binding==Before[0].Binding&&After[0].Fingerprint!=Before[0].Fingerprint)return false;
            if(After[0].Binding!=Before[0].Binding&&After[0].Fingerprint!=null)return false;
        }
        if(After[0].Quantity==0&&(After[0].Binding!=null||After[0].Fingerprint!=null||
            After[0].StableFingerprint!=null))return false;
        switch(Operation)
        {
            case HostRemoteStorageOperations.ConsumeFood:
            case HostRemoteStorageOperations.ConsumeGift:
                return Items.Count==0&&Before[0].Quantity>=1&&
                    AfterQuantityMatches(Before[0],After[0],Before[0].Quantity-1);
            case HostRemoteStorageOperations.ConsumeDestroy:
                return Items.Count==0&&Before[0].Quantity>0&&After[0].Quantity==0;
            case HostRemoteStorageOperations.ConsumeDrop:
                return Items.Count==0&&Before[0].Quantity>0&&
                    (After[0].Quantity==0||After[0].Binding==Before[0].Binding&&
                        After[0].Quantity<Before[0].Quantity);
            default:return true;
        }
    }

    private static bool AfterQuantityMatches(RemoteSlotExpectation before,RemoteSlotExpectation after,int expected)
    {
        if(expected==0)return after.Quantity==0;
        return after.Quantity==expected&&after.Binding==before.Binding&&
            after.Fingerprint==before.Fingerprint&&after.StableFingerprint==before.StableFingerprint;
    }

    internal string? Encode()
    {
        if(!Valid())return null;
        string raw=JsonSerializer.Serialize(this);
        return Encoding.UTF8.GetByteCount(raw)<=RemoteInventoryView.MaxPayloadBytes?raw:null;
    }

    internal static HostStorageAuthorization? Decode(string raw)
    {
        if(string.IsNullOrEmpty(raw)||Encoding.UTF8.GetByteCount(raw)>RemoteInventoryView.MaxPayloadBytes)return null;
        try
        {
            var value=JsonSerializer.Deserialize<HostStorageAuthorization>(raw);
            return value!=null&&value.Valid()&&value.Encode()==raw?value:null;
        }
        catch(JsonException){return null;}
        catch(NotSupportedException){return null;}
    }
}
