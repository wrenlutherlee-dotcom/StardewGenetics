using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>与同一次游戏检查点绑定的临时材料省略证明；只记录身份和数量，不保存掉落实体。</summary>
internal sealed record HostGroundSaveOmissions(int Version,string SaveId,string CheckpointFingerprint,
    GeneticTime Time,GeneticInventorySlot[] Slots)
{
    private static string Hash(string value)=>Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private bool Valid(string checkpoint,CoreSaveState state)
    {
        if(Version!=1||string.IsNullOrWhiteSpace(SaveId)||CheckpointFingerprint!=Hash(checkpoint)||
            !TransactionCheckpointCodec.TryDecode(checkpoint,out var decoded)||decoded==null||
            decoded.State.SaveId!=SaveId||Time==null||Time.ClockId!="stardew:"+SaveId||
            Time.Tick<0||Slots==null||Slots.Length==0||
            !GeneticInventoryValidation.Valid(new("stardew.inventory",0,Slots)))return false;
        foreach(var slot in Slots)
        {
            if(!HostGroundSlotAddress.TryParse(slot.Address,out _,out var id)||id!=slot.MaterialId)
                return false;
            var material=state.Lifecycle.Find(id);
            if(material==null||material.State!="core.active"||material.Quantity!=slot.Quantity||
                material.Record.Material.Kind!=GeneticMaterialKind.Individual||
                material.UpdatedAt.ClockId!=Time.ClockId||material.UpdatedAt.Tick>Time.Tick)
                return false;
        }
        return true;
    }

    /// <summary>只允许完整已扫描、确知不会进入存档的地面材料形成证明。</summary>
    internal static HostGroundSaveOmissions Create(string saveId,string checkpoint,
        CoreSaveState state,GeneticTime time,GeneticInventorySnapshot inventory)
    {
        if(!GeneticInventoryValidation.Valid(inventory)||
            !GeneticInventoryValidation.MatchesLifecycle(inventory,state.Lifecycle))
            throw new InvalidDataException("Invalid ground save inventory.");
        var slots=inventory.Slots.Where(slot=>HostGroundSlotAddress.TryParse(slot.Address,out _,out _))
            .OrderBy(slot=>slot.MaterialId,StringComparer.Ordinal).ToArray();
        var result=new HostGroundSaveOmissions(1,saveId,Hash(checkpoint),time,slots);
        if(!result.Valid(checkpoint,state)||!result.MatchesInventory(inventory,loaded:false))
            throw new InvalidDataException("Invalid ground save omission proof.");
        return result;
    }

    internal string Encode()=>JsonSerializer.Serialize(this);

    internal static HostGroundSaveOmissions Decode(string raw,string checkpoint,CoreSaveState state)
    {
        var proof=JsonSerializer.Deserialize<HostGroundSaveOmissions>(raw);
        if(proof==null||!proof.Valid(checkpoint,state))
            throw new InvalidDataException("Invalid ground save omission proof or checkpoint.");
        return proof;
    }

    /// <summary>当前会话须保留精确省略物品；从该存档加载时必须全部不存在。
    /// 不能把出现在背包或其他已扫描实体中的材料认定为省略。</summary>
    internal bool MatchesInventory(GeneticInventorySnapshot inventory,bool loaded)
    {
        if(!GeneticInventoryValidation.Valid(inventory)||Slots==null||Slots.Length==0||
            !GeneticInventoryValidation.Valid(new(inventory.AdapterId,0,Slots)))return false;
        var expected=Slots.ToDictionary(slot=>slot.MaterialId,StringComparer.Ordinal);
        var ground=inventory.Slots.Where(slot=>slot.Address.SlotId.StartsWith("debris:",StringComparison.Ordinal)).ToArray();
        if(loaded)
            return ground.Length==0&&!inventory.Slots.Any(slot=>expected.ContainsKey(slot.MaterialId));
        return ground.ToHashSet().SetEquals(Slots)&&
            inventory.Slots.Where(slot=>expected.ContainsKey(slot.MaterialId))
                .All(slot=>expected[slot.MaterialId]==slot);
    }

    /// <summary>加载时才在独立候选 Core 中结束存档省略材料的生命周期；
    /// 同一存档生成确定性检查点，绝不修改仍在运行的会话或重建物品。</summary>
    internal string ProjectLoadedCheckpoint(string checkpoint,GeneticInventorySnapshot loaded,
        Func<CoreSaveSnapshot,CoreSaveState?> restore)
    {
        if(!TransactionCheckpointCodec.TryDecode(checkpoint,out var decoded)||decoded==null||
            restore(decoded.State) is not { } state||!Valid(checkpoint,state)||
            !MatchesInventory(loaded,loaded:true)||
            !GeneticInventoryValidation.MatchesLifecycle(loaded,state.Lifecycle)||
            !InMemoryCoreTransactionStore.TryRestore(decoded,restore,out var store)||store==null)
            throw new InvalidDataException("Unproven ground omission in loaded save.");
        string fingerprint=Hash(Encode());
        string id="core.material.save-omission:"+fingerprint;
        var tx=new CoreTransactions(store,restore);
        var sorted=Slots.OrderBy(slot=>slot.MaterialId,StringComparer.Ordinal).ToArray();
        var events=sorted.Select(slot=>new GeneticEventDraft("core.material.destroyed",slot.MaterialId,
            JsonSerializer.Serialize(new {reason="ground-save-omitted",slot.Quantity,slot.Address,Time}))).ToArray();
        var status=tx.Prepare(id,fingerprint,decoded.State.Revision,candidate=>
            sorted.Select((slot,index)=>candidate.Lifecycle.ChangeState(slot.MaterialId,"core.destroyed",Time,
                id+":"+index.ToString(System.Globalization.CultureInfo.InvariantCulture),
                "core.material.destroyed","ground-save-omitted")).All(result=>result),
            out var prepared,events);
        if(status.Status!=TransactionStatus.Prepared||prepared==null||
            tx.Commit(prepared).Status!=TransactionStatus.Committed)
            throw new InvalidDataException("Ground omission lifecycle projection failed.");
        return TransactionCheckpointCodec.Encode(store.Export());
    }
}
