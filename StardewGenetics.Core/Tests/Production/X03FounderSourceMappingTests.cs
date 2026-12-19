using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

public sealed class X03FounderSourceMappingTests
{
    private static readonly SchemaReference SchemaId=new("x03.schema",1);

    private static GenomeSchema Schema()=>new(SchemaId,
        new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)},
        new[]{
            new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
            new LocusSpec("B",2,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})
        });

    private static Dictionary<string,IReadOnlyList<string>> Pair(string a1,string a2,string b1,string b2)
        =>new(){["A"]=new[]{a1,a2},["B"]=new[]{b1,b2}};

    private static SpeciesDefinition Species(string id,IReadOnlyList<string> populationNames)
    {
        var populations=populationNames.Select(name=>new FounderPopulationDefinition(name,
            WeightedGenotypes:new[]{new InitialPopulationEntry(1,name=="one"?
                Pair("A","A","B","B"):name=="two"?Pair("a","a","b","b"):Pair("A","a","B","b"))})).ToArray();
        return new SpeciesDefinition(id,SchemaId,2,
            new Dictionary<string,IReadOnlyList<string>>{
                ["A"]=new[]{"A","A"},["B"]=new[]{"B","B"}
            })
        {
            InitialPopulation=new[]{new InitialPopulationEntry(1,Pair("A","a","B","b"))},
            FounderPopulations=populations
        };
    }

    private static GeneticsCore BuildCore(bool freeze=true)
    {
        var core=new GeneticsCore();
        Assert.Empty(core.Definitions.RegisterSchema(Schema()));
        Assert.Empty(core.Definitions.RegisterSpecies(Species("Third.Parsnip",new[]{"one","two"})));
        Assert.Empty(core.Definitions.RegisterSpecies(Species("Third.Strawberry",new[]{"wild"})));
        if(freeze)core.FreezeRules();
        return core;
    }

    private static string GenesKey(GeneticRecord record)=>string.Join("|",
        record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>pair.Key+":"+string.Join(",",pair.Value)));

    private static HostFounderSourceRequest Request(string speciesId,string sourceType,string? sourceId=null)
        =>new(speciesId,sourceType,sourceId);

    [Fact]
    public void SourceResolutionHonorsPriorityExactGenericSpeciesAndDefaultPath()
    {
        var core=BuildCore();
        Assert.True(core.Definitions.TryGetSpecies("Third.Parsnip",out var parsnip));
        Assert.True(core.Definitions.TryGetSpecies("Third.Strawberry",out var strawberry));
        var calls=new List<HostFounderSourceRequest>();
        HostFounderSourceResolution Resolve(HostFounderSourceRequest request)
        {
            calls.Add(request);
            if(request.SpeciesId=="Third.Parsnip"&&request.SourceType=="Wild"&&request.SourceId==null)
                return HostFounderSourceResolution.Mapped("one");
            if(request.SpeciesId=="Third.Parsnip"&&request.SourceType=="Gift")
                return request.SourceId=="Evelyn"
                    ?HostFounderSourceResolution.Mapped("two")
                    :HostFounderSourceResolution.Mapped("one");
            if(request.SpeciesId=="Third.Strawberry"&&request.SourceType=="Wild")
                return HostFounderSourceResolution.Mapped("wild");
            if(request.SpeciesId=="Third.Parsnip"&&request.SourceType=="ThirdParty.CustomEvent"&&
                request.SourceId=="event-42")
                return HostFounderSourceResolution.Mapped("two");
            return HostFounderSourceResolution.Default;
        }

        // 精确匹配优先于通用匹配，通用回退，非法显式来源标识由解析器返回默认/失败边界。
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Request("Third.Parsnip","Gift","Evelyn"),Resolve,out var exact,out var exactError));
        Assert.Null(exactError);
        Assert.Equal("two",exact);
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Request("Third.Parsnip","Gift","Unknown"),Resolve,out var generic,out var genericError));
        Assert.Null(genericError);
        Assert.Equal("one",generic);
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Request("Third.Parsnip","ThirdParty.CustomEvent","event-42"),Resolve,out var custom,out _));
        Assert.Equal("two",custom);

        // 无匹配/无来源/无解析器走既有默认路径。
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Request("Third.Parsnip","UnknownSource"),Resolve,out var unmatched,out var unmatchedError));
        Assert.Null(unmatched);
        Assert.Null(unmatchedError);
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            null,Resolve,out var noSource,out _));
        Assert.Null(noSource);
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Request("Third.Parsnip","Wild"),null,out var noResolver,out _));
        Assert.Null(noResolver);

        // 物种隔离：另一物种不能命中该物种映射，跨物种返回被拒绝。
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(strawberry,null,
            Request("Third.Strawberry","Gift","Evelyn"),Resolve,out var isolated,out _));
        Assert.Null(isolated);
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(strawberry,null,
            Request("Third.Strawberry","Wild"),Resolve,out var strawberryPopulation,out _));
        Assert.Equal("wild",strawberryPopulation);
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(strawberry,null,
            Request("Third.Strawberry","Wild"),_=>HostFounderSourceResolution.Mapped("one"),out _,
            out var crossSpeciesError));
        Assert.Equal("founder-source-population-invalid",crossSpeciesError);

        // 显式群组优先于来源解析，非法显式值拒绝且不回退、不调用来源解析器。
        int callsBefore=calls.Count;
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,"two",
            Request("Third.Parsnip","Gift","Evelyn"),Resolve,out var explicitPopulation,out _));
        Assert.Equal("two",explicitPopulation);
        Assert.Equal(callsBefore,calls.Count);
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,"missing",
            Request("Third.Parsnip","Gift","Evelyn"),Resolve,out _,
            out var explicitError));
        Assert.Equal("founder-population-unknown",explicitError);
        Assert.Equal(callsBefore,calls.Count);
    }

    [Fact]
    public void ResolverFailuresAndMalformedSourceInputsFailClosed()
    {
        var core=BuildCore();
        Assert.True(core.Definitions.TryGetSpecies("Third.Parsnip",out var parsnip));
        Assert.True(HostFounderSourceIdentifier.TryNormalizeOptional(null,null,out var noType,out var noId));
        Assert.Null(noType);
        Assert.Null(noId);
        Assert.True(HostFounderSourceIdentifier.TryNormalizeOptional("Wild",null,out var genericType,out var genericId));
        Assert.Equal("Wild",genericType);
        Assert.Null(genericId);
        Assert.True(HostFounderSourceIdentifier.TryNormalizeOptional("ThirdParty.Custom-Type","Npc_Gift.42",
            out var customType,out var customId));
        Assert.Equal("ThirdParty.Custom-Type",customType);
        Assert.Equal("Npc_Gift.42",customId);
        foreach(var (type,id) in new (string?,string?)[]{
            ("",null),(" ",null),("bad type",null),("Wild.","null"),(".Wild",null),("Wild",""),
            ("Wild"," "),("Wild","bad id"),(new string('x',129),null),(null,"Evelyn"),("Wild","bad..id")
        })
            Assert.False(HostFounderSourceIdentifier.TryNormalizeOptional(type,id,out _,out _),
                $"Expected invalid source context: type='{type}', id='{id}'");

        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Request("Third.Parsnip","Wild"),ctx=>HostFounderSourceResolution.Failed,out _,
            out var failedError));
        Assert.Equal("founder-source-resolution-failed",failedError);
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Request("Third.Parsnip","Wild"),_=>throw new InvalidOperationException("resolution boom"),out _,
            out var thrownError));
        Assert.Equal("founder-source-resolution-failed",thrownError);
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Request("Third.Parsnip","Wild"),_=>null!,out _,out var nullError));
        Assert.Equal("founder-source-resolution-failed",nullError);
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Request("Third.Parsnip","Wild"),_=>new HostFounderSourceResolution(
                HostFounderSourceResolutionStatus.Default,"one"),out _,out var defaultPopulationError));
        Assert.Equal("founder-source-resolution-failed",defaultPopulationError);
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Request("Third.Parsnip","Wild"),_=>HostFounderSourceResolution.Mapped("missing"),out _,
            out var unknownPopulationError));
        Assert.Equal("founder-source-population-invalid",unknownPopulationError);
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            new HostFounderSourceRequest("Third.Parsnip"," "),ctx=>HostFounderSourceResolution.Default,out _,
            out var invalidContextError));
        Assert.Equal("founder-source-invalid",invalidContextError);
    }

    [Fact]
    public void StartupApiSourceContextIsValidatedIdempotentAndConfigurationIndependent()
    {
        var submitted=new List<HostOperationRequest>();
        var core=BuildCore(freeze:false);
        var api=new StartupApi(id=>id=="StardewGenetics.Base",
            isInitialized:()=>true,
            saveSessionAvailable:()=>true,
            canWrite:()=>true,
            role:()=>HostMultiplayerRole.SinglePlayer,
            submitOperation:request=>{submitted.Add(request);return new HostOperationResult(HostOperationStatus.Completed);});
        api.Complete(core);
        Assert.True(api.GetStatus().Capabilities.HasFlag(HostApiCapabilities.FounderSources));
        Assert.Equal(HostFounderSourceRegistrationStatus.Registered,
            api.RegisterFounderSourceResolver("StardewGenetics.Base",
                request=>HostFounderSourceResolution.Mapped("one")));
        Assert.Equal(HostFounderSourceRegistrationStatus.InvalidOrDuplicate,
            api.RegisterFounderSourceResolver("StardewGenetics.Base",
                request=>HostFounderSourceResolution.Mapped("two")));
        Assert.Equal(HostFounderSourceRegistrationStatus.Unauthorized,
            api.RegisterFounderSourceResolver("Other.Mod",_=>HostFounderSourceResolution.Default));

        var request=new HostOperationRequest("req-source",HostOperationKind.RegisterInventoryFounder,0)
        {
            FounderSourceType="Wild"
        };
        Assert.Equal(HostOperationStatus.Completed,api.SubmitOperation(request).Status);
        Assert.Single(submitted);
        Assert.Equal("Wild",submitted[0].FounderSourceType);
        Assert.Null(submitted[0].FounderSourceId);
        Assert.Equal(HostOperationStatus.Reused,api.SubmitOperation(request with { }).Status);
        Assert.Single(submitted);

        // 不同请求语义沿用既有冲突契约；配置/解析结果变化不改变请求键，不会触发冲突或重新提交。
        var explicitConflict=api.SubmitOperation(request with {FounderSourceId="Evelyn"});
        Assert.Equal(HostOperationStatus.Rejected,explicitConflict.Status);
        Assert.Equal("host.request.conflict",explicitConflict.ErrorCode);
        var populationConflict=api.SubmitOperation(request with {FounderPopulation="one"});
        Assert.Equal(HostOperationStatus.Rejected,populationConflict.Status);
        Assert.Equal("host.request.conflict",populationConflict.ErrorCode);
        Assert.Single(submitted);
        var changedResolver=api.SubmitOperation(request);
        Assert.Equal(HostOperationStatus.Reused,changedResolver.Status);
        Assert.Single(submitted);

        var explicitPopulation=new HostOperationRequest("req-explicit",HostOperationKind.RegisterInventoryFounder,0)
        {
            FounderPopulation="two",
            FounderSourceType="Wild",
            FounderSourceId="Evelyn"
        };
        Assert.Equal(HostOperationStatus.Completed,api.SubmitOperation(explicitPopulation).Status);
        var explicitDefault=new HostOperationRequest("req-default",HostOperationKind.RegisterInventoryFounder,0);
        Assert.Equal(HostOperationStatus.Completed,api.SubmitOperation(explicitDefault).Status);
        Assert.Null(submitted[^1].FounderSourceType);
        Assert.Null(submitted[^1].FounderPopulation);

        foreach(var invalid in new[]{
            new HostOperationRequest("req-invalid-empty",HostOperationKind.RegisterInventoryFounder,0){FounderSourceType=""},
            new HostOperationRequest("req-invalid-space",HostOperationKind.RegisterInventoryFounder,0){FounderSourceType=" "},
            new HostOperationRequest("req-invalid-chars",HostOperationKind.RegisterInventoryFounder,0){FounderSourceType="bad type"},
            new HostOperationRequest("req-invalid-id-empty",HostOperationKind.RegisterInventoryFounder,0)
                {FounderSourceType="Wild",FounderSourceId=""},
            new HostOperationRequest("req-invalid-id-space",HostOperationKind.RegisterInventoryFounder,0)
                {FounderSourceType="Wild",FounderSourceId=" "},
            new HostOperationRequest("req-invalid-id-only",HostOperationKind.RegisterInventoryFounder,0)
                {FounderSourceType=null,FounderSourceId="Evelyn"},
            new HostOperationRequest("req-invalid-kind",HostOperationKind.SplitInventoryMaterial,0,1,1)
                {FounderSourceType="Wild"}
        })
        {
            var result=api.SubmitOperation(invalid);
            Assert.Equal(HostOperationStatus.InvalidRequest,result.Status);
            Assert.Equal("host.request.invalid",result.ErrorCode);
        }
        Assert.Equal(submitted.Count(s=>s.RequestId.StartsWith("req-",StringComparison.Ordinal)),
            submitted.Count(s=>s.RequestId is "req-source" or "req-explicit" or "req-default"));
    }

    [Fact]
    public void RegistryWithoutBaseDefaultsAndValidatesResolverResults()
    {
        var registry=new HostFounderSourceRegistry();
        var request=Request("Third.Parsnip","Wild");
        Assert.Equal(HostFounderSourceResolutionStatus.Default,registry.Resolve(request).Status);
        Assert.Equal(HostFounderSourceRegistrationStatus.Unauthorized,
            registry.Register("Other.Mod",_=>HostFounderSourceResolution.Default,_=>false));
        Assert.Equal(HostFounderSourceRegistrationStatus.InvalidOrDuplicate,
            registry.Register("StardewGenetics.Base",null,_=>true));
        Assert.Equal(HostFounderSourceRegistrationStatus.Registered,
            registry.Register("StardewGenetics.Base",ctx=>HostFounderSourceResolution.Mapped("one"),_=>true));
        Assert.Equal(HostFounderSourceResolutionStatus.Mapped,registry.Resolve(request).Status);
        Assert.Equal("one",registry.Resolve(request).Population);
        Assert.Equal(HostFounderSourceRegistrationStatus.InvalidOrDuplicate,
            registry.Register("Other.Mod",_=>HostFounderSourceResolution.Default,_=>true));
        Assert.Equal(HostFounderSourceResolutionStatus.Failed,
            registry.Resolve(new HostFounderSourceRequest("Third.Parsnip","bad type")).Status);
        registry.Close();
        Assert.Equal(HostFounderSourceRegistrationStatus.Closed,
            registry.Register("StardewGenetics.Base",_=>HostFounderSourceResolution.Default,_=>true));
        Assert.Equal(HostFounderSourceResolutionStatus.Default,registry.Resolve(request).Status);
    }

    [Fact]
    public void SourceTransactionsReuseReceiptAndFrozenCandidateAcrossMappingChanges()
    {
        var core=BuildCore();
        var save=core.CreateSave("save-source");
        var time=new GeneticTime("game",15);
        var rulesFingerprint=core.EffectiveRuleFingerprint!;
        string? resolvedPopulation="one";
        HostFounderSourceResolution Resolve(HostFounderSourceRequest request)=>
            HostFounderSourceResolution.Mapped(resolvedPopulation!);
        HostFounderSourceRequest Source()=>Request("Third.Parsnip","Wild");
        string Fingerprint(string materialId)=>HostFounderCandidateSelection.ComputeFounderTransactionFingerprint(
            "save-source",rulesFingerprint,materialId,"Third.Parsnip","physical-1",2,null,Source());

        // 旧默认/显式指纹保持 X02 公式完全兼容。
        Assert.Equal(HostStableIdentity.Fingerprint("core.founder.registration.v1","save-source",
                rulesFingerprint,"m-default","Third.Parsnip","physical-1","2"),
            HostFounderCandidateSelection.ComputeFounderTransactionFingerprint("save-source",rulesFingerprint,
                "m-default","Third.Parsnip","physical-1",2,null,null));
        Assert.Equal(HostStableIdentity.Fingerprint("core.founder.registration.v1","save-source",
                rulesFingerprint,"m-explicit","Third.Parsnip","physical-1","2","population","two"),
            HostFounderCandidateSelection.ComputeFounderTransactionFingerprint("save-source",rulesFingerprint,
                "m-explicit","Third.Parsnip","physical-1",2,"two",null));

        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            core.TryRestoreSave("save-source",snapshot,out var state)?state:null;
        var transactions=new CoreTransactions(store,Restore);
        string materialFingerprint=Fingerprint("material-one");
        Assert.NotEmpty(materialFingerprint);

        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(
            core.Definitions.TryGetSpecies("Third.Parsnip",out var parsnip)?parsnip:null,null,
            Source(),Resolve,out var firstPopulation,out var resolveError));
        Assert.Null(resolveError);
        Assert.Equal("one",firstPopulation);
        bool applied=false;
        var prepared=transactions.Prepare("tx-source","fp-source",0,state=>
        {
            applied=true;
            var founder=core.InitialMaterials.CreateTrackedFounder(state,"Third.Parsnip","material-one",2,time,
                "event-one","node-one","family-one",new Random(3),firstPopulation);
            return founder.Material.Genes["A"].SequenceEqual(new[]{"A","A"});
        },out var preparedTransaction,new[]{
            new StardewGenetics.Core.Events.GeneticEventDraft("core.material.founder.registered","material-one","{}")
        });
        Assert.Equal(TransactionStatus.Prepared,prepared.Status);
        Assert.True(applied);
        var committed=transactions.Commit(Assert.IsType<PreparedTransaction>(preparedTransaction));
        Assert.Equal(TransactionStatus.Committed,committed.Status);
        var receiptFingerprint=committed.Receipt!.Fingerprint;
        Assert.Equal("one",GetPopulation(core,store,Restore,"material-one"));
        Assert.Empty(core.Validation.Validate(Restore(store.Read())!.Lifecycle.Find("material-one")!.Record,
            StardewGenetics.Core.RuleCompatibility.Strict));

        // 映射配置变化后，已提交事务按相同调用方语义重试：复用原回执，不重新解析/生成。
        resolvedPopulation="two";
        applied=false;
        var reused=transactions.Prepare("tx-source","fp-source",1,state=>{applied=true;return true;},out var none);
        Assert.Equal(TransactionStatus.Reused,reused.Status);
        Assert.Null(none);
        Assert.False(applied);
        Assert.Equal(receiptFingerprint,reused.Receipt!.Fingerprint);
        Assert.Equal(1L,store.Read().Revision);
        Assert.Equal("one",GetPopulation(core,store,Restore,"material-one"));
        var conflict=transactions.Prepare("tx-source","fp-other",1,_=>true,out var conflictPrepared);
        Assert.Equal(TransactionStatus.Conflict,conflict.Status);
        Assert.Null(conflictPrepared);

        // 新请求在新映射下解析新群体；旧材料保持原基因型/身份，不重生成。
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(parsnip,null,
            Source(),Resolve,out var secondPopulation,out _));
        Assert.Equal("two",secondPopulation);
        var newPrepared=transactions.Prepare("tx-new","fp-new",1,state=>
        {
            core.InitialMaterials.CreateTrackedFounder(state,"Third.Parsnip","material-two",1,time,
                "event-two","node-two","family-two",new Random(4),secondPopulation);
            return true;
        },out var newPreparedTransaction);
        Assert.Equal(TransactionStatus.Prepared,newPrepared.Status);
        Assert.Equal(TransactionStatus.Committed,
            transactions.Commit(Assert.IsType<PreparedTransaction>(newPreparedTransaction)).Status);
        Assert.Equal("one",GetPopulation(core,store,Restore,"material-one"));
        Assert.Equal("two",GetPopulation(core,store,Restore,"material-two"));

        // 未完成事务沿用已冻结候选：准备后配置变化，提交仍使用准备时的群体，不重新解析。
        resolvedPopulation="one";
        var frozenPrepared=transactions.Prepare("tx-frozen","fp-frozen",2,state=>
        {
            core.InitialMaterials.CreateTrackedFounder(state,"Third.Parsnip","material-frozen",1,time,
                "event-frozen","node-frozen","family-frozen",new Random(5),"one");
            return true;
        },out var frozenTransaction);
        Assert.Equal(TransactionStatus.Prepared,frozenPrepared.Status);
        resolvedPopulation="two";
        var frozen=Assert.IsType<PreparedTransaction>(frozenTransaction);
        Assert.Equal(TransactionStatus.Committed,transactions.Commit(frozen).Status);
        Assert.Equal("one",GetPopulation(core,store,Restore,"material-frozen"));

        // 失败准备不产生材料/家系/修订/回执部分写入。
        long revisionBefore=store.Read().Revision;
        int receiptCountBefore=store.Export().Receipts.Count;
        var rejected=transactions.Prepare("tx-rejected","fp-rejected",revisionBefore,state=>
        {
            try
            {
                core.InitialMaterials.CreateTrackedFounder(state,"Third.Parsnip","material-rejected",1,time,
                    "event-rejected","node-rejected","family-rejected",new Random(6),"missing");
                return true;
            }
            catch(ArgumentException){return false;}
        },out var rejectedPrepared);
        Assert.Equal(TransactionStatus.Rejected,rejected.Status);
        Assert.Null(rejectedPrepared);
        Assert.Equal(revisionBefore,store.Read().Revision);
        Assert.Equal(receiptCountBefore,store.Export().Receipts.Count);
        Assert.Null(Restore(store.Read())!.Lifecycle.Find("material-rejected"));
        Assert.False(Restore(store.Read())!.Lineage.TryGet("node-rejected",out _));
    }

    [Fact]
    public void ResolverFailureKeepsDefaultExplicitAndFrozenTransactionStable()
    {
        var core=BuildCore();
        var save=core.CreateSave("save-r1b");
        var time=new GeneticTime("game",25);
        var rulesFingerprint=core.EffectiveRuleFingerprint!;
        Assert.True(core.Definitions.TryGetSpecies("Third.Parsnip",out var parsnip));
        HostFounderSourceRequest Source(string? sourceId=null)=>Request("Third.Parsnip","Wild",sourceId);
        string Fingerprint(string materialId,string? sourceId=null)=>
            HostFounderCandidateSelection.ComputeFounderTransactionFingerprint(
                "save-r1b",rulesFingerprint,materialId,"Third.Parsnip","physical-2",3,null,Source(sourceId));

        // 解析器异常下默认初始化与合法显式群体调用不触达解析器；非法显式值仍按原契约拒绝。
        int throwingCalls=0;
        HostFounderSourceResolution Throwing(HostFounderSourceRequest request)
        {
            throwingCalls++;
            throw new InvalidOperationException("resolver unavailable");
        }
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(
            parsnip,null,null,Throwing,out var defaultPopulation,out var defaultError));
        Assert.Null(defaultPopulation);
        Assert.Null(defaultError);
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(
            parsnip,"two",Source(),Throwing,out var explicitPopulation,out var explicitError));
        Assert.Equal("two",explicitPopulation);
        Assert.Null(explicitError);
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(
            parsnip,"missing",Source(),Throwing,out _,out var invalidError));
        Assert.Equal("founder-population-unknown",invalidError);
        Assert.Equal(0,throwingCalls);
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(
            parsnip,null,Source(),Throwing,out _,out var sourceError));
        Assert.Equal("founder-source-resolution-failed",sourceError);
        Assert.Equal(1,throwingCalls);

        // 未生成候选前解析失败：无事务修订/回执/材料/家系写入。
        var store=new InMemoryCoreTransactionStore(save.Export(0));
        CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
            core.TryRestoreSave("save-r1b",snapshot,out var state)?state:null;
        var transactions=new CoreTransactions(store,Restore);
        long revisionBefore=store.Read().Revision;
        int receiptsBefore=store.Export().Receipts.Count;
        Assert.False(HostFounderCandidateSelection.TryResolveInitializationPopulation(
            parsnip,null,Source(),Throwing,out _,out _));
        Assert.Equal(revisionBefore,store.Read().Revision);
        Assert.Equal(receiptsBefore,store.Export().Receipts.Count);
        Assert.Null(Restore(store.Read())!.Lifecycle.Find("material-unformed"));
        Assert.False(Restore(store.Read())!.Lineage.TryGet("node-unformed",out _));

        // 已冻结候选：准备后解析器变为异常，提交仍使用冻结候选的群体与数量，不重新解析/重抽。
        Assert.True(HostFounderCandidateSelection.TryResolveInitializationPopulation(
            parsnip,null,Source(),_=>HostFounderSourceResolution.Mapped("one"),out var frozenPopulation,out _));
        Assert.Equal("one",frozenPopulation);
        string frozenFingerprint=Fingerprint("material-frozen");
        var prepared=transactions.Prepare("tx-frozen",frozenFingerprint,0,state=>
        {
            var founder=core.InitialMaterials.CreateTrackedFounder(state,"Third.Parsnip","material-frozen",3,time,
                "event-frozen","node-frozen","family-frozen",new Random(7),frozenPopulation);
            return founder.Material.Genes["A"].SequenceEqual(new[]{"A","A"});
        },out var frozenTransaction);
        Assert.Equal(TransactionStatus.Prepared,prepared.Status);
        int callsBeforeCommit=throwingCalls;
        var frozen=Assert.IsType<PreparedTransaction>(frozenTransaction);
        var committed=transactions.Commit(frozen);
        Assert.Equal(TransactionStatus.Committed,committed.Status);
        Assert.Equal(callsBeforeCommit,throwingCalls);
        var frozenState=Restore(store.Read())!;
        Assert.Equal("one",GetPopulation(core,store,Restore,"material-frozen"));
        Assert.Equal(3,frozenState.Lifecycle.Find("material-frozen")!.Quantity);
        Assert.Empty(core.Validation.Validate(frozenState.Lifecycle.Find("material-frozen")!.Record,
            StardewGenetics.Core.RuleCompatibility.Strict));

        // 已提交事务在解析器异常/配置变化后按原来源语义重试：复用原回执、数量守恒、不重新解析/生成。
        bool applied=false;
        var reused=transactions.Prepare("tx-frozen",frozenFingerprint,1,state=>{applied=true;return true;},
            out var reusedPrepared);
        Assert.Equal(TransactionStatus.Reused,reused.Status);
        Assert.Null(reusedPrepared);
        Assert.False(applied);
        Assert.Equal(committed.Receipt!.Fingerprint,reused.Receipt!.Fingerprint);
        Assert.Equal(1L,store.Read().Revision);
        Assert.Equal("one",GetPopulation(core,store,Restore,"material-frozen"));
        Assert.Equal(3,Restore(store.Read())!.Lifecycle.Find("material-frozen")!.Quantity);

        // 不同来源语义（来源标识变化导致指纹变化）冲突：不触碰解析器/候选/库存/回执。
        int callsBeforeConflict=throwingCalls;
        int receiptsAfterCommit=store.Export().Receipts.Count;
        applied=false;
        var conflict=transactions.Prepare("tx-frozen",Fingerprint("material-frozen","Other"),
            1,state=>{applied=true;return true;},out var conflictPrepared);
        Assert.Equal(TransactionStatus.Conflict,conflict.Status);
        Assert.Null(conflictPrepared);
        Assert.False(applied);
        Assert.Equal(callsBeforeConflict,throwingCalls);
        Assert.Equal(1L,store.Read().Revision);
        Assert.Equal(receiptsAfterCommit,store.Export().Receipts.Count);
        Assert.Equal("one",GetPopulation(core,store,Restore,"material-frozen"));
        Assert.Equal(3,Restore(store.Read())!.Lifecycle.Find("material-frozen")!.Quantity);
        Assert.NotEqual(frozenFingerprint,Fingerprint("material-frozen","Other"));
    }

    private static string GetPopulation(GeneticsCore core,InMemoryCoreTransactionStore store,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,string materialId)
    {
        var record=restore(store.Read())!.Lifecycle.Find(materialId)!.Record;
        return GenesKey(record).Contains("A:A,A",StringComparison.Ordinal)?"one":
            GenesKey(record).Contains("A:a,a",StringComparison.Ordinal)?"two":"other";
    }
}
