using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>所属客机受控存储执行器的最小库存抽象；只操作本机玩家背包槽位与本地原版副作用。</summary>
internal interface IRemoteStorageInventoryStore<TItem> where TItem:class
{
    bool SessionValid();
    bool InRange(int index);
    TItem? Read(int index);
    void Write(int index,TItem? item);
    bool IsSupportedItem(TItem item);
    bool IsOnlyAt(TItem item,int index);
    bool IsDetached(TItem item);
    int Quantity(TItem item);
    void SetQuantity(TItem item,int quantity);
    string? Binding(TItem item);
    void SetBinding(TItem item,string? binding);
    string Fingerprint(TItem item);
    string StableFingerprint(TItem item);
    TItem? CreateItem(string qualifiedItemId,int quantity,int quality,uint? packedColor);
    bool ApplyOriginalEffect(string operation);
}

/// <summary>
/// 所属客机容器转移/商店/出货/消耗受控执行器：仅按 Host 授权修改自身真实背包槽位，
/// 并仅在成功时兑现一次原版副作用；不决定材料身份、数量、金额或最终裁决。
/// </summary>
internal static class HostRemoteStorageExecution
{
    internal static RemoteExecutionOutcome Execute<TItem>(HostStorageAuthorization? authorization,
        long localActor,IRemoteStorageInventoryStore<TItem>? store) where TItem:class
    {
        if(authorization==null||store==null||localActor<=0||
            !authorization.Valid()||authorization.Actor!=localActor)
            return RemoteExecutionOutcome.NotExecuted();
        if(HostRemoteStorageOperations.HostOnly(authorization.Operation)||authorization.Before.Count==0)
            return RemoteExecutionOutcome.NotExecuted();
        try
        {
            if(!store.SessionValid())return RemoteExecutionOutcome.NotExecuted();
            return ExecuteSlot(authorization,store);
        }
        catch
        {
            return RemoteExecutionOutcome.Indeterminate();
        }
    }

    private static RemoteExecutionOutcome ExecuteSlot<TItem>(HostStorageAuthorization authorization,
        IRemoteStorageInventoryStore<TItem> store) where TItem:class
    {
        var beforeSlot=authorization.Before[0];
        var afterSlot=authorization.After[0];
        int index=beforeSlot.Index;
        if(!SessionOk(store,index))return RemoteExecutionOutcome.NotExecuted();
        var item=store.Read(index);
        if(beforeSlot.Quantity==0)
        {
            if(item!=null||authorization.Items.Count!=1)return RemoteExecutionOutcome.NotExecuted();
            return CreateSlot(authorization,store,index,afterSlot,authorization.Items[0]);
        }
        if(item==null||!MatchesBeforeSlot(store,item,beforeSlot))
            return RemoteExecutionOutcome.NotExecuted();
        return ChangeSlot(authorization,store,index,item,beforeSlot,afterSlot);
    }

    private static RemoteExecutionOutcome CreateSlot<TItem>(HostStorageAuthorization authorization,
        IRemoteStorageInventoryStore<TItem> store,int index,RemoteSlotExpectation afterSlot,
        RemoteFieldCreatedItem spec) where TItem:class
    {
        if(spec.Index!=index||spec.Binding!=afterSlot.Binding||spec.Quantity!=afterSlot.Quantity||
            RemoteFieldStableFingerprint.ComputeItem(spec.QualifiedItemId,spec.Quality,spec.PackedColor)!=
                afterSlot.StableFingerprint)
            return RemoteExecutionOutcome.NotExecuted();
        var created=store.CreateItem(spec.QualifiedItemId,spec.Quantity,spec.Quality,spec.PackedColor);
        if(created==null||!store.IsSupportedItem(created)||!store.IsDetached(created)||
            store.Quantity(created)!=spec.Quantity||store.Binding(created)!=null)
            return RemoteExecutionOutcome.NotExecuted();
        store.SetBinding(created,spec.Binding);
        if(store.Binding(created)!=spec.Binding||store.Quantity(created)!=afterSlot.Quantity||
            store.StableFingerprint(created)!=afterSlot.StableFingerprint||
            string.IsNullOrEmpty(store.Fingerprint(created))||!store.IsDetached(created))
            return RemoteExecutionOutcome.NotExecuted();
        if(afterSlot.Fingerprint!=null&&store.Fingerprint(created)!=afterSlot.Fingerprint)
            return RemoteExecutionOutcome.NotExecuted();
        bool Available()=>SessionOk(store,index);
        bool Matches(TItem value)=>ReferenceEquals(value,created)&&store.Quantity(value)==afterSlot.Quantity&&
            store.Binding(value)==afterSlot.Binding&&
            store.StableFingerprint(value)==afterSlot.StableFingerprint;
        var write=new HostExactEmptySlotWrite<TItem>(created,Available,
            ()=>store.Read(index),value=>store.Write(index,value),Matches,
            ()=>SessionOk(store,index)&&store.Read(index)==null&&store.IsDetached(created));
        if(!write.IsReady())return RemoteExecutionOutcome.NotExecuted();
        int[] indices={index};
        var verify=new HostSlotMutation(()=>VerifyAfter(authorization,store,indices),()=>true);
        var status=HostSlotMutationBatch.Apply(new[]{write.Mutation,verify});
        if(status==PlayerSlotWriteStatus.Applied)
            return Complete(authorization,store,indices);
        if(RestoredBefore(authorization,store,indices))return RemoteExecutionOutcome.NotExecuted();
        return RemoteExecutionOutcome.Indeterminate();
    }

    private static RemoteExecutionOutcome ChangeSlot<TItem>(HostStorageAuthorization authorization,
        IRemoteStorageInventoryStore<TItem> store,int index,TItem item,
        RemoteSlotExpectation beforeSlot,RemoteSlotExpectation afterSlot) where TItem:class
    {
        // 只允许减少/移除、合并入目标或目标身份更新；稳定属性不得漂移。
        if(beforeSlot.StableFingerprint!=afterSlot.StableFingerprint&&afterSlot.Quantity>0)
            return RemoteExecutionOutcome.NotExecuted();
        if(afterSlot.Binding==beforeSlot.Binding&&afterSlot.Quantity>beforeSlot.Quantity)
            return RemoteExecutionOutcome.NotExecuted();
        string beforeFingerprint=store.Fingerprint(item);
        string beforeStable=store.StableFingerprint(item);
        int beforeQuantity=store.Quantity(item);
        string? beforeBinding=store.Binding(item);
        (TItem? Item,int Quantity,string? Binding) before=(item,beforeQuantity,beforeBinding);
        (TItem? Item,int Quantity,string? Binding) after=afterSlot.Quantity==0
            ?(null,0,null)
            :(item,afterSlot.Quantity,afterSlot.Binding);
        bool Available()
        {
            if(!SessionOk(store,index))return false;
            var current=store.Read(index);
            return current==null?store.IsDetached(item):
                ReferenceEquals(current,item)&&store.IsOnlyAt(item,index);
        }
        (TItem? Item,int Quantity,string? Binding) ReadState()
        {
            var current=SessionOk(store,index)?store.Read(index):null;
            return current==null?(null,0,null):(current,store.Quantity(current),store.Binding(current));
        }
        void WriteState((TItem? Item,int Quantity,string? Binding) state)
        {
            if(!SessionOk(store,index))throw new InvalidOperationException("Guest storage slot unavailable.");
            var current=store.Read(index);
            if(state.Item==null)
            {
                if(state.Quantity!=0||state.Binding!=null)
                    throw new InvalidOperationException("Invalid empty guest slot state.");
                if(current==null)return;
                if(!ReferenceEquals(current,item))
                    throw new InvalidOperationException("Guest slot holds another item.");
                store.Write(index,null);
                return;
            }
            if(!ReferenceEquals(state.Item,item)||state.Quantity<=0||state.Binding==null)
                throw new InvalidOperationException("Invalid guest slot state.");
            if(current==null)
            {
                if(!store.IsDetached(item))
                    throw new InvalidOperationException("Guest item unavailable for restore.");
                store.Write(index,item);
                current=store.Read(index);
            }
            if(!ReferenceEquals(current,item))
                throw new InvalidOperationException("Guest slot item changed.");
            store.SetQuantity(item,state.Quantity);
            if(store.Binding(item)!=state.Binding)store.SetBinding(item,state.Binding);
        }
        var mutation=HostSlotMutationBatch.CreateStateMutation(Available,ReadState,WriteState,
            before,after);
        var status=HostSlotMutationBatch.Apply(new[]{mutation});
        int[] indices={index};
        if(status==PlayerSlotWriteStatus.Applied)
        {
            if(store.StableFingerprint(item)!=beforeStable||
                store.Fingerprint(item)==beforeFingerprint&&afterSlot.Quantity>0&&
                afterSlot.Binding!=beforeSlot.Binding)
                return RemoteExecutionOutcome.Indeterminate();
            return VerifyAfter(authorization,store,indices)
                ?Complete(authorization,store,indices)
                :RestoredBefore(authorization,store,indices)
                    ?RemoteExecutionOutcome.NotExecuted():RemoteExecutionOutcome.Indeterminate();
        }
        if(RestoredBefore(authorization,store,indices))return RemoteExecutionOutcome.NotExecuted();
        return RemoteExecutionOutcome.Indeterminate();
    }

    private static RemoteExecutionOutcome Complete<TItem>(HostStorageAuthorization authorization,
        IRemoteStorageInventoryStore<TItem> store,int[] indices) where TItem:class
    {
        if(authorization.Operation is HostRemoteStorageOperations.ConsumeFood
            or HostRemoteStorageOperations.ConsumeGift)
        {
            // 原版食用/赠礼副作用仅在物理槽位变更成功后兑现一次；无法证明时保持不确定。
            if(!store.ApplyOriginalEffect(authorization.Operation))
                return RemoteExecutionOutcome.Indeterminate();
        }
        return RemoteExecutionOutcome.Executed(ReadActual(store,indices));
    }

    private static bool SessionOk<TItem>(IRemoteStorageInventoryStore<TItem> store,int index)
        where TItem:class
        =>store.SessionValid()&&store.InRange(index);

    private static bool MatchesBeforeSlot<TItem>(IRemoteStorageInventoryStore<TItem> store,
        TItem item,RemoteSlotExpectation expected) where TItem:class
        =>expected.Quantity>0&&store.Quantity(item)==expected.Quantity&&
            store.Binding(item)==expected.Binding&&
            store.Fingerprint(item)==expected.Fingerprint&&
            store.StableFingerprint(item)==expected.StableFingerprint;

    private static IReadOnlyList<RemoteSlotExpectation> ReadActual<TItem>(
        IRemoteStorageInventoryStore<TItem> store,int[] indices) where TItem:class
    {
        var result=new List<RemoteSlotExpectation>(indices.Length);
        foreach(var index in indices)
        {
            var item=SessionOk(store,index)?store.Read(index):null;
            if(item==null)
            {
                result.Add(new(index,null,0,null,null));
                continue;
            }
            string? binding=store.Binding(item);
            string fingerprint=store.Fingerprint(item);
            string stable=store.StableFingerprint(item);
            result.Add(new(index,binding,store.Quantity(item),
                string.IsNullOrEmpty(fingerprint)?null:fingerprint,
                string.IsNullOrEmpty(stable)?null:stable));
        }
        return Array.AsReadOnly(result.ToArray());
    }

    private static bool VerifyAfter<TItem>(HostStorageAuthorization authorization,
        IRemoteStorageInventoryStore<TItem> store,int[] indices) where TItem:class
    {
        if(!store.SessionValid())return false;
        return RemoteFieldSlotRules.MatchesAfter(authorization.After,ReadActual(store,indices));
    }

    private static bool RestoredBefore<TItem>(HostStorageAuthorization authorization,
        IRemoteStorageInventoryStore<TItem> store,int[] indices) where TItem:class
    {
        if(!store.SessionValid())return false;
        return RemoteFieldSlotRules.MatchesBefore(authorization.Before,ReadActual(store,indices));
    }
}
