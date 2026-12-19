using System.Xml.Linq;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

public sealed class B65EngineeringConvergenceTests
{
    private static EngineeringMaterialEntry AddProjectedBackpackCarrier(B64Env env,string slot,string carrierId,
        string locus,string allele,int quantity=1,HostEngineeringInfoVisibility visibility=HostEngineeringInfoVisibility.Full,
        int copy=0)
    {
        int slotIndex=int.Parse(slot,System.Globalization.CultureInfo.InvariantCulture);
        string speciesId=BaseOfficialContent.SpeciesIdFor("parsnip");
        bool full=visibility==HostEngineeringInfoVisibility.Full;
        bool structure=full||visibility==HostEngineeringInfoVisibility.NoChromosomeStructure;
        bool alleleDetails=structure||visibility==HostEngineeringInfoVisibility.NoAlleleDetails;
        var projection=new HostEngineeringCarrierEntry(slotIndex,true,carrierId,quantity,
            BaseOfficialContent.LoadedCarrierQualifiedItemId,visibility,speciesId,
            alleleDetails?BaseOfficialContent.InheritanceCarrierId:null,
            alleleDetails?BaseOfficialContent.LoadedCarrierQualifiedItemId:null,
            structure?locus:null,full?copy:null,structure?allele:null,
            alleleDetails?"source-"+carrierId:null,alleleDetails?"trace-"+carrierId:null,
            alleleDetails?"game:b65":null,alleleDetails?1L:null);
        var slotRef=new HostEngineeringSlotRef("player",slot);
        var entry=new EngineeringMaterialEntry
        {
            Key=EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack,slotRef,
                EngineeringMaterialKind.LoadedCarrier,carrierId),
            Source=EngineeringMaterialSource.Backpack,
            Slot=slotRef,
            Kind=EngineeringMaterialKind.LoadedCarrier,
            ItemId=BaseOfficialContent.LoadedCarrierQualifiedItemId,
            DisplayName="Loaded Genetic Carrier",
            Quantity=quantity,
            CarrierMaterialId=carrierId,
            Carrier=EngineeringMaterialRules.CarrierInfoFromHost(projection),
            SpeciesId=projection.SpeciesId
        };
        env.Entries.Add(entry);
        return entry;
    }

    private static EngineeringCarrierMatchContext Context(GeneticRecord target)=>new(
        BaseOfficialContent.ParsnipSpeciesId,target.Material.Identity.Schema,"GrowthRate",0,"a",2);

    [Fact]
    public void ProjectedBackpackCarrierDrivesAutoMatchManualSelectionQuantityAndUnknownFallback()
    {
        // 唯一已确认背包载体自动匹配并进入 Host 请求，无需本地预览。
        var env=new B64Env();
        var targetRecord=env.Record("parsnip",("GrowthRate",new[]{"a","a"}));
        var target=env.AddMaterial("0","mat-target",targetRecord,"parsnip","seed","(O)472",1);
        var carrier=AddProjectedBackpackCarrier(env,"1","carrier-bp-1","GrowthRate","A");
        var harness=new B64Harness(env,difficulty:ResearchDifficulty.Casual);
        var vm=harness.Vm;
        vm.SelectTab(vm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        vm.SelectEntry(vm.PickerEntries.Single(row=>row.EntryKey==target.Key));
        var address=vm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&row.CopyPosition==0);
        vm.SelectLocusAddress(address);
        var draft=Assert.Single(vm.Modifications);
        Assert.True(draft.IsValid);
        Assert.True(draft.HasCarrier);
        Assert.Equal("A",draft.AfterLabel);
        Assert.Contains("Backpack",draft.CarrierLabel,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("auto",vm.StatusLabel,StringComparison.OrdinalIgnoreCase);
        Assert.Empty(harness.Operations.PreviewRequests);
        harness.Operations.PreviewHandler=request=>B64FakeOperations.EditPreview(request,
            new[]{new HostEngineeringChangePreview("GrowthRate",0,"a","A")},planToken:"backpack-token");
        vm.Preview();
        var request=Assert.Single(harness.Operations.PreviewRequests);
        Assert.Equal(new HostEngineeringSlotRef("player","1"),Assert.Single(request.Replacements!).Carrier);
        Assert.True(vm.IsPreviewAvailable);

        // 多候选不自动选择；手动选择任一合法背包载体后形成请求。
        var multi=new B64Env();
        var multiTargetRecord=multi.Record("parsnip",("GrowthRate",new[]{"a","a"}));
        var multiTarget=multi.AddMaterial("0","mat-target",multiTargetRecord,"parsnip","seed","(O)472",1);
        var first=AddProjectedBackpackCarrier(multi,"1","carrier-bp-a","GrowthRate","A");
        var second=AddProjectedBackpackCarrier(multi,"2","carrier-bp-b","GrowthRate","A");
        var multiHarness=new B64Harness(multi,difficulty:ResearchDifficulty.Casual);
        var multiVm=multiHarness.Vm;
        multiVm.SelectTab(multiVm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        multiVm.SelectEntry(multiVm.PickerEntries.Single(row=>row.EntryKey==multiTarget.Key));
        multiVm.SelectLocusAddress(multiVm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&row.CopyPosition==0));
        var multiDraft=Assert.Single(multiVm.Modifications);
        Assert.False(multiDraft.IsValid);
        Assert.False(multiDraft.HasCarrier);
        Assert.Contains("manual",multiVm.StatusLabel,StringComparison.OrdinalIgnoreCase);
        multiVm.SelectPickerRole(multiVm.PickerRoles.Single(option=>option.Role==EngineeringPickerRole.LegalCarrier));
        Assert.Equal(new[]{"1","2"},multiVm.PickerEntries.OrderBy(row=>row.Entry.Slot.Slot,StringComparer.Ordinal)
            .Select(row=>row.Entry.Slot.Slot).ToArray());
        Assert.All(multiVm.PickerEntries,row=>Assert.True(row.Available));
        multiVm.SelectEntry(multiVm.PickerEntries.Single(row=>row.EntryKey==second.Key));
        multiDraft=Assert.Single(multiVm.Modifications);
        Assert.True(multiDraft.IsValid);
        Assert.Equal("A",multiDraft.AfterLabel);
        multiHarness.Operations.PreviewHandler=req=>B64FakeOperations.EditPreview(req,
            new[]{new HostEngineeringChangePreview("GrowthRate",0,"a","A")},planToken:"multi-token");
        multiVm.Preview();
        Assert.Equal(new HostEngineeringSlotRef("player","2"),
            Assert.Single(Assert.Single(multiHarness.Operations.PreviewRequests).Replacements!).Carrier);
        _ = first;

        // 数量占用：同一载体批次供两个地址使用时按数量计数，不足拒绝，充足则共享引用。
        var single=new B64Env();
        var singleRecord=single.Record("parsnip",("GrowthRate",new[]{"a","a"}));
        var singleTarget=single.AddMaterial("0","mat-target",singleRecord,"parsnip","seed","(O)472",1);
        var singleCarrier=AddProjectedBackpackCarrier(single,"1","carrier-qty-1","GrowthRate","A",1);
        var limited=new B64Harness(single,difficulty:ResearchDifficulty.Casual);
        var limitedVm=limited.Vm;
        limitedVm.SelectTab(limitedVm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        limitedVm.SelectEntry(limitedVm.PickerEntries.Single(row=>row.EntryKey==singleTarget.Key));
        limitedVm.SelectLocusAddress(limitedVm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&row.CopyPosition==0));
        limitedVm.SelectLocusAddress(limitedVm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&row.CopyPosition==1));
        Assert.Equal(2,limitedVm.Modifications.Count);
        Assert.True(limitedVm.Modifications.Single(item=>item.CopyPosition==0).IsValid);
        var secondLimited=limitedVm.Modifications.Single(item=>item.CopyPosition==1);
        Assert.False(secondLimited.IsValid);
        limitedVm.SelectModification(secondLimited);
        limitedVm.SelectPickerRole(limitedVm.PickerRoles.Single(option=>option.Role==EngineeringPickerRole.LegalCarrier));
        limitedVm.SelectEntry(limitedVm.PickerEntries.Single(row=>row.EntryKey==singleCarrier.Key));
        Assert.Contains("quantity insufficient",limitedVm.LastErrorLabel,StringComparison.OrdinalIgnoreCase);

        var enough=new B64Env();
        var enoughRecord=enough.Record("parsnip",("GrowthRate",new[]{"a","a"}));
        var enoughTarget=enough.AddMaterial("0","mat-target",enoughRecord,"parsnip","seed","(O)472",1);
        var enoughCarrier=AddProjectedBackpackCarrier(enough,"1","carrier-qty-2","GrowthRate","A",2);
        var enoughHarness=new B64Harness(enough,difficulty:ResearchDifficulty.Casual);
        var enoughVm=enoughHarness.Vm;
        enoughVm.SelectTab(enoughVm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        enoughVm.SelectEntry(enoughVm.PickerEntries.Single(row=>row.EntryKey==enoughTarget.Key));
        enoughVm.SelectLocusAddress(enoughVm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&row.CopyPosition==0));
        enoughVm.SelectLocusAddress(enoughVm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&row.CopyPosition==1));
        Assert.Equal(2,enoughVm.Modifications.Count);
        Assert.All(enoughVm.Modifications,item=>Assert.True(item.IsValid,item.StatusLabel));
        Assert.All(enoughVm.Modifications,item=>Assert.Contains("Backpack",item.CarrierLabel,StringComparison.OrdinalIgnoreCase));
        enoughHarness.Operations.PreviewHandler=req=>B64FakeOperations.EditPreview(req,new[]{
            new HostEngineeringChangePreview("GrowthRate",0,"a","A"),
            new HostEngineeringChangePreview("GrowthRate",1,"a","A")
        },planToken:"qty2-token");
        enoughVm.Preview();
        var qtyRequest=Assert.Single(enoughHarness.Operations.PreviewRequests);
        Assert.Equal(2,qtyRequest.Replacements!.Count);
        Assert.All(qtyRequest.Replacements,replacement=>Assert.Equal(new HostEngineeringSlotRef("player","1"),replacement.Carrier));

        // 不可确认/旧 Host 回退保留未知候选：仅手动选择，由 Host 预览权威校验并拒绝伪造引用。
        var unknownEnv=new B64Env();
        var unknownRecord=unknownEnv.Record("parsnip",("GrowthRate",new[]{"a","a"}));
        var unknownTarget=unknownEnv.AddMaterial("0","mat-target",unknownRecord,"parsnip","seed","(O)472",1);
        var unknownSlot=new HostEngineeringSlotRef("player","1");
        var unknownEntry=new EngineeringMaterialEntry
        {
            Key=EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack,unknownSlot,
                EngineeringMaterialKind.LoadedCarrier,"unknown:1"),
            Source=EngineeringMaterialSource.Backpack,
            Slot=unknownSlot,
            Kind=EngineeringMaterialKind.LoadedCarrier,
            ItemId=BaseOfficialContent.LoadedCarrierQualifiedItemId,
            DisplayName="Loaded Genetic Carrier",
            Quantity=1,
            Carrier=null
        };
        unknownEnv.Entries.Add(unknownEntry);
        var unknownContext=Context(unknownRecord);
        var unknownEligibility=EngineeringMaterialRules.Evaluate(unknownEntry,EngineeringPickerRole.LegalCarrier,
            unknownEnv.Catalog,unknownEnv.Text,unknownContext);
        Assert.True(unknownEligibility.Available);
        Assert.True(unknownEligibility.Unverified);
        var unknownHarness=new B64Harness(unknownEnv,difficulty:ResearchDifficulty.Casual);
        var unknownVm=unknownHarness.Vm;
        unknownVm.SelectTab(unknownVm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        unknownVm.SelectEntry(unknownVm.PickerEntries.Single(row=>row.EntryKey==unknownTarget.Key));
        unknownVm.SelectLocusAddress(unknownVm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&row.CopyPosition==0));
        Assert.False(Assert.Single(unknownVm.Modifications).IsValid);
        Assert.Contains("manual",unknownVm.StatusLabel,StringComparison.OrdinalIgnoreCase);
        unknownVm.SelectPickerRole(unknownVm.PickerRoles.Single(option=>option.Role==EngineeringPickerRole.LegalCarrier));
        var unknownRow=Assert.Single(unknownVm.PickerEntries,row=>row.EntryKey==unknownEntry.Key);
        Assert.True(unknownRow.Unverified);
        unknownVm.SelectEntry(unknownRow);
        var unknownDraft=Assert.Single(unknownVm.Modifications);
        Assert.True(unknownDraft.IsValid);
        Assert.True(unknownDraft.IsUnverified);
        Assert.Equal("Unknown",unknownDraft.AfterLabel);
        unknownHarness.Operations.PreviewHandler=req=>new HostEngineeringPreviewResult(
            HostEngineeringPreviewStatus.Blocked,"host.engineering.carrier_changed",req.Operation);
        unknownVm.Preview();
        Assert.Equal(new HostEngineeringSlotRef("player","1"),
            Assert.Single(Assert.Single(unknownHarness.Operations.PreviewRequests).Replacements!).Carrier);
        Assert.False(unknownVm.IsPreviewAvailable);
        Assert.Contains("carrier",unknownVm.LastErrorLabel,StringComparison.OrdinalIgnoreCase);
        Assert.Empty(unknownHarness.Operations.ExecuteRequests);

        // Host 明确标记无法确认的载体不匹配且不可手动选择，不把伪造/陈旧引用呈现为合法。
        var invalidEntry=new EngineeringMaterialEntry
        {
            Key=EngineeringMaterialEntry.BuildKey(EngineeringMaterialSource.Backpack,new HostEngineeringSlotRef("player","2"),
                EngineeringMaterialKind.LoadedCarrier,"invalid:2"),
            Source=EngineeringMaterialSource.Backpack,
            Slot=new HostEngineeringSlotRef("player","2"),
            Kind=EngineeringMaterialKind.LoadedCarrier,
            ItemId=BaseOfficialContent.LoadedCarrierQualifiedItemId,
            DisplayName="Loaded Genetic Carrier",
            Quantity=1,
            UnavailableReason="Carrier binding is invalid or belongs to another save."
        };
        var invalid=EngineeringMaterialRules.Evaluate(invalidEntry,EngineeringPickerRole.LegalCarrier,
            unknownEnv.Catalog,unknownEnv.Text,unknownContext);
        Assert.False(invalid.Available);
        Assert.Contains("invalid",invalid.Reason,StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ProjectedCarrierVisibilityRestrictionSuppressesSearchMatchingAndPayloadHints()
    {
        var env=new B64Env();
        var targetRecord=env.Record("parsnip",("GrowthRate",new[]{"a","a"}));
        _=env.AddMaterial("0","mat-target",targetRecord,"parsnip","seed","(O)472",1);
        var hard=AddProjectedBackpackCarrier(env,"1","carrier-hard","GrowthRate","A",
            visibility:HostEngineeringInfoVisibility.NoAlleleDetails);
        var context=Context(targetRecord);
        var eligibility=EngineeringMaterialRules.Evaluate(hard,EngineeringPickerRole.LegalCarrier,
            env.Catalog,env.Text,context);
        Assert.False(eligibility.Available);
        Assert.Contains("restricted",eligibility.Reason,StringComparison.OrdinalIgnoreCase);
        Assert.True(hard.Carrier!.RestrictedByVisibility);
        Assert.False(hard.Carrier.PayloadKnown);
        Assert.Null(hard.Carrier.LocusId);
        Assert.Null(hard.Carrier.AlleleId);
        Assert.Null(hard.Carrier.SourceCopyPosition);
        var summary=EngineeringMaterialRules.BuildSummary(hard,env.Catalog,env.Text);
        Assert.Contains("restricted",summary,StringComparison.OrdinalIgnoreCase);
        string search=EngineeringMaterialRules.BuildSearchText(hard,env.Catalog,env.Text);
        Assert.DoesNotContain(env.Text.LocusName("GrowthRate"),search,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("A",search,StringComparison.Ordinal);
        var rows=EngineeringMaterialPickerLogic.BuildRows(new EngineeringMaterialPickerInput(
            env.Entries,EngineeringPickerRole.LegalCarrier,EngineeringSourceFilter.Backpack,null,true,
            env.Catalog,env.Text,ResearchDifficulty.Hard,context,null));
        var row=Assert.Single(rows,item=>item.EntryKey==hard.Key);
        Assert.False(row.Available);
        Assert.Contains("restricted",row.StatusLabel,StringComparison.OrdinalIgnoreCase);
        var filtered=EngineeringMaterialPickerLogic.BuildRows(new EngineeringMaterialPickerInput(
            env.Entries,EngineeringPickerRole.LegalCarrier,EngineeringSourceFilter.Backpack,
            env.Text.LocusName("GrowthRate"),false,env.Catalog,env.Text,ResearchDifficulty.Hard,context,null));
        Assert.DoesNotContain(filtered,item=>item.EntryKey==hard.Key);

        var speciesOnly=AddProjectedBackpackCarrier(env,"2","carrier-species","GrowthRate","A",
            visibility:HostEngineeringInfoVisibility.SpeciesOnly);
        Assert.True(speciesOnly.Carrier!.RestrictedByVisibility);
        Assert.Null(speciesOnly.Carrier.DefinitionId);
        Assert.Null(speciesOnly.Carrier.ResourceId);
        Assert.Null(speciesOnly.Carrier.SourceMaterialId);
        Assert.Null(speciesOnly.Carrier.TraceId);
        var speciesSearch=EngineeringMaterialRules.BuildSearchText(speciesOnly,env.Catalog,env.Text);
        Assert.DoesNotContain(BaseOfficialContent.InheritanceCarrierId,speciesSearch,StringComparison.Ordinal);
        Assert.DoesNotContain(env.Text.LocusName("GrowthRate"),speciesSearch,StringComparison.OrdinalIgnoreCase);

        var noStructure=AddProjectedBackpackCarrier(env,"3","carrier-normal","GrowthRate","A",
            visibility:HostEngineeringInfoVisibility.NoChromosomeStructure);
        Assert.False(noStructure.Carrier!.RestrictedByVisibility);
        Assert.True(noStructure.Carrier.PayloadKnown);
        Assert.Equal("GrowthRate",noStructure.Carrier.LocusId);
        Assert.Equal("A",noStructure.Carrier.AlleleId);
        Assert.Null(noStructure.Carrier.SourceCopyPosition);
        Assert.True(EngineeringMaterialRules.Evaluate(noStructure,EngineeringPickerRole.LegalCarrier,
            env.Catalog,env.Text,context).Available);

        // Base 对受限档位做防御性遮蔽：即使上游投影误带隐藏字段，也不会进入可见信息或搜索结果。
        var malformed=new HostEngineeringCarrierEntry(1,true,"carrier-malformed",1,
            BaseOfficialContent.LoadedCarrierQualifiedItemId,HostEngineeringInfoVisibility.SpeciesOnly,
            BaseOfficialContent.ParsnipSpeciesId,BaseOfficialContent.InheritanceCarrierId,
            BaseOfficialContent.LoadedCarrierQualifiedItemId,"GrowthRate",0,"A","source-x","trace-x","game:b65",1);
        var masked=EngineeringMaterialRules.CarrierInfoFromHost(malformed);
        Assert.True(masked.RestrictedByVisibility);
        Assert.False(masked.PayloadKnown);
        Assert.Null(masked.DefinitionId);
        Assert.Null(masked.ResourceId);
        Assert.Null(masked.LocusId);
        Assert.Null(masked.AlleleId);
        Assert.Null(masked.SourceCopyPosition);
        Assert.Null(masked.SourceMaterialId);
        Assert.Null(masked.TraceId);
        Assert.Null(masked.ExtractedAtClockId);
        Assert.Null(masked.ExtractedAtTick);
    }

    [Fact]
    public void PreviewRendersOnlyAuthoritativePhenotypeProjectionAndHandlesKnownUnknownRestricted()
    {
        var env=new B64Env();
        var targetRecord=env.Record("parsnip",("GrowthRate",new[]{"A","a"}));
        var target=env.AddMaterial("0","mat-target",targetRecord,"parsnip","seed","(O)472",1);
        var carrier=env.AddGeneBankCarrier("rec-growth","carrier-growth","parsnip","GrowthRate","a",1);
        var harness=new B64Harness(env,difficulty:ResearchDifficulty.Casual);
        var vm=harness.Vm;
        vm.SelectTab(vm.Tabs.Single(tab=>tab.Tab==EngineeringWorkbenchTab.Editing));
        vm.SelectEntry(vm.PickerEntries.Single(row=>row.EntryKey==target.Key));
        vm.SelectLocusAddress(vm.AddressRows.Single(row=>row.LocusId=="GrowthRate"&&row.CopyPosition==0));
        Assert.True(Assert.Single(vm.Modifications).IsValid);
        _ = carrier;

        // Host 权威预测即使不携带 Changes 也直接展示，证明 Base 不再依赖本地候选重建/本地表型计算。
        var known=new HostEngineeringPhenotypePrediction(HostEngineeringPhenotypePredictionStatus.Known,null,
            new[]
            {
                new HostEngineeringPhenotypeEffect("StardewGenetics.Host.effect.growth_speed",
                    new HostEngineeringPhenotypeValue(1.11,null,false),
                    new HostEngineeringPhenotypeValue(9.99,null,false),true)
            });
        harness.Operations.PreviewHandler=req=>B64FakeOperations.DefaultPreview(req,2000,1000,1m,3000,
            null,new HostEngineeringResultPreview("GeneticMaterial",BaseOfficialContent.ParsnipSpeciesId,2,
                null,null,null),
            new HostEngineeringSlotRef("player","0"),"known-token",known);
        vm.Preview();
        Assert.True(vm.IsPreviewAvailable);
        Assert.False(vm.HasPreviewChanges);
        var trait=Assert.Single(vm.PreviewTraits);
        Assert.Contains("9.99",trait.ValueLabel,StringComparison.Ordinal);
        Assert.True(trait.Changed);
        Assert.Contains("Deterministic",vm.PreviewTraitsNotice,StringComparison.OrdinalIgnoreCase);
        Assert.Contains("not guaranteed",vm.PreviewTraitsNotice,StringComparison.OrdinalIgnoreCase);

        var restricted=new HostEngineeringPhenotypePrediction(
            HostEngineeringPhenotypePredictionStatus.Restricted,"visibility_restricted");
        harness.Operations.PreviewHandler=req=>B64FakeOperations.DefaultPreview(req,2000,1000,1m,3000,
            null,new HostEngineeringResultPreview("GeneticMaterial",BaseOfficialContent.ParsnipSpeciesId,2),
            new HostEngineeringSlotRef("player","0"),"restricted-token",restricted);
        vm.Preview();
        Assert.True(vm.IsPreviewAvailable);
        Assert.Empty(vm.PreviewTraits);
        Assert.True(vm.ShowPreviewTraitsNotice);
        Assert.Contains("restricted",vm.PreviewTraitsNotice,StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("9.99",vm.PreviewTraitsNotice,StringComparison.Ordinal);

        harness.Operations.PreviewHandler=req=>B64FakeOperations.DefaultPreview(req,2000,1000,1m,3000,
            null,new HostEngineeringResultPreview("GeneticMaterial",BaseOfficialContent.ParsnipSpeciesId,2),
            new HostEngineeringSlotRef("player","0"),"unknown-token",null);
        vm.Preview();
        Assert.True(vm.IsPreviewAvailable);
        Assert.Empty(vm.PreviewTraits);
        Assert.Contains("unknown",vm.PreviewTraitsNotice,StringComparison.OrdinalIgnoreCase);

        // 刷新使旧预览及预测一起失效，不得保留旧表型结果。
        harness.Operations.PreviewHandler=req=>B64FakeOperations.DefaultPreview(req,2000,1000,1m,3000,
            null,new HostEngineeringResultPreview("GeneticMaterial",BaseOfficialContent.ParsnipSpeciesId,2),
            new HostEngineeringSlotRef("player","0"),"stale-token",known);
        vm.Preview();
        Assert.NotEmpty(vm.PreviewTraits);
        harness.SetSource(skillLevel:10,difficulty:ResearchDifficulty.Casual,coreRevision:harness.Source.CoreRevision+1);
        Assert.False(vm.HasPreview);
        Assert.Empty(vm.PreviewTraits);
        Assert.True(vm.ShowPreviewStaleNotice);
        vm.BeginExecute();
        vm.ConfirmExecute();
        Assert.Empty(harness.Operations.ExecuteRequests);
    }

    private static HostGeneBankCarrierEntry CarrierBankEntry(string recordId,int quantity,
        HostEngineeringInfoVisibility visibility=HostEngineeringInfoVisibility.Full)
    {
        bool full=visibility==HostEngineeringInfoVisibility.Full;
        bool structure=full||visibility==HostEngineeringInfoVisibility.NoChromosomeStructure;
        bool allele=structure||visibility==HostEngineeringInfoVisibility.NoAlleleDetails;
        return new HostGeneBankCarrierEntry(recordId,recordId,quantity,
            BaseOfficialContent.LoadedCarrierQualifiedItemId,false,visibility,BaseOfficialContent.ParsnipSpeciesId,
            allele?BaseOfficialContent.InheritanceCarrierId:null,
            allele?BaseOfficialContent.LoadedCarrierQualifiedItemId:null,
            structure?"GrowthRate":null,full?0:null,structure?"A":null,
            allele?"source-"+recordId:null,allele?"trace-"+recordId:null,
            allele?"game:b65":null,allele?1L:null);
    }

    private static HostGeneBankRecord CarrierBankRecord(string recordId,int quantity)=>new(
        recordId,recordId,quantity,BaseOfficialContent.LoadedCarrierQualifiedItemId,
        "Loaded Genetic Carrier",0,null,false,
        new HostMaterialEntityLookup(HostMaterialLookupStatus.UnsupportedEntity,recordId,
            BaseOfficialContent.ParsnipSpeciesId,BaseOfficialContent.LoadedCarrierQualifiedItemId,
            "carrier",HostMaterialEntityKind.Item)){IsCarrier=true};

    private sealed class RecordingGeneBankOperations : IGeneBankOperations
    {
        internal List<HostGeneBankRequest> Requests {get;}=new();
        internal Func<HostGeneBankRequest,HostGeneBankOperationResult> Handler {get;set;}=
            _=>new HostGeneBankOperationResult(HostOperationStatus.Completed);
        public HostGeneBankOperationResult Submit(HostGeneBankRequest request)
        {
            Requests.Add(request);
            return Handler(request);
        }
    }

    [Fact]
    public void GeneBankCarrierProjectionSupportsManualDepositWithdrawSplitMergeAndGuestSync()
    {
        var env=new B64Env();
        var records=new[]{CarrierBankRecord("rec-carrier-1",2),CarrierBankRecord("rec-carrier-2",3)};
        var entries=new[]{CarrierBankEntry("rec-carrier-1",2),CarrierBankEntry("rec-carrier-2",3)};
        var views=GeneBankPresentation.BuildRecords(records,env.Catalog,env.Core.Query,null,
            ResearchDifficulty.Casual,env.Text,entries);
        Assert.Equal(2,views.Count);
        var view=views[0];
        Assert.True(view.IsCarrier);
        Assert.Equal(env.Text.Text("bank.carrier.role"),view.RoleLabel);
        Assert.Equal(env.Text.Text("bank.carrier.knowledge"),view.KnowledgeLabel);
        Assert.Contains(env.Text.LocusName("GrowthRate"),view.CarrierSummary,StringComparison.Ordinal);
        Assert.Contains("A",view.CarrierSummary,StringComparison.Ordinal);
        Assert.NotEmpty(view.Detail.Sections);
        Assert.Contains(env.Text.LocusName("GrowthRate"),view.SearchText,StringComparison.Ordinal);
        Assert.Empty(view.VisibleTraits);

        var hiddenView=GeneBankPresentation.BuildRecords(new[]{CarrierBankRecord("rec-hidden",1)},
            env.Catalog,env.Core.Query,null,ResearchDifficulty.Hard,env.Text,
            new[]{CarrierBankEntry("rec-hidden",1,HostEngineeringInfoVisibility.NoAlleleDetails)})[0];
        Assert.True(hiddenView.IsCarrier);
        Assert.NotEqual(env.Text.Text("bank.carrier.restricted"),hiddenView.CarrierSummary);
        var hiddenRows=hiddenView.Detail.Sections.SelectMany(section=>section.Rows).ToArray();
        Assert.DoesNotContain(hiddenRows,row=>row.Label==env.Text.Text("bank.carrier.field.locus"));
        Assert.DoesNotContain(hiddenRows,row=>row.Label==env.Text.Text("bank.carrier.field.allele"));
        Assert.DoesNotContain(hiddenRows,row=>row.Label==env.Text.Text("bank.carrier.field.copy"));
        Assert.DoesNotContain(env.Text.LocusName("GrowthRate"),hiddenView.SearchText,StringComparison.Ordinal);
        Assert.DoesNotContain("GrowthRate",hiddenView.SearchText,StringComparison.Ordinal);
        // NoAlleleDetails 仍允许来源材料/溯源等可见字段；仅位点、等位基因与副本被隐藏。
        Assert.Contains("source-rec-hidden",hiddenView.CarrierSummary,StringComparison.Ordinal);
        var speciesView=GeneBankPresentation.BuildRecords(new[]{CarrierBankRecord("rec-species",1)},
            env.Catalog,env.Core.Query,null,ResearchDifficulty.Hardcore,env.Text,
            new[]{CarrierBankEntry("rec-species",1,HostEngineeringInfoVisibility.SpeciesOnly)})[0];
        Assert.Equal(env.Text.Text("bank.carrier.restricted"),speciesView.CarrierSummary);
        Assert.DoesNotContain(BaseOfficialContent.InheritanceCarrierId,speciesView.SearchText,StringComparison.Ordinal);
        Assert.DoesNotContain("source-rec-species",speciesView.SearchText,StringComparison.Ordinal);

        // 客机共享快照往返保留载体标记与可见摘要/详情，不新增协议版本。
        var message=GeneBankSharedSync.CreateMessage("session-b65",1,views,ResearchDifficulty.Casual,3);
        var guest=new GeneBankGuestSession();
        Assert.True(guest.Apply(message,ResearchDifficulty.Casual,3));
        var guestView=GeneBankSharedSync.ToView(guest.Records[0],"","Genetic Details","Help",env.Text);
        Assert.True(guestView.IsCarrier);
        Assert.Equal(view.CarrierSummary,guestView.CarrierSummary);
        Assert.Equal(view.Detail.Sections.Count,guestView.Detail.Sections.Count);

        // 现有种质库界面流程：载体背包投影可存入整叠/拆分 1 个，取出整叠/1 个/按数量并触发合并。
        var operations=new RecordingGeneBankOperations();
        var source=new GeneBankViewSource(HostGeneBankReadStatus.Available,null,10,20,
            views,new[]{new GeneBankInventoryItem(0,"Loaded Genetic Carrier",3,0,
                GeneBankPresentation.QualityLabel(0,env.Text),true,"carrier-bag","Loaded carrier")},
            true,false,null);
        int requestCounter=0;
        var vm=new GeneBankViewModel(()=>source,operations,new GeneBankFavoritesState(),"player-1",
            ()=>{},env.Text,()=>"b65-req-"+(++requestCounter));
        Assert.Equal(2,vm.Entries.Count);
        var deposit=Assert.Single(vm.InventoryItems);
        Assert.True(deposit.CanDeposit);
        vm.DepositOne(deposit);
        var depositOne=operations.Requests[^1];
        Assert.Equal(HostGeneBankAction.DepositInventory,depositOne.Action);
        Assert.Equal(0,depositOne.SourceSlot);
        Assert.Equal(1,depositOne.Quantity);
        Assert.Equal("carrier-bag",depositOne.ExpectedMaterialId);
        Assert.Equal(3,depositOne.ExpectedQuantity);
        vm.DepositStack(deposit);
        var depositStack=operations.Requests[^1];
        Assert.Equal(3,depositStack.Quantity);
        Assert.Equal("carrier-bag",depositStack.ExpectedMaterialId);

        vm.SelectRecord(vm.Entries.Single(item=>item.RecordId=="rec-carrier-1"));
        vm.WithdrawOneSelected();
        var withdrawOne=operations.Requests[^1];
        Assert.Equal(HostGeneBankAction.WithdrawToInventory,withdrawOne.Action);
        Assert.Equal("rec-carrier-1",withdrawOne.RecordId);
        Assert.Equal(1,withdrawOne.Quantity);
        Assert.Equal("rec-carrier-1",withdrawOne.ExpectedMaterialId);
        Assert.Equal(2,withdrawOne.ExpectedQuantity);
        Assert.True(withdrawOne.ManualOperation);
        vm.WithdrawQuantityText="2";
        vm.WithdrawQuantitySelected();
        var withdrawQuantity=operations.Requests[^1];
        Assert.Equal(2,withdrawQuantity.Quantity);

        operations.Handler=request=>{
            if(request.Action==HostGeneBankAction.MergeRecords)
            {
                var merged=GeneBankPresentation.BuildRecords(new[]{CarrierBankRecord("rec-carrier-merged",5)},
                    env.Catalog,env.Core.Query,null,ResearchDifficulty.Casual,env.Text,
                    new[]{CarrierBankEntry("rec-carrier-merged",5)});
                source=source with {CoreRevision=11,BankRevision=21,Records=merged};
            }
            return new HostGeneBankOperationResult(HostOperationStatus.Completed);
        };
        vm.Refresh();
        vm.MergeOneClick();
        var merge=Assert.Single(operations.Requests,request=>request.Action==HostGeneBankAction.MergeRecords);
        Assert.Equal("rec-carrier-1",merge.RecordId);
        Assert.Equal("rec-carrier-2",merge.TargetRecordId);
        Assert.Equal(2,merge.ExpectedQuantity);
        Assert.Equal(3,merge.ExpectedTargetQuantity);
        Assert.Equal(1,vm.LastMergeCompleted);
        Assert.Equal("rec-carrier-merged",Assert.Single(vm.Entries).RecordId);
        var carrierItem=vm.Entries.Single();
        Assert.True(carrierItem.View.IsCarrier);
        Assert.Contains("Loaded carrier",carrierItem.Summary,StringComparison.OrdinalIgnoreCase);
        Assert.Contains(env.Text.LocusName("GrowthRate"),carrierItem.CoverageLabel,StringComparison.Ordinal);
        Assert.Contains("A",carrierItem.CoverageLabel,StringComparison.Ordinal);
    }

    [Fact]
    public void BaseRuntimeUsesHostProjectionsWithoutReadingCarrierBindingsAndVersionSourcesAlign()
    {
        var baseDir=B2TestSupport.BaseDirectory();
        string engineering=File.ReadAllText(Path.Combine(baseDir,"EngineeringRuntime.cs"));
        Assert.Contains("QueryPlayerCarriers",engineering,StringComparison.Ordinal);
        Assert.Contains("HostEngineeringCarrierFilter",engineering,StringComparison.Ordinal);
        Assert.Contains("CarrierInfoFromHost",engineering,StringComparison.Ordinal);
        Assert.DoesNotContain("CarrierBindingKey",engineering,StringComparison.Ordinal);
        Assert.DoesNotContain("InheritanceCarrierBindingCodec",engineering,StringComparison.Ordinal);
        Assert.DoesNotContain("modData",engineering,StringComparison.Ordinal);
        Assert.DoesNotContain("CarrierBindingKey",File.ReadAllText(Path.Combine(baseDir,"Gameplay","EngineeringMaterialSelection.cs")),
            StringComparison.Ordinal);
        string bankRuntime=File.ReadAllText(Path.Combine(baseDir,"GeneBankRuntime.cs"));
        Assert.Contains("QueryPlayerCarriers",bankRuntime,StringComparison.Ordinal);
        Assert.Contains("QueryGeneBankCarriers",bankRuntime,StringComparison.Ordinal);
        Assert.Contains("HostEngineeringCarrierEntry",bankRuntime,StringComparison.Ordinal);
        Assert.DoesNotContain("modData",bankRuntime,StringComparison.Ordinal);
        string modEntry=File.ReadAllText(Path.Combine(baseDir,"ModEntry.cs"));
        Assert.Contains("AttachHost(api,geneBankApi,entityInspection,engineeringApi)",modEntry,StringComparison.Ordinal);
        // B6.5 清理冗余本地候选重建与表型重算路径。
        string viewModel=File.ReadAllText(Path.Combine(baseDir,"Gameplay","EngineeringWorkbenchViewModel.cs"));
        Assert.DoesNotContain("ApplyChangesForPreview",viewModel,StringComparison.Ordinal);
        Assert.DoesNotContain("EvaluatePhenotype",viewModel,StringComparison.Ordinal);
        string structure=File.ReadAllText(Path.Combine(baseDir,"Gameplay","EngineeringStructure.cs"));
        Assert.Contains("HostEngineeringPhenotypePrediction",structure,StringComparison.Ordinal);
        Assert.DoesNotContain("query.EvaluatePhenotype(candidate)",structure,StringComparison.Ordinal);

        // 版本来源统一为 0.3.0-alpha；不改第三方依赖/独立协议/历史版本。
        Assert.Equal("0.3.0-alpha",GeneticsApiVersion.Current);
        static string Property(string path,string name)=>
            XDocument.Load(path).Descendants("PropertyGroup").Elements(name).FirstOrDefault()?.Value??string.Empty;
        string root=B2TestSupport.RepoRoot();
        string packageVersion=Property(Path.Combine(root,"StardewGenetics.Host","StardewGenetics.Host.csproj"),"Version");
        Assert.False(string.IsNullOrWhiteSpace(packageVersion));
        foreach(var (project,manifest) in new[]{
            ("StardewGenetics.Host/StardewGenetics.Host.csproj","StardewGenetics.Host/manifest.json"),
            ("StardewGenetics.Base/StardewGenetics.Base.csproj","StardewGenetics.Base/manifest.json")
        })
        {
            Assert.Equal(packageVersion,Property(Path.Combine(root,project),"Version"));
            using var document=System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(root,manifest)));
            Assert.Equal(packageVersion,document.RootElement.GetProperty("Version").GetString());
        }
        Assert.Equal(packageVersion,Property(Path.Combine(root,"StardewGenetics.Core","StardewGenetics.Core.csproj"),"Version"));
    }
}
