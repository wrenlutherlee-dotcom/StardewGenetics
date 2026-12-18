using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B63GeneBankCarrierTests
{
    private static HostGeneBankTemplate CarrierTemplate(int quality=0,HostGeneBankColor? color=null,
        IEnumerable<KeyValuePair<string,string>>? modData=null)=>
        new(B63GeneBankEnv.LoadedItem,quality,color,modData);

    [Fact]
    public void CarrierSourceRulesRejectBlankOrdinaryInvalidAndStoredSources()
    {
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"active-carrier",2,locus:"Growth",copy:0,allele:"a",
                trace:"trace-active");
            B63GeneBankEnv.TrackCarrier(save,"stored-carrier",1,locus:"Growth",copy:0,allele:"a",
                trace:"trace-stored");
            B63GeneBankEnv.StoreCarrier(save,"stored-carrier");
        });
        var state=env.Current();
        var template=CarrierTemplate();
        string binding=InheritanceCarrierBindingCodec.Encode(new(1,B63GeneBankEnv.SaveId,"active-carrier"));
        string foreign=InheritanceCarrierBindingCodec.Encode(new(1,"other-save","active-carrier"));
        string storedBinding=InheritanceCarrierBindingCodec.Encode(new(1,B63GeneBankEnv.SaveId,"stored-carrier"));
        // 空白承载物/普通物品无绑定：不作为载体来源入库
        Assert.False(HostGeneBankSourceRules.IsCarrierBindingPresent(null,null));
        Assert.False(HostGeneBankSourceRules.IsCarrierBindingPresent(
            MaterialBindingCodec.Encode(new MaterialBinding(1,B63GeneBankEnv.SaveId,"source-1")),null));
        Assert.True(HostGeneBankSourceRules.IsCarrierBindingPresent(null,binding));
        Assert.False(HostGeneBankSourceRules.IsCarrierBindingPresent(
            MaterialBindingCodec.Encode(new MaterialBinding(1,B63GeneBankEnv.SaveId,"source-1")),binding));
        Assert.True(HostGeneBankSourceRules.TryResolveCarrierSource(binding,B63GeneBankEnv.LoadedItem,2,template,
            B63GeneBankEnv.SaveId,state.Lifecycle.FindCarrier,env.Core.InheritanceDefinitions,out var carrierId));
        Assert.Equal("active-carrier",carrierId);
        Assert.False(HostGeneBankSourceRules.TryResolveCarrierSource(null,B63GeneBankEnv.LoadedItem,2,template,
            B63GeneBankEnv.SaveId,state.Lifecycle.FindCarrier,env.Core.InheritanceDefinitions,out _));
        Assert.False(HostGeneBankSourceRules.TryResolveCarrierSource(binding,B63GeneBankEnv.LoadedItem,1,template,
            B63GeneBankEnv.SaveId,state.Lifecycle.FindCarrier,env.Core.InheritanceDefinitions,out _));
        Assert.False(HostGeneBankSourceRules.TryResolveCarrierSource(foreign,B63GeneBankEnv.LoadedItem,2,template,
            B63GeneBankEnv.SaveId,state.Lifecycle.FindCarrier,env.Core.InheritanceDefinitions,out _));
        Assert.False(HostGeneBankSourceRules.TryResolveCarrierSource(binding,B63GeneBankEnv.BlankItem,2,
            new HostGeneBankTemplate(B63GeneBankEnv.BlankItem,0,null,null),B63GeneBankEnv.SaveId,
            state.Lifecycle.FindCarrier,env.Core.InheritanceDefinitions,out _));
        Assert.False(HostGeneBankSourceRules.TryResolveCarrierSource(storedBinding,B63GeneBankEnv.LoadedItem,1,template,
            B63GeneBankEnv.SaveId,state.Lifecycle.FindCarrier,env.Core.InheritanceDefinitions,out _));
        Assert.False(HostGeneBankSourceRules.TryResolveCarrierSource(binding,B63GeneBankEnv.LoadedItem,2,template,
            B63GeneBankEnv.SaveId,state.Lifecycle.FindCarrier,null,out _));
    }

    [Fact]
    public void CarrierWholeAndPartialDepositPreserveIdentityTemplateTraceAndQuantity()
    {
        var template=CarrierTemplate(2,new HostGeneBankColor(11,22,33,200),
            new[]{new KeyValuePair<string,string>("note","kept")});
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"carrier-1",5,trace:"trace-deposit");
        });
        var raw=env.Store.Read();
        var (bank,bankRevision)=env.Bank();
        Assert.Equal(0,bankRevision);
        var inventory=env.Snapshot(new GeneticInventorySlot(env.PlayerSlot(0),"carrier-1",5));
        var whole=env.Planner().PlanDeposit(
            env.DepositRequest(0,5,"carrier-1",5,raw.Revision,bankRevision,"dep-whole"),
            env.SourceSlot(0,"carrier-1",5,template),inventory,env.Ids("dep-whole"),B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,whole.Status);
        Assert.True(whole.AfterBank!.Find("carrier-1")!.Carrier);
        Assert.Equal(5,whole.AfterBank.Find("carrier-1")!.Quantity);
        Assert.Equal(template,whole.AfterBank.Find("carrier-1")!.Template);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,whole.Status);
        env.Commit(whole);
        var state=env.Current();
        var stored=state.Lifecycle.FindCarrier("carrier-1")!;
        Assert.Equal("core.stored",stored.State);
        Assert.Equal(5,stored.Quantity);
        Assert.Equal("trace-deposit",stored.Carrier.Payload!.TraceId);
        var (storedBank,storedRevision)=env.Bank();
        Assert.Equal(1,storedRevision);
        Assert.True(storedBank.Find("carrier-1")!.Carrier);
        Assert.True(HostGeneBankInvariant.Validate(storedBank,state,env.Core.Bindings,out var invariantError,
            env.Core.InheritanceDefinitions));
        var snapshot=HostGeneBankSnapshotBuilder.Build(state.Export(1).Revision,storedBank,storedRevision,
            B63GeneBankEnv.SaveId,state,env.Core.Bindings,null,env.Core.InheritanceDefinitions);
        Assert.Equal(HostGeneBankReadStatus.Available,snapshot.Status);
        Assert.True(snapshot.Records!.Single().IsCarrier);

        // 部分存入：拆分新记录身份，来源保留剩余数量
        var env2=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"carrier-2",3,trace:"trace-partial");
        });
        var raw2=env2.Store.Read();
        var inventory2=env2.Snapshot(new GeneticInventorySlot(env2.PlayerSlot(0),"carrier-2",3));
        var ids=env2.Ids("dep-part");
        var partial=env2.Planner().PlanDeposit(
            env2.DepositRequest(0,2,"carrier-2",3,raw2.Revision,0,"dep-part"),
            env2.SourceSlot(0,"carrier-2",3,template),inventory2,ids,B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,partial.Status);
        var splitRecord=partial.AfterBank!.Find(ids.NewMaterialId)!;
        Assert.True(splitRecord.Carrier);
        Assert.Equal(2,splitRecord.Quantity);
        Assert.NotEqual("carrier-2",splitRecord.RecordId);
        env2.Commit(partial);
        var state2=env2.Current();
        Assert.Equal("core.active",state2.Lifecycle.FindCarrier("carrier-2")!.State);
        Assert.Equal(1,state2.Lifecycle.FindCarrier("carrier-2")!.Quantity);
        Assert.Equal("core.stored",state2.Lifecycle.FindCarrier(ids.NewMaterialId)!.State);
        Assert.Equal(2,state2.Lifecycle.FindCarrier(ids.NewMaterialId)!.Quantity);
        Assert.Equal(3,state2.Lifecycle.FindCarrier("carrier-2")!.Quantity+
            state2.Lifecycle.FindCarrier(ids.NewMaterialId)!.Quantity);
        Assert.Equal("trace-partial",state2.Lifecycle.FindCarrier(ids.NewMaterialId)!.Carrier.Payload!.TraceId);
        var (bank2,_)=env2.Bank();
        Assert.True(HostGeneBankInvariant.Validate(bank2,state2,env2.Core.Bindings,out var error2,
            env2.Core.InheritanceDefinitions),error2);
        Assert.Single(bank2.Records);
    }

    private static B63GeneBankEnv WithBankCarrier(string id,int quantity,HostGeneBankTemplate template,
        string trace="trace-shared",string locus="Growth",int copy=0,string allele="a",Action<CoreSaveState>? extra=null)
    {
        return new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,id,quantity,locus:locus,copy:copy,allele:allele,
                trace:trace,time:B63GeneBankEnv.Time);
            B63GeneBankEnv.StoreCarrier(save,id);
            extra?.Invoke(save);
            var bank=new HostGeneBankState(new[]{B63GeneBankEnv.BankCarrier(id,quantity,template)});
            Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,bank,0));
        });
    }

    [Fact]
    public void CarrierWithdrawWholeAndPartialToEmptyAndOccupiedCompatibleStack()
    {
        var template=CarrierTemplate(1,new HostGeneBankColor(4,5,6),new[]
        {
            new KeyValuePair<string,string>("label","carrier")
        });
        var env=WithBankCarrier("bank-c",5,template);
        var (bank,bankRevision)=env.Bank();
        Assert.Equal(1,bankRevision);
        var inventory=env.Snapshot();
        var whole=env.Planner().PlanWithdraw(
            env.WithdrawRequest("bank-c",5,5,0,bankRevision,2,requestId:"wd-whole"),
            new[]{env.EmptyTarget(2)},inventory,env.Ids("wd-whole"),B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,whole.Status);
        Assert.NotNull(whole.Inventory);
        Assert.DoesNotContain(whole.AfterBank!.Records,r=>r.RecordId=="bank-c");
        env.Commit(whole);
        var state=env.Current();
        Assert.Equal("core.active",state.Lifecycle.FindCarrier("bank-c")!.State);
        Assert.Equal(5,state.Lifecycle.FindCarrier("bank-c")!.Quantity);
        var (afterBank,afterRevision)=env.Bank();
        Assert.Equal(2,afterRevision);
        Assert.Empty(afterBank.Records);
        Assert.True(HostGeneBankInvariant.Validate(afterBank,state,env.Core.Bindings,out _,env.Core.InheritanceDefinitions));

        // 部分取出到空槽：新载体身份 active，银行记录保留剩余数量 stored
        var env2=WithBankCarrier("bank-c",5,template);
        var ids=env2.Ids("wd-part");
        var partial=env2.Planner().PlanWithdraw(
            env2.WithdrawRequest("bank-c",2,5,0,1,2,requestId:"wd-part"),
            new[]{env2.EmptyTarget(2)},env2.Snapshot(),ids,B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,partial.Status);
        env2.Commit(partial);
        var state2=env2.Current();
        Assert.Equal("core.stored",state2.Lifecycle.FindCarrier("bank-c")!.State);
        Assert.Equal(3,state2.Lifecycle.FindCarrier("bank-c")!.Quantity);
        Assert.Equal("core.active",state2.Lifecycle.FindCarrier(ids.NewMaterialId)!.State);
        Assert.Equal(2,state2.Lifecycle.FindCarrier(ids.NewMaterialId)!.Quantity);
        Assert.Equal("trace-shared",state2.Lifecycle.FindCarrier(ids.NewMaterialId)!.Carrier.Payload!.TraceId);
        var (bank2,_)=env2.Bank();
        Assert.Equal(3,bank2.Find("bank-c")!.Quantity);
        Assert.True(bank2.Find("bank-c")!.Carrier);
        Assert.True(HostGeneBankInvariant.Validate(bank2,state2,env2.Core.Bindings,out _,env2.Core.InheritanceDefinitions));

        // 部分取出合并到等价载体堆叠：Core 规则判定等价；不产生混合家系确认
        var env3=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"bank-c",3,trace:"trace-shared");
            B63GeneBankEnv.StoreCarrier(save,"bank-c");
            B63GeneBankEnv.TrackCarrier(save,"player-c",2,trace:"trace-shared");
            Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,
                new HostGeneBankState(new[]{B63GeneBankEnv.BankCarrier("bank-c",3,template)}),0));
        });
        var (bank3,_)=env3.Bank();
        var inventory3=env3.Snapshot(new GeneticInventorySlot(env3.PlayerSlot(4),"player-c",2));
        var ids3=env3.Ids("wd-merge");
        var merge=env3.Planner().PlanWithdraw(
            env3.WithdrawRequest("bank-c",2,3,0,1,4,"player-c",2,requestId:"wd-merge"),
            new[]{env3.OccupiedCarrierTarget(4,"player-c",2,template)},inventory3,ids3,B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,merge.Status);
        Assert.Contains(merge.Inventory!.Changes,c=>c.Address==env3.PlayerSlot(4)&&
            c.After?.MaterialId==ids3.NewMaterialId&&c.After.Quantity==4);
        Assert.Contains(merge.Inventory.Changes,c=>c.Address==HostGeneBankAddress.Create("bank-c")&&
            c.After?.Quantity==1);
        env3.Commit(merge);
        var state3=env3.Current();
        Assert.Equal("core.stored",state3.Lifecycle.FindCarrier("bank-c")!.State);
        Assert.Equal(1,state3.Lifecycle.FindCarrier("bank-c")!.Quantity);
        Assert.Equal("core.consumed",state3.Lifecycle.FindCarrier("player-c")!.State);
        Assert.Equal("core.active",state3.Lifecycle.FindCarrier(ids3.NewMaterialId)!.State);
        Assert.Equal(4,state3.Lifecycle.FindCarrier(ids3.NewMaterialId)!.Quantity);
        Assert.Equal("trace-shared",state3.Lifecycle.FindCarrier(ids3.NewMaterialId)!.Carrier.Payload!.TraceId);
        var (bank3After,_)=env3.Bank();
        Assert.Equal(1,bank3After.Find("bank-c")!.Quantity);
        Assert.True(HostGeneBankInvariant.Validate(bank3After,state3,env3.Core.Bindings,out _,env3.Core.InheritanceDefinitions));
        var live=state3.Lifecycle.ExportCarriers().Where(c=>c.State is "core.active" or "core.stored").ToArray();
        Assert.Equal(2,live.Length);
        var merged=live.Single(carrier=>carrier.Carrier.MaterialId==ids3.NewMaterialId);
        Assert.Equal(4,merged.Quantity);
        Assert.Equal("core.active",merged.State);
        var remainder=live.Single(carrier=>carrier.Carrier.MaterialId=="bank-c");
        Assert.Equal(1,remainder.Quantity);
        Assert.Equal("core.stored",remainder.State);
    }

    [Fact]
    public void CarrierWithdrawRejectsIncompatibleTargetsProtectedTokensAndStaleRevisions()
    {
        var template=CarrierTemplate();
        // 目标外观/模板一致但载荷等位基因不同：Core 规则拒绝，不按名称猜测
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"bank-c",3,allele:"a",trace:"trace-shared");
            B63GeneBankEnv.StoreCarrier(save,"bank-c");
            B63GeneBankEnv.TrackCarrier(save,"player-bad",2,allele:"A",trace:"trace-shared");
            Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,
                new HostGeneBankState(new[]{B63GeneBankEnv.BankCarrier("bank-c",3,template)}),0));
        });
        var inventory=env.Snapshot(new GeneticInventorySlot(env.PlayerSlot(4),"player-bad",2));
        var explicitBad=env.Planner().PlanWithdraw(
            env.WithdrawRequest("bank-c",2,3,0,1,4,"player-bad",2,requestId:"wd-bad"),
            new[]{env.OccupiedCarrierTarget(4,"player-bad",2,template)},inventory,env.Ids("wd-bad"),
            B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,explicitBad.Status);
        Assert.Equal("host.bank.target_unavailable",explicitBad.ErrorCode);
        var noSpace=env.Planner().PlanWithdraw(
            env.WithdrawRequest("bank-c",2,3,0,1,requestId:"wd-nospace"),
            new[]{env.OccupiedCarrierTarget(4,"player-bad",2,template)},inventory,env.Ids("wd-nospace"),
            B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,noSpace.Status);
        Assert.Equal("host.bank.no_space",noSpace.ErrorCode);
        // 自动选择时跳过不兼容占用槽并回退到空槽
        var fallback=env.Planner().PlanWithdraw(
            env.WithdrawRequest("bank-c",2,3,0,1,requestId:"wd-fallback"),
            new[]{env.OccupiedCarrierTarget(4,"player-bad",2,template),env.EmptyTarget(5)},inventory,
            env.Ids("wd-fallback"),B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,fallback.Status);
        Assert.Contains(fallback.Inventory!.Changes,c=>c.Address==env.PlayerSlot(5)&&c.After!=null);
        // 错误修订拒绝
        var stale=env.Planner().PlanWithdraw(
            env.WithdrawRequest("bank-c",2,3,0,99,5,requestId:"wd-stale"),
            new[]{env.EmptyTarget(5)},env.Snapshot(),env.Ids("wd-stale"),B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,stale.Status);
        Assert.Equal("host.bank.stale",stale.ErrorCode);
        // 受保护载体：非手动拒绝；手动需绑定前态的确认令牌
        var protectedEnv=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"bank-p",2,trace:"trace-protected");
            B63GeneBankEnv.StoreCarrier(save,"bank-p");
            Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,new HostGeneBankState(new[]{
                B63GeneBankEnv.BankCarrier("bank-p",2,template,protectedFlag:true)}),0));
        });
        var notManual=protectedEnv.Planner().PlanWithdraw(
            protectedEnv.WithdrawRequest("bank-p",2,2,0,1,3,requestId:"wd-protected"),
            new[]{protectedEnv.EmptyTarget(3)},protectedEnv.Snapshot(),protectedEnv.Ids("wd-protected"),
            B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,notManual.Status);
        Assert.Equal("host.bank.manual_operation_required",notManual.ErrorCode);
        var confirmation=protectedEnv.Planner().PlanWithdraw(
            protectedEnv.WithdrawRequest("bank-p",2,2,0,1,3,requestId:"wd-protected2",manualOperation:true),
            new[]{protectedEnv.EmptyTarget(3)},protectedEnv.Snapshot(),protectedEnv.Ids("wd-protected2"),
            B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.ConfirmationRequired,confirmation.Status);
        Assert.Equal(HostGeneBankConfirmationFlags.ProtectedRecord,confirmation.Confirmations);
        Assert.False(string.IsNullOrWhiteSpace(confirmation.ConfirmationToken));
        var confirmed=protectedEnv.Planner().PlanWithdraw(
            protectedEnv.WithdrawRequest("bank-p",2,2,0,1,3,confirmationToken:confirmation.ConfirmationToken,
                requestId:"wd-protected3",manualOperation:true),
            new[]{protectedEnv.EmptyTarget(3)},protectedEnv.Snapshot(),protectedEnv.Ids("wd-protected3"),
            B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,confirmed.Status);
        Assert.Equal(0,protectedEnv.Raw().Revision);
    }

    [Fact]
    public void CarrierBankRecordMergeRequiresEquivalentPayloadConservesQuantityAndRejectsProtected()
    {
        var template=CarrierTemplate();
        B63GeneBankEnv Build(bool incompatible,bool protectedFlag,int maxStack=999,string trace="trace-merge")
        {
            return new B63GeneBankEnv(maxStack:maxStack,seed:(core,save)=>{
                B63GeneBankEnv.TrackCarrier(save,"bank-a",2,allele:"a",trace:trace);
                B63GeneBankEnv.StoreCarrier(save,"bank-a");
                B63GeneBankEnv.TrackCarrier(save,"bank-b",3,allele:incompatible?"A":"a",trace:trace);
                B63GeneBankEnv.StoreCarrier(save,"bank-b");
                Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,new HostGeneBankState(new[]{
                    B63GeneBankEnv.BankCarrier("bank-a",2,template,protectedFlag),
                    B63GeneBankEnv.BankCarrier("bank-b",3,template,false)}),0));
            });
        }
        var env=Build(false,false);
        var ids=env.Ids("merge-carrier");
        var outcome=env.Planner().PlanMergeRecords(
            env.MergeRequest("bank-a",2,"bank-b",3,0,1,requestId:"merge-req"),env.Snapshot(),ids,B63GeneBankEnv.Time);
        Assert.True(outcome.Status==HostGeneBankPlanStatus.Prepared,outcome.ErrorCode);
        Assert.Equal(1,outcome.AfterBank!.Records.Count);
        var mergedRecord=outcome.AfterBank.Find(ids.NewMaterialId)!;
        Assert.True(mergedRecord.Carrier);
        Assert.Equal(5,mergedRecord.Quantity);
        Assert.Equal(template,mergedRecord.Template);
        env.Commit(outcome);
        var state=env.Current();
        Assert.Equal("core.consumed",state.Lifecycle.FindCarrier("bank-a")!.State);
        Assert.Equal("core.consumed",state.Lifecycle.FindCarrier("bank-b")!.State);
        Assert.Equal("core.stored",state.Lifecycle.FindCarrier(ids.NewMaterialId)!.State);
        Assert.Equal(5,state.Lifecycle.FindCarrier(ids.NewMaterialId)!.Quantity);
        Assert.Equal("a",state.Lifecycle.FindCarrier(ids.NewMaterialId)!.Carrier.Payload!.AlleleId);
        var (bankAfter,_)=env.Bank();
        Assert.True(bankAfter.Find(ids.NewMaterialId)!.Carrier);
        Assert.True(HostGeneBankInvariant.Validate(bankAfter,state,env.Core.Bindings,out _,env.Core.InheritanceDefinitions));

        var incompatible=Build(true,false);
        var rejected=incompatible.Planner().PlanMergeRecords(
            incompatible.MergeRequest("bank-a",2,"bank-b",3,0,1,requestId:"merge-bad"),incompatible.Snapshot(),
            incompatible.Ids("merge-bad"),B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,rejected.Status);
        Assert.Equal("host.bank.merge_incompatible",rejected.ErrorCode);
        var protectedEnv=Build(false,true);
        var forbidden=protectedEnv.Planner().PlanMergeRecords(
            protectedEnv.MergeRequest("bank-a",2,"bank-b",3,0,1,requestId:"merge-prot"),protectedEnv.Snapshot(),
            protectedEnv.Ids("merge-prot"),B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,forbidden.Status);
        Assert.Equal("host.bank.protected_merge_forbidden",forbidden.ErrorCode);
        var overflowEnv=Build(false,false,4);
        var overflow=overflowEnv.Planner().PlanMergeRecords(
            overflowEnv.MergeRequest("bank-a",2,"bank-b",3,0,1,requestId:"merge-over"),overflowEnv.Snapshot(),
            overflowEnv.Ids("merge-over"),B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Rejected,overflow.Status);
        Assert.Equal("host.bank.merge_overflow",overflow.ErrorCode);
        Assert.Equal(0,env.Raw().Revision-1);
    }

    [Fact]
    public void CarrierBankInvariantCodecRoundTripAndOldShapeCompatibility()
    {
        var template=CarrierTemplate(1,new HostGeneBankColor(1,2,3,4),new[]
        {
            new KeyValuePair<string,string>("k","v")
        });
        var env=WithBankCarrier("bank-c",2,template);
        var (bank,_)=env.Bank();
        string encoded=HostGeneBankStateCodec.Encode(bank);
        Assert.Contains("\"Carrier\":true",encoded,StringComparison.Ordinal);
        Assert.True(HostGeneBankStateCodec.TryDecode(encoded,out var decoded,out var error),error);
        Assert.True(decoded!.Find("bank-c")!.Carrier);
        Assert.Equal(bank.Find("bank-c")!.Template,decoded.Find("bank-c")!.Template);
        // 不含载体记录时字段省略，旧 JSON 形状不变
        string materialEncoded=HostGeneBankStateCodec.Encode(new HostGeneBankState(new[]
        {
            B63GeneBankEnv.BankMaterial("mat-1",1,template)
        }));
        Assert.DoesNotContain("Carrier",materialEncoded,StringComparison.Ordinal);
        // 旧 JSON 缺省 Carrier=false
        Assert.True(HostGeneBankStateCodec.TryDecode(materialEncoded,out var legacy,out _));
        Assert.False(legacy!.Find("mat-1")!.Carrier);
        // 不变量：缺载体、数量不符、资源不符、非 stored 全部拒绝
        var state=env.Current();
        var wrongQuantity=new HostGeneBankState(new[]{B63GeneBankEnv.BankCarrier("bank-c",9,template)});
        Assert.False(HostGeneBankInvariant.Validate(wrongQuantity,state,env.Core.Bindings,out var quantityError,
            env.Core.InheritanceDefinitions));
        Assert.Equal("host.bank.quantity_mismatch",quantityError);
        var wrongTemplate=new HostGeneBankState(new[]{
            B63GeneBankEnv.BankCarrier("bank-c",2,new HostGeneBankTemplate(B63GeneBankEnv.BlankItem,0,null,null))});
        Assert.False(HostGeneBankInvariant.Validate(wrongTemplate,state,env.Core.Bindings,out var templateError,
            env.Core.InheritanceDefinitions));
        Assert.Equal("host.bank.template_mapping",templateError);
        var missing=new HostGeneBankState(new[]{B63GeneBankEnv.BankCarrier("missing",1,template)});
        Assert.False(HostGeneBankInvariant.Validate(missing,state,env.Core.Bindings,out var missingError,
            env.Core.InheritanceDefinitions));
        Assert.Equal("host.bank.material_missing",missingError);
        var activeState=env.Core.CreateSave("other");
        B63GeneBankEnv.TrackCarrier(activeState,"active-carrier",1,trace:"trace-active");
        var activeBank=new HostGeneBankState(new[]{B63GeneBankEnv.BankCarrier("active-carrier",1,template)});
        Assert.False(HostGeneBankInvariant.Validate(activeBank,activeState,env.Core.Bindings,out var stateError,
            env.Core.InheritanceDefinitions));
        Assert.Equal("host.bank.material_state",stateError);
    }

    [Fact]
    public void CarrierReadOnlyQueryRespectsVisibilityFiltersWithoutLeakingHiddenFields()
    {
        var template=CarrierTemplate();
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"carrier-growth",2,locus:"Growth",copy:0,allele:"a",
                trace:"trace-g");
            B63GeneBankEnv.StoreCarrier(save,"carrier-growth");
            B63GeneBankEnv.TrackCarrier(save,"carrier-color",3,locus:"Color",copy:1,allele:"r",
                trace:"trace-c");
            B63GeneBankEnv.StoreCarrier(save,"carrier-color");
            Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,new HostGeneBankState(new[]{
                B63GeneBankEnv.BankCarrier("carrier-growth",2,template),
                B63GeneBankEnv.BankCarrier("carrier-color",3,template,true)}),0));
        });
        var state=env.Current();
        var (bank,_)=env.Bank();
        var full=HostGeneBankCarrierQuery.Build(bank,state,
            new HostGeneBankCarrierFilter(HostEngineeringInfoVisibility.Full),out var error);
        Assert.Null(error);
        Assert.Equal(2,full!.Count);
        var growth=full.Single(entry=>entry.RecordId=="carrier-growth");
        Assert.Equal(B63GeneBankEnv.SpeciesId,growth.SpeciesId);
        Assert.Equal(B63GeneBankEnv.CarrierDefinitionId,growth.DefinitionId);
        Assert.Equal(B63GeneBankEnv.LoadedItem,growth.ResourceId);
        Assert.Equal("Growth",growth.LocusId);
        Assert.Equal(0,growth.SourceCopyPosition);
        Assert.Equal("a",growth.AlleleId);
        Assert.Equal("source-1",growth.SourceMaterialId);
        Assert.Equal("trace-g",growth.TraceId);
        Assert.Equal(B63GeneBankEnv.Time.ClockId,growth.ExtractedAtClockId);
        Assert.Equal(B63GeneBankEnv.Time.Tick,growth.ExtractedAtTick);
        Assert.Equal(2,growth.Quantity);
        Assert.False(growth.Protected);
        Assert.True(full.Single(entry=>entry.RecordId=="carrier-color").Protected);
        // 物种/位点/等位基因/定义筛选
        Assert.Equal(2,HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.Full,SpeciesId:B63GeneBankEnv.SpeciesId),out _)!.Count);
        Assert.Single(HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.Full,LocusId:"Color"),out _)!);
        Assert.Single(HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.Full,AlleleId:"a"),out _)!);
        Assert.Empty(HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.Full,DefinitionId:"Other.Carrier"),out _)!);

        var noStructure=HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.NoChromosomeStructure),out _)!;
        Assert.All(noStructure,entry=>{
            Assert.Null(entry.SourceCopyPosition);
            Assert.NotNull(entry.LocusId);
            Assert.NotNull(entry.AlleleId);
            Assert.NotNull(entry.DefinitionId);
            Assert.NotNull(entry.ResourceId);
            Assert.NotNull(entry.SourceMaterialId);
            Assert.NotNull(entry.TraceId);
        });
        Assert.Single(HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.NoChromosomeStructure,LocusId:"Growth"),out _)!);

        var noAllele=HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.NoAlleleDetails),out var noAlleleError)!;
        Assert.Null(noAlleleError);
        Assert.All(noAllele,entry=>{
            Assert.Equal(B63GeneBankEnv.SpeciesId,entry.SpeciesId);
            Assert.NotNull(entry.DefinitionId);
            Assert.NotNull(entry.ResourceId);
            Assert.Null(entry.LocusId);
            Assert.Null(entry.AlleleId);
            Assert.Null(entry.SourceCopyPosition);
            Assert.Equal("source-1",entry.SourceMaterialId);
            Assert.NotNull(entry.TraceId);
            Assert.Equal(B63GeneBankEnv.Time.ClockId,entry.ExtractedAtClockId);
            Assert.Equal(B63GeneBankEnv.Time.Tick,entry.ExtractedAtTick);
        });
        Assert.Null(HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.NoAlleleDetails,LocusId:"Growth"),out var restrictedLocus));
        Assert.Equal("host.bank.filter_restricted",restrictedLocus);
        Assert.Null(HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.NoAlleleDetails,AlleleId:"a"),out var restrictedAllele));
        Assert.Equal("host.bank.filter_restricted",restrictedAllele);
        Assert.Equal(2,HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.NoAlleleDetails,SpeciesId:B63GeneBankEnv.SpeciesId),out _)!.Count);

        var speciesOnly=HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.SpeciesOnly),out _)!;
        Assert.All(speciesOnly,entry=>{
            Assert.Equal(B63GeneBankEnv.SpeciesId,entry.SpeciesId);
            Assert.Null(entry.DefinitionId);
            Assert.Null(entry.ResourceId);
            Assert.Null(entry.LocusId);
            Assert.Null(entry.AlleleId);
            Assert.Null(entry.SourceCopyPosition);
            Assert.Null(entry.SourceMaterialId);
            Assert.Null(entry.TraceId);
            Assert.Null(entry.ExtractedAtClockId);
            Assert.Null(entry.ExtractedAtTick);
        });
        Assert.Null(HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.SpeciesOnly,DefinitionId:B63GeneBankEnv.CarrierDefinitionId),
            out var restrictedDefinition));
        Assert.Equal("host.bank.filter_restricted",restrictedDefinition);
        Assert.Null(HostGeneBankCarrierQuery.Build(bank,state,new HostGeneBankCarrierFilter(
            HostEngineeringInfoVisibility.Full,SpeciesId:"bad species"),out var invalidFilter));
        Assert.Equal("host.bank.invalid_request",invalidFilter);
    }

    [Fact]
    public void StartupApiCarrierQueryPermissionsAndRemoteWritesGate()
    {
        var installed=new HashSet<string>{B63GeneBankEnv.Owner};
        var initialized=true;
        var saveAvailable=true;
        var role=HostMultiplayerRole.SinglePlayer;
        HostGeneBankCarrierFilter? seen=null;
        var api=new StartupApi(id=>installed.Contains(id),isInitialized:()=>initialized,
            saveSessionAvailable:()=>saveAvailable,canWrite:()=>true,role:()=>role,
            geneBankCarrierQuery:(owner,filter)=>{
                seen=filter;
                return new HostGeneBankCarrierQueryResult(HostGeneBankReadStatus.Available,null,1,2,
                    Array.Empty<HostGeneBankCarrierEntry>());
            });
        var filter=new HostGeneBankCarrierFilter(HostEngineeringInfoVisibility.Full,SpeciesId:B63GeneBankEnv.SpeciesId);
        Assert.Equal(HostGeneBankReadStatus.Available,api.QueryGeneBankCarriers(B63GeneBankEnv.Owner,filter).Status);
        Assert.Same(filter,seen);
        Assert.Equal(HostGeneBankReadStatus.Unauthorized,
            api.QueryGeneBankCarriers("Missing.Mod",filter).Status);
        Assert.Equal(HostGeneBankReadStatus.Unauthorized,
            api.QueryGeneBankCarriers("Other.Owner",filter).Status);
        role=HostMultiplayerRole.Guest;
        Assert.Equal(HostGeneBankReadStatus.Unauthorized,
            api.QueryGeneBankCarriers(B63GeneBankEnv.Owner,filter).Status);
        role=HostMultiplayerRole.SinglePlayer;
        initialized=false;
        Assert.Equal(HostGeneBankReadStatus.Uninitialized,
            api.QueryGeneBankCarriers(B63GeneBankEnv.Owner,filter).Status);
        initialized=true;
        saveAvailable=false;
        Assert.Equal(HostGeneBankReadStatus.Unavailable,
            api.QueryGeneBankCarriers(B63GeneBankEnv.Owner,filter).Status);
        Assert.False(api.GetStatus().RemoteWritesEnabled);
        var noQuery=new StartupApi(id=>installed.Contains(id),isInitialized:()=>true,
            saveSessionAvailable:()=>true,role:()=>HostMultiplayerRole.SinglePlayer);
        Assert.Equal(HostGeneBankReadStatus.Unavailable,
            noQuery.QueryGeneBankCarriers(B63GeneBankEnv.Owner,filter).Status);
    }

    [Fact]
    public void CarrierSlotWriteRulesPrepareCarrierCreateAndMergeBindings()
    {
        var template=CarrierTemplate(1,new HostGeneBankColor(7,8,9),new[]
        {
            new KeyValuePair<string,string>("note","x")
        });
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"bank-c",3,trace:"trace-shared");
            B63GeneBankEnv.StoreCarrier(save,"bank-c");
            B63GeneBankEnv.TrackCarrier(save,"player-c",2,trace:"trace-shared");
            Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,
                new HostGeneBankState(new[]{B63GeneBankEnv.BankCarrier("bank-c",3,template)}),0));
        });
        // 部分取出到空槽 -> CreateOutput carrier
        var ids=env.Ids("slot-part");
        var partial=env.Planner().PlanWithdraw(
            env.WithdrawRequest("bank-c",2,3,0,1,2,requestId:"slot-part"),
            new[]{env.EmptyTarget(2)},env.Snapshot(),ids,B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,partial.Status);
        Assert.True(CoreSaveCodec.TryDecode(partial.Core!.CandidateJson,out var partialSnapshot)&&partialSnapshot!=null);
        var candidate=env.Restore(partialSnapshot!)!;
        var (bank,_)=env.Bank();
        var observations=HostGeneBankObservation.Build(B63GeneBankEnv.SaveId,bank,env.Core.Bindings).ToArray();
        var grid2=new B63SlotGrid(8);
        var specs=HostGeneBankSlotWriteRules.Prepare(env.Snapshot(),partial.Inventory,observations,
            B63GeneBankEnv.PlayerContainer,8,grid2.Read,env.Core.Bindings,candidate.Lifecycle.Find,
            B63GeneBankEnv.SaveId,partial.OutputTemplate,candidate.Lifecycle.FindCarrier,
            env.Core.InheritanceDefinitions);
        Assert.NotNull(specs);
        var create=Assert.Single(specs!);
        Assert.Equal(HostGeneBankSlotWriteKind.CreateOutput,create.Kind);
        Assert.True(create.IsCarrier);
        Assert.Equal(env.PlayerSlot(2),create.Address);
        Assert.Equal(ids.NewMaterialId,create.AfterMaterialId);
        Assert.Equal(2,create.AfterQuantity);
        Assert.Equal(template,create.OutputTemplate);

        // 部分取出合并到占用槽 -> MergeIntoStack carrier 绑定更新
        var ids2=env.Ids("slot-merge");
        var inventory=env.Snapshot(new GeneticInventorySlot(env.PlayerSlot(4),"player-c",2));
        var merge=env.Planner().PlanWithdraw(
            env.WithdrawRequest("bank-c",2,3,0,1,4,"player-c",2,requestId:"slot-merge"),
            new[]{env.OccupiedCarrierTarget(4,"player-c",2,template)},inventory,ids2,B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,merge.Status);
        Assert.True(CoreSaveCodec.TryDecode(merge.Core!.CandidateJson,out var mergeSnapshot)&&mergeSnapshot!=null);
        var candidate2=env.Restore(mergeSnapshot!)!;
        var observed=observations.Concat(new[]{env.ObserveCarrier(4,"player-c",2,template)}).ToArray();
        var oldBinding=InheritanceCarrierBindingCodec.Encode(new(1,B63GeneBankEnv.SaveId,"player-c"));
        var states=new List<HostGeneBankPhysicalSlotState?>();
        for(int i=0;i<8;i++)
            states.Add(i==4
                ?new HostGeneBankPhysicalSlotState(4,true,true,B63GeneBankEnv.LoadedItem,2,999,template,null,
                    template.Fingerprint(),true,oldBinding)
                :new HostGeneBankPhysicalSlotState(i,true,false,null,0,0,null,null,null,false,null));
        var specsMerge=HostGeneBankSlotWriteRules.Prepare(inventory,merge.Inventory,observed,
            B63GeneBankEnv.PlayerContainer,8,index=>states[index],env.Core.Bindings,candidate2.Lifecycle.Find,
            B63GeneBankEnv.SaveId,merge.OutputTemplate,candidate2.Lifecycle.FindCarrier,
            env.Core.InheritanceDefinitions);
        Assert.NotNull(specsMerge);
        var mergeSpec=Assert.Single(specsMerge!);
        Assert.Equal(HostGeneBankSlotWriteKind.MergeIntoStack,mergeSpec.Kind);
        Assert.True(mergeSpec.IsCarrier);
        Assert.Equal(oldBinding,mergeSpec.BeforeCarrierBinding);
        Assert.Equal(InheritanceCarrierBindingCodec.Encode(new(1,B63GeneBankEnv.SaveId,ids2.NewMaterialId)),
            mergeSpec.AfterCarrierBinding);
        Assert.Equal(4,mergeSpec.AfterQuantity);
        // 伪造载体绑定/模板不匹配的物理槽准备被拒绝
        var badObserved=new[]{observations[0],env.ObserveCarrier(4,"player-c",2,template) with
        {
            InheritanceCarrierBinding=InheritanceCarrierBindingCodec.Encode(new(1,B63GeneBankEnv.SaveId,"wrong"))
        }};
        Assert.Null(HostGeneBankSlotWriteRules.Prepare(inventory,merge.Inventory,badObserved,
            B63GeneBankEnv.PlayerContainer,8,index=>states[index],env.Core.Bindings,candidate2.Lifecycle.Find,
            B63GeneBankEnv.SaveId,merge.OutputTemplate,candidate2.Lifecycle.FindCarrier,
            env.Core.InheritanceDefinitions));
    }

    [Fact]
    public void CarrierGeneBankIntentsAreAcceptedByJournalWhitelistPersistedAndRecoverySafe()
    {
        var template=CarrierTemplate();
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"bank-c",3,trace:"trace-shared");
            B63GeneBankEnv.StoreCarrier(save,"bank-c");
            Assert.True(HostGeneBankStateCodec.TryWriteExtension(save,
                new HostGeneBankState(new[]{B63GeneBankEnv.BankCarrier("bank-c",3,template)}),0));
        });
        var ids=env.Ids("journal");
        var outcome=env.Planner().PlanWithdraw(
            env.WithdrawRequest("bank-c",2,3,0,1,2,requestId:"journal"),
            new[]{env.EmptyTarget(2)},env.Snapshot(),ids,B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,outcome.Status);
        Assert.NotNull(outcome.Core);
        var intent=new JointInventoryIntent(outcome.Core!,outcome.Inventory!);
        Assert.True(HostGeneBankIntentValidation.IsGeneBankInventoryOnly(intent));
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
        var tamperedPlan=new GeneticInventoryPlan(outcome.Inventory!.TransactionId,outcome.Inventory.AdapterId,
            outcome.Inventory.ExpectedRevision,outcome.Inventory.Changes.Select(change=>
                change with{After=change.After==null?null:change.After with{Quantity=change.After.Quantity+1}}).ToArray());
        Assert.False(HostGeneBankIntentValidation.IsGeneBankInventoryOnly(new JointInventoryIntent(
            outcome.Core!,tamperedPlan)));
        var directory=Path.Combine(Path.GetTempPath(),"sg-b63-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            string path=Path.Combine(directory,"journal.json");
            var journal=new HostJointRecoveryJournal(path,B63GeneBankEnv.SaveId);
            Assert.True(journal.TryBegin(intent));
            journal.MarkApplying(outcome.Core!.Id);
            Assert.Equal(InventoryApplyState.Unknown,journal.GetApplyState(outcome.Core.Id));
            var reloaded=new HostJointRecoveryJournal(path,B63GeneBankEnv.SaveId);
            Assert.Equal(InventoryApplyState.Unknown,reloaded.GetApplyState(outcome.Core.Id));
            Assert.Null(env.Store.Find(outcome.Core.Id));
            Assert.Equal(0,env.Store.Read().Revision);
        }
        finally
        {
            try{Directory.Delete(directory,true);}catch(IOException){}
            catch(UnauthorizedAccessException){}
        }
    }

    [Fact]
    public void CarrierDepositIsIdempotentConflictsOnDifferentPayloadAndConcurrentCandidateOnlyOneCommits()
    {
        var env=new B63GeneBankEnv(seed:(core,save)=>{
            B63GeneBankEnv.TrackCarrier(save,"carrier-1",5,trace:"trace-idem");
        });
        var template=CarrierTemplate();
        var inventory=env.Snapshot(new GeneticInventorySlot(env.PlayerSlot(0),"carrier-1",5));
        var request=env.DepositRequest(0,5,"carrier-1",5,0,0,"idem-req");
        var planA=env.Planner().PlanDeposit(request,env.SourceSlot(0,"carrier-1",5,template),inventory,
            env.Ids("idem"),B63GeneBankEnv.Time);
        var planB=env.Planner().PlanDeposit(request,env.SourceSlot(0,"carrier-1",5,template),inventory,
            env.Ids("idem"),B63GeneBankEnv.Time);
        Assert.Equal(HostGeneBankPlanStatus.Prepared,planA.Status);
        Assert.Equal(planA.Core!.Id,planB.Core!.Id);
        Assert.Equal(planA.Core.Fingerprint,planB.Core.Fingerprint);
        Assert.Equal(planA.Inventory!.Changes,planB.Inventory!.Changes);
        // 并发：先提交 A，B 使用旧修订/不同交易 ID 被拒绝；相同交易回执重放不重复扣料
        env.Commit(planA);
        var stateAfter=env.Current();
        Assert.Equal("core.stored",stateAfter.Lifecycle.FindCarrier("carrier-1")!.State);
        var transactions=new CoreTransactions(env.Store,env.Restore);
        var reused=transactions.Prepare(planA.Core.Id,planA.Core.Fingerprint,env.Raw().Revision,
            _=>true,out _,planA.Core.Events);
        Assert.Equal(TransactionStatus.Reused,reused.Status);
        var conflict=transactions.Prepare(planA.Core.Id,"different-fingerprint",env.Raw().Revision,
            _=>true,out _,planA.Core.Events);
        Assert.Equal(TransactionStatus.Conflict,conflict.Status);
        var oldRevision=transactions.Prepare(planB.Core.Id+"-other",planB.Core.Fingerprint,0,_=>true,out _,
            planB.Core.Events);
        Assert.NotEqual(TransactionStatus.Prepared,oldRevision.Status);
        Assert.Equal(1,env.Raw().Revision);
        Assert.Equal(5,stateAfter.Lifecycle.FindCarrier("carrier-1")!.Quantity);
        Assert.Single(env.Bank().State.Records);
    }
}
