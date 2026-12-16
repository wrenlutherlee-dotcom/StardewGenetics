using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;
using System.Security.Cryptography;
using System.Text.Json;

namespace StardewGenetics.Core.Integration;

/// <summary>成熟事件由宿主确定，重复请求使用同一稳定身份；无突变也提交凭证。</summary>
public sealed class MaturityPreparation
{
    private readonly ICoreTransactionStore store;
    private readonly CoreTransactions transactions;
    private readonly MutationService mutations;
    private readonly CalculationRandom random;
    public MaturityPreparation(ICoreTransactionStore store,Func<CoreSaveSnapshot,CoreSaveState?> restore,
        MutationService mutations,CalculationRandom random)
    {this.store=store;transactions=new(store,restore);this.mutations=mutations;this.random=random;}
    public TransactionResult Prepare(string materialId,long cycle,string rulesRevision,long revision,
        string trigger,GeneticTime time,double environmentFactor,out PreparedTransaction? prepared)
    {
        prepared=null;
        if(string.IsNullOrWhiteSpace(materialId)||cycle<0||string.IsNullOrWhiteSpace(rulesRevision)||
            string.IsNullOrWhiteSpace(trigger)||time==null||string.IsNullOrWhiteSpace(time.ClockId)||time.Tick<0||
            !double.IsFinite(environmentFactor)||environmentFactor<0)return new(TransactionStatus.Rejected);
        var current=store.Read();
        var id="core.maturity:"+Hash(new {materialId,cycle});
        var fingerprint=Hash(new {materialId,cycle,rulesRevision,trigger,time,environmentFactor});
        var events=new List<GeneticEventDraft>();
        return transactions.Prepare(id,fingerprint,revision,state=>{
            var plant=state.Lifecycle.Find(materialId);
            if(plant==null||plant.Quantity!=1||plant.State!="core.active"||plant.BiologicalStatus==StardewGenetics.Core.History.BiologicalStatus.Dead||
                plant.Record.Material.Kind!=GeneticMaterialKind.Individual||
                plant.UpdatedAt.ClockId!=time.ClockId||plant.UpdatedAt.Tick>time.Tick)return false;
            var outcome=mutations.Apply(plant.Record,trigger,random.Create(current.SaveId,"maturity",id,fingerprint),environmentFactor);
            if(outcome.Events.Count>0&&!state.Lifecycle.ChangeGenetics(materialId,outcome.Record,time,id+":mutation","core.maturity.mutation"))return false;
            if(!state.Lifecycle.ChangeState(materialId,"core.active",time,id+":completed","core.maturity"))return false;
            events.Add(new("core.maturity",materialId,JsonSerializer.Serialize(new {cycle,trigger,mutations=outcome.Events})));
            return true;
        },out prepared,events);
    }
    /// <summary>查询指定材料和周期的已提交成熟事件，不重新执行突变。</summary>
    public static bool HasReceipt(ICoreTransactionStore store,string materialId,long cycle)
        =>TryGetReceiptRevision(store,materialId,cycle,out _);

    public static bool TryGetReceiptRevision(ICoreTransactionStore store,string materialId,long cycle,out long revision)
    {
        revision=0;
        if(string.IsNullOrWhiteSpace(materialId)||cycle<0)return false;
        var receipt=store.Find("core.maturity:"+Hash(new {materialId,cycle}));
        if(receipt==null||receipt.Events.Count!=1)return false;
        var e=receipt.Events[0];
        if(e.Type!="core.maturity"||e.SubjectId!=materialId)return false;
        try
        {
            using var payload=JsonDocument.Parse(e.Payload);
            if(!payload.RootElement.TryGetProperty("cycle",out var c)||
                c.ValueKind!=JsonValueKind.Number||!c.TryGetInt64(out var actual)||actual!=cycle||receipt.Revision<=0)return false;
            revision=receipt.Revision;
            return true;
        }
        catch(JsonException){return false;}
        catch(InvalidOperationException){return false;}
    }

    private static string Hash<T>(T value)=>Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(value)));
}
