using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>右键游标累积后、放入背包时一次结算的请求；携带已由原版收取的金币/库存事实与当前玩家槽位。</summary>
internal sealed record HostShopSeedGestureRequest
{
    internal string SaveId {get;init;}="";
    internal long AbsoluteDay {get;init;}
    internal GeneticTime Time {get;init;}=new("",0);
    internal string PlayerContainerId {get;init;}="";
    internal string ShopId {get;init;}="";
    internal string QualifiedItemId {get;init;}="";
    internal int Category {get;init;}
    internal int ItemStackPerSet {get;init;}=1;
    internal int Sets {get;init;}=1;
    internal int MaxStackSize {get;init;}=999;
    internal int UnitPrice {get;init;}
    internal int TotalCost {get;init;}
    internal string LocationUniqueName {get;init;}="";
    internal int InventorySlotCount {get;init;}
    internal IReadOnlyList<HostShopSeedInventorySlot>? InventorySlots {get;init;}
}

/// <summary>一次商店手势中同一基因型的数量分组。</summary>
internal sealed record HostShopSeedMutationGroup(GeneticRecord Record,int Quantity);

/// <summary>已分配物理槽位或带入掉落地址的商店始祖分组。</summary>
internal sealed record HostShopSeedGestureGroup(
    int GroupIndex,
    GeneticRecord Record,
    int Quantity,
    string MaterialId,
    string PhysicalFingerprint,
    InventoryAddress Address,
    bool Dropped);

internal enum HostShopSeedGestureStatus { Prepared, Rejected }

/// <summary>商店右键手势结算计划；任一拒绝均发生在任何新的 Core/库存写入之前。</summary>
internal sealed class HostShopSeedGesturePlan
{
    internal HostShopSeedGestureStatus Status {get;init;}
    internal string? ErrorCode {get;init;}
    internal string? TransactionId {get;init;}
    internal string? TransactionFingerprint {get;init;}
    internal string? BatchKey {get;init;}
    internal string QualifiedItemId {get;init;}="";
    internal IReadOnlyList<HostShopSeedGestureGroup> Groups {get;init;}=Array.Empty<HostShopSeedGestureGroup>();
    internal GeneticInventorySnapshot? Baseline {get;init;}
    internal GeneticInventoryPlan? InventoryPlan {get;init;}
    internal PhysicalInventoryGuard? Guard {get;init;}
    internal PreparedTransaction? Prepared {get;init;}

    internal static HostShopSeedGesturePlan Rejected(string errorCode)=>
        new(){Status=HostShopSeedGestureStatus.Rejected,ErrorCode=errorCode};
}

/// <summary>商店右键手势每个分组的恢复证据；嵌入既有始祖登记事件，不新增日志字段/文件。</summary>
internal sealed record HostShopDeferredPurchaseEvidence(
    string TransactionId,
    string ShopId,
    string SpeciesId,
    string MaterialId,
    string QualifiedItemId,
    InventoryAddress Address,
    int Quantity,
    string PhysicalFingerprint,
    bool Dropped,
    int GroupIndex,
    int GroupCount,
    int TotalQuantity,
    int TotalSets,
    int ItemStackPerSet,
    int UnitPrice,
    int TotalCost,
    string BatchKey,
    string AlgorithmVersion);

/// <summary>既有始祖登记事件顶层字段加延迟商店手势证据。</summary>
internal sealed record HostShopDeferredFounderEnvelope(
    string SpeciesId,
    InventoryAddress Address,
    int Quantity,
    string PhysicalFingerprint,
    HostShopDeferredPurchaseEvidence? ShopDeferred);

/// <summary>右键手势的严格证据校验；允许同一手势产生多个基因型分组及地面掉落槽。</summary>
internal static class HostShopDeferredEvidenceCodec
{
    internal const string EventType="core.material.founder.registered";
    internal const string Property="ShopDeferred";

    internal static string SerializeEvent(HostShopDeferredPurchaseEvidence evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        return JsonSerializer.Serialize(new HostShopDeferredFounderEnvelope(evidence.SpeciesId,
            evidence.Address,evidence.Quantity,evidence.PhysicalFingerprint,evidence));
    }

    internal static bool MentionsShopDeferred(string? eventType,string? payload)
    {
        if(eventType!=EventType||payload==null)return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            return document.RootElement.ValueKind==JsonValueKind.Object&&
                document.RootElement.TryGetProperty(Property,out var deferred)&&
                deferred.ValueKind==JsonValueKind.Object;
        }
        catch(JsonException){return true;}
    }

    internal static bool MentionsShopDeferred(IReadOnlyList<GeneticEventDraft>? events)=>
        events!=null&&events.Any(evt=>evt!=null&&MentionsShopDeferred(evt.Type,evt.Payload));

    internal static bool TryReadFromIntent(JointInventoryIntent? intent,
        out IReadOnlyList<HostShopDeferredPurchaseEvidence>? evidence)
    {
        evidence=null;
        if(intent?.Core==null||intent.Inventory==null||intent.Core.Id!=intent.Inventory.TransactionId||
            intent.Core.Events is not {Count:>0} events||
            intent.Inventory.Changes is not {Count:>0} changes||events.Count!=changes.Count)
            return false;
        var parsed=new List<HostShopDeferredPurchaseEvidence>(events.Count);
        var addresses=new HashSet<InventoryAddress>();
        var materials=new HashSet<string>(StringComparer.Ordinal);
        string? shopId=null,speciesId=null,itemId=null,batchKey=null,algorithm=null,playerContainer=null;
        int? totalQuantity=null,totalSets=null,itemStackPerSet=null,unitPrice=null,totalCost=null,groupCount=null;
        long quantitySum=0;
        for(int i=0;i<events.Count;i++)
        {
            var evt=events[i];
            var change=changes[i];
            if(evt==null||change==null||change.Before!=null||change.After is not { } after||
                change.OutputQuality!=null||change.OutputFlowerColor!=null||
                !TryParseEvent(evt,out var item)||item==null||!string.Equals(evt.SubjectId,item.MaterialId,StringComparison.Ordinal)||
                item.TransactionId!=intent.Core.Id||item.GroupIndex!=i||
                change.Address!=item.Address||after.Address!=item.Address||after.MaterialId!=item.MaterialId||
                after.Quantity!=item.Quantity||!addresses.Add(item.Address)||!materials.Add(item.MaterialId)||
                string.IsNullOrWhiteSpace(item.ShopId)||string.IsNullOrWhiteSpace(item.SpeciesId)||
                string.IsNullOrWhiteSpace(item.QualifiedItemId)||string.IsNullOrWhiteSpace(item.PhysicalFingerprint)||
                string.IsNullOrWhiteSpace(item.BatchKey)||item.AlgorithmVersion!=HostShopSeedBatch.AlgorithmVersion||
                item.Quantity<=0||item.GroupCount<=0||item.TotalQuantity<=0||item.TotalSets<=0||
                item.ItemStackPerSet<=0||item.UnitPrice<0||item.TotalCost<0||
                string.IsNullOrEmpty(item.Address?.ContainerId)||string.IsNullOrEmpty(item.Address?.SlotId))
                return false;
            if(item.Dropped)
            {
                if(!HostGroundSlotAddress.TryParse(item.Address,out _,out var droppedMaterial)||
                    droppedMaterial!=item.MaterialId)return false;
            }
            else
            {
                if(!IsCanonicalPlayerSlot(item.Address!)||
                    playerContainer!=null&&playerContainer!=item.Address!.ContainerId)return false;
                playerContainer=item.Address!.ContainerId;
            }
            if(i==0)
            {
                shopId=item.ShopId;speciesId=item.SpeciesId;itemId=item.QualifiedItemId;
                batchKey=item.BatchKey;algorithm=item.AlgorithmVersion;groupCount=item.GroupCount;
                totalQuantity=item.TotalQuantity;totalSets=item.TotalSets;itemStackPerSet=item.ItemStackPerSet;
                unitPrice=item.UnitPrice;totalCost=item.TotalCost;
            }
            else if(item.ShopId!=shopId||item.SpeciesId!=speciesId||item.QualifiedItemId!=itemId||
                item.BatchKey!=batchKey||item.AlgorithmVersion!=algorithm||item.GroupCount!=groupCount||
                item.TotalQuantity!=totalQuantity||item.TotalSets!=totalSets||
                item.ItemStackPerSet!=itemStackPerSet||item.UnitPrice!=unitPrice||item.TotalCost!=totalCost)
                return false;
            quantitySum+=item.Quantity;
            if(quantitySum>int.MaxValue)return false;
            parsed.Add(item);
        }
        if(groupCount!=events.Count||quantitySum!=totalQuantity||
            (long)totalSets!.Value*itemStackPerSet!.Value!=totalQuantity||
            (long)unitPrice!.Value*totalSets.Value!=totalCost)
            return false;
        if(parsed.Select(item=>item.GroupIndex).Distinct().Count()!=parsed.Count)return false;
        evidence=Array.AsReadOnly(parsed.ToArray());
        return true;
    }

    internal static bool TryParseEvent(GeneticEventDraft? evt,
        out HostShopDeferredPurchaseEvidence? evidence)
    {
        evidence=null;
        if(evt==null||evt.Type!=EventType||string.IsNullOrWhiteSpace(evt.SubjectId)||
            string.IsNullOrWhiteSpace(evt.Payload))return false;
        try
        {
            using var document=JsonDocument.Parse(evt.Payload);
            if(document.RootElement.ValueKind!=JsonValueKind.Object||
                !document.RootElement.TryGetProperty(Property,out var deferred)||
                deferred.ValueKind!=JsonValueKind.Object)return false;
            var envelope=JsonSerializer.Deserialize<HostShopDeferredFounderEnvelope>(evt.Payload);
            var parsed=envelope?.ShopDeferred;
            if(envelope==null||parsed==null||envelope.SpeciesId!=parsed.SpeciesId||
                envelope.Address!=parsed.Address||envelope.Quantity!=parsed.Quantity||
                envelope.PhysicalFingerprint!=parsed.PhysicalFingerprint||parsed.MaterialId!=evt.SubjectId)
                return false;
            evidence=parsed;return true;
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(InvalidOperationException){return false;}
    }

    private static bool IsCanonicalPlayerSlot(InventoryAddress address)
    {
        if(address==null||address.AdapterId!=HostShopSeedBatch.InventoryAdapterId||
            string.IsNullOrEmpty(address.ContainerId)||
            !address.ContainerId.StartsWith("player:",StringComparison.Ordinal))return false;
        if(!long.TryParse(address.ContainerId["player:".Length..],NumberStyles.Integer,
            CultureInfo.InvariantCulture,out _))return false;
        return int.TryParse(address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int slot)&&
            slot>=0&&slot.ToString(CultureInfo.InvariantCulture)==address.SlotId;
    }
}

/// <summary>逐件商店变异的旧版规则语义：命中后从现行自然突变方向中选一条并排除 Stability。</summary>
internal static class HostShopSeedVariantRoller
{
    private sealed record Choice(GeneticRecord Record,double Weight);

    internal static IReadOnlyList<HostShopSeedMutationGroup> Roll(GeneticsCore core,
        GeneticRecord template,int quantity,double chance,Random random)
    {
        if(core==null||template==null||random==null||quantity<=0||
            !double.IsFinite(chance)||chance<0||chance>1)
            throw new ArgumentException("Invalid shop variant roll input.");
        var choices=BuildChoices(core,template);
        var counts=new int[choices.Count+1];
        for(int i=0;i<quantity;i++)
        {
            int selected=-1;
            if(choices.Count>0&&chance>0&&random.NextDouble()<chance)
            {
                double pick=random.NextDouble()*choices.Sum(option=>option.Weight);
                selected=choices.Count-1;
                for(int j=0;j<choices.Count;j++)
                {
                    pick-=choices[j].Weight;
                    if(pick<0){selected=j;break;}
                }
            }
            counts[selected+1]++;
        }
        var groups=new List<HostShopSeedMutationGroup>();
        if(counts[0]>0)groups.Add(new(template,counts[0]));
        for(int i=0;i<choices.Count;i++)
            if(counts[i+1]>0)groups.Add(new(choices[i].Record,counts[i+1]));
        return groups.AsReadOnly();
    }

    private static IReadOnlyList<Choice> BuildChoices(GeneticsCore core,GeneticRecord template)
    {
        var definitions=core.Mutations.Export().Where(rule=>
            rule.TriggerId=="stardew.maturity"&&rule.Chance>0&&rule.LocusId!="Stability"&&
            rule.Schema==template.Material.Identity.Schema&&
            (rule.SpeciesId==null||rule.SpeciesId==template.Material.Identity.SpeciesId))
            .ToArray();
        var choices=new List<Choice>();
        if(definitions.Length==0)return choices.AsReadOnly();
        foreach(var (locusId,copies) in template.Material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal))
        {
            var rules=definitions.Where(rule=>rule.LocusId==locusId).ToArray();
            if(rules.Length==0)continue;
            for(int index=0;index<copies.Count;index++)
            {
                string from=copies[index];
                foreach(var rule in rules)
                {
                    if(rule.From!=from||!GeneticConditions.Matches(template.Material,rule.Conditions))continue;
                    var variant=Mutate(template,locusId,index,rule.To);
                    if(core.Validation.Validate(variant).Count!=0||
                        !core.Development.Evaluate(variant).Viable)continue;
                    int existing=choices.FindIndex(option=>core.Equivalence.Equivalent(option.Record,variant));
                    if(existing>=0)
                        choices[existing]=choices[existing] with {Weight=choices[existing].Weight+rule.Chance};
                    else choices.Add(new(variant,rule.Chance));
                }
            }
        }
        return choices.AsReadOnly();
    }

    private static GeneticRecord Mutate(GeneticRecord template,string locusId,int index,string to)
    {
        var genes=template.Material.Genes.ToDictionary(pair=>pair.Key,
            pair=>(IReadOnlyList<string>)Array.AsReadOnly(pair.Value.ToArray()),StringComparer.Ordinal);
        var copies=genes[locusId].ToArray();
        copies[index]=to;
        genes[locusId]=Array.AsReadOnly(copies);
        return template with
        {
            Material=template.Material with
            {
                Genes=new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes)
            }
        };
    }

    internal static string GenotypeFingerprint(GeneticsCore core,GeneticRecord record)
    {
        if(core==null||record==null)throw new ArgumentNullException("Invalid genotype fingerprint input.");
        var material=record.Material;
        var genes=material.Genes.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>pair.Key+"="+string.Join(",",pair.Value));
        return HostStableIdentity.Fingerprint(new[]{
            "stardew.shop-genotype.v1",material.Identity.SpeciesId,material.Identity.Schema.Id,
            material.Identity.Schema.Version.ToString(CultureInfo.InvariantCulture),
            material.Kind.ToString(),material.Ploidy.ToString(CultureInfo.InvariantCulture),
            string.Join("|",genes)}.Concat(material.Chromosomes.OrderBy(pair=>pair.Key)
                .Select(pair=>pair.Key+"="+pair.Value.ToString(CultureInfo.InvariantCulture))).ToArray());
    }
}

/// <summary>右键手势放入背包时的零写入规划器；一次手势只生成一个候选事务，多分组共用证据。</summary>
internal static class HostShopSeedGesturePlanner
{
    internal static HostShopSeedGesturePlan Prepare(GeneticsCore core,ICoreTransactionStore store,
        GeneticInventorySnapshot baseline,IReadOnlyList<ObservedInventorySlot> observations,byte[] secret,
        HostShopSeedGestureRequest request,
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? resolveSource=null)
    {
        if(core==null||store==null||baseline==null||observations==null||secret==null||secret.Length<32||
            request==null)return HostShopSeedGesturePlan.Rejected("shop-invalid-request");
        if(!core.RulesFrozen||string.IsNullOrWhiteSpace(core.EffectiveRuleFingerprint))
            return HostShopSeedGesturePlan.Rejected("shop-host-unavailable");
        if(string.IsNullOrWhiteSpace(request.SaveId)||request.AbsoluteDay<0||
            string.IsNullOrWhiteSpace(request.PlayerContainerId)||request.Time==null||
            request.Time.ClockId!="stardew:"+request.SaveId||request.Time.Tick<0||
            string.IsNullOrWhiteSpace(request.ShopId)||string.IsNullOrWhiteSpace(request.QualifiedItemId)||
            string.IsNullOrWhiteSpace(request.LocationUniqueName))
            return HostShopSeedGesturePlan.Rejected("shop-invalid-request");
        if(request.Sets<=0||request.ItemStackPerSet<=0||request.MaxStackSize<=0)
            return HostShopSeedGesturePlan.Rejected("shop-quantity-invalid");
        long totalQuantity=(long)request.Sets*request.ItemStackPerSet;
        if(totalQuantity<=0||totalQuantity>request.MaxStackSize||totalQuantity>int.MaxValue)
            return HostShopSeedGesturePlan.Rejected("shop-quantity-overflow");
        long totalCost=(long)request.UnitPrice*request.Sets;
        if(request.UnitPrice<0||totalCost>int.MaxValue||totalCost!=request.TotalCost)
            return HostShopSeedGesturePlan.Rejected("shop-price-invalid");
        var seedMap=core.Bindings.Find("stardew",request.QualifiedItemId,MaterialRoles.Seed);
        var itemMap=core.Bindings.Find("stardew",request.QualifiedItemId,MaterialRoles.Item);
        string speciesId=seedMap?.SpeciesId??string.Empty;
        if(!HostFounderCandidateSelection.IsEligibleSeed(request.Category==-74,itemMap,seedMap,speciesId))
            return HostShopSeedGesturePlan.Rejected("shop-seed-mapping-invalid");
        if(!core.Definitions.TryGetSpecies(speciesId,out var species)||species==null)
            return HostShopSeedGesturePlan.Rejected("shop-species-unknown");
        if(request.InventorySlots==null||request.InventorySlotCount<=0||
            request.InventorySlots.Count!=request.InventorySlotCount)
            return HostShopSeedGesturePlan.Rejected("shop-inventory-plan-rejected");
        var snapshot=store.Read();
        if(snapshot==null||snapshot.SaveId!=request.SaveId)
            return HostShopSeedGesturePlan.Rejected("shop-save-unavailable");
        CoreSaveState? Restore(CoreSaveSnapshot value)=>
            core.TryRestoreSave(request.SaveId,value,out var restored)?restored:null;
        var current=Restore(snapshot);
        if(current==null)return HostShopSeedGesturePlan.Rejected("shop-save-unavailable");
        if(!GeneticInventoryValidation.Valid(baseline)||baseline.AdapterId!=HostShopSeedBatch.InventoryAdapterId)
            return HostShopSeedGesturePlan.Rejected("shop-inventory-plan-rejected");
        var sourceRequest=HostShopSeedBatch.BuildSourceRequest(speciesId,request.ShopId);
        HostFounderSourceResolution? resolution=null;
        Func<HostFounderSourceRequest,HostFounderSourceResolution>? cachedResolver=null;
        if(resolveSource!=null)
        {
            cachedResolver=source=>resolution??=resolveSource(source);
        }
        if(!HostFounderCandidateSelection.TryResolveInitializationPopulation(species,null,sourceRequest,
            cachedResolver,out string? population,out string? resolutionError))
            return HostShopSeedGesturePlan.Rejected(resolutionError??"founder-source-resolution-failed");
        double chance=resolution?.ShopVariantChance??0;
        if(!double.IsFinite(chance)||chance<0||chance>1)
            return HostShopSeedGesturePlan.Rejected("shop-variant-chance-invalid");
        string batchKey=HostShopSeedBatch.ComputeBatchKey(request.SaveId,request.AbsoluteDay,
            request.ShopId,speciesId);
        var selectionRandom=HostShopSeedBatch.CreateRandom(secret,request.SaveId,batchKey);
        var selected=core.InitialMaterials.Select(speciesId,selectionRandom,null,population);
        if(selected==null)return HostShopSeedGesturePlan.Rejected("shop-core-prepare-failed");
        var template=selected with {MaterialId=null,Lineage=null};
        string gestureKey=HostStableIdentity.Fingerprint("stardew.shop-gesture.v1",
            request.SaveId,batchKey,request.PlayerContainerId,totalQuantity.ToString(CultureInfo.InvariantCulture),
            snapshot.Revision.ToString(CultureInfo.InvariantCulture));
        string transactionId="host.shop-gesture-transaction."+gestureKey;
        if(store.Find(transactionId)!=null)
            return HostShopSeedGesturePlan.Rejected("shop-transaction-conflict");
        var variantRandom=HostShopSeedBatch.CreateVariantRandom(secret,request.SaveId,transactionId);
        var variants=HostShopSeedVariantRoller.Roll(core,template,(int)totalQuantity,chance,variantRandom);
        if(variants.Count==0||variants.Sum(group=>group.Quantity)!=totalQuantity)
            return HostShopSeedGesturePlan.Rejected("shop-core-prepare-failed");

        var slots=new HashSet<string>(StringComparer.Ordinal);
        var emptySlots=new List<HostShopSeedInventorySlot>();
        foreach(var slot in request.InventorySlots)
        {
            if(slot==null||slot.Address==null||slot.Address.AdapterId!=HostShopSeedBatch.InventoryAdapterId||
                slot.Address.ContainerId!=request.PlayerContainerId||
                !int.TryParse(slot.Address.SlotId,NumberStyles.None,CultureInfo.InvariantCulture,out int index)||
                index<0||index>=request.InventorySlotCount||
                slot.Address.SlotId!=index.ToString(CultureInfo.InvariantCulture)||!slots.Add(slot.Address.SlotId)||
                slot.MaximumStackSize<=0)return HostShopSeedGesturePlan.Rejected("shop-inventory-plan-rejected");
            if(slot.Empty)emptySlots.Add(slot);
        }
        if(slots.Count!=request.InventorySlotCount)
            return HostShopSeedGesturePlan.Rejected("shop-inventory-plan-rejected");
        var groups=new List<HostShopSeedGestureGroup>(variants.Count);
        var changes=new List<InventorySlotChange>(variants.Count);
        int nextEmpty=0;
        for(int groupIndex=0;groupIndex<variants.Count;groupIndex++)
        {
            var variant=variants[groupIndex];
            while(nextEmpty<emptySlots.Count&&emptySlots[nextEmpty].MaximumStackSize<variant.Quantity)nextEmpty++;
            bool dropped=nextEmpty>=emptySlots.Count;
            InventoryAddress seedAddress;
            InventoryAddress destination;
            if(dropped)
            {
                seedAddress=new(HostShopSeedBatch.InventoryAdapterId,
                    "shop-drop:"+request.PlayerContainerId,groupIndex.ToString(CultureInfo.InvariantCulture));
                destination=seedAddress;
            }
            else
            {
                destination=emptySlots[nextEmpty].Address;
                seedAddress=destination;
                nextEmpty++;
            }
            string physicalFingerprint=HostStableIdentity.Fingerprint("stardew.shop-group.v1",batchKey,
                groupIndex.ToString(CultureInfo.InvariantCulture),variant.Quantity.ToString(CultureInfo.InvariantCulture),
                HostShopSeedVariantRoller.GenotypeFingerprint(core,variant.Record));
            var initialization=HostFounderBootstrapPlanner.Plan(secret,request.SaveId,core.EffectiveRuleFingerprint!,
                seedAddress,speciesId,physicalFingerprint,variant.Quantity,population,sourceRequest,species,
                cachedResolver,current.Lifecycle.Find,current.Lifecycle.FindCarrier,store.Find);
            if(initialization.Status!=HostFounderPlanStatus.Prepared)
                return HostShopSeedGesturePlan.Rejected(initialization.ErrorCode??"shop-founder-plan-rejected");
            string materialId=initialization.MaterialId!;
            if(dropped)destination=HostGroundSlotAddress.Create(request.LocationUniqueName,materialId);
            groups.Add(new HostShopSeedGestureGroup(groupIndex,variant.Record,variant.Quantity,materialId,
                physicalFingerprint,destination,dropped));
            changes.Add(new InventorySlotChange(destination,null,
                new GeneticInventorySlot(destination,materialId,variant.Quantity)));
        }
        var inventoryPlan=new GeneticInventoryPlan(transactionId,baseline.AdapterId,baseline.Revision,
            changes.AsReadOnly());
        if(!GeneticInventoryValidation.TryProject(baseline,inventoryPlan,out _))
            return HostShopSeedGesturePlan.Rejected("shop-inventory-plan-rejected");
        var guard=PhysicalInventoryGuard.ForPlan(baseline,inventoryPlan,observations);
        if(guard==null)return HostShopSeedGesturePlan.Rejected("shop-inventory-plan-rejected");
        var evidence=new HostShopDeferredPurchaseEvidence[groups.Count];
        var events=new GeneticEventDraft[groups.Count];
        for(int i=0;i<groups.Count;i++)
        {
            var group=groups[i];
            evidence[i]=new HostShopDeferredPurchaseEvidence(transactionId,request.ShopId,speciesId,
                group.MaterialId,request.QualifiedItemId,group.Address,group.Quantity,group.PhysicalFingerprint,
                group.Dropped,group.GroupIndex,groups.Count,(int)totalQuantity,request.Sets,
                request.ItemStackPerSet,request.UnitPrice,request.TotalCost,batchKey,
                HostShopSeedBatch.AlgorithmVersion);
            events[i]=new GeneticEventDraft(HostShopDeferredEvidenceCodec.EventType,group.MaterialId,
                HostShopDeferredEvidenceCodec.SerializeEvent(evidence[i]));
        }
        string transactionFingerprint=HostStableIdentity.Fingerprint(new[]{
            "stardew.shop-gesture.v1",core.EffectiveRuleFingerprint!,request.SaveId,request.ShopId,
            request.QualifiedItemId,totalQuantity.ToString(CultureInfo.InvariantCulture),
            request.TotalCost.ToString(CultureInfo.InvariantCulture),transactionId
        }.Concat(groups.Select(group=>group.MaterialId+"|"+group.Address.ContainerId+"|"+
            group.Address.SlotId+"|"+group.Quantity.ToString(CultureInfo.InvariantCulture)+"|"+
            group.PhysicalFingerprint)).ToArray());
        var preparedResult=new CoreTransactions(store,Restore).Prepare(transactionId,transactionFingerprint,
            snapshot.Revision,state=>
            {
                try
                {
                    foreach(var group in groups)
                    {
                        string nodeId=HostStableIdentity.Derive(secret,"founder-node",group.MaterialId);
                        string familyId=HostStableIdentity.Derive(secret,"founder-family",group.MaterialId);
                        string eventId=HostStableIdentity.Derive(secret,"founder-event",group.MaterialId);
                        var founder=state.Lineage.Found(group.Record,nodeId,familyId);
                        var tracked=state.Lifecycle.Track(founder,group.MaterialId,group.Quantity,request.Time,
                            eventId,HistoryLevel.Basic);
                        if(tracked.MaterialId!=group.MaterialId||
                            state.Lifecycle.Find(group.MaterialId)?.Quantity!=group.Quantity||
                            state.Lifecycle.Find(group.MaterialId)?.State!="core.active")return false;
                    }
                    return true;
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
                catch(OverflowException){return false;}
            },out var prepared,events);
        if(preparedResult.Status!=TransactionStatus.Prepared||prepared==null)
            return HostShopSeedGesturePlan.Rejected(preparedResult.Status is TransactionStatus.Reused or
                TransactionStatus.Conflict?"shop-transaction-conflict":"shop-core-prepare-failed");
        var intent=new JointInventoryIntent(prepared,inventoryPlan);
        if(!HostShopDeferredEvidenceCodec.TryReadFromIntent(intent,out _))
            return HostShopSeedGesturePlan.Rejected("shop-evidence-invalid");
        if(!InventoryTransactionValidation.TryValidate(snapshot,prepared,baseline,inventoryPlan,Restore,out _))
            return HostShopSeedGesturePlan.Rejected("shop-joint-validation-rejected");
        return new HostShopSeedGesturePlan
        {
            Status=HostShopSeedGestureStatus.Prepared,TransactionId=transactionId,
            TransactionFingerprint=transactionFingerprint,BatchKey=batchKey,
            QualifiedItemId=request.QualifiedItemId,Groups=groups.AsReadOnly(),
            Baseline=baseline,InventoryPlan=inventoryPlan,Guard=guard,Prepared=prepared
        };
    }
}
