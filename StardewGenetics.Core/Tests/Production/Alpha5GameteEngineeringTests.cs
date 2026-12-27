using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Host;
using Xunit;

namespace StardewGenetics.Production.Tests;

public sealed class Alpha5GameteEngineeringTests
{
    private sealed record Held(int Slot,string MaterialId,string ItemId,int Quantity);

    private sealed class Fixture
    {
        internal HostEngineeringTestEnv Env {get;}
        private readonly Dictionary<int,Held> slots=new();

        internal Fixture(Action<IGeneticsHostPolicyRegistry>? configurePolicies=null,bool includeAutoCrop=false)
        {
            Env=new HostEngineeringTestEnv(configurePolicies:configurePolicies,
                includeHeat:true,includeGameteItems:true,includeAutoCrop:includeAutoCrop);
        }

        internal Held Place(string id,GeneticRecord record,string itemId,int slot,int quantity=1)
        {
            Env.MutateSeed(state=>state.Lifecycle.Track(record with {MaterialId=null},id,quantity,
                HostEngineeringTestEnv.Time,"seed:"+id));
            var held=new Held(slot,id,itemId,quantity);
            slots[slot]=held;
            return held;
        }

        internal HostEngineeringInventoryView View()=>Env.View(ContainerSpec.Player(slots.Values
            .Select(item=>SlotSpec.Material(item.Slot,item.MaterialId,item.ItemId,item.Quantity)).ToArray()));

        internal HostEngineeringRequest Request(string id,HostEngineeringOperation operation,Held source,
            string? locus=null,int copy=-1,int chromosome=-1,int donorCopy=-1,Held? donor=null,Held? partner=null,
            string role="",HostEngineeringInfoVisibility visibility=HostEngineeringInfoVisibility.Full,
            int? expectedGold=null,string? planToken=null)=>new(id,operation,Env.CurrentRawRevision,
                new HostEngineeringSlotRef("player",source.Slot.ToString()),role,locus,copy,null,null,null,null,
                visibility,expectedGold,planToken)
            {
                Donor=donor==null?null:new HostEngineeringSlotRef("player",donor.Slot.ToString()),
                Partner=partner==null?null:new HostEngineeringSlotRef("player",partner.Slot.ToString()),
                ChromosomeNumber=chromosome,DonorCopyPosition=donorCopy
            };

        internal static GeneticRecord Gamete(string species,int ploidy,IReadOnlyDictionary<int,int> chromosomes,
            IReadOnlyDictionary<string,IReadOnlyList<string>> genes,
            IReadOnlyDictionary<string,IReadOnlyList<int>>? copyIndices=null,bool unrestricted=false)
            =>new(1,new GeneticMaterial(new GeneticIdentity(species,new SchemaReference(
                HostEngineeringTestEnv.SchemaId,1)),GeneticMaterialKind.Gamete,ploidy,chromosomes,genes)
            {
                CopyIndices=copyIndices??new ReadOnlyDictionary<string,IReadOnlyList<int>>(
                    new Dictionary<string,IReadOnlyList<int>>())
            },null)
            {
                Annotations=new GeneticAnnotations
                {
                    Permissions=unrestricted?new[]{GametePermissions.IgnoreSpeciesRestriction}:
                        Array.Empty<string>()
                }
            };

        internal static GeneticRecord BalancedGamete(string species,string growth,string? heat=null,
            bool unrestricted=false)
        {
            var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["Growth"]=new[]{growth},["Color"]=new[]{"R"},["Flavor"]=new[]{"F"}
            };
            if(heat!=null)genes["Heat"]=new[]{heat};
            return Gamete(species,1,new ReadOnlyDictionary<int,int>(new Dictionary<int,int>{[1]=1,[2]=1}),
                new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes),
                unrestricted:unrestricted);
        }

        internal static GeneticRecord DiploidGamete(string species,string growth)
        {
            var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)
            {
                ["Growth"]=new[]{growth,growth},["Color"]=new[]{"R","R"},["Flavor"]=new[]{"F","F"}
            };
            return Gamete(species,2,new ReadOnlyDictionary<int,int>(new Dictionary<int,int>{[1]=2,[2]=2}),
                new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes));
        }

        internal HostEngineeringPlan Plan(HostEngineeringRequest request,int money=10000)=>Env.GametePlan(request,View(),money);

        internal Held FindByItem(string itemId)=>slots.Values.Single(item=>item.ItemId==itemId);
        internal Held FindByMaterial(string materialId)=>slots.Values.Single(item=>item.MaterialId==materialId);
        internal Held FindBySlot(int slot)=>slots[slot];

        internal void Commit(HostEngineeringPlan plan)
        {
            Env.CommitCore(plan);
            Sync(plan);
        }

        internal Held Sync(HostEngineeringPlan plan)
        {
            Held? primary=null;
            foreach(var write in plan.PhysicalWrites)
            {
                int slot=write.SlotIndex;
                if(write.Kind==HostEngineeringPhysicalWriteKind.Remove)slots.Remove(slot);
                else if(write.Kind==HostEngineeringPhysicalWriteKind.CreateResult)
                {
                    var held=new Held(slot,write.AfterTrackedId!,write.AfterTemplate!.QualifiedItemId,write.AfterQuantity);
                    slots[slot]=held;
                    if(write.AfterTrackedId==plan.ResultId)primary=held;
                }
                else if(write.Kind==HostEngineeringPhysicalWriteKind.ReduceQuantity&&slots.TryGetValue(slot,out var old))
                    slots[slot]=old with {Quantity=write.AfterQuantity};
            }
            return primary??throw new InvalidOperationException("Primary output slot was not materialized.");
        }

        internal static IReadOnlyList<string> G(IReadOnlyDictionary<string,IReadOnlyList<string>> genes,string locus)=>
            genes.TryGetValue(locus,out var alleles)?alleles:Array.Empty<string>();
    }

    [Fact]
    public void GameteExtractionCreatesCompleteGameteAndChargesExistingExtractionFee()
    {
        var fixture=new Fixture();
        var source=fixture.Place("source",HostEngineeringTestEnv.Record(fixture.Env.Core,
            new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),HostEngineeringTestEnv.SeedItem,0);
        var before=fixture.Env.Raw();
        var request=fixture.Request("extract-1",HostEngineeringOperation.GameteExtraction,source,
            role:MaterialRoles.Seed);
        var plan=fixture.Plan(request);
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.Equal(before.Revision,fixture.Env.Raw().Revision);
        Assert.NotNull(plan.Gamete);
        Assert.Equal(200,plan.Fee!.FinalCost);
        Assert.Equal(HostGameteErrors.UnsupportedContainer,
            fixture.Plan(request with {RequestId="bad-container",
                Source=new HostEngineeringSlotRef("chest:Farm:1,1","0")}).ErrorCode);
        var output=Assert.Single(plan.Gamete!.Outputs);
        Assert.Equal("Gamete",output.Payload.Kind);
        Assert.Equal(1,output.Payload.Ploidy);
        var mapping=fixture.Env.Core.Bindings.Find("stardew",output.Payload.QualifiedItemId,MaterialRoles.Gamete);
        Assert.NotNull(mapping);
        Assert.Equal(HostEngineeringTestEnv.SpeciesId,mapping!.SpeciesId);
        fixture.Commit(plan);
        var state=fixture.Env.Current();
        Assert.Equal("core.consumed",state.Lifecycle.Find("source")!.State);
        var gamete=state.Lifecycle.Find(output.Payload.MaterialId)!;
        Assert.Equal(GeneticMaterialKind.Gamete,gamete.Record.Material.Kind);
        Assert.Single(gamete.Record.Material.Genes["Growth"]);
        Assert.Contains(gamete.Record.Material.Genes["Growth"][0],new[]{"A","a"});
        Assert.Single(gamete.Record.Material.Genes["Color"]);
        Assert.Contains(gamete.Record.Material.Genes["Color"][0],new[]{"R","r"});
        Assert.Single(gamete.Record.Material.Genes["Flavor"]);
        Assert.Contains(gamete.Record.Material.Genes["Flavor"][0],new[]{"F","f"});
        Assert.Equal(new Dictionary<int,int>{[1]=1,[2]=1},gamete.Record.Material.Chromosomes);
        Assert.Equal(state.Lifecycle.Find("source")!.Record.Lineage,gamete.Record.Lineage);
        Assert.Equal(1,fixture.Env.Raw().Revision-before.Revision);
    }

    [Fact]
    public void LevelFiveChromosomeDeletionAndDonorInsertionIntroduceAnAbsentHeatLocus()
    {
        var fixture=new Fixture();
        var target=fixture.Place("target",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"a"),
            HostEngineeringTestEnv.GameteItem,12);
        var donor=fixture.Place("donor",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesAlt,"A","T"),
            HostEngineeringTestEnv.GameteAltItem,11);
        var provider=fixture.Plan(fixture.Request("provider",HostEngineeringOperation.GameteUnrestriction,target));
        Assert.True(provider.Prepared,provider.ErrorCode);
        fixture.Commit(provider);
        var donorPlan=fixture.Plan(fixture.Request("authorize-donor",HostEngineeringOperation.GameteUnrestriction,donor));
        Assert.True(donorPlan.Prepared,donorPlan.ErrorCode);
        fixture.Commit(donorPlan);
        var donorHeld=fixture.FindByItem(HostEngineeringTestEnv.GameteAltItem);
        var targetHeld=fixture.FindByItem(HostEngineeringTestEnv.GameteItem);
        var delete=fixture.Plan(fixture.Request("delete-c1",HostEngineeringOperation.ChromosomeDeletion,targetHeld,
            chromosome:1,copy:0));
        Assert.True(delete.Prepared,delete.ErrorCode);
        fixture.Commit(delete);
        var deleted=fixture.FindByItem(HostEngineeringTestEnv.GameteItem);
        var deletedRecord=fixture.Env.Current().Lifecycle.Find(deleted.MaterialId)!.Record;
        Assert.Equal(0,deletedRecord.Material.Chromosomes[1]);
        Assert.Equal(1,deletedRecord.Material.Chromosomes[2]);
        Assert.False(deletedRecord.Material.Genes.ContainsKey("Growth"));
        Assert.False(deletedRecord.Material.Genes.ContainsKey("Heat"));
        Assert.Equal(new[]{"F"},Fixture.G(deletedRecord.Material.Genes,"Flavor"));
        var insert=fixture.Plan(fixture.Request("insert-c1",HostEngineeringOperation.ChromosomeInsertion,deleted,
            donor:donorHeld,chromosome:1,donorCopy:0));
        Assert.True(insert.Prepared,insert.ErrorCode);
        fixture.Commit(insert);
        var resultHeld=fixture.FindByItem(HostEngineeringTestEnv.GameteItem);
        var result=fixture.Env.Current().Lifecycle.Find(resultHeld.MaterialId)!.Record;
        Assert.Equal(HostEngineeringTestEnv.SpeciesId,result.Material.Identity.SpeciesId);
        Assert.Equal(1,result.Material.Ploidy);
        Assert.Equal(new Dictionary<int,int>{[1]=1,[2]=1},result.Material.Chromosomes);
        Assert.Equal(new[]{"A"},result.Material.Genes["Growth"]);
        Assert.Equal(new[]{"T"},result.Material.Genes["Heat"]);
        Assert.Equal(new[]{"R"},result.Material.Genes["Color"]);
        Assert.Equal(new[]{"F"},result.Material.Genes["Flavor"]);
        var unauthorized=fixture.Place("donor-unauthorized",
            Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesAlt,"A","T"),HostEngineeringTestEnv.GameteAltItem,10);
        Assert.Equal(HostGameteErrors.DonorPermission,fixture.Plan(fixture.Request("no-permission",
            HostEngineeringOperation.ChromosomeInsertion,deleted,donor:unauthorized,
            chromosome:1,donorCopy:0)).ErrorCode);
    }

    [Fact]
    public void LevelFiveFusionProducesViableSexualSeedFromTwoChosenGametes()
    {
        var fixture=new Fixture();
        var first=fixture.Place("first",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"A"),
            HostEngineeringTestEnv.GameteItem,0);
        var second=fixture.Place("second",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"a"),
            HostEngineeringTestEnv.GameteItem,1);
        var plan=fixture.Plan(fixture.Request("fuse",HostEngineeringOperation.GameteFusion,first,partner:second));
        Assert.True(plan.Prepared,plan.ErrorCode);
        Assert.Equal(HostGameteViabilityStatus.Viable,plan.Gamete!.Viability.Status);
        Assert.Equal(2,plan.Gamete.Viability.OffspringPloidy);
        Assert.True(plan.Gamete.Viability.Fertile);
        Assert.Equal(2,plan.Gamete.Consumptions.Sum(item=>item.Quantity));
        var output=Assert.Single(plan.Gamete.Outputs);
        Assert.Equal("Individual",output.Payload.Kind);
        Assert.Equal(HostEngineeringTestEnv.SeedItem,output.Payload.QualifiedItemId);
        fixture.Commit(plan);
        var state=fixture.Env.Current();
        Assert.Equal("core.consumed",state.Lifecycle.Find(first.MaterialId)!.State);
        Assert.Equal("core.consumed",state.Lifecycle.Find(second.MaterialId)!.State);
        var child=state.Lifecycle.Find(output.Payload.MaterialId)!;
        Assert.Equal(GeneticMaterialKind.Individual,child.Record.Material.Kind);
        Assert.Equal(2,child.Record.Material.Ploidy);
        Assert.Equal(new[]{"A","a"},child.Record.Material.Genes["Growth"]);
        Assert.Equal(new[]{"R","R"},child.Record.Material.Genes["Color"]);
        Assert.Equal(new[]{"F","F"},child.Record.Material.Genes["Flavor"]);
        Assert.Equal(new Dictionary<int,int>{[1]=2,[2]=2},child.Record.Material.Chromosomes);
        Assert.NotNull(child.Record.Lineage);
        Assert.True(state.Lineage.TryGet(child.Record.Lineage!.NodeId!,out var node));
        Assert.Equal(LineageOperation.Sexual,node!.Operation);
        Assert.Equal(new[]{first.MaterialId,second.MaterialId},child.Record.Annotations.Origin!.ParentRecordIds);
        Assert.Equal(1,state.Lifecycle.Find(output.Payload.MaterialId)!.Quantity);
    }

    [Fact]
    public void LevelEightSingleLocusExtractionDeletionAndReplacementStayOnGametes()
    {
        var fixture=new Fixture();
        var source=fixture.Place("source",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"a"),
            HostEngineeringTestEnv.GameteItem,0);
        var extraction=fixture.Plan(fixture.Request("locus-cut",HostEngineeringOperation.LocusExtraction,source,
            locus:"Growth",copy:0));
        Assert.True(extraction.Prepared,extraction.ErrorCode);
        Assert.Equal(600,extraction.Fee!.FinalCost);
        var fragmentPlan=Assert.Single(extraction.Gamete!.Outputs);
        fixture.Commit(extraction);
        var fragment=fixture.Env.Current().Lifecycle.Find(fragmentPlan.Payload.MaterialId)!;
        Assert.Equal(new[]{"a"},fragment.Record.Material.Genes["Growth"]);
        Assert.Single(fragment.Record.Material.Genes);
        Assert.Equal("core.active",fragment.State);
        Assert.Equal("core.consumed",fixture.Env.Current().Lifecycle.Find(source.MaterialId)!.State);

        var deletionSource=fixture.Place("delete-source",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"A"),
            HostEngineeringTestEnv.GameteItem,2);
        var deletion=fixture.Plan(fixture.Request("locus-delete",HostEngineeringOperation.LocusDeletion,
            deletionSource,locus:"Growth",copy:0));
        Assert.True(deletion.Prepared,deletion.ErrorCode);
        fixture.Commit(deletion);
        var deleted=fixture.Env.Current().Lifecycle.Find(deletion.Gamete!.Outputs[0].Payload.MaterialId)!;
        Assert.False(deleted.Record.Material.Genes.ContainsKey("Growth"));
        Assert.Equal(new[]{"R"},deleted.Record.Material.Genes["Color"]);
        Assert.Equal(new[]{"F"},deleted.Record.Material.Genes["Flavor"]);

        var target=fixture.Place("replace-target",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"a"),
            HostEngineeringTestEnv.GameteItem,3);
        var donor=fixture.Place("replace-donor",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"A",unrestricted:true),
            HostEngineeringTestEnv.GameteItem,4);
        var replace=fixture.Plan(fixture.Request("replace",HostEngineeringOperation.AlleleReplacement,target,
            locus:"Growth",copy:0,donorCopy:0,donor:donor));
        Assert.True(replace.Prepared,replace.ErrorCode);
        Assert.Equal(600,replace.Fee!.FinalCost);
        fixture.Commit(replace);
        var replaced=fixture.Env.Current().Lifecycle.Find(replace.Gamete!.Outputs[0].Payload.MaterialId)!;
        Assert.Equal(new[]{"A"},replaced.Record.Material.Genes["Growth"]);
        Assert.Equal("core.consumed",fixture.Env.Current().Lifecycle.Find(donor.MaterialId)!.State);
    }

    [Fact]
    public void LevelEightCanInsertAnAbsentLocusIntoBothGametesThenAggregateByFusion()
    {
        var fixture=new Fixture();
        var first=fixture.Place("first",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"a"),
            HostEngineeringTestEnv.GameteItem,2);
        var second=fixture.Place("second",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"A"),
            HostEngineeringTestEnv.GameteItem,3);
        var donorDominant=fixture.Place("donor-T",
            Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesAlt,"A","T",unrestricted:true),
            HostEngineeringTestEnv.GameteAltItem,4);
        var donorRecessive=fixture.Place("donor-t",
            Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesAlt,"A","t",unrestricted:true),
            HostEngineeringTestEnv.GameteAltItem,5);
        var insertFirst=fixture.Plan(fixture.Request("heat-first",HostEngineeringOperation.LocusInsertion,
            first,locus:"Heat",copy:0,donorCopy:0,donor:donorDominant));
        Assert.True(insertFirst.Prepared,insertFirst.ErrorCode);
        fixture.Commit(insertFirst);
        var firstHeat=fixture.FindByMaterial(insertFirst.Gamete!.Outputs[0].Payload.MaterialId);
        var insertSecond=fixture.Plan(fixture.Request("heat-second",HostEngineeringOperation.LocusInsertion,
            second,locus:"Heat",copy:0,donorCopy:0,donor:donorRecessive));
        Assert.True(insertSecond.Prepared,insertSecond.ErrorCode);
        fixture.Commit(insertSecond);
        var secondHeat=fixture.FindByMaterial(insertSecond.Gamete!.Outputs[0].Payload.MaterialId);
        Assert.Equal(new[]{"T"},fixture.Env.Current().Lifecycle.Find(firstHeat.MaterialId)!
            .Record.Material.Genes["Heat"]);
        Assert.Equal(new[]{"t"},fixture.Env.Current().Lifecycle.Find(secondHeat.MaterialId)!
            .Record.Material.Genes["Heat"]);
        Assert.False(fixture.Env.Current().Lifecycle.Find(firstHeat.MaterialId)!.Record.Material
            .CopyIndices.ContainsKey("Heat"));

        var fusion=fixture.Plan(fixture.Request("heat-fusion",HostEngineeringOperation.GameteFusion,
            firstHeat,partner:secondHeat));
        Assert.True(fusion.Prepared,fusion.ErrorCode);
        Assert.Equal(HostGameteViabilityStatus.Viable,fusion.Gamete!.Viability.Status);
        fixture.Commit(fusion);
        var child=fixture.Env.Current().Lifecycle.Find(fusion.Gamete.Outputs[0].Payload.MaterialId)!;
        Assert.Equal(new[]{"T","t"},child.Record.Material.Genes["Heat"]);
        Assert.Equal(new[]{"a","A"},child.Record.Material.Genes["Growth"]);
        Assert.Equal(2,child.Record.Material.Ploidy);
        Assert.True(fixture.Env.Core.Development.Evaluate(child.Record).Viable);
        Assert.True(new StardewGenetics.Core.Definitions.StructureAssessment(fixture.Env.Core.Definitions)
            .Evaluate(child.Record).Complete);
    }

    [Fact]
    public void GameteEngineeringRejectsDistinctFailureCategoriesWithoutChangingCoreState()
    {
        var fixture=new Fixture();
        var source=fixture.Place("source",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"a"),
            HostEngineeringTestEnv.GameteItem,0);
        var other=fixture.Place("other",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesAlt,"A"),
            HostEngineeringTestEnv.GameteAltItem,1);
        var noChangeDonor=fixture.Place("same-allele",
            Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"a",unrestricted:true),
            HostEngineeringTestEnv.GameteItem,2);
        var missingCopyDonor=fixture.Place("missing-locus",
            Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"A","T"),
            HostEngineeringTestEnv.GameteItem,3);
        var diploidA=fixture.Place("diploid-a",Fixture.DiploidGamete(HostEngineeringTestEnv.SpeciesId,"A"),
            HostEngineeringTestEnv.GameteItem,4);
        var diploidB=fixture.Place("diploid-b",Fixture.DiploidGamete(HostEngineeringTestEnv.SpeciesId,"a"),
            HostEngineeringTestEnv.GameteItem,5);
        var before=StardewGenetics.Core.Persistence.CoreSaveCodec.Encode(fixture.Env.Raw());
        Assert.Equal(HostGameteErrors.MaterialType,fixture.Plan(fixture.Request("wrong-type",
            HostEngineeringOperation.GameteExtraction,source,role:MaterialRoles.Seed)).ErrorCode);
        Assert.Equal(HostGameteErrors.UnknownLocus,fixture.Plan(fixture.Request("unknown-locus",
            HostEngineeringOperation.LocusDeletion,source,locus:"NotInSchema",copy:0)).ErrorCode);
        Assert.Equal(HostGameteErrors.IncompatibleChromosome,fixture.Plan(fixture.Request("bad-chromosome",
            HostEngineeringOperation.ChromosomeDeletion,source,chromosome:99,copy:0)).ErrorCode);
        Assert.Equal(HostGameteErrors.MissingCopy,fixture.Plan(fixture.Request("bad-copy",
            HostEngineeringOperation.ChromosomeDeletion,source,chromosome:1,copy:5)).ErrorCode);
        Assert.Equal(HostGameteErrors.DonorPermission,fixture.Plan(fixture.Request("no-donor-permission",
            HostEngineeringOperation.ChromosomeInsertion,source,donor:other,chromosome:1,donorCopy:0)).ErrorCode);
        Assert.Equal(HostGameteErrors.IncompatibleSpecies,fixture.Plan(fixture.Request("cross-species-fusion",
            HostEngineeringOperation.GameteFusion,source,partner:other)).ErrorCode);
        Assert.Equal(HostGameteErrors.NoChange,fixture.Plan(fixture.Request("same-allele",
            HostEngineeringOperation.AlleleReplacement,source,locus:"Growth",copy:0,donorCopy:0,
            donor:noChangeDonor)).ErrorCode);
        Assert.Equal(HostGameteErrors.MissingCopy,fixture.Plan(fixture.Request("missing-locus-copy",
            HostEngineeringOperation.GameteFusion,source,partner:missingCopyDonor)).ErrorCode);
        var tooPoly=fixture.Plan(fixture.Request("too-poly",HostEngineeringOperation.GameteFusion,
            diploidA,partner:diploidB));
        Assert.Equal(HostGameteErrors.OffspringPloidy,tooPoly.ErrorCode);
        Assert.Equal(HostGameteViabilityStatus.Nonviable,tooPoly.Gamete!.Viability.Status);
        Assert.Equal(4,tooPoly.Gamete.Viability.OffspringPloidy);
        Assert.Equal(before,StardewGenetics.Core.Persistence.CoreSaveCodec.Encode(fixture.Env.Raw()));
    }

    [Fact]
    public void EngineeringUnlockPolicyUsesTheNewOperationTierAndFailsClosedBeforeGenetics()
    {
        var fixture=new Fixture(registry=>{
            Assert.Equal(HostGameplayPolicyRegistrationStatus.Registered,registry.RegisterEngineeringUnlock(
                new HostEngineeringUnlockDefinition(HostEngineeringTestEnv.Owner+".unlock.basic",
                    new HostGameplayPolicyScope(HostGameplayOperationKind.Extraction),"Basic"),
                context=>context.Operation!=HostEngineeringOperation.GameteFusion));
        });
        var first=fixture.Place("first",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"A"),
            HostEngineeringTestEnv.GameteItem,0);
        var second=fixture.Place("second",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"a"),
            HostEngineeringTestEnv.GameteItem,1);
        long revision=fixture.Env.Raw().Revision;
        var plan=fixture.Plan(fixture.Request("locked",HostEngineeringOperation.GameteFusion,first,partner:second));
        Assert.False(plan.Prepared);
        Assert.False(plan.Unlocked);
        Assert.Equal(HostEngineeringErrors.Locked,plan.ErrorCode);
        Assert.Contains(HostEngineeringTestEnv.Owner+".unlock.basic",plan.FailedUnlocks);
        Assert.Equal(revision,fixture.Env.Raw().Revision);
        Assert.Equal("core.active",fixture.Env.Current().Lifecycle.Find(first.MaterialId)!.State);
    }

    [Fact]
    public void HostGameteIntentValidationAcceptsOnlyExactInventoryOnlyPlans()
    {
        var fixture=new Fixture();
        var source=fixture.Place("source",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"a"),
            HostEngineeringTestEnv.GameteItem,0);
        var plan=fixture.Plan(fixture.Request("valid-intent",HostEngineeringOperation.ChromosomeDeletion,
            source,chromosome:1,copy:0));
        Assert.True(plan.Prepared,plan.ErrorCode);
        var intent=new JointInventoryIntent(plan.Core!,plan.Inventory!);
        Assert.True(HostGameteIntentValidation.IsGameteEngineeringInventoryOnly(intent));
        Assert.True(HostJointRecoveryJournal.IsBatchInventoryOnly(intent));
        var tampered=new JointInventoryIntent(plan.Core!,plan.Inventory! with
        {
            Changes=plan.Inventory!.Changes.Select((change,index)=>index==0
                ?change with {After=change.After! with {Quantity=change.After.Quantity+1}}
                :change).ToArray()
        });
        Assert.False(HostGameteIntentValidation.IsGameteEngineeringInventoryOnly(tampered));
        Assert.False(HostJointRecoveryJournal.IsBatchInventoryOnly(tampered));
        Assert.False(HostGameteIntentValidation.IsGameteEngineeringInventoryOnly(null));
    }

    [Fact]
    public void OperationTaxonomyKeepsLegacyEntriesSeparateFromLv5AndLv8GameteEngineering()
    {
        Assert.True(HostEngineeringOperationTaxonomy.IsLegacy(HostEngineeringOperation.Extraction));
        Assert.True(HostEngineeringOperationTaxonomy.IsLegacy(HostEngineeringOperation.GeneEditing));
        Assert.True(HostEngineeringOperationTaxonomy.IsBasicGamete(HostEngineeringOperation.GameteExtraction));
        Assert.True(HostEngineeringOperationTaxonomy.IsBasicGamete(HostEngineeringOperation.GameteFusion));
        Assert.True(HostEngineeringOperationTaxonomy.IsAdvancedGamete(HostEngineeringOperation.LocusInsertion));
        Assert.False(HostEngineeringOperationTaxonomy.IsBasicGamete(HostEngineeringOperation.LocusInsertion));
        Assert.False(HostEngineeringOperationTaxonomy.IsGameteEngineering(HostEngineeringOperation.GeneEditing));
    }

    [Fact]
    public void LegacyEngineeringRequestFingerprintsRetainTheirPreGameteShape()
    {
        var request=new HostEngineeringRequest("legacy-fingerprint",HostEngineeringOperation.Extraction,3,
            new HostEngineeringSlotRef("player","0"),MaterialRoles.Harvest,"Growth",0,
            HostEngineeringTestEnv.CarrierId,BlankCarrier:new HostEngineeringSlotRef("player","1"),
            Output:new HostEngineeringSlotRef("player","2"),ExpectedGoldCost:200,ExpectedPlanToken:"token")
        {
            Donor=new HostEngineeringSlotRef("player","7"),Partner=new HostEngineeringSlotRef("player","8"),
            ChromosomeNumber=99,DonorCopyPosition=42
        };
        var legacyRequest=new
        {
            request.RequestId,request.Operation,request.ExpectedCoreRevision,
            Source=new{Container=request.Source!.Container,Slot=request.Source.Slot},request.Role,request.LocusId,
            request.CopyPosition,request.CarrierDefinitionId,Replacements=(object?)null,
            BlankCarrier=new{Container=request.BlankCarrier!.Container,Slot=request.BlankCarrier.Slot},
            Output=new{Container=request.Output!.Container,Slot=request.Output.Slot},request.Visibility,
            request.ExpectedGoldCost,request.ExpectedPlanToken
        };
        var legacyPlan=new
        {
            request.Operation,request.ExpectedCoreRevision,
            Source=new{Container=request.Source.Container,Slot=request.Source.Slot},request.Role,request.LocusId,
            request.CopyPosition,request.CarrierDefinitionId,Replacements=(object?)null,
            BlankCarrier=new{Container=request.BlankCarrier.Container,Slot=request.BlankCarrier.Slot},
            Output=new{Container=request.Output.Container,Slot=request.Output.Slot}
        };
        Assert.Equal(Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(legacyRequest))),
            HostEngineeringRequestFingerprint.Compute(request));
        Assert.Equal(Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(legacyPlan))),
            HostEngineeringRequestFingerprint.ComputePlanContent(request));
    }

    [Fact]
    public void PreviewRandomnessDependsOnSemanticInputsNotEphemeralRequestIds()
    {
        var extractionFixture=new Fixture();
        var seed=extractionFixture.Place("seed",HostEngineeringTestEnv.Record(extractionFixture.Env.Core,
            new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),HostEngineeringTestEnv.SeedItem,0);
        HostEngineeringPlan Extract(string requestId)=>extractionFixture.Plan(extractionFixture.Request(requestId,
            HostEngineeringOperation.GameteExtraction,seed,role:MaterialRoles.Seed));
        var firstExtraction=Extract("ephemeral-extract-a");
        var secondExtraction=Extract("ephemeral-extract-b");
        Assert.True(firstExtraction.Prepared,firstExtraction.ErrorCode);
        Assert.True(secondExtraction.Prepared,secondExtraction.ErrorCode);
        var firstGamete=firstExtraction.Gamete!.Outputs.Single().Draft;
        var secondGamete=secondExtraction.Gamete!.Outputs.Single().Draft;
        Assert.Equal(firstGamete.Material.Ploidy,secondGamete.Material.Ploidy);
        foreach(string locus in firstGamete.Material.Genes.Keys)
            Assert.Equal(firstGamete.Material.Genes[locus],secondGamete.Material.Genes[locus]);

        var fusionFixture=new Fixture();
        var first=fusionFixture.Place("first",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"A"),
            HostEngineeringTestEnv.GameteItem,0);
        var second=fusionFixture.Place("second",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"a"),
            HostEngineeringTestEnv.GameteItem,1);
        HostEngineeringPlan Fuse(string requestId)=>fusionFixture.Plan(fusionFixture.Request(requestId,
            HostEngineeringOperation.GameteFusion,first,partner:second));
        var fusedA=Fuse("ephemeral-fusion-a");
        var fusedB=Fuse("ephemeral-fusion-b");
        Assert.True(fusedA.Prepared,fusedA.ErrorCode);
        Assert.True(fusedB.Prepared,fusedB.ErrorCode);
        Assert.Equal(fusedA.Gamete!.Viability.Status,fusedB.Gamete!.Viability.Status);
        Assert.Equal(fusedA.Gamete.Outputs.Single().Draft.Material.Genes["Growth"],
            fusedB.Gamete.Outputs.Single().Draft.Material.Genes["Growth"]);
        Assert.Equal(fusedA.Gamete.Outputs.Single().Draft.Material.Ploidy,
            fusedB.Gamete.Outputs.Single().Draft.Material.Ploidy);
    }

    [Fact]
    public void DefaultTemplateCropUsesStableDedicatedGameteItemForExtractionEditingAndFusion()
    {
        var fixture=new Fixture(includeAutoCrop:true);
        string species=HostDefaultCropRegistration.SpeciesId(HostEngineeringTestEnv.Owner,"R1AutoSeed");
        string seedItem="(O)R1AutoSeed";
        string gameteItem=HostDefaultCropRegistration.GameteQualifiedItemId(HostEngineeringTestEnv.Owner,
            "R1AutoSeed");
        Assert.NotEqual(seedItem,gameteItem);
        Assert.NotEqual("(O)R1AutoHarvest",gameteItem);
        Assert.StartsWith("(O)"+HostDefaultCropRegistration.AutoGameteItemPrefix,gameteItem,
            StringComparison.Ordinal);
        Assert.Equal(gameteItem,HostDefaultCropRegistration.GameteQualifiedItemId(HostEngineeringTestEnv.Owner,
            "R1AutoSeed"));
        Assert.Null(fixture.Env.Core.Bindings.Find("stardew",seedItem,MaterialRoles.Gamete));
        var mapping=Assert.Single(fixture.Env.Core.Bindings.Export().Where(binding=>
            binding!=null&&binding.AdapterId=="stardew"&&binding.SpeciesId==species&&
            binding.Role==MaterialRoles.Gamete));
        Assert.Equal(gameteItem,mapping.ObjectId);
        Assert.Equal(mapping,new Fixture(includeAutoCrop:true).Env.Core.Bindings.Find("stardew",gameteItem,
            MaterialRoles.Gamete));
        var previewItems=HostDefaultCropRegistration.GameteItemsFor(new[]{new HostDefaultCropCandidate(
            "R1AutoSeed","R1AutoHarvest",true)},fixture.Env.Core.Bindings.Export().Where(binding=>
                binding.SpeciesId!=species),HostEngineeringTestEnv.Owner);
        Assert.Equal(gameteItem,Assert.Single(previewItems).QualifiedItemId);
        var seedA=fixture.Place("auto-seed-a",HostEngineeringTestEnv.Record(fixture.Env.Core,
            new[]{"A","a"},new[]{"R","r"},new[]{"F","f"},species),seedItem,0);
        var seedB=fixture.Place("auto-seed-b",HostEngineeringTestEnv.Record(fixture.Env.Core,
            new[]{"A","a"},new[]{"R","r"},new[]{"F","f"},species),seedItem,1);
        var extractA=fixture.Plan(fixture.Request("auto-extract-a",HostEngineeringOperation.GameteExtraction,
            seedA,role:MaterialRoles.Seed));
        Assert.True(extractA.Prepared,extractA.ErrorCode);
        var gametePlanA=Assert.Single(extractA.Gamete!.Outputs);
        Assert.Equal("Gamete",gametePlanA.Payload.Kind);
        Assert.Equal(gameteItem,gametePlanA.Payload.QualifiedItemId);
        Assert.Null(extractA.TraceId);
        fixture.Commit(extractA);
        var gameteA=fixture.FindBySlot(0);
        Assert.Equal(gametePlanA.Payload.MaterialId,gameteA.MaterialId);
        Assert.Equal(gameteItem,gameteA.ItemId);
        var extractB=fixture.Plan(fixture.Request("auto-extract-b",HostEngineeringOperation.GameteExtraction,
            seedB,role:MaterialRoles.Seed));
        Assert.True(extractB.Prepared,extractB.ErrorCode);
        fixture.Commit(extractB);
        var gameteB=fixture.FindBySlot(1);
        Assert.Equal(gameteItem,gameteB.ItemId);
        var donor=fixture.Place("auto-donor",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesAlt,"A","T"),
            HostEngineeringTestEnv.GameteAltItem,2);
        var authorize=fixture.Plan(fixture.Request("auto-authorize",
            HostEngineeringOperation.GameteUnrestriction,donor));
        Assert.True(authorize.Prepared,authorize.ErrorCode);
        fixture.Commit(authorize);
        var authorizedDonor=fixture.FindBySlot(2);
        var donorB=fixture.Place("auto-donor-b",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesAlt,"A","T"),
            HostEngineeringTestEnv.GameteAltItem,3);
        var authorizeB=fixture.Plan(fixture.Request("auto-authorize-b",
            HostEngineeringOperation.GameteUnrestriction,donorB));
        Assert.True(authorizeB.Prepared,authorizeB.ErrorCode);
        fixture.Commit(authorizeB);
        var authorizedDonorB=fixture.FindBySlot(3);
        var insertA=fixture.Plan(fixture.Request("auto-heat-a",HostEngineeringOperation.LocusInsertion,
            gameteA,locus:"Heat",copy:0,donorCopy:0,donor:authorizedDonor));
        Assert.True(insertA.Prepared,insertA.ErrorCode);
        fixture.Commit(insertA);
        gameteA=fixture.FindBySlot(0);
        var insertB=fixture.Plan(fixture.Request("auto-heat-b",HostEngineeringOperation.LocusInsertion,
            gameteB,locus:"Heat",copy:0,donorCopy:0,donor:authorizedDonorB));
        Assert.True(insertB.Prepared,insertB.ErrorCode);
        fixture.Commit(insertB);
        gameteB=fixture.FindBySlot(1);
        var fusion=fixture.Plan(fixture.Request("auto-fusion",HostEngineeringOperation.GameteFusion,
            gameteA,partner:gameteB));
        Assert.True(fusion.Prepared,fusion.ErrorCode);
        Assert.Equal(HostGameteViabilityStatus.Viable,fusion.Gamete!.Viability.Status);
        var childPlan=Assert.Single(fusion.Gamete.Outputs);
        Assert.Equal("Individual",childPlan.Payload.Kind);
        Assert.Equal(species,childPlan.Payload.SpeciesId);
        Assert.Equal(seedItem,childPlan.Payload.QualifiedItemId);
        fixture.Commit(fusion);
        var child=fixture.Env.Current().Lifecycle.Find(childPlan.Payload.MaterialId)!;
        Assert.Equal(GeneticMaterialKind.Individual,child.Record.Material.Kind);
        Assert.Equal(species,child.Record.Material.Identity.SpeciesId);
        Assert.Equal(new[]{"T","T"},child.Record.Material.Genes["Heat"]);
        Assert.True(fixture.Env.Core.Development.Evaluate(child.Record).Viable);
        Assert.True(new StructureAssessment(fixture.Env.Core.Definitions).Evaluate(child.Record).Complete);
        Assert.NotNull(child.Record.Lineage);
        Assert.True(fixture.Env.Current().Lineage.TryGet(child.Record.Lineage!.NodeId!,out var node));
        Assert.Equal(LineageOperation.Sexual,node!.Operation);
    }

    [Fact]
    public void UnpublishedSharedSeedGameteBindingIsRejectedWithoutAutomaticConversion()
    {
        var fixture=new Fixture(includeAutoCrop:true);
        string species=HostDefaultCropRegistration.SpeciesId(HostEngineeringTestEnv.Owner,"R1AutoSeed");
        string seedItem="(O)R1AutoSeed";
        string dedicated=HostDefaultCropRegistration.GameteQualifiedItemId(HostEngineeringTestEnv.Owner,
            "R1AutoSeed");
        var legacy=fixture.Place("old-shared-seed-gamete",
            Fixture.BalancedGamete(species,"A"),seedItem,0);
        var before=fixture.Env.Current().Lifecycle.Find(legacy.MaterialId)!;
        var plan=fixture.Plan(fixture.Request("old-shared-preview",HostEngineeringOperation.GameteUnrestriction,
            legacy));
        Assert.False(plan.Prepared);
        Assert.NotNull(plan.ErrorCode);
        var after=fixture.Env.Current().Lifecycle.Find(legacy.MaterialId)!;
        Assert.Equal(before.Record.MaterialId,after.Record.MaterialId);
        Assert.Equal(before.Record.Material.Genes["Growth"],after.Record.Material.Genes["Growth"]);
        Assert.Equal("core.active",after.State);
        Assert.Null(fixture.Env.Core.Bindings.Find("stardew",seedItem,MaterialRoles.Gamete));
        Assert.Equal(dedicated,fixture.Env.Core.Bindings.Find("stardew",dedicated,
            MaterialRoles.Gamete)!.ObjectId);
        Assert.Equal(legacy.MaterialId,before.Record.MaterialId);
    }

    [Fact]
    public void GameteInputsRejectWrongItemsKindsAndUnregisteredPermissions()
    {
        var fixture=new Fixture();
        var wrongItem=fixture.Place("wrong-item",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"A"),
            HostEngineeringTestEnv.SeedItem,0);
        Assert.Equal(HostGameteErrors.SourceChanged,fixture.Plan(fixture.Request("wrong-item",
            HostEngineeringOperation.GameteUnrestriction,wrongItem)).ErrorCode);
        var wrongSpecies=fixture.Place("wrong-species",Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"A"),
            HostEngineeringTestEnv.GameteAltItem,1);
        Assert.Equal(HostGameteErrors.SourceChanged,fixture.Plan(fixture.Request("wrong-species",
            HostEngineeringOperation.GameteUnrestriction,wrongSpecies)).ErrorCode);
        var ordinary=fixture.Place("ordinary",HostEngineeringTestEnv.Record(fixture.Env.Core,
            new[]{"A","a"},new[]{"R","r"},new[]{"F","f"}),HostEngineeringTestEnv.GameteItem,2);
        Assert.Equal(HostGameteErrors.MaterialType,fixture.Plan(fixture.Request("ordinary",
            HostEngineeringOperation.GameteUnrestriction,ordinary)).ErrorCode);
        var invalidPermission=Fixture.BalancedGamete(HostEngineeringTestEnv.SpeciesId,"A") with
        {
            Annotations=new GeneticAnnotations
            {
                Permissions=Array.AsReadOnly(new[]{"unregistered.test_permission"})
            }
        };
        var invalid=fixture.Place("invalid-permission",invalidPermission,HostEngineeringTestEnv.GameteItem,3);
        Assert.Equal(HostGameteErrors.InvalidState,fixture.Plan(fixture.Request("invalid-permission",
            HostEngineeringOperation.GameteUnrestriction,invalid)).ErrorCode);
        var before=fixture.Env.Raw();
        Assert.Empty(fixture.Env.Current().EngineeringTraces.ExportSnapshot().Traces);
        Assert.Equal(0,fixture.Env.Raw().Revision-before.Revision);
    }

    [Fact]
    public void NonBalancedGameteUsesEachChromosomeCopyCountForLegalAndIllegalOperations()
    {
        var fixture=new Fixture();
        var unbalanced=Fixture.Gamete(HostEngineeringTestEnv.SpeciesId,1,
            new ReadOnlyDictionary<int,int>(new Dictionary<int,int>{[1]=2,[2]=1}),
            new ReadOnlyDictionary<string,IReadOnlyList<string>>(new Dictionary<string,IReadOnlyList<string>>
            {
                ["Growth"]=new[]{"A","a"},["Color"]=new[]{"R"},["Flavor"]=new[]{"F"}
            }),
            new ReadOnlyDictionary<string,IReadOnlyList<int>>(new Dictionary<string,IReadOnlyList<int>>
            {
                ["Growth"]=new[]{0,1},["Color"]=new[]{0},["Flavor"]=new[]{0}
            }),unrestricted:true);
        var source=fixture.Place("nonbalanced-gamete",unbalanced,HostEngineeringTestEnv.GameteItem,0);
        var legal=fixture.Plan(fixture.Request("nonbalanced-legal-delete",HostEngineeringOperation.ChromosomeDeletion,
            source,chromosome:1,copy:1));
        Assert.True(legal.Prepared,legal.ErrorCode);
        Assert.False(fixture.Plan(fixture.Request("nonbalanced-invalid-cell",
            HostEngineeringOperation.ChromosomeDeletion,source,chromosome:2,copy:1)).Prepared);
        Assert.False(fixture.Plan(fixture.Request("nonbalanced-invalid-copy",
            HostEngineeringOperation.ChromosomeDeletion,source,chromosome:1,copy:2)).Prepared);
        Assert.False(fixture.Plan(fixture.Request("nonbalanced-missing-chromosome",
            HostEngineeringOperation.ChromosomeDeletion,source,chromosome:3,copy:0)).Prepared);
    }

    [Fact]
    public void GametePreviewGeneticsRespectEachVisibilityBoundary()
    {
        var fixture=new Fixture();
        var heterozygote=Fixture.Gamete(HostEngineeringTestEnv.SpeciesId,2,
            new ReadOnlyDictionary<int,int>(new Dictionary<int,int>{[1]=2,[2]=2}),
            new ReadOnlyDictionary<string,IReadOnlyList<string>>(new Dictionary<string,IReadOnlyList<string>>
            {
                ["Growth"]=new[]{"a","A"},["Color"]=new[]{"r","R"},["Flavor"]=new[]{"F","f"}
            }),
            new ReadOnlyDictionary<string,IReadOnlyList<int>>(new Dictionary<string,IReadOnlyList<int>>
            {
                ["Growth"]=new[]{0,1},["Color"]=new[]{0,1},["Flavor"]=new[]{0,1}
            }));
        var source=fixture.Place("source",heterozygote,
            HostEngineeringTestEnv.GameteItem,0);
        HostEngineeringPlan PlanFor(string requestId,HostEngineeringInfoVisibility visibility)=>
            fixture.Plan(fixture.Request(requestId,HostEngineeringOperation.GameteUnrestriction,source,
                visibility:visibility));
        var full=PlanFor("visibility-full",HostEngineeringInfoVisibility.Full);
        Assert.True(full.Prepared,full.ErrorCode);
        var fullPreview=Assert.Single(full.Gamete!.Outputs).Preview;
        Assert.NotNull(fullPreview.Chromosomes);
        Assert.NotNull(fullPreview.Genes);
        Assert.NotNull(fullPreview.CopyIndices);
        Assert.NotNull(fullPreview.Ploidy);
        Assert.Equal(new[]{"a","A"},fullPreview.Genes!["Growth"]);
        Assert.Equal(new[]{0,1},fullPreview.CopyIndices!["Growth"]);
        Assert.Null(full.TraceId);

        var noStructure=PlanFor("visibility-no-structure",HostEngineeringInfoVisibility.NoChromosomeStructure);
        Assert.True(noStructure.Prepared,noStructure.ErrorCode);
        var noStructurePreview=Assert.Single(noStructure.Gamete!.Outputs).Preview;
        Assert.Null(noStructurePreview.Chromosomes);
        Assert.NotNull(noStructurePreview.Genes);
        Assert.Null(noStructurePreview.CopyIndices);
        Assert.NotNull(noStructurePreview.Ploidy);
        Assert.Equal(new[]{"A","a"},noStructurePreview.Genes!["Growth"]);
        Assert.Equal(new[]{"R","r"},noStructurePreview.Genes["Color"]);

        var noAlleles=PlanFor("visibility-no-alleles",HostEngineeringInfoVisibility.NoAlleleDetails);
        Assert.True(noAlleles.Prepared,noAlleles.ErrorCode);
        var noAllelesPreview=Assert.Single(noAlleles.Gamete!.Outputs).Preview;
        Assert.Null(noAllelesPreview.Chromosomes);
        Assert.Null(noAllelesPreview.Genes);
        Assert.Null(noAllelesPreview.CopyIndices);
        Assert.NotNull(noAllelesPreview.Ploidy);

        var speciesOnly=PlanFor("visibility-species",HostEngineeringInfoVisibility.SpeciesOnly);
        Assert.True(speciesOnly.Prepared,speciesOnly.ErrorCode);
        var speciesPreview=Assert.Single(speciesOnly.Gamete!.Outputs).Preview;
        Assert.Null(speciesPreview.Chromosomes);
        Assert.Null(speciesPreview.Genes);
        Assert.Null(speciesPreview.CopyIndices);
        Assert.Null(speciesPreview.Ploidy);
    }
}
