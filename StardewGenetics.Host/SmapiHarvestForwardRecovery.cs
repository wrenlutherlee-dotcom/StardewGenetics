using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>验证完整收获实体结果后，将日志中的 Core 候选状态前向提交到当前会话。</summary>
internal static class SmapiHarvestForwardRecovery
{
    internal static bool TryCommit(Farmer player,string saveId,string savedCheckpoint,
        JointInventoryIntent intent,GeneticInventorySnapshot snapshot,
        GeneticsCore core,SpeciesBindings bindings,
        Func<string,TrackedMaterial?> current,ICoreTransactionStore receiptStore,
        HostJointRecoveryJournal journal,
        Func<InventoryAddress,GeneticInventorySnapshot,bool> addressExists,
        out HostSaveSession? recoveredSession)
    {
        recoveredSession=null;
        if(!Context.IsMainPlayer||player==null||!ReferenceEquals(player,Game1.player)||
            string.IsNullOrWhiteSpace(saveId)||string.IsNullOrWhiteSpace(savedCheckpoint)||
            intent?.Core==null||intent.Inventory==null||core==null||bindings==null||
            current==null||receiptStore==null||journal==null||addressExists==null||
            intent.Core.Id!=intent.Inventory.TransactionId||
            !journal.MatchesBeforeCheckpoint(savedCheckpoint)||
            journal.Read()?.Core.Id!=intent.Core.Id||
            intent.Core.Id.StartsWith("core.harvest.flower:",StringComparison.Ordinal)==false&&
            !intent.Core.Id.StartsWith("core.harvest:",StringComparison.Ordinal))
            return false;

        var evidence=journal.InspectCurrentIntentChanges(snapshot,
            address=>addressExists(address,snapshot));
        if(evidence==null||evidence.Count!=intent.Inventory.Changes.Count||
            evidence.Any(item=>item.State!=HostInventoryEvidence.After)||
            journal.InspectCurrentIntentInventory(snapshot,
                address=>addressExists(address,snapshot))!=HostInventoryEvidence.After)
            return false;

        var events=intent.Core.Events?.Where(item=>item!=null&&item.Type=="core.harvest").ToArray();
        if(intent.Core.Events==null||intent.Core.Events.Count!=1||events==null||events.Length!=1)return false;
        if(intent.Core.Fingerprint!=HarvestPreparation.ComputePayloadFingerprint(events[0].Payload))
            return false;
        string plantObjectId,harvestObjectId;
        long cycle;
        bool regrows,requiresFlowerColor;
        try
        {
            using var document=System.Text.Json.JsonDocument.Parse(events[0].Payload);
            var root=document.RootElement;
            if(root.GetProperty("adapterId").GetString()!=HostHarvestPlanPreparation.BindingAdapterId)
                return false;
            plantObjectId=root.GetProperty("plantObjectId").GetString()??string.Empty;
            harvestObjectId=root.GetProperty("harvestObjectId").GetString()??string.Empty;
            cycle=root.GetProperty("cycle").GetInt64();
            regrows=root.GetProperty("regrows").GetBoolean();
            requiresFlowerColor=root.GetProperty("requiresFlowerColor").GetBoolean();
        }
        catch{return false;}
        if(string.IsNullOrWhiteSpace(plantObjectId)||string.IsNullOrWhiteSpace(harvestObjectId))
            return false;
        HarvestCropMutationMarker? mutationMarker;
        bool markerMatches=regrows
            ?SmapiHarvestMarkerRecovery.TryInspectAppliedRegrowthMarker(saveId,intent,
                bindings,current,journal,out mutationMarker)
            :SmapiHarvestMarkerRecovery.TryInspectRemovedCropMarker(saveId,intent,
                bindings,current,journal,out mutationMarker);
        if(!markerMatches||mutationMarker==null||events[0].SubjectId!=mutationMarker.MaterialId||
            cycle!=mutationMarker.Cycle||
            intent.Core.Id!=HarvestPreparation.CreateTransactionId(mutationMarker.MaterialId,cycle,
                requiresFlowerColor))return false;

        GeneticInventoryPlan? payloadPlan;
        try
        {
            using var document=System.Text.Json.JsonDocument.Parse(events[0].Payload);
            payloadPlan=System.Text.Json.JsonSerializer.Deserialize<GeneticInventoryPlan>(
                document.RootElement.GetProperty("plan").GetRawText());
        }
        catch{return false;}
        if(payloadPlan==null||payloadPlan.TransactionId!=intent.Inventory.TransactionId||
            payloadPlan.AdapterId!=intent.Inventory.AdapterId||
            payloadPlan.ExpectedRevision!=intent.Inventory.ExpectedRevision||
            !payloadPlan.Changes.Select(change=>change with {OutputFlowerColor=null})
                .SequenceEqual(intent.Inventory.Changes.Select(change=>change with {OutputFlowerColor=null}))||
            payloadPlan.Changes.Any(change=>change.OutputFlowerColor!=null))return false;

        var source=current(mutationMarker!.MaterialId);
        if(source==null||source.State!="core.active"||source.Quantity!=1||
            source.Record.Material.Kind!=GeneticMaterialKind.Individual)return false;
        var plantMapping=bindings.Find("stardew",plantObjectId,MaterialRoles.Plant);
        var harvestMapping=bindings.Find("stardew",harvestObjectId,MaterialRoles.Harvest);
        var itemMapping=bindings.Find("stardew",harvestObjectId,MaterialRoles.Item);
        if(plantMapping==null||harvestMapping==null||itemMapping==null||
            plantMapping.SpeciesId!=source.Record.Material.Identity.SpeciesId||
            harvestMapping.SpeciesId!=plantMapping.SpeciesId||
            itemMapping.SpeciesId!=plantMapping.SpeciesId||
            plantMapping.CarrierDefinitionId!=null||
            harvestMapping.CarrierDefinitionId!=null||itemMapping.CarrierDefinitionId!=null)
            return false;

        string seedId=PollinationOffspringRegistration.MaterialId(mutationMarker!.MaterialId,cycle);
        string transferId=PollinationCycleIdentity.Create(mutationMarker.MaterialId,cycle);
        bool hasPollination=receiptStore.Find(transferId)!=null||receiptStore.Find(transferId+":fertilize")!=null;
        bool terminalWithoutTransfer=hasPollination&&
            PollinationOffspringReceipt.IsTerminalWithoutTransfer(receiptStore,mutationMarker.MaterialId,cycle);
        ReproductionOutcome? outcome=null;
        bool hasReceipt=hasPollination&&PollinationOffspringReceipt.TryRead(
            receiptStore,mutationMarker.MaterialId,cycle,out outcome);
        if(hasPollination&&!terminalWithoutTransfer&&!hasReceipt)return false;
        bool formed=hasReceipt&&outcome?.Status==ReproductionStatus.Formed&&outcome.Offspring!=null;

        var sourceChanges=intent.Inventory.Changes.Where(change=>
            change.Before!=null&&change.After==null&&
            change.Before.MaterialId==mutationMarker.MaterialId).ToArray();
        var outputChanges=intent.Inventory.Changes.Where(change=>
            change.After!=null).ToArray();
        int seedOutputs=outputChanges.Count(change=>change.After!.MaterialId==seedId);
        if(sourceChanges.Length!=(regrows?0:1)||outputChanges.Length<1||
            intent.Inventory.Changes.Count!=sourceChanges.Length+outputChanges.Length||
            seedOutputs!=(formed?1:0))return false;
        foreach(var change in outputChanges)
        {
            if(change.OutputQuality is not (0 or 1 or 2 or 4))return false;
            if(change.Before!=null)
            {
                if(change.Before.Address!=change.Address||
                    string.IsNullOrWhiteSpace(change.Before.MaterialId)||change.Before.Quantity<=0||
                    change.After!.Address!=change.Address||
                    change.Before.MaterialId==change.After.MaterialId||
                    change.After.Quantity!=change.Before.Quantity+1||
                    change.After.MaterialId==seedId||
                    (change.OutputFlowerColor!=null)!=requiresFlowerColor)return false;
            }
            else if(change.After!.MaterialId==seedId
                ?change.After.Quantity!=1||change.OutputQuality!=0||change.OutputFlowerColor!=null
                :(change.OutputFlowerColor!=null)!=requiresFlowerColor)return false;
        }

        if(!CoreSaveCodec.TryDecode(intent.Core.CandidateJson,out var next)||next==null||
            !core.TryRestoreSave(saveId,next,out var restoredCandidate)||restoredCandidate==null)
            return false;
        var candidateMother=restoredCandidate.Lifecycle.Find(mutationMarker.MaterialId);
        if(candidateMother==null||candidateMother.State!=(regrows?"core.active":"core.consumed")||
            candidateMother.Quantity!=1||
            candidateMother.Record.Material.Kind!=GeneticMaterialKind.Individual)return false;
        if(formed)
        {
            var candidateSeed=restoredCandidate.Lifecycle.Find(seedId);
            if(candidateSeed==null||candidateSeed.State!="core.active"||candidateSeed.Quantity!=1||
                candidateSeed.Record.Lineage==null||
                !HarvestPreparation.SameExactGeneticMaterial(candidateSeed.Record.Material,
                    outcome!.Offspring!.Material)||
                candidateMother.Record.Material.Identity.SpeciesId!=
                    candidateSeed.Record.Material.Identity.SpeciesId||
                candidateMother.Record.Material.Identity.Schema!=
                    candidateSeed.Record.Material.Identity.Schema)return false;
        }
        else if(restoredCandidate.Lifecycle.Find(seedId)!=null)return false;

        if(requiresFlowerColor)
        {
            var colors=new HarvestFlowerColorPlanning(
                new PhenotypeEffectPlanning(core.Phenotypes,core.Effects),
                value=>core.TryRestoreSave(saveId,value,out var restored)?restored:null);
            var ids=outputChanges.Where(change=>change.After!.MaterialId!=seedId)
                .Select(change=>change.After!.MaterialId).ToArray();
            if(ids.Length==0||!(ids.Length==1?colors.Validate(intent,ids[0]):colors.ValidateMany(intent,ids)))
                return false;
        }

        var verifiedSlots=new HashSet<int>();
        var verifiedAddresses=new HashSet<InventoryAddress>();
        foreach(var change in outputChanges)
        {
            if(change.After==null||change.OutputQuality is not (0 or 1 or 2 or 4)||
                !verifiedAddresses.Add(change.Address)||!addressExists(change.Address,snapshot))
                return false;
            Item? actual=null;
            if(change.Address.ContainerId=="player:"+player.UniqueMultiplayerID.ToString(
                System.Globalization.CultureInfo.InvariantCulture))
            {
                if(!int.TryParse(change.Address.SlotId,System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture,out int slot)||
                    slot<0||slot>=player.Items.Count||!verifiedSlots.Add(slot))return false;
                actual=player.Items[slot];
            }
            else if(HostInventoryAddressEvidence.TryStockSlot(change.Address,out var stockKind,
                out var stockOwner,out int stockSlot)&&stockKind=="junimo-hut")
            {
                var target=SmapiContainerDiscovery.FindJunimoHutTarget(stockOwner);
                if(target==null||!target.Available()||stockSlot<0||stockSlot>=target.Items.Count)
                    return false;
                actual=target.Items[stockSlot];
            }
            else return false;

            var expected=change.After;
            var observed=snapshot.Slots.SingleOrDefault(item=>item.Address==change.Address);
            var materialCandidateId=expected.MaterialId;
            bool offspring=materialCandidateId==seedId;
            string itemId=offspring?"(O)"+plantObjectId:harvestObjectId;
            if(offspring&&bindings.Find("stardew",itemId,MaterialRoles.Seed)?.SpeciesId!=plantMapping.SpeciesId)return false;
            if(observed!=expected||actual==null||
                actual.QualifiedItemId!=itemId||actual.Stack!=expected.Quantity||
                (actual is StardewValley.Object gameObject?gameObject.Quality:0)!=change.OutputQuality||
                !addressExists(change.Address,snapshot))return false;

            var candidateState=restoredCandidate;
            var material=candidateState.Lifecycle.Find(materialCandidateId);
            if(material==null||material.State!="core.active"||
                material.Quantity!=expected.Quantity||
                material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                material.Record.Material.Identity.SpeciesId!=source.Record.Material.Identity.SpeciesId)
                return false;
            if(change.Before!=null)
            {
                var consumedTarget=candidateState.Lifecycle.Find(change.Before.MaterialId);
                if(consumedTarget==null||consumedTarget.State!="core.consumed"||
                    consumedTarget.Record.MaterialId!=change.Before.MaterialId)return false;
            }

            var resolved=SmapiMaterialBinding.Resolve(actual,saveId,
                id=>candidateState!.Lifecycle.Find(id),
                source.Record.Material.Identity.SpeciesId,GeneticMaterialKind.Individual);
            if(resolved.Status!=MaterialBindingStatus.Resolved||
                resolved.Material?.Record.MaterialId!=materialCandidateId||
                resolved.Material.Quantity!=expected.Quantity)return false;

            var reconstructed=SmapiGeneticItemFactory.Create(itemId,saveId,
                expected,bindings,id=>candidateState!.Lifecycle.Find(id),
                change.OutputFlowerColor,change.OutputQuality.Value);
            if(reconstructed==null||
                SmapiItemFingerprint.Compute(reconstructed)!=SmapiItemFingerprint.Compute(actual))
                return false;
        }

        if(!GeneticInventoryValidation.MatchesLifecycle(snapshot,restoredCandidate.Lifecycle))
            return false;

        var session=HostSaveSession.Open(core,saveId,savedCheckpoint);
        try
        {
            var applyState=journal.GetApplyState(intent.Core.Id);
            if(applyState==InventoryApplyState.NotApplied)
            {
                journal.MarkApplying(intent.Core.Id);
                applyState=InventoryApplyState.Unknown;
            }
            if(applyState==InventoryApplyState.Unknown)
                journal.MarkApplied(intent.Core.Id);
            else if(applyState!=InventoryApplyState.Applied)
                return false;

            CoreSaveState? Restore(CoreSaveSnapshot value)
                =>core.TryRestoreSave(saveId,value,out var restored)?restored:null;
            var result=new CoreTransactions(session.Store,Restore).Commit(intent.Core);
            if(result.Status is not (TransactionStatus.Committed or TransactionStatus.Reused))
                return false;
            journal.Complete(intent.Core.Id);
            session.BlockForRecoveryCheckpoint();
            recoveredSession=session;
            return true;
        }
        catch
        {
            session.Dispose();
            return false;
        }
    }
}
