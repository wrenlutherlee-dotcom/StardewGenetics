using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Host;

/// <summary>客机发起的规范拆分意图；只含槽位、数量与预期前态约束，不含材料身份或候选规则。
/// 规范化内容为固定字段顺序的 UTF-8 JSON，SHA-256 与其原文载荷一致。</summary>
internal sealed record RemoteSplitRequest(int SourceIndex,int TargetIndex,int Quantity,
    string ExpectedSourceBinding,int ExpectedSourceQuantity,string ExpectedSourceFingerprint)
{
    internal bool Valid()
    {
        if(SourceIndex<0||SourceIndex>=RemoteInventoryView.MaxSlots||
            TargetIndex<0||TargetIndex>=RemoteInventoryView.MaxSlots||SourceIndex==TargetIndex||
            Quantity<=0||ExpectedSourceQuantity<=Quantity||
            ExpectedSourceQuantity>RemoteSlotExpectation.MaxStack||
            !HostInventoryAuthorization.ValidText(ExpectedSourceBinding,RemoteSlotExpectation.MaxBindingBytes)||
            !MaterialBindingCodec.TryDecode(ExpectedSourceBinding,out var binding)||
            binding==null||MaterialBindingCodec.Encode(binding)!=ExpectedSourceBinding||
            !RemoteSlotExpectation.IsFingerprint(ExpectedSourceFingerprint))return false;
        return true;
    }

    private byte[] CanonicalBytes()
    {
        if(!Valid())throw new InvalidOperationException("Invalid split request.");
        return JsonSerializer.SerializeToUtf8Bytes(new
        {
            SourceIndex,TargetIndex,Quantity,ExpectedSourceBinding,ExpectedSourceQuantity,
            ExpectedSourceFingerprint
        });
    }

    /// <summary>规范化请求内容的 SHA-256 十六进制摘要；同一内容稳定，任一请求字段变化均改变摘要。</summary>
    internal string? ContentHash()
        =>Valid()?Convert.ToHexString(SHA256.HashData(CanonicalBytes())):null;

    internal string? Encode()
    {
        if(!Valid())return null;
        string raw=Encoding.UTF8.GetString(CanonicalBytes());
        return Encoding.UTF8.GetByteCount(raw)<=RemoteInventoryView.MaxPayloadBytes?raw:null;
    }

    internal static RemoteSplitRequest? Decode(string raw)
    {
        if(string.IsNullOrEmpty(raw)||Encoding.UTF8.GetByteCount(raw)>RemoteInventoryView.MaxPayloadBytes)return null;
        try
        {
            var value=JsonSerializer.Deserialize<RemoteSplitRequest>(raw);
            return value!=null&&value.Valid()&&value.Encode()==raw?value:null;
        }
        catch(JsonException){return null;}
        catch(NotSupportedException){return null;}
    }

    /// <summary>从 Host 规范拆分计划还原等价请求，用于在未显式携带请求摘要的内部入口绑定内容。</summary>
    internal static RemoteSplitRequest? FromPlan(RemoteSplitPlan? plan)
    {
        if(plan==null||plan.SourceBefore.Binding==null||plan.SourceBefore.Fingerprint==null||
            plan.SourceBefore.Quantity<=0||plan.OutputQuantity<=0)return null;
        var request=new RemoteSplitRequest(plan.SourceIndex,plan.TargetIndex,plan.OutputQuantity,
            plan.SourceBefore.Binding,plan.SourceBefore.Quantity,plan.SourceBefore.Fingerprint);
        return request.Valid()?request:null;
    }

    internal static string? ContentHashOf(RemoteSplitPlan? plan)=>FromPlan(plan)?.ContentHash();
}

/// <summary>Host 授权的规范拆分结构；来源槽减量且保留原实体，目标空槽获得 Host 授权的独立新身份。</summary>
internal sealed record RemoteSplitPlan(int SourceIndex,int TargetIndex,int OutputQuantity,
    RemoteSlotExpectation SourceBefore,RemoteSlotExpectation SourceAfter,
    RemoteSlotExpectation TargetBefore,RemoteSlotExpectation TargetAfter);

/// <summary>解析并严格验证授权是否符合唯一的规范拆分形态。</summary>
internal static class RemoteSplitPlanRules
{
    internal static bool TryParse(HostInventoryAuthorization? authorization,out RemoteSplitPlan? plan)
    {
        plan=null;
        if(authorization==null||!authorization.Valid()||
            authorization.Operation!=HostRemoteTransactionOperations.Split||
            authorization.Before.Count!=2||authorization.After.Count!=2)return false;
        var before=authorization.Before;
        var after=authorization.After;
        if(before[0].Index!=after[0].Index||before[1].Index!=after[1].Index||
            before[0].Index==before[1].Index)return false;
        bool firstSource=before[0].Quantity>0;
        bool secondSource=before[1].Quantity>0;
        if(firstSource==secondSource)return false;
        var sourceBefore=firstSource?before[0]:before[1];
        var sourceAfter=firstSource?after[0]:after[1];
        var targetBefore=firstSource?before[1]:before[0];
        var targetAfter=firstSource?after[1]:after[0];
        if(sourceBefore.Quantity<=0||sourceBefore.Binding==null||sourceBefore.Fingerprint==null||
            !RemoteSlotExpectation.IsFingerprint(sourceBefore.StableFingerprint)||
            sourceAfter.Binding!=sourceBefore.Binding||
            sourceAfter.Fingerprint!=sourceBefore.Fingerprint||
            sourceAfter.StableFingerprint!=sourceBefore.StableFingerprint||
            sourceAfter.Quantity<=0||sourceAfter.Quantity>=sourceBefore.Quantity)return false;
        if(targetBefore.Quantity!=0||targetBefore.Binding!=null||targetBefore.Fingerprint!=null||
            targetBefore.StableFingerprint!=null||
            targetAfter.Quantity!=sourceBefore.Quantity-sourceAfter.Quantity||
            targetAfter.Binding==null||targetAfter.Fingerprint!=null||
            targetAfter.StableFingerprint!=sourceBefore.StableFingerprint)return false;
        if(!MaterialBindingCodec.TryDecode(sourceBefore.Binding,out var sourceBinding)||sourceBinding==null||
            !MaterialBindingCodec.TryDecode(targetAfter.Binding,out var targetBinding)||targetBinding==null||
            MaterialBindingCodec.Encode(sourceBinding)!=sourceBefore.Binding||
            MaterialBindingCodec.Encode(targetBinding)!=targetAfter.Binding||
            sourceBinding.SaveId!=targetBinding.SaveId||
            sourceBinding.MaterialId==targetBinding.MaterialId)return false;
        plan=new RemoteSplitPlan(sourceBefore.Index,targetBefore.Index,targetAfter.Quantity,
            sourceBefore,sourceAfter,targetBefore,targetAfter);
        return true;
    }

    internal static bool MatchesRequest(RemoteSplitPlan plan,RemoteSplitRequest request)
        =>plan!=null&&request!=null&&request.Valid()&&
            plan.SourceIndex==request.SourceIndex&&plan.TargetIndex==request.TargetIndex&&
            plan.OutputQuantity==request.Quantity&&
            plan.SourceBefore.Binding==request.ExpectedSourceBinding&&
            plan.SourceBefore.Quantity==request.ExpectedSourceQuantity&&
            plan.SourceBefore.Fingerprint==request.ExpectedSourceFingerprint;
}

/// <summary>所属客机真实背包槽位的最小抽象；实现负责把访问限定在本机玩家实际库存。</summary>
internal interface IRemoteSplitSlotStore<TItem> where TItem:class
{
    bool SessionValid();
    bool InRange(int index);
    TItem? Read(int index);
    void Write(int index,TItem? item);
    bool IsSupportedSource(TItem item);
    bool IsSameItemType(TItem left,TItem right);
    bool IsOnlyAt(TItem item,int index);
    bool IsDetached(TItem item);
    int Quantity(TItem item);
    void SetQuantity(TItem item,int quantity);
    string? Binding(TItem item);
    void SetBinding(TItem item,string? binding);
    string Fingerprint(TItem item);
    string StableFingerprint(TItem item);
    TItem? CloneOne(TItem source);
}

/// <summary>
/// 受控客机拆分执行器：只接受 Host 授权的规范拆分，重新核对真实槽位、类型、绑定、数量与指纹，
/// 保留原实体并创建继承原版属性、绑定 Host 新身份的新物品，复用逆序补偿处理部分失败。
/// </summary>
internal static class HostRemoteSplitExecution
{
    internal static RemoteExecutionOutcome Execute<TItem>(HostInventoryAuthorization? authorization,long localActor,
        IRemoteSplitSlotStore<TItem>? slots) where TItem:class
    {
        if(authorization==null||slots==null||localActor<=0||
            !authorization.Valid()||authorization.Operation!=HostRemoteTransactionOperations.Split||
            authorization.Actor!=localActor||!RemoteSplitPlanRules.TryParse(authorization,out var plan)||
            plan==null)return RemoteExecutionOutcome.NotExecuted();
        try
        {
            if(!slots.SessionValid()||!slots.InRange(plan.SourceIndex)||!slots.InRange(plan.TargetIndex))
                return RemoteExecutionOutcome.NotExecuted();
            var source=slots.Read(plan.SourceIndex);
            var target=slots.Read(plan.TargetIndex);
            if(source==null||target!=null||ReferenceEquals(source,target)||
                !slots.IsSupportedSource(source)||!slots.IsOnlyAt(source,plan.SourceIndex)||
                slots.Quantity(source)!=plan.SourceBefore.Quantity||
                slots.Binding(source)!=plan.SourceBefore.Binding||
                slots.Fingerprint(source)!=plan.SourceBefore.Fingerprint)return RemoteExecutionOutcome.NotExecuted();
            string sourceStable=slots.StableFingerprint(source);
            if(string.IsNullOrEmpty(sourceStable)||sourceStable!=plan.SourceBefore.StableFingerprint)
                return RemoteExecutionOutcome.NotExecuted();
            var clone=slots.CloneOne(source);
            if(clone==null||ReferenceEquals(clone,source)||!slots.IsSupportedSource(clone)||
                !slots.IsSameItemType(source,clone)||!slots.IsDetached(clone)||
                slots.StableFingerprint(clone)!=sourceStable)return RemoteExecutionOutcome.NotExecuted();
            slots.SetQuantity(clone,plan.TargetAfter.Quantity);
            slots.SetBinding(clone,null);
            slots.SetBinding(clone,plan.TargetAfter.Binding);
            if(slots.Quantity(clone)!=plan.TargetAfter.Quantity||
                slots.Binding(clone)!=plan.TargetAfter.Binding||
                slots.StableFingerprint(clone)!=plan.TargetAfter.StableFingerprint||
                slots.StableFingerprint(clone)!=sourceStable||
                string.IsNullOrEmpty(slots.Fingerprint(clone))||
                slots.Fingerprint(clone)==plan.SourceBefore.Fingerprint||
                !slots.IsDetached(clone))return RemoteExecutionOutcome.NotExecuted();

            IReadOnlyList<RemoteSlotExpectation>? final=null;
            bool SessionOk()=>slots.SessionValid()&&slots.InRange(plan.SourceIndex)&&slots.InRange(plan.TargetIndex);
            bool SourceAvailable()=>SessionOk()&&ReferenceEquals(slots.Read(plan.SourceIndex),source)&&
                slots.IsOnlyAt(source,plan.SourceIndex)&&slots.StableFingerprint(source)==sourceStable;
            var beforeState=(Quantity:plan.SourceBefore.Quantity,Binding:plan.SourceBefore.Binding);
            var afterState=(Quantity:plan.SourceAfter.Quantity,Binding:plan.SourceAfter.Binding);
            var sourceMutation=HostSlotMutationBatch.CreateStateMutation<(int Quantity,string? Binding)>(
                SourceAvailable,
                ()=>(slots.Quantity(source),slots.Binding(source)),
                state=>{
                    if(slots.Quantity(source)!=state.Quantity)slots.SetQuantity(source,state.Quantity);
                    if(slots.Binding(source)!=state.Binding)slots.SetBinding(source,state.Binding);
                },beforeState,afterState);
            bool MatchesTarget(TItem item)=>slots.Quantity(item)==plan.TargetAfter.Quantity&&
                slots.Binding(item)==plan.TargetAfter.Binding&&
                slots.StableFingerprint(item)==plan.TargetAfter.StableFingerprint;
            var targetWrite=new HostExactEmptySlotWrite<TItem>(clone,
                SessionOk,
                ()=>slots.Read(plan.TargetIndex),
                value=>slots.Write(plan.TargetIndex,value),
                MatchesTarget,
                ()=>slots.IsDetached(clone));
            if(!targetWrite.IsReady())return RemoteExecutionOutcome.NotExecuted();

            RemoteSlotExpectation ReadActual(int index)
            {
                var item=slots.Read(index);
                if(item==null)return new(index,null,0,null);
                string? binding=slots.Binding(item);
                string fingerprint=slots.Fingerprint(item);
                string stable=slots.StableFingerprint(item);
                return new(index,binding,slots.Quantity(item),
                    string.IsNullOrEmpty(fingerprint)?null:fingerprint,
                    string.IsNullOrEmpty(stable)?null:stable);
            }
            var indices=new[]{plan.SourceIndex,plan.TargetIndex}.OrderBy(i=>i).ToArray();
            var verify=new HostSlotMutation(
                ()=>{
                    if(!SessionOk()||!ReferenceEquals(slots.Read(plan.SourceIndex),source)||
                        !ReferenceEquals(slots.Read(plan.TargetIndex),clone))return false;
                    var observed=indices.Select(ReadActual).ToArray();
                    if(!RemoteSlotExpectationRules.MatchesAfter(authorization,observed))return false;
                    final=Array.AsReadOnly(observed);
                    return true;
                },
                ()=>true);
            var status=HostSlotMutationBatch.Apply(new[]{sourceMutation,targetWrite.Mutation,verify});
            if(status==PlayerSlotWriteStatus.Applied&&final!=null)
                return RemoteExecutionOutcome.Executed(final);
            if(status==PlayerSlotWriteStatus.Rejected)
            {
                // 只有从真实物理槽位重新证明前态已恢复，才能报告未执行。
                try
                {
                    var restored=indices.Select(ReadActual).ToArray();
                    if(RemoteSlotExpectationRules.MatchesBefore(authorization,restored))
                        return RemoteExecutionOutcome.NotExecuted();
                }
                catch
                {
                    return RemoteExecutionOutcome.Indeterminate();
                }
            }
            return RemoteExecutionOutcome.Indeterminate();
        }
        catch
        {
            // 可证明未触碰库存之前出现的异常属于未执行；其余情况由上层隔离，不能虚报成功。
            return RemoteExecutionOutcome.Indeterminate();
        }
    }
}
