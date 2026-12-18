using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B63HostEngineeringEconomyTests
{
    private sealed class Flag { internal bool Value; }

    private static HostEngineeringTestEnv EconomyEnv(Action<GeneticsCore,CoreSaveState>? seed=null,
        Action<IGeneticsHostPolicyRegistry>? policies=null)=>
        new(seed:seed,configurePolicies:policies,extractionFee:500,editingFee:2000,surcharge:1000);

    private static HostEngineeringInventoryView ExtractionView(HostEngineeringTestEnv env)=>
        env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,1),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,1)));

    private static HostEngineeringTestEnv EditEnv(Action<IGeneticsHostPolicyRegistry>? policies=null,int copies=1)
    {
        return EconomyEnv(seed:(core,save)=>{
            var target=HostEngineeringTestEnv.Record(core,new[]{"A","A"},new[]{"R","R"},new[]{"F","F"});
            save.Lifecycle.Track(target,"target",1,HostEngineeringTestEnv.Time,"seed-target");
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),
                "carrier-source",1,HostEngineeringTestEnv.Time,"seed-carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-growth","Growth",0,"a","carrier-source",quantity:copies);
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-color","Color",0,"r","carrier-source",quantity:copies);
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-flavor","Flavor",0,"f","carrier-source",quantity:copies);
        },policies);
    }

    private static HostEngineeringInventoryView EditView(HostEngineeringTestEnv env,int copies=1)=>
        env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"target",HostEngineeringTestEnv.SeedItem,1),
            SlotSpec.Carrier(1,"carrier-growth",copies),
            SlotSpec.Carrier(2,"carrier-color",copies),
            SlotSpec.Carrier(3,"carrier-flavor",copies)));

    [Fact]
    public void DefaultBaseRulesUseApprovedDefaultFeeValuesWithoutHardcodingInHost()
    {
        var env=EconomyEnv();
        var snapshot=env.PolicyRegistry.Snapshot();
        Assert.Equal(500,snapshot.BaseRules.Single(rule=>rule.Scope.Operation==HostGameplayOperationKind.Extraction&&
            rule.Kind==HostGameplayPolicyKind.GoldFee).BaseValue);
        Assert.Equal(2000,snapshot.BaseRules.Single(rule=>rule.Scope.Operation==HostGameplayOperationKind.GeneEditing&&
            rule.Kind==HostGameplayPolicyKind.GoldFee).BaseValue);
        Assert.Equal(1000,snapshot.BaseRules.Single(rule=>rule.Scope.Operation==HostGameplayOperationKind.GeneEditing&&
            rule.Kind==HostGameplayPolicyKind.ModificationSurcharge).BaseValue);
        // Host 自身不内置 Base 费用：无基础规则时工程报价 fail-closed
        var empty=new HostGameplayPolicyEngine(Array.Empty<HostGameplayPolicyRegistration>());
        var context=new HostGameplayPolicyContext(42,HostEngineeringTestEnv.SaveId,
            HostGameplayOperationKind.Extraction,1,HostEngineeringTestEnv.SpeciesId,"source",
            HostEngineeringTestEnv.HarvestItem,null,1,600,"spring");
        Assert.Equal(HostGameplayPolicyErrors.BaseMissing,empty.EvaluateEngineeringFee(context).ErrorCode);
    }

    [Fact]
    public void ExtractionFeeOrdinary500Profession375AndCeiling()
    {
        var active=new Flag();
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"seed-source");
        },extractionFee:500,editingFee:2000,surcharge:1000);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            env.Policies.RegisterGoldFeePolicy(new HostGameplayPolicyDefinition(
                    HostEngineeringTestEnv.Owner+".policy.gene_engineer.extraction",
                    HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                    "Gene Engineer: extraction",1),
                _=>active.Value
                    ?new HostGameplayPolicyAdjustment(0.75m,true)
                    :new HostGameplayPolicyAdjustment(1m,false)));
        var view=ExtractionView(env);
        var ordinary=env.Plan(env.ExtractRequest("req-extract-normal"),view,money:500);
        Assert.True(ordinary.Prepared,ordinary.ErrorCode);
        Assert.Equal(500,ordinary.Fee!.FinalCost);
        Assert.Equal(0,ordinary.MoneyAfter);
        Assert.Equal(1,ordinary.SourceMaterialCost);
        Assert.Equal(1,ordinary.BlankCarrierCost);
        Assert.Equal(1,ordinary.PhysicalWrites.Count(write=>write.AfterCarrier));

        active.Value=true;
        var profession=env.Plan(env.ExtractRequest("req-extract-prof"),view,money:500);
        Assert.True(profession.Prepared,profession.ErrorCode);
        Assert.Equal(375,profession.Fee!.FinalCost);
        Assert.Equal(0.75m,profession.Fee.Multiplier);
        Assert.Equal(125,profession.MoneyAfter);
        Assert.Equal(1,profession.SourceMaterialCost);
        Assert.Equal(1,profession.BlankCarrierCost);
        Assert.Equal(1,profession.PhysicalWrites.Count(write=>write.AfterCarrier));
        Assert.Contains(profession.Fee.Policies,line=>line.PolicyId.EndsWith("gene_engineer.extraction")&&
            line.Active&&line.Effective);
        // 375 精确可用；374 拒绝且状态不变
        active.Value=true;
        var insufficient=env.Plan(env.ExtractRequest("req-extract-poor"),view,money:374);
        Assert.False(insufficient.Prepared);
        Assert.Equal(HostEngineeringErrors.GoldInsufficient,insufficient.ErrorCode);
        Assert.Equal(0,env.Raw().Revision);
    }

    [Fact]
    public void EditFeeSingle3000AndThree5000WithProfession2250And3750()
    {
        var active=new Flag();
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","A"},new[]{"R","R"},new[]{"F","F"}),
                "target",1,HostEngineeringTestEnv.Time,"seed-target");
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),
                "carrier-source",1,HostEngineeringTestEnv.Time,"seed-carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-growth","Growth",0,"a","carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-color","Color",0,"r","carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-flavor","Flavor",0,"f","carrier-source");
        },editingFee:2000,surcharge:1000,extractionFee:500);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            env.Policies.RegisterGoldFeePolicy(new HostGameplayPolicyDefinition(
                    HostEngineeringTestEnv.Owner+".policy.gene_engineer.edit",
                    HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.GeneEditing),
                    "Gene Engineer: edit",1),
                context=>{
                    Assert.Equal(1,context.EffectiveModificationCount);
                    return active.Value
                        ?new HostGameplayPolicyAdjustment(0.75m,true)
                        :new HostGameplayPolicyAdjustment(1m,false);
                }));
        // 该策略在每个用例中会被调用多次（1 项或 3 项），单独验证 3 项时可再用计数器记录
        int observedModifications=0;
        var env3=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","A"},new[]{"R","R"},new[]{"F","F"}),
                "target",1,HostEngineeringTestEnv.Time,"seed-target");
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),
                "carrier-source",1,HostEngineeringTestEnv.Time,"seed-carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-growth","Growth",0,"a","carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-color","Color",0,"r","carrier-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-flavor","Flavor",0,"f","carrier-source");
        },editingFee:2000,surcharge:1000,extractionFee:500);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            env3.Policies.RegisterGoldFeePolicy(new HostGameplayPolicyDefinition(
                    HostEngineeringTestEnv.Owner+".policy.gene_engineer.edit",
                    HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.GeneEditing),
                    "Gene Engineer: edit",1),
                context=>{
                    observedModifications=context.EffectiveModificationCount;
                    return active.Value
                        ?new HostGameplayPolicyAdjustment(0.75m,true)
                        :new HostGameplayPolicyAdjustment(1m,false);
                }));
        var singleView=EditView(env);
        var single=env.Plan(env.EditRequest(new[]
        {
            new HostEngineeringReplacement("Growth",0,new("player","1"))
        },"req-edit-one"),singleView,money:3000);
        Assert.True(single.Prepared,single.ErrorCode);
        Assert.Equal(1,single.Fee!.ModificationCount);
        Assert.Equal(1000,single.Fee.ModificationSurchargeTotal);
        Assert.Equal(3000,single.Fee.FinalCost);
        active.Value=true;
        var singleProf=env.Plan(env.EditRequest(new[]{new HostEngineeringReplacement("Growth",0,new("player","1"))},
            "req-edit-one-prof"),singleView,money:2250);
        Assert.True(singleProf.Prepared,singleProf.ErrorCode);
        Assert.Equal(2250,singleProf.Fee!.FinalCost);
        Assert.Equal(1,singleProf.LoadedCarrierCost);

        active.Value=false;
        var threeView=EditView(env3);
        var three=env3.Plan(env3.EditRequest(new[]
        {
            new HostEngineeringReplacement("Growth",0,new("player","1")),
            new HostEngineeringReplacement("Color",0,new("player","2")),
            new HostEngineeringReplacement("Flavor",0,new("player","3"))
        },"req-edit-three"),threeView,money:5000);
        Assert.True(three.Prepared,three.ErrorCode);
        Assert.Equal(3,three.Fee!.ModificationCount);
        Assert.Equal(3000,three.Fee.ModificationSurchargeTotal);
        Assert.Equal(5000,three.Fee.FinalCost);
        Assert.Equal(3,observedModifications);
        Assert.Equal(3,three.LoadedCarrierCost);
        active.Value=true;
        var threeProf=env3.Plan(env3.EditRequest(new[]
        {
            new HostEngineeringReplacement("Growth",0,new("player","1")),
            new HostEngineeringReplacement("Color",0,new("player","2")),
            new HostEngineeringReplacement("Flavor",0,new("player","3"))
        },"req-edit-three-prof"),threeView,money:3750);
        Assert.True(threeProf.Prepared,threeProf.ErrorCode);
        Assert.Equal(3750,threeProf.Fee!.FinalCost);
        Assert.Equal(3,threeProf.LoadedCarrierCost);
        Assert.Equal(3,observedModifications);
    }

    [Fact]
    public void PolicyCombinationRoundingEffectiveCountAndPreviewExecuteConsistency()
    {
        var active=new Flag();
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"seed-source");
        },extractionFee:500,editingFee:2000,surcharge:1000);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            env.Policies.RegisterGoldFeePolicy(new HostGameplayPolicyDefinition(
                    HostEngineeringTestEnv.Owner+".policy.ceil",
                    HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                    "Ceil",1),
                _=>new HostGameplayPolicyAdjustment(0.7501m)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            env.Policies.RegisterGoldFeePolicy(new HostGameplayPolicyDefinition(
                    HostEngineeringTestEnv.Owner+".policy.extra",
                    HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                    "Extra",1),
                _=>new HostGameplayPolicyAdjustment(0.5m)));
        var view=ExtractionView(env);
        var before=CoreSaveCodec.Encode(env.Raw());
        var plan=env.Plan(env.ExtractRequest("req-round"),view,money:10000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        // 0.7501*0.5=0.37505; 500*0.37505=187.525 -> ceil 188
        Assert.Equal(188,plan.Fee!.FinalCost);
        Assert.Equal(0.37505m,plan.Fee.Multiplier);
        Assert.Equal(before,CoreSaveCodec.Encode(env.Raw()));
        Assert.Null(env.Store.Find(plan.TransactionId));
        // 预览后费用变化：旧预期费用/凭证被拒绝
        var stale=env.ExtractRequest("req-round",expectedGold:500,planToken:plan.PlanToken);
        Assert.Equal(HostEngineeringErrors.PlanChanged,HostEngineeringExpectations.Check(plan,stale));
        // 执行提交后状态真实变化（来源/空白载体消耗、新载体、金币扣除）
        env.CommitCore(plan);
        var state=env.Current();
        Assert.Equal("core.consumed",state.Lifecycle.Find("source")!.State);
        var resultCarrier=state.Lifecycle.FindCarrier(plan.ResultId!)!;
        Assert.Equal("core.active",resultCarrier.State);
        Assert.Equal(1,resultCarrier.Quantity);
        Assert.Equal(10000-188,plan.MoneyAfter);
        Assert.Equal("A",resultCarrier.Carrier.Payload!.AlleleId);
        Assert.Equal(1,env.Raw().Revision);
        // 提交后旧预览计划不能重放：修订变化/状态缺失导致拒绝
        var replay=env.Plan(env.ExtractRequest("req-round-2"),view with{Slots=view.Slots.Select(s=>
            s.Address.SlotId=="0"?s with{Quantity=0}:s).ToArray()},money:10000);
        Assert.False(replay.Prepared);
    }

    [Fact]
    public void PreviewAfterProfessionPolicyOrStateChangeRejectsStaleConfirmationAndReprices()
    {
        var active=new Flag();
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"seed-source");
        },extractionFee:500,editingFee:2000,surcharge:1000);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            env.Policies.RegisterGoldFeePolicy(new HostGameplayPolicyDefinition(
                    HostEngineeringTestEnv.Owner+".policy.gene_engineer.extraction",
                    HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                    "Gene Engineer: extraction",1),
                _=>active.Value
                    ?new HostGameplayPolicyAdjustment(0.75m,true)
                    :new HostGameplayPolicyAdjustment(1m,false)));
        var view=ExtractionView(env);
        var normal=env.Plan(env.ExtractRequest("req-preview-state"),view,money:500);
        Assert.True(normal.Prepared,normal.ErrorCode);
        Assert.Equal(500,normal.Fee!.FinalCost);
        active.Value=true;
        var repricedRequest=env.ExtractRequest("req-preview-state") with
        {
            ExpectedGoldCost=500,ExpectedPlanToken=normal.PlanToken
        };
        var repriced=env.Plan(repricedRequest,view,money:500);
        Assert.True(repriced.Prepared,repriced.ErrorCode);
        Assert.Equal(375,repriced.Fee!.FinalCost);
        Assert.NotEqual(normal.PlanToken,repriced.PlanToken);
        Assert.Equal(HostEngineeringErrors.PlanChanged,HostEngineeringExpectations.Check(repriced,repricedRequest));
        // 同一状态下视图/候选槽位变化也改变计划凭证
        var newView=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,1),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,2)));
        var changedSlots=env.Plan(env.ExtractRequest("req-preview-state-3"),newView,money:500);
        Assert.True(changedSlots.Prepared,changedSlots.ErrorCode);
        Assert.NotEqual(normal.PlanToken,changedSlots.PlanToken);
        Assert.Equal(HostEngineeringErrors.PlanChanged,HostEngineeringExpectations.Check(changedSlots,
            env.ExtractRequest("req-preview-state-3") with{ExpectedPlanToken=normal.PlanToken}));
        // 状态变化（来源被消耗）后旧视图/旧请求不可重放，必须重新预览
        env.CommitCore(normal);
        var afterState=env.Plan(env.ExtractRequest("req-preview-state-2"),view,money:500);
        Assert.False(afterState.Prepared);
        Assert.Equal(HostEngineeringErrors.InventoryInvalid,afterState.ErrorCode);
    }

    [Fact]
    public void UnlockRulesAreEnforcedByHostAtPreviewAndExecutionAndFailClosed()
    {
        int? skillLevel=4;
        bool throwUnlock=false;
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"seed-source");
        },extractionFee:500,editingFee:2000,surcharge:1000);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            env.Policies.RegisterEngineeringUnlock(new HostEngineeringUnlockDefinition(
                    HostEngineeringTestEnv.Owner+".unlock.extraction",
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),"Extraction Lv5",1),
                context=>{
                    if(throwUnlock)throw new InvalidOperationException("skill state unavailable");
                    return context.Operation==HostEngineeringOperation.Extraction&&
                        skillLevel is int level&&level>=5;
                }));
        var view=ExtractionView(env);
        var locked=env.Plan(env.ExtractRequest("req-locked"),view,money:10000);
        Assert.False(locked.Prepared);
        Assert.False(locked.Unlocked);
        Assert.Equal(HostEngineeringErrors.Locked,locked.ErrorCode);
        Assert.Contains(HostEngineeringTestEnv.Owner+".unlock.extraction",locked.FailedUnlocks);
        skillLevel=5;
        var unlocked=env.Plan(env.ExtractRequest("req-unlocked"),view,money:10000);
        Assert.True(unlocked.Prepared,unlocked.ErrorCode);
        Assert.True(unlocked.Unlocked);
        skillLevel=null; // 技能状态不确定 -> fail closed
        var unknown=env.Plan(env.ExtractRequest("req-unknown"),view,money:10000);
        Assert.False(unknown.Prepared);
        Assert.Equal(HostEngineeringErrors.Locked,unknown.ErrorCode);
        throwUnlock=true;
        var exception=env.Plan(env.ExtractRequest("req-throw"),view,money:10000);
        Assert.False(exception.Prepared);
        Assert.Equal(HostGameplayPolicyErrors.UnlockInvalid,exception.ErrorCode);
        Assert.Equal(0,env.Raw().Revision);
        // 未注册解锁规则的第三方契约：Host 默认开放（B6.2 既有语义），由第三方基础规则自行决定
        var plain=new HostGameplayPolicyRegistry();
        var engine=new HostGameplayPolicyEngine(Array.Empty<HostGameplayPolicyRegistration>());
        Assert.True(engine.EvaluateEngineeringUnlocks(new HostEngineeringUnlockContext(42,"save",
            HostEngineeringOperation.Extraction,"species","m","item","def",null,1,600,"spring"),
            out var failed,out var error));
        Assert.Empty(failed);
        Assert.Null(error);
    }

    [Fact]
    public void FeePolicyInvalidValuesOverflowAndMissingBaseRejectWithoutStateChange()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"seed-source");
        },extractionFee:500,editingFee:2000,surcharge:1000);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            env.Policies.RegisterGoldFeePolicy(new HostGameplayPolicyDefinition(
                    HostEngineeringTestEnv.Owner+".policy.bad",
                    HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                    "Bad",1),
                _=>new HostGameplayPolicyAdjustment(1.23456m)));
        var bad=env.Plan(env.ExtractRequest("req-bad"),ExtractionView(env),money:10000);
        Assert.False(bad.Prepared);
        Assert.Equal(HostGameplayPolicyErrors.PolicyInvalid,bad.ErrorCode);
        Assert.Equal(0,env.Raw().Revision);
        // 多改造数量导致附加费用溢出
        var engine=env.Engine();
        var overflowContext=new HostGameplayPolicyContext(42,HostEngineeringTestEnv.SaveId,
            HostGameplayOperationKind.GeneEditing,1,HostEngineeringTestEnv.SpeciesId,"m",
            HostEngineeringTestEnv.SeedItem,null,1,600,"spring",null,1,1,HostEngineeringTestEnv.SeedItem)
        {
            EffectiveModificationCount=int.MaxValue
        };
        Assert.Equal(HostGameplayPolicyErrors.Overflow,engine.EvaluateEngineeringFee(overflowContext).ErrorCode);
        // 非法策略返回非活跃但倍率非 1
        var env2=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"seed-source");
        },extractionFee:500,editingFee:2000,surcharge:1000);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            env2.Policies.RegisterGoldFeePolicy(new HostGameplayPolicyDefinition(
                    HostEngineeringTestEnv.Owner+".policy.inactive",
                    HostGameplayPolicyKind.GoldFee,new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),
                    "InactiveBad",1),
                _=>new HostGameplayPolicyAdjustment(0.5m,false)));
        var inactive=env2.Plan(env2.ExtractRequest("req-inactive"),ExtractionView(env2),money:10000);
        Assert.False(inactive.Prepared);
        Assert.Equal(HostGameplayPolicyErrors.PolicyInvalid,inactive.ErrorCode);
    }
}
