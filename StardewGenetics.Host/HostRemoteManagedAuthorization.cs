namespace StardewGenetics.Host;

/// <summary>
/// 共享协调器账本可管理的远端受控授权公共视图：字段、容器、商店、出货与消耗操作
/// 复用同一字段账本、隔离、墓碑、查询与保存冻结机制，不建立平行事务框架。
/// </summary>
internal interface IRemoteManagedAuthorization
{
    string TransactionId {get;}
    string RequestId {get;}
    string Operation {get;}
    long Actor {get;}
    string RequestHash {get;}
    IReadOnlyList<RemoteSlotExpectation> Before {get;}
    IReadOnlyList<RemoteSlotExpectation> After {get;}
    bool Valid();
}
