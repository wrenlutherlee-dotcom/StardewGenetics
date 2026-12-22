using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Tests;

/// <summary>B8.0-R 始祖初始化身份与回执回归；经过生产规划器、Core 事务、库存计划、联合恢复与种植准备。</summary>
public sealed class B80FounderIdentityRegressionTests
{
    private static readonly SchemaReference SchemaId=new("B80.schema",1);
    private const string AdapterId="stardew.inventory";
    private const string PlayerContainer="player:1";

    private sealed class ColorHandler:ITraitEffectHandler
    {
        public string EffectId=>"B80.color";
        public IReadOnlyList<TraitEffectIntent> Plan(TraitEffectContext context)=>
            new[]{new TraitEffectIntent(EffectId,FlowerColorSelection.Action,context.SubjectId,
                JsonSerializer.Serialize(context.Effect.DiscreteValues.Single()))};
    }

    private sealed class Fixture
    {
        internal string SaveId {get;}="save-b80";
        internal string SpeciesId {get;}="B80.Crop";
        internal byte[] Secret {get;}=Enumerable.Range(1,32).Select(i=>(byte)i).ToArray();
        internal string PhysicalFingerprint {get;}="physical-seed";
        internal GeneticsCore Core {get;}
        internal InMemoryCoreTransactionStore Store {get;private set;}
        internal Func<CoreSaveSnapshot,CoreSaveState?> Restore {get;}
        internal string RulesFingerprint=>Core.EffectiveRuleFingerprint!;

        internal Fixture()
        {
            Core=new GeneticsCore();
            Assert.Empty(Core.Definitions.RegisterSchema(new GenomeSchema(SchemaId,
                new[]{new ChromosomeSpec(1,100),new ChromosomeSpec(2,100)},
                new[]{
                    new LocusSpec("A",1,10,new[]{new AlleleSpec("A",1),new AlleleSpec("a",0)}),
                    new LocusSpec("B",2,20,new[]{new AlleleSpec("B",1),new AlleleSpec("b",0)})
                })));
            Assert.Empty(Core.Definitions.RegisterSpecies(new SpeciesDefinition(SpeciesId,SchemaId,2,
                new Dictionary<string,IReadOnlyList<string>>{
                    ["A"]=new[]{"A","A"},["B"]=new[]{"B","B"}
                })
            {
                InitialPopulation=new[]{
                    new InitialPopulationEntry(1,Pair("A","A","B","B")),
                    new InitialPopulationEntry(1,Pair("A","A","B","b")),
                    new InitialPopulationEntry(1,Pair("A","a","B","b")),
                    new InitialPopulationEntry(1,Pair("a","a","b","b"))
                },
                FounderPopulations=new[]{
                    new FounderPopulationDefinition("stable",WeightedGenotypes:new[]{
                        new InitialPopulationEntry(1,Pair("A","A","B","B"))
                    }),
                    new FounderPopulationDefinition("alt",WeightedGenotypes:new[]{
                        new InitialPopulationEntry(1,Pair("a","a","b","b"))
                    }),
                    new FounderPopulationDefinition("variable",AlleleDistribution:new Dictionary<string,IReadOnlyList<AlleleWeightEntry>>{
                        ["A"]=new[]{new AlleleWeightEntry("A",1),new AlleleWeightEntry("a",1)},
                        ["B"]=new[]{new AlleleWeightEntry("B",1),new AlleleWeightEntry("b",1)}
                    })
                }
            }));
            Assert.True(Core.Development.Register(new(SpeciesId,2,2,2,2,
                Array.Empty<string>(),Array.Empty<string>(),Array.Empty<string>())));
            Assert.True(Core.Bindings.Register(new("stardew","(O)900",MaterialRoles.Item,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew","(O)900",MaterialRoles.Seed,SpeciesId)));
            Assert.True(Core.Bindings.Register(new("stardew","900",MaterialRoles.Plant,SpeciesId)));
            Assert.True(Core.Phenotypes.Register(new("B80.color",EffectAggregation.DiscreteSet)));
            Assert.True(Core.Traits.Register(new TraitRule("B80.red",SchemaId,"B80.color",
                new[]{new AlleleCondition("A","A",1)},0,DiscreteValue:"#FF0000")));
            Assert.True(Core.Traits.Register(new TraitRule("B80.blue",SchemaId,"B80.color",
                new[]{new AlleleCondition("A","A",0,0)},0,DiscreteValue:"#0000FF")));
            Assert.True(Core.Effects.Register(new("B80.color",EffectValueKind.Discrete,
                new[]{FlowerColorSelection.Trigger})));
            Assert.True(Core.EffectHandlers.Register(new ColorHandler()));
            Core.FreezeRules();
            Store=new InMemoryCoreTransactionStore(Core.CreateSave(SaveId).Export(0));
            Restore=snapshot=>Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;
        }

        internal void ReloadCheckpoint()
        {
            var checkpoint=Store.Export();
            Assert.True(InMemoryCoreTransactionStore.TryRestore(checkpoint,Restore,out var reopened));
            Store=reopened!;
        }

        internal string LegacyMaterialId(InventoryAddress address,string? speciesId=null,
            string? fingerprint=null,int? quantity=null)=>
            HostStableIdentity.Derive(Secret,"founder-material",SaveId,address.AdapterId,address.ContainerId,
                address.SlotId,speciesId??SpeciesId,fingerprint??PhysicalFingerprint,
                (quantity??1).ToString(CultureInfo.InvariantCulture));

        internal string TransactionFingerprint(string materialId,string? speciesId=null,
            string? fingerprint=null,int? quantity=null,string? population=null,
            HostFounderSourceRequest? source=null)=>
            HostFounderCandidateSelection.ComputeFounderTransactionFingerprint(SaveId,RulesFingerprint,
                materialId,speciesId??SpeciesId,fingerprint??PhysicalFingerprint,quantity??1,
                population,source);

        internal GeneticTime NextTime(long revision)=>new("stardew:"+SaveId,
            checked(10000L*(1+revision)+600));
    }

    private static Dictionary<string,IReadOnlyList<string>> Pair(string a1,string a2,string b1,string b2)
        =>new(){["A"]=new[]{a1,a2},["B"]=new[]{b1,b2}};

    private static InventoryAddress Slot(int index)=>new(AdapterId,PlayerContainer,
        index.ToString(CultureInfo.InvariantCulture));

    private static ObservedInventorySlot Unbound(Fixture fixture,InventoryAddress address,
        string? speciesId=null,string? fingerprint=null,int? quantity=null)=>
        new(address,null,quantity??1,SpeciesId:speciesId??fixture.SpeciesId,
            Kind:GeneticMaterialKind.Individual,PhysicalFingerprint:fingerprint??fixture.PhysicalFingerprint,
            RequireSpeciesMapping:true);

    private static ObservedInventorySlot Bound(Fixture fixture,InventoryAddress address,string bindingRaw,
        int quantity=1,string? speciesId=null,string? fingerprint=null)=>
        new(address,bindingRaw,quantity,SpeciesId:speciesId??fixture.SpeciesId,
            Kind:GeneticMaterialKind.Individual,PhysicalFingerprint:fingerprint??fixture.PhysicalFingerprint,
            RequireSpeciesMapping:true);

    private static GeneticInventorySnapshot Scan(Fixture fixture,long revision,
        params ObservedInventorySlot[] observations)
    {
        var state=fixture.Restore(fixture.Store.Read())!;
        var scan=InventoryScan.Scan(AdapterId,revision,fixture.SaveId,observations,
            state.Lifecycle.Find,null,state.Lifecycle.FindCarrier);
        Assert.Empty(scan.Issues);
        return Assert.IsType<GeneticInventorySnapshot>(scan.Snapshot);
    }

    private static string GenesKey(GeneticRecord record)=>string.Join("|",
        record.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>pair.Key+":"+string.Join(",",pair.Value)));

    private static string[] GenesArray(GeneticRecord record)=>record.Material.Genes
        .OrderBy(pair=>pair.Key,StringComparer.Ordinal)
        .Select(pair=>pair.Key+":"+string.Join(",",pair.Value)).ToArray();

    private static string? BindingId(string? raw,out MaterialBinding? binding)
    {
        binding=null;
        return raw!=null&&MaterialBindingCodec.TryDecode(raw,out binding)?binding!.MaterialId:null;
    }

    private sealed class RegistrationAttempt
    {
        internal HostFounderInitializationPlan Plan=null!;
        internal GeneticInventorySnapshot? Baseline;
        internal GeneticInventoryPlan? Inventory;
        internal PreparedTransaction? Prepared;
        internal TransactionReceipt? Receipt;
        internal TransactionStatus CommitStatus;
        internal string? BindingRaw;
        internal string? FailureCode;
    }

    private static RegistrationAttempt PrepareAttempt(Fixture fixture,InventoryAddress address,
        IEnumerable<ObservedInventorySlot> observations,string? populationName=null,
        HostFounderSourceRequest? sourceRequest=null,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver=null,
        FlowerColor? color=null,string? speciesId=null,string? fingerprint=null,int? quantity=null,
        long? timeRevision=null)
    {
        string targetSpecies=speciesId??fixture.SpeciesId;
        string targetFingerprint=fingerprint??fixture.PhysicalFingerprint;
        int targetQuantity=quantity??1;
        var snapshot=fixture.Store.Read();
        var state=fixture.Restore(snapshot)!;
        var plan=HostFounderBootstrapPlanner.Plan(fixture.Secret,fixture.SaveId,fixture.RulesFingerprint,
            address,targetSpecies,targetFingerprint,targetQuantity,populationName,sourceRequest,
            fixture.Core.Definitions.TryGetSpecies(targetSpecies,out var definition)?definition:null,
            resolver,state.Lifecycle.Find,state.Lifecycle.FindCarrier,fixture.Store.Find);
        var attempt=new RegistrationAttempt{Plan=plan};
        if(plan.Status!=HostFounderPlanStatus.Prepared)return attempt;
        var observationsArray=observations.ToArray();
        var scanResult=InventoryScan.Scan(AdapterId,0,fixture.SaveId,observationsArray,
            state.Lifecycle.Find,null,state.Lifecycle.FindCarrier);
        if(scanResult.Snapshot==null||scanResult.Issues.Count!=0)
        {
            attempt.FailureCode="inventory-scan";
            return attempt;
        }
        var unbound=observationsArray.Single(item=>item.Address==address);
        var inventoryPlan=FounderInventoryPlan.Register(plan.TransactionId!,scanResult.Snapshot,unbound,
            plan.MaterialId!);
        if(inventoryPlan==null)
        {
            attempt.FailureCode="founder-plan-rejected";
            return attempt;
        }
        attempt.Baseline=scanResult.Snapshot;
        attempt.Inventory=inventoryPlan;
        string materialId=plan.MaterialId!;
        string nodeId=HostStableIdentity.Derive(fixture.Secret,"founder-node",materialId);
        string familyId=HostStableIdentity.Derive(fixture.Secret,"founder-family",materialId);
        string eventId=HostStableIdentity.Derive(fixture.Secret,"founder-event",materialId);
        var time=fixture.NextTime(timeRevision??snapshot.Revision);
        var random=new CalculationRandom(fixture.Secret).Create(fixture.SaveId,"founder",materialId,
            plan.Fingerprint!);
        Func<GeneticRecord,bool>? founderPredicate=null;
        if(color!=null)
        {
            var selected=new FlowerFounderSelection(fixture.Core.Validation,fixture.Core.Phenotypes,
                fixture.Core.Effects).Select(fixture.Core.InitialMaterials,targetSpecies,color,random,
                plan.Population);
            if(selected==null)
            {
                attempt.FailureCode="flower-color-unmatched";
                return attempt;
            }
            founderPredicate=candidate=>
                candidate.Material.Identity.SpeciesId==selected.Material.Identity.SpeciesId&&
                candidate.Material.Genes.Count==selected.Material.Genes.Count&&
                candidate.Material.Genes.All(pair=>
                    selected.Material.Genes.TryGetValue(pair.Key,out var alleles)&&
                    pair.Value.SequenceEqual(alleles));
        }
        var preparedResult=new CoreTransactions(fixture.Store,fixture.Restore).Prepare(
            plan.TransactionId!,plan.Fingerprint!,snapshot.Revision,state=>
            {
                try
                {
                    var founder=fixture.Core.InitialMaterials.CreateTrackedFounder(state,
                        targetSpecies,materialId,targetQuantity,time,eventId,nodeId,familyId,random,
                        plan.Population,HistoryLevel.Basic,founderPredicate);
                    return founder.Material.Kind==GeneticMaterialKind.Individual&&
                        founder.Material.Identity.SpeciesId==targetSpecies;
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
            },out var prepared,new[]{
                new GeneticEventDraft("core.material.founder.registered",materialId,
                    JsonSerializer.Serialize(new {SpeciesId=targetSpecies,Address=address,
                        Quantity=targetQuantity,PhysicalFingerprint=targetFingerprint}))
            });
        if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null)
        {
            attempt.FailureCode="core-prepare-"+preparedResult.Status;
            return attempt;
        }
        if(!InventoryTransactionValidation.TryValidate(snapshot,prepared,scanResult.Snapshot,
            inventoryPlan,fixture.Restore,out _))
        {
            attempt.FailureCode="joint-validation-rejected";
            return attempt;
        }
        attempt.Prepared=prepared;
        attempt.BindingRaw=MaterialBindingCodec.Encode(new(1,fixture.SaveId,materialId));
        return attempt;
    }

    private static RegistrationAttempt Register(Fixture fixture,InventoryAddress address,
        IEnumerable<ObservedInventorySlot> observations,string? populationName=null,
        HostFounderSourceRequest? sourceRequest=null,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolver=null,
        FlowerColor? color=null,string? speciesId=null,string? fingerprint=null,int? quantity=null,
        long? timeRevision=null)
    {
        var attempt=PrepareAttempt(fixture,address,observations,populationName,sourceRequest,resolver,
            color,speciesId,fingerprint,quantity,timeRevision);
        if(attempt.Prepared==null)return attempt;
        var committed=new CoreTransactions(fixture.Store,fixture.Restore).Commit(attempt.Prepared);
        attempt.CommitStatus=committed.Status;
        attempt.Receipt=committed.Receipt;
        if(committed.Status!=TransactionStatus.Committed)
            attempt.FailureCode="core-commit-"+committed.Status;
        return attempt;
    }

    private static void Consume(Fixture fixture,InventoryAddress address,string bindingRaw,int quantity,
        string fingerprint=default!)
    {
        var observations=new[]{Bound(fixture,address,bindingRaw,quantity,
            fingerprint:string.IsNullOrEmpty(fingerprint)?null:fingerprint)};
        var snapshot=Scan(fixture,0,observations);
        var current=fixture.Store.Read();
        var intent=new BatchJointPreparation(fixture.Store,fixture.Restore,fixture.Core.Merge)
            .PrepareConsumption("consume-"+current.Revision.ToString(CultureInfo.InvariantCulture),
                fixture.RulesFingerprint,current.Revision,snapshot,address,quantity,"sale",
                fixture.NextTime(current.Revision));
        Assert.NotNull(intent);
        Assert.Equal(TransactionStatus.Committed,
            new CoreTransactions(fixture.Store,fixture.Restore).Commit(intent!.Core).Status);
        Assert.Equal("core.consumed",
            fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(
                BindingId(bindingRaw,out _)!)!.State);
    }

    private static void AssertResolvedBinding(Fixture fixture,string bindingRaw,string expectedMaterialId,
        int quantity=1,string? speciesId=null)
    {
        var state=fixture.Restore(fixture.Store.Read())!;
        var resolved=MaterialBindingCodec.Resolve(bindingRaw,fixture.SaveId,quantity,
            state.Lifecycle.Find,speciesId??fixture.SpeciesId,GeneticMaterialKind.Individual);
        Assert.Equal(MaterialBindingStatus.Resolved,resolved.Status);
        Assert.Equal(expectedMaterialId,resolved.Material!.Record.MaterialId);
        Assert.Equal("core.active",resolved.Material.State);
        Assert.Empty(fixture.Core.Validation.Validate(resolved.Material.Record,RuleCompatibility.Strict));
    }

    private static bool MatchesColor(Fixture fixture,string speciesId,FlowerColor color,GeneticRecord record)
    {
        var candidate=record with {MaterialId=null,Lineage=null};
        return new FlowerFounderSelection(fixture.Core.Validation,fixture.Core.Phenotypes,
            fixture.Core.Effects).Match(speciesId,color,new[]{candidate}).Count==1;
    }

    private static void AssertPlantable(Fixture fixture,InventoryAddress seedAddress,string bindingRaw,
        string materialId,int quantity=1,string? fingerprint=null)
    {
        var snapshot=Scan(fixture,1,Bound(fixture,seedAddress,bindingRaw,quantity,
            fingerprint:fingerprint));
        Assert.Equal(materialId,snapshot.Slots.Single().MaterialId);
        var planting=new PlantingPreparation(fixture.Store,fixture.Restore,fixture.Core.Bindings,
            fixture.Core.Development).Prepare("plant-"+materialId,fixture.RulesFingerprint,
            fixture.Store.Read().Revision,snapshot,seedAddress,
            new InventoryAddress(AdapterId,PlayerContainer,"field"),"(O)900","900","stardew",
            materialId,fixture.NextTime(fixture.Store.Read().Revision));
        Assert.NotNull(planting);
    }

    [Fact]
    public void NewItemAfterConsumedFounderInSameSlotGetsDistinctIdentityAndValidBinding()
    {
        var fixture=new Fixture();
        var slot=Slot(0);
        var first=Register(fixture,slot,new[]{Unbound(fixture,slot)});
        Assert.Equal(HostFounderPlanStatus.Prepared,first.Plan.Status);
        Assert.Equal(0,first.Plan.Generation);
        Assert.Equal(TransactionStatus.Committed,first.CommitStatus);
        Assert.NotNull(first.BindingRaw);
        string oldMaterialId=first.Plan.MaterialId!;
        string oldTransactionId=first.Plan.TransactionId!;
        // 代次 0 与旧公式完全兼容：历史材料/回执/绑定不作迁移或重写。
        Assert.Equal(fixture.LegacyMaterialId(slot),oldMaterialId);
        Assert.Equal(HostStableIdentity.Derive(fixture.Secret,"founder-transaction",oldMaterialId),
            oldTransactionId);
        Assert.Equal(fixture.TransactionFingerprint(oldMaterialId),first.Plan.Fingerprint);
        string oldReceiptFingerprint=first.Receipt!.Fingerprint;
        Assert.Equal(oldReceiptFingerprint,fixture.Store.Find(oldTransactionId)!.Fingerprint);
        var oldGenes=GenesArray(fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(oldMaterialId)!.Record);
        AssertResolvedBinding(fixture,first.BindingRaw!,oldMaterialId);
        AssertPlantable(fixture,slot,first.BindingRaw!,oldMaterialId);

        // 旧材料通过现有消耗事务终止；旧回执、基因型与历史保持不变，槽位清空。
        Consume(fixture,slot,first.BindingRaw!,1);
        var consumedState=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal("core.consumed",consumedState.Lifecycle.Find(oldMaterialId)!.State);
        Assert.Equal(oldGenes,GenesArray(consumedState.Lifecycle.Find(oldMaterialId)!.Record));
        Assert.Equal(oldReceiptFingerprint,fixture.Store.Find(oldTransactionId)!.Fingerprint);
        Assert.Equal(MaterialBindingStatus.Inactive,
            MaterialBindingCodec.Resolve(first.BindingRaw!,fixture.SaveId,1,consumedState.Lifecycle.Find,
                fixture.SpeciesId,GeneticMaterialKind.Individual).Status);

        // 模拟重新载入旧检查点后，同槽位出现同物种、同物理指纹、同数量的新普通物品。
        fixture.ReloadCheckpoint();
        var second=Register(fixture,slot,new[]{Unbound(fixture,slot)});
        Assert.Equal(HostFounderPlanStatus.Prepared,second.Plan.Status);
        Assert.Equal(1,second.Plan.Generation);
        Assert.NotEqual(oldMaterialId,second.Plan.MaterialId);
        Assert.NotEqual(oldTransactionId,second.Plan.TransactionId);
        Assert.Equal(fixture.TransactionFingerprint(second.Plan.MaterialId!),
            second.Plan.Fingerprint);
        Assert.Equal(TransactionStatus.Committed,second.CommitStatus);
        Assert.NotNull(second.BindingRaw);

        var finalState=fixture.Restore(fixture.Store.Read())!;
        var oldMaterial=finalState.Lifecycle.Find(oldMaterialId)!;
        Assert.Equal("core.consumed",oldMaterial.State);
        Assert.Equal(oldGenes,GenesArray(oldMaterial.Record));
        Assert.Equal(oldReceiptFingerprint,fixture.Store.Find(oldTransactionId)!.Fingerprint);
        var newMaterial=finalState.Lifecycle.Find(second.Plan.MaterialId!)!;
        Assert.Equal("core.active",newMaterial.State);
        Assert.Equal(1,newMaterial.Quantity);
        AssertResolvedBinding(fixture,second.BindingRaw!,second.Plan.MaterialId!);
        AssertPlantable(fixture,slot,second.BindingRaw!,second.Plan.MaterialId!);
    }

    [Fact]
    public void AliveFounderMovedToAnotherSlotDoesNotBlockSameSlotNewItem()
    {
        var fixture=new Fixture();
        var originalSlot=Slot(0);
        var movedSlot=Slot(1);
        var first=Register(fixture,originalSlot,new[]{Unbound(fixture,originalSlot)});
        Assert.Equal(TransactionStatus.Committed,first.CommitStatus);
        string oldMaterialId=first.Plan.MaterialId!;
        string oldTransactionId=first.Plan.TransactionId!;
        string oldBinding=first.BindingRaw!;
        var oldGenes=GenesArray(fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(oldMaterialId)!.Record);
        string oldReceiptFingerprint=fixture.Store.Find(oldTransactionId)!.Fingerprint;

        // 旧绑定材料仍存活并被移到另一槽；原槽位重新出现同属性的未绑定普通物品。
        var second=Register(fixture,originalSlot,new[]{
            Unbound(fixture,originalSlot),Bound(fixture,movedSlot,oldBinding)
        });
        Assert.Equal(HostFounderPlanStatus.Prepared,second.Plan.Status);
        Assert.Equal(1,second.Plan.Generation);
        Assert.NotEqual(oldMaterialId,second.Plan.MaterialId);
        Assert.NotEqual(oldTransactionId,second.Plan.TransactionId);
        Assert.Equal(TransactionStatus.Committed,second.CommitStatus);

        var state=fixture.Restore(fixture.Store.Read())!;
        var oldMaterial=state.Lifecycle.Find(oldMaterialId)!;
        Assert.Equal("core.active",oldMaterial.State);
        Assert.Equal(1,oldMaterial.Quantity);
        Assert.Equal(oldGenes,GenesArray(oldMaterial.Record));
        Assert.Equal(oldReceiptFingerprint,fixture.Store.Find(oldTransactionId)!.Fingerprint);
        AssertResolvedBinding(fixture,oldBinding,oldMaterialId);
        AssertResolvedBinding(fixture,second.BindingRaw!,second.Plan.MaterialId!);
        AssertPlantable(fixture,movedSlot,oldBinding,oldMaterialId);
        AssertPlantable(fixture,originalSlot,second.BindingRaw!,second.Plan.MaterialId!);
        var snapshot=Scan(fixture,1,
            Bound(fixture,originalSlot,second.BindingRaw!),
            Bound(fixture,movedSlot,oldBinding));
        Assert.Equal(2,snapshot.Slots.Count);
        Assert.Equal(2,snapshot.Slots.Sum(slot=>slot.Quantity));
    }

    [Fact]
    public void ConsecutiveAndDifferentSlotInitializationsKeepDistinctDeterministicIdentities()
    {
        var fixture=new Fixture();
        var slot=Slot(0);
        var first=Register(fixture,slot,new[]{Unbound(fixture,slot)});
        Consume(fixture,slot,first.BindingRaw!,1);
        var second=Register(fixture,slot,new[]{Unbound(fixture,slot)});
        Consume(fixture,slot,second.BindingRaw!,1);
        var third=Register(fixture,slot,new[]{Unbound(fixture,slot)});
        Assert.Equal(new[]{0,1,2},
            new[]{first.Plan.Generation,second.Plan.Generation,third.Plan.Generation});
        Assert.Equal(new[]{
            HostFounderBootstrapPlanner.DeriveMaterialId(fixture.Secret,fixture.SaveId,slot,
                fixture.SpeciesId,fixture.PhysicalFingerprint,1,0),
            HostFounderBootstrapPlanner.DeriveMaterialId(fixture.Secret,fixture.SaveId,slot,
                fixture.SpeciesId,fixture.PhysicalFingerprint,1,1),
            HostFounderBootstrapPlanner.DeriveMaterialId(fixture.Secret,fixture.SaveId,slot,
                fixture.SpeciesId,fixture.PhysicalFingerprint,1,2)
        },new[]{first.Plan.MaterialId!,second.Plan.MaterialId!,third.Plan.MaterialId!});
        Assert.Equal(3,new[]{first.Plan.MaterialId,second.Plan.MaterialId,third.Plan.MaterialId}
            .Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(3,new[]{first.Plan.TransactionId,second.Plan.TransactionId,third.Plan.TransactionId}
            .Distinct(StringComparer.Ordinal).Count());
        foreach(var attempt in new[]{first,second,third})
        {
            Assert.Equal(TransactionStatus.Committed,attempt.CommitStatus);
            Assert.NotNull(fixture.Store.Find(attempt.Plan.TransactionId!));
            Assert.Equal(attempt.Plan.MaterialId,
                fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(attempt.Plan.MaterialId!)!.Record.MaterialId);
        }

        // 不同槽位、不同物理指纹/数量：基准输入不同，代次 0 互不冲突且均保持历史公式。
        var otherSlot=Slot(1);
        var slotAttempt=Register(fixture,otherSlot,new[]{Unbound(fixture,otherSlot)});
        Assert.Equal(0,slotAttempt.Plan.Generation);
        Assert.NotEqual(first.Plan.MaterialId,slotAttempt.Plan.MaterialId);
        Assert.Equal(fixture.LegacyMaterialId(otherSlot),slotAttempt.Plan.MaterialId);
        var quantitySlot=Slot(2);
        var quantityAttempt=Register(fixture,quantitySlot,new[]{Unbound(fixture,quantitySlot,quantity:2)},
            quantity:2);
        Assert.Equal(0,quantityAttempt.Plan.Generation);
        Assert.Equal(fixture.LegacyMaterialId(quantitySlot,quantity:2),quantityAttempt.Plan.MaterialId);
        var fingerprintSlot=Slot(3);
        var fingerprintAttempt=Register(fixture,fingerprintSlot,
            new[]{Unbound(fixture,fingerprintSlot,fingerprint:"physical-other")},fingerprint:"physical-other");
        Assert.Equal(0,fingerprintAttempt.Plan.Generation);
        Assert.Equal(fixture.LegacyMaterialId(fingerprintSlot,fingerprint:"physical-other"),
            fingerprintAttempt.Plan.MaterialId);
        Assert.Equal(4,new[]{
            first.Plan.MaterialId!,slotAttempt.Plan.MaterialId!,quantityAttempt.Plan.MaterialId!,
            fingerprintAttempt.Plan.MaterialId!
        }.Distinct(StringComparer.Ordinal).Count());
        Assert.Equal(TransactionStatus.Committed,slotAttempt.CommitStatus);
        Assert.Equal(TransactionStatus.Committed,quantityAttempt.CommitStatus);
        Assert.Equal(TransactionStatus.Committed,fingerprintAttempt.CommitStatus);
        var finalState=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal(2,finalState.Lifecycle.Find(quantityAttempt.Plan.MaterialId!)!.Quantity);
        Assert.Equal(1,finalState.Lifecycle.Find(fingerprintAttempt.Plan.MaterialId!)!.Quantity);
    }

    [Fact]
    public void RepeatedSubmitReusesCommittedReceiptWithoutRecreatingMaterial()
    {
        var fixture=new Fixture();
        var slot=Slot(0);
        var first=Register(fixture,slot,new[]{Unbound(fixture,slot)});
        Assert.Equal(TransactionStatus.Committed,first.CommitStatus);
        long revision=fixture.Store.Read().Revision;
        int receiptCount=fixture.Store.Export().Receipts.Count;
        string genes=GenesKey(fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(first.Plan.MaterialId!)!.Record);

        // 已提交事务重放/重复提交：Core 返回 Reused，不调用 apply，不产生新修订或材料。
        var replay=new CoreTransactions(fixture.Store,fixture.Restore).Commit(first.Prepared!);
        Assert.Equal(TransactionStatus.Reused,replay.Status);
        Assert.Equal(first.Receipt!.Fingerprint,replay.Receipt!.Fingerprint);
        bool applied=false;
        var preparedReplay=new CoreTransactions(fixture.Store,fixture.Restore).Prepare(
            first.Plan.TransactionId!,first.Plan.Fingerprint!,revision,state=>{applied=true;return true;},
            out var duplicate);
        Assert.Equal(TransactionStatus.Reused,preparedReplay.Status);
        Assert.Null(duplicate);
        Assert.False(applied);
        var conflict=new CoreTransactions(fixture.Store,fixture.Restore).Prepare(
            first.Plan.TransactionId!,"different-fingerprint",revision,state=>{applied=true;return true;},
            out var conflictPrepared);
        Assert.Equal(TransactionStatus.Conflict,conflict.Status);
        Assert.Null(conflictPrepared);
        Assert.False(applied);
        Assert.Equal(revision,fixture.Store.Read().Revision);
        Assert.Equal(receiptCount,fixture.Store.Export().Receipts.Count);
        Assert.Equal(genes,GenesKey(fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(first.Plan.MaterialId!)!.Record));

        // 已绑定物品不再作为未绑定候选被重复登记。
        var discovery=InventoryScan.DiscoverUnbound(AdapterId,new[]{Bound(fixture,slot,first.BindingRaw!)},
            speciesId=>fixture.Core.Definitions.TryGetSpecies(speciesId,out _));
        Assert.Empty(discovery.Issues);
        Assert.Empty(discovery.Candidates);
    }

    [Fact]
    public void FailedUncommittedAttemptRetryUsesSameIdentityAndGenotype()
    {
        var fixture=new Fixture();
        var slot=Slot(0);
        var first=PrepareAttempt(fixture,slot,new[]{Unbound(fixture,slot)});
        Assert.NotNull(first.Prepared);
        Assert.Equal(0,first.Plan.Generation);
        var before=fixture.Store.Read();
        Assert.Null(fixture.Restore(before)!.Lifecycle.Find(first.Plan.MaterialId!));
        Assert.Null(fixture.Store.Find(first.Plan.TransactionId!));
        Assert.Equal(0L,before.Revision);

        var retry=PrepareAttempt(fixture,slot,new[]{Unbound(fixture,slot)});
        Assert.NotNull(retry.Prepared);
        Assert.Equal(first.Plan.MaterialId,retry.Plan.MaterialId);
        Assert.Equal(first.Plan.TransactionId,retry.Plan.TransactionId);
        Assert.Equal(first.Plan.Fingerprint,retry.Plan.Fingerprint);
        Assert.Equal(0,retry.Plan.Generation);
        Assert.Equal(first.Prepared!.CandidateJson,retry.Prepared!.CandidateJson);
        Assert.True(CoreSaveCodec.TryDecode(first.Prepared.CandidateJson,out var frozenSnapshot));
        var frozenGenes=GenesArray(fixture.Restore(frozenSnapshot!)!.Lifecycle.Find(first.Plan.MaterialId!)!.Record);

        var committed=new CoreTransactions(fixture.Store,fixture.Restore).Commit(retry.Prepared);
        Assert.Equal(TransactionStatus.Committed,committed.Status);
        var finalState=fixture.Restore(fixture.Store.Read())!;
        Assert.Equal(frozenGenes,GenesArray(finalState.Lifecycle.Find(first.Plan.MaterialId!)!.Record));
        Assert.Equal(1L,fixture.Store.Read().Revision);
        Assert.Single(fixture.Store.Export().Receipts);
    }

    [Fact]
    public void JointFaultRecoveryReusesFrozenCandidateWithoutRerollOrPartialCommit()
    {
        var directory=Path.Combine(Path.GetTempPath(),"sg-b80-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            // A. 预提交库存写入失败：库存/数量/Core 均无部分写入，确认回滚后重试得到相同身份与冻结候选。
            var fixtureA=new Fixture();
            var slotA=Slot(0);
            var attemptA=PrepareAttempt(fixtureA,slotA,new[]{Unbound(fixtureA,slotA)});
            Assert.NotNull(attemptA.Prepared);
            string checkpointA=TransactionCheckpointCodec.Encode(fixtureA.Store.Export());
            var journalA=new HostJointRecoveryJournal(Path.Combine(directory,"a.json"),fixtureA.SaveId);
            var physicalA=attemptA.Baseline!;
            bool failApply=true;
            var adapterA=new HostJointInventoryAdapter(attemptA.Baseline!,attemptA.Inventory!,checkpointA,
                journalA,()=>physicalA,plan=>
                {
                    if(failApply)return PlayerSlotWriteStatus.RecoveryRequired;
                    if(!GeneticInventoryValidation.TryProject(physicalA,plan,out var next)||next==null)
                        return PlayerSlotWriteStatus.Rejected;
                    physicalA=next;
                    return PlayerSlotWriteStatus.Applied;
                });
            var coordinatorA=new JointInventoryTransaction(fixtureA.Store,adapterA,
                journalA.ForNext(checkpointA),fixtureA.Restore);
            Assert.Equal(JointCommitStatus.RecoveryRequired,
                coordinatorA.Begin(attemptA.Prepared!,attemptA.Inventory!));
            Assert.NotNull(journalA.Read());
            Assert.Equal(attemptA.Baseline,physicalA);
            Assert.Equal(0L,fixtureA.Store.Read().Revision);
            Assert.Null(fixtureA.Restore(fixtureA.Store.Read())!.Lifecycle.Find(attemptA.Plan.MaterialId!));
            Assert.Null(fixtureA.Store.Find(attemptA.Plan.TransactionId!));
            Assert.True(journalA.TryConfirmRollback(checkpointA,physicalA,_=>true));
            Assert.Null(journalA.Read());
            failApply=false;
            var retryA=PrepareAttempt(fixtureA,slotA,new[]{Unbound(fixtureA,slotA)});
            Assert.Equal(attemptA.Plan.MaterialId,retryA.Plan.MaterialId);
            Assert.Equal(attemptA.Plan.TransactionId,retryA.Plan.TransactionId);
            Assert.Equal(attemptA.Plan.Fingerprint,retryA.Plan.Fingerprint);
            Assert.Equal(attemptA.Prepared!.CandidateJson,retryA.Prepared!.CandidateJson);
            var retryAdapterA=new HostJointInventoryAdapter(retryA.Baseline!,retryA.Inventory!,checkpointA,
                journalA,()=>physicalA,plan=>{
                    if(!GeneticInventoryValidation.TryProject(physicalA,plan,out var next)||next==null)
                        return PlayerSlotWriteStatus.Rejected;
                    physicalA=next;
                    return PlayerSlotWriteStatus.Applied;
                });
            Assert.Equal(JointCommitStatus.Committed,
                new JointInventoryTransaction(fixtureA.Store,retryAdapterA,
                    journalA.ForNext(checkpointA),fixtureA.Restore).Begin(retryA.Prepared!,retryA.Inventory!));
            Assert.Equal(1L,fixtureA.Store.Read().Revision);
            Assert.Equal(1,physicalA.Slots.Single().Quantity);

            // B. 物理绑定已应用但 Core 提交故障：恢复使用同一冻结候选提交，不重抽、不重复扣减/创建。
            var fixtureB=new Fixture();
            var slotB=Slot(0);
            var attemptB=PrepareAttempt(fixtureB,slotB,new[]{Unbound(fixtureB,slotB)});
            Assert.NotNull(attemptB.Prepared);
            string checkpointB=TransactionCheckpointCodec.Encode(fixtureB.Store.Export());
            var journalB=new HostJointRecoveryJournal(Path.Combine(directory,"b.json"),fixtureB.SaveId);
            var physicalB=attemptB.Baseline!;
            var adapterB=new HostJointInventoryAdapter(attemptB.Baseline!,attemptB.Inventory!,checkpointB,
                journalB,()=>physicalB,plan=>{
                    if(!GeneticInventoryValidation.TryProject(physicalB,plan,out var next)||next==null)
                        return PlayerSlotWriteStatus.Rejected;
                    physicalB=next;
                    return PlayerSlotWriteStatus.Applied;
                });
            var failingStoreB=new FaultingStore(fixtureB.Store){FailCommit=true};
            var coordinatorB=new JointInventoryTransaction(failingStoreB,adapterB,
                journalB.ForNext(checkpointB),fixtureB.Restore);
            Assert.Equal(JointCommitStatus.RecoveryRequired,
                coordinatorB.Begin(attemptB.Prepared!,attemptB.Inventory!));
            Assert.Equal(1,physicalB.Slots.Single().Quantity);
            Assert.Equal(0L,fixtureB.Store.Read().Revision);
            Assert.Null(fixtureB.Store.Find(attemptB.Plan.TransactionId!));
            Assert.NotNull(journalB.Read());
            var preparedB=attemptB.Prepared!;
            Assert.True(CoreSaveCodec.TryDecode(preparedB.CandidateJson,out var frozenB));
            var frozenGenesB=GenesArray(fixtureB.Restore(frozenB!)!.Lifecycle.Find(attemptB.Plan.MaterialId!)!.Record);
            failingStoreB.FailCommit=false;
            var recoveredB=new JointInventoryTransaction(failingStoreB,adapterB,journalB,fixtureB.Restore);
            Assert.Equal(JointCommitStatus.Committed,recoveredB.Recover());
            Assert.Equal(1L,fixtureB.Store.Read().Revision);
            Assert.Equal(attemptB.Plan.TransactionId,fixtureB.Store.Find(attemptB.Plan.TransactionId!)!.Id);
            Assert.Equal(frozenGenesB,
                GenesArray(fixtureB.Restore(fixtureB.Store.Read())!.Lifecycle.Find(attemptB.Plan.MaterialId!)!.Record));
            Assert.Equal(1,physicalB.Slots.Single().Quantity);
            Assert.Equal(1,fixtureB.Restore(fixtureB.Store.Read())!.Lifecycle.Find(attemptB.Plan.MaterialId!)!.Quantity);

            // C. Core 已提交但恢复日志完成中断：重新加载日志按冻结候选证据确认提交，不重抽/不二次扣减。
            var fixtureC=new Fixture();
            var slotC=Slot(0);
            var attemptC=PrepareAttempt(fixtureC,slotC,new[]{Unbound(fixtureC,slotC)});
            Assert.NotNull(attemptC.Prepared);
            string checkpointC=TransactionCheckpointCodec.Encode(fixtureC.Store.Export());
            string journalPathC=Path.Combine(directory,"c.json");
            var journalC=new HostJointRecoveryJournal(journalPathC,fixtureC.SaveId);
            var physicalC=attemptC.Baseline!;
            var adapterC=new HostJointInventoryAdapter(attemptC.Baseline!,attemptC.Inventory!,checkpointC,
                journalC,()=>physicalC,plan=>{
                    if(!GeneticInventoryValidation.TryProject(physicalC,plan,out var next)||next==null)
                        return PlayerSlotWriteStatus.Rejected;
                    physicalC=next;
                    return PlayerSlotWriteStatus.Applied;
                });
            var throwingJournalC=new ThrowingAfterCompleteJournal(journalC.ForNext(checkpointC));
            var coordinatorC=new JointInventoryTransaction(fixtureC.Store,adapterC,
                throwingJournalC,fixtureC.Restore);
            Assert.Throws<IOException>(()=>coordinatorC.Begin(attemptC.Prepared!,attemptC.Inventory!));
            Assert.NotNull(journalC.Read());
            Assert.Equal(1L,fixtureC.Store.Read().Revision);
            Assert.NotNull(fixtureC.Store.Find(attemptC.Plan.TransactionId!));
            var preparedC=attemptC.Prepared!;
            Assert.True(CoreSaveCodec.TryDecode(preparedC.CandidateJson,out var frozenC));
            var frozenGenesC=GenesArray(fixtureC.Restore(frozenC!)!.Lifecycle.Find(attemptC.Plan.MaterialId!)!.Record);
            string savedCheckpointC=TransactionCheckpointCodec.Encode(fixtureC.Store.Export());
            var reopenedC=new HostJointRecoveryJournal(journalPathC,fixtureC.SaveId);
            Assert.True(reopenedC.TryConfirmJointCommit(fixtureC.Core,savedCheckpointC,physicalC,_=>true,
                history=>HostCropHistoryAnalyzer.CollectBoundaries(history,_=>null,true),
                ()=>true,committedPlayerContainerId:PlayerContainer));
            Assert.Null(reopenedC.Read());
            Assert.Equal(1L,fixtureC.Store.Read().Revision);
            Assert.Equal(frozenGenesC,
                GenesArray(fixtureC.Restore(fixtureC.Store.Read())!.Lifecycle.Find(attemptC.Plan.MaterialId!)!.Record));
            Assert.Equal(1,physicalC.Slots.Single().Quantity);
        }
        finally
        {
            try{Directory.Delete(directory,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    [Fact]
    public void SourceAndExplicitPopulationPlanningKeepsCallerSemanticsAndOldEvidence()
    {
        var fixture=new Fixture();
        var slot=Slot(0);
        var first=Register(fixture,slot,new[]{Unbound(fixture,slot)},populationName:"stable");
        Assert.Equal(HostFounderPlanStatus.Prepared,first.Plan.Status);
        Assert.Equal("stable",first.Plan.Population);
        Assert.Equal(fixture.TransactionFingerprint(first.Plan.MaterialId!,population:"stable"),
            first.Plan.Fingerprint);
        var firstRecord=fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(first.Plan.MaterialId!)!.Record;
        Assert.Equal(new[]{"A","A"},firstRecord.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"B","B"},firstRecord.Material.Genes["B"].ToArray());
        string oldReceiptFingerprint=first.Receipt!.Fingerprint;
        Consume(fixture,slot,first.BindingRaw!,1);

        var source=new HostFounderSourceRequest(fixture.SpeciesId,"Wild");
        Func<HostFounderSourceRequest,HostFounderSourceResolution> resolver=
            request=>HostFounderSourceResolution.Mapped("alt");
        var second=Register(fixture,slot,new[]{Unbound(fixture,slot)},sourceRequest:source,resolver:resolver);
        Assert.Equal(HostFounderPlanStatus.Prepared,second.Plan.Status);
        Assert.Equal(1,second.Plan.Generation);
        Assert.Equal("alt",second.Plan.Population);
        Assert.Equal(fixture.TransactionFingerprint(second.Plan.MaterialId!,source:source),
            second.Plan.Fingerprint);
        Assert.NotEqual(first.Plan.Fingerprint,second.Plan.Fingerprint);
        Assert.Equal(TransactionStatus.Committed,second.CommitStatus);
        var secondRecord=fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(second.Plan.MaterialId!)!.Record;
        Assert.Equal(new[]{"a","a"},secondRecord.Material.Genes["A"].ToArray());
        Assert.Equal(new[]{"b","b"},secondRecord.Material.Genes["B"].ToArray());
        Assert.Equal(oldReceiptFingerprint,fixture.Store.Find(first.Plan.TransactionId!)!.Fingerprint);
        AssertResolvedBinding(fixture,second.BindingRaw!,second.Plan.MaterialId!);
        AssertPlantable(fixture,slot,second.BindingRaw!,second.Plan.MaterialId!);

        // 解析失败在任何写入前拒绝；非法显式群体与未知来源失败均不产生材料/回执/修订。
        Consume(fixture,slot,second.BindingRaw!,1);
        long revision=fixture.Store.Read().Revision;
        int receipts=fixture.Store.Export().Receipts.Count;
        var failedResolution=HostFounderBootstrapPlanner.Plan(fixture.Secret,fixture.SaveId,
            fixture.RulesFingerprint,slot,fixture.SpeciesId,fixture.PhysicalFingerprint,1,null,source,
            fixture.Core.Definitions.TryGetSpecies(fixture.SpeciesId,out var species)?species:null,
            _=>throw new InvalidOperationException("resolver unavailable"),
            fixture.Restore(fixture.Store.Read())!.Lifecycle.Find,
            fixture.Restore(fixture.Store.Read())!.Lifecycle.FindCarrier,fixture.Store.Find);
        Assert.Equal(HostFounderPlanStatus.Rejected,failedResolution.Status);
        Assert.Equal("founder-source-resolution-failed",failedResolution.ErrorCode);
        var invalidPopulation=HostFounderBootstrapPlanner.Plan(fixture.Secret,fixture.SaveId,
            fixture.RulesFingerprint,slot,fixture.SpeciesId,fixture.PhysicalFingerprint,1,"missing",null,
            fixture.Core.Definitions.TryGetSpecies(fixture.SpeciesId,out var species2)?species2:null,
            null,fixture.Restore(fixture.Store.Read())!.Lifecycle.Find,
            fixture.Restore(fixture.Store.Read())!.Lifecycle.FindCarrier,fixture.Store.Find);
        Assert.Equal(HostFounderPlanStatus.Rejected,invalidPopulation.Status);
        Assert.Equal("founder-population-unknown",invalidPopulation.ErrorCode);
        Assert.Equal(revision,fixture.Store.Read().Revision);
        Assert.Equal(receipts,fixture.Store.Export().Receipts.Count);
        var expectedNext=HostFounderBootstrapPlanner.DeriveMaterialId(fixture.Secret,fixture.SaveId,slot,
            fixture.SpeciesId,fixture.PhysicalFingerprint,1,2);
        Assert.Null(fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(expectedNext));
        Assert.Null(fixture.Store.Find(HostFounderBootstrapPlanner.DeriveTransactionId(
            fixture.Secret,expectedNext)));
    }

    [Fact]
    public void FlowerColorConstraintAppliesToNewMaterialAndFailsClosedWithoutPartialWrites()
    {
        var fixture=new Fixture();
        var slot=Slot(0);
        var red=new FlowerColor(255,0,0);
        const string redFingerprint="physical-red";
        var first=Register(fixture,slot,new[]{Unbound(fixture,slot,fingerprint:redFingerprint)},
            populationName:"stable",color:red,fingerprint:redFingerprint);
        Assert.Equal(TransactionStatus.Committed,first.CommitStatus);
        string oldMaterialId=first.Plan.MaterialId!;
        var oldRecord=fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(oldMaterialId)!.Record;
        Assert.True(MatchesColor(fixture,fixture.SpeciesId,red,oldRecord));
        var oldGenes=GenesArray(oldRecord);
        Consume(fixture,slot,first.BindingRaw!,1,fingerprint:redFingerprint);

        var second=Register(fixture,slot,new[]{Unbound(fixture,slot,fingerprint:redFingerprint)},
            color:red,fingerprint:redFingerprint);
        Assert.Equal(HostFounderPlanStatus.Prepared,second.Plan.Status);
        Assert.Equal(1,second.Plan.Generation);
        Assert.NotEqual(oldMaterialId,second.Plan.MaterialId);
        Assert.Equal(TransactionStatus.Committed,second.CommitStatus);
        var newRecord=fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(second.Plan.MaterialId!)!.Record;
        Assert.True(MatchesColor(fixture,fixture.SpeciesId,red,newRecord));
        Assert.Equal(oldGenes,
            GenesArray(fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(oldMaterialId)!.Record));
        AssertResolvedBinding(fixture,second.BindingRaw!,second.Plan.MaterialId!);
        AssertPlantable(fixture,slot,second.BindingRaw!,second.Plan.MaterialId!);

        Consume(fixture,slot,second.BindingRaw!,1,fingerprint:redFingerprint);
        var doomedPlan=HostFounderBootstrapPlanner.Plan(fixture.Secret,fixture.SaveId,
            fixture.RulesFingerprint,slot,fixture.SpeciesId,redFingerprint,1,null,null,
            fixture.Core.Definitions.TryGetSpecies(fixture.SpeciesId,out var species)?species:null,
            null,fixture.Restore(fixture.Store.Read())!.Lifecycle.Find,
            fixture.Restore(fixture.Store.Read())!.Lifecycle.FindCarrier,fixture.Store.Find);
        Assert.Equal(HostFounderPlanStatus.Prepared,doomedPlan.Status);
        Assert.Equal(2,doomedPlan.Generation);
        long revision=fixture.Store.Read().Revision;
        int receiptCount=fixture.Store.Export().Receipts.Count;
        var doomed=Register(fixture,slot,new[]{Unbound(fixture,slot,fingerprint:redFingerprint)},
            color:new FlowerColor(0,255,0),fingerprint:redFingerprint);
        Assert.Equal("flower-color-unmatched",doomed.FailureCode);
        Assert.Null(doomed.Prepared);
        Assert.Equal(revision,fixture.Store.Read().Revision);
        Assert.Equal(receiptCount,fixture.Store.Export().Receipts.Count);
        Assert.Null(fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(doomedPlan.MaterialId!));
        Assert.Null(fixture.Store.Find(doomedPlan.TransactionId!));
    }

    [Fact]
    public void InventoryWriteFailurePreservesQuantityAndRetryKeepsIdentity()
    {
        var fixture=new Fixture();
        var existingSlot=Slot(1);
        var existing=Register(fixture,existingSlot,new[]{Unbound(fixture,existingSlot,quantity:2)},quantity:2);
        Assert.Equal(TransactionStatus.Committed,existing.CommitStatus);
        var existingGenes=GenesArray(fixture.Restore(fixture.Store.Read())!
            .Lifecycle.Find(existing.Plan.MaterialId!)!.Record);
        var slot=Slot(0);
        var observations=new[]{Unbound(fixture,slot,quantity:3),
            Bound(fixture,existingSlot,existing.BindingRaw!,2)};
        var attempt=PrepareAttempt(fixture,slot,observations,quantity:3);
        Assert.NotNull(attempt.Prepared);
        Assert.NotNull(PhysicalInventoryGuard.ForPlan(attempt.Baseline!,attempt.Inventory!,observations));
        // 快照仅表示受管绑定槽；既有受管槽数量 2，未绑定新物品数量 3 未进入快照前仍保持原数量。
        Assert.Equal(2,attempt.Baseline!.Slots.Sum(item=>item.Quantity));
        Assert.Equal(3,observations[0].Quantity);
        string checkpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var directory=Path.Combine(Path.GetTempPath(),"sg-b80-qty-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var journal=new HostJointRecoveryJournal(Path.Combine(directory,"journal.json"),fixture.SaveId);
            var physical=attempt.Baseline!;
            bool fail=true;
            var adapter=new HostJointInventoryAdapter(attempt.Baseline!,attempt.Inventory!,checkpoint,
                journal,()=>physical,plan=>{
                    if(fail)return PlayerSlotWriteStatus.RecoveryRequired;
                    if(!GeneticInventoryValidation.TryProject(physical,plan,out var next)||next==null)
                        return PlayerSlotWriteStatus.Rejected;
                    physical=next;
                    return PlayerSlotWriteStatus.Applied;
                });
            var coordinator=new JointInventoryTransaction(fixture.Store,adapter,
                journal.ForNext(checkpoint),fixture.Restore);
            Assert.Equal(JointCommitStatus.RecoveryRequired,
                coordinator.Begin(attempt.Prepared!,attempt.Inventory!));
            Assert.Equal(2,physical.Slots.Sum(item=>item.Quantity));
            Assert.DoesNotContain(physical.Slots,item=>item.Address==slot);
            Assert.Equal(1L,fixture.Store.Read().Revision);
            Assert.Null(fixture.Restore(fixture.Store.Read())!.Lifecycle.Find(attempt.Plan.MaterialId!));
            Assert.True(journal.TryConfirmRollback(checkpoint,physical,_=>true));
            Assert.Null(journal.Read());

            fail=false;
            var retry=PrepareAttempt(fixture,slot,observations,quantity:3);
            Assert.Equal(attempt.Plan.MaterialId,retry.Plan.MaterialId);
            Assert.Equal(attempt.Plan.TransactionId,retry.Plan.TransactionId);
            Assert.Equal(attempt.Plan.Fingerprint,retry.Plan.Fingerprint);
            Assert.Equal(attempt.Prepared!.CandidateJson,retry.Prepared!.CandidateJson);
            var appliedAdapter=new HostJointInventoryAdapter(retry.Baseline!,retry.Inventory!,checkpoint,
                journal,()=>physical,plan=>{
                    if(!GeneticInventoryValidation.TryProject(physical,plan,out var next)||next==null)
                        return PlayerSlotWriteStatus.Rejected;
                    physical=next;
                    return PlayerSlotWriteStatus.Applied;
                });
            Assert.Equal(JointCommitStatus.Committed,
                new JointInventoryTransaction(fixture.Store,appliedAdapter,
                    journal.ForNext(checkpoint),fixture.Restore).Begin(retry.Prepared!,retry.Inventory!));
            Assert.Equal(2L,fixture.Store.Read().Revision);
            Assert.Equal(5,physical.Slots.Sum(item=>item.Quantity));
            Assert.Equal(2,physical.Slots.Single(item=>item.Address==existingSlot).Quantity);
            Assert.Equal(3,physical.Slots.Single(item=>item.Address==slot).Quantity);
            var state=fixture.Restore(fixture.Store.Read())!;
            Assert.Equal(2,state.Lifecycle.Find(existing.Plan.MaterialId!)!.Quantity);
            Assert.Equal(existingGenes,GenesArray(state.Lifecycle.Find(existing.Plan.MaterialId!)!.Record));
            Assert.Equal(3,state.Lifecycle.Find(retry.Plan.MaterialId!)!.Quantity);
            Assert.Equal("core.active",state.Lifecycle.Find(retry.Plan.MaterialId!)!.State);
            AssertResolvedBinding(fixture,retry.BindingRaw!,retry.Plan.MaterialId!,3);
        }
        finally
        {
            try{Directory.Delete(directory,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    [Fact]
    public void MissingPlainFounderCanBeAuthenticatedAndRegisteredWithoutChangingExistingBinding()
    {
        var fixture=new Fixture();
        var slot=Slot(7);
        const int quantity=9;
        string id=fixture.LegacyMaterialId(slot,quantity:quantity);
        string raw=MaterialBindingCodec.Encode(new(1,fixture.SaveId,id));
        var original=Bound(fixture,slot,raw,quantity,fingerprint:"bound-physical-seed");
        var unbound=Unbound(fixture,slot,quantity:quantity);
        var state=fixture.Restore(fixture.Store.Read())!;
        Assert.True(fixture.Core.Definitions.TryGetSpecies(fixture.SpeciesId,out var species));
        Assert.True(MaterialBindingCodec.TryDecode(raw,out var binding));
        HostFounderInitializationPlan Prove(InventoryAddress address,int count,MaterialBinding value,
            string fingerprint)=>HostFounderBootstrapPlanner.PlanMissingPlainFounder(fixture.Secret,
                fixture.SaveId,fixture.RulesFingerprint,address,fixture.SpeciesId,fingerprint,count,
                value,species!,state.Lifecycle.Find,state.Lifecycle.FindCarrier,fixture.Store.Find);
        var proof=Prove(slot,quantity,binding!,fixture.PhysicalFingerprint);
        Assert.Equal(HostFounderPlanStatus.Prepared,proof.Status);
        Assert.Equal(id,proof.MaterialId);
        Assert.Equal(HostFounderPlanStatus.Rejected,
            Prove(slot,quantity-1,binding!,fixture.PhysicalFingerprint).Status);
        Assert.Equal(HostFounderPlanStatus.Rejected,
            Prove(Slot(8),quantity,binding!,fixture.PhysicalFingerprint).Status);
        Assert.Equal(HostFounderPlanStatus.Rejected,
            Prove(slot,quantity,binding! with {SaveId="foreign"},fixture.PhysicalFingerprint).Status);
        Assert.Equal(HostFounderPlanStatus.Rejected,
            Prove(slot,quantity,binding!,"different-physical-fingerprint").Status);
        var scan=InventoryScan.Scan(AdapterId,0,fixture.SaveId,new[]{original},
            state.Lifecycle.Find,null,state.Lifecycle.FindCarrier);
        Assert.Null(scan.Snapshot);
        Assert.Equal("Missing",Assert.Single(scan.Issues).Code);
        var normalized=HostFounderBootstrapPlanner.NormalizeMissingPlainFounder(scan,new[]{original},
            original,unbound,id);
        Assert.NotNull(normalized);
        Assert.Equal(unbound,Assert.Single(normalized!));
        var duplicate=original with {Address=Slot(8)};
        var duplicates=new[]{original,duplicate};
        var duplicateScan=InventoryScan.Scan(AdapterId,0,fixture.SaveId,duplicates,
            state.Lifecycle.Find,null,state.Lifecycle.FindCarrier);
        Assert.Null(HostFounderBootstrapPlanner.NormalizeMissingPlainFounder(duplicateScan,duplicates,
            original,unbound,id));
        var attempt=PrepareAttempt(fixture,slot,normalized!,quantity:quantity);
        Assert.NotNull(attempt.Prepared);
        Assert.Equal(proof.TransactionId,attempt.Plan.TransactionId);
        Assert.Equal(proof.Fingerprint,attempt.Plan.Fingerprint);
        Assert.True(CoreSaveCodec.TryDecode(attempt.Prepared!.CandidateJson,out var candidate));
        var candidateState=fixture.Restore(candidate!)!;
        var projected=InventoryScan.Scan(AdapterId,1,fixture.SaveId,new[]{original},
            candidateState.Lifecycle.Find,null,candidateState.Lifecycle.FindCarrier);
        Assert.NotNull(projected.Snapshot);
        Assert.Equal(id,Assert.Single(projected.Snapshot!.Slots).MaterialId);
        Assert.Equal(quantity,Assert.Single(projected.Snapshot.Slots).Quantity);
        string checkpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        var directory=Path.Combine(Path.GetTempPath(),"sg-b80-orphan-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var journal=new HostJointRecoveryJournal(Path.Combine(directory,"journal.json"),fixture.SaveId);
            bool applied=false;
            var adapter=new HostJointInventoryAdapter(attempt.Baseline!,attempt.Inventory!,checkpoint,
                journal,()=>applied?projected.Snapshot!:attempt.Baseline!,_=>{
                    applied=true;return PlayerSlotWriteStatus.Applied;
                });
            Assert.Equal(JointCommitStatus.Committed,
                new JointInventoryTransaction(fixture.Store,adapter,journal.ForNext(checkpoint),
                    fixture.Restore).Begin(attempt.Prepared!,attempt.Inventory!));
            fixture.ReloadCheckpoint();
            Assert.Equal(raw,original.Binding);
            AssertResolvedBinding(fixture,raw,id,quantity);
            state=fixture.Restore(fixture.Store.Read())!;
            Assert.Equal(HostFounderPlanStatus.Rejected,
                Prove(slot,quantity,binding!,fixture.PhysicalFingerprint).Status);
            // 即使材料查询缺失，原事务回执仍禁止重新登记同一身份。
            Assert.Equal(HostFounderPlanStatus.Rejected,
                HostFounderBootstrapPlanner.PlanMissingPlainFounder(fixture.Secret,fixture.SaveId,
                    fixture.RulesFingerprint,slot,fixture.SpeciesId,fixture.PhysicalFingerprint,
                    quantity,binding!,species!,_=>null,_=>null,fixture.Store.Find).Status);
        }
        finally
        {
            try{Directory.Delete(directory,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TwoMissingFounderStacksIncludingShopFingerprintReconstructTogetherAndReplayFromOldCheckpoint(bool secondInChest)
    {
        var fixture=new Fixture();
        var state=fixture.Restore(fixture.Store.Read())!;
        string checkpoint=TransactionCheckpointCodec.Encode(fixture.Store.Export());
        Assert.True(fixture.Core.Definitions.TryGetSpecies(fixture.SpeciesId,out var species));
        var first=Slot(7);
        // 实测快速存档：背包槽 7 稻苗 9 个，农场普通箱子 (76,19) 槽 18 防风草种子 10 个。
        var second=secondInChest?HostInventoryAddressEvidence.ChestSlot("Farm",76,19,18):Slot(18);
        string rice=fixture.LegacyMaterialId(first,quantity:9);
        // 商店始祖身份使用报价指纹；当前物品无法反推出原报价。
        string parsnip=fixture.LegacyMaterialId(Slot(18),fingerprint:"shop-offer-fingerprint",quantity:10);
        var binding1=new MaterialBinding(1,fixture.SaveId,rice);
        var binding2=new MaterialBinding(1,fixture.SaveId,parsnip);
        var old=new[]{
            Bound(fixture,first,MaterialBindingCodec.Encode(binding1),9,fingerprint:"bound-rice"),
            Bound(fixture,second,MaterialBindingCodec.Encode(binding2),10,fingerprint:"bound-parsnip")
        };
        var unbound=new[]{Unbound(fixture,first,quantity:9),Unbound(fixture,second,quantity:10)};
        HostFounderInitializationPlan Prove(InventoryAddress address,int quantity,MaterialBinding binding,
            string evidence)=>HostFounderBootstrapPlanner.PlanReconstruction(fixture.Secret,fixture.SaveId,
                fixture.RulesFingerprint,address,fixture.SpeciesId,fixture.PhysicalFingerprint,quantity,
                binding,species!,evidence,state.Lifecycle.Find,state.Lifecycle.FindCarrier,fixture.Store.Find);
        var plans=new[]{Prove(first,9,binding1,checkpoint),Prove(second,10,binding2,checkpoint)};
        Assert.All(plans,plan=>Assert.Equal(HostFounderPlanStatus.Prepared,plan.Status));
        Assert.Equal(rice,plans[0].MaterialId);
        Assert.Equal(parsnip,plans[1].MaterialId);
        Assert.Equal(HostFounderPlanStatus.Rejected,
            Prove(second,10,binding2 with {SaveId="another-save"},checkpoint).Status);
        Assert.Equal(HostFounderPlanStatus.Rejected,
            Prove(second,10,binding2 with {MaterialId="host.founder-material.not-canonical"},checkpoint).Status);
        Assert.Equal(HostFounderPlanStatus.Rejected,
            HostFounderBootstrapPlanner.PlanMissingPlainFounder(fixture.Secret,fixture.SaveId,
                fixture.RulesFingerprint,second,fixture.SpeciesId,fixture.PhysicalFingerprint,10,binding2,
                species!,state.Lifecycle.Find,state.Lifecycle.FindCarrier,fixture.Store.Find).Status);

        var scan=InventoryScan.Scan(AdapterId,0,fixture.SaveId,old,
            state.Lifecycle.Find,null,state.Lifecycle.FindCarrier);
        Assert.Equal(2,scan.Issues.Count);
        Assert.Null(HostFounderBootstrapPlanner.NormalizeMissingPlainFounder(scan,old,old[0],unbound[0],rice));
        var proofs=new[]{(old[0],unbound[0],rice),(old[1],unbound[1],parsnip)};
        var normalized=HostFounderBootstrapPlanner.NormalizeMissingPlainFounders(scan,old,proofs);
        Assert.NotNull(normalized);
        Assert.Equal(unbound,normalized!.ToArray());
        var duplicate=old.Append(old[0] with {Address=Slot(19)}).ToArray();
        var bad=InventoryScan.Scan(AdapterId,0,fixture.SaveId,duplicate,
            state.Lifecycle.Find,null,state.Lifecycle.FindCarrier);
        Assert.Null(HostFounderBootstrapPlanner.NormalizeMissingPlainFounders(bad,duplicate,proofs));
        var baseline=Scan(fixture,0,normalized!.ToArray());
        string tx=HostStableIdentity.Derive(fixture.Secret,"founder-reconstruction-transaction",
            fixture.SaveId,rice,parsnip);
        var changes=plans.Select((plan,i)=>FounderInventoryPlan.Register(tx,baseline,
            unbound[i],plan.MaterialId!)!.Changes.Single()).ToArray();
        var inventory=new GeneticInventoryPlan(tx,AdapterId,0,changes);
        Assert.NotNull(PhysicalInventoryGuard.ForPlan(baseline,inventory,normalized!));
        var drafts=plans.Select((plan,i)=>new GeneticEventDraft("core.material.founder.registered",
            plan.MaterialId!,JsonSerializer.Serialize(new {SpeciesId=fixture.SpeciesId,Address=unbound[i].Address,
                Quantity=unbound[i].Quantity,PhysicalFingerprint=unbound[i].PhysicalFingerprint,
                MissingFounderReconstruction=true}))).ToArray();
        var result=new CoreTransactions(fixture.Store,fixture.Restore).Prepare(tx,"reconstruction-fingerprint",
            fixture.Store.Read().Revision,candidate=>{
                foreach(var (plan,i) in plans.Select((plan,i)=>(plan,i)))
                {
                    string id=plan.MaterialId!;
                    fixture.Core.InitialMaterials.CreateTrackedFounder(candidate,fixture.SpeciesId,
                        id,unbound[i].Quantity,fixture.NextTime(0),
                        HostStableIdentity.Derive(fixture.Secret,"founder-event",id),
                        HostStableIdentity.Derive(fixture.Secret,"founder-node",id),
                        HostStableIdentity.Derive(fixture.Secret,"founder-family",id),
                        new CalculationRandom(fixture.Secret).Create(fixture.SaveId,"founder",id,plan.Fingerprint!),
                        null,HistoryLevel.Basic,null);
                }
                return true;
            },out var prepared,drafts);
        Assert.Equal(TransactionStatus.Prepared,result.Status);
        var intent=new JointInventoryIntent(prepared!,inventory);
        Assert.True(HostJointRecoveryJournal.IsMissingFounderReconstruction(intent));
        // 即使事件与计划一致，也不得借重建路径登记其他玩家、游标、临时出货或机器库存。
        foreach(var unsupported in new[]{
            new InventoryAddress(AdapterId,"player:999","18"),
            new InventoryAddress(AdapterId,first.ContainerId,"cursor"),
            HostInventoryAddressEvidence.ChestSlot("Farm",76,19,18,true),
            HostInventoryAddressEvidence.MachineSlot("Farm",76,19)})
        {
            var invalidChange=changes[1] with {Address=unsupported,After=changes[1].After! with {Address=unsupported}};
            var invalidDraft=drafts[1] with {Payload=JsonSerializer.Serialize(new {
                SpeciesId=fixture.SpeciesId,Address=unsupported,Quantity=unbound[1].Quantity,
                PhysicalFingerprint=unbound[1].PhysicalFingerprint,MissingFounderReconstruction=true})};
            Assert.False(HostJointRecoveryJournal.IsMissingFounderReconstruction(intent with {
                Inventory=inventory with {Changes=new[]{changes[0],invalidChange}},
                Core=prepared! with {Events=new[]{drafts[0],invalidDraft}}}));
        }
        Assert.False(HostJointRecoveryJournal.IsMissingFounderReconstruction(intent with {
            Inventory=inventory with {Changes=changes.Take(1).ToArray()}}));
        Assert.False(HostJointRecoveryJournal.IsMissingFounderReconstruction(intent with {
            Core=prepared! with {Events=drafts.Select(e=>e with {Payload="{}"}).ToArray()}}));
        Assert.True(CoreSaveCodec.TryDecode(prepared!.CandidateJson,out var next));
        var projectedState=fixture.Restore(next!)!;
        var projected=InventoryScan.Scan(AdapterId,1,fixture.SaveId,old,
            projectedState.Lifecycle.Find,null,projectedState.Lifecycle.FindCarrier);
        Assert.NotNull(projected.Snapshot);
        Assert.Equal(19,projected.Snapshot!.Slots.Sum(slot=>slot.Quantity));
        var directory=Path.Combine(Path.GetTempPath(),"sg-b80-two-orphans-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var journal=new HostJointRecoveryJournal(Path.Combine(directory,"journal.json"),fixture.SaveId);
            bool applied=false;
            var adapter=new HostJointInventoryAdapter(baseline,inventory,checkpoint,journal,
                ()=>applied?projected.Snapshot!:baseline,_=>{applied=true;return PlayerSlotWriteStatus.Applied;});
            Assert.Equal(JointCommitStatus.Committed,new JointInventoryTransaction(fixture.Store,adapter,
                journal.ForNext(checkpoint),fixture.Restore).Begin(prepared!,inventory));
            Assert.True(journal.TryRestoreCommittedFounderSuffix(fixture.Core,checkpoint,session=>{
                var restored=fixture.Restore(session.Store.Read())!;
                return InventoryScan.Scan(AdapterId,1,fixture.SaveId,old,restored.Lifecycle.Find,
                    null,restored.Lifecycle.FindCarrier).Snapshot!=null;
            },out var replayed));
            using var recovered=replayed!;
            Assert.Equal(TransactionCheckpointCodec.Encode(fixture.Store.Export()),recovered.Capture());
            fixture.ReloadCheckpoint();
            AssertResolvedBinding(fixture,old[0].Binding!,rice,9);
            AssertResolvedBinding(fixture,old[1].Binding!,parsnip,10);
            Assert.Equal(HostFounderPlanStatus.Rejected,
                Prove(second,10,binding2,TransactionCheckpointCodec.Encode(fixture.Store.Export())).Status);
        }
        finally
        {
            try{Directory.Delete(directory,true);}catch(IOException){}catch(UnauthorizedAccessException){}
        }
    }

    private sealed class FaultingStore : ICoreTransactionStore
    {
        private readonly InMemoryCoreTransactionStore inner;
        internal bool FailCommit {get;set;}
        internal FaultingStore(InMemoryCoreTransactionStore inner)=>this.inner=inner;
        public CoreSaveSnapshot Read()=>inner.Read();
        public TransactionReceipt? Find(string id)=>inner.Find(id);
        public bool TryCommit(long expectedRevision,CoreSaveSnapshot next,TransactionReceipt receipt)=>
            !FailCommit&&inner.TryCommit(expectedRevision,next,receipt);
    }

    private sealed class ThrowingAfterCompleteJournal : IJointInventoryRecoveryStore
    {
        private readonly IJointInventoryRecoveryStore inner;
        internal ThrowingAfterCompleteJournal(IJointInventoryRecoveryStore inner)=>this.inner=inner;
        public JointInventoryIntent? Read()=>inner.Read();
        public bool TryBegin(JointInventoryIntent intent)=>inner.TryBegin(intent);
        public void Complete(string transactionId)
        {
            inner.Complete(transactionId);
            throw new IOException("Injected fault after recovery journal completion.");
        }
    }
}
