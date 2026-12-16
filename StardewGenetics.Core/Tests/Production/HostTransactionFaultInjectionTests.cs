using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HostTransactionFaultInjectionTests
{
    private sealed class ItemState
    {
        internal string Id { get; }
        internal int Stack { get; set; }
        internal Dictionary<string,string> ModData { get; }=new(StringComparer.Ordinal);
        internal ItemState(string id,int stack){Id=id;Stack=stack;}
        internal string Fingerprint()=>Id+":"+Stack+":"+string.Join("|",
            ModData.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Key+"="+x.Value));
    }

    private static HostSlotMutation Binding(ItemState item,string key,string value,string before)
        =>new(
            ()=>
            {
                if(item.Fingerprint()!=before||item.ModData.ContainsKey(key))return false;
                item.ModData[key]=value;
                return item.Fingerprint()!=before;
            },
            ()=>
            {
                if(!item.ModData.TryGetValue(key,out var actual))
                    return item.Fingerprint()==before;
                if(actual!=value)return false;
                item.ModData.Remove(key);
                return item.Fingerprint()==before;
            });

    [Fact]
    public void InPlaceBindingBatchPreservesOriginalItemAndUnrelatedModData()
    {
        var item=new ItemState("(O)24",7);
        item.ModData["Other.Mod/metadata"]="keep";
        var originalFingerprint=item.Fingerprint();
        ItemState? slot=item;
        var mutation=Binding(item,"StardewGenetics.Host/material","encoded-id",originalFingerprint);

        Assert.Equal(PlayerSlotWriteStatus.Applied,HostSlotMutationBatch.Apply(new[]{mutation}));
        Assert.Same(item,slot);
        Assert.Equal(7,item.Stack);
        Assert.Equal("keep",item.ModData["Other.Mod/metadata"]);
        Assert.Equal("encoded-id",item.ModData["StardewGenetics.Host/material"]);
    }

    [Fact]
    public void LaterReplacementFailureRollsBackEarlierInPlaceBindingAndRestoresSlotReference()
    {
        var originalItem=new ItemState("(O)24",5);
        originalItem.ModData["custom"]="preserve";
        var originalFingerprint=originalItem.Fingerprint();
        ItemState? slot=originalItem;
        var replacement=new ItemState("(O)Stone",1);
        var mutations=new[]
        {
            Binding(originalItem,"StardewGenetics.Host/material","founder-id",originalFingerprint),
            new HostSlotMutation(
                ()=>
                {
                    slot=replacement;
                    throw new IOException("Injected failure after slot replacement.");
                },
                ()=>
                {
                    if(!ReferenceEquals(slot,replacement)&&!ReferenceEquals(slot,originalItem))return false;
                    slot=originalItem;
                    return ReferenceEquals(slot,originalItem);
                })
        };

        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostSlotMutationBatch.Apply(mutations));
        Assert.Same(originalItem,slot);
        Assert.Equal(originalFingerprint,originalItem.Fingerprint());
        Assert.Equal("preserve",originalItem.ModData["custom"]);
        Assert.False(originalItem.ModData.ContainsKey("StardewGenetics.Host/material"));
    }

    [Fact]
    public void BindingRollbackConflictRequiresRecoveryInsteadOfClaimingSuccess()
    {
        var item=new ItemState("(O)24",2);
        var fingerprint=item.Fingerprint();
        var mutation=new HostSlotMutation(
            ()=>
            {
                item.ModData["StardewGenetics.Host/material"]="founder-id";
                item.ModData["StardewGenetics.Host/material"]="unexpected-id";
                throw new IOException("Injected concurrent binding change.");
            },
            ()=>
            {
                if(!item.ModData.TryGetValue("StardewGenetics.Host/material",out var value))
                    return item.Fingerprint()==fingerprint;
                if(value!="founder-id")return false;
                item.ModData.Remove("StardewGenetics.Host/material");
                return item.Fingerprint()==fingerprint;
            });

        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,HostSlotMutationBatch.Apply(new[]{mutation}));
        Assert.Equal("unexpected-id",item.ModData["StardewGenetics.Host/material"]);
    }

    [Fact]
    public void RollbackAttemptsEveryEarlierMutationEvenWhenOneCompensationThrows()
    {
        var order=new List<string>();
        var mutations=new[]
        {
            new HostSlotMutation(
                ()=>{order.Add("apply-1");return true;},
                ()=>{order.Add("rollback-1");return true;}),
            new HostSlotMutation(
                ()=>{order.Add("apply-2");return true;},
                ()=>{order.Add("rollback-2");throw new IOException("Injected rollback failure.");}),
            new HostSlotMutation(
                ()=>{order.Add("apply-3");throw new IOException("Injected apply failure.");},
                ()=>{order.Add("rollback-3");return true;})
        };

        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,HostSlotMutationBatch.Apply(mutations));
        Assert.Equal(new[]{"apply-1","apply-2","apply-3","rollback-3","rollback-2","rollback-1"},order);
    }

    [Fact]
    public void ReentrantExecutionIsRejectedWithoutStartingNestedOperation()
    {
        var gate=new HostTransactionExecutionGate();
        int nestedCalls=0;
        JointCommitStatus nested=JointCommitStatus.Rejected;
        var outer=gate.Execute(true,()=>false,()=>false,
            ()=>
            {
                nested=gate.Execute(true,()=>false,()=>false,
                    ()=>{nestedCalls++;return JointCommitStatus.Committed;},
                    ()=>true,()=>{});
                return nested;
            },
            ()=>true,()=>{});

        Assert.Equal(JointCommitStatus.RecoveryRequired,outer);
        Assert.Equal(JointCommitStatus.RecoveryRequired,nested);
        Assert.Equal(0,nestedCalls);
        Assert.False(gate.IsExecuting);
    }

    [Fact]
    public void SuccessfulBatchAppliesAllMutationsExactlyOnce()
    {
        int first=0,second=0;
        var mutations=new[]
        {
            new HostSlotMutation(()=>{first++;return true;},()=>{first--;return true;}),
            new HostSlotMutation(()=>{second++;return true;},()=>{second--;return true;})
        };
        Assert.Equal(PlayerSlotWriteStatus.Applied,HostSlotMutationBatch.Apply(mutations));
        Assert.Equal(1,first);
        Assert.Equal(1,second);
    }

    [Fact]
    public void RecoveryRequiredResultBlocksSessionAndFutureExecutions()
    {
        var gate=new HostTransactionExecutionGate();
        int blocked=0,executed=0;
        var first=gate.Execute(true,()=>false,()=>false,
            ()=>{executed++;return JointCommitStatus.RecoveryRequired;},
            ()=>true,()=>blocked++);
        var second=gate.Execute(true,()=>false,()=>false,
            ()=>{executed++;return JointCommitStatus.Committed;},
            ()=>true,()=>blocked++);

        Assert.Equal(JointCommitStatus.RecoveryRequired,first);
        Assert.Equal(JointCommitStatus.RecoveryRequired,second);
        Assert.Equal(1,executed);
        Assert.Equal(1,blocked);
        Assert.True(gate.IsBlocked);
        Assert.False(gate.IsExecuting);
    }

    [Fact]
    public void ExceptionsBlockSessionAndPropagateOriginalFailure()
    {
        var gate=new HostTransactionExecutionGate();
        int blocked=0;
        var error=Assert.Throws<IOException>(()=>gate.Execute(true,()=>false,()=>false,
            ()=>throw new IOException("Injected core commit failure."),
            ()=>true,()=>blocked++));
        Assert.Equal("Injected core commit failure.",error.Message);
        Assert.Equal(1,blocked);
        Assert.True(gate.IsBlocked);
        Assert.False(gate.IsExecuting);
    }

    [Fact]
    public void CommitWithoutMatchingCheckpointIsDowngradedToRecoveryRequired()
    {
        var gate=new HostTransactionExecutionGate();
        int blocked=0;
        var result=gate.Execute(true,()=>false,()=>false,
            ()=>JointCommitStatus.Committed,()=>false,()=>blocked++);
        Assert.Equal(JointCommitStatus.RecoveryRequired,result);
        Assert.Equal(1,blocked);
        Assert.True(gate.IsBlocked);
    }

    [Fact]
    public void ExistingUnconfirmedJournalBlocksBeforeStartingAnotherTransaction()
    {
        var gate=new HostTransactionExecutionGate();
        int blocked=0,executed=0;
        var result=gate.Execute(true,()=>true,()=>false,
            ()=>{executed++;return JointCommitStatus.Committed;},
            ()=>true,()=>blocked++);
        Assert.Equal(JointCommitStatus.RecoveryRequired,result);
        Assert.Equal(0,executed);
        Assert.Equal(1,blocked);
    }

    [Fact]
    public void OnlyPreviouslyConfirmedInSessionJournalCanBeAppended()
    {
        var gate=new HostTransactionExecutionGate();
        int blocked=0,executed=0;
        JointCommitStatus Run(bool pending,bool matching)=>gate.Execute(true,()=>pending,()=>matching,
            ()=>{executed++;return JointCommitStatus.Committed;},
            ()=>true,()=>blocked++);

        Assert.Equal(JointCommitStatus.Committed,Run(false,false));
        Assert.Equal(JointCommitStatus.Committed,Run(true,true));
        Assert.Equal(2,executed);
        Assert.Equal(0,blocked);
    }

    [Fact]
    public void UnavailableSaveSessionDoesNotRunOperation()
    {
        var gate=new HostTransactionExecutionGate();
        int executed=0,blocked=0;
        var result=gate.Execute(false,()=>false,()=>false,
            ()=>{executed++;return JointCommitStatus.Committed;},
            ()=>true,()=>blocked++);
        Assert.Equal(JointCommitStatus.RecoveryRequired,result);
        Assert.Equal(0,executed);
        Assert.Equal(0,blocked);
    }
    [Fact]
    public void QuantityAndIdentityWritesRollbackInReverseOrderAfterLaterFailure()
    {
        (int Quantity,string Binding) state=(10,"original");
        (int Quantity,string Binding) resized=(7,"original"), rebound=(7,"new");
        var calls=new List<string>();
        var quantity=HostSlotMutationBatch.CreateStateMutation(()=>true,()=>state,
            value=>{state=value;calls.Add("quantity:"+value.Quantity);},state,resized);
        var binding=HostSlotMutationBatch.CreateStateMutation(()=>true,()=>state,
            value=>{state=value;calls.Add("binding:"+value.Binding);},resized,rebound);
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostSlotMutationBatch.Apply(new[]{
            quantity,binding,new HostSlotMutation(()=>false,()=>true)}));
        Assert.Equal((10,"original"),state);
        Assert.Equal(new[]{"quantity:7","binding:new","binding:original","quantity:10"},calls);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExactReplacementPreservesSettlementQuantityAndRestoresOriginalOnLaterFailure(bool succeed)
    {
        var original=new ItemState("(O)24",7);
        original.ModData["material"]="original";
        var payload=new ItemState("(O)24",7);
        string before=original.Fingerprint(),after=payload.Fingerprint();
        ItemState? slot=original;
        int writes=0;
        var replace=HostSlotMutationBatch.CreateExactReplacement<ItemState>(
            ()=>true,()=>slot,value=>{writes++;slot=value;},original,payload,
            item=>item?.Fingerprint()==before,item=>item?.Fingerprint()==after);

        var result=HostSlotMutationBatch.Apply(new[]{replace,new HostSlotMutation(()=>succeed,()=>true)});
        Assert.Equal(succeed?PlayerSlotWriteStatus.Applied:PlayerSlotWriteStatus.Rejected,result);
        Assert.Same(succeed?payload:original,slot);
        Assert.Equal(7,slot!.Stack);
        Assert.Equal(succeed?1:2,writes);
        Assert.Equal(before,original.Fingerprint());
        Assert.Equal(after,payload.Fingerprint());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExactReplacementRestoresEmptyOrOccupiedSlotAfterLaterFailure(bool insert)
    {
        var item=new ItemState("(O)24",3);
        item.ModData["material"]="child";
        string fingerprint=item.Fingerprint();
        ItemState? before=insert?null:item,after=insert?item:null;
        ItemState? slot=before;
        var replace=HostSlotMutationBatch.CreateExactReplacement<ItemState>(
            ()=>true,()=>slot,value=>slot=value,before,after,
            actual=>insert?actual==null:actual?.Fingerprint()==fingerprint,
            actual=>insert?actual?.Fingerprint()==fingerprint:actual==null);

        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostSlotMutationBatch.Apply(new[]{
            replace,new HostSlotMutation(()=>false,()=>true)}));
        Assert.Same(before,slot);
        Assert.Equal(fingerprint,item.Fingerprint());
    }

    [Fact]
    public void ExactReplacementRejectsSameSourceReferenceWithChangedQuantityBeforeWrite()
    {
        var original=new ItemState("(O)24",7);
        var payload=new ItemState("(O)24",7);
        string before=original.Fingerprint(),after=payload.Fingerprint();
        ItemState? slot=original;
        int writes=0;
        var replace=HostSlotMutationBatch.CreateExactReplacement<ItemState>(
            ()=>true,()=>slot,value=>{writes++;slot=value;},original,payload,
            item=>item?.Fingerprint()==before,item=>item?.Fingerprint()==after);
        original.Stack=6;

        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostSlotMutationBatch.Apply(new[]{replace}));
        Assert.Same(original,slot);
        Assert.Equal(6,slot!.Stack);
        Assert.Equal(0,writes);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ExactReplacementNeverOverwritesAnUncertainPayloadOrRestoresAChangedDetachedSource(bool changePayload)
    {
        var original=new ItemState("(O)24",7);
        original.ModData["material"]="original";
        var payload=new ItemState("(O)24",7);
        string before=original.Fingerprint(),after=payload.Fingerprint();
        ItemState? slot=original;
        int writes=0;
        var replace=HostSlotMutationBatch.CreateExactReplacement<ItemState>(
            ()=>true,()=>slot,value=>
            {
                writes++;
                slot=value;
                if(ReferenceEquals(value,payload))
                {
                    if(changePayload)payload.Stack=6;
                    else original.Stack=6;
                }
            },original,payload,
            item=>item?.Fingerprint()==before,item=>item?.Fingerprint()==after);
        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,HostSlotMutationBatch.Apply(new[]{
            replace,new HostSlotMutation(()=>false,()=>true)}));
        Assert.Same(payload,slot);
        Assert.Equal(1,writes);
    }

    [Fact]
    public void ExactStateWriteCompensatesSetterFailureButDoesNotOverwriteUnknownState()
    {
        int state=10;
        var known=HostSlotMutationBatch.CreateStateMutation(()=>true,()=>state,
            value=>{state=value;if(value==7)throw new IOException();},10,7);
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostSlotMutationBatch.Apply(new[]{known}));
        Assert.Equal(10,state);
        var unknown=HostSlotMutationBatch.CreateStateMutation(()=>true,()=>state,
            value=>{state=6;throw new IOException();},10,7);
        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,HostSlotMutationBatch.Apply(new[]{unknown}));
        Assert.Equal(6,state);
    }
}
