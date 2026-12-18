using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Inheritance;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class B65HostEngineeringConvergenceTests
{
    private static HostEngineeringCarrierObservation Observe(int slot,string? carrierId,
        string? itemId=null,int quantity=1,string? saveId=null,bool hasCarrier=true,bool hasMaterial=false,
        bool decoded=true,int version=1)=>
        new(slot,itemId??HostEngineeringTestEnv.LoadedCarrierItem,quantity,hasCarrier,hasMaterial,decoded,
            version,saveId??HostEngineeringTestEnv.SaveId,carrierId);

    private static HostEngineeringTestEnv CarrierProjectionEnv()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"src-growth",1,
                HostEngineeringTestEnv.Time,"track-src-growth");
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"src-color",1,
                HostEngineeringTestEnv.Time,"track-src-color");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-growth","Growth",0,"A","src-growth",quantity:2);
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-color","Color",1,"R","src-color",quantity:1);
        });
        return env;
    }

    [Fact]
    public void PlayerCarrierProjectionResolvesAuthoritativePayloadFiltersAndHidesRestrictedFields()
    {
        var env=CarrierProjectionEnv();
        var state=env.Current();
        var observations=new[]{
            Observe(2,"carrier-color",quantity:1),
            Observe(0,"carrier-growth",quantity:2),
            Observe(1,"missing-carrier",quantity:1),
            Observe(3,"carrier-growth",quantity:2,saveId:"save-other"),
            Observe(4,null,hasCarrier:false)
        };
        var full=HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full),out var error);
        Assert.Null(error);
        Assert.NotNull(full);
        var fullEntries=full!;
        Assert.Equal(new[]{0,1,2,3,4},fullEntries.Select(entry=>entry.SlotIndex).ToArray());
        var growth=fullEntries.Single(entry=>entry.SlotIndex==0);
        Assert.True(growth.Resolved);
        Assert.Equal("carrier-growth",growth.CarrierMaterialId);
        Assert.Equal(2,growth.Quantity);
        Assert.Equal(HostEngineeringTestEnv.LoadedCarrierItem,growth.QualifiedItemId);
        Assert.Equal(HostEngineeringTestEnv.SpeciesId,growth.SpeciesId);
        Assert.Equal(HostEngineeringTestEnv.CarrierId,growth.DefinitionId);
        Assert.Equal(HostEngineeringTestEnv.LoadedCarrierItem,growth.ResourceId);
        Assert.Equal("Growth",growth.LocusId);
        Assert.Equal(0,growth.SourceCopyPosition);
        Assert.Equal("A",growth.AlleleId);
        Assert.Equal("src-growth",growth.SourceMaterialId);
        Assert.Equal("source-src-growth",growth.TraceId);
        Assert.Equal(HostEngineeringTestEnv.Time.ClockId,growth.ExtractedAtClockId);
        Assert.Equal(HostEngineeringTestEnv.Time.Tick,growth.ExtractedAtTick);
        var color=fullEntries.Single(entry=>entry.SlotIndex==2);
        Assert.True(color.Resolved);
        Assert.Equal("carrier-color",color.CarrierMaterialId);
        Assert.Equal(1,color.SourceCopyPosition);
        Assert.Equal("R",color.AlleleId);
        foreach(int unresolvedSlot in new[]{1,3,4})
        {
            var unresolved=fullEntries.Single(entry=>entry.SlotIndex==unresolvedSlot);
            Assert.False(unresolved.Resolved);
            Assert.Null(unresolved.CarrierMaterialId);
            Assert.Null(unresolved.SpeciesId);
            Assert.Null(unresolved.DefinitionId);
            Assert.Null(unresolved.ResourceId);
            Assert.Null(unresolved.LocusId);
            Assert.Null(unresolved.SourceCopyPosition);
            Assert.Null(unresolved.AlleleId);
            Assert.Null(unresolved.SourceMaterialId);
            Assert.Null(unresolved.TraceId);
            Assert.Null(unresolved.ExtractedAtClockId);
            Assert.Null(unresolved.ExtractedAtTick);
        }

        // 合法可见字段筛选仅匹配权威已解析条目；无法确认槽位在带载荷筛选时被排除。
        Assert.Equal(new[]{0,2},HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full,
                SpeciesId:HostEngineeringTestEnv.SpeciesId),out _)!.Select(entry=>entry.SlotIndex).ToArray());
        Assert.Equal(new[]{2},HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full,
                LocusId:"Color"),out _)!.Select(entry=>entry.SlotIndex).ToArray());
        Assert.Equal(new[]{0},HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full,
                AlleleId:"A"),out _)!.Select(entry=>entry.SlotIndex).ToArray());
        Assert.Equal(new[]{0,2},HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full,
                DefinitionId:HostEngineeringTestEnv.CarrierId),out _)!.Select(entry=>entry.SlotIndex).ToArray());
        Assert.Empty(HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full,
                DefinitionId:"Other.Definition"),out _)!);

        // 四档可见性只遮蔽字段，不改变条目数量/顺序；隐藏筛选使用同一稳定错误且不泄露隐藏值。
        var noStructure=HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(
                HostEngineeringInfoVisibility.NoChromosomeStructure),out _)!;
        Assert.Equal(5,noStructure.Count);
        Assert.All(noStructure.Where(entry=>entry.Resolved),entry=>{
            Assert.Null(entry.SourceCopyPosition);
            Assert.NotNull(entry.LocusId);
            Assert.NotNull(entry.AlleleId);
            Assert.NotNull(entry.DefinitionId);
            Assert.NotNull(entry.ResourceId);
            Assert.NotNull(entry.SourceMaterialId);
            Assert.NotNull(entry.TraceId);
        });
        var noAllele=HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(
                HostEngineeringInfoVisibility.NoAlleleDetails),out _)!;
        Assert.Equal(5,noAllele.Count);
        Assert.All(noAllele.Where(entry=>entry.Resolved),entry=>{
            Assert.Null(entry.LocusId);
            Assert.Null(entry.AlleleId);
            Assert.Null(entry.SourceCopyPosition);
            Assert.NotNull(entry.DefinitionId);
            Assert.NotNull(entry.ResourceId);
            Assert.NotNull(entry.SourceMaterialId);
            Assert.NotNull(entry.TraceId);
            Assert.NotNull(entry.ExtractedAtClockId);
            Assert.NotNull(entry.ExtractedAtTick);
        });
        var speciesOnly=HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(
                HostEngineeringInfoVisibility.SpeciesOnly),out _)!;
        Assert.Equal(5,speciesOnly.Count);
        Assert.All(speciesOnly.Where(entry=>entry.Resolved),entry=>{
            Assert.Equal(HostEngineeringTestEnv.SpeciesId,entry.SpeciesId);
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

        var restrictedFilters=new[]{
            new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.NoAlleleDetails,LocusId:"Growth"),
            new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.NoAlleleDetails,AlleleId:"A"),
            new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.SpeciesOnly,DefinitionId:
                HostEngineeringTestEnv.CarrierId)
        };
        foreach(var restricted in restrictedFilters)
        {
            Assert.Null(HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
                env.Core.InheritanceDefinitions,restricted,out var filterError));
            Assert.Equal(HostEngineeringCarrierProjection.FilterRestricted,filterError);
        }
        foreach(var invalid in new HostEngineeringCarrierFilter?[]{
            null,
            new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full,SpeciesId:"bad species"),
            new HostEngineeringCarrierFilter((HostEngineeringInfoVisibility)99)
        })
        {
            Assert.Null(HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
                env.Core.InheritanceDefinitions,invalid,out var invalidError));
            Assert.Equal(HostEngineeringCarrierProjection.InvalidRequest,invalidError);
        }
    }

    [Fact]
    public void PlayerCarrierProjectionMarksStaleForgedAndMismatchedReferencesUnresolved()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            save.Lifecycle.Track(HostEngineeringTestEnv.Record(core),"source",1,
                HostEngineeringTestEnv.Time,"track-source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-active","Growth",0,"A","source");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-inactive","Growth",0,"a","source");
            Assert.True(save.Lifecycle.ChangeCarrierState("carrier-inactive","core.consumed",
                HostEngineeringTestEnv.Time,"consume-inactive","test.consume"));
        });
        var state=env.Current();
        var observations=new[]{
            Observe(0,"carrier-active"),
            Observe(1,"carrier-inactive"),
            Observe(2,"missing-carrier"),
            Observe(3,"carrier-active",saveId:"foreign-save"),
            Observe(4,"carrier-active",quantity:2),
            Observe(5,"carrier-active",itemId:"(O)999"),
            Observe(6,"carrier-active",hasMaterial:true),
            Observe(7,"carrier-active",decoded:false),
            Observe(8,"carrier-active",version:2)
        };
        var entries=HostEngineeringCarrierProjection.Build(state,HostEngineeringTestEnv.SaveId,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full),out var error);
        Assert.Null(error);
        Assert.NotNull(entries);
        Assert.Equal(9,entries!.Count);
        Assert.True(entries.Single(entry=>entry.SlotIndex==0).Resolved);
        foreach(var entry in entries.Where(entry=>entry.SlotIndex!=0))
        {
            Assert.False(entry.Resolved);
            Assert.Null(entry.CarrierMaterialId);
            Assert.Null(entry.SpeciesId);
            Assert.Null(entry.LocusId);
            Assert.Null(entry.AlleleId);
            Assert.Null(entry.SourceMaterialId);
            Assert.Null(entry.TraceId);
        }
        Assert.Null(HostEngineeringCarrierProjection.Build(state,null,observations,
            env.Core.InheritanceDefinitions,new HostEngineeringCarrierFilter(),out var missingState));
        Assert.Equal(HostEngineeringCarrierProjection.Unavailable,missingState);
    }

    [Fact]
    public void StartupApiPlayerCarrierQueryEnforcesOwnerRoleSaveAndUnsupportedBoundaries()
    {
        var installed=new HashSet<string>{HostEngineeringTestEnv.Owner};
        var initialized=true;
        var saveAvailable=true;
        var role=HostMultiplayerRole.Host;
        HostEngineeringCarrierFilter? seen=null;
        var api=new StartupApi(id=>installed.Contains(id),isInitialized:()=>initialized,
            saveSessionAvailable:()=>saveAvailable,canWrite:()=>true,role:()=>role,
            playerCarrierQuery:filter=>{
                seen=filter;
                return new HostEngineeringCarrierQueryResult(HostEngineeringCarrierQueryStatus.Available,
                    null,7,Array.Empty<HostEngineeringCarrierEntry>());
            });
        var filter=new HostEngineeringCarrierFilter(HostEngineeringInfoVisibility.Full,LocusId:"Growth");
        var allowed=api.QueryPlayerCarriers(HostEngineeringTestEnv.Owner,filter);
        Assert.Equal(HostEngineeringCarrierQueryStatus.Available,allowed.Status);
        Assert.Equal(7,allowed.CoreRevision);
        Assert.Same(filter,seen);
        var status=api.GetStatus();
        Assert.True(status.Capabilities.HasFlag(HostApiCapabilities.EngineeringCarrierProjection));
        Assert.True(status.Capabilities.HasFlag(HostApiCapabilities.EngineeringPhenotypePrediction));
        Assert.False(status.RemoteWritesEnabled);
        Assert.Equal(HostEngineeringCarrierQueryStatus.Unauthorized,
            api.QueryPlayerCarriers("Other.Owner",filter).Status);
        Assert.Equal(HostEngineeringCarrierQueryStatus.Unauthorized,
            api.QueryPlayerCarriers(HostEngineeringTestEnv.Owner+"x",filter).Status);
        role=HostMultiplayerRole.Guest;
        Assert.Equal(HostEngineeringCarrierQueryStatus.Unauthorized,
            api.QueryPlayerCarriers(HostEngineeringTestEnv.Owner,filter).Status);
        role=HostMultiplayerRole.Unknown;
        Assert.Equal(HostEngineeringCarrierQueryStatus.Unavailable,
            api.QueryPlayerCarriers(HostEngineeringTestEnv.Owner,filter).Status);
        role=HostMultiplayerRole.Host;
        initialized=false;
        Assert.Equal(HostEngineeringCarrierQueryStatus.Uninitialized,
            api.QueryPlayerCarriers(HostEngineeringTestEnv.Owner,filter).Status);
        initialized=true;
        saveAvailable=false;
        Assert.Equal(HostEngineeringCarrierQueryStatus.Unavailable,
            api.QueryPlayerCarriers(HostEngineeringTestEnv.Owner,filter).Status);
        saveAvailable=true;
        var noHandler=new StartupApi(id=>installed.Contains(id),isInitialized:()=>true,
            saveSessionAvailable:()=>true,role:()=>HostMultiplayerRole.Host);
        Assert.Equal(HostEngineeringCarrierQueryStatus.Unavailable,
            noHandler.QueryPlayerCarriers(HostEngineeringTestEnv.Owner,filter).Status);
        var failing=new StartupApi(id=>installed.Contains(id),isInitialized:()=>true,
            saveSessionAvailable:()=>true,role:()=>HostMultiplayerRole.Host,
            playerCarrierQuery:_=>throw new InvalidOperationException("fail"));
        Assert.Equal(HostEngineeringCarrierQueryStatus.Unavailable,
            failing.QueryPlayerCarriers(HostEngineeringTestEnv.Owner,filter).Status);
    }

    [Fact]
    public void PreviewPredictionMatchesExecutedCandidateAndRemainsPure()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            var target=HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"});
            Assert.NotNull(save.Lifecycle.Track(target,"target",1,HostEngineeringTestEnv.Time,"track-target"));
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-growth","Growth",0,"a","target");
            HostEngineeringTestEnv.TrackCarrier(save,"carrier-color","Color",0,"r","target");
        });
        var view=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"target",HostEngineeringTestEnv.SeedItem,1),
            SlotSpec.Carrier(1,"carrier-growth",1),
            SlotSpec.Carrier(2,"carrier-color",1),
            SlotSpec.Plain(3,HostEngineeringTestEnv.BlankCarrierItem,1)));
        var request=env.EditRequest(new[]{
            new HostEngineeringReplacement("Growth",0,new HostEngineeringSlotRef("player","1")),
            new HostEngineeringReplacement("Color",0,new HostEngineeringSlotRef("player","2"))
        },requestId:"req-b65-edit");
        var beforeJson=CoreSaveCodec.Encode(env.Raw());
        var checkpointBefore=env.Store.Export();
        var plan=env.Plan(request,view,money:20000);
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.Equal(beforeJson,CoreSaveCodec.Encode(env.Raw()));
        Assert.Equal(checkpointBefore.Receipts.Count,env.Store.Export().Receipts.Count);
        Assert.Equal(0,env.Raw().Revision);
        Assert.Null(env.Store.Find(plan.TransactionId));

        var prediction=plan.PhenotypePrediction;
        Assert.NotNull(prediction);
        Assert.Equal(HostEngineeringPhenotypePredictionStatus.Known,prediction!.Status);
        Assert.Null(prediction.ReasonCode);
        Assert.Equal(2,prediction.Effects!.Count);
        var growth=prediction.Effects.Single(entry=>entry.EffectId==HostEngineeringTestEnv.Owner+".effect.growth");
        Assert.Equal(1.5,growth.Before!.NumericValue);
        Assert.Equal(1.0,growth.After!.NumericValue);
        Assert.True(growth.Changed);
        var color=prediction.Effects.Single(entry=>entry.EffectId==HostEngineeringTestEnv.Owner+".effect.color");
        Assert.Equal(new[]{"Red"},color.Before!.DiscreteValues!);
        Assert.Equal(new[]{"White"},color.After!.DiscreteValues!);
        Assert.True(color.Changed);

        // 重复预览得到同一权威预测与计划凭证，不消耗随机状态或写入计划。
        var repeat=env.Plan(request,view,money:20000);
        Assert.Equal(plan.PlanToken,repeat.PlanToken);
        Assert.Equal(prediction.Effects!.Select(entry=>entry.EffectId),
            repeat.PhenotypePrediction!.Effects!.Select(entry=>entry.EffectId));
        Assert.Equal(prediction.Effects!.Select(entry=>entry.Changed),
            repeat.PhenotypePrediction!.Effects!.Select(entry=>entry.Changed));
        Assert.Equal(2,repeat.PhenotypePrediction!.Effects!.Count(entry=>entry.Changed));

        // 可见性遮蔽：Normal 可见变化/预测；Hard/SpeciesOnly 同时隐藏变化与可反推表型。
        var noStructureRequest=request with {Visibility=HostEngineeringInfoVisibility.NoChromosomeStructure};
        var normalPlan=env.Plan(noStructureRequest,view,money:20000);
        Assert.True(normalPlan.Prepared);
        Assert.Equal(HostEngineeringPhenotypePredictionStatus.Known,normalPlan.PhenotypePrediction!.Status);
        Assert.Equal(2,normalPlan.PhenotypePrediction.Effects!.Count);
        foreach(var restrictedVisibility in new[]{
            HostEngineeringInfoVisibility.NoAlleleDetails,HostEngineeringInfoVisibility.SpeciesOnly
        })
        {
            var restrictedPlan=env.Plan(request with {Visibility=restrictedVisibility},view,money:20000);
            Assert.True(restrictedPlan.Prepared,restrictedPlan.ErrorCode);
            Assert.Equal(HostEngineeringPhenotypePredictionStatus.Restricted,
                restrictedPlan.PhenotypePrediction!.Status);
            Assert.Null(restrictedPlan.PhenotypePrediction.Effects);
            var filtered=HostEngineeringPreviewProjection.FilterResult(restrictedPlan.ResultDetails,restrictedVisibility);
            Assert.NotNull(filtered);
            if(restrictedVisibility==HostEngineeringInfoVisibility.NoAlleleDetails)
            {
                Assert.Null(filtered!.Changes);
                Assert.Null(filtered.LocusId);
                Assert.Null(filtered.AlleleId);
            }
            else
            {
                Assert.Null(filtered!.Changes);
                Assert.Null(filtered.Ploidy);
                Assert.Null(filtered.DefinitionId);
                Assert.Null(filtered.ResourceId);
            }
            string json=JsonSerializer.Serialize(new{filtered,restrictedPlan.PhenotypePrediction});
            Assert.DoesNotContain("Growth",json,StringComparison.Ordinal);
            Assert.DoesNotContain("White",json,StringComparison.Ordinal);
        }

        // 执行前预期费用/计划凭证校验保持；旧计划在新费用/状态下被拒绝。
        var expected=request with {ExpectedGoldCost=plan.Fee!.FinalCost,ExpectedPlanToken=plan.PlanToken};
        Assert.Null(HostEngineeringExpectations.Check(plan,expected));
        var wrongCost=expected with {ExpectedGoldCost=expected.ExpectedGoldCost+1};
        Assert.Equal(HostEngineeringErrors.PlanChanged,HostEngineeringExpectations.Check(plan,wrongCost));
        var wrongToken=expected with {ExpectedPlanToken="forged"};
        Assert.Equal(HostEngineeringErrors.PlanChanged,HostEngineeringExpectations.Check(plan,wrongToken));
        var changedMoney=env.Plan(expected,view,money:19999);
        Assert.NotEqual(plan.PlanToken,changedMoney.PlanToken);
        Assert.Equal(HostEngineeringErrors.PlanChanged,HostEngineeringExpectations.Check(changedMoney,expected));

        // 提交后实际结果由 Core 执行产生；公开表型查询与预览投影一致。
        env.CommitCore(plan);
        var executed=env.Current().Lifecycle.Find(plan.ResultId!);
        Assert.NotNull(executed);
        Assert.NotEqual("target",executed!.Record.MaterialId);
        Assert.NotNull(executed.Record.Lineage);
        var effects=env.Core.Query.EvaluatePhenotype(executed.Record);
        Assert.Equal(1.0,effects.Single(effect=>effect.EffectId==HostEngineeringTestEnv.Owner+".effect.growth")
            .NumericValue);
        Assert.Equal(new[]{"White"},effects.Single(effect=>effect.EffectId==HostEngineeringTestEnv.Owner+".effect.color")
            .DiscreteValues);
        var consistency=HostEngineeringPhenotypeProjection.Build(env.Core,HostEngineeringOperation.GeneEditing,
            env.Current().Lifecycle.Find("target")!.Record,executed.Record,HostEngineeringInfoVisibility.Full);
        Assert.Equal(HostEngineeringPhenotypePredictionStatus.Known,consistency.Status);
        Assert.Equal(prediction.Effects!.Select(entry=>entry.EffectId),consistency.Effects!.Select(entry=>entry.EffectId));
        Assert.Equal(1.0,consistency.Effects!.Single(entry=>entry.EffectId.EndsWith(".effect.growth",StringComparison.Ordinal))
            .After!.NumericValue);
        Assert.Equal(new[]{"White"},consistency.Effects!.Single(entry=>entry.EffectId.EndsWith(".effect.color",StringComparison.Ordinal))
            .After!.DiscreteValues);
        Assert.Equal(1,env.Raw().Revision);
        Assert.NotNull(env.Store.Find(plan.TransactionId));
    }

    [Fact]
    public void ExtractionPredictionIsUnknownAndUnavailablePredictionNeverFabricatesResults()
    {
        var env=new HostEngineeringTestEnv(seed:(core,save)=>{
            var source=HostEngineeringTestEnv.Record(core,new[]{"A","a"},new[]{"R","r"},new[]{"F","f"});
            Assert.NotNull(save.Lifecycle.Track(source,"source",1,HostEngineeringTestEnv.Time,"track-source"));
        });
        var view=env.View(ContainerSpec.Player(
            SlotSpec.Material(0,"source",HostEngineeringTestEnv.HarvestItem,1),
            SlotSpec.Plain(1,HostEngineeringTestEnv.BlankCarrierItem,1)));
        var extraction=env.Plan(env.ExtractRequest("req-b65-extract"),view,money:10000);
        Assert.True(extraction.Prepared,extraction.ErrorCode);
        Assert.Equal(HostEngineeringPhenotypePredictionStatus.Unknown,extraction.PhenotypePrediction!.Status);
        Assert.Equal(HostEngineeringPhenotypeProjection.ExtractionRequiresRecipient,
            extraction.PhenotypePrediction.ReasonCode);
        Assert.Null(extraction.PhenotypePrediction.Effects);
        var restrictedExtraction=env.Plan(env.ExtractRequest("req-b65-extract-restricted",
            visibility:HostEngineeringInfoVisibility.NoAlleleDetails),view,money:10000);
        Assert.True(restrictedExtraction.Prepared);
        Assert.Equal(HostEngineeringPhenotypePredictionStatus.Restricted,
            restrictedExtraction.PhenotypePrediction!.Status);
        Assert.Null(restrictedExtraction.PhenotypePrediction.Effects);

        var unavailable=HostEngineeringPhenotypeProjection.Build(null,HostEngineeringOperation.GeneEditing,
            null,null,HostEngineeringInfoVisibility.Full);
        Assert.Equal(HostEngineeringPhenotypePredictionStatus.Unknown,unavailable.Status);
        Assert.Equal(HostEngineeringPhenotypeProjection.PredictionUnavailable,unavailable.ReasonCode);
        Assert.Null(unavailable.Effects);
    }
}
