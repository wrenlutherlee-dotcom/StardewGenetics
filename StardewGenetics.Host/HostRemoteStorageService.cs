using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>Host 处理 A3.5 容器/商店/出货/消耗意图后的裁决结果；材料身份、金额与候选均由 Host 生成。</summary>
internal sealed record HostStorageRequestOutcome(RemoteTransactionStatus Status,
    HostStorageAuthorization? Authorization=null,NetworkStatus? WireStatus=null);

/// <summary>
/// Host 侧 A3.5 既有 A2 容器、商店/出货与消耗处理链：复用统一协调器字段账本、
/// 隔离、墓碑、查询、串行、证据裁决与保存冻结，不建立按容器/操作划分的独立事务框架。
/// </summary>
internal sealed class HostRemoteStorageService
{
    private readonly GeneticsCore core;
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly Func<string,TrackedMaterial?> find;
    private readonly string adapterId;
    private readonly string saveId;
    private readonly Func<GeneticTime> time;
    private readonly HostRemoteTransactionCoordinator coordinator;
    private readonly IHostRemoteStorageWorld world;
    private const int MaxStack=RemoteSlotExpectation.MaxStack;

    internal HostRemoteStorageService(GeneticsCore core,ICoreTransactionStore store,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,Func<string,TrackedMaterial?> find,
        string adapterId,string saveId,Func<GeneticTime> time,
        HostRemoteTransactionCoordinator coordinator,IHostRemoteStorageWorld world)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.store=store??throw new ArgumentNullException(nameof(store));
        this.restore=restore??throw new ArgumentNullException(nameof(restore));
        this.find=find??throw new ArgumentNullException(nameof(find));
        this.adapterId=adapterId??throw new ArgumentNullException(nameof(adapterId));
        this.saveId=saveId??throw new ArgumentNullException(nameof(saveId));
        this.time=time??throw new ArgumentNullException(nameof(time));
        this.coordinator=coordinator??throw new ArgumentNullException(nameof(coordinator));
        this.world=world??throw new ArgumentNullException(nameof(world));
    }

    internal static string OutputIdFor(string saveId,string transactionId)
    {
        var bytes=SHA256.HashData(Encoding.UTF8.GetBytes(saveId+"\nstorage\n"+transactionId));
        return "remote.storage:"+Convert.ToHexString(bytes).ToLowerInvariant();
    }

    internal NetworkPacket? HandlePacket(long actor,NetworkPacket? packet,long now)
    {
        if(packet==null||(packet.Kind!="request"&&packet.Kind!="query")||
            !HostRemoteStorageOperations.Allowed(packet.Operation)||packet.Status!=""||
            !HostNetworkWire.Token(packet.RequestId)||
            RemoteStorageRequest.Decode(packet.Payload) is not { } request)return null;
        // 外层封包 Operation 必须与内部规范请求一致；不一致在任何观察、候选准备、
        // 账本登记、授权签发或物理/经济变更之前拒绝。
        if(request.Operation!=packet.Operation)
            return packet.Reply("result",packet.Kind=="query"?NetworkStatus.Conflict:NetworkStatus.Rejected) with {Payload=""};
        return ToPacket(packet,Handle(actor,packet.RequestId,request,now,queryOnly:packet.Kind=="query"));
    }

    internal static NetworkPacket? ToPacket(NetworkPacket? request,HostStorageRequestOutcome? outcome)
    {
        if(request==null||outcome==null)return null;
        if(outcome.Status==RemoteTransactionStatus.Authorized&&outcome.Authorization!=null&&
            request.Kind!="query")
        {
            string? payload=outcome.Authorization.Encode();
            if(payload==null)return request.Reply("result",NetworkStatus.Unavailable) with {Payload=""};
            return request with
            {
                Kind="authorization",
                Status=NetworkStatus.Authorized.ToString(),
                Operation=outcome.Authorization.Operation,
                Payload=payload
            };
        }
        if(outcome.WireStatus is { } wireStatus)
            return request.Reply("result",wireStatus) with {Payload=""};
        return request.Reply("result",HostRemoteTransactionCoordinator.NetworkStatusOf(outcome.Status)) with {Payload=""};
    }

    internal HostStorageRequestOutcome Handle(long actor,string requestId,RemoteStorageRequest? request,
        long now,bool queryOnly=false)
    {
        if(actor<=0||!HostNetworkWire.Token(requestId)||request==null||!request.Valid())
            return new(RemoteTransactionStatus.Rejected);
        string? requestHash=request.ContentHash();
        if(requestHash==null)return new(RemoteTransactionStatus.Rejected);
        if(queryOnly)
        {
            var query=coordinator.QueryManaged(actor,requestId,request.Operation,requestHash,now);
            if(query.Match==RemoteLookupMatch.Conflict)
                return new(RemoteTransactionStatus.Rejected,null,NetworkStatus.Conflict);
            if(query.Match==RemoteLookupMatch.Unknown)
                return new(RemoteTransactionStatus.Rejected,null,NetworkStatus.Unavailable);
            return new(query.Status??RemoteTransactionStatus.Rejected);
        }
        var lookup=coordinator.LookupManaged(actor,requestId,request.Operation,requestHash,now);
        if(lookup.Status is { } existing)
        {
            if(existing==RemoteTransactionStatus.Authorized&&lookup.Authorization is HostStorageAuthorization authorization)
            {
                if(authorization.Actor!=actor||authorization.RequestId!=requestId||
                    authorization.Operation!=request.Operation||authorization.RequestHash!=requestHash)
                    return new(RemoteTransactionStatus.Rejected);
                return new(existing,authorization);
            }
            if(existing is RemoteTransactionStatus.Executed or RemoteTransactionStatus.PendingConfirmation)
                return new(coordinator.Verify(HostInventoryAuthorization.TransactionIdOf(actor,requestId),now));
            return new(existing);
        }
        if(!core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))
            return new(RemoteTransactionStatus.Rejected);
        return request.Operation switch
        {
            HostRemoteStorageOperations.ContainerTransfer=>HandleContainerTransfer(actor,requestId,request,requestHash,now),
            HostRemoteStorageOperations.ShippingDeposit=>HandleShippingDeposit(actor,requestId,request,requestHash,now),
            HostRemoteStorageOperations.ShippingWithdraw=>HandleShippingWithdraw(actor,requestId,request,requestHash,now),
            HostRemoteStorageOperations.ShopSell=>HandleShopSell(actor,requestId,request,requestHash,now),
            HostRemoteStorageOperations.ShopBuy=>HandleShopBuy(actor,requestId,request,requestHash,now),
            HostRemoteStorageOperations.ConsumeFood=>HandleConsume(actor,requestId,request,requestHash,now,"food"),
            HostRemoteStorageOperations.ConsumeGift=>HandleConsume(actor,requestId,request,requestHash,now,"gift"),
            HostRemoteStorageOperations.ConsumeDrop=>HandleConsume(actor,requestId,request,requestHash,now,"drop"),
            HostRemoteStorageOperations.ConsumeDestroy=>HandleConsume(actor,requestId,request,requestHash,now,"trash"),
            _=>new(RemoteTransactionStatus.Rejected)
        };
    }

    private HostStorageRequestOutcome HandleContainerTransfer(long actor,string requestId,
        RemoteStorageRequest request,string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        if(!TryObserveContainer(request.ContainerKind,actor,request.Location,request.TileX,request.TileY,
            requireMutex:true,requireOpen:false,out var container))
            return new(RemoteTransactionStatus.Rejected);
        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        string guestContainer=PlayerContainer(actor);
        string hostContainer=ContainerId(container);
        var covered=new HashSet<string>(StringComparer.Ordinal){guestContainer,hostContainer};
        if(!TryBuildBaseline(current,player,container,out var baseline,out var observations)||
            !TryDecodeBinding(request.SourceQuantity>0?request.SourceBinding:request.ContainerBinding,out _))
            return new(RemoteTransactionStatus.Rejected);
        var geneticTime=time();
        if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var guestBefore=new List<RemoteSlotExpectation>();
        var guestAfter=new List<RemoteSlotExpectation>();
        var items=new List<RemoteFieldCreatedItem>();
        RemoteStorageHostMutation hostMutation;
        int containerSlot;
        if(request.Mode=="deposit")
        {
            if(!TryValidateGuestSource(player,request,out var guestSource,out var sourceMaterialId))
                return new(RemoteTransactionStatus.Rejected);
            RemoteFieldSlotObservation? containerTarget=null;
            if(request.ContainerQuantity==0)
            {
                if(!IsContainerSlotEmpty(container,request.ContainerSlot))
                    return new(RemoteTransactionStatus.Rejected);
            }
            else
            {
                if(!TryValidateContainerSnapshotSlot(container,request,out containerTarget))
                    return new(RemoteTransactionStatus.Rejected);
            }
            containerSlot=request.ContainerSlot;
            var sourceAddress=GuestSlotAddress(actor,request.SourceIndex);
            var targetAddress=ContainerAddress(container,containerSlot);
            if(!TryPrepareTransfer(transactionId,current,baseline,observations,covered,
                sourceAddress,targetAddress,guestSource,containerTarget,request.Quantity,geneticTime,
                out var plan,out var targetInfo)||plan==null)
                return new(RemoteTransactionStatus.Rejected);
            var before=guestSource.ToExpectation();
            var after=plan.SourceAfterQuantity==0
                ?new RemoteSlotExpectation(request.SourceIndex,null,0,null,null)
                :new RemoteSlotExpectation(request.SourceIndex,plan.SourceAfterBinding,
                    plan.SourceAfterQuantity,guestSource.Fingerprint,guestSource.StableFingerprint);
            guestBefore.Add(before);guestAfter.Add(after);
            var item=targetInfo!.QualifiedItemId??guestSource.QualifiedItemId;
            string? itemId=targetInfo.ItemId??guestSource.ItemId;
            hostMutation=new RemoteStorageHostMutation(RemoteStorageHostMutationKind.SetContainerSlot,
                containerSlot,plan.TargetAfterBinding,item,itemId,plan.TargetAfterQuantity,
                targetInfo.Quality,guestSource.PackedColor,0);
            return IssueWithDriver(actor,requestId,request,requestHash,now,transactionId,
                HostRemoteStorageOperations.ContainerTransfer,guestBefore,guestAfter,items,plan.Core,
                new RemoteStorageMutationPlan(HostRemoteStorageOperations.ContainerTransfer,saveId,
                    request.Mode,actor,container,containerSlot,hostMutation,null,request.Location,
                    request.TileX,request.TileY,request.SourceIndex,sourceMaterialId,
                    sourceMaterialId,plan.OutputId,targetInfo.TargetMaterialId,container.SeparateWallet,
                    state.Lifecycle.Find,CandidateFind(plan.Core,state)));
        }
        if(request.Mode=="withdraw")
        {
            if(!TryValidateGuestDestination(player,request,out var guestTarget))
                return new(RemoteTransactionStatus.Rejected);
            if(!TryValidateContainerSnapshotSlot(container,request,out var containerSource)||containerSource==null)
                return new(RemoteTransactionStatus.Rejected);
            if(!TryDecodeBinding(containerSource.Binding,out var sourceMaterialId))
                return new(RemoteTransactionStatus.Rejected);
            containerSlot=request.ContainerSlot;
            var sourceAddress=ContainerAddress(container,containerSlot);
            var targetAddress=GuestSlotAddress(actor,request.DestinationIndex);
            if(!TryPrepareTransfer(transactionId,current,baseline,observations,covered,
                sourceAddress,targetAddress,containerSource,guestTarget,request.Quantity,geneticTime,
                out var plan,out var targetInfo)||plan==null)
                return new(RemoteTransactionStatus.Rejected);
            var before=guestTarget?.ToExpectation()??new RemoteSlotExpectation(request.DestinationIndex,null,0,null,null);
            guestBefore.Add(before);
            if(guestTarget==null||guestTarget.IsEmpty)
            {
                var created=new RemoteFieldCreatedItem(request.DestinationIndex,
                    containerSource.QualifiedItemId!,plan.TargetAfterQuantity,containerSource.Quality,
                    containerSource.PackedColor,plan.TargetAfterBinding!);
                items.Add(created);
                guestAfter.Add(new RemoteSlotExpectation(request.DestinationIndex,plan.TargetAfterBinding,
                    plan.TargetAfterQuantity,null,containerSource.StableFingerprint));
            }
            else
            {
                guestAfter.Add(new RemoteSlotExpectation(request.DestinationIndex,plan.TargetAfterBinding,
                    plan.TargetAfterQuantity,null,guestTarget.StableFingerprint));
            }
            bool sourceRemains=plan.SourceAfterQuantity>0;
            hostMutation=new RemoteStorageHostMutation(
                sourceRemains?RemoteStorageHostMutationKind.SetContainerSlot:RemoteStorageHostMutationKind.ClearContainerSlot,
                containerSlot,plan.SourceAfterBinding,containerSource.QualifiedItemId,
                containerSource.ItemId,plan.SourceAfterQuantity,containerSource.Quality,
                containerSource.PackedColor,0);
            return IssueWithDriver(actor,requestId,request,requestHash,now,transactionId,
                HostRemoteStorageOperations.ContainerTransfer,guestBefore,guestAfter,items,plan.Core,
                new RemoteStorageMutationPlan(HostRemoteStorageOperations.ContainerTransfer,saveId,
                    request.Mode,actor,container,containerSlot,hostMutation,null,request.Location,
                    request.TileX,request.TileY,request.DestinationIndex,sourceMaterialId,
                    sourceMaterialId,plan.OutputId,guestTarget?.Binding,container.SeparateWallet,
                    state.Lifecycle.Find,CandidateFind(plan.Core,state)));
        }
        return new(RemoteTransactionStatus.Rejected);
    }

    private HostStorageRequestOutcome HandleShippingDeposit(long actor,string requestId,
        RemoteStorageRequest request,string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        string kind=request.Mode=="main"?HostRemoteStorageOperations.MainShipping:
            HostRemoteStorageOperations.MiniShipping;
        bool chest=kind==HostRemoteStorageOperations.MiniShipping;
        if(!TryObserveContainer(kind,actor,request.Location,request.TileX,request.TileY,
            requireMutex:chest,requireOpen:false,out var container))
            return new(RemoteTransactionStatus.Rejected);
        if(!TryValidateGuestSource(player,request,out var guestSource,out var sourceMaterialId))
            return new(RemoteTransactionStatus.Rejected);
        int destination=container.FindDestinationSlot(-1);
        if(destination<0)return new(RemoteTransactionStatus.Rejected);
        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        var covered=new HashSet<string>(StringComparer.Ordinal)
            {PlayerContainer(actor),ContainerId(container)};
        if(!TryBuildBaseline(current,player,container,out var baseline,out var observations))
            return new(RemoteTransactionStatus.Rejected);
        var geneticTime=time();
        if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var sourceAddress=GuestSlotAddress(actor,request.SourceIndex);
        var targetAddress=ContainerAddress(container,destination);
        if(!TryPrepareTransfer(transactionId,current,baseline,observations,covered,
            sourceAddress,targetAddress,guestSource,null,request.Quantity,geneticTime,
            out var plan,out _)||plan==null)
            return new(RemoteTransactionStatus.Rejected);
        var before=new[]{guestSource.ToExpectation()};
        var after=new[]{plan.SourceAfterQuantity==0
            ?new RemoteSlotExpectation(request.SourceIndex,null,0,null,null)
            :new RemoteSlotExpectation(request.SourceIndex,plan.SourceAfterBinding,
                plan.SourceAfterQuantity,guestSource.Fingerprint,guestSource.StableFingerprint)};
        var mutation=new RemoteStorageHostMutation(RemoteStorageHostMutationKind.SetContainerSlot,
            destination,plan.TargetAfterBinding,guestSource.QualifiedItemId,guestSource.ItemId,
            plan.TargetAfterQuantity,guestSource.Quality,guestSource.PackedColor,0);
        return IssueWithDriver(actor,requestId,request,requestHash,now,transactionId,
            HostRemoteStorageOperations.ShippingDeposit,before,after,
            Array.Empty<RemoteFieldCreatedItem>(),plan.Core,
            new RemoteStorageMutationPlan(HostRemoteStorageOperations.ShippingDeposit,saveId,
                request.Mode,actor,container,destination,mutation,null,request.Location,
                request.TileX,request.TileY,request.SourceIndex,sourceMaterialId,sourceMaterialId,
                plan.OutputId,null,container.SeparateWallet,state.Lifecycle.Find,
                CandidateFind(plan.Core,state)));
    }

    private HostStorageRequestOutcome HandleShippingWithdraw(long actor,string requestId,
        RemoteStorageRequest request,string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        string kind=request.Mode=="main"?HostRemoteStorageOperations.MainShipping:
            HostRemoteStorageOperations.MiniShipping;
        bool chest=kind==HostRemoteStorageOperations.MiniShipping;
        if(!TryObserveContainer(kind,actor,request.Location,request.TileX,request.TileY,
            requireMutex:chest,requireOpen:false,out var container))
            return new(RemoteTransactionStatus.Rejected);
        if(kind==HostRemoteStorageOperations.MainShipping&&container.LastShippedIndex!=request.ContainerSlot)
            return new(RemoteTransactionStatus.Rejected);
        if(!TryValidateGuestDestination(player,request,out var guestTarget))
            return new(RemoteTransactionStatus.Rejected);
        if(!TryValidateContainerSnapshotSlot(container,request,out var containerSource)||containerSource==null)
            return new(RemoteTransactionStatus.Rejected);
        if(!TryDecodeBinding(containerSource.Binding,out var sourceMaterialId))
            return new(RemoteTransactionStatus.Rejected);
        if(request.Mode=="main"&&request.DestinationQuantity!=0)
            return new(RemoteTransactionStatus.Rejected);
        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        var covered=new HashSet<string>(StringComparer.Ordinal)
            {PlayerContainer(actor),ContainerId(container)};
        if(!TryBuildBaseline(current,player,container,out var baseline,out var observations))
            return new(RemoteTransactionStatus.Rejected);
        var geneticTime=time();
        if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var sourceAddress=ContainerAddress(container,request.ContainerSlot);
        var targetAddress=GuestSlotAddress(actor,request.DestinationIndex);
        if(!TryPrepareTransfer(transactionId,current,baseline,observations,covered,
            sourceAddress,targetAddress,containerSource,guestTarget,request.Quantity,geneticTime,
            out var plan,out _)||plan==null)
            return new(RemoteTransactionStatus.Rejected);
        var before=new[]{guestTarget?.ToExpectation()??new RemoteSlotExpectation(request.DestinationIndex,null,0,null,null)};
        var items=new List<RemoteFieldCreatedItem>();
        RemoteSlotExpectation guestAfter;
        if(guestTarget==null||guestTarget.IsEmpty)
        {
            items.Add(new RemoteFieldCreatedItem(request.DestinationIndex,containerSource.QualifiedItemId!,
                plan.TargetAfterQuantity,containerSource.Quality,containerSource.PackedColor,
                plan.TargetAfterBinding!));
            guestAfter=new RemoteSlotExpectation(request.DestinationIndex,plan.TargetAfterBinding,
                plan.TargetAfterQuantity,null,containerSource.StableFingerprint);
        }
        else
        {
            guestAfter=new RemoteSlotExpectation(request.DestinationIndex,plan.TargetAfterBinding,
                plan.TargetAfterQuantity,null,guestTarget.StableFingerprint);
        }
        bool sourceRemains=plan.SourceAfterQuantity>0;
        var mutation=new RemoteStorageHostMutation(
            sourceRemains?RemoteStorageHostMutationKind.SetContainerSlot:RemoteStorageHostMutationKind.ClearContainerSlot,
            request.ContainerSlot,plan.SourceAfterBinding,containerSource.QualifiedItemId,
            containerSource.ItemId,plan.SourceAfterQuantity,containerSource.Quality,
            containerSource.PackedColor,0);
        return IssueWithDriver(actor,requestId,request,requestHash,now,transactionId,
            HostRemoteStorageOperations.ShippingWithdraw,before,new[]{guestAfter},items,plan.Core,
            new RemoteStorageMutationPlan(HostRemoteStorageOperations.ShippingWithdraw,saveId,
                request.Mode,actor,container,request.ContainerSlot,mutation,null,request.Location,
                request.TileX,request.TileY,request.DestinationIndex,sourceMaterialId,
                sourceMaterialId,plan.OutputId,guestTarget?.Binding,container.SeparateWallet,
                state.Lifecycle.Find,CandidateFind(plan.Core,state)));
    }

    private HostStorageRequestOutcome HandleShopSell(long actor,string requestId,
        RemoteStorageRequest request,string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        if(!TryValidateGuestSource(player,request,out var guestSource,out var sourceMaterialId))
            return new(RemoteTransactionStatus.Rejected);
        RemoteStorageContainerSnapshot? container=null;
        if(request.Mode!="retire")
        {
            string kind=request.Mode=="buyback"?HostRemoteStorageOperations.ShopBuyback:
                HostRemoteStorageOperations.ShopResale;
            if(!TryObserveContainer(kind,actor,request.Location,request.TileX,request.TileY,
                requireMutex:false,requireOpen:true,out container)||container==null)
                return new(RemoteTransactionStatus.Rejected);
            if(!world.TryQuoteSell(actor,request.Mode,guestSource,request.Quantity,out int amount)||amount<0)
                return new(RemoteTransactionStatus.Rejected);
            int destination=container.FindDestinationSlot(-1);
            if(destination<0)return new(RemoteTransactionStatus.Rejected);
            var current=store.Read();
            if(current.SaveId!=saveId||restore(current) is not { } state)
                return new(RemoteTransactionStatus.Rejected);
            var covered=new HashSet<string>(StringComparer.Ordinal)
                {PlayerContainer(actor),ContainerId(container)};
            if(!TryBuildBaseline(current,player,container,out var baseline,out var observations))
                return new(RemoteTransactionStatus.Rejected);
            var geneticTime=time();
            if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
            string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
            var sourceAddress=GuestSlotAddress(actor,request.SourceIndex);
            var targetAddress=ContainerAddress(container,destination);
            if(!TryPrepareTransfer(transactionId,current,baseline,observations,covered,
                sourceAddress,targetAddress,guestSource,null,request.Quantity,geneticTime,
                out var plan,out _)||plan==null)
                return new(RemoteTransactionStatus.Rejected);
            var before=new[]{guestSource.ToExpectation()};
            var after=new[]{plan.SourceAfterQuantity==0
                ?new RemoteSlotExpectation(request.SourceIndex,null,0,null,null)
                :new RemoteSlotExpectation(request.SourceIndex,plan.SourceAfterBinding,
                    plan.SourceAfterQuantity,guestSource.Fingerprint,guestSource.StableFingerprint)};
            var mutation=new RemoteStorageHostMutation(RemoteStorageHostMutationKind.SetContainerSlot,
                destination,plan.TargetAfterBinding,guestSource.QualifiedItemId,guestSource.ItemId,
                plan.TargetAfterQuantity,guestSource.Quality,guestSource.PackedColor,amount);
            return IssueWithDriver(actor,requestId,request,requestHash,now,transactionId,
                HostRemoteStorageOperations.ShopSell,before,after,
                Array.Empty<RemoteFieldCreatedItem>(),plan.Core,
                new RemoteStorageMutationPlan(HostRemoteStorageOperations.ShopSell,saveId,
                    request.Mode,actor,container,destination,mutation,null,request.Location,
                    request.TileX,request.TileY,request.SourceIndex,sourceMaterialId,
                    sourceMaterialId,plan.OutputId,null,container.SeparateWallet,
                    state.Lifecycle.Find,CandidateFind(plan.Core,state)));
        }
        if(!world.TryQuoteSell(actor,"retire",guestSource,request.Quantity,out int retireAmount)||
            retireAmount<0)
            return new(RemoteTransactionStatus.Rejected);
        var retireCurrent=store.Read();
        if(retireCurrent.SaveId!=saveId||restore(retireCurrent) is not { } retireState)
            return new(RemoteTransactionStatus.Rejected);
        var retireCovered=new HashSet<string>(StringComparer.Ordinal){PlayerContainer(actor)};
        if(!TryBuildBaseline(retireCurrent,player,null,out var retireBaseline,out var retireObservations))
            return new(RemoteTransactionStatus.Rejected);
        var retireTime=time();
        if(retireTime==null)return new(RemoteTransactionStatus.Rejected);
        string retireTransactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var guestAddress=GuestSlotAddress(actor,request.SourceIndex);
        if(!TryPrepareConsumption(retireTransactionId,retireCurrent,retireBaseline,retireObservations,
            retireCovered,guestAddress,request.Quantity,"sale",retireTime,out var retireCore)||
            retireCore==null)
            return new(RemoteTransactionStatus.Rejected);
        var retireBefore=new[]{guestSource.ToExpectation()};
        var remaining=guestSource.Quantity-request.Quantity;
        var retireAfter=new[]{remaining==0
            ?new RemoteSlotExpectation(request.SourceIndex,null,0,null,null)
            :new RemoteSlotExpectation(request.SourceIndex,guestSource.Binding,remaining,
                guestSource.Fingerprint,guestSource.StableFingerprint)};
        var retireMutation=new RemoteStorageHostMutation(RemoteStorageHostMutationKind.ApplyWallet,
            -1,null,null,null,0,0,null,retireAmount);
        return IssueWithDriver(actor,requestId,request,requestHash,now,retireTransactionId,
            HostRemoteStorageOperations.ShopSell,retireBefore,retireAfter,
            Array.Empty<RemoteFieldCreatedItem>(),retireCore,
            new RemoteStorageMutationPlan(HostRemoteStorageOperations.ShopSell,saveId,"retire",
                actor,null,-1,retireMutation,null,request.Location,request.TileX,request.TileY,
                request.SourceIndex,sourceMaterialId,sourceMaterialId,null,null,player.SeparateWallet,
                retireState.Lifecycle.Find,CandidateFind(retireCore,retireState)));
    }

    private HostStorageRequestOutcome HandleShopBuy(long actor,string requestId,
        RemoteStorageRequest request,string requestHash,long now)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        string kind=request.Mode=="buyback"?HostRemoteStorageOperations.ShopBuyback:
            HostRemoteStorageOperations.ShopResale;
        if(!TryObserveContainer(kind,actor,request.Location,request.TileX,request.TileY,
            requireMutex:false,requireOpen:true,out var container))
            return new(RemoteTransactionStatus.Rejected);
        if(!TryValidateGuestDestination(player,request,out var guestTarget))
            return new(RemoteTransactionStatus.Rejected);
        if(!TryValidateContainerSnapshotSlot(container,request,out var containerSource)||containerSource==null)
            return new(RemoteTransactionStatus.Rejected);
        if(!TryDecodeBinding(containerSource.Binding,out var sourceMaterialId))
            return new(RemoteTransactionStatus.Rejected);
        if(!world.TryQuoteBuy(actor,request.Mode,containerSource,request.Quantity,out int amount)||
            amount<0||!world.CanPay(actor,amount))
            return new(RemoteTransactionStatus.Rejected);
        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        var covered=new HashSet<string>(StringComparer.Ordinal)
            {PlayerContainer(actor),ContainerId(container)};
        if(!TryBuildBaseline(current,player,container,out var baseline,out var observations))
            return new(RemoteTransactionStatus.Rejected);
        var geneticTime=time();
        if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var sourceAddress=ContainerAddress(container,request.ContainerSlot);
        var targetAddress=GuestSlotAddress(actor,request.DestinationIndex);
        if(!TryPrepareTransfer(transactionId,current,baseline,observations,covered,
            sourceAddress,targetAddress,containerSource,guestTarget,request.Quantity,geneticTime,
            out var plan,out _)||plan==null)
            return new(RemoteTransactionStatus.Rejected);
        var before=new[]{guestTarget?.ToExpectation()??new RemoteSlotExpectation(request.DestinationIndex,null,0,null,null)};
        var items=new List<RemoteFieldCreatedItem>();
        RemoteSlotExpectation guestAfter;
        if(guestTarget==null||guestTarget.IsEmpty)
        {
            items.Add(new RemoteFieldCreatedItem(request.DestinationIndex,containerSource.QualifiedItemId!,
                plan.TargetAfterQuantity,containerSource.Quality,containerSource.PackedColor,
                plan.TargetAfterBinding!));
            guestAfter=new RemoteSlotExpectation(request.DestinationIndex,plan.TargetAfterBinding,
                plan.TargetAfterQuantity,null,containerSource.StableFingerprint);
        }
        else
        {
            guestAfter=new RemoteSlotExpectation(request.DestinationIndex,plan.TargetAfterBinding,
                plan.TargetAfterQuantity,null,guestTarget.StableFingerprint);
        }
        bool sourceRemains=plan.SourceAfterQuantity>0;
        var mutation=new RemoteStorageHostMutation(
            sourceRemains?RemoteStorageHostMutationKind.SetContainerSlot:RemoteStorageHostMutationKind.ClearContainerSlot,
            request.ContainerSlot,plan.SourceAfterBinding,containerSource.QualifiedItemId,
            containerSource.ItemId,plan.SourceAfterQuantity,containerSource.Quality,
            containerSource.PackedColor,-amount);
        return IssueWithDriver(actor,requestId,request,requestHash,now,transactionId,
            HostRemoteStorageOperations.ShopBuy,before,new[]{guestAfter},items,plan.Core,
            new RemoteStorageMutationPlan(HostRemoteStorageOperations.ShopBuy,saveId,
                request.Mode,actor,container,request.ContainerSlot,mutation,null,request.Location,
                request.TileX,request.TileY,request.DestinationIndex,sourceMaterialId,
                sourceMaterialId,plan.OutputId,guestTarget?.Binding,container.SeparateWallet,
                state.Lifecycle.Find,CandidateFind(plan.Core,state)));
    }

    private HostStorageRequestOutcome HandleConsume(long actor,string requestId,
        RemoteStorageRequest request,string requestHash,long now,string reason)
    {
        if(!TryObservePlayer(actor,out var player))return new(RemoteTransactionStatus.Rejected);
        if(!TryValidateGuestSource(player,request,out var guestSource,out var sourceMaterialId))
            return new(RemoteTransactionStatus.Rejected);
        RemoteStorageGiftTargetSnapshot? giftTarget=null;
        if(reason=="gift")
        {
            if(player.LocationName!=request.Location||
                !RemoteFieldObservationRules.WithinRange(player,request.TileX,request.TileY,2))
                return new(RemoteTransactionStatus.Rejected);
            giftTarget=world.ObserveGiftTarget(actor,request.Location,request.TileX,request.TileY);
            if(!RemoteStorageObservationRules.ValidGiftTarget(giftTarget,request.Location,
                request.TileX,request.TileY))
                return new(RemoteTransactionStatus.Rejected);
        }
        if(reason=="drop"&&!string.IsNullOrEmpty(player.LocationName)&&
            player.LocationName!=request.Location)
            return new(RemoteTransactionStatus.Rejected);
        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)
            return new(RemoteTransactionStatus.Rejected);
        var covered=new HashSet<string>(StringComparer.Ordinal){PlayerContainer(actor)};
        if(reason=="drop")
            covered.Add(HostGroundSlotAddress.Create(request.Location,sourceMaterialId).ContainerId);
        if(!TryBuildBaseline(current,player,null,out var baseline,out var observations))
            return new(RemoteTransactionStatus.Rejected);
        var geneticTime=time();
        if(geneticTime==null)return new(RemoteTransactionStatus.Rejected);
        string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
        var guestAddress=GuestSlotAddress(actor,request.SourceIndex);
        PreparedTransaction? core;
        RemoteStorageHostMutation mutation;
        string? outputId=null;
        switch(reason)
        {
            case "food":
            case "gift":
            {
                if(!TryPrepareConsumption(transactionId,current,baseline,observations,covered,
                    guestAddress,1,reason,geneticTime,out core)||core==null)
                    return new(RemoteTransactionStatus.Rejected);
                mutation=new RemoteStorageHostMutation(RemoteStorageHostMutationKind.ConsumeEffect,
                    -1,null,guestSource.QualifiedItemId,guestSource.ItemId,0,guestSource.Quality,
                    guestSource.PackedColor,0);
                break;
            }
            case "trash":
            {
                if(request.Quantity!=guestSource.Quantity||
                    !TryPrepareDestruction(transactionId,current,baseline,observations,covered,
                        guestAddress,guestSource.QualifiedItemId!,geneticTime,out core))
                    return new(RemoteTransactionStatus.Rejected);
                mutation=new RemoteStorageHostMutation(RemoteStorageHostMutationKind.None,
                    -1,null,null,null,0,0,null,0);
                break;
            }
            default:
            {
                if(!TryPrepareGuestDrop(transactionId,request,current,baseline,observations,covered,
                    guestAddress,guestSource,sourceMaterialId,geneticTime,out core,out var groundMutation,out outputId)||
                    groundMutation==null)
                    return new(RemoteTransactionStatus.Rejected);
                mutation=groundMutation;
                break;
            }
        }
        int remaining=guestSource.Quantity-request.Quantity;
        var before=new[]{guestSource.ToExpectation()};
        var after=new[]{remaining==0
            ?new RemoteSlotExpectation(request.SourceIndex,null,0,null,null)
            :new RemoteSlotExpectation(request.SourceIndex,guestSource.Binding,remaining,
                guestSource.Fingerprint,guestSource.StableFingerprint)};
        string operation=reason switch
        {
            "food"=>HostRemoteStorageOperations.ConsumeFood,
            "gift"=>HostRemoteStorageOperations.ConsumeGift,
            "drop"=>HostRemoteStorageOperations.ConsumeDrop,
            _=>HostRemoteStorageOperations.ConsumeDestroy
        };
        return IssueWithDriver(actor,requestId,request,requestHash,now,transactionId,operation,
            before,after,Array.Empty<RemoteFieldCreatedItem>(),core,
            new RemoteStorageMutationPlan(operation,saveId,reason,actor,null,-1,mutation,
                giftTarget,request.Location,request.TileX,request.TileY,request.SourceIndex,
                sourceMaterialId,sourceMaterialId,outputId,null,player.SeparateWallet,
                state.Lifecycle.Find,CandidateFind(core,state)));
    }

    private bool TryPrepareGuestDrop(string transactionId,RemoteStorageRequest request,
        CoreSaveSnapshot current,GeneticInventorySnapshot baseline,
        IReadOnlyList<ObservedInventorySlot> observations,HashSet<string> covered,
        InventoryAddress sourceAddress,RemoteFieldSlotObservation source,string sourceMaterialId,
        GeneticTime time,out PreparedTransaction? prepared,out RemoteStorageHostMutation? mutation,
        out string? outputId)
    {
        prepared=null;mutation=null;outputId=null;
        bool partial=request.Quantity<source.Quantity;
        string targetMaterialId=partial?OutputIdFor(saveId,transactionId):sourceMaterialId;
        InventoryAddress groundAddress;
        try{groundAddress=HostGroundSlotAddress.Create(request.Location,targetMaterialId);}
        catch(ArgumentException){return false;}
        if(!world.GroundSlotAvailable(groundAddress))return false;
        string binding=EncodeBinding(targetMaterialId);
        int targetQuantity=request.Quantity;
        if(partial)
        {
            string output=OutputIdFor(saveId,transactionId);
            var intent=new BatchJointPreparation(store,restore,core.Merge).Prepare(transactionId,
                core.EffectiveRuleFingerprint!,current.Revision,baseline,sourceAddress,groundAddress,
                output,time,request.Quantity,MaxStack,MergePolicy.SameGenotype);
            if(intent==null||!ValidateIntent(current,baseline,intent,observations,covered))return false;
            prepared=intent.Core;outputId=output;binding=EncodeBinding(output);targetQuantity=request.Quantity;
        }
        mutation=new RemoteStorageHostMutation(RemoteStorageHostMutationKind.AddGround,request.TileX,
            binding,source.QualifiedItemId,source.ItemId,targetQuantity,source.Quality,
            source.PackedColor,0);
        return true;
    }

    private bool TryPrepareTransfer(string transactionId,CoreSaveSnapshot current,
        GeneticInventorySnapshot baseline,IReadOnlyList<ObservedInventorySlot> observations,
        HashSet<string> covered,InventoryAddress sourceAddress,InventoryAddress targetAddress,
        RemoteFieldSlotObservation source,RemoteFieldSlotObservation? target,int quantity,
        GeneticTime geneticTime,out TransferPlan? plan,out TargetInfo? targetInfo)
    {
        plan=null;targetInfo=null;
        if(source.IsEmpty||source.Binding==null||source.Quantity<quantity||quantity<=0||
            sourceAddress==targetAddress||!TryDecodeBinding(source.Binding,out var sourceMaterialId)||
            !RemoteStorageFingerprint.HasOnlyMaterialModData(source.QualifiedItemId!,source.Quality,
                source.PackedColor,source.StableFingerprint!))
            return false;
        var baselineSource=baseline.Slots.SingleOrDefault(slot=>slot.Address==sourceAddress);
        if(baselineSource==null||baselineSource.MaterialId!=sourceMaterialId||
            baselineSource.Quantity!=source.Quantity)return false;
        if(target!=null)
        {
            if(target.IsEmpty||target.Binding==null||target.Quantity+quantity>MaxStack||
                target.QualifiedItemId!=source.QualifiedItemId||
                target.StableFingerprint!=source.StableFingerprint||
                !TryDecodeBinding(target.Binding,out var targetMaterialId)||
                !RemoteStorageFingerprint.HasOnlyMaterialModData(target.QualifiedItemId!,
                    target.Quality,target.PackedColor,target.StableFingerprint!))
                return false;
            var baselineTarget=baseline.Slots.SingleOrDefault(slot=>slot.Address==targetAddress);
            if(baselineTarget==null||baselineTarget.MaterialId!=targetMaterialId||
                baselineTarget.Quantity!=target.Quantity)return false;
            string output=OutputIdFor(saveId,transactionId);
            var intent=new BatchJointPreparation(store,restore,core.Merge).Prepare(transactionId,
                core.EffectiveRuleFingerprint!,current.Revision,baseline,sourceAddress,targetAddress,
                output,geneticTime,null,MaxStack,MergePolicy.SameGenotype,null,quantity);
            if(intent==null||!ValidateIntent(current,baseline,intent,observations,covered))return false;
            int sourceAfter=source.Quantity-quantity;
            plan=new TransferPlan(intent.Core,sourceAfter==0?null:source.Binding,sourceAfter,
                EncodeBinding(output),target.Quantity+quantity,output,sourceMaterialId);
            targetInfo=new TargetInfo(target.QualifiedItemId,target.ItemId,target.Quality,
                targetMaterialId,target.Binding);
            return true;
        }
        if(baseline.Slots.Any(slot=>slot.Address==targetAddress))return false;
        if(quantity==source.Quantity)
        {
            plan=new TransferPlan(null,null,0,source.Binding,quantity,null,sourceMaterialId);
            targetInfo=new TargetInfo(source.QualifiedItemId,source.ItemId,source.Quality,
                sourceMaterialId,source.Binding);
            return true;
        }
        string splitOutput=OutputIdFor(saveId,transactionId);
        var splitIntent=new BatchJointPreparation(store,restore,core.Merge).Prepare(transactionId,
            core.EffectiveRuleFingerprint!,current.Revision,baseline,sourceAddress,targetAddress,
            splitOutput,geneticTime,quantity,MaxStack,MergePolicy.SameGenotype);
        if(splitIntent==null||!ValidateIntent(current,baseline,splitIntent,observations,covered))
            return false;
        plan=new TransferPlan(splitIntent.Core,source.Binding,source.Quantity-quantity,
            EncodeBinding(splitOutput),quantity,splitOutput,sourceMaterialId);
        targetInfo=new TargetInfo(source.QualifiedItemId,source.ItemId,source.Quality,
            splitOutput,EncodeBinding(splitOutput));
        return true;
    }

    private bool TryPrepareConsumption(string transactionId,CoreSaveSnapshot current,
        GeneticInventorySnapshot baseline,IReadOnlyList<ObservedInventorySlot> observations,
        HashSet<string> covered,InventoryAddress address,int quantity,string reason,
        GeneticTime time,out PreparedTransaction? prepared)
    {
        prepared=null;
        var intent=new BatchJointPreparation(store,restore,core.Merge).PrepareConsumption(
            transactionId,core.EffectiveRuleFingerprint!,current.Revision,baseline,address,
            quantity,reason,time);
        if(intent==null||!ValidateIntent(current,baseline,intent,observations,covered))return false;
        prepared=intent.Core;
        return true;
    }

    private bool TryPrepareDestruction(string transactionId,CoreSaveSnapshot current,
        GeneticInventorySnapshot baseline,IReadOnlyList<ObservedInventorySlot> observations,
        HashSet<string> covered,InventoryAddress address,string qualifiedItemId,GeneticTime time,
        out PreparedTransaction? prepared)
    {
        prepared=null;
        var intent=new MaterialDestructionPreparation(store,restore,core.Bindings).Prepare(
            core.EffectiveRuleFingerprint!,current.Revision,baseline,address,"stardew",
            qualifiedItemId,"player-trash",time);
        if(intent==null||!ValidateIntent(current,baseline,intent,observations,covered))return false;
        prepared=intent.Core;
        return true;
    }

    private bool ValidateIntent(CoreSaveSnapshot current,GeneticInventorySnapshot baseline,
        JointInventoryIntent intent,IReadOnlyList<ObservedInventorySlot> observations,
        HashSet<string> covered)
    {
        var guard=PhysicalInventoryGuard.ForPlan(baseline,intent.Inventory,observations);
        return guard!=null&&guard.Matches(current.Revision,observations,covered,adapterId)&&
            InventoryTransactionValidation.TryValidate(current,intent.Core,baseline,intent.Inventory,
                restore,out _);
    }

    private HostStorageRequestOutcome IssueWithDriver(long actor,string requestId,
        RemoteStorageRequest request,string requestHash,long now,string transactionId,
        string operation,IReadOnlyList<RemoteSlotExpectation> before,
        IReadOnlyList<RemoteSlotExpectation> after,IReadOnlyList<RemoteFieldCreatedItem> items,
        PreparedTransaction? core,RemoteStorageMutationPlan plan)
    {
        var authorization=new HostStorageAuthorization(transactionId,requestId,operation,actor,
            requestHash,Array.AsReadOnly(before.ToArray()),Array.AsReadOnly(after.ToArray()),
            Array.AsReadOnly(items.ToArray()));
        if(!authorization.Valid())return new(RemoteTransactionStatus.Rejected);
        var driver=world.CreateDriver(plan);
        if(driver==null)return new(RemoteTransactionStatus.Rejected);
        return Outcome(coordinator.IssueManaged(authorization,core,driver,now));
    }

    private static HostStorageRequestOutcome Outcome(
        (RemoteTransactionStatus Status,IRemoteManagedAuthorization? Authorization) result)
        =>result.Status==RemoteTransactionStatus.Authorized&&result.Authorization is HostStorageAuthorization auth
            ?new(RemoteTransactionStatus.Authorized,auth)
            :new(result.Status);

    private Func<string,TrackedMaterial?> CandidateFind(PreparedTransaction? core,CoreSaveState current)
    {
        if(core==null)return current.Lifecycle.Find;
        if(!CoreSaveCodec.TryDecode(core.CandidateJson,out var snapshot)||snapshot==null)
            return _=>null;
        var candidate=restore(snapshot);
        if(candidate==null)return _=>null;
        return candidate.Lifecycle.Find;
    }

    /// <summary>Host 夜间开始前结算主/迷你出货箱中的已绑定材料；原版负责实际收益与清空。</summary>
    internal bool SettleShipping(string kind,long actor,string location,int tileX,int tileY,long now)
    {
        if(kind is not (HostRemoteStorageOperations.MainShipping or HostRemoteStorageOperations.MiniShipping)||
            actor<=0||!RemoteFieldRequest.ValidLocation(location))return false;
        // 最多处理 MaxContainerSlots 个已绑定槽位；额外一次观察确认并证明循环终止（无残留材料）。
        for(int guard=0;guard<=HostRemoteStorageOperations.MaxContainerSlots;guard++)
        {
            if(!TryObserveTemporaryStorage(kind,actor,location,tileX,tileY,out var observed,out bool empty))
                return false;
            if(empty)return true;
            if(observed==null)return false;
            var container=observed.Container;var source=observed.Source;
            int slotIndex=observed.SlotIndex;string materialId=observed.MaterialId;
            var current=observed.Current;var state=observed.State;var baseline=observed.Baseline;
            var observations=observed.Observations;var covered=observed.Covered;
            var geneticTime=observed.GeneticTime;
            string seed=saveId+"|"+kind+"|"+location+"|"+tileX.ToString(CultureInfo.InvariantCulture)+
                ","+tileY.ToString(CultureInfo.InvariantCulture)+"|"+slotIndex.ToString(CultureInfo.InvariantCulture)+
                "|"+materialId+"|"+geneticTime.Tick.ToString(CultureInfo.InvariantCulture);
            string requestId=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(seed)))[..32].ToLowerInvariant();
            string requestHash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("shipping|"+seed)));
            string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
            var sourceAddress=ContainerAddress(container,slotIndex);
            if(!TryPrepareConsumption(transactionId,current,baseline,observations,covered,
                sourceAddress,source.Quantity,"shipping",geneticTime,out var core)||core==null)
                return false;
            var authorization=new HostStorageAuthorization(transactionId,requestId,
                HostRemoteStorageOperations.ShippingSettle,actor,requestHash,
                Array.AsReadOnly(Array.Empty<RemoteSlotExpectation>()),
                Array.AsReadOnly(Array.Empty<RemoteSlotExpectation>()),
                Array.AsReadOnly(Array.Empty<RemoteFieldCreatedItem>()));
            if(!authorization.Valid())return false;
            // 原版结算载荷保持等量未绑定物品；真实收益/统计由原版调度负责。
            var mutation=new RemoteStorageHostMutation(RemoteStorageHostMutationKind.SetContainerSlot,
                slotIndex,null,source.QualifiedItemId,source.ItemId,source.Quantity,source.Quality,
                source.PackedColor,0);
            var plan=new RemoteStorageMutationPlan(HostRemoteStorageOperations.ShippingSettle,
                saveId,"settle",actor,container,slotIndex,mutation,null,location,tileX,tileY,
                -1,materialId,materialId,null,null,container.SeparateWallet,state.Lifecycle.Find,
                CandidateFind(core,state));
            var driver=world.CreateDriver(plan);
            if(driver==null)return false;
            if(coordinator.ExecuteHostOnlyManaged(authorization,core,driver,now)!=
                RemoteTransactionStatus.Committed)return false;
        }
        return false;
    }

    /// <summary>商店菜单关闭/断线时终止未买回的临时回购材料；重复调用已完成则无副作用。</summary>
    internal bool ExpireBuyback(long actor,string location,int tileX,int tileY,long now)
    {
        if(actor<=0||!RemoteFieldRequest.ValidLocation(location))return false;
        // 最多处理 MaxContainerSlots 个已绑定槽位；额外一次观察确认并证明循环终止（无残留材料）。
        for(int guard=0;guard<=HostRemoteStorageOperations.MaxContainerSlots;guard++)
        {
            if(!TryObserveTemporaryStorage(HostRemoteStorageOperations.ShopBuyback,actor,location,
                tileX,tileY,out var observed,out bool empty))return false;
            if(empty)return true;
            if(observed==null)return false;
            var container=observed.Container;var source=observed.Source;
            int slotIndex=observed.SlotIndex;string materialId=observed.MaterialId;
            var current=observed.Current;var state=observed.State;var baseline=observed.Baseline;
            var observations=observed.Observations;var covered=observed.Covered;
            var geneticTime=observed.GeneticTime;
            string requestId=Guid.NewGuid().ToString("N");
            string requestHash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
                "buyback-retire|"+saveId+"|"+slotIndex.ToString(CultureInfo.InvariantCulture)+
                "|"+materialId+"|"+requestId)));
            string transactionId=HostInventoryAuthorization.TransactionIdOf(actor,requestId);
            var sourceAddress=ContainerAddress(container,slotIndex);
            if(!TryPrepareConsumption(transactionId,current,baseline,observations,covered,
                sourceAddress,source.Quantity,"buyback-expired",geneticTime,out var core)||core==null)
                return false;
            var authorization=new HostStorageAuthorization(transactionId,requestId,
                HostRemoteStorageOperations.BuybackRetire,actor,requestHash,
                Array.AsReadOnly(Array.Empty<RemoteSlotExpectation>()),
                Array.AsReadOnly(Array.Empty<RemoteSlotExpectation>()),
                Array.AsReadOnly(Array.Empty<RemoteFieldCreatedItem>()));
            if(!authorization.Valid())return false;
            var mutation=new RemoteStorageHostMutation(RemoteStorageHostMutationKind.ClearContainerSlot,
                slotIndex,null,null,null,0,0,null,0);
            var plan=new RemoteStorageMutationPlan(HostRemoteStorageOperations.BuybackRetire,
                saveId,"retire",actor,container,slotIndex,mutation,null,location,tileX,tileY,
                -1,materialId,materialId,null,null,container.SeparateWallet,state.Lifecycle.Find,
                CandidateFind(core,state));
            var driver=world.CreateDriver(plan);
            if(driver==null)return false;
            if(coordinator.ExecuteHostOnlyManaged(authorization,core,driver,now)!=
                RemoteTransactionStatus.Committed)return false;
        }
        return false;
    }

    private sealed record TemporaryStorageObservation(
        RemoteStorageContainerSnapshot Container,RemoteFieldSlotObservation Source,int SlotIndex,
        string MaterialId,CoreSaveSnapshot Current,CoreSaveState State,
        GeneticInventorySnapshot Baseline,List<ObservedInventorySlot> Observations,
        HashSet<string> Covered,GeneticTime GeneticTime);

    private bool TryObserveTemporaryStorage(string kind,long actor,string location,int tileX,int tileY,
        out TemporaryStorageObservation? observation,out bool empty)
    {
        observation=null;empty=false;
        if(!TryObserveContainer(kind,actor,location,tileX,tileY,requireMutex:false,
            requireOpen:false,out var container))return false;
        RemoteFieldSlotObservation? source=null;
        int slotIndex=-1;
        for(int i=0;i<container.Slots!.Count;i++)
        {
            var candidate=container.Slots[i];
            if(candidate is {IsEmpty:false,Binding:not null}){source=candidate;slotIndex=i;break;}
        }
        if(source==null){empty=true;return true;}
        if(!TryDecodeBinding(source.Binding,out var materialId))return false;
        var current=store.Read();
        if(current.SaveId!=saveId||restore(current) is not { } state)return false;
        var observations=new List<ObservedInventorySlot>();
        foreach(var slot in container.Slots)
        {
            if(slot==null||slot.IsEmpty||slot.Binding==null)continue;
            if(!TryDecodeBinding(slot.Binding,out _))return false;
            observations.Add(new ObservedInventorySlot(ContainerAddress(container,slot.Index),
                slot.Binding,slot.Quantity,PhysicalFingerprint:slot.Fingerprint));
        }
        var scan=InventoryScan.Scan(adapterId,current.Revision,saveId,observations,find);
        if(scan.Snapshot==null)return false;
        var covered=new HashSet<string>(StringComparer.Ordinal){ContainerId(container)};
        var geneticTime=time();
        if(geneticTime==null)return false;
        observation=new(container,source,slotIndex,materialId,current,state,scan.Snapshot,
            observations,covered,geneticTime);
        return true;
    }

    private sealed record TransferPlan(PreparedTransaction? Core,string? SourceAfterBinding,
        int SourceAfterQuantity,string? TargetAfterBinding,int TargetAfterQuantity,
        string? OutputId,string SourceMaterialId);
    private sealed record TargetInfo(string? QualifiedItemId,string? ItemId,int Quality,
        string? TargetMaterialId,string? Binding);

    private bool TryObservePlayer(long actor,out RemoteFieldPlayerSnapshot player)
    {
        var observed=world.ObservePlayer(actor);
        if(observed==null||!RemoteFieldObservationRules.ValidPlayer(observed,actor))
        {
            player=null!;
            return false;
        }
        player=observed;
        return true;
    }

    private bool TryObserveContainer(string kind,long actor,string location,int tileX,int tileY,
        bool requireMutex,bool requireOpen,out RemoteStorageContainerSnapshot container)
    {
        var snapshot=world.ObserveContainer(kind,actor,location,tileX,tileY);
        if(!RemoteStorageObservationRules.ValidContainer(snapshot,kind,location,tileX,tileY,
            requireMutex,requireOpen))
        {
            container=null!;
            return false;
        }
        container=snapshot!;
        return true;
    }

    private bool TryBuildBaseline(CoreSaveSnapshot current,RemoteFieldPlayerSnapshot? player,
        RemoteStorageContainerSnapshot? container,out GeneticInventorySnapshot baseline,
        out List<ObservedInventorySlot> observations)
    {
        baseline=null!;
        observations=new List<ObservedInventorySlot>();
        if(player!=null)
        {
            foreach(var slot in player.Slots)
            {
                if(slot==null||slot.IsEmpty||slot.Binding==null)continue;
                if(!TryDecodeBinding(slot.Binding,out _))return false;
                observations.Add(new ObservedInventorySlot(GuestSlotAddress(player.Actor,slot.Index),
                    slot.Binding,slot.Quantity,PhysicalFingerprint:slot.Fingerprint));
            }
        }
        if(container!=null)
        {
            foreach(var slot in container.Slots!)
            {
                if(slot==null||slot.IsEmpty||slot.Binding==null)continue;
                if(!TryDecodeBinding(slot.Binding,out _))return false;
                observations.Add(new ObservedInventorySlot(ContainerAddress(container,slot.Index),
                    slot.Binding,slot.Quantity,PhysicalFingerprint:slot.Fingerprint));
            }
        }
        var scan=InventoryScan.Scan(adapterId,current.Revision,saveId,observations,find);
        if(scan.Snapshot==null)return false;
        baseline=scan.Snapshot;
        return true;
    }

    private bool TryValidateGuestSource(RemoteFieldPlayerSnapshot player,RemoteStorageRequest request,
        out RemoteFieldSlotObservation slot,out string materialId)
    {
        slot=null!;materialId="";
        var actual=player.FindSlot(request.SourceIndex);
        if(actual==null||!actual.Valid()||actual.IsEmpty||actual.Binding!=request.SourceBinding||
            actual.Quantity!=request.SourceQuantity||actual.Fingerprint!=request.SourceFingerprint||
            !TryDecodeBinding(actual.Binding,out materialId))return false;
        slot=actual;
        return true;
    }

    private bool TryValidateGuestDestination(RemoteFieldPlayerSnapshot player,RemoteStorageRequest request,
        out RemoteFieldSlotObservation? slot)
    {
        slot=null;
        var actual=player.FindSlot(request.DestinationIndex);
        if(actual==null||!actual.Valid())return false;
        if(request.DestinationQuantity==0)
            return actual.IsEmpty;
        if(actual.IsEmpty||actual.Binding!=request.DestinationBinding||
            actual.Quantity!=request.DestinationQuantity||
            actual.Fingerprint!=request.DestinationFingerprint||
            !TryDecodeBinding(actual.Binding,out _))return false;
        slot=actual;
        return true;
    }

    private bool TryValidateContainerSnapshotSlot(RemoteStorageContainerSnapshot container,
        RemoteStorageRequest request,out RemoteFieldSlotObservation? slot)
    {
        slot=null;
        if(request.ContainerQuantity==0)return false;
        var actual=container.Slot(request.ContainerSlot);
        if(actual==null||!actual.ValidContainer(container.Capacity)||actual.IsEmpty||
            actual.Binding!=request.ContainerBinding||
            actual.Quantity!=request.ContainerQuantity||actual.Fingerprint!=request.ContainerFingerprint||
            !TryDecodeBinding(actual.Binding,out _))return false;
        slot=actual;
        return true;
    }

    private static bool IsContainerSlotEmpty(RemoteStorageContainerSnapshot container,int index)
    {
        if(index<0||index>container.Slots!.Count||index>=container.Capacity)return false;
        if(index==container.Slots.Count)return true;
        var slot=container.Slots[index];
        return slot!=null&&slot.IsEmpty;
    }

    private bool TryDecodeBinding(string? raw,out string materialId)
    {
        materialId="";
        if(!RemoteFieldRequest.CanonicalBinding(raw)||
            !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null||
            binding.SaveId!=saveId||string.IsNullOrWhiteSpace(binding.MaterialId))return false;
        materialId=binding.MaterialId;
        return true;
    }

    private string EncodeBinding(string materialId)
        =>MaterialBindingCodec.Encode(new(1,saveId,materialId));

    private string PlayerContainer(long actor)
        =>"player:"+actor.ToString(CultureInfo.InvariantCulture);

    private InventoryAddress GuestSlotAddress(long actor,int index)
        =>new(adapterId,PlayerContainer(actor),index.ToString(CultureInfo.InvariantCulture));

    private string ContainerId(RemoteStorageContainerSnapshot container)
        =>"storage:"+container.Kind+":"+container.Owner.ToString(CultureInfo.InvariantCulture)+":"+
            Uri.EscapeDataString(container.Location)+":"+
            container.TileX.ToString(CultureInfo.InvariantCulture)+","+
            container.TileY.ToString(CultureInfo.InvariantCulture);

    private InventoryAddress ContainerAddress(RemoteStorageContainerSnapshot container,int index)
        =>new(adapterId,ContainerId(container),index.ToString(CultureInfo.InvariantCulture));
}
