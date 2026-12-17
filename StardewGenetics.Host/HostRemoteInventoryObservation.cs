using System.Globalization;
using System.Text.Json;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>主机当前读取的精确槽位；空槽由实际列表读取产生，不由缺失观察推断。</summary>
internal sealed record RemoteInventorySlot(object? Item,ObservedInventorySlot? Observation);
internal sealed record RemoteInventoryFrame(long Actor,object Farmer,object Inventory,object Location,
    IReadOnlyList<RemoteInventorySlot> Slots);

/// <summary>只传本玩家已验证的材料，不传其他玩家、普通物品、原始绑定或基因组。</summary>
internal sealed record RemoteMaterialView(int Index,string MaterialId,int Quantity,string Fingerprint);
internal sealed record RemoteInventoryView(long CoreRevision,long PhysicalRevision,long ViewRevision,
    IReadOnlyList<RemoteMaterialView> Materials)
{
    internal const int MaxSlots=48;
    internal const int MaxPayloadBytes=14000;

    internal static bool ValidMaterial(RemoteMaterialView? material)
        =>material!=null&&material.Index>=0&&material.Index<MaxSlots&&
            !string.IsNullOrWhiteSpace(material.MaterialId)&&material.MaterialId.Length<=128&&
            material.Quantity>0&&material.Fingerprint!=null&&material.Fingerprint.Length==64&&
            material.Fingerprint.All(Uri.IsHexDigit);

    internal bool Valid()=>CoreRevision>=0&&PhysicalRevision>0&&ViewRevision>0&&
        Materials!=null&&Materials.Count<=MaxSlots&&
        Materials.All(ValidMaterial)&&
        Materials.Select(m=>m.Index).Distinct().Count()==Materials.Count&&
        Materials.Select(m=>m.MaterialId).Distinct(StringComparer.Ordinal).Count()==Materials.Count;

    internal string? Encode()
    {
        if(!Valid())return null;
        string raw=JsonSerializer.Serialize(this);
        return System.Text.Encoding.UTF8.GetByteCount(raw)<=MaxPayloadBytes?raw:null;
    }

    internal static RemoteInventoryView? Decode(string raw)
    {
        if(string.IsNullOrEmpty(raw)||System.Text.Encoding.UTF8.GetByteCount(raw)>MaxPayloadBytes)return null;
        try
        {
            var view=JsonSerializer.Deserialize<RemoteInventoryView>(raw);
            return view!=null&&view.Valid()&&view.Encode()==raw?view:null;
        }
        catch(JsonException){return null;}
        catch(NotSupportedException){return null;}
    }

    internal GeneticSyncView ToCache(GeneticHandshake handshake,string scope)
        =>new(handshake,scope,ViewRevision,Array.AsReadOnly(Materials.Select(m=>
            new SyncResource(m.Index.ToString(CultureInfo.InvariantCulture),JsonSerializer.Serialize(m))).ToArray()));
}

/// <summary>同一授权范围内完整视图的严格差量；附带独立的 Core/物理/视图修订与作用域/行动者绑定。</summary>
internal sealed record RemoteInventoryDelta(string ScopeId,long Actor,long CoreRevision,long PhysicalRevision,
    long BaseViewRevision,long ViewRevision,IReadOnlyList<RemoteMaterialView> Upserts,IReadOnlyList<int> Removed)
{
    internal bool Valid()
    {
        if(string.IsNullOrWhiteSpace(ScopeId)||ScopeId.Length>128||Actor<=0||CoreRevision<0||
            PhysicalRevision<=0||BaseViewRevision<=0||ViewRevision<=BaseViewRevision||
            Upserts==null||Upserts.Count>RemoteInventoryView.MaxSlots||
            Removed==null||Removed.Count>RemoteInventoryView.MaxSlots)return false;
        var upsertIndices=new HashSet<int>();
        var removedIndices=new HashSet<int>();
        var materialIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var material in Upserts)
            if(!RemoteInventoryView.ValidMaterial(material)||!upsertIndices.Add(material!.Index)||
                !materialIds.Add(material.MaterialId))return false;
        foreach(int index in Removed)
            if(index<0||index>=RemoteInventoryView.MaxSlots||!removedIndices.Add(index)||
                upsertIndices.Contains(index))return false;
        return true;
    }

    internal string? Encode()
    {
        if(!Valid())return null;
        string raw=JsonSerializer.Serialize(this);
        return System.Text.Encoding.UTF8.GetByteCount(raw)<=RemoteInventoryView.MaxPayloadBytes?raw:null;
    }

    internal static RemoteInventoryDelta? Decode(string raw)
    {
        if(string.IsNullOrEmpty(raw)||System.Text.Encoding.UTF8.GetByteCount(raw)>RemoteInventoryView.MaxPayloadBytes)
            return null;
        try
        {
            var delta=JsonSerializer.Deserialize<RemoteInventoryDelta>(raw);
            return delta!=null&&delta.Valid()&&delta.Encode()==raw?delta:null;
        }
        catch(JsonException){return null;}
        catch(NotSupportedException){return null;}
    }

    /// <summary>在严格基础视图修订与单调修订约束下应用差量；任何错误不返回部分结果。</summary>
    internal RemoteInventoryView? ApplyTo(RemoteInventoryView current)
    {
        if(!Valid()||current==null||!current.Valid()||BaseViewRevision!=current.ViewRevision||
            ViewRevision<=current.ViewRevision||CoreRevision<current.CoreRevision||
            PhysicalRevision<current.PhysicalRevision)return null;
        var map=current.Materials.ToDictionary(m=>m.Index);
        foreach(int index in Removed)
            if(!map.Remove(index))return null;
        foreach(var material in Upserts)
            map[material.Index]=material;
        var result=new RemoteInventoryView(CoreRevision,PhysicalRevision,ViewRevision,
            Array.AsReadOnly(map.Values.OrderBy(m=>m.Index).ToArray()));
        return result.Valid()?result:null;
    }

    /// <summary>从同一行动者/作用域的连续完整视图生成差量；无法形成合法差量时返回 null。</summary>
    internal static bool TryDifference(RemoteInventoryView before,RemoteInventoryView after,
        string scope,long actor,out RemoteInventoryDelta? delta)
    {
        delta=null;
        if(!before.Valid()||!after.Valid()||string.IsNullOrWhiteSpace(scope)||scope.Length>128||
            actor<=0||after.CoreRevision<before.CoreRevision||
            after.PhysicalRevision<before.PhysicalRevision||after.ViewRevision<=before.ViewRevision)return false;
        var old=before.Materials.ToDictionary(m=>m.Index);
        var next=after.Materials.ToDictionary(m=>m.Index);
        var upserts=next.Values.Where(m=>!old.TryGetValue(m.Index,out var prior)||prior!=m)
            .OrderBy(m=>m.Index).ToArray();
        var removed=old.Keys.Where(index=>!next.ContainsKey(index)).OrderBy(index=>index).ToArray();
        var candidate=new RemoteInventoryDelta(scope,actor,after.CoreRevision,after.PhysicalRevision,
            before.ViewRevision,after.ViewRevision,Array.AsReadOnly(upserts),Array.AsReadOnly(removed));
        if(!candidate.Valid()||candidate.Encode()==null)return false;
        delta=candidate;
        return true;
    }
}

/// <summary>每个 Host 存档会话的只读背包观察。复用 Core 扫描和独立玩家观察修订；
/// 不证明全局唯一性、远端 NetFields 写权限或存档恢复，不提供任何写入入口。</summary>
internal sealed class HostRemoteInventoryObservation
{
    private readonly string adapterId;
    private readonly Dictionary<long,PlayerState> states=new();
    private string? observedSaveId;
    private const int MaxPlayers=33;

    private sealed class PlayerState : IInventoryContainer
    {
        private RemoteInventoryFrame? frame;
        internal readonly InventoryRevisionTracker Tracker;
        internal long ViewRevision;
        public string Id {get;}
        internal PlayerState(string adapterId,long actor)
        {
            Id=ContainerId(actor);
            var containers=new InventoryContainers(adapterId);
            if(!containers.Register(this))throw new InvalidOperationException("Invalid player container.");
            Tracker=new InventoryRevisionTracker(containers);
        }
        public IReadOnlyList<ObservedInventorySlot> Read()=>frame?.Slots
            .Where(s=>s.Observation!=null).Select(s=>s.Observation!).ToArray()
            ??throw new InvalidOperationException("Player inventory unavailable.");
        internal void Invalidate()
        {
            frame=null;
            Tracker.Invalidate();
        }
        internal void Update(RemoteInventoryFrame next)
        {
            if(frame==null||!SameReferences(frame,next))Tracker.Invalidate();
            frame=next with {Slots=Array.AsReadOnly(next.Slots.ToArray())};
        }
    }

    internal HostRemoteInventoryObservation(string adapterId)=>this.adapterId=adapterId;
    internal static string ContainerId(long actor)=>"player:"+actor.ToString(CultureInfo.InvariantCulture);

    // 断开/保存后旧快照不能再作为当前观察使用，计数不退回初始值。
    internal void Invalidate(long actor)
    {
        if(states.TryGetValue(actor,out var state))state.Invalidate();
    }
    internal void InvalidateAll()
    {
        foreach(var state in states.Values)state.Invalidate();
    }

    internal static bool SameReferences(RemoteInventoryFrame a,RemoteInventoryFrame b)
        =>a.Actor==b.Actor&&ReferenceEquals(a.Farmer,b.Farmer)&&ReferenceEquals(a.Inventory,b.Inventory)&&
            ReferenceEquals(a.Location,b.Location)&&a.Slots.Count==b.Slots.Count&&
            a.Slots.Zip(b.Slots,(x,y)=>ReferenceEquals(x.Item,y.Item)).All(same=>same);

    internal static bool SameObservation(RemoteInventoryFrame a,RemoteInventoryFrame b)
        =>SameReferences(a,b)&&a.Slots.Zip(b.Slots,(x,y)=>x.Observation==y.Observation).All(same=>same);

    internal RemoteInventoryView? Observe(long actor,string saveId,long coreRevision,
        IReadOnlyList<RemoteInventoryFrame>? frames,Func<string,TrackedMaterial?> find)
    {
        RemoteInventoryView? Reject(){InvalidateAll();return null;}
        if(frames==null||frames.Count is <1 or >MaxPlayers||coreRevision<0||
            string.IsNullOrWhiteSpace(saveId))return Reject();
        // 存档会话变化时旧观察版本不得迁移；新会话重新建立视图修订。
        if(observedSaveId!=saveId){states.Clear();observedSaveId=saveId;}
        var actors=new HashSet<long>();
        var farmers=new HashSet<object>(ReferenceEqualityComparer.Instance);
        var inventories=new HashSet<object>(ReferenceEqualityComparer.Instance);
        var items=new HashSet<object>(ReferenceEqualityComparer.Instance);
        var all=new List<ObservedInventorySlot>();
        foreach(var frame in frames)
        {
            if(frame==null||frame.Farmer==null||frame.Inventory==null||frame.Location==null||
                !actors.Add(frame.Actor)||!farmers.Add(frame.Farmer)||!inventories.Add(frame.Inventory)||
                frame.Slots==null||frame.Slots.Count is <1 or >RemoteInventoryView.MaxSlots)return Reject();
            for(int i=0;i<frame.Slots.Count;i++)
            {
                var slot=frame.Slots[i];
                if(slot==null)return Reject();
                if(slot.Item==null)
                {
                    if(slot.Observation!=null)return Reject();
                    continue;
                }
                var observed=slot.Observation;
                if(!items.Add(slot.Item)||observed==null||observed.Quantity<=0||
                    string.IsNullOrWhiteSpace(observed.PhysicalFingerprint)||
                    observed.Address!=new InventoryAddress(adapterId,ContainerId(frame.Actor),
                        i.ToString(CultureInfo.InvariantCulture)))return Reject();
                all.Add(observed);
            }
        }
        // 跨当前所有在线背包去重；局部观察不能证明未加载库存、游标或容器中的全局唯一性。
        if(!actors.Contains(actor)||InventoryScan.Scan(adapterId,0,saveId,all,find).Snapshot==null)
            return Reject();
        foreach(var pair in states)
            if(!actors.Contains(pair.Key))pair.Value.Invalidate();
        var own=frames.Single(f=>f.Actor==actor);
        if(!states.TryGetValue(actor,out var state))
        {
            // 不淘汰后重新使用旧观察修订；达到会话容量即拒绝新观察者。
            if(states.Count>=MaxPlayers)return Reject();
            states.Add(actor,state=new PlayerState(adapterId,actor));
        }
        state.Update(own);
        var scan=state.Tracker.Refresh(saveId,find);
        if(scan.Snapshot==null)return Reject();
        var materials=scan.Snapshot.Slots.Select(s=>{
            int index=int.Parse(s.Address.SlotId,CultureInfo.InvariantCulture);
            return new RemoteMaterialView(index,s.MaterialId,s.Quantity,own.Slots[index].Observation!.PhysicalFingerprint!);
        }).OrderBy(m=>m.Index).ToArray();
        var view=new RemoteInventoryView(coreRevision,scan.Snapshot.Revision,checked(++state.ViewRevision),
            Array.AsReadOnly(materials));
        return view.Valid()?view:Reject();
    }
}
