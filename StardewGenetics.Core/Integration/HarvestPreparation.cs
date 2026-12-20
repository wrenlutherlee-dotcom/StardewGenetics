using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

/// <summary>一次收获中的独立实体产物堆叠，保留原版品质。</summary>
public sealed record HarvestOutputRequest(InventoryAddress Address,string MaterialId,
    int Quantity,int MaximumStackSize,int Quality)
{
    /// <summary>是否将本次产物合并到该地址已有的兼容遗传堆叠，而非写入空槽。</summary>
    public bool IntoExistingStack {get;init;}
    public string? PreviousMaterialId {get;init;}
    public int PreviousQuantity {get;init;}
    public string? MergedMaterialId {get;init;}
    public string? MixedFamilyId {get;init;}
}

/// <summary>收获体细胞遗传材料，不执行繁殖；宿主负责成熟与产量验证。</summary>
public sealed class HarvestPreparation
{
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly SpeciesBindings bindings;
    private readonly MaterialMergeService? merge;
    public HarvestPreparation(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore,
        SpeciesBindings bindings,MaterialMergeService? merge=null)
    {this.store=store;this.restore=restore;this.bindings=bindings;this.merge=merge;}

    /// <summary>Prepare a flower harvest; missing or ambiguous genetic color rejects the intent.</summary>
    public JointInventoryIntent? PrepareFlower(HarvestFlowerColorPlanning colors,
        string rulesRevision,long coreRevision,GeneticInventorySnapshot inventory,
        InventoryAddress plant,InventoryAddress output,string adapterId,string plantObjectId,
        string harvestObjectId,string outputId,long cycle,int quantity,int maximumStack,
        bool regrows,GeneticTime time,int quality=0,
        bool intoExistingStack=false,string? previousMaterialId=null,int previousQuantity=0,
        string? mergedMaterialId=null,string? mixedFamilyId=null)
    {
        if(colors==null)return null;
        var intent=Prepare(rulesRevision,coreRevision,inventory,plant,output,adapterId,
            plantObjectId,harvestObjectId,outputId,cycle,quantity,maximumStack,regrows,time,true,quality,
            intoExistingStack,previousMaterialId,previousQuantity,mergedMaterialId,mixedFamilyId);
        if(intent==null)return null;
        string colorOutputId=intoExistingStack?(mergedMaterialId??string.Empty):outputId;
        return string.IsNullOrWhiteSpace(colorOutputId)?null:colors.Bind(intent,colorOutputId);
    }

    public JointInventoryIntent? Prepare(string rulesRevision,long coreRevision,
        GeneticInventorySnapshot inventory,InventoryAddress plant,InventoryAddress output,
        string adapterId,string plantObjectId,string harvestObjectId,string outputId,
        long cycle,int quantity,int maximumStack,bool regrows,GeneticTime time,bool requiresFlowerColor=false,int quality=0,
        bool intoExistingStack=false,string? previousMaterialId=null,int previousQuantity=0,
        string? mergedMaterialId=null,string? mixedFamilyId=null)
    {
        if(!GeneticInventoryValidation.Valid(inventory)||plant==output||time==null||
            cycle<0||quantity<=0||maximumStack<=0||quantity>maximumStack||
            quality is not (0 or 1 or 2 or 4)||string.IsNullOrWhiteSpace(outputId)||
            string.IsNullOrWhiteSpace(rulesRevision)||inventory.Slots.Any(x=>x.MaterialId==outputId))return null;
        var plantMapping=bindings.Find(adapterId,plantObjectId,MaterialRoles.Plant);
        var harvestMapping=bindings.Find(adapterId,harvestObjectId,MaterialRoles.Harvest);
        if(plantMapping==null||harvestMapping==null||plantMapping.CarrierDefinitionId!=null||
            harvestMapping.CarrierDefinitionId!=null||plantMapping.SpeciesId!=harvestMapping.SpeciesId)return null;
        var source=inventory.Slots.SingleOrDefault(x=>x.Address==plant);
        if(source==null||source.Quantity!=1)return null;
        if(!MatchesPollinationDelivery(source.MaterialId,cycle,false))return null;
        var existing=inventory.Slots.SingleOrDefault(x=>x.Address==output);
        if(intoExistingStack)
        {
            if(merge==null||existing==null||existing.MaterialId!=previousMaterialId||
                existing.Quantity!=previousQuantity||existing.MaterialId==source.MaterialId||
                previousQuantity<=0||
                quantity>int.MaxValue-previousQuantity||previousQuantity+quantity>maximumStack||
                string.IsNullOrWhiteSpace(mergedMaterialId)||mergedMaterialId==outputId||
                mergedMaterialId==previousMaterialId||mergedMaterialId==source.MaterialId||
                inventory.Slots.Any(x=>x.MaterialId==mergedMaterialId)||
                string.IsNullOrWhiteSpace(mixedFamilyId))return null;
        }
        else
        {
            if(existing!=null||previousMaterialId!=null||previousQuantity!=0||
                mergedMaterialId!=null||mixedFamilyId!=null)return null;
        }
        var ordinaryId=CreateTransactionId(source.MaterialId,cycle,false);
        var flowerId=CreateTransactionId(source.MaterialId,cycle,true);
        if(store.Find(ordinaryId)!=null||store.Find(flowerId)!=null)return null;
        var id=requiresFlowerColor?flowerId:ordinaryId;
        var changes=new List<InventorySlotChange>();
        if(!regrows)changes.Add(new(plant,source,null));
        if(intoExistingStack)
            changes.Add(new InventorySlotChange(output,existing,
                new GeneticInventorySlot(output,mergedMaterialId!,previousQuantity+quantity))
                {OutputQuality=quality});
        else
            changes.Add(new InventorySlotChange(output,null,new(output,outputId,quantity))
                {OutputQuality=quality});
        var plan=new GeneticInventoryPlan(id,inventory.AdapterId,inventory.Revision,changes.AsReadOnly());
        if(!GeneticInventoryValidation.TryProject(inventory,plan,out _))return null;
        var current=store.Read();
        if(current.Revision!=coreRevision)return null;
        var payload=intoExistingStack
            ?JsonSerializer.Serialize(new {rulesRevision,plan,adapterId,plantObjectId,harvestObjectId,cycle,regrows,time,
                requiresFlowerColor,intoExistingStack,previousMaterialId,previousQuantity,mergedMaterialId,mixedFamilyId})
            :JsonSerializer.Serialize(new {rulesRevision,plan,adapterId,plantObjectId,harvestObjectId,cycle,regrows,time,requiresFlowerColor});
        var result=new CoreTransactions(store,restore).Prepare(id,ComputePayloadFingerprint(payload),coreRevision,state=>{
            var material=state.Lifecycle.Find(source.MaterialId);
            if(material==null||material.State!="core.active"||material.Quantity!=1||
                material.BiologicalStatus==BiologicalStatus.Dead||
                material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                material.Record.Material.Identity.SpeciesId!=plantMapping.SpeciesId||
                state.Lifecycle.Find(outputId)!=null||
                !GeneticInventoryValidation.MatchesLifecycle(inventory,state.Lifecycle))return false;
            if(intoExistingStack)
            {
                var target=state.Lifecycle.Find(previousMaterialId!);
                if(target==null||target.State!="core.active"||target.Quantity!=previousQuantity||
                    target.Record.Material.Kind!=GeneticMaterialKind.Individual||
                    state.Lifecycle.Find(mergedMaterialId!)!=null)return false;
            }
            if(!state.Lifecycle.ChangeState(source.MaterialId,regrows?"core.active":"core.consumed",
                time,id+":plant","core.harvest",intoExistingStack?null:outputId))return false;
            try
            {
                state.Lifecycle.Track(material.Record with {MaterialId=null},outputId,quantity,time,
                    id+":output",material.Level);
            }
            catch(ArgumentException){return false;}
            catch(InvalidOperationException){return false;}
            if(intoExistingStack&&state.Lifecycle.MergeBatches(outputId,previousMaterialId!,mergedMaterialId!,
                quantity,merge!,MergePolicy.SameGenotype,time,id+":merge-out",id+":merge-target",
                id+":merge-result",mixedFamilyId)==null)return false;
            return true;
        },out var prepared,new[]{new GeneticEventDraft("core.harvest",source.MaterialId,payload)});
        return result.Status==TransactionStatus.Prepared&&prepared!=null&&
            InventoryTransactionValidation.TryValidate(current,prepared,inventory,plan,restore,out _)
            ?new(prepared,plan):null;
    }
    /// <summary>为一次多产物收获准备联合事务；每个请求对应独立堆叠及品质。
    /// 子代对象标识可不同于植株对象标识，必须匹配注册的种子映射与已形成的受精结果。</summary>
    public JointInventoryIntent? PrepareMany(string rulesRevision,long coreRevision,
        GeneticInventorySnapshot inventory,InventoryAddress plant,string adapterId,
        string plantObjectId,string harvestObjectId,IReadOnlyList<HarvestOutputRequest> outputs,
        long cycle,bool regrows,GeneticTime time,bool requiresFlowerColor=false,
        InventoryAddress? offspringOutput=null,string? offspringObjectId=null)
    {
        if(!GeneticInventoryValidation.Valid(inventory)||plant==null||time==null||
            outputs==null||outputs.Count<(offspringOutput==null?2:1)||cycle<0||
            (offspringObjectId!=null&&(offspringOutput==null||string.IsNullOrWhiteSpace(offspringObjectId)))||
            string.IsNullOrWhiteSpace(rulesRevision)||string.IsNullOrWhiteSpace(adapterId)||
            string.IsNullOrWhiteSpace(plantObjectId)||string.IsNullOrWhiteSpace(harvestObjectId))
            return null;

        var plantMapping=bindings.Find(adapterId,plantObjectId,MaterialRoles.Plant);
        var harvestMapping=bindings.Find(adapterId,harvestObjectId,MaterialRoles.Harvest);
        if(plantMapping==null||harvestMapping==null||plantMapping.CarrierDefinitionId!=null||
            harvestMapping.CarrierDefinitionId!=null||plantMapping.SpeciesId!=harvestMapping.SpeciesId)
            return null;

        var source=inventory.Slots.SingleOrDefault(x=>x.Address==plant);
        if(source==null||source.Quantity!=1)return null;
        if(!MatchesPollinationDelivery(source.MaterialId,cycle,offspringOutput!=null))return null;
        var addresses=new HashSet<InventoryAddress>();
        var materialIds=new HashSet<string>(StringComparer.Ordinal);
        var mergedMaterialIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var output in outputs)
        {
            if(output==null||output.Address==null||output.Address==plant||
                output.Address.AdapterId!=inventory.AdapterId||
                !addresses.Add(output.Address)||string.IsNullOrWhiteSpace(output.MaterialId)||
                !materialIds.Add(output.MaterialId)||output.Quantity<=0||
                output.MaximumStackSize<=0||output.Quantity>output.MaximumStackSize||
                output.Quality is not (0 or 1 or 2 or 4)||
                inventory.Slots.Any(x=>x.MaterialId==output.MaterialId)||
                store.Find(output.MaterialId)!=null)return null;
            var existing=inventory.Slots.SingleOrDefault(x=>x.Address==output.Address);
            if(output.IntoExistingStack)
            {
                if(merge==null||existing==null||existing.MaterialId!=output.PreviousMaterialId||
                    existing.Quantity!=output.PreviousQuantity||
                    existing.MaterialId==source.MaterialId||output.PreviousQuantity<=0||
                    output.Quantity>int.MaxValue-output.PreviousQuantity||
                    output.PreviousQuantity+output.Quantity>output.MaximumStackSize||
                    string.IsNullOrWhiteSpace(output.MergedMaterialId)||
                    output.MergedMaterialId==output.MaterialId||
                    output.MergedMaterialId==output.PreviousMaterialId||
                    output.MergedMaterialId==source.MaterialId||
                    !mergedMaterialIds.Add(output.MergedMaterialId)||
                    inventory.Slots.Any(x=>x.MaterialId==output.MergedMaterialId)||
                    store.Find(output.MergedMaterialId)!=null||
                    string.IsNullOrWhiteSpace(output.MixedFamilyId))return null;
            }
            else if(existing!=null||output.PreviousMaterialId!=null||output.PreviousQuantity!=0||
                output.MergedMaterialId!=null||output.MixedFamilyId!=null)return null;
        }
        if(materialIds.Overlaps(mergedMaterialIds))return null;

        var ordinaryId=CreateTransactionId(source.MaterialId,cycle,false);
        var flowerId=CreateTransactionId(source.MaterialId,cycle,true);
        if(store.Find(ordinaryId)!=null||store.Find(flowerId)!=null)return null;
        var id=requiresFlowerColor?flowerId:ordinaryId;
        var changes=new List<InventorySlotChange>();
        if(!regrows)changes.Add(new(plant,source,null));
        foreach(var output in outputs)
        {
            if(output.IntoExistingStack)
            {
                var existing=inventory.Slots.Single(x=>x.Address==output.Address);
                changes.Add(new InventorySlotChange(output.Address,existing,
                    new GeneticInventorySlot(output.Address,output.MergedMaterialId!,
                        output.PreviousQuantity+output.Quantity)) {OutputQuality=output.Quality});
            }
            else
            {
                changes.Add(new InventorySlotChange(output.Address,null,
                    new GeneticInventorySlot(output.Address,output.MaterialId,output.Quantity))
                    {OutputQuality=output.Quality});
            }
        }
        if(offspringOutput!=null)
        {
            // 当前宿主仅能交付与母本种子映射一致的子代，禁止错误物种实体绑定。
            // 植株对象和实际种子对象可以使用不同宿主标识；Core 不拼接游戏特定前缀。
            var seedMapping=bindings.Find(adapterId,offspringObjectId??plantObjectId,MaterialRoles.Seed);
            if(seedMapping==null||seedMapping.CarrierDefinitionId!=null||
                seedMapping.SpeciesId!=plantMapping.SpeciesId||
                !PollinationOffspringReceipt.TryRead(store,source.MaterialId,cycle,out var offspring)||
                offspring?.Status!=ReproductionStatus.Formed||offspring.Offspring==null||
                offspring.Offspring.Material.Identity.SpeciesId!=seedMapping.SpeciesId)return null;
            var seedId=PollinationOffspringRegistration.MaterialId(source.MaterialId,cycle);
            if(offspringOutput.AdapterId!=inventory.AdapterId||offspringOutput==plant||
                addresses.Contains(offspringOutput)||materialIds.Contains(seedId)||
                mergedMaterialIds.Contains(seedId)||
                inventory.Slots.Any(x=>x.Address==offspringOutput||x.MaterialId==seedId))return null;
            changes.Add(new InventorySlotChange(offspringOutput,null,new GeneticInventorySlot(offspringOutput,seedId,1)) {OutputQuality=0});
        }
        var plan=new GeneticInventoryPlan(id,inventory.AdapterId,inventory.Revision,
            Array.AsReadOnly(changes.ToArray()));
        if(!GeneticInventoryValidation.TryProject(inventory,plan,out _))return null;

        var current=store.Read();
        if(current.Revision!=coreRevision)return null;
        var mergeOutputs=outputs.Where(output=>output.IntoExistingStack).ToArray();
        var payload=mergeOutputs.Length==0
            ?JsonSerializer.Serialize(new
            {
                rulesRevision,plan,adapterId,plantObjectId,harvestObjectId,cycle,regrows,time,
                requiresFlowerColor,offspringObjectId
            })
            :JsonSerializer.Serialize(new
            {
                rulesRevision,plan,adapterId,plantObjectId,harvestObjectId,cycle,regrows,time,
                requiresFlowerColor,offspringObjectId,
                mergeOutputs=mergeOutputs.Select(output=>new
                {
                    output.Address,output.MaterialId,output.PreviousMaterialId,output.PreviousQuantity,
                    output.MergedMaterialId,output.MixedFamilyId
                }).ToArray()
            });
        var result=new CoreTransactions(store,restore).Prepare(id,ComputePayloadFingerprint(payload),coreRevision,state=>
        {
            var material=state.Lifecycle.Find(source.MaterialId);
            if(material==null||material.State!="core.active"||material.Quantity!=1||
                material.BiologicalStatus==BiologicalStatus.Dead||
                material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                material.Record.Material.Identity.SpeciesId!=plantMapping.SpeciesId||
                !GeneticInventoryValidation.MatchesLifecycle(inventory,state.Lifecycle))
                return false;
            foreach(var output in outputs)
            {
                if(state.Lifecycle.Find(output.MaterialId)!=null)return false;
                if(output.IntoExistingStack&&state.Lifecycle.Find(output.MergedMaterialId!)!=null)return false;
            }
            if(!state.Lifecycle.ChangeState(source.MaterialId,
                regrows?"core.active":"core.consumed",time,id+":plant","core.harvest",null))
                return false;
            if(offspringOutput!=null&&!PollinationOffspringRegistration.TryRegister(store,state,source.MaterialId,cycle,time))return false;
            foreach(var output in outputs)
            {
                try
                {
                    state.Lifecycle.Track(material.Record with {MaterialId=null},
                        output.MaterialId,output.Quantity,time,id+":output:"+output.MaterialId,
                        material.Level);
                }
                catch(ArgumentException){return false;}
                catch(InvalidOperationException){return false;}
                if(output.IntoExistingStack)
                {
                    var target=state.Lifecycle.Find(output.PreviousMaterialId!);
                    if(target==null||target.State!="core.active"||target.Quantity!=output.PreviousQuantity||
                        target.Record.Material.Kind!=GeneticMaterialKind.Individual)return false;
                    if(state.Lifecycle.MergeBatches(output.MaterialId,output.PreviousMaterialId!,
                        output.MergedMaterialId!,output.Quantity,merge!,MergePolicy.SameGenotype,time,
                        id+":merge-out:"+output.MaterialId,id+":merge-target:"+output.MaterialId,
                        id+":merge-result:"+output.MaterialId,output.MixedFamilyId)==null)return false;
                }
            }
            return true;
        },out var prepared,new[]{new GeneticEventDraft("core.harvest",source.MaterialId,payload)});
        return result.Status==TransactionStatus.Prepared&&prepared!=null&&
            InventoryTransactionValidation.TryValidate(current,prepared,inventory,plan,restore,out _)
            ?new(prepared,plan):null;
    }

    /// <summary>按现有稳定序列化算法派生收获规范事务身份。</summary>
    public static string CreateTransactionId(string materialId,long cycle,bool requiresFlowerColor)
    {
        if(string.IsNullOrWhiteSpace(materialId)||cycle<0)
            throw new ArgumentException("Invalid harvest identity.");
        return (requiresFlowerColor?"core.harvest.flower:":"core.harvest:")+CycleKey(materialId,cycle);
    }

    /// <summary>按现有稳定序列化算法计算收获事件负载指纹。</summary>
    public static string ComputePayloadFingerprint(string payload)
    {
        if(payload==null)throw new ArgumentNullException(nameof(payload));
        return Hash(payload);
    }

    /// <summary>精确比较候选材料与权威回执材料的身份、类别、倍性、染色体副本、等位基因顺序及副本位置。</summary>
    public static bool SameExactGeneticMaterial(GeneticMaterial? left,GeneticMaterial? right)
        =>left!=null&&right!=null&&left.Identity==right.Identity&&left.Kind==right.Kind&&
            GeneticStructureComparison.Same(left,right);

    private static string CycleKey(string materialId,long cycle)=>Hash(new {MaterialId=materialId,cycle});

    // 无授粉记录或合法未成种结果允许普通收获；已成种必须联合交付。
    private bool MatchesPollinationDelivery(string materialId,long cycle,bool deliversOffspring)
    {
        var id=PollinationCycleIdentity.Create(materialId,cycle);
        bool exists=store.Find(id)!=null||store.Find(id+":fertilize")!=null;
        if(!exists||PollinationOffspringReceipt.IsTerminalWithoutTransfer(store,materialId,cycle))return !deliversOffspring;
        if(!PollinationOffspringReceipt.TryRead(store,materialId,cycle,out var outcome)||
            outcome==null)return false;
        return deliversOffspring==(outcome.Status==ReproductionStatus.Formed);
    }

    /// <summary>查询周期是否存在任一收获提交，包括无法解析的回执。</summary>
    public static bool HasAnyReceipt(ICoreTransactionStore store,string materialId,long cycle)
    {
        if(string.IsNullOrWhiteSpace(materialId)||cycle<0)return false;
        return store.Find(CreateTransactionId(materialId,cycle,false))!=null||
            store.Find(CreateTransactionId(materialId,cycle,true))!=null;
    }

    /// <summary>确认指定周期存在唯一已提交的再生收获回执；不以实体状态替代提交证据。</summary>
    public static bool HasRegrowthReceipt(ICoreTransactionStore store,string materialId,long cycle)
        =>TryGetRegrowthReceiptRevision(store,materialId,cycle,out _);

    public static bool TryGetRegrowthReceiptRevision(ICoreTransactionStore store,string materialId,long cycle,out long revision)
    {
        revision=0;
        if(string.IsNullOrWhiteSpace(materialId)||cycle<0)return false;
        var ordinary=store.Find(CreateTransactionId(materialId,cycle,false));
        var flower=store.Find(CreateTransactionId(materialId,cycle,true));
        if((ordinary==null)==(flower==null))return false;
        var receipt=ordinary??flower!;
        var events=receipt.Events.Where(e=>e.Type=="core.harvest"&&e.SubjectId==materialId).ToArray();
        if(events.Length!=1)return false;
        try
        {
            using var payload=JsonDocument.Parse(events[0].Payload);
            if(!payload.RootElement.TryGetProperty("cycle",out var c)||
                c.ValueKind!=JsonValueKind.Number||!c.TryGetInt64(out var actual)||actual!=cycle||
                !payload.RootElement.TryGetProperty("regrows",out var r)||r.ValueKind!=JsonValueKind.True||receipt.Revision<=0)return false;
            revision=receipt.Revision;
            return true;
        }
        catch(JsonException){return false;}
        catch(InvalidOperationException){return false;}
    }

    private static string Hash<T>(T value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
