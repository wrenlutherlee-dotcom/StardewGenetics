using System.Globalization;
using StardewModdingAPI;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewValley;
using StardewValley.SpecialOrders;
using StardewValley.SpecialOrders.Objectives;

namespace StardewGenetics.Host;

/// <summary>
/// Alpha R6 育种委托权威交付服务：复用既有 Host 联合事务、材料身份与库存扫描，
/// 普通委托直接精确消耗；特别订单将材料拆分/整体移入原版 donatedItems 托管并在完成后精确消耗。
/// 不创建第二材料副本、独立订单仓库或通用任务引擎。
/// </summary>
internal sealed class HostCommissionService
{
    internal const string InventoryAdapterId="stardew.inventory";
    internal const int MaximumDonatedSlots=64;

    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly HostJointTransactionExecutor executor;
    private readonly byte[] secret;
    private readonly Farmer player;
    private bool blocked;

    internal HostCommissionService(GeneticsCore core,HostSaveSession session,
        HostJointTransactionExecutor executor,byte[] secret,Farmer player)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        this.executor=executor??throw new ArgumentNullException(nameof(executor));
        this.secret=secret??throw new ArgumentNullException(nameof(secret));
        this.player=player??throw new ArgumentNullException(nameof(player));
        if(secret.Length<32||!Context.IsMainPlayer||!ReferenceEquals(player,Game1.player)||
            string.IsNullOrWhiteSpace(session.Store.Read().SaveId))
            blocked=true;
    }

    private bool Available=>!blocked&&Context.IsMainPlayer&&Context.IsWorldReady&&
        ReferenceEquals(Game1.player,player)&&session.CanBeginTransaction&&Context.ScreenId==0&&
        !Context.IsMultiplayer;

    private CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
        core.TryRestoreSave(snapshot.SaveId,snapshot,out var state)?state:null;

    private static HostCommissionConsumeResult RejectConsume(string code,HostOperationStatus status=HostOperationStatus.Rejected)=>
        new(status,code);

    private static HostCommissionDepositResult RejectDeposit(string code,HostOperationStatus status=HostOperationStatus.Rejected)=>
        new(status,code);

    private static HostCommissionEscrowResult RejectEscrow(string code,HostOperationStatus status=HostOperationStatus.Rejected)=>
        new(status,code);

    private static bool ValidRequestId(string? value)=>!string.IsNullOrWhiteSpace(value)&&value.Length<=200;

    private static bool ValidMaterialId(string? value)=>!string.IsNullOrWhiteSpace(value)&&value.Length<=256;

    private bool ValidPlayerSlot(int index)=>index>=0&&index<player.Items.Count;

    private bool ValidateBoundSource(int sourceSlot,int expectedStack,string expectedMaterialId,int quantity,
        out Item? item,out string? errorCode)
    {
        item=null;
        errorCode=null;
        if(!ValidPlayerSlot(sourceSlot)||quantity<=0||expectedStack<=0||quantity>expectedStack||
            !ValidMaterialId(expectedMaterialId))
        {
            errorCode="host.commission.invalid_request";
            return false;
        }
        item=player.Items[sourceSlot];
        if(item==null||item.Stack!=expectedStack||quantity>item.Stack)
        {
            errorCode="host.commission.source_changed";
            return false;
        }
        if(!SmapiBatchHook.IsManaged(item)||item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var rawBinding)||
            !MaterialBindingCodec.TryDecode(rawBinding,out var binding)||binding==null)
        {
            errorCode="host.commission.unbound_material";
            return false;
        }
        try
        {
            var snapshot=session.Store.Read();
            if(!string.Equals(binding.SaveId,snapshot.SaveId,StringComparison.Ordinal))
            {
                errorCode="host.commission.foreign_save";
                return false;
            }
            var state=Restore(snapshot);
            if(state==null)
            {
                errorCode="host.commission.core_unavailable";
                return false;
            }
            var material=state.Lifecycle.Find(binding.MaterialId);
            if(material==null||material.State!="core.active"||material.Quantity!=item.Stack||
                material.Record.MaterialId!=binding.MaterialId||material.Record.Material.Kind!=GeneticMaterialKind.Individual)
            {
                errorCode="host.commission.material_changed";
                return false;
            }
            if(!string.Equals(binding.MaterialId,expectedMaterialId,StringComparison.Ordinal))
            {
                errorCode="host.commission.material_mismatch";
                return false;
            }
            var lookup=HostMaterialEntityLookupLogic.ResolveItem(rawBinding,item.QualifiedItemId,item.Stack,
                snapshot.SaveId,core.Bindings,state.Lifecycle.Find);
            if(!lookup.Resolved||lookup.Material==null)
            {
                errorCode="host.commission.mapping_invalid";
                return false;
            }
            return true;
        }
        catch(Exception)
        {
            session.BlockTransactions();
            blocked=true;
            errorCode="host.commission.internal_error";
            return false;
        }
    }

    internal HostCommissionConsumeResult ConsumeCommissionMaterial(HostCommissionConsumeRequest? request)
    {
        if(request==null||!ValidRequestId(request.RequestId))
            return RejectConsume("host.commission.invalid_request",HostOperationStatus.InvalidRequest);
        if(!Available)return RejectConsume("host.commission.unavailable",HostOperationStatus.Unavailable);
        if(!ValidateBoundSource(request.SourceSlot,request.ExpectedSourceStack,request.ExpectedMaterialId,
            request.Quantity,out var item,out var error))
            return RejectConsume(error!);
        try
        {
            var slot=SmapiPhysicalItemSlot.Player(player,request.SourceSlot,()=>Available);
            var status=executor.ExecuteConsumptionAt(player,slot,item!,request.Quantity,"commission",secret);
            if(status==JointCommitStatus.RecoveryRequired)
            {
                session.BlockTransactions();
                blocked=true;
                return RejectConsume("host.commission.recovery_required",HostOperationStatus.RecoveryRequired);
            }
            if(status!=JointCommitStatus.Committed)
                return RejectConsume("host.commission.consume_rejected");
            int remaining=request.SourceSlot<player.Items.Count&&ReferenceEquals(player.Items[request.SourceSlot],item)
                ?item!.Stack
                :0;
            return new(HostOperationStatus.Completed,null,request.Quantity,request.ExpectedMaterialId,remaining);
        }
        catch(Exception)
        {
            session.BlockTransactions();
            blocked=true;
            return RejectConsume("host.commission.recovery_required",HostOperationStatus.RecoveryRequired);
        }
    }

    internal HostCommissionDepositResult DepositCommissionToSpecialOrder(HostCommissionDepositRequest? request)
    {
        if(request==null||!ValidRequestId(request.RequestId)||!ValidMaterialId(request.ExpectedMaterialId)||
            string.IsNullOrWhiteSpace(request.OrderKey))
            return RejectDeposit("host.commission.invalid_request",HostOperationStatus.InvalidRequest);
        if(!Available)return RejectDeposit("host.commission.unavailable",HostOperationStatus.Unavailable);
        if(!ValidateBoundSource(request.SourceSlot,request.ExpectedSourceStack,request.ExpectedMaterialId,
            request.Quantity,out var item,out var error))
            return RejectDeposit(error!);
        var order=FindOrder(request.OrderKey,request.GenerationSeed,SpecialOrderStatus.InProgress);
        if(order?.donatedItems==null||order.objectives==null||
            !order.objectives.Any(objective=>objective is DonateObjective))
            return RejectDeposit("host.commission.order_unavailable");
        int slotIndex=FindDonatedSlot(order);
        if(slotIndex<0)return RejectDeposit("host.commission.order_full");
        if(request.Quantity==item!.Stack)
        {
            var move=MovePlayerStackToDonated(order,request.SourceSlot,slotIndex,item,request.ExpectedMaterialId);
            if(move==JointCommitStatus.RecoveryRequired)
            {
                session.BlockTransactions();
                blocked=true;
                return RejectDeposit("host.commission.recovery_required",HostOperationStatus.RecoveryRequired);
            }
            if(move!=JointCommitStatus.Committed)return RejectDeposit("host.commission.deposit_move_rejected");
            return new(HostOperationStatus.Completed,null,request.Quantity,request.ExpectedMaterialId,0,slotIndex);
        }
        int splitSlot=FindEmptyPlayerSlot(request.SourceSlot);
        if(splitSlot<0)return RejectDeposit("host.commission.inventory_full");
        try
        {
            var source=SmapiPhysicalItemSlot.Player(player,request.SourceSlot,()=>Available);
            var target=SmapiPhysicalItemSlot.Player(player,splitSlot,()=>Available);
            var splitStatus=executor.ExecuteTransfer(player,source,target,request.Quantity,
                StardewGenetics.Core.Materials.MergePolicy.SameGenotype,secret);
            if(splitStatus==JointCommitStatus.RecoveryRequired)
            {
                session.BlockTransactions();
                blocked=true;
                return RejectDeposit("host.commission.recovery_required",HostOperationStatus.RecoveryRequired);
            }
            if(splitStatus!=JointCommitStatus.Committed)
                return RejectDeposit("host.commission.split_rejected");
            if(player.Items[splitSlot] is not Item deposited||deposited.Stack!=request.Quantity||
                !deposited.modData.TryGetValue(SmapiMaterialBinding.Key,out var rawBinding)||
                !MaterialBindingCodec.TryDecode(rawBinding,out var binding)||binding==null)
            {
                session.BlockTransactions();
                blocked=true;
                return RejectDeposit("host.commission.split_invalid",HostOperationStatus.RecoveryRequired);
            }
            var move=MovePlayerStackToDonated(order,splitSlot,slotIndex,deposited,binding.MaterialId);
            if(move==JointCommitStatus.RecoveryRequired)
            {
                session.BlockTransactions();
                blocked=true;
                return RejectDeposit("host.commission.recovery_required",HostOperationStatus.RecoveryRequired);
            }
            if(move!=JointCommitStatus.Committed)
                return RejectDeposit("host.commission.deposit_move_rejected");
            int remaining=request.SourceSlot<player.Items.Count&&
                ReferenceEquals(player.Items[request.SourceSlot],item!)
                ?item!.Stack
                :0;
            return new(HostOperationStatus.Completed,null,request.Quantity,binding.MaterialId,remaining,slotIndex);
        }
        catch(Exception)
        {
            session.BlockTransactions();
            blocked=true;
            return RejectDeposit("host.commission.recovery_required",HostOperationStatus.RecoveryRequired);
        }
    }

    private SpecialOrder? FindOrder(string orderKey,int generationSeed,SpecialOrderStatus status)
    {
        var team=Game1.player?.team;
        if(team?.specialOrders==null)return null;
        foreach(var order in team.specialOrders)
        {
            if(order==null||order.questState.Value!=status)continue;
            if(order.generationSeed.Value!=generationSeed)continue;
            if(!string.Equals(order.questKey.Value,orderKey,StringComparison.Ordinal))continue;
            return order;
        }
        return null;
    }

    private bool OrderAvailable(SpecialOrder order,SpecialOrderStatus status)=>Available&&
        ReferenceEquals(Game1.player?.team,player.team)&&
        Game1.player!.team.specialOrders.Any(candidate=>ReferenceEquals(candidate,order))&&
        order.questState.Value==status;

    private bool OrderAvailable(SpecialOrder order)=>OrderAvailable(order,SpecialOrderStatus.InProgress);

    private int FindDonatedSlot(SpecialOrder order)
    {
        if(order.donatedItems.Count>=MaximumDonatedSlots)return -1;
        for(int index=0;index<order.donatedItems.Count;index++)
            if(order.donatedItems[index]==null)return index;
        return order.donatedItems.Count;
    }

    private int FindEmptyPlayerSlot(int excluded)
    {
        for(int index=0;index<player.Items.Count;index++)
            if(index!=excluded&&player.Items[index]==null)return index;
        return -1;
    }

    private JointCommitStatus MovePlayerStackToDonated(SpecialOrder order,int playerIndex,int donatedIndex,
        Item item,string expectedMaterialId)
    {
        if(!OrderAvailable(order)||playerIndex<0||playerIndex>=player.Items.Count||
            !ReferenceEquals(player.Items[playerIndex],item)||item.Stack<=0)
            return JointCommitStatus.Rejected;
        if(donatedIndex<0||donatedIndex>order.donatedItems.Count||
            (donatedIndex<order.donatedItems.Count&&order.donatedItems[donatedIndex]!=null))
            return JointCommitStatus.Rejected;
        int quantity=item.Stack;
        string fingerprint=SmapiItemFingerprint.Compute(item);
        string stable=SmapiItemFingerprint.Compute(item,true);
        string? bindingRaw=item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)?raw:null;
        if(string.IsNullOrWhiteSpace(bindingRaw)||string.IsNullOrWhiteSpace(fingerprint)||
            string.IsNullOrWhiteSpace(stable))return JointCommitStatus.Rejected;
        var snapshot=session.Store.Read();
        var state=Restore(snapshot);
        if(state==null)return JointCommitStatus.Rejected;
        var material=state.Lifecycle.Find(expectedMaterialId);
        if(material==null||material.State!="core.active"||material.Quantity!=quantity)
            return JointCommitStatus.Rejected;
        bool Matches(Item actual)=>ReferenceEquals(actual,item)&&actual.Stack==quantity&&
            SmapiItemFingerprint.Compute(actual)==fingerprint&&
            SmapiItemFingerprint.Compute(actual,true)==stable&&
            actual.modData.TryGetValue(SmapiMaterialBinding.Key,out var current)&&current==bindingRaw;
        bool SourceAvailable()=>OrderAvailable(order)&&playerIndex<player.Items.Count;
        Item? ReadSource()=>player.Items[playerIndex];
        void WriteSource(Item? value)=>player.Items[playerIndex]=value;
        var destination=HostExactEmptySlotWrite<Item>.ReserveList(item,order.donatedItems,donatedIndex,
            allowAppend:true,available:()=>OrderAvailable(order)&&ReferenceEquals(Game1.player?.team,player.team),
            matches:Matches);
        if(destination==null)return JointCommitStatus.Rejected;
        bool Verify()
        {
            if(!OrderAvailable(order)||playerIndex>=player.Items.Count||player.Items[playerIndex]!=null)
                return false;
            if(donatedIndex>=order.donatedItems.Count||!ReferenceEquals(order.donatedItems[donatedIndex],item)||
                !Matches(item))return false;
            var verifySnapshot=session.Store.Read();
            if(verifySnapshot.Revision!=snapshot.Revision)return false;
            var verifyState=Restore(verifySnapshot);
            if(verifyState==null)return false;
            var verifyMaterial=verifyState.Lifecycle.Find(expectedMaterialId);
            return verifyMaterial!=null&&verifyMaterial.State=="core.active"&&verifyMaterial.Quantity==quantity;
        }
        var status=HostExactSlotTransfer.Move(item,SourceAvailable,ReadSource,WriteSource,Matches,
            destination,Verify);
        return status==PlayerSlotWriteStatus.Applied?JointCommitStatus.Committed:
            status==PlayerSlotWriteStatus.RecoveryRequired?JointCommitStatus.RecoveryRequired:
            JointCommitStatus.Rejected;
    }

    internal HostCommissionEscrowResult ConsumeCompletedSpecialOrderEscrow(HostCommissionEscrowRequest? request)
    {
        if(request==null||string.IsNullOrWhiteSpace(request.OrderKey))
            return RejectEscrow("host.commission.invalid_request",HostOperationStatus.InvalidRequest);
        if(!Available)return RejectEscrow("host.commission.unavailable",HostOperationStatus.Unavailable);
        var order=FindOrder(request.OrderKey,request.GenerationSeed,SpecialOrderStatus.Complete);
        if(order?.donatedItems==null)return RejectEscrow("host.commission.order_unavailable");
        var pending=new List<(int Index,Item Item)>();
        for(int index=0;index<order.donatedItems.Count;index++)
        {
            var item=order.donatedItems[index];
            if(item!=null)pending.Add((index,item));
        }
        if(pending.Count==0)return new(HostOperationStatus.Completed);
        // 当前实现复用既有玩家背包联合事务完成精确消耗；先确认至少存在一个可复用空槽，
        // 避免在背包已满时对托管堆叠执行昂贵的核心状态恢复/身份校验。
        if(FindEmptyPlayerSlot(-1)<0)
            return new(HostOperationStatus.Rejected,"host.commission.inventory_full");
        if(pending.Any(entry=>!SmapiBatchHook.IsManaged(entry.Item)||entry.Item.Stack<=0))
            return RejectEscrow("host.commission.escrow_invalid");
        try
        {
            foreach(var (index,item) in pending)
            {
                if(!ReferenceEquals(order.donatedItems[index],item)||!ValidateEscrowItem(item,out _))
                    return blocked
                        ?RejectEscrow("host.commission.recovery_required",HostOperationStatus.RecoveryRequired)
                        :RejectEscrow("host.commission.escrow_invalid");
            }
            int consumedStacks=0,consumedQuantity=0;
            foreach(var (index,item) in pending)
            {
                if(!ReferenceEquals(order.donatedItems[index],item)||item.Stack<=0)
                    return RejectEscrow("host.commission.escrow_invalid");
                int playerSlot=FindEmptyPlayerSlot(-1);
                if(playerSlot<0)
                    return new(HostOperationStatus.Rejected,"host.commission.inventory_full",consumedStacks,consumedQuantity);
                var staged=MoveDonatedToPlayer(order,index,playerSlot,item);
                if(staged==JointCommitStatus.RecoveryRequired)
                {
                    session.BlockTransactions();
                    blocked=true;
                    return new(HostOperationStatus.RecoveryRequired,"host.commission.recovery_required",
                        consumedStacks,consumedQuantity);
                }
                if(staged!=JointCommitStatus.Committed)
                    return new(HostOperationStatus.Rejected,"host.commission.escrow_stage_rejected",
                        consumedStacks,consumedQuantity);
                int quantity=item.Stack;
                var consumeStatus=executor.ExecuteConsumptionAt(player,
                    SmapiPhysicalItemSlot.Player(player,playerSlot,()=>Available),item,quantity,"commission",secret);
                if(consumeStatus==JointCommitStatus.Committed)
                {
                    consumedStacks++;
                    consumedQuantity=checked(consumedQuantity+quantity);
                    continue;
                }
                if(consumeStatus==JointCommitStatus.RecoveryRequired)
                {
                    session.BlockTransactions();
                    blocked=true;
                    return new(HostOperationStatus.RecoveryRequired,"host.commission.recovery_required",
                        consumedStacks,consumedQuantity);
                }
                var restore=MovePlayerToDonated(order,playerSlot,index,item);
                if(restore!=JointCommitStatus.Committed)
                {
                    // 消费未提交但托管返还未能证明完成：不能放行奖励或让物品脱离托管，
                    // 必须阻塞并等待读档/恢复，避免出现已消耗判定不一致或免费保留材料。
                    session.BlockTransactions();
                    blocked=true;
                    return new(HostOperationStatus.RecoveryRequired,"host.commission.recovery_required",
                        consumedStacks,consumedQuantity);
                }
                return new(HostOperationStatus.Rejected,"host.commission.escrow_consume_rejected",
                    consumedStacks,consumedQuantity);
            }
            return new(HostOperationStatus.Completed,null,consumedStacks,consumedQuantity);
        }
        catch(Exception)
        {
            session.BlockTransactions();
            blocked=true;
            return new(HostOperationStatus.RecoveryRequired,"host.commission.recovery_required");
        }
    }

    private bool ValidateEscrowItem(Item item,out string materialId)
    {
        materialId=string.Empty;
        if(!SmapiBatchHook.IsManaged(item)||item.modData.ContainsKey(SmapiInheritanceCarrierBinding.Key)||
            !item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)||
            !MaterialBindingCodec.TryDecode(raw,out var binding)||binding==null)
            return false;
        try
        {
            var snapshot=session.Store.Read();
            if(!string.Equals(binding.SaveId,snapshot.SaveId,StringComparison.Ordinal))return false;
            var state=Restore(snapshot);
            if(state==null)return false;
            var material=state.Lifecycle.Find(binding.MaterialId);
            if(material==null||material.State!="core.active"||material.Quantity!=item.Stack||
                material.Record.MaterialId!=binding.MaterialId||
                material.Record.Material.Kind!=GeneticMaterialKind.Individual)return false;
            var lookup=HostMaterialEntityLookupLogic.ResolveItem(raw,item.QualifiedItemId,item.Stack,
                snapshot.SaveId,core.Bindings,state.Lifecycle.Find);
            if(!lookup.Resolved)return false;
            materialId=binding.MaterialId;
            return true;
        }
        catch(Exception)
        {
            session.BlockTransactions();
            blocked=true;
            return false;
        }
    }

    private JointCommitStatus MoveDonatedToPlayer(SpecialOrder order,int donatedIndex,int playerIndex,Item item)
    {
        if(!OrderAvailable(order,SpecialOrderStatus.Complete)||donatedIndex<0||donatedIndex>=order.donatedItems.Count||
            !ReferenceEquals(order.donatedItems[donatedIndex],item)||playerIndex<0||
            playerIndex>=player.Items.Count||player.Items[playerIndex]!=null)return JointCommitStatus.Rejected;
        int quantity=item.Stack;
        string fingerprint=SmapiItemFingerprint.Compute(item);
        bool Matches(Item actual)=>ReferenceEquals(actual,item)&&actual.Stack==quantity&&
            SmapiItemFingerprint.Compute(actual)==fingerprint;
        bool SourceAvailable()=>OrderAvailable(order,SpecialOrderStatus.Complete)&&donatedIndex<order.donatedItems.Count;
        Item? ReadSource()=>order.donatedItems[donatedIndex];
        void WriteSource(Item? value)=>order.donatedItems[donatedIndex]=value!;
        bool PlayerAvailable()=>OrderAvailable(order,SpecialOrderStatus.Complete)&&playerIndex>=0&&playerIndex<player.Items.Count;
        var destination=new HostExactEmptySlotWrite<Item>(item,PlayerAvailable,
            ()=>player.Items[playerIndex],value=>player.Items[playerIndex]=value!,Matches,()=>Available);
        if(!destination.IsReady())return JointCommitStatus.Rejected;
        bool Verify()=>OrderAvailable(order,SpecialOrderStatus.Complete)&&donatedIndex<order.donatedItems.Count&&
            order.donatedItems[donatedIndex]==null&&playerIndex>=0&&playerIndex<player.Items.Count&&
            ReferenceEquals(player.Items[playerIndex],item)&&Matches(item);
        var status=HostExactSlotTransfer.Move(item,SourceAvailable,ReadSource,WriteSource,Matches,
            destination,Verify);
        return status==PlayerSlotWriteStatus.Applied?JointCommitStatus.Committed:
            status==PlayerSlotWriteStatus.RecoveryRequired?JointCommitStatus.RecoveryRequired:
            JointCommitStatus.Rejected;
    }

    private JointCommitStatus MovePlayerToDonated(SpecialOrder order,int playerIndex,int donatedIndex,Item item)
    {
        if(!OrderAvailable(order,SpecialOrderStatus.Complete)||playerIndex<0||playerIndex>=player.Items.Count||
            !ReferenceEquals(player.Items[playerIndex],item))return JointCommitStatus.Rejected;
        if(donatedIndex<0||donatedIndex>order.donatedItems.Count||
            (donatedIndex<order.donatedItems.Count&&order.donatedItems[donatedIndex]!=null))
            return JointCommitStatus.Rejected;
        int quantity=item.Stack;
        string fingerprint=SmapiItemFingerprint.Compute(item);
        bool Matches(Item actual)=>ReferenceEquals(actual,item)&&actual.Stack==quantity&&
            SmapiItemFingerprint.Compute(actual)==fingerprint;
        bool SourceAvailable()=>OrderAvailable(order,SpecialOrderStatus.Complete)&&playerIndex<player.Items.Count;
        Item? ReadSource()=>player.Items[playerIndex];
        void WriteSource(Item? value)=>player.Items[playerIndex]=value;
        var destination=HostExactEmptySlotWrite<Item>.ReserveList(item,order.donatedItems,donatedIndex,
            allowAppend:true,available:()=>OrderAvailable(order,SpecialOrderStatus.Complete)&&
                ReferenceEquals(Game1.player?.team,player.team),
            matches:Matches);
        if(destination==null)return JointCommitStatus.Rejected;
        bool Verify()=>OrderAvailable(order,SpecialOrderStatus.Complete)&&playerIndex<player.Items.Count&&player.Items[playerIndex]==null&&
            donatedIndex<order.donatedItems.Count&&ReferenceEquals(order.donatedItems[donatedIndex],item)&&
            Matches(item);
        var status=HostExactSlotTransfer.Move(item,SourceAvailable,ReadSource,WriteSource,Matches,
            destination,Verify);
        return status==PlayerSlotWriteStatus.Applied?JointCommitStatus.Committed:
            status==PlayerSlotWriteStatus.RecoveryRequired?JointCommitStatus.RecoveryRequired:
            JointCommitStatus.Rejected;
    }
}
