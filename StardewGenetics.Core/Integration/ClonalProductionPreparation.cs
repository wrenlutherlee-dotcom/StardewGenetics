using System.Security.Cryptography;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Lineage;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Core.Integration;

/// <summary>
/// 将无性繁殖材料的消耗与子代批次生成准备为单一 Core 候选事务。
/// 输入、输出角色及物种映射由宿主提供；遗传内容只通过已注册的克隆规则生成。
/// </summary>
public sealed class ClonalProductionPreparation
{
    private readonly ICoreTransactionStore store;
    private readonly Func<CoreSaveSnapshot,CoreSaveState?> restore;
    private readonly SpeciesBindings bindings;
    private readonly Func<string,string,string,string,string,GeneticRecord,ReproductionOutcome> clone;

    /// <summary>创建无性繁殖准备器；克隆计算回调必须只接受已注册的 Clonal 规则。</summary>
    public ClonalProductionPreparation(ICoreTransactionStore store,
        Func<CoreSaveSnapshot,CoreSaveState?> restore,SpeciesBindings bindings,
        Func<string,string,string,string,string,GeneticRecord,ReproductionOutcome> clone)
    {
        this.store=store??throw new ArgumentNullException(nameof(store));
        this.restore=restore??throw new ArgumentNullException(nameof(restore));
        this.bindings=bindings??throw new ArgumentNullException(nameof(bindings));
        this.clone=clone??throw new ArgumentNullException(nameof(clone));
    }

    /// <summary>
    /// 从来源槽消耗指定数量，并在空输出槽生成指定数量的无性克隆批次。
    /// 不提交状态；调用方须复核实体槽、映射与品质后再联合应用。
    /// </summary>
    public JointInventoryIntent? Prepare(string rulesRevision,long coreRevision,
        GeneticInventorySnapshot inventory,InventoryAddress source,int consumedQuantity,
        InventoryAddress output,string outputMaterialId,int outputQuantity,
        string adapterId,string inputObjectId,string inputRole,
        string outputObjectId,string outputRole,string ruleId,GeneticTime time,int quality=0)=>
        Prepare(rulesRevision,coreRevision,inventory,source,consumedQuantity,output,outputMaterialId,
            outputQuantity,adapterId,inputObjectId,inputRole,outputObjectId,outputRole,ruleId,time,quality,null);

    /// <summary>
    /// 兼容性扩展重载：允许宿主在同一 Core 候选中附加并校验自身扩展状态（如玩法策略余数），
    /// 回调只可修改 Extensions 扩展区；任何对生命周期/家系/授粉/日志等无关领域状态的修改、
    /// 回调异常或返回 false 都会使整个候选准备失败，不改变克隆遗传算法与事务模型。
    /// </summary>
    public JointInventoryIntent? Prepare(string rulesRevision,long coreRevision,
        GeneticInventorySnapshot inventory,InventoryAddress source,int consumedQuantity,
        InventoryAddress output,string outputMaterialId,int outputQuantity,
        string adapterId,string inputObjectId,string inputRole,
        string outputObjectId,string outputRole,string ruleId,GeneticTime time,int quality,
        Func<CoreSaveState,bool>? applyHostState)
    {
        if(!GeneticInventoryValidation.Valid(inventory)||source==null||output==null||
            source==output||source.AdapterId!=inventory.AdapterId||
            output.AdapterId!=inventory.AdapterId||
            string.IsNullOrWhiteSpace(rulesRevision)||string.IsNullOrWhiteSpace(adapterId)||
            string.IsNullOrWhiteSpace(inputObjectId)||string.IsNullOrWhiteSpace(inputRole)||
            string.IsNullOrWhiteSpace(outputObjectId)||string.IsNullOrWhiteSpace(outputRole)||
            string.IsNullOrWhiteSpace(outputMaterialId)||string.IsNullOrWhiteSpace(ruleId)||
            consumedQuantity<=0||outputQuantity<=0||time==null||
            string.IsNullOrWhiteSpace(time.ClockId)||time.Tick<0||
            quality is not (0 or 1 or 2 or 4)||
            inventory.Slots.Any(slot=>slot.Address==output||slot.MaterialId==outputMaterialId))
            return null;

        var inputMapping=bindings.Find(adapterId,inputObjectId,inputRole);
        var outputMapping=bindings.Find(adapterId,outputObjectId,outputRole);
        if(inputMapping==null||outputMapping==null||
            inputMapping.CarrierDefinitionId!=null||outputMapping.CarrierDefinitionId!=null||
            inputMapping.SpeciesId!=outputMapping.SpeciesId)return null;

        var sourceSlot=inventory.Slots.SingleOrDefault(slot=>slot.Address==source);
        if(sourceSlot==null||sourceSlot.Quantity<consumedQuantity)return null;

        var changes=new[]
        {
            new InventorySlotChange(source,sourceSlot,
                consumedQuantity==sourceSlot.Quantity?null:
                    sourceSlot with {Quantity=sourceSlot.Quantity-consumedQuantity}),
            new InventorySlotChange(output,null,new(output,outputMaterialId,outputQuantity))
                {OutputQuality=quality}
        };
        var plan=new GeneticInventoryPlan(ruleId+":"+Hash(new
        {
            source,output,outputMaterialId,consumedQuantity,outputQuantity,
            sourceSlot.MaterialId,sourceSlot.Quantity,inventory.Revision
        }),inventory.AdapterId,inventory.Revision,Array.AsReadOnly(changes));
        if(!GeneticInventoryValidation.TryProject(inventory,plan,out _))return null;

        var current=store.Read();
        if(current.Revision!=coreRevision)return null;
        string payload=JsonSerializer.Serialize(new
        {
            rulesRevision,plan,adapterId,inputObjectId,inputRole,outputObjectId,outputRole,
            ruleId,time,consumedQuantity,outputQuantity,quality
        });
        string fingerprint=Hash(payload);
        var result=new CoreTransactions(store,restore).Prepare(plan.TransactionId,fingerprint,
            coreRevision,state=>Apply(state,inventory,sourceSlot,outputMaterialId,outputQuantity,
                consumedQuantity,inputMapping.SpeciesId,ruleId,time,plan.TransactionId,fingerprint,
                applyHostState),
            out var prepared,new[]{new GeneticEventDraft("core.propagation.clonal",
                outputMaterialId,payload)});
        return result.Status==TransactionStatus.Prepared&&prepared!=null&&
            InventoryTransactionValidation.TryValidate(current,prepared,inventory,plan,restore,out _)
            ?new(prepared,plan):null;
    }

    private bool Apply(CoreSaveState state,GeneticInventorySnapshot inventory,
        GeneticInventorySlot sourceSlot,string outputMaterialId,int outputQuantity,
        int consumedQuantity,string speciesId,string ruleId,GeneticTime time,
        string transactionId,string fingerprint,Func<CoreSaveState,bool>? applyHostState)
    {
        if(!GeneticInventoryValidation.MatchesLifecycle(inventory,state.Lifecycle)||
            state.Lifecycle.Find(outputMaterialId)!=null)return false;
        var source=state.Lifecycle.Find(sourceSlot.MaterialId);
        if(source==null||source.State!="core.active"||source.Quantity!=sourceSlot.Quantity||
            source.BiologicalStatus==BiologicalStatus.Dead||
            source.Record.Material.Kind!=GeneticMaterialKind.Individual||
            source.Record.Material.Identity.SpeciesId!=speciesId)return false;

        var outcome=clone(ruleId,state.SaveId,transactionId,fingerprint,
            sourceSlot.MaterialId,source.Record);
        if(outcome==null||outcome.Status!=ReproductionStatus.Formed||
            outcome.Offspring==null||
            outcome.Offspring.Material.Kind!=GeneticMaterialKind.Individual||
            outcome.Offspring.Material.Identity.SpeciesId!=speciesId||
            outcome.Offspring.Material.Identity.Schema!=source.Record.Material.Identity.Schema)
            return false;

        if(!state.Lifecycle.ConsumeBatch(sourceSlot.MaterialId,consumedQuantity,time,
            transactionId+":input"))return false;
        GeneticRecord registered;
        try
        {
            registered=new OffspringRegistration(state.Lineage).Register(outcome,
                transactionId+":lineage",ruleId,ReproductionMode.Clonal,source.Record,
                newFamilyId:outputMaterialId+":family");
        }
        catch(ArgumentException){return false;}
        state.Lifecycle.Track(registered,outputMaterialId,outputQuantity,time,
            transactionId+":output",source.Level);
        if(applyHostState==null)return true;
        string before;
        try{before=NonExtensionState(state);}
        catch(Exception){return false;}
        bool accepted;
        try{accepted=applyHostState(state);}
        catch(Exception){return false;}
        if(!accepted)return false;
        try{return NonExtensionState(state)==before;}
        catch(Exception){return false;}
    }

    // 仅允许宿主回调修改扩展区；其他领域状态必须与克隆准备完成时逐字节一致。
    private static string NonExtensionState(CoreSaveState state)
    {
        var snapshot=state.Export(0);
        return JsonSerializer.Serialize(new
        {
            snapshot.Version,
            snapshot.SaveId,
            snapshot.Revision,
            snapshot.Lineage,
            snapshot.Lifecycle,
            snapshot.OperationJournal,
            snapshot.ReproductionJournal,
            snapshot.Pollination,
            snapshot.Fulfillments
        });
    }

    private static string Hash<T>(T value)=>Convert.ToHexString(
        SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
