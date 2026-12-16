using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class HarvestPhysicalMutationBatchTests
{
    [Fact]
    public void SuccessfulBatchAppliesOutputsBeforeCrop()
    {
        var calls=new List<string>();
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{calls.Add("crop.apply");return true;},
            ()=>{calls.Add("crop.rollback");return true;},
            new[]{new HostSlotMutation(
                ()=>{calls.Add("output.apply");return true;},
                ()=>{calls.Add("output.rollback");return true;})});

        Assert.Equal(PlayerSlotWriteStatus.Applied,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"output.apply","crop.apply"},calls);
    }

    [Fact]
    public void OutputFailureDoesNotMutateCrop()
    {
        var calls=new List<string>();
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{calls.Add("crop.apply");return true;},
            ()=>{calls.Add("crop.rollback");return true;},
            new[]{new HostSlotMutation(
                ()=>{calls.Add("output.apply");return false;},
                ()=>{calls.Add("output.rollback");return true;})});

        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{
            "output.apply","output.rollback"
        },calls);
    }

    [Fact]
    public void CropFailureRollsBackOutputsAfterCropAttempt()
    {
        var calls=new List<string>();
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{calls.Add("crop.apply");return false;},
            ()=>{calls.Add("crop.rollback");return true;},
            new[]{new HostSlotMutation(
                ()=>{calls.Add("output.apply");return true;},
                ()=>{calls.Add("output.rollback");return true;})});

        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"output.apply","crop.apply","crop.rollback","output.rollback"},calls);
    }

    [Fact]
    public void FailedCompensationRequiresRecovery()
    {
        var mutation=new HostHarvestPhysicalMutation(
            ()=>false,
            ()=>false,
            new[]{new HostSlotMutation(()=>true,()=>true)});

        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
    }

    [Fact]
    public void SecondOutputFailureRollsBackAttemptedOutputsInReverseOrder()
    {
        var calls=new List<string>();
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{calls.Add("crop.apply");return true;},
            ()=>{calls.Add("crop.rollback");return true;},
            new[]
            {
                new HostSlotMutation(
                    ()=>{calls.Add("output-1.apply");return true;},
                    ()=>{calls.Add("output-1.rollback");return true;}),
                new HostSlotMutation(
                    ()=>{calls.Add("output-2.apply");return false;},
                    ()=>{calls.Add("output-2.rollback");return true;})
            });

        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{
            "output-1.apply","output-2.apply","output-2.rollback","output-1.rollback"
        },calls);
    }

    [Fact]
    public void FailedRollbackOfEarlierOutputRequiresRecovery()
    {
        var mutation=new HostHarvestPhysicalMutation(
            ()=>true,
            ()=>true,
            new[]
            {
                new HostSlotMutation(()=>true,()=>false),
                new HostSlotMutation(()=>false,()=>true)
            });

        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    public void MixedHarvestFailureRestoresAllEntities(int failAt)
    {
        var inventory=new string?[2];
        bool cropPresent=true;
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{cropPresent=false;return failAt!=2;},
            ()=>{cropPresent=true;return true;},
            new[]{
                new HostSlotMutation(
                    ()=>{inventory[0]="fruit";return failAt!=0;},
                    ()=>{inventory[0]=null;return true;}),
                new HostSlotMutation(
                    ()=>{inventory[1]="offspring";return failAt!=1;},
                    ()=>{inventory[1]=null;return true;})
            });
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.True(cropPresent);
        Assert.All(inventory,item=>Assert.Null(item));
    }

    [Fact]
    public void SuccessfulMixedHarvestPreservesBothOutputsAndRegrowingCrop()
    {
        var inventory=new string?[2];
        int maturityCycle=4;
        bool pollinated=true;
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{maturityCycle++;pollinated=false;return true;},
            ()=>{maturityCycle=4;pollinated=true;return true;},
            new[]{
                new HostSlotMutation(()=>{inventory[0]="fruit";return true;},()=>{inventory[0]=null;return true;}),
                new HostSlotMutation(()=>{inventory[1]="offspring";return true;},()=>{inventory[1]=null;return true;})
            });
        Assert.Equal(PlayerSlotWriteStatus.Applied,HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"fruit","offspring"},inventory);
        Assert.Equal(5,maturityCycle);
        Assert.False(pollinated);
    }

    [Fact]
    public void UncertainSeedRollbackRequiresRecovery()
    {
        bool fruit=false,seed=false,crop=true;
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{crop=false;return false;},
            ()=>{crop=true;return true;},
            new[]{
                new HostSlotMutation(()=>{fruit=true;return true;},()=>{fruit=false;return true;}),
                new HostSlotMutation(()=>{seed=true;return true;},()=>false)
            });
        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.True(crop);
        Assert.True(seed);
    }

    private sealed class TestOutput
    {
        internal int Quantity=3;
        internal string Fingerprint="(O)262:0:original";
    }

    private static HostExactEmptySlotWrite<TestOutput> Reserve(TestOutput?[] inventory,int slot,
        TestOutput item,Action<TestOutput?>? setter=null)
    {
        int quantity=item.Quantity;
        string fingerprint=item.Fingerprint;
        return new(item,()=>true,()=>inventory[slot],
            setter??(value=>inventory[slot]=value),
            actual=>actual.Quantity==quantity&&actual.Fingerprint==fingerprint,
            ()=>true);
    }

    [Fact]
    public void GroundRetirementOnlyRemovesExactItem()
    {
        var item=new TestOutput();
        TestOutput? ground=item;
        Assert.Equal(PlayerSlotWriteStatus.Applied,HostSlotMutationBatch.RemoveExact(item,()=>true,
            ()=>ground,value=>ground=value,actual=>actual.Quantity==3,()=>ground==null));
        Assert.Null(ground);
    }

    [Fact]
    public void GroundRetirementRestoresItemWhenVerificationFails()
    {
        var item=new TestOutput();
        TestOutput? ground=item;
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostSlotMutationBatch.RemoveExact(item,()=>true,
            ()=>ground,value=>ground=value,actual=>true,()=>false));
        Assert.Same(item,ground);
    }

    [Fact]
    public void GroundRetirementNeverOverwritesForeignItem()
    {
        var item=new TestOutput();
        var foreign=new TestOutput();
        TestOutput? ground=item;
        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,HostSlotMutationBatch.RemoveExact(item,()=>true,
            ()=>ground,value=>ground=value==null?foreign:value,actual=>true,()=>true));
        Assert.Same(foreign,ground);
    }

    [Fact]
    public void GroundPickupMovesExactEntityWithoutCopying()
    {
        var item=new TestOutput();
        TestOutput? ground=item;
        var inventory=new TestOutput?[1];
        var target=Reserve(inventory,0,item);
        Assert.Equal(PlayerSlotWriteStatus.Applied,HostExactSlotTransfer.Move(item,()=>true,
            ()=>ground,value=>ground=value,actual=>actual.Quantity==3,target,
            ()=>ground==null&&ReferenceEquals(inventory[0],item)));
        Assert.Null(ground);
        Assert.Same(item,inventory[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ChestAppendTransferPreservesIdentityAndRestoresLengthOnVerificationFailure(bool verify)
    {
        var item=new TestOutput();
        var unrelated=new TestOutput();
        TestOutput? backpack=item;
        var chest=new List<TestOutput>{unrelated};
        var target=HostExactEmptySlotWrite<TestOutput>.ReserveList(item,chest,1,true,()=>true,
            actual=>ReferenceEquals(actual,item)&&actual.Quantity==3);
        Assert.NotNull(target);
        Assert.Equal(verify?PlayerSlotWriteStatus.Applied:PlayerSlotWriteStatus.Rejected,
            HostExactSlotTransfer.Move(item,()=>true,()=>backpack,value=>backpack=value,
                actual=>ReferenceEquals(actual,item)&&actual.Quantity==3,target!,()=>verify));
        Assert.Same(unrelated,chest[0]);
        if(verify)
        {
            Assert.Null(backpack);
            Assert.Equal(2,chest.Count);
            Assert.Same(item,chest[1]);
        }
        else
        {
            Assert.Same(item,backpack);
            Assert.Single(chest);
        }
        Assert.Equal(3,item.Quantity);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TransferAndEconomicSideEffectAreCompensatedTogether(bool verify)
    {
        var item=new TestOutput();
        TestOutput? source=item;
        var inventory=new TestOutput?[1];
        var target=Reserve(inventory,0,item);
        int money=100;
        var economic=HostSlotMutationBatch.CreateStateMutation(()=>true,()=>money,value=>money=value,100,150);
        var status=HostExactSlotTransfer.Move(item,()=>true,()=>source,value=>source=value,
            actual=>ReferenceEquals(actual,item),target,()=>verify,economic);
        Assert.Equal(verify?PlayerSlotWriteStatus.Applied:PlayerSlotWriteStatus.Rejected,status);
        Assert.Equal(verify?150:100,money);
        if(verify){Assert.Null(source);Assert.Same(item,inventory[0]);}
        else{Assert.Same(item,source);Assert.Null(inventory[0]);}
    }

    [Fact]
    public void FailureAddingBuybackRowRestoresMoneyAndExactMaterialTransfer()
    {
        var item=new TestOutput();
        TestOutput? source=item;
        var inventory=new TestOutput?[1];
        int money=100;bool row=false;
        var economic=HostSlotMutationBatch.CreateStateMutation(()=>true,()=>money,value=>money=value,100,150);
        var rowMutation=new HostSlotMutation(()=>{row=true;throw new InvalidOperationException("row write failed");},
            ()=>{row=false;return true;});
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostExactSlotTransfer.Move(item,()=>true,
            ()=>source,value=>source=value,actual=>ReferenceEquals(actual,item),Reserve(inventory,0,item),
            ()=>true,HostSlotMutationBatch.Compose(economic,rowMutation)));
        Assert.Equal(100,money);
        Assert.False(row);
        Assert.Same(item,source);
        Assert.Null(inventory[0]);
    }

    [Fact]
    public void FixedBackpackCannotAppendPastCapacity()
    {
        var item=new TestOutput();
        Assert.Null(HostExactEmptySlotWrite<TestOutput>.ReserveList(item,new List<TestOutput>(),
            0,false,()=>true,_=>true));
    }

    [Fact]
    public void GroundPickupFullSlotDoesNotDetachSource()
    {
        var item=new TestOutput();
        TestOutput? ground=item;
        var unrelated=new TestOutput();
        var inventory=new TestOutput?[]{unrelated};
        int writes=0;
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostExactSlotTransfer.Move(item,()=>true,
            ()=>ground,value=>{writes++;ground=value;},actual=>true,Reserve(inventory,0,item),()=>true));
        Assert.Equal(0,writes);
        Assert.Same(item,ground);
        Assert.Same(unrelated,inventory[0]);
    }

    [Fact]
    public void GroundPickupDestinationSetterFailureRestoresSource()
    {
        var item=new TestOutput();
        TestOutput? ground=item;
        var inventory=new TestOutput?[1];
        var target=Reserve(inventory,0,item,value=>{
            inventory[0]=value;
            if(value!=null)throw new InvalidOperationException("write after mutation");
        });
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostExactSlotTransfer.Move(item,()=>true,
            ()=>ground,value=>ground=value,actual=>true,target,()=>true));
        Assert.Same(item,ground);
        Assert.Null(inventory[0]);
    }

    [Fact]
    public void GroundPickupVerificationFailureRestoresBothSlots()
    {
        var item=new TestOutput();
        TestOutput? ground=item;
        var inventory=new TestOutput?[1];
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostExactSlotTransfer.Move(item,()=>true,
            ()=>ground,value=>ground=value,actual=>true,Reserve(inventory,0,item),()=>false));
        Assert.Same(item,ground);
        Assert.Null(inventory[0]);
    }

    [Fact]
    public void GroundPickupUncertainDestinationNeverDuplicatesSource()
    {
        var item=new TestOutput();
        TestOutput? ground=item;
        var inventory=new TestOutput?[1];
        var target=Reserve(inventory,0,item,value=>{
            if(value==null)throw new InvalidOperationException("rollback unavailable");
            inventory[0]=value;
        });
        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,HostExactSlotTransfer.Move(item,()=>true,
            ()=>ground,value=>ground=value,actual=>true,target,()=>false));
        Assert.Null(ground);
        Assert.Same(item,inventory[0]);
    }

    [Fact]
    public void MixedGroundAndBackpackBatchRestoresAllOutputsWhenCropFails()
    {
        var slots=new TestOutput?[3];
        var first=Reserve(slots,0,new TestOutput());
        var extra=Reserve(slots,1,new TestOutput());
        var ordinary=Reserve(slots,2,new TestOutput());
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostHarvestPhysicalMutationBatch.ApplyPrepared(
            new[]{first,extra,ordinary},()=>false,()=>true));
        Assert.All(slots,slot=>Assert.Null(slot));
    }

    [Fact]
    public void GroundAndBackpackPreparedOutputsShareHarvestCompensation()
    {
        var slots=new TestOutput?[2];
        var ground=Reserve(slots,0,new TestOutput());
        var backpack=Reserve(slots,1,new TestOutput());
        Assert.Equal(PlayerSlotWriteStatus.Rejected,HostHarvestPhysicalMutationBatch.ApplyPrepared(
            new[]{ground,backpack},()=>false,()=>true));
        Assert.All(slots,slot=>Assert.Null(slot));
    }

    [Fact]
    public void ExactOrdinaryOutputPreservesEntityAndQuantity()
    {
        var inventory=new TestOutput?[1];
        var item=new TestOutput();
        var write=Reserve(inventory,0,item);
        Assert.True(write.IsReady());
        Assert.Equal(PlayerSlotWriteStatus.Applied,
            HostSlotMutationBatch.Apply(new[]{write.Mutation}));
        Assert.Same(item,inventory[0]);
        Assert.Equal(3,inventory[0]!.Quantity);
        Assert.Equal("(O)262:0:original",inventory[0]!.Fingerprint);
    }

    [Fact]
    public void OccupiedReservedSlotRejectsWithoutOverwritingOrRemovingOtherItem()
    {
        var inventory=new TestOutput?[1];
        var write=Reserve(inventory,0,new TestOutput());
        Assert.True(write.IsReady());
        var unrelated=new TestOutput();
        inventory[0]=unrelated;
        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostSlotMutationBatch.Apply(new[]{write.Mutation}));
        Assert.Same(unrelated,inventory[0]);
    }

    [Fact]
    public void ChangedQuantityRefusesRollback()
    {
        var inventory=new TestOutput?[1];
        var item=new TestOutput();
        var write=Reserve(inventory,0,item);
        Assert.True(write.TryApply());
        item.Quantity++;
        Assert.False(write.TryRollback());
        Assert.Same(item,inventory[0]);
    }

    [Fact]
    public void ChangedCandidateBeforeWriteIsRejected()
    {
        var inventory=new TestOutput?[1];
        var item=new TestOutput();
        var write=Reserve(inventory,0,item);
        item.Fingerprint="changed";
        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostSlotMutationBatch.Apply(new[]{write.Mutation}));
        Assert.Null(inventory[0]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void OrdinaryAndGeneticOutputsShareOrderedCompensation(bool failCrop)
    {
        var inventory=new TestOutput?[2];
        var calls=new List<string>();
        var ordinary=new TestOutput();
        var genetic=new TestOutput{Fingerprint="bound"};
        var first=Reserve(inventory,0,genetic,value=>
        {
            inventory[0]=value;
            calls.Add(value==null?"genetic.undo":"genetic.write");
        });
        var second=Reserve(inventory,1,ordinary,value=>
        {
            inventory[1]=value;
            calls.Add(value==null?"ordinary.undo":"ordinary.write");
            if(value!=null&&!failCrop)throw new InvalidOperationException("setter failed after write");
        });
        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostHarvestPhysicalMutationBatch.ApplyPrepared(new[]{first,second},
                ()=>{calls.Add("crop.write");return false;},
                ()=>{calls.Add("crop.undo");return true;}));
        Assert.All(inventory,item=>Assert.Null(item));
        Assert.Equal(failCrop
            ?new[]{"genetic.write","ordinary.write","crop.write","crop.undo","ordinary.undo","genetic.undo"}
            :new[]{"genetic.write","ordinary.write","ordinary.undo","genetic.undo"},calls);
    }

    [Fact]
    public void SuccessfulOrdinaryAndGeneticOutputsPrecedeCrop()
    {
        var inventory=new TestOutput?[2];
        var genetic=new TestOutput{Fingerprint="bound"};
        var ordinary=new TestOutput();
        var first=Reserve(inventory,0,genetic);
        var second=Reserve(inventory,1,ordinary);
        Assert.Equal(PlayerSlotWriteStatus.Applied,
            HostHarvestPhysicalMutationBatch.ApplyPrepared(new[]{first,second},
                ()=>ReferenceEquals(inventory[0],genetic)&&ReferenceEquals(inventory[1],ordinary),
                ()=>true));
        Assert.Same(genetic,inventory[0]);
        Assert.Same(ordinary,inventory[1]);
    }

    [Fact]
    public void PreparedBatchRejectsOccupiedLaterSlotBeforeAnyWrite()
    {
        var inventory=new TestOutput?[2];
        int writes=0;
        var first=Reserve(inventory,0,new TestOutput(),value=>{writes++;inventory[0]=value;});
        var second=Reserve(inventory,1,new TestOutput());
        var unrelated=new TestOutput();
        inventory[1]=unrelated;
        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostHarvestPhysicalMutationBatch.ApplyPrepared(new[]{first,second},
                ()=>throw new InvalidOperationException("Crop must not change"),()=>false));
        Assert.Equal(0,writes);
        Assert.Null(inventory[0]);
        Assert.Same(unrelated,inventory[1]);
    }

    [Fact]
    public void PreparedBatchDetectsEarlierOutputChangedDuringLaterWrite()
    {
        var inventory=new TestOutput?[2];
        var genetic=new TestOutput{Fingerprint="bound"};
        var first=Reserve(inventory,0,genetic);
        var second=Reserve(inventory,1,new TestOutput(),value=>
        {
            inventory[1]=value;
            if(value!=null)genetic.Quantity++;
        });
        bool cropAttempted=false;
        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,
            HostHarvestPhysicalMutationBatch.ApplyPrepared(new[]{first,second},
                ()=>{cropAttempted=true;return true;},()=>false));
        Assert.False(cropAttempted);
        Assert.Same(genetic,inventory[0]);
        Assert.Null(inventory[1]);
    }

    [Fact]
    public void PreparedBatchDetectsOutputChangedDuringCropMutation()
    {
        var inventory=new TestOutput?[2];
        var item=new TestOutput();
        var first=Reserve(inventory,0,item);
        var second=Reserve(inventory,1,new TestOutput());
        bool cropRestored=false;
        Assert.Equal(PlayerSlotWriteStatus.RecoveryRequired,
            HostHarvestPhysicalMutationBatch.ApplyPrepared(new[]{first,second},
                ()=>{item.Quantity++;return true;},()=>{cropRestored=true;return true;}));
        Assert.True(cropRestored);
        Assert.Same(item,inventory[0]);
        Assert.Null(inventory[1]);
    }

    [Fact]
    public void ExceptionsAreCompensatedInReverseOrder()
    {
        var calls=new List<string>();
        var mutation=new HostHarvestPhysicalMutation(
            ()=>{calls.Add("crop.apply");return true;},
            ()=>{calls.Add("crop.rollback");return true;},
            new[]{new HostSlotMutation(
                ()=>{calls.Add("output.apply");throw new InvalidOperationException("injected");},
                ()=>{calls.Add("output.rollback");return true;})});

        Assert.Equal(PlayerSlotWriteStatus.Rejected,
            HostHarvestPhysicalMutationBatch.Apply(mutation));
        Assert.Equal(new[]{"output.apply","output.rollback"},calls);
    }
}
