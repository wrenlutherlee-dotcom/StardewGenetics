using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;
using StardewGenetics.Host;

namespace StardewGenetics.Base.Tests;

/// <summary>
/// Alpha R03-R1 真实生产链测试夹具：加载官方冻结内容，使用真实 Core 生命周期/收获事务/检查点
/// 与真实 Host 实体解析、绑定索引及材料资格纯逻辑，不使用预设资格 Mock。
/// </summary>
internal sealed class R03EligibilityEnv
{
    internal const string SaveId="r03-r1-save";
    internal const string AdapterId="stardew";
    internal static readonly GeneticTime InitialTime=new("game:r03r1",10);
    internal static readonly GeneticTime Later=new("game:r03r1",20);

    internal GeneticsCore Core {get;}
    internal GeneticsCatalog Catalog {get;}
    internal HostBreedingBindingIndex Mappings {get;}
    internal InMemoryCoreTransactionStore Store {get;private set;}

    internal R03EligibilityEnv(Action<GeneticsCore,CoreSaveState>? seed=null)
    {
        (Core,Catalog)=B2TestSupport.LoadOfficial();
        var save=Core.CreateSave(SaveId);
        seed?.Invoke(Core,save);
        Store=new InMemoryCoreTransactionStore(save.Export(0));
        Mappings=new HostBreedingBindingIndex(Core.Bindings,Catalog.Bindings,Core.ReproductionRules.Export());
    }

    internal CoreSaveState Current()=>
        Core.TryRestoreSave(SaveId,Store.Read(),out var state)&&state!=null
            ?state:throw new InvalidOperationException("Current state unavailable.");

    internal CoreSaveState? Restore(CoreSaveSnapshot snapshot)=>
        Core.TryRestoreSave(SaveId,snapshot,out var state)?state:null;

    internal static void Track(CoreSaveState save,GeneticsCore core,string speciesId,string materialId,
        int quantity=1,GeneticTime? time=null,string? eventId=null)
    {
        var record=core.InitialMaterials.Create(speciesId) with {MaterialId=null};
        Assert.True(save.Lifecycle.Track(record,materialId,quantity,time??InitialTime,
            eventId??"track:"+materialId)!=null);
    }

    internal static string Binding(string materialId)=>MaterialBindingCodec.Encode(
        new MaterialBinding(1,SaveId,materialId));

    internal HostMaterialEntityLookup LookupItem(string itemId,string? materialId,int quantity,
        CoreSaveState? state=null)
    {
        state??=Current();
        string? raw=materialId==null?null:Binding(materialId);
        return HostMaterialEntityLookupLogic.ResolveItem(raw,itemId,quantity,SaveId,Core.Bindings,
            state.Lifecycle.Find);
    }

    internal HostMaterialEntityLookup LookupPlant(string plantObjectId,string materialId,CoreSaveState? state=null)
    {
        state??=Current();
        return HostMaterialEntityLookupLogic.ResolvePlant(Binding(materialId),plantObjectId,SaveId,
            Core.Bindings,state.Lifecycle.Find);
    }

    internal HostMaterialEligibilityEnvironment Environment(CoreSaveState state)=>
        new(Catalog,Core.Query,Mappings,id=>state.Lifecycle.History(id),state.Lifecycle.FindBatchOrigin,
            id=>Store.Find(id));

    internal HostMaterialEligibility Evaluate(HostMaterialEntityLookup lookup,string? itemId,HostMaterialUse use,
        CoreSaveState? state=null)
    {
        state??=Current();
        return HostMaterialEligibilityLogic.Evaluate(use,itemId,lookup,Environment(state));
    }

    internal HostMaterialEligibility QueryItem(string itemId,string materialId,int quantity,HostMaterialUse use,
        CoreSaveState? state=null)=>
        Evaluate(LookupItem(itemId,materialId,quantity,state),itemId,use,state);

    internal HostMaterialEligibility QueryUnbound(string itemId,int quantity,HostMaterialUse use,
        CoreSaveState? state=null)=>
        Evaluate(LookupItem(itemId,null,quantity,state),itemId,use,state);

    internal TransactionReceipt CommitHarvest(string plantId,string outputId,string plantObjectId,
        string harvestObjectId,int quantity,long cycle=0)
    {
        var snapshot=Store.Read();
        var plantAddress=new InventoryAddress(AdapterId,"field","0");
        var outputAddress=new InventoryAddress(AdapterId,"player","0");
        var inventory=new GeneticInventorySnapshot(AdapterId,snapshot.Revision,
            new[]{new GeneticInventorySlot(plantAddress,plantId,1)});
        var preparation=new HarvestPreparation(Store,Restore,Core.Bindings);
        var intent=preparation.Prepare(Core.EffectiveRuleFingerprint??"rules",snapshot.Revision,inventory,
            plantAddress,outputAddress,AdapterId,plantObjectId,harvestObjectId,outputId,cycle,quantity,
            999,false,Later);
        Assert.NotNull(intent);
        var result=new CoreTransactions(Store,Restore).Commit(intent!.Core);
        Assert.Equal(TransactionStatus.Committed,result.Status);
        Assert.NotNull(result.Receipt);
        return result.Receipt!;
    }

    internal TransactionReceipt CommitSplit(string sourceId,string childId,int quantity)
    {
        string txId="split:"+Guid.NewGuid().ToString("N");
        var snapshot=Store.Read();
        var result=new CoreTransactions(Store,Restore).Prepare(txId,txId,snapshot.Revision,
            state=>state.Lifecycle.SplitBatch(sourceId,childId,quantity,Later,txId+":0",txId+":1")!=null,
            out var prepared);
        Assert.Equal(TransactionStatus.Prepared,result.Status);
        var committed=new CoreTransactions(Store,Restore).Commit(prepared!);
        Assert.Equal(TransactionStatus.Committed,committed.Status);
        return committed.Receipt!;
    }

    internal TransactionReceipt CommitMerge(string firstId,string secondId,string outputId)
    {
        string txId="merge:"+Guid.NewGuid().ToString("N");
        var snapshot=Store.Read();
        var result=new CoreTransactions(Store,Restore).Prepare(txId,txId,snapshot.Revision,
            state=>state.Lifecycle.MergeBatches(firstId,secondId,outputId,Core.Merge,MergePolicy.SameGenotype,
                Later,txId+":0",txId+":1",txId+":2")!=null,out var prepared);
        Assert.Equal(TransactionStatus.Prepared,result.Status);
        var committed=new CoreTransactions(Store,Restore).Commit(prepared!);
        Assert.Equal(TransactionStatus.Committed,committed.Status);
        return committed.Receipt!;
    }

    internal TransactionReceipt CommitState(string materialId,string nextState,string? entryMode=null)
    {
        string txId="state:"+Guid.NewGuid().ToString("N");
        var snapshot=Store.Read();
        var result=new CoreTransactions(Store,Restore).Prepare(txId,txId,snapshot.Revision,
            state=>state.Lifecycle.ChangeState(materialId,nextState,Later,txId+":0",entryMode??"test.state")==true,
            out var prepared);
        Assert.Equal(TransactionStatus.Prepared,result.Status);
        var committed=new CoreTransactions(Store,Restore).Commit(prepared!);
        Assert.Equal(TransactionStatus.Committed,committed.Status);
        return committed.Receipt!;
    }

    internal string Checkpoint()=>TransactionCheckpointCodec.Encode(Store.Export());

    /// <summary>按 HostSaveSession 使用的同一 Core 检查点打开路径重载状态与事务回执。</summary>
    internal void Reload(string checkpoint)
    {
        var session=SaveBoundCheckpoint.Open(Core.CreateSave(SaveId).Export(0),checkpoint,Restore);
        Store=session.Store;
    }

    internal static string? SpeciesFor(string itemId,string role)=>B2TestSupport.LoadOfficial().Catalog.Bindings
        .FirstOrDefault(binding=>binding.AdapterId=="stardew"&&binding.ObjectId==itemId&&
            binding.Role==role&&binding.CarrierDefinitionId==null)?.SpeciesId;
}
