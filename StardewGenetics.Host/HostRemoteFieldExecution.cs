using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>所属客机真实背包的最小抽象；实现负责把访问限定在本机玩家库存与本地当前地图掉落。</summary>
internal interface IRemoteFieldInventoryStore<TItem> where TItem:class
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
    object? LocateGround(string location,string binding,int quantity,string fingerprint);
    TItem? ReadGround(object token);
    bool ClearGround(object token);
    void AttachGround(object token,TItem item);
}

/// <summary>
/// 所属客机受控田间库存执行器：仅按 Host 授权修改自身真实背包（绑定、扣种、接收产物或全量拾取），
/// 验证精确前后态并复用逆序补偿；不决定遗传结果、数量、家系或新材料身份。
/// </summary>
internal static class HostRemoteFieldExecution
{
    internal static RemoteExecutionOutcome Execute<TItem>(HostFieldAuthorization? authorization,
        long localActor,IRemoteFieldInventoryStore<TItem>? store) where TItem:class
    {
        if(authorization==null||store==null||localActor<=0||
            !authorization.Valid()||authorization.Actor!=localActor)return RemoteExecutionOutcome.NotExecuted();
        try
        {
            if(!store.SessionValid())return RemoteExecutionOutcome.NotExecuted();
            return authorization.Operation switch
            {
                HostRemoteFieldOperations.FounderRegister=>ExecuteFounder(authorization,store),
                HostRemoteFieldOperations.Plant=>ExecutePlant(authorization,store),
                HostRemoteFieldOperations.Harvest=>authorization.Mode=="grab"
                    ?ExecuteHarvestGrab(authorization,store):RemoteExecutionOutcome.NotExecuted(),
                HostRemoteFieldOperations.GroundPickup=>ExecuteGroundPickup(authorization,store),
                _=>RemoteExecutionOutcome.NotExecuted()
            };
        }
        catch
        {
            return RemoteExecutionOutcome.Indeterminate();
        }
    }

    private static RemoteExecutionOutcome ExecuteFounder<TItem>(HostFieldAuthorization authorization,
        IRemoteFieldInventoryStore<TItem> store) where TItem:class
    {
        if(authorization.Before.Count!=1)return RemoteExecutionOutcome.NotExecuted();
        var expected=authorization.Before[0];
        int index=expected.Index;
        if(!SessionOk(store,index))return RemoteExecutionOutcome.NotExecuted();
        var item=store.Read(index);
        if(item==null||!MatchesBeforeSlot(store,item,expected)||store.Binding(item)!=null)
            return RemoteExecutionOutcome.NotExecuted();
        int quantity=expected.Quantity;
        string stable=expected.StableFingerprint!;
        string afterBinding=authorization.After[0].Binding!;
        bool Available()=>SessionOk(store,index)&&ReferenceEquals(store.Read(index),item)&&
            store.IsOnlyAt(item,index)&&store.Quantity(item)==quantity&&
            store.StableFingerprint(item)==stable;
        var bind=HostSlotMutationBatch.CreateStateMutation(Available,
            ()=>store.Binding(item),binding=>store.SetBinding(item,binding),
            (string?)null,afterBinding);
        var status=HostSlotMutationBatch.Apply(new[]{bind});
        int[] indices={index};
        if(status==PlayerSlotWriteStatus.Applied&&VerifyAfter(authorization,store,indices))
            return RemoteExecutionOutcome.Executed(ReadActual(store,indices));
        if(RestoredBefore(authorization,store,indices))return RemoteExecutionOutcome.NotExecuted();
        return RemoteExecutionOutcome.Indeterminate();
    }

    private static RemoteExecutionOutcome ExecutePlant<TItem>(HostFieldAuthorization authorization,
        IRemoteFieldInventoryStore<TItem> store) where TItem:class
    {
        if(authorization.Before.Count!=1)return RemoteExecutionOutcome.NotExecuted();
        var expected=authorization.Before[0];
        var afterSlot=authorization.After[0];
        int index=expected.Index;
        if(!SessionOk(store,index))return RemoteExecutionOutcome.NotExecuted();
        var item=store.Read(index);
        if(item==null||!MatchesBeforeSlot(store,item,expected)||
            !store.IsSupportedItem(item))return RemoteExecutionOutcome.NotExecuted();
        int beforeQuantity=store.Quantity(item);
        string? beforeBinding=store.Binding(item);
        string beforeFingerprint=store.Fingerprint(item);
        string beforeStable=store.StableFingerprint(item);
        int afterQuantity=afterSlot.Quantity;
        bool Available()=>SessionOk(store,index)&&
            (ReferenceEquals(store.Read(index),item)||
                afterQuantity==0&&store.Read(index)==null)&&
            store.StableFingerprint(item)==beforeStable;
        (int Quantity,string? Binding) ReadState()
        {
            var current=store.Read(index);
            return current==null?(0,null):(store.Quantity(current),store.Binding(current));
        }
        void WriteState((int Quantity,string? Binding) state)
        {
            var current=store.Read(index);
            if(state.Quantity==0)
            {
                if(current!=null&&!ReferenceEquals(current,item))
                    throw new InvalidOperationException("Seed slot is not this seed.");
                if(current!=null)store.Write(index,null);
                return;
            }
            if(current==null)
            {
                // 仅允许把本次移除的精确种子实体放回原槽。
                if(state.Quantity!=beforeQuantity||!store.IsDetached(item))
                    throw new InvalidOperationException("Seed entity unavailable for restore.");
                store.Write(index,item);
                return;
            }
            if(!ReferenceEquals(current,item))
                throw new InvalidOperationException("Seed entity changed.");
            store.SetQuantity(item,state.Quantity);
        }
        var mutation=HostSlotMutationBatch.CreateStateMutation(Available,ReadState,WriteState,
            (beforeQuantity,beforeBinding), (afterQuantity,afterSlot.Binding));
        var status=HostSlotMutationBatch.Apply(new[]{mutation});
        int[] indices={index};
        bool AfterShape()
        {
            var current=store.Read(index);
            if(afterQuantity==0)
                return current==null&&ReferenceEquals(store.Read(index),null);
            return ReferenceEquals(current,item)&&store.Quantity(item)==afterQuantity&&
                store.Binding(item)==afterSlot.Binding&&
                store.Fingerprint(item)==beforeFingerprint&&
                store.StableFingerprint(item)==beforeStable;
        }
        if(status==PlayerSlotWriteStatus.Applied&&AfterShape()&&
            VerifyAfter(authorization,store,indices))
            return RemoteExecutionOutcome.Executed(ReadActual(store,indices));
        if(RestoredBefore(authorization,store,indices))return RemoteExecutionOutcome.NotExecuted();
        return RemoteExecutionOutcome.Indeterminate();
    }

    private static RemoteExecutionOutcome ExecuteHarvestGrab<TItem>(HostFieldAuthorization authorization,
        IRemoteFieldInventoryStore<TItem> store) where TItem:class
    {
        if(authorization.Before.Count!=1||authorization.Items.Count!=1)
            return RemoteExecutionOutcome.NotExecuted();
        var beforeSlot=authorization.Before[0];
        var afterSlot=authorization.After[0];
        var spec=authorization.Items[0];
        int index=beforeSlot.Index;
        if(!SessionOk(store,index)||store.Read(index)!=null||spec.Index!=index)
            return RemoteExecutionOutcome.NotExecuted();
        var created=store.CreateItem(spec.QualifiedItemId,spec.Quantity,spec.Quality,spec.PackedColor);
        if(created==null||!store.IsSupportedItem(created)||!store.IsDetached(created)||
            store.Quantity(created)!=spec.Quantity||store.Binding(created)!=null)
            return RemoteExecutionOutcome.NotExecuted();
        store.SetBinding(created,spec.Binding);
        if(store.Binding(created)!=spec.Binding||
            store.StableFingerprint(created)!=afterSlot.StableFingerprint||
            string.IsNullOrEmpty(store.Fingerprint(created))||!store.IsDetached(created))
            return RemoteExecutionOutcome.NotExecuted();
        bool Available()=>SessionOk(store,index);
        bool Matches(TItem item)=>ReferenceEquals(item,created)&&store.Quantity(item)==afterSlot.Quantity&&
            store.Binding(item)==afterSlot.Binding&&
            store.StableFingerprint(item)==afterSlot.StableFingerprint;
        var write=new HostExactEmptySlotWrite<TItem>(created,Available,
            ()=>store.Read(index),value=>store.Write(index,value),Matches,
            ()=>SessionOk(store,index)&&store.Read(index)==null&&store.IsDetached(created));
        if(!write.IsReady())return RemoteExecutionOutcome.NotExecuted();
        int[] indices={index};
        var verify=new HostSlotMutation(()=>VerifyAfter(authorization,store,indices),()=>true);
        var status=HostSlotMutationBatch.Apply(new[]{write.Mutation,verify});
        if(status==PlayerSlotWriteStatus.Applied)
            return RemoteExecutionOutcome.Executed(ReadActual(store,indices));
        if(RestoredBefore(authorization,store,indices))return RemoteExecutionOutcome.NotExecuted();
        return RemoteExecutionOutcome.Indeterminate();
    }

    private static RemoteExecutionOutcome ExecuteGroundPickup<TItem>(HostFieldAuthorization authorization,
        IRemoteFieldInventoryStore<TItem> store) where TItem:class
    {
        if(authorization.Before.Count!=1)return RemoteExecutionOutcome.NotExecuted();
        var beforeSlot=authorization.Before[0];
        var afterSlot=authorization.After[0];
        int index=beforeSlot.Index;
        if(!SessionOk(store,index)||store.Read(index)!=null)
            return RemoteExecutionOutcome.NotExecuted();
        object? token=store.LocateGround(authorization.Location,authorization.FieldBinding,
            authorization.FieldQuantity,authorization.FieldFingerprint);
        if(token==null)return RemoteExecutionOutcome.NotExecuted();
        var item=store.ReadGround(token);
        if(item==null||!store.IsSupportedItem(item)||!store.IsDetached(item)||
            store.Binding(item)!=authorization.FieldBinding||
            store.Quantity(item)!=authorization.FieldQuantity||
            store.Fingerprint(item)!=authorization.FieldFingerprint||
            store.StableFingerprint(item)!=afterSlot.StableFingerprint)
            return RemoteExecutionOutcome.NotExecuted();
        bool groundCleared=false;
        var clearGround=new HostSlotMutation(
            ()=>{
                if(store.ReadGround(token)==null)return false;
                if(!store.ClearGround(token))return false;
                groundCleared=true;
                return store.ReadGround(token)==null;
            },
            ()=>{
                if(!groundCleared)return true;
                if(store.ReadGround(token)!=null)return ReferenceEquals(store.ReadGround(token),item);
                store.AttachGround(token,item);
                return ReferenceEquals(store.ReadGround(token),item);
            });
        bool Available()=>SessionOk(store,index);
        bool Matches(TItem value)=>ReferenceEquals(value,item)&&
            store.Binding(value)==afterSlot.Binding&&store.Quantity(value)==afterSlot.Quantity&&
            store.Fingerprint(value)==afterSlot.Fingerprint&&
            store.StableFingerprint(value)==afterSlot.StableFingerprint;
        var write=new HostExactEmptySlotWrite<TItem>(item,Available,
            ()=>store.Read(index),value=>store.Write(index,value),Matches,
            ()=>SessionOk(store,index)&&store.Read(index)==null);
        int[] indices={index};
        var verify=new HostSlotMutation(()=>
            VerifyAfter(authorization,store,indices)&&store.ReadGround(token)==null,()=>true);
        var status=HostSlotMutationBatch.Apply(new[]{clearGround,write.Mutation,verify});
        if(status==PlayerSlotWriteStatus.Applied)
            return RemoteExecutionOutcome.Executed(ReadActual(store,indices));
        if(RestoredBefore(authorization,store,indices)&&store.ReadGround(token) is { } restored&&
            ReferenceEquals(restored,item))return RemoteExecutionOutcome.NotExecuted();
        return RemoteExecutionOutcome.Indeterminate();
    }

    private static bool SessionOk<TItem>(IRemoteFieldInventoryStore<TItem> store,int index)
        where TItem:class
        =>store.SessionValid()&&store.InRange(index);

    private static bool MatchesBeforeSlot<TItem>(IRemoteFieldInventoryStore<TItem> store,
        TItem item,RemoteSlotExpectation expected) where TItem:class
        =>expected.Quantity>0&&store.Quantity(item)==expected.Quantity&&
            store.Binding(item)==expected.Binding&&
            store.Fingerprint(item)==expected.Fingerprint&&
            store.StableFingerprint(item)==expected.StableFingerprint;

    private static IReadOnlyList<RemoteSlotExpectation> ReadActual<TItem>(
        IRemoteFieldInventoryStore<TItem> store,int[] indices) where TItem:class
    {
        var result=new List<RemoteSlotExpectation>(indices.Length);
        foreach(var index in indices)
        {
            var item=store.InRange(index)?store.Read(index):null;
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

    private static bool VerifyAfter<TItem>(HostFieldAuthorization authorization,
        IRemoteFieldInventoryStore<TItem> store,int[] indices) where TItem:class
    {
        if(!store.SessionValid())return false;
        return RemoteFieldSlotRules.MatchesAfter(authorization.After,ReadActual(store,indices));
    }

    private static bool RestoredBefore<TItem>(HostFieldAuthorization authorization,
        IRemoteFieldInventoryStore<TItem> store,int[] indices) where TItem:class
    {
        if(!store.SessionValid())return false;
        return RemoteFieldSlotRules.MatchesBefore(authorization.Before,ReadActual(store,indices));
    }
}
