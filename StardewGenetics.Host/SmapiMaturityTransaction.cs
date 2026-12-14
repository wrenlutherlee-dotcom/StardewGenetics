using Microsoft.Xna.Framework;
using StardewValley;
using StardewValley.TerrainFeatures;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Persistence;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Runtime;
using StardewGenetics.Core.Transactions;

namespace StardewGenetics.Host;

/// <summary>将首次成熟转换为可重试的 Core 遗传成熟事务。</summary>
internal sealed class SmapiMaturityTransaction
{
    internal const string MarkerKey="StardewGenetics.Host/maturity";
    internal const string Trigger="stardew.maturity";
    private readonly GeneticsCore core;
    private readonly HostSaveSession session;
    private readonly CalculationRandom random;

    internal SmapiMaturityTransaction(GeneticsCore core,HostSaveSession session,byte[] secret)
    {
        this.core=core??throw new ArgumentNullException(nameof(core));
        this.session=session??throw new ArgumentNullException(nameof(session));
        random=new CalculationRandom(secret);
    }

    /// <summary>仅处理当前地块上已绑定且首次达到可收获状态的作物。</summary>
    internal bool TryApply(Crop crop,GameLocation environment,int tileX,int tileY,out bool applied)
    {
        applied=false;
        if(!Context.IsMainPlayer||!session.CanBeginTransaction||
            crop==null||environment==null||crop.dead.Value||crop.phaseDays.Count==0||
            crop.currentPhase.Value<crop.phaseDays.Count-1||
            (crop.fullyGrown.Value&&crop.dayOfCurrentPhase.Value>0))
            return true;

        var tile=new Vector2(tileX,tileY);
        if(!environment.terrainFeatures.TryGetValue(tile,out var feature)||
            feature is not HoeDirt dirt||!ReferenceEquals(dirt.crop,crop))
            return true;

        if(!crop.modData.TryGetValue(SmapiMaterialBinding.Key,out var bindingRaw))
            return true;

        var snapshot=session.Store.Read();
        string saveId=snapshot.SaveId;
        if(!core.TryRestoreSave(saveId,snapshot,out var current)||current==null)
            return false;
        var resolved=PlantBinding.Resolve(bindingRaw,saveId,"stardew",crop.netSeedIndex.Value,
            core.Bindings,current.Lifecycle.Find);
        if(resolved.Status!=PlantBindingStatus.Resolved||
            resolved.Binding?.Material?.Record.MaterialId is not string materialId)
            return true;

        long observedTick=checked((long)Game1.stats.DaysPlayed*10000L+Game1.timeOfDay);
        string? rawMarker=crop.modData.TryGetValue(MarkerKey,out var markerValue)?markerValue:null;
        if(!HostMaturityCycleMarker.TryBegin(rawMarker,saveId,materialId,observedTick,
            out var marker,out bool alreadyCompleted)||marker==null)
            return false;
        if(alreadyCompleted)return true;

        // 先持久化 Pending 时间戳，保证 Core 事务重试使用相同指纹和随机序列。
        if(rawMarker==null)
        {
            string pending=marker.Encode();
            crop.modData[MarkerKey]=pending;
            if(!crop.modData.TryGetValue(MarkerKey,out var verified)||verified!=pending)
                return false;
        }

        CoreSaveState? Restore(CoreSaveSnapshot value)
            =>core.TryRestoreSave(saveId,value,out var restored)?restored:null;
        var time=new GeneticTime("stardew:"+saveId,marker.PendingTick);
        var preparation=new MaturityPreparation(session.Store,Restore,core.Mutations,random);
        var result=preparation.Prepare(materialId,marker.Cycle,core.EffectiveRuleFingerprint!,
            snapshot.Revision,Trigger,time,1,out var prepared);

        if(result.Status==TransactionStatus.Prepared&&prepared!=null)
        {
            result=new CoreTransactions(session.Store,Restore).Commit(prepared);
        }
        if(result.Status is not (TransactionStatus.Committed or TransactionStatus.Reused))
            return false;

        string completed=marker.Complete().Encode();
        crop.modData[MarkerKey]=completed;
        if(!crop.modData.TryGetValue(MarkerKey,out var completedValue)||completedValue!=completed)
            return false;

        applied=true;
        return true;
    }
}
