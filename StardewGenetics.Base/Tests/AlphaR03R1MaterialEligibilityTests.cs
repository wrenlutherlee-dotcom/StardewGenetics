using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class AlphaR03R1MaterialEligibilityTests
{
    private sealed class FakeGeneBankOperations : IGeneBankOperations
    {
        internal List<HostGeneBankRequest> Requests {get;}=new();
        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)
        {
            Requests.Add(request);
            return new HostGeneBankOperationResult(HostOperationStatus.Completed);
        }
    }

    private static string CoffeeSpecies()=>
        R03EligibilityEnv.SpeciesFor("(O)433","harvest")??throw new InvalidOperationException("Coffee mapping missing.");

    private static string ParsnipSpecies()=>B2TestSupport.SpeciesId("parsnip");

    private static R03EligibilityEnv CreateCoffeeEnv(int proofQuantity=3)
    {
        string coffee=CoffeeSpecies();
        string parsnip=ParsnipSpecies();
        string seedling=BaseOfficialContent.SeedlingQualifiedItemId("parsnip");
        var env=new R03EligibilityEnv((core,save)=>{
            R03EligibilityEnv.Track(save,core,coffee,"coffee-plant",1);
            R03EligibilityEnv.Track(save,core,coffee,"coffee-no-proof",1);
            R03EligibilityEnv.Track(save,core,parsnip,"parsnip-harvest",2);
            R03EligibilityEnv.Track(save,core,parsnip,"parsnip-seed",1);
            R03EligibilityEnv.Track(save,core,parsnip,"parsnip-seedling",1);
            R03EligibilityEnv.Track(save,core,parsnip,"parsnip-plant",1);
            R03EligibilityEnv.Track(save,core,parsnip,"parsnip-inactive",1);
            Assert.True(save.Lifecycle.ChangeState("parsnip-inactive","core.consumed",
                R03EligibilityEnv.Later,"consume-parsnip-inactive","test.consume"));
            _=seedling;
        });
        env.CommitHarvest("coffee-plant","coffee-proof","433","(O)433",proofQuantity);
        return env;
    }

    private static BreedingInventoryItem? BrewingItem(R03EligibilityEnv env,int slot,string name,string itemId,
        string? materialId,int quantity)
    {
        var nursery=materialId==null
            ?env.QueryUnbound(itemId,quantity,HostMaterialUse.BreedingNursery)
            :env.QueryItem(itemId,materialId,quantity,HostMaterialUse.BreedingNursery);
        var parent=materialId==null
            ?env.QueryUnbound(itemId,quantity,HostMaterialUse.BreedingParent)
            :env.QueryItem(itemId,materialId,quantity,HostMaterialUse.BreedingParent);
        var eligibility=MaterialEligibilityRules.EvaluateBreedingItem(nursery,parent);
        if(!eligibility.Relevant)return null;
        var lookup=nursery.Lookup.Status==HostMaterialLookupStatus.Available?nursery.Lookup:parent.Lookup;
        if(lookup.Status!=HostMaterialLookupStatus.Available)lookup=nursery.Lookup;
        bool resolved=lookup.Resolved&&lookup.Material!=null&&lookup.Material.State=="core.active"&&
            lookup.Material.Record.Material.Kind==GeneticMaterialKind.Individual;
        return new BreedingInventoryItem(slot,name,quantity,"detail",eligibility.CanNursery,
            eligibility.CanParent,eligibility.CanNursery||eligibility.CanParent?lookup.MaterialId:null,
            lookup.SpeciesId,resolved?lookup.Material:null,itemId,true,eligibility.NurseryReasonKey,
            eligibility.ParentReasonKey);
    }

    private static IReadOnlyList<GeneBankInventoryItem> GeneBankItems(R03EligibilityEnv env,
        params (int Slot,string Name,string ItemId,string? MaterialId,int Quantity)[] slots)
    {
        var text=B2TestSupport.EnglishText();
        var result=new List<GeneBankInventoryItem>();
        foreach(var slot in slots)
        {
            var queried=slot.MaterialId==null
                ?env.QueryUnbound(slot.ItemId,slot.Quantity,HostMaterialUse.GeneBankDeposit)
                :env.QueryItem(slot.ItemId,slot.MaterialId,slot.Quantity,HostMaterialUse.GeneBankDeposit);
            var eligibility=MaterialEligibilityRules.EvaluateGeneBankItem(queried);
            if(!eligibility.Relevant)continue;
            string? reason=string.IsNullOrWhiteSpace(eligibility.ReasonKey)
                ?null
                :text.SafeText(eligibility.ReasonKey!,eligibility.ReasonKey!);
            result.Add(new GeneBankInventoryItem(slot.Slot,slot.Name,slot.Quantity,0,"Normal",
                eligibility.CanDeposit,eligibility.CanDeposit?queried.Lookup.MaterialId:null,
                text.RoleName(queried.Lookup.Role),reason));
        }
        return result.AsReadOnly();
    }

    private static IReadOnlyList<EngineeringMaterialEntry> EngineeringEntries(R03EligibilityEnv env,
        params (int Slot,string Name,string ItemId,string? MaterialId,int Quantity)[] slots)
    {
        var text=B2TestSupport.EnglishText();
        var result=new List<EngineeringMaterialEntry>();
        foreach(var slot in slots)
        {
            var slotRef=new HostEngineeringSlotRef("player",slot.Slot.ToString(
                System.Globalization.CultureInfo.InvariantCulture));
            var extraction=slot.MaterialId==null
                ?env.QueryUnbound(slot.ItemId,slot.Quantity,HostMaterialUse.EngineeringExtraction)
                :env.QueryItem(slot.ItemId,slot.MaterialId,slot.Quantity,HostMaterialUse.EngineeringExtraction);
            var editing=slot.MaterialId==null
                ?env.QueryUnbound(slot.ItemId,slot.Quantity,HostMaterialUse.EngineeringGeneEditing)
                :env.QueryItem(slot.ItemId,slot.MaterialId,slot.Quantity,HostMaterialUse.EngineeringGeneEditing);
            var lookup=extraction.Lookup.Status==HostMaterialLookupStatus.Available
                ?extraction.Lookup:editing.Lookup;
            if(lookup.Status!=HostMaterialLookupStatus.Available)lookup=extraction.Lookup;
            bool relevant=extraction.Relevant||editing.Relevant||
                lookup.Status!=HostMaterialLookupStatus.Unbound;
            if(lookup.Resolved&&lookup.Material?.Record?.Material!=null&&
                lookup.Material.State is "core.active" or "core.stored")
            {
                result.Add(new EngineeringMaterialEntry
                {
                    Key=EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack,slotRef,
                        EngineeringMaterialKind.Material,slot.MaterialId),
                    Source=EngineeringMaterialSource.Backpack,
                    Slot=slotRef,
                    Kind=EngineeringMaterialKind.Material,
                    ItemId=slot.ItemId,
                    DisplayName=slot.Name,
                    Quantity=slot.Quantity,
                    MaterialId=slot.MaterialId,
                    Tracked=lookup.Material,
                    SpeciesId=lookup.SpeciesId,
                    Role=lookup.Role,
                    ExtractionEligibility=extraction,
                    EditEligibility=editing,
                    Relevant=relevant
                });
                continue;
            }
            result.Add(new EngineeringMaterialEntry
            {
                Key=EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack,slotRef,
                    EngineeringMaterialKind.Ordinary,slot.ItemId),
                Source=EngineeringMaterialSource.Backpack,
                Slot=slotRef,
                Kind=EngineeringMaterialKind.Ordinary,
                ItemId=slot.ItemId,
                DisplayName=slot.Name,
                Quantity=slot.Quantity,
                MaterialId=lookup.MaterialId,
                SpeciesId=lookup.SpeciesId,
                Role=lookup.Role,
                UnavailableReason=text.Text(MaterialEligibilityRules.EngineeringReasonKey(
                    extraction.ReasonCode??editing.ReasonCode)),
                Relevant=relevant
            });
        }
        return result.AsReadOnly();
    }

    [Fact]
    public void HostEligibilityQueryFixesCoffeeHarvestProofAndPreservesSeedRole()
    {
        var env=CreateCoffeeEnv(3);
        var proofNursery=env.QueryItem("(O)433","coffee-proof",3,HostMaterialUse.BreedingNursery);
        var proofParent=env.QueryItem("(O)433","coffee-proof",3,HostMaterialUse.BreedingParent);
        var proof=MaterialEligibilityRules.EvaluateBreedingItem(proofNursery,proofParent);
        Assert.True(proof.Relevant);
        Assert.True(proof.CanNursery);
        Assert.False(proof.CanParent);
        Assert.Null(proof.NurseryReasonKey);
        Assert.Equal("workbench.error.seedling_required",proof.ParentReasonKey);
        Assert.True(proofNursery.Eligible);
        Assert.Equal(MaterialRoles.Harvest,proofNursery.OperationRole);
        Assert.Contains(MaterialRoles.Seed,proofNursery.ProvenRoles);
        Assert.Contains(MaterialRoles.Harvest,proofNursery.ProvenRoles);
        Assert.Contains(MaterialRoles.Item,proofNursery.ProvenRoles);

        var noProofNursery=env.QueryItem("(O)433","coffee-no-proof",1,HostMaterialUse.BreedingNursery);
        var noProofParent=env.QueryItem("(O)433","coffee-no-proof",1,HostMaterialUse.BreedingParent);
        var noProof=MaterialEligibilityRules.EvaluateBreedingItem(noProofNursery,noProofParent);
        Assert.True(noProof.Relevant);
        Assert.False(noProof.CanNursery);
        Assert.Equal("workbench.error.harvest_role_unproven",noProof.NurseryReasonKey);
        Assert.Contains(MaterialRoles.Seed,noProofNursery.ProvenRoles);
        Assert.DoesNotContain(MaterialRoles.Harvest,noProofNursery.ProvenRoles);
        Assert.Equal("host.breeding.harvest_role_unproven",noProofNursery.ReasonCode);

        var depositProof=MaterialEligibilityRules.EvaluateGeneBankItem(
            env.QueryItem("(O)433","coffee-proof",3,HostMaterialUse.GeneBankDeposit));
        Assert.True(depositProof.CanDeposit);
        var depositNoProof=MaterialEligibilityRules.EvaluateGeneBankItem(
            env.QueryItem("(O)433","coffee-no-proof",1,HostMaterialUse.GeneBankDeposit));
        Assert.True(depositNoProof.CanDeposit);
        var depositPlant=MaterialEligibilityRules.EvaluateGeneBankItem(
            env.Evaluate(env.LookupPlant("472","parsnip-plant"),null,HostMaterialUse.GeneBankDeposit));
        Assert.True(depositPlant.Relevant);
        Assert.False(depositPlant.CanDeposit);
        Assert.Equal("bank.inventory.reason.plant-not-allowed",depositPlant.ReasonKey);

        var extraction=env.QueryItem("(O)433","coffee-proof",3,HostMaterialUse.EngineeringExtraction);
        var editing=env.QueryItem("(O)433","coffee-proof",3,HostMaterialUse.EngineeringGeneEditing);
        Assert.True(extraction.Eligible);
        Assert.True(editing.Eligible);
        Assert.Equal(MaterialRoles.Seed,extraction.OperationRole);
        Assert.Equal(MaterialRoles.Seed,editing.OperationRole);
        var text=B2TestSupport.EnglishText();
        var coffeeEntry=EngineeringEntries(env,(0,"Coffee Bean","(O)433","coffee-proof",3))
            .Single(entry=>entry.Kind==EngineeringMaterialKind.Material);
        Assert.True(EngineeringMaterialRules.Evaluate(coffeeEntry,EngineeringPickerRole.ExtractionDonor,
            env.Catalog,text).Available);
        Assert.True(EngineeringMaterialRules.Evaluate(coffeeEntry,EngineeringPickerRole.EditTarget,
            env.Catalog,text).Available);
        Assert.Equal(MaterialRoles.Seed,coffeeEntry.RoleFor(EngineeringPickerRole.ExtractionDonor));
        Assert.Equal(MaterialRoles.Seed,coffeeEntry.RoleFor(EngineeringPickerRole.EditTarget));

        var parsnipExtraction=env.QueryItem("(O)24","parsnip-harvest",2,HostMaterialUse.EngineeringExtraction);
        var parsnipEditing=env.QueryItem("(O)24","parsnip-harvest",2,HostMaterialUse.EngineeringGeneEditing);
        Assert.True(parsnipExtraction.Eligible);
        Assert.Equal(MaterialRoles.Harvest,parsnipExtraction.OperationRole);
        Assert.False(parsnipEditing.Eligible);
        Assert.Equal("host.engineering.harvest_not_editable",parsnipEditing.ReasonCode);
        var harvestEntry=EngineeringEntries(env,(1,"Parsnip","(O)24","parsnip-harvest",2))
            .Single(entry=>entry.Kind==EngineeringMaterialKind.Material);
        var harvested=EngineeringMaterialRules.Evaluate(harvestEntry,EngineeringPickerRole.EditTarget,
            env.Catalog,text);
        Assert.False(harvested.Available);
        Assert.Contains("not edited",harvested.Reason,StringComparison.OrdinalIgnoreCase);

        // Whole gene-bank deposit/withdraw keeps material identity/provenance and active eligibility.
        env.CommitState("coffee-proof","core.stored");
        var storedExtraction=env.QueryItem("(O)433","coffee-proof",3,HostMaterialUse.EngineeringExtraction);
        Assert.True(storedExtraction.Eligible);
        var storedDeposit=MaterialEligibilityRules.EvaluateGeneBankItem(
            env.QueryItem("(O)433","coffee-proof",3,HostMaterialUse.GeneBankDeposit));
        Assert.True(storedDeposit.Relevant);
        Assert.False(storedDeposit.CanDeposit);
        Assert.Equal("bank.inventory.reason.inactive",storedDeposit.ReasonKey);
        env.CommitState("coffee-proof","core.active");
        var withdrawn=MaterialEligibilityRules.EvaluateBreedingItem(
            env.QueryItem("(O)433","coffee-proof",3,HostMaterialUse.BreedingNursery),
            env.QueryItem("(O)433","coffee-proof",3,HostMaterialUse.BreedingParent));
        Assert.True(withdrawn.CanNursery);
    }

    [Fact]
    public void BreedingWorkbenchInventoryUsesHostQueryAndInvalidatesStaleSelectionOnStateChange()
    {
        var env=CreateCoffeeEnv(3);
        var text=B2TestSupport.EnglishText();
        var operations=new B4FakeBreedingOperations();
        var proof=BrewingItem(env,0,"Coffee Bean","(O)433","coffee-proof",3);
        var noProof=BrewingItem(env,1,"Coffee Seed","(O)433","coffee-no-proof",1);
        Assert.NotNull(proof);
        Assert.NotNull(noProof);
        Assert.Null(BrewingItem(env,2,"Stone","(O)390",null,5));
        var items=new[]{proof!,noProof!};
        var source=new BreedingViewSource(HostBreedingReadStatus.Available,null,env.Store.Read().Revision,0,1,
            true,false,null,Array.Empty<HostBreedingBatchView>(),items,
            new CodexSaveState{Difficulty=ResearchDifficulty.Normal},ResearchDifficulty.Normal,1,1);
        var vm=new BreedingWorkbenchViewModel(()=>source,env.Core.Query,env.Catalog,
            BaseBreedingConfig.Default(),text,operations,skillLevelProvider:()=>10);
        Assert.Equal(2,vm.Entries.Count);
        var proofEntry=vm.Entries.Single(entry=>entry.Item.SlotIndex==0);
        var noProofEntry=vm.Entries.Single(entry=>entry.Item.SlotIndex==1);
        Assert.True(proofEntry.CanSelectFirst);
        Assert.False(noProofEntry.CanSelectFirst);
        Assert.Contains("provenance",noProofEntry.StatusLabel,StringComparison.OrdinalIgnoreCase);
        vm.SelectFirst(proofEntry);
        vm.StartNursery();
        var request=Assert.Single(operations.Requests);
        Assert.Equal(HostBreedingAction.Nursery,request.Action);
        Assert.Equal(0,request.SourceSlot);
        Assert.Equal("coffee-proof",request.ExpectedMaterialId);
        Assert.Equal(3,request.ExpectedSourceQuantity);

        env.CommitState("coffee-proof","core.consumed");
        var consumed=BrewingItem(env,0,"Coffee Bean","(O)433","coffee-proof",3);
        Assert.NotNull(consumed);
        Assert.False(consumed!.CanNursery);
        Assert.Equal("workbench.inventory.reason.invalid-material",consumed.NurseryReasonKey);
        source=source with
        {
            CoreRevision=env.Store.Read().Revision,
            Inventory=new[]{consumed,noProof!}
        };
        vm.Refresh();
        var after=vm.Entries.Single(entry=>entry.Item.SlotIndex==0);
        Assert.False(after.CanSelectFirst);
        Assert.False(after.SelectedFirst);
        vm.StartNursery();
        Assert.True(vm.LastActionFailed);
        Assert.Single(operations.Requests);
    }

    [Fact]
    public void GeneBankViewUsesHostEligibilityAndRejectsStaleDepositAfterInventoryChange()
    {
        var env=CreateCoffeeEnv(3);
        var text=B2TestSupport.EnglishText();
        var inventory=GeneBankItems(env,
            (0,"Coffee Bean","(O)433","coffee-proof",3),
            (1,"Blank Genetic Carrier",BaseOfficialContent.BlankCarrierQualifiedItemId,null,1),
            (2,"Stone","(O)390",null,5));
        Assert.Equal(2,inventory.Count);
        var coffee=inventory.Single(item=>item.SlotIndex==0);
        var blank=inventory.Single(item=>item.SlotIndex==1);
        Assert.True(coffee.CanDeposit);
        Assert.False(blank.CanDeposit);
        Assert.Contains("Blank carriers",blank.ReasonLabel,StringComparison.OrdinalIgnoreCase);

        var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,env.Store.Read().Revision,0,
            Array.Empty<GeneBankRecordView>(),inventory,true,false,null);
        var operations=new FakeGeneBankOperations();
        var vm=new GeneBankViewModel(()=>source,operations,new GeneBankFavoritesState(),"player-1",null,text,
            ()=>Guid.NewGuid().ToString("N"));
        vm.DepositStack(vm.InventoryItems.Single(item=>item.SlotIndex==0));
        var deposit=Assert.Single(operations.Requests);
        Assert.Equal(HostGeneBankAction.DepositInventory,deposit.Action);
        Assert.Equal(0,deposit.SourceSlot);
        Assert.Equal(3,deposit.Quantity);
        Assert.Equal("coffee-proof",deposit.ExpectedMaterialId);

        var oldItem=vm.InventoryItems.Single(item=>item.SlotIndex==0);
        source=source with
        {
            CoreRevision=env.Store.Read().Revision+1,
            Inventory=new[]
            {
                new GeneBankInventoryItem(0,"Coffee Bean",2,0,"Normal",false,null,"Seed",
                    "Genetic material state or binding is invalid."),
                blank
            }
        };
        vm.DepositStack(oldItem);
        Assert.Single(operations.Requests);
        Assert.Contains("changed",vm.StatusMessage,StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void EngineeringWorkbenchUsesHostQueryRolesAndClearsStaleSelections()
    {
        var env=CreateCoffeeEnv(3);
        var text=B2TestSupport.EnglishText();
        var entries=EngineeringEntries(env,
            (0,"Coffee Bean","(O)433","coffee-proof",3),
            (1,"Parsnip","(O)24","parsnip-harvest",2),
            (2,"Stone","(O)390",null,5));
        Assert.DoesNotContain(entries,entry=>entry.ItemId=="(O)390"&&entry.Relevant);
        var source=new EngineeringViewSource(EngineeringWorkbenchAccess.Available,null,null,true,true,true,false,
            1,0,10000,1,1,ResearchDifficulty.Normal,10,true,false,entries);
        var operations=new B64FakeOperations();
        var vm=new EngineeringWorkbenchViewModel(()=>source,env.Core.Query,env.Catalog,
            BaseBreedingConfig.Default(),GeneticsSkillConfig.Default(),text,operations,_=>{ });
        Assert.Contains(vm.PickerEntries,row=>row.Entry.Kind==EngineeringMaterialKind.Material&&
            row.Entry.ItemId=="(O)433"&&row.Available);
        Assert.Contains(vm.PickerEntries,row=>row.Entry.ItemId=="(O)24"&&row.Available);
        Assert.DoesNotContain(vm.PickerEntries,row=>row.Entry.ItemId=="(O)390");

        var coffeeRow=vm.PickerEntries.Single(row=>row.Entry.ItemId=="(O)433");
        vm.SelectEntry(coffeeRow);
        Assert.True(vm.DonorSelected);
        var address=vm.AddressRows.First(row=>row.CanSelect);
        vm.SelectLocusAddress(address);
        vm.Preview();
        var preview=Assert.Single(operations.PreviewRequests);
        Assert.Equal(MaterialRoles.Seed,preview.Role);
        Assert.True(vm.IsPreviewAvailable);

        vm.SelectTab(vm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        var editingRow=vm.PickerEntries.Single(row=>row.Entry.ItemId=="(O)433");
        Assert.True(editingRow.Available);
        vm.ToggleShowUnavailable();
        var harvestRow=vm.PickerEntries.Single(row=>row.Entry.ItemId=="(O)24");
        Assert.False(harvestRow.Available);
        Assert.Contains("not edited",harvestRow.StatusLabel,StringComparison.OrdinalIgnoreCase);

        vm.SelectTab(vm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Extraction));
        vm.SelectEntry(vm.PickerEntries.Single(row=>row.Entry.ItemId=="(O)433"));
        Assert.True(vm.DonorSelected);
        env.CommitState("coffee-proof","core.consumed");
        var updated=EngineeringEntries(env,
            (0,"Coffee Bean","(O)433","coffee-proof",3),
            (1,"Parsnip","(O)24","parsnip-harvest",2));
        source=source with {CoreRevision=2,Entries=updated};
        vm.Refresh();
        Assert.False(vm.DonorSelected);
    }

    [Fact]
    public void UnifiedEligibilityContractAndRuntimeWiringStayReadOnlyAndGeneric()
    {
        var properties=typeof(HostMaterialEligibility).GetProperties()
            .Select(property=>property.Name).OrderBy(name=>name,StringComparer.Ordinal).ToArray();
        Assert.Equal(new[]{"Eligible","Lookup","OperationRole","ProvenRoles","ReasonCode","Relevant","Status"},
            properties);
        Assert.DoesNotContain(typeof(HostMaterialEligibility).GetProperties(),
            property=>property.Name.Contains("Receipt",StringComparison.OrdinalIgnoreCase)||
                property.Name.Contains("History",StringComparison.OrdinalIgnoreCase)||
                property.Name.Contains("Transaction",StringComparison.OrdinalIgnoreCase));
        string root=B2TestSupport.RepoRoot();
        string baseDir=Path.Combine(root,"StardewGenetics.Base");
        foreach(string file in new[]{"BreedingRuntime.cs","GeneBankRuntime.cs","EngineeringRuntime.cs"})
        {
            string source=File.ReadAllText(Path.Combine(baseDir,file));
            Assert.Contains("IGeneticsHostMaterialEligibility",source,StringComparison.Ordinal);
            Assert.Contains("QueryMaterialEligibility",source,StringComparison.Ordinal);
            Assert.Contains("AttachMaterialEligibility",source,StringComparison.Ordinal);
            Assert.DoesNotContain("EvaluateBreedingItem(catalog",source,StringComparison.Ordinal);
            Assert.DoesNotContain("EvaluateGeneBankItem(catalog",source,StringComparison.Ordinal);
        }
        string engineeringRuntime=File.ReadAllText(Path.Combine(baseDir,"EngineeringRuntime.cs"));
        Assert.Contains("QueryGeneBankMaterialEligibility",engineeringRuntime,StringComparison.Ordinal);
        string baseEntry=File.ReadAllText(Path.Combine(baseDir,"ModEntry.cs"));
        Assert.Contains("GetApi<IGeneticsHostMaterialEligibility>",baseEntry,StringComparison.Ordinal);
        Assert.Contains("AttachMaterialEligibility(materialEligibilityApi)",baseEntry,StringComparison.Ordinal);
        string hostEntry=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host","ModEntry.cs"));
        Assert.Contains("materialEligibility:QueryMaterialEligibility",hostEntry,StringComparison.Ordinal);
        Assert.Contains("geneBankMaterialEligibility:QueryGeneBankMaterialEligibility",hostEntry,
            StringComparison.Ordinal);
        Assert.Contains("HostMaterialEligibilityLogic.Evaluate",hostEntry,StringComparison.Ordinal);
        Assert.Contains("TryEnsureGeneBankEligibilityState",hostEntry,StringComparison.Ordinal);
        Assert.DoesNotContain("(O)433",engineeringRuntime,StringComparison.Ordinal);
        Assert.DoesNotContain("(O)433",baseEntry,StringComparison.Ordinal);
        string hostLogic=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host",
            "HostMaterialEligibilityLogic.cs"));
        Assert.DoesNotContain("(O)433",hostLogic,StringComparison.Ordinal);
        Assert.DoesNotContain("coffee",hostLogic,StringComparison.OrdinalIgnoreCase);
        string hostInspection=File.ReadAllText(Path.Combine(root,"StardewGenetics.Host","ModEntry.cs"));
        Assert.Contains("state.Lifecycle.History",hostInspection,StringComparison.Ordinal);
        Assert.Contains("state.Lifecycle.FindBatchOrigin",hostInspection,StringComparison.Ordinal);
        Assert.Contains("save!.Store.Find",hostInspection,StringComparison.Ordinal);
    }

    [Fact]
    public void EligibilityQueryPreservesVisibilityBoundaryAndExposesNoReceiptOrLogDetails()
    {
        var env=CreateCoffeeEnv(3);
        var text=B2TestSupport.EnglishText();
        var results=new List<HostMaterialEligibility>();
        foreach(var difficulty in GeneticsVisibility.All)
        {
            var result=env.QueryItem("(O)433","coffee-proof",3,HostMaterialUse.BreedingNursery);
            results.Add(result);
            Assert.True(result.Eligible);
            Assert.Equal(MaterialRoles.Harvest,result.OperationRole);
            Assert.Contains(MaterialRoles.Harvest,result.ProvenRoles);
            foreach(var value in new[]{result.ReasonCode,result.OperationRole}.Concat(result.ProvenRoles))
            {
                Assert.DoesNotContain("core.harvest",value??string.Empty,StringComparison.Ordinal);
                Assert.DoesNotContain(":output",value??string.Empty,StringComparison.Ordinal);
                Assert.DoesNotContain("receipt",value??string.Empty,StringComparison.OrdinalIgnoreCase);
            }
            var presentation=CodexPresentation.BuildMaterial(result.Lookup,"Coffee Bean",env.Catalog,
                env.Core.Query,new CodexSaveState{Difficulty=difficulty},difficulty,text,"F8");
            Assert.True(presentation.Available);
            if(difficulty==ResearchDifficulty.Hardcore)
            {
                Assert.DoesNotContain("Genotype: Known",presentation.TooltipSuffix??string.Empty,
                    StringComparison.Ordinal);
                string detailText=string.Join("\n",presentation.Detail.Sections.SelectMany(section=>section.Rows)
                    .Select(row=>row.Label+": "+row.Value));
                Assert.Contains("Restricted by research difficulty",detailText,StringComparison.Ordinal);
            }
        }
        Assert.All(results,result=>Assert.Equal(results[0].ProvenRoles,result.ProvenRoles));
        Assert.Equal(results[0].Eligible,results[^1].Eligible);
    }
}
