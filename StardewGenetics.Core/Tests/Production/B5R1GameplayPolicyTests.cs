using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B5R1GameplayPolicyTests
{
    private const string Owner="Demo.Rules";
    private const string OtherOwner="Other.Rules";

    private static HostGameplayPolicyContext NurseryContext(int quantity=1,long playerId=42,int day=1,
        int secondSlotQuantity=0,string? variant=null)=>
        new(playerId,"save-b5r1",HostGameplayOperationKind.Nursery,quantity,"species.crop","mat-harvest",
            "(O)101",null,day,1200,"spring",variant,quantity,quantity,"(O)Seedling");

    private static HostGameplayPolicyContext HybridContext(int quantity=3,long playerId=42,bool cross=true)=>
        new(playerId,"save-b5r1",HostGameplayOperationKind.ArtificialHybridization,quantity,"species.crop",
            "mat-parent","(O)Seedling",null,3,1200,"spring",cross?"cross":"self",cross?2:1,quantity,null);

    private static HostGameplayPolicyContext ClonalContext(int baseOutput=1,long playerId=42)=>
        new(playerId,"save-b5r1",HostGameplayOperationKind.ClonalProduction,1,"species.crop","mat-harvest",
            "(O)101","(BC)25",4,1200,"spring",null,1,baseOutput,"(O)102");

    private static HostGameplayPolicyScope Scope(HostGameplayOperationKind operation)=>
        new(operation);

    private static HostGameplayBaseRuleDefinition Rule(string id,HostGameplayPolicyKind kind,
        HostGameplayOperationKind operation,int value)=>
        new(Owner+"."+id,kind,Scope(operation),value,"rule "+id,1,"rule description");

    private static (HostGameplayPolicyRegistry Registry,IGeneticsHostPolicyRegistry Scoped) NewRegistry(
        string owner=Owner)
    {
        var registry=new HostGameplayPolicyRegistry();
        return (registry,registry.ForOwner(owner));
    }

    private static HostGameplayPolicyEngine BaseNurseryEngine(bool withBreeder=true,bool withPropagation=true,
        Action<string>? log=null,int nurseryFee=20,int consumptionBase=1,int outputBase=1,int hybridizationFee=10)
    {
        var (registry,scoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            scoped.RegisterBaseRule(Rule("rule.nursery.fee",HostGameplayPolicyKind.GoldFee,
                HostGameplayOperationKind.Nursery,nurseryFee)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            scoped.RegisterBaseRule(Rule("rule.nursery.consume",HostGameplayPolicyKind.MaterialConsumption,
                HostGameplayOperationKind.Nursery,consumptionBase)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            scoped.RegisterBaseRule(Rule("rule.nursery.output",HostGameplayPolicyKind.OutputQuantity,
                HostGameplayOperationKind.Nursery,outputBase)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            scoped.RegisterBaseRule(Rule("rule.hybrid.fee",HostGameplayPolicyKind.GoldFee,
                HostGameplayOperationKind.ArtificialHybridization,hybridizationFee)));
        if(withBreeder)
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(Owner+".policy.breeder.nursery",HostGameplayPolicyKind.GoldFee,
                    Scope(HostGameplayOperationKind.Nursery),"Breeder nursery",1,"fee -25%"),
                _=>new HostGameplayPolicyAdjustment(0.75m)));
        if(withPropagation)
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
                scoped.RegisterMaterialConsumptionPolicy(
                    new HostGameplayPolicyDefinition(Owner+".policy.propagation.resource",
                        HostGameplayPolicyKind.MaterialConsumption,Scope(HostGameplayOperationKind.Nursery),
                        "Propagation nursery resource",1,"resource -20%"),
                    _=>new HostGameplayPolicyAdjustment(0.8m)));
        return registry.TryFreeze(log)!;
    }

    [Fact]
    public void StartupApiBreedingDeduplicatesRequestsAndBlocksGuestWrites()
    {
        var role=HostMultiplayerRole.SinglePlayer;
        int calls=0;
        var api=new StartupApi(_=>true,isInitialized:()=>true,saveSessionAvailable:()=>true,canWrite:()=>true,
            role:()=>role,breedingSnapshot:_=>new HostBreedingSnapshot(HostBreedingReadStatus.Available),
            breedingOperation:(_,request)=>
            {
                calls++;
                return new HostBreedingOperationResult(HostOperationStatus.Completed,BatchId:"batch");
            });
        var request=new HostBreedingRequest("request-1",HostBreedingAction.Nursery,1,2,SourceSlot:0,Quantity:1)
        {
            ExpectedGoldCost=15,
            ExpectedMaterialConsumption=1,
            ExpectedOutputQuantity=1
        };
        Assert.Equal(HostOperationStatus.Completed,api.SubmitBreedingOperation(Owner,request).Status);
        Assert.Equal(HostOperationStatus.Reused,api.SubmitBreedingOperation(Owner,request).Status);
        Assert.Equal(1,calls);
        Assert.Equal(HostOperationStatus.Rejected,
            api.SubmitBreedingOperation(Owner,request with{Quantity=2}).Status);
        role=HostMultiplayerRole.Guest;
        Assert.Equal(HostOperationStatus.Unauthorized,api.SubmitBreedingOperation(Owner,
            request with{RequestId="request-2"}).Status);
        Assert.Equal(1,calls);
        Assert.Equal(HostBreedingReadStatus.Unauthorized,api.GetBreeding(Owner).Status);
    }

    [Fact]
    public void PhysicalInventoryGuardAllowsOnlyProvenUnboundOutputIncrease()
    {
        var sourceAddress=new InventoryAddress("game","player","0");
        var address=new InventoryAddress("game","machine","0");
        var beforeSource=new GeneticInventorySlot(sourceAddress,"source",4);
        var snapshot=new GeneticInventorySnapshot("game",3,new[]{beforeSource});
        var sourceObservation=new ObservedInventorySlot(sourceAddress,"source-binding",4,
            PhysicalFingerprint:"source-fingerprint");
        var baselineObservation=new ObservedInventorySlot(address,null,1,"pack.plant",
            GeneticMaterialKind.Individual,"fingerprint",RequireSpeciesMapping:true);
        var clonalPlan=new GeneticInventoryPlan("tx","game",3,new[]
        {
            new InventorySlotChange(sourceAddress,beforeSource,
                new GeneticInventorySlot(sourceAddress,"source",3)),
            new InventorySlotChange(address,null,new GeneticInventorySlot(address,"clone",2))
        });
        var observations=new[]{sourceObservation,baselineObservation};

        // 普通守卫保持严格等量：未绑定实体槽不能借普通计划、单输出计划或已绑定物品增加数量。
        Assert.Null(PhysicalInventoryGuard.ForPlan(snapshot,clonalPlan,observations));
        var singleIncreasePlan=new GeneticInventoryPlan("ordinary-increase","game",3,new[]
        {
            new InventorySlotChange(address,null,new GeneticInventorySlot(address,"clone",2))
        });
        Assert.Null(PhysicalInventoryGuard.ForPlan(snapshot,singleIncreasePlan,new[]{baselineObservation}));
        Assert.Null(PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,singleIncreasePlan,
            new[]{baselineObservation}));
        // 仅受控克隆专用守卫允许一个来源消耗 + 一个未绑定实体输出按计划增加。
        var guard=PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,clonalPlan,observations);
        Assert.NotNull(guard);
        Assert.Equal(2,guard!.Requirements.Count);
        Assert.Equal(baselineObservation,guard.Requirements.Single(item=>item.Address==address).Expected);
        Assert.True(guard.Matches(3,observations,new[]{"player","machine"},"game"));
        var increased=baselineObservation with{Quantity=2};
        Assert.False(guard.Matches(3,new[]{sourceObservation,increased},new[]{"player","machine"},"game"));
        Assert.Null(PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,clonalPlan,
            new[]{sourceObservation,baselineObservation with{Binding="bound"}}));
        Assert.Null(PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,clonalPlan,
            new[]{sourceObservation with{Binding=null},baselineObservation}));
        Assert.Null(PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,
            new GeneticInventoryPlan("same-material","game",3,new[]
            {
                new InventorySlotChange(sourceAddress,beforeSource,
                    new GeneticInventorySlot(sourceAddress,"source",3)),
                new InventorySlotChange(address,null,new GeneticInventorySlot(address,"source",2))
            }),observations));
        Assert.Null(PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,
            new GeneticInventoryPlan("unreduced-source","game",3,new[]
            {
                new InventorySlotChange(sourceAddress,beforeSource,beforeSource),
                new InventorySlotChange(address,null,new GeneticInventorySlot(address,"clone",2))
            }),observations));
        Assert.False(guard.Matches(3,new[]{sourceObservation,baselineObservation with{Binding="bound"}},
            new[]{"player","machine"},"game"));
        Assert.False(guard.Matches(3,new[]{sourceObservation,baselineObservation with{PhysicalFingerprint="changed"}},
            new[]{"player","machine"},"game"));
        var equalPlan=new GeneticInventoryPlan("tx","game",3,new[]
        {
            new InventorySlotChange(sourceAddress,beforeSource,
                new GeneticInventorySlot(sourceAddress,"source",3)),
            new InventorySlotChange(address,null,new GeneticInventorySlot(address,"clone",1))
        });
        Assert.NotNull(PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,equalPlan,observations));
        Assert.NotNull(PhysicalInventoryGuard.ForPlan(snapshot,new GeneticInventoryPlan("founder","game",3,
            new[]{new InventorySlotChange(address,null,new GeneticInventorySlot(address,"founder",1))}),
            new[]{baselineObservation}));
        var decreasedPlan=new GeneticInventoryPlan("tx","game",3,new[]
        {
            new InventorySlotChange(sourceAddress,beforeSource,
                new GeneticInventorySlot(sourceAddress,"source",3)),
            new InventorySlotChange(address,null,new GeneticInventorySlot(address,"clone",0))
        });
        Assert.Null(PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,decreasedPlan,observations));
        Assert.Null(PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,
            new GeneticInventoryPlan("ordinary","game",3,new[]
            {
                new InventorySlotChange(address,null,new GeneticInventorySlot(address,"clone",2))
            }),new[]{baselineObservation}));
        var observedLower=baselineObservation with{Quantity=3};
        Assert.Null(PhysicalInventoryGuard.ForControlledClonalOutput(snapshot,clonalPlan,
            new[]{sourceObservation,observedLower}));
    }

    [Fact]
    public void RegistryRejectsDuplicatesForeignNamespaceInvalidAndFreezes()
    {
        var (registry,scoped)=NewRegistry();
        var rule=Rule("rule.duplicate",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,20);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterBaseRule(rule));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate,scoped.RegisterBaseRule(rule));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.ForeignNamespace,scoped.RegisterBaseRule(
            rule with{Id="Other.Rules.rule.foreign"}));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.ForeignNamespace,scoped.RegisterBaseRule(
            rule with{Id="Other.Rules.rule.x"}));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate,scoped.RegisterBaseRule(
            rule with{Id=Owner+".rule.clonal.base",Kind=HostGameplayPolicyKind.OutputQuantity,
                Scope=Scope(HostGameplayOperationKind.ClonalProduction)}));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate,scoped.RegisterBaseRule(
            rule with{Id=Owner+".rule.negative",BaseValue=-1}));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate,scoped.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.wrong-kind",HostGameplayPolicyKind.OutputQuantity,
                Scope(HostGameplayOperationKind.Nursery),"wrong"),
            _=>new HostGameplayPolicyAdjustment(1m)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate,scoped.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.unsupported-kind",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.ClonalProduction),"unsupported"),
            _=>new HostGameplayPolicyAdjustment(1m)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.InvalidOrDuplicate,scoped.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.null",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.Nursery),"null"),null!));
        // 注册容量上限：总数 128，超过返回 LimitReached。
        int extra=1;
        while(registry.Count<HostGameplayPolicyRegistry.MaximumRegistrations)
        {
            var status=scoped.RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(Owner+".policy.fill"+extra.ToString(),HostGameplayPolicyKind.GoldFee,
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Nursery,"species.fill"+extra.ToString()),
                    "fill"+extra.ToString()),
                _=>new HostGameplayPolicyAdjustment(1m));
            if(status!=HostGameplayPolicyRegistrationStatus.Registered)
            {
                Assert.Equal(HostGameplayPolicyRegistrationStatus.LimitReached,status);
                break;
            }
            extra++;
        }
        Assert.Equal(HostGameplayPolicyRegistrationStatus.LimitReached,scoped.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.overflow",HostGameplayPolicyKind.GoldFee,
                new HostGameplayPolicyScope(HostGameplayOperationKind.Nursery,"species.overflow"),"overflow"),
            _=>new HostGameplayPolicyAdjustment(1m)));

        var snapshot=registry.Snapshot();
        Assert.False(snapshot.Frozen);
        var engine=registry.TryFreeze();
        Assert.NotNull(engine);
        Assert.True(registry.Snapshot().Frozen);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Closed,scoped.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.after-freeze",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.Nursery),"late"),
            _=>new HostGameplayPolicyAdjustment(1m)));

        var access=new HostGameplayPolicyAccess(registry,id=>id==Owner);
        Assert.False(access.Register(Owner,_=>{}));
        var open=new HostGameplayPolicyRegistry();
        var openAccess=new HostGameplayPolicyAccess(open,id=>id==Owner);
        Assert.False(openAccess.Register(OtherOwner,_=>{}));
        Assert.False(openAccess.Register(Owner,null));
        Assert.True(openAccess.Register(Owner,r=>Assert.Equal(
            HostGameplayPolicyRegistrationStatus.Registered,
            r.RegisterBaseRule(Rule("rule.access",HostGameplayPolicyKind.GoldFee,
                HostGameplayOperationKind.Nursery,20)))));
    }

    [Fact]
    public void StartupApiExposesGameplayPoliciesRegistrationFreezeAndGuestRejection()
    {
        var installed=new HashSet<string>{Owner};
        bool initialized=true,saveAvailable=true;
        var role=HostMultiplayerRole.SinglePlayer;
        HostGameplayQuoteResult PreviewCallback(string owner,HostGameplayPreviewRequest? request)=>
            new(HostGameplayQuoteStatus.Available,null,new HostGameplayQuote(request!.Operation,request.Quantity,
                20,20*request.Quantity,20*request.Quantity,1m,null,null,1m,null,null,1m,
                Array.Empty<HostGameplayPolicyLine>()),1,1);
        var api=new StartupApi(id=>installed.Contains(id),isInitialized:()=>initialized,
            saveSessionAvailable:()=>saveAvailable,role:()=>role,
            gameplayPreview:PreviewCallback);
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.GameplayPolicies));
        Assert.True(api.RegisterGameplayPolicies(Owner,r=>Assert.Equal(
            HostGameplayPolicyRegistrationStatus.Registered,
            r.RegisterBaseRule(Rule("rule.startup",HostGameplayPolicyKind.GoldFee,
                HostGameplayOperationKind.Nursery,20)))));
        Assert.False(api.RegisterGameplayPolicies(OtherOwner,_=>{}));
        Assert.NotNull(api.GetGameplayPolicies(Owner));
        Assert.Null(api.GetGameplayPolicies(OtherOwner));
        Assert.False(api.GetGameplayPolicies(Owner)!.Frozen);

        role=HostMultiplayerRole.Guest;
        var guest=api.PreviewGameplayOperation(Owner,new HostGameplayPreviewRequest(
            HostGameplayOperationKind.Nursery,0,Quantity:1));
        Assert.Equal(HostGameplayQuoteStatus.Unauthorized,guest.Status);
        Assert.Equal("host.main_player_required",guest.ErrorCode);
        role=HostMultiplayerRole.SinglePlayer;
        Assert.Equal(HostGameplayQuoteStatus.Unauthorized,
            api.PreviewGameplayOperation(OtherOwner,new HostGameplayPreviewRequest(
                HostGameplayOperationKind.Nursery,0)).Status);
        Assert.Equal(HostGameplayQuoteStatus.InvalidRequest,
            api.PreviewGameplayOperation(Owner,null).Status);
        initialized=false;
        Assert.Equal(HostGameplayQuoteStatus.Uninitialized,
            api.PreviewGameplayOperation(Owner,new HostGameplayPreviewRequest(
                HostGameplayOperationKind.Nursery,0)).Status);
        initialized=true;
        saveAvailable=true;
        var available=api.PreviewGameplayOperation(Owner,new HostGameplayPreviewRequest(
            HostGameplayOperationKind.Nursery,0,Quantity:2));
        Assert.Equal(HostGameplayQuoteStatus.Available,available.Status);
        Assert.Equal(40,available.Quote!.GoldCost);

        api.Complete(new GeneticsCore());
        Assert.True(api.GetGameplayPolicies(Owner)!.Frozen);
        Assert.False(api.RegisterGameplayPolicies(Owner,_=>{}));
        Assert.NotNull(api.GameplayPolicyEngine);
    }

    [Fact]
    public void GoldFeeCombinesMultipliersDeterministicallyWithUnifiedRoundingAndFreeOperations()
    {
        var (registry1,r1)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,r1.RegisterBaseRule(
            Rule("rule.fee",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,1000)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,r1.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.z",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.Nursery),"z"),_=>new HostGameplayPolicyAdjustment(0.8m)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,r1.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.a",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.Nursery),"a"),_=>new HostGameplayPolicyAdjustment(0.75m)));
        var engine1=registry1.TryFreeze()!;
        var result1=engine1.Evaluate(NurseryContext(quantity:1),0,false,HostGameplayRemainderState.Empty);
        Assert.True(result1.Success,result1.ErrorCode);
        Assert.Equal(600,result1.GoldCost);
        Assert.Equal(0.6m,result1.Quote!.GoldMultiplier);
        Assert.Equal(new[]{Owner+".policy.a",Owner+".policy.z"},
            result1.Quote.Policies.Select(line=>line.PolicyId).ToArray());

        // 不同注册顺序得到相同结果与策略顺序。
        var (registry2,r2)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,r2.RegisterBaseRule(
            Rule("rule.fee",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,1000)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,r2.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.a",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.Nursery),"a"),_=>new HostGameplayPolicyAdjustment(0.75m)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,r2.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.z",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.Nursery),"z"),_=>new HostGameplayPolicyAdjustment(0.8m)));
        var result2=registry2.TryFreeze()!.Evaluate(NurseryContext(quantity:1),0,false,
            HostGameplayRemainderState.Empty);
        Assert.True(result2.Success);
        Assert.Equal(600,result2.GoldCost);
        Assert.Equal(0.6m,result2.Quote!.GoldMultiplier);
        Assert.Equal(new[]{Owner+".policy.a",Owner+".policy.z"},
            result2.Quote.Policies.Select(line=>line.PolicyId).ToArray());

        // 第三方策略组合（不同命名空间）与基础规则独立注册。
        var thirdParty=new HostGameplayPolicyRegistry();
        var thirdScoped=thirdParty.ForOwner(OtherOwner);
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,thirdScoped.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(OtherOwner+".policy.extra",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.Nursery),"third party"),
            _=>new HostGameplayPolicyAdjustment(0.5m)));
        var combinedRegistry=new HostGameplayPolicyRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            combinedRegistry.ForOwner(Owner).RegisterBaseRule(Rule("rule.fee",
                HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,1000)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            combinedRegistry.ForOwner(Owner).RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(Owner+".policy.base",HostGameplayPolicyKind.GoldFee,
                    Scope(HostGameplayOperationKind.Nursery),"base"),
                _=>new HostGameplayPolicyAdjustment(0.75m)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
            combinedRegistry.ForOwner(OtherOwner).RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(OtherOwner+".policy.extra",HostGameplayPolicyKind.GoldFee,
                    Scope(HostGameplayOperationKind.Nursery),"third party"),
                _=>new HostGameplayPolicyAdjustment(0.8m)));
        var combined=combinedRegistry.TryFreeze()!.Evaluate(NurseryContext(quantity:1),0,false,
            HostGameplayRemainderState.Empty);
        Assert.True(combined.Success);
        Assert.Equal(600,combined.GoldCost); // 1000 × 0.75 × 0.8 跨命名空间确定性组合
        Assert.Equal(2,combined.Quote!.Policies.Count);

        // 统一取整：半值远离零，且一次操作仅对最终总额取整一次。
        var (roundingRegistry,roundingScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,roundingScoped.RegisterBaseRule(
            Rule("rule.round",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,10)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,roundingScoped.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.round",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.Nursery),"round"),
            _=>new HostGameplayPolicyAdjustment(0.75m)));
        var rounding=roundingRegistry.TryFreeze()!;
        Assert.Equal(8,rounding.Evaluate(NurseryContext(quantity:1),0,false,HostGameplayRemainderState.Empty)
            .GoldCost); // 7.5 -> 8
        Assert.Equal(23,rounding.Evaluate(NurseryContext(quantity:3),0,false,HostGameplayRemainderState.Empty)
            .GoldCost); // 22.5 -> 23 once for batch
        Assert.Equal(8+8+8,3*rounding.Evaluate(NurseryContext(quantity:1),0,false,
            HostGameplayRemainderState.Empty).GoldCost); // 逐次单独取整与批量不同（金币取整明确例外）

        // 合法免费操作与零倍率；基础规则缺失时 fail-closed。
        var (freeRegistry,freeScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,freeScoped.RegisterBaseRule(
            Rule("rule.free",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,0)));
        var freeEngine=freeRegistry.TryFreeze()!;
        var free=freeEngine.Evaluate(NurseryContext(quantity:2),999,false,HostGameplayRemainderState.Empty);
        Assert.True(free.Success);
        Assert.Equal(0,free.GoldCost);

        var (legacyRegistry,legacyScoped)=NewRegistry();
        var legacy=legacyRegistry.TryFreeze()!;
        var legacyResult=legacy.Evaluate(NurseryContext(quantity:2),25,true,HostGameplayRemainderState.Empty);
        Assert.True(legacyResult.Success);
        Assert.Equal(50,legacyResult.GoldCost);
        Assert.False(legacyResult.HasGoldBaseRule);
        Assert.Equal(HostGameplayPolicyErrors.BaseMissing,
            legacy.Evaluate(NurseryContext(quantity:2),25,false,HostGameplayRemainderState.Empty).ErrorCode);

        var (missingRegistry,missingScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,missingScoped.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.orphan",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.Nursery),"orphan"),
            _=>new HostGameplayPolicyAdjustment(0.5m)));
        var missing=missingRegistry.TryFreeze()!;
        Assert.Equal(HostGameplayPolicyErrors.BaseMissing,
            missing.Evaluate(NurseryContext(),0,true,HostGameplayRemainderState.Empty).ErrorCode);
    }

    [Fact]
    public void PolicyInvalidBaseConflictExceptionAndOverflowRejectWithLogs()
    {
        var logs=new List<string>();
        // 基础规则冲突：同操作多条匹配规则拒绝而非任意选择。
        var (conflictRegistry,conflictScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,conflictScoped.RegisterBaseRule(
            Rule("rule.base1",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,20)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,conflictScoped.RegisterBaseRule(
            Rule("rule.base2",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,30)));
        var conflict=conflictRegistry.TryFreeze(message=>logs.Add(message))!;
        var conflictResult=conflict.Evaluate(NurseryContext(),0,true,HostGameplayRemainderState.Empty);
        Assert.False(conflictResult.Success);
        Assert.Equal(HostGameplayPolicyErrors.BaseConflict,conflictResult.ErrorCode);
        Assert.Contains(logs,message=>message.Contains(HostGameplayPolicyErrors.BaseConflict));

        // 异常、非法倍率（超出范围/超精度/未生效却非 1）。
        foreach(var (adjustment,label) in new (Func<HostGameplayPolicyContext,HostGameplayPolicyAdjustment>,string)[]
                {
                    (_=>throw new InvalidOperationException("boom"),"throw"),
                    (_=>new HostGameplayPolicyAdjustment(10.01m),"gold range"),
                    (_=>new HostGameplayPolicyAdjustment(0.12345m),"precision"),
                    (_=>new HostGameplayPolicyAdjustment(0.5m,false),"inactive nonzero")
                })
        {
            var (badRegistry,badScoped)=NewRegistry();
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,badScoped.RegisterBaseRule(
                Rule("rule.fee",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,20)));
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,badScoped.RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(Owner+".policy.bad",HostGameplayPolicyKind.GoldFee,
                    Scope(HostGameplayOperationKind.Nursery),"bad"),adjustment));
            var badLogs=new List<string>();
            var badEngine=badRegistry.TryFreeze(message=>badLogs.Add(message))!;
            var bad=badEngine.Evaluate(NurseryContext(),0,true,HostGameplayRemainderState.Empty);
            Assert.False(bad.Success,label);
            Assert.Equal(HostGameplayPolicyErrors.PolicyInvalid,bad.ErrorCode);
            Assert.Contains(badLogs,message=>message.Contains(HostGameplayPolicyErrors.PolicyInvalid));
        }
        // 其他类别倍率边界：消耗必须为正且最多 4；产出必须 >=1。
        foreach(var (kind,value) in new[]
                {
                    (HostGameplayPolicyKind.MaterialConsumption,0m),
                    (HostGameplayPolicyKind.MaterialConsumption,4.01m),
                    (HostGameplayPolicyKind.OutputQuantity,0.99m),
                    (HostGameplayPolicyKind.OutputQuantity,10.01m)
                })
        {
            var (rangeRegistry,rangeScoped)=NewRegistry();
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,rangeScoped.RegisterBaseRule(
                Rule("rule.range",kind,HostGameplayOperationKind.Nursery,1)));
            Func<HostGameplayPolicyDefinition,Func<HostGameplayPolicyContext,HostGameplayPolicyAdjustment>,
                HostGameplayPolicyRegistrationStatus> method=kind==HostGameplayPolicyKind.MaterialConsumption
                ?new Func<HostGameplayPolicyDefinition,Func<HostGameplayPolicyContext,HostGameplayPolicyAdjustment>,
                    HostGameplayPolicyRegistrationStatus>(rangeScoped.RegisterMaterialConsumptionPolicy)
                :new Func<HostGameplayPolicyDefinition,Func<HostGameplayPolicyContext,HostGameplayPolicyAdjustment>,
                    HostGameplayPolicyRegistrationStatus>(rangeScoped.RegisterOutputQuantityPolicy);
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,method(
                new HostGameplayPolicyDefinition(Owner+".policy.range",kind,Scope(HostGameplayOperationKind.Nursery),
                    "range"),_=>new HostGameplayPolicyAdjustment(value)));
            var engine=rangeRegistry.TryFreeze()!;
            var evaluated=engine.Evaluate(NurseryContext(),0,true,HostGameplayRemainderState.Empty);
            Assert.False(evaluated.Success);
            Assert.Equal(HostGameplayPolicyErrors.PolicyInvalid,evaluated.ErrorCode);
        }

        // 组合倍率溢出与策略数量上限。
        var (overflowRegistry,overflowScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,overflowScoped.RegisterBaseRule(
            Rule("rule.overflow",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,1)));
        for(int i=0;i<7;i++)
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,overflowScoped.RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(Owner+".policy.mul"+i,HostGameplayPolicyKind.GoldFee,
                    Scope(HostGameplayOperationKind.Nursery),"mul"+i),
                _=>new HostGameplayPolicyAdjustment(10m)));
        var overflow=overflowRegistry.TryFreeze()!;
        var overflowResult=overflow.Evaluate(NurseryContext(),0,true,HostGameplayRemainderState.Empty);
        Assert.False(overflowResult.Success);
        Assert.Equal(HostGameplayPolicyErrors.Overflow,overflowResult.ErrorCode);

        var (manyRegistry,manyScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,manyScoped.RegisterBaseRule(
            Rule("rule.many",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,1)));
        for(int i=0;i<HostGameplayPolicyEngine.MaximumPoliciesPerKind+1;i++)
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,manyScoped.RegisterGoldFeePolicy(
                new HostGameplayPolicyDefinition(Owner+".policy.many"+i,HostGameplayPolicyKind.GoldFee,
                    Scope(HostGameplayOperationKind.Nursery),"many"+i),
                _=>new HostGameplayPolicyAdjustment(0.99m)));
        var tooMany=manyRegistry.TryFreeze()!.Evaluate(NurseryContext(),0,true,HostGameplayRemainderState.Empty);
        Assert.False(tooMany.Success);
        Assert.Equal(HostGameplayPolicyErrors.TooManyPolicies,tooMany.ErrorCode);

        // 多点小额消耗折扣组合不得被固定精度截断为永久免费。
        var (tinyRegistry,tinyScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,tinyScoped.RegisterBaseRule(
            Rule("rule.tiny.fee",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,20)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,tinyScoped.RegisterBaseRule(
            Rule("rule.tiny.consume",HostGameplayPolicyKind.MaterialConsumption,
                HostGameplayOperationKind.Nursery,1)));
        for(int i=0;i<3;i++)
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,
                tinyScoped.RegisterMaterialConsumptionPolicy(
                    new HostGameplayPolicyDefinition(Owner+".policy.tiny"+i,
                        HostGameplayPolicyKind.MaterialConsumption,Scope(HostGameplayOperationKind.Nursery),
                        "tiny"+i),_=>new HostGameplayPolicyAdjustment(0.1m)));
        var tiny=tinyRegistry.TryFreeze()!.Evaluate(NurseryContext(),0,true,HostGameplayRemainderState.Empty);
        Assert.False(tiny.Success);
        Assert.Equal(HostGameplayPolicyErrors.Overflow,tiny.ErrorCode);
    }

    [Fact]
    public void RemainderAccumulatesDeterministicallyAcrossCallsDaysPersistenceAndCapacity()
    {
        // 繁育专家产出 +25%：连续四次基础产出 1 累计得到 5（1+1+1+2）。
        var (outputRegistry,outputScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,outputScoped.RegisterOutputQuantityPolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.output",HostGameplayPolicyKind.OutputQuantity,
                Scope(HostGameplayOperationKind.ClonalProduction),"output",1),
            _=>new HostGameplayPolicyAdjustment(1.25m)));
        var outputEngine=outputRegistry.TryFreeze()!;
        var state=HostGameplayRemainderState.Empty;
        var produced=new List<int>();
        for(int i=0;i<4;i++)
        {
            var evaluation=outputEngine.Evaluate(ClonalContext(1),0,false,state);
            Assert.True(evaluation.Success,evaluation.ErrorCode);
            produced.Add(evaluation.OutputQuantity!.Value);
            state=evaluation.NextRemainders!;
            if(i<3)
            {
                Assert.True(evaluation.RemainderChanged);
                Assert.Single(state.Entries);
                Assert.Equal(250_000_000_000L*(i+1),state.Entries[0].Units); // 0.25,0.5,0.75
            }
        }
        Assert.Equal(new[]{1,1,1,2},produced);
        Assert.Equal(5,produced.Sum());
        Assert.Empty(state.Entries); // 第四步余数归零并清理

        // 批量为 4 个单位（若一次操作基础产出为 4）等价为 5。
        var batch=outputEngine.Evaluate(ClonalContext(4),0,false,HostGameplayRemainderState.Empty);
        Assert.Equal(5,batch.OutputQuantity);
        Assert.Empty(batch.NextRemainders!.Entries);

        // 育苗资源 -20%：批量 5 等价于逐次 5 次，均消耗 4 且余数归零。
        var (consumeRegistry,consumeScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,consumeScoped.RegisterBaseRule(
            Rule("rule.consume.fee",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.Nursery,20)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,consumeScoped.RegisterBaseRule(
            Rule("rule.consume",HostGameplayPolicyKind.MaterialConsumption,HostGameplayOperationKind.Nursery,1)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,consumeScoped.RegisterMaterialConsumptionPolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.consume",HostGameplayPolicyKind.MaterialConsumption,
                Scope(HostGameplayOperationKind.Nursery),"consume"),
            _=>new HostGameplayPolicyAdjustment(0.8m)));
        var consumeEngine=consumeRegistry.TryFreeze()!;
        var batchConsume=consumeEngine.Evaluate(NurseryContext(quantity:5),0,false,
            HostGameplayRemainderState.Empty);
        Assert.Equal(4,batchConsume.MaterialConsumption);
        Assert.Empty(batchConsume.NextRemainders!.Entries);
        var consumeState=HostGameplayRemainderState.Empty;
        int totalConsumed=0;
        for(int i=0;i<5;i++)
        {
            var step=consumeEngine.Evaluate(NurseryContext(quantity:1,day:1+i),0,false,consumeState);
            Assert.True(step.Success);
            totalConsumed+=step.MaterialConsumption!.Value;
            consumeState=step.NextRemainders!;
        }
        Assert.Equal(4,totalConsumed);
        Assert.Empty(consumeState.Entries);
        // 跨天保留：第一步余数 0.8 在次日继续累计，第二步消耗 1。
        var day1=consumeEngine.Evaluate(NurseryContext(quantity:1,day:1),0,false,
            HostGameplayRemainderState.Empty);
        Assert.Equal(0,day1.MaterialConsumption);
        Assert.Single(day1.NextRemainders!.Entries);
        var day2=consumeEngine.Evaluate(NurseryContext(quantity:1,day:2),0,false,day1.NextRemainders);
        Assert.Equal(1,day2.MaterialConsumption);
        Assert.Equal(600_000_000_000L,day2.NextRemainders!.Entries.Single().Units);

        // 持久化编码/解码与 Core 检查点扩展往返；损坏载荷 fail-closed。
        string encoded=HostGameplayRemainderCodec.Encode(day2.NextRemainders);
        Assert.True(HostGameplayRemainderCodec.TryDecode(encoded,out var decoded,out var decodeError));
        Assert.Null(decodeError);
        Assert.Equal(encoded,HostGameplayRemainderCodec.Encode(decoded!));
        Assert.False(HostGameplayRemainderCodec.TryDecode(encoded.Replace("\"Version\":1","\"Version\":2"),
            out _,out _));
        Assert.False(HostGameplayRemainderCodec.TryDecode("{}",out _,out _));
        var zeroEntry=decoded!.Entries.Single() with{Units=0};
        Assert.False(HostGameplayRemainderCodec.TryValidate(new HostGameplayRemainderState(new[]{zeroEntry}),out _));
        Assert.False(HostGameplayRemainderCodec.TryValidate(
            new HostGameplayRemainderState(new[]{decoded.Entries.Single(),decoded.Entries.Single()}),out _));
        Assert.False(HostGameplayRemainderCodec.TryValidate(new HostGameplayRemainderState(new[]{
            decoded.Entries.Single() with{CombinationKey="bad"}}),out _));
        Assert.False(HostGameplayRemainderCodec.TryValidate(new HostGameplayRemainderState(new[]{
            decoded.Entries.Single() with{Operation=HostGameplayOperationKind.ClonalProduction,
                Kind=HostGameplayPolicyKind.MaterialConsumption}}),out _));

        var core=new GeneticsCore();
        var save=core.CreateSave("save-b5r1");
        var restored=core.TryRestoreSave("save-b5r1",save.Export(0),out var coreState)&&coreState!=null
            ?coreState:throw new InvalidOperationException();
        Assert.True(HostGameplayRemainderCodec.TryWriteExtension(restored,decoded,0));
        var written=core.TryRestoreSave("save-b5r1",restored.Export(1),out var reloaded)&&reloaded!=null
            ?reloaded:throw new InvalidOperationException();
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(written,out var readBack,out int revision,
            out var readError));
        Assert.Null(readError);
        Assert.Equal(1,revision);
        Assert.Equal(encoded,HostGameplayRemainderCodec.Encode(readBack));
        Assert.False(HostGameplayRemainderCodec.TryWriteExtension(written,decoded,0)); // 期望修订落后拒绝
        var otherSave=core.CreateSave("other-save");
        core.TryRestoreSave("other-save",otherSave.Export(0),out var otherState);
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(otherState,out var otherRemainders,
            out int otherRevision,out _));
        Assert.Equal(0,otherRevision);
        Assert.Empty(otherRemainders.Entries); // 切档隔离：不同存档不继承余数

        // 有界容量：满 256 条不逐出有效状态，拒绝新余数且不改变状态。
        var entries=new List<HostGameplayRemainderEntry>();
        for(int i=0;i<HostGameplayRemainderCodec.MaximumEntries;i++)
            entries.Add(new HostGameplayRemainderEntry(42+i,HostGameplayOperationKind.Nursery,
                HostGameplayPolicyKind.MaterialConsumption,"species:cap"+i+"|resource:item",
                new string('A',64),100));
        var full=new HostGameplayRemainderState(entries);
        Assert.True(HostGameplayRemainderCodec.TryValidate(full,out _));
        var capacity=consumeEngine.Evaluate(NurseryContext(quantity:1),0,false,full);
        Assert.False(capacity.Success);
        Assert.Equal(HostGameplayPolicyErrors.RemainderCapacity,capacity.ErrorCode);
    }

    [Fact]
    public void PolicyChangeFreezesAndResumesRemainderWhileConfigVersionChangeDoesNotInherit()
    {
        var active=true;
        var multiplier=1.25m;
        int version=1;
        var (registry,scoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterOutputQuantityPolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.output",HostGameplayPolicyKind.OutputQuantity,
                Scope(HostGameplayOperationKind.ClonalProduction),"output",version),
            _=>active?new HostGameplayPolicyAdjustment(multiplier):new HostGameplayPolicyAdjustment(1m,false)));
        var engine=registry.TryFreeze()!;
        var first=engine.Evaluate(ClonalContext(),0,false,HostGameplayRemainderState.Empty);
        Assert.Equal(1,first.OutputQuantity);
        var withRemainder=first.NextRemainders!;
        Assert.Equal(250_000_000_000L,withRemainder.Entries.Single().Units);

        // 职业暂失：策略未生效，旧余数被冻结保留，不参与新组合键。
        active=false;
        var inactive=engine.Evaluate(ClonalContext(),0,false,withRemainder);
        Assert.True(inactive.Success);
        Assert.Equal(1,inactive.OutputQuantity);
        Assert.False(inactive.RemainderChanged);
        Assert.Equal(250_000_000_000L,inactive.NextRemainders!.Entries.Single().Units);
        Assert.Contains(inactive.Quote!.Policies,line=>!line.Active&&!line.Effective);
        // 恢复同一策略：相同组合键恢复旧余数，1.25+0.25=1.5 -> 产出 1，余数 0.5。
        active=true;
        var resumed=engine.Evaluate(ClonalContext(),0,false,inactive.NextRemainders);
        Assert.Equal(1,resumed.OutputQuantity);
        Assert.Equal(500_000_000_000L,resumed.NextRemainders!.Entries.Single().Units);

        // 配置倍率变化：新组合键不继承旧余数（仍为 1.5 的旧余数不被使用，重新从 0 累计 0.25）。
        multiplier=1.2m;
        var changed=engine.Evaluate(ClonalContext(),0,false,resumed.NextRemainders);
        Assert.Equal(1,changed.OutputQuantity);
        Assert.Equal(2,changed.NextRemainders!.Entries.Count); // 旧组合冻结保留；新组合从 0.2 开始
        Assert.Contains(changed.NextRemainders.Entries,entry=>entry.Units==200_000_000_000L);
        Assert.Contains(changed.NextRemainders.Entries,entry=>entry.Units==500_000_000_000L);

        // 策略版本变化：新策略 ID+版本产生新组合键，不继承。
        var (versionRegistry,versionScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,versionScoped.RegisterOutputQuantityPolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.output",HostGameplayPolicyKind.OutputQuantity,
                Scope(HostGameplayOperationKind.ClonalProduction),"output",2),
            _=>new HostGameplayPolicyAdjustment(1.25m)));
        var changedVersion=versionRegistry.TryFreeze()!.Evaluate(ClonalContext(),0,false,withRemainder);
        Assert.Equal(1,changedVersion.OutputQuantity);
        Assert.Equal(250_000_000_000L,changedVersion.NextRemainders!.Entries.Single(entry=>
            entry.CombinationKey!=withRemainder.Entries[0].CombinationKey).Units);
        Assert.Equal(2,changedVersion.NextRemainders.Entries.Count);
    }

    [Fact]
    public void PlannerNurseryAppliesAuthoritativePoliciesRemainderAndRejectsForgeryAndInsufficientResources()
    {
        var engine=BaseNurseryEngine();
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-h","family-h");
            save.Lifecycle.Track(found,"harvest-1",2,BreedingTestEnv.Time,"create-harvest");
        });
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"harvest-1",2));
        var source=env.SourceItem(0,"harvest-1",2,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var request=new HostBreedingRequest("req-nursery-policy",HostBreedingAction.Nursery,0,0,
            SourceSlot:0,Quantity:2,ExpectedSourceQuantity:2,ExpectedMaterialId:"harvest-1",
            FeePerItem:20,DurationDays:1,TransplantReductionDays:1);
        var planner=new HostBreedingPlanner(env.Store,env.Restore,env.Core.Bindings,env.Mappings,
            env.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,BreedingTestEnv.PlayerContainer,engine);
        var outcome=planner.PlanNursery(request,source,
            new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1),new HostBreedingEmptySlot(env.PlayerSlot(2),2)},
            inventory,env.Ids("nur-policy",2),BreedingTestEnv.Time,100);
        Assert.True(outcome.Status==HostBreedingPlanStatus.Prepared,outcome.ErrorCode);
        Assert.Equal(30,outcome.MoneySpent); // 20 × 2 × 0.75 = 30
        Assert.Equal(70,outcome.MoneyAfter);
        Assert.Equal(2,outcome.CreatedCount);
        var intent=new JointInventoryIntent(outcome.Core!,outcome.Inventory!);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(intent));
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
        var evidence=new HostBreedingMoneyEvidence(outcome.Core!.Id,100,70);
        Assert.True(HostJointRecoveryJournal.ValidBreedingMoneyEvidence(evidence,intent));
        Assert.False(HostJointRecoveryJournal.ValidBreedingMoneyEvidence(
            new HostBreedingMoneyEvidence(outcome.Core.Id,100,69),intent));
        env.Commit(outcome);
        var payload=env.Store.Find(outcome.Core.Id)!.Events.Single().Payload;
        using(var doc=JsonDocument.Parse(payload))
        {
            Assert.Equal(30,doc.RootElement.GetProperty("GoldCost").GetInt32());
            Assert.Equal(40,doc.RootElement.GetProperty("BaseGoldCost").GetInt32());
            Assert.Equal(1,doc.RootElement.GetProperty("MaterialConsumption").GetInt32());
            Assert.Equal(2,doc.RootElement.GetProperty("OutputQuantity").GetInt32());
            Assert.Equal(2,doc.RootElement.GetProperty("BaseMaterialConsumption").GetInt32());
        }
        var after=env.Current();
        Assert.Equal(1,after.Lifecycle.Find("harvest-1")!.Quantity);
        Assert.Equal("core.active",after.Lifecycle.Find("harvest-1")!.State);
        Assert.All(outcome.OutputMaterialIds,id=>Assert.Equal(1,after.Lifecycle.Find(id)!.Quantity));
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(after,out var remainders,out int remainderRevision,
            out var remainderError));
        Assert.Null(remainderError);
        Assert.Equal(1,remainderRevision);
        var entry=Assert.Single(remainders.Entries);
        Assert.Equal(HostGameplayOperationKind.Nursery,entry.Operation);
        Assert.Equal(HostGameplayPolicyKind.MaterialConsumption,entry.Kind);
        Assert.Equal(600_000_000_000L,entry.Units); // 2×0.8=1.6 -> 消耗1，余数0.6

        // 第二次育苗：余数 0.6 + 0.8 = 1.4 -> 消耗剩余 1 个收获物，余数 0.4，产出 1；重载后余数延续。
        var inventory2=env.Snapshot(env.Breeding(),new GeneticInventorySlot(env.PlayerSlot(0),"harvest-1",1));
        var source2=env.SourceItem(0,"harvest-1",1,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var request2=request with{RequestId="req-nursery-policy-2",ExpectedCoreRevision=1,
            ExpectedBreedingRevision=1,ExpectedSourceQuantity=1,Quantity=1};
        var outcome2=planner.PlanNursery(request2,source2,
            new[]{new HostBreedingEmptySlot(env.PlayerSlot(1),1)},inventory2,env.Ids("nur-policy2",1),
            BreedingTestEnv.Time,70);
        Assert.True(outcome2.Status==HostBreedingPlanStatus.Prepared,outcome2.ErrorCode);
        Assert.Equal(15,outcome2.MoneySpent);
        env.Commit(outcome2);
        var after2=env.Current();
        Assert.Equal("core.consumed",after2.Lifecycle.Find("harvest-1")!.State);
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(after2,out var remainders2,
            out int remainderRevision2,out _));
        Assert.Equal(2,remainderRevision2);
        Assert.Equal(400_000_000_000L,Assert.Single(remainders2.Entries).Units);

        // 伪造费用：Base 基础费用 20，传入 1 被拒绝且不修改状态/余数。
        var forgedEnv=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-h","family-h");
            save.Lifecycle.Track(found,"harvest-1",2,BreedingTestEnv.Time,"create-harvest");
        });
        var forgedInventory=forgedEnv.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(forgedEnv.PlayerSlot(0),"harvest-1",2));
        var forgedSource=forgedEnv.SourceItem(0,"harvest-1",2,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var forgedPlanner=new HostBreedingPlanner(forgedEnv.Store,forgedEnv.Restore,forgedEnv.Core.Bindings,
            forgedEnv.Mappings,forgedEnv.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,
            BreedingTestEnv.PlayerContainer,engine);
        var forged=forgedPlanner.PlanNursery(request with{FeePerItem=1},forgedSource,
            new[]{new HostBreedingEmptySlot(forgedEnv.PlayerSlot(1),1),new HostBreedingEmptySlot(forgedEnv.PlayerSlot(2),2)},
            forgedInventory,forgedEnv.Ids("forged",2),BreedingTestEnv.Time,100);
        Assert.Equal(HostGameplayPolicyErrors.FeeMismatch,forged.ErrorCode);
        Assert.Equal(0,forgedEnv.Store.Read().Revision);
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(forgedEnv.Current(),out var forgedRemainders,out int forgedRev,out _));
        Assert.Equal(0,forgedRev);
        Assert.Empty(forgedRemainders.Entries);

        // 预览后状态变化（职业丧失导致费用从 30 变为 40）拒绝并要求重新确认。
        var changed=BaseNurseryEngine(withBreeder:false,withPropagation:false);
        var changedPlanner=new HostBreedingPlanner(forgedEnv.Store,forgedEnv.Restore,forgedEnv.Core.Bindings,
            forgedEnv.Mappings,forgedEnv.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,
            BreedingTestEnv.PlayerContainer,changed);
        var staleExpect=changedPlanner.PlanNursery(request with{ExpectedGoldCost=30},forgedSource,
            new[]{new HostBreedingEmptySlot(forgedEnv.PlayerSlot(1),1),new HostBreedingEmptySlot(forgedEnv.PlayerSlot(2),2)},
            forgedInventory,forgedEnv.Ids("stale-preview",2),BreedingTestEnv.Time,100);
        Assert.Equal("host.breeding.preview_changed",staleExpect.ErrorCode);
        Assert.Equal(0,forgedEnv.Store.Read().Revision);
        var reconfirmed=changedPlanner.PlanNursery(request with{ExpectedGoldCost=40,ExpectedMaterialConsumption=2,
                ExpectedOutputQuantity=2},forgedSource,
            new[]{new HostBreedingEmptySlot(forgedEnv.PlayerSlot(1),1),new HostBreedingEmptySlot(forgedEnv.PlayerSlot(2),2)},
            forgedInventory,forgedEnv.Ids("reconfirmed",2),BreedingTestEnv.Time,100);
        Assert.True(reconfirmed.Status==HostBreedingPlanStatus.Prepared,reconfirmed.ErrorCode);
        Assert.Equal(40,reconfirmed.MoneySpent);

        // 最低必要资源约束：4 个收获物可批量培育 5 株（消耗 4），但不能培育 6 株（需 5 > 4）。
        Action<GeneticsCore,CoreSaveState> minSeed=(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-h","family-h");
            save.Lifecycle.Track(found,"harvest-1",4,BreedingTestEnv.Time,"create-harvest");
        };
        var minEnv=new BreedingTestEnv(seed:minSeed);
        var minEngine=BaseNurseryEngine(withBreeder:false,withPropagation:true);
        var minPlanner=new HostBreedingPlanner(minEnv.Store,minEnv.Restore,minEnv.Core.Bindings,minEnv.Mappings,
            minEnv.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,BreedingTestEnv.PlayerContainer,minEngine);
        var minInventory=minEnv.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(minEnv.PlayerSlot(0),"harvest-1",4));
        var minSource=minEnv.SourceItem(0,"harvest-1",4,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var fiveSlots=Enumerable.Range(1,5).Select(slot=>new HostBreedingEmptySlot(minEnv.PlayerSlot(slot),slot)).ToArray();
        var five=minPlanner.PlanNursery(new HostBreedingRequest("req-five",HostBreedingAction.Nursery,0,0,
                SourceSlot:0,Quantity:5,ExpectedSourceQuantity:4,ExpectedMaterialId:"harvest-1",
                FeePerItem:20,DurationDays:1,TransplantReductionDays:1),
            minSource,fiveSlots,minInventory,minEnv.Ids("five",5),BreedingTestEnv.Time,100);
        Assert.True(five.Status==HostBreedingPlanStatus.Prepared,five.ErrorCode);
        Assert.Equal(5,five.CreatedCount);
        Assert.Equal(100,five.MoneySpent);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(
            new JointInventoryIntent(five.Core!,five.Inventory!)));
        var six=minPlanner.PlanNursery(new HostBreedingRequest("req-six",HostBreedingAction.Nursery,0,0,
                SourceSlot:0,Quantity:8,ExpectedSourceQuantity:4,ExpectedMaterialId:"harvest-1",
                FeePerItem:20,DurationDays:1,TransplantReductionDays:1),
            minSource,Enumerable.Range(1,8).Select(slot=>new HostBreedingEmptySlot(minEnv.PlayerSlot(slot),slot)).ToArray(),
            minInventory,minEnv.Ids("six",8),BreedingTestEnv.Time,1000);
        Assert.Equal("host.breeding.insufficient_resources",six.ErrorCode);
        Assert.Equal(0,minEnv.Store.Read().Revision);

        // 单次消耗为 0 时保留来源且不凭空消耗：已有 1 个收获物，培育 1 株后来源仍在，余数 0.8。
        Action<GeneticsCore,CoreSaveState> zeroSeed=(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core),"node-h","family-h");
            save.Lifecycle.Track(found,"harvest-1",1,BreedingTestEnv.Time,"create-harvest");
        };
        var zeroEnv=new BreedingTestEnv(seed:zeroSeed);
        var zeroPlanner=new HostBreedingPlanner(zeroEnv.Store,zeroEnv.Restore,zeroEnv.Core.Bindings,zeroEnv.Mappings,
            zeroEnv.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,BreedingTestEnv.PlayerContainer,
            BaseNurseryEngine(withBreeder:false,withPropagation:true));
        var zeroInventory=zeroEnv.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(zeroEnv.PlayerSlot(0),"harvest-1",1));
        var zeroSource=zeroEnv.SourceItem(0,"harvest-1",1,999,BreedingTestEnv.HarvestItemId,harvestEligible:true);
        var zero=zeroPlanner.PlanNursery(new HostBreedingRequest("req-zero",HostBreedingAction.Nursery,0,0,
                SourceSlot:0,Quantity:1,ExpectedSourceQuantity:1,ExpectedMaterialId:"harvest-1",
                FeePerItem:20,DurationDays:1,TransplantReductionDays:1),
            zeroSource,new[]{new HostBreedingEmptySlot(zeroEnv.PlayerSlot(1),1)},zeroInventory,
            zeroEnv.Ids("zero",1),BreedingTestEnv.Time,100);
        Assert.True(zero.Status==HostBreedingPlanStatus.Prepared,zero.ErrorCode);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(
            new JointInventoryIntent(zero.Core!,zero.Inventory!)));
        Assert.Single(zero.Inventory!.Changes); // 无来源变更（消耗 0），仅新增 1 个产出槽
        zeroEnv.Commit(zero);
        var zeroAfter=zeroEnv.Current();
        Assert.Equal("core.active",zeroAfter.Lifecycle.Find("harvest-1")!.State);
        Assert.Equal(1,zeroAfter.Lifecycle.Find("harvest-1")!.Quantity);
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(zeroAfter,out var zeroRem,out _,out _));
        Assert.Equal(800_000_000_000L,Assert.Single(zeroRem.Entries).Units);
    }

    [Fact]
    public void PlannerHybridizationChargesAuthoritativeFeeAndRejectsForgeryAndInsufficientMoney()
    {
        var (registry,scoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterBaseRule(
            Rule("rule.hybrid",HostGameplayPolicyKind.GoldFee,HostGameplayOperationKind.ArtificialHybridization,10)));
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterGoldFeePolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.breeder.hybrid",HostGameplayPolicyKind.GoldFee,
                Scope(HostGameplayOperationKind.ArtificialHybridization),"Breeder hybrid"),
            _=>new HostGameplayPolicyAdjustment(0.75m)));
        var engine=registry.TryFreeze()!;
        var env=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core,new[]{"A","a"},new[]{"B","b"}),
                "node-p","family-p");
            save.Lifecycle.Track(found,"parent-1",1,BreedingTestEnv.Time,"create-parent");
        });
        var record=env.Current().Lifecycle.Find("parent-1")!.Record;
        var source=env.SourceItem(0,"parent-1",1,999,BreedingTestEnv.SeedlingItemId);
        var inventory=env.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(env.PlayerSlot(0),"parent-1",1));
        var first=new ReproductionParent("parent-1",record);
        var attempts=env.ComputeAttempts(first,first,BreedingTestEnv.SelfRule,3);
        var request=new HostBreedingRequest("req-start-fee",HostBreedingAction.StartSelfBatch,0,0,
            SourceSlot:0,Quantity:3,ExpectedSourceQuantity:1,ExpectedMaterialId:"parent-1",
            FeePerItem:10,DurationDays:1,TransplantReductionDays:1,RuleId:BreedingTestEnv.SelfRule)
        {
            ExpectedGoldCost=23 // 10 × 3 × 0.75 = 22.5 -> 23
        };
        var planner=new HostBreedingPlanner(env.Store,env.Restore,env.Core.Bindings,env.Mappings,
            env.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,BreedingTestEnv.PlayerContainer,engine);
        var outcome=planner.PlanStart(request,HostBreedingBatchKind.Self,new[]{source},attempts,inventory,
            env.Ids("start-fee",3),BreedingTestEnv.Time,currentDay:5,moneyBefore:100,
            environment:new HostGameplayPolicyEnvironment(5,1200,"spring"));
        Assert.True(outcome.Status==HostBreedingPlanStatus.Prepared,outcome.ErrorCode);
        Assert.Equal(23,outcome.MoneySpent);
        Assert.Equal(77,outcome.MoneyAfter);
        var intent=new JointInventoryIntent(outcome.Core!,outcome.Inventory!);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(intent));
        Assert.True(HostJointRecoveryJournal.ValidBreedingMoneyEvidence(
            new HostBreedingMoneyEvidence(outcome.Core!.Id,100,77),intent));
        env.Commit(outcome);
        using(var doc=JsonDocument.Parse(env.Store.Find(outcome.Core.Id)!.Events.Single().Payload))
        {
            Assert.Equal(23,doc.RootElement.GetProperty("GoldCost").GetInt32());
            Assert.Equal(30,doc.RootElement.GetProperty("BaseGoldCost").GetInt32());
        }
        Assert.Equal("core.consumed",env.Current().Lifecycle.Find("parent-1")!.State);
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(env.Current(),out var afterRem,out int remRev,out _));
        Assert.Equal(0,remRev);
        Assert.Empty(afterRem.Entries);

        // 伪造费用、错误预览总额与金币不足均拒绝且不推进修订。
        var forgedEnv=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core,new[]{"A","a"},new[]{"B","b"}),
                "node-p","family-p");
            save.Lifecycle.Track(found,"parent-1",1,BreedingTestEnv.Time,"create-parent");
        });
        var forgedInventory=forgedEnv.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(forgedEnv.PlayerSlot(0),"parent-1",1));
        var forgedPlanner=new HostBreedingPlanner(forgedEnv.Store,forgedEnv.Restore,forgedEnv.Core.Bindings,
            forgedEnv.Mappings,forgedEnv.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,
            BreedingTestEnv.PlayerContainer,engine);
        Assert.Equal(HostGameplayPolicyErrors.FeeMismatch,forgedPlanner.PlanStart(
                request with{RequestId="forged-fee",FeePerItem=0},HostBreedingBatchKind.Self,new[]{source},attempts,
                forgedInventory,forgedEnv.Ids("forged-fee",3),BreedingTestEnv.Time,5,100).ErrorCode);
        Assert.Equal("host.breeding.preview_changed",forgedPlanner.PlanStart(
                request with{RequestId="stale-fee",ExpectedGoldCost=22},HostBreedingBatchKind.Self,new[]{source},
                attempts,forgedInventory,forgedEnv.Ids("stale-fee",3),BreedingTestEnv.Time,5,100).ErrorCode);
        Assert.Equal("host.breeding.insufficient_money",forgedPlanner.PlanStart(
                request with{RequestId="poor",ExpectedGoldCost=null},HostBreedingBatchKind.Self,new[]{source},
                attempts,forgedInventory,forgedEnv.Ids("poor",3),BreedingTestEnv.Time,5,10).ErrorCode);
        Assert.Equal(0,forgedEnv.Store.Read().Revision);

        // 合法免费人工杂交：基础规则费用 0，无需金币且验证通过。
        var (freeRegistry,freeScoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,freeScoped.RegisterBaseRule(
            Rule("rule.hybrid.free",HostGameplayPolicyKind.GoldFee,
                HostGameplayOperationKind.ArtificialHybridization,0)));
        var freeEngine=freeRegistry.TryFreeze()!;
        var freeEnv=new BreedingTestEnv(seed:(core,save)=>{
            var found=save.Lineage.Found(BreedingTestEnv.Record(core,new[]{"A","a"},new[]{"B","b"}),
                "node-p","family-p");
            save.Lifecycle.Track(found,"parent-1",1,BreedingTestEnv.Time,"create-parent");
        });
        var freeInventory=freeEnv.Snapshot(HostBreedingState.Empty,
            new GeneticInventorySlot(freeEnv.PlayerSlot(0),"parent-1",1));
        var freePlanner=new HostBreedingPlanner(freeEnv.Store,freeEnv.Restore,freeEnv.Core.Bindings,
            freeEnv.Mappings,freeEnv.Core.EffectiveRuleFingerprint!,BreedingTestEnv.SaveId,
            BreedingTestEnv.PlayerContainer,freeEngine);
        var free=freePlanner.PlanStart(request with{RequestId="free",FeePerItem=0,ExpectedGoldCost=0},
            HostBreedingBatchKind.Self,new[]{source},attempts,freeInventory,freeEnv.Ids("free",3),
            BreedingTestEnv.Time,5,0);
        Assert.True(free.Status==HostBreedingPlanStatus.Prepared,free.ErrorCode);
        Assert.Equal(0,free.MoneySpent);
        Assert.True(HostBreedingIntentValidation.IsBreedingInventoryOnly(
            new JointInventoryIntent(free.Core!,free.Inventory!)));
    }

    [Fact]
    public void ClonalPreparationHookPersistsRemainderAndFourBaseOutputsProduceFiveWithUniqueIdentity()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})));
        Assert.True(core.Bindings.Register(new("game", "(O)400",MaterialRoles.Harvest,"pack.plant")));
        Assert.True(core.Bindings.Register(new("game", "(O)472",MaterialRoles.Seed,"pack.plant")));
        Assert.Empty(core.ReproductionRules.Register(new("pack.clone","pack.plant",
            ReproductionMode.Clonal,TransferMode.Direct,Array.Empty<string>())));
        Assert.True(core.Development.Register(new("pack.plant",2,4,2,4,new[]{"Color"},
            Array.Empty<string>(),Array.Empty<string>())));
        core.FreezeRules();
        var save=core.CreateSave("save-b5r1");
        var time=new GeneticTime("game",1);
        var record=save.Lineage.Found(core.InitialMaterials.Create("pack.plant"),"source-node","source-family");
        save.Lifecycle.Track(record,"source",4,time,"source-created");
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            core.TryRestoreSave("save-b5r1",snapshot,out var state)?state:null;
        var preparation=new ClonalProductionPreparation(store,Restore,core.Bindings,
            (rule,saveId,id,fingerprint,individual,parent)=>core.CreateClonalOutcome(
                saveId,id,fingerprint,rule,individual,parent));
        var (registry,scoped)=NewRegistry();
        Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,scoped.RegisterOutputQuantityPolicy(
            new HostGameplayPolicyDefinition(Owner+".policy.clonal",HostGameplayPolicyKind.OutputQuantity,
                Scope(HostGameplayOperationKind.ClonalProduction),"clonal"),
            _=>new HostGameplayPolicyAdjustment(1.25m)));
        var engine=registry.TryFreeze()!;
        var source=new InventoryAddress("game","player","0");
        var output=new InventoryAddress("game","machine","0");
        var outputs=new List<int>();
        var ids=new List<string>();
        for(int step=0;step<4;step++)
        {
            var snapshot=store.Read();
            var state=Restore(snapshot)??throw new InvalidOperationException("state unavailable");
            Assert.True(HostGameplayRemainderCodec.TryReadExtension(state,out var remainders,
                out int remainderRevision,out _));
            var evaluation=engine.Evaluate(new HostGameplayPolicyContext(42,"save-b5r1",
                HostGameplayOperationKind.ClonalProduction,1,"pack.plant","source","(O)400","(BC)25",
                4+step,1200,"spring",null,1,1,"(O)472"),0,false,remainders);
            Assert.True(evaluation.Success,evaluation.ErrorCode);
            int quantity=evaluation.OutputQuantity!.Value;
            outputs.Add(quantity);
            string cloneId="clone-"+step;
            ids.Add(cloneId);
            var inventory=new GeneticInventorySnapshot("game",snapshot.Revision,
                new[]{new GeneticInventorySlot(source,"source",4-step)});
            var intent=preparation.Prepare("rules",snapshot.Revision,inventory,source,1,output,cloneId,quantity,
                "game","(O)400",MaterialRoles.Harvest,"(O)472",MaterialRoles.Seed,"pack.clone",time,0,
                candidate=>HostGameplayRemainderCodec.TryWriteExtension(candidate,
                    evaluation.NextRemainders??HostGameplayRemainderState.Empty,remainderRevision));
            Assert.NotNull(intent);
            var commit=new CoreTransactions(store,Restore).Commit(intent!.Core);
            Assert.Equal(TransactionStatus.Committed,commit.Status);
            var after=Restore(store.Read())!;
            var clone=after.Lifecycle.Find(cloneId)!;
            Assert.Equal("core.active",clone.State);
            Assert.Equal(quantity,clone.Quantity);
            Assert.NotNull(clone.Record.Lineage);
            Assert.Equal(record.Lineage!.Generation,clone.Record.Lineage!.Generation);
            Assert.True(HostGameplayRemainderCodec.TryReadExtension(after,out var written,
                out int writtenRevision,out _));
            Assert.Equal(step+1,writtenRevision);
            Assert.Equal(HostGameplayRemainderCodec.Encode(
                    evaluation.NextRemainders??HostGameplayRemainderState.Empty),
                HostGameplayRemainderCodec.Encode(written));
        }
        Assert.Equal(new[]{1,1,1,2},outputs);
        Assert.Equal(5,outputs.Sum());
        Assert.Equal(4,ids.Distinct(StringComparer.Ordinal).Count());
        var finalState=Restore(store.Read())!;
        Assert.Equal("core.consumed",finalState.Lifecycle.Find("source")!.State);
        Assert.Equal(5,ids.Select(id=>finalState.Lifecycle.Find(id)!.Quantity).Sum()); // 3×1 + 1×2 = 5
        Assert.True(HostGameplayRemainderCodec.TryReadExtension(finalState,out var finalRemainders,
            out _,out _));
        Assert.Empty(finalRemainders.Entries);

        // 钩子失败使整个候选准备失败且不提交。
        var core2=new GeneticsCore();
        Assert.Empty(core2.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("Color",1,10,new[]{new AlleleSpec("a",0),new AlleleSpec("A",1)})})));
        Assert.Empty(core2.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["Color"]=new[]{"A","a"}})));
        Assert.True(core2.Bindings.Register(new("game","(O)400",MaterialRoles.Harvest,"pack.plant")));
        Assert.True(core2.Bindings.Register(new("game","(O)472",MaterialRoles.Seed,"pack.plant")));
        Assert.Empty(core2.ReproductionRules.Register(new("pack.clone","pack.plant",
            ReproductionMode.Clonal,TransferMode.Direct,Array.Empty<string>())));
        Assert.True(core2.Development.Register(new("pack.plant",2,4,2,4,new[]{"Color"},
            Array.Empty<string>(),Array.Empty<string>())));
        core2.FreezeRules();
        var save2=core2.CreateSave("save-b5r1-2");
        var record2=save2.Lineage.Found(core2.InitialMaterials.Create("pack.plant"),"n","f");
        save2.Lifecycle.Track(record2,"source",2,time,"create");
        var store2=new InMemoryCoreTransactionStore(save2.Export(0));
        CoreSaveState? Restore2(CoreSaveSnapshot snapshot)=>
            core2.TryRestoreSave("save-b5r1-2",snapshot,out var state)?state:null;
        var prep2=new ClonalProductionPreparation(store2,Restore2,core2.Bindings,
            (rule,saveId,id,fingerprint,individual,parent)=>core2.CreateClonalOutcome(
                saveId,id,fingerprint,rule,individual,parent));
        var inv2=new GeneticInventorySnapshot("game",0,new[]{new GeneticInventorySlot(source,"source",2)});
        Assert.Null(prep2.Prepare("rules",0,inv2,source,1,output,"clone-fail",1,"game","(O)400",
            MaterialRoles.Harvest,"(O)472",MaterialRoles.Seed,"pack.clone",time,0,_=>false));
        Assert.Equal(0,store2.Read().Revision);
        var state2=Restore2(store2.Read())!;
        Assert.Equal("core.active",state2.Lifecycle.Find("source")!.State);
        Assert.Equal(2,state2.Lifecycle.Find("source")!.Quantity);
        Assert.Null(state2.Lifecycle.Find("clone-fail"));
    }
}
