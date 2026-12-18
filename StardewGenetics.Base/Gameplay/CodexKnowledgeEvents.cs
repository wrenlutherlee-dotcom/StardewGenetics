using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Base;

/// <summary>
/// 正常玩法遗传知识获取入口：仅复用既有观察与克隆继承逻辑，消耗/收获/繁殖事件中不新增检测、
/// 不自动写入完整掌握结论、不记录科研贡献或经验。有性繁殖子代不继承亲本掌握结论。
/// </summary>
internal static class CodexKnowledgeEvents
{
    internal const int MaximumPayloadLength=1_000_000;
    internal const string NurseryEventType="core.breeding.nursery";
    internal const string BreedingStartEventType="core.breeding.start";
    internal const string GeneBankDepositEventType="core.gene_bank.deposit";
    internal const string GeneBankWithdrawEventType="core.gene_bank.withdraw";
    internal const string GeneBankMergeEventType="core.gene_bank.merge";

    /// <summary>
    /// 处理一条已提交的宿主/核心事件；仅当会话为主机可写状态且事件合法时才会修改图鉴知识。
    /// 返回是否实际产生了知识变化。
    /// </summary>
    internal static bool Process(CodexSession? session,GeneticsCatalog? catalog,IGeneticsQuery? query,
        Func<string?,TrackedMaterial?>? findMaterial,string? eventType,string? subjectId,string? payload)
    {
        if(session==null||catalog==null||query==null||findMaterial==null||
            string.IsNullOrWhiteSpace(eventType)||string.IsNullOrWhiteSpace(subjectId)||
            string.IsNullOrWhiteSpace(payload)||payload.Length>MaximumPayloadLength)return false;
        if(!session.CanWriteSharedState)return false;
        try
        {
            switch(eventType)
            {
                case GeneticEventTypes.Planting:
                    return ProcessPlanting(session,catalog,query,findMaterial,subjectId,payload);
                case GeneticEventTypes.Maturity:
                    return Observe(session,findMaterial(subjectId),catalog,query);
                case GeneticEventTypes.ClonalPropagated:
                    return ProcessClonal(session,catalog,query,findMaterial,subjectId,payload);
                case GeneticEventTypes.Harvest:
                    return ProcessHarvest(session,catalog,query,findMaterial,subjectId,payload);
                case GeneticEventTypes.BatchSplit:
                case GeneticEventTypes.BatchMerge:
                    return ProcessEquivalentRekey(session,catalog,query,findMaterial,subjectId,payload);
                case NurseryEventType:
                    return ProcessNursery(session,catalog,query,findMaterial,subjectId,payload);
                case GeneBankDepositEventType:
                case GeneBankWithdrawEventType:
                case GeneBankMergeEventType:
                    return ProcessGeneBank(session,catalog,query,findMaterial,subjectId,payload);
                case BreedingStartEventType:
                    // 人工有性繁殖批次的子代为新的有性结果，不继承亲本掌握结论，也不在批次创建时自动掌握。
                    return false;
                default:
                    return false;
            }
        }
        catch(Exception)
        {
            return false;
        }
    }

    private static bool ProcessPlanting(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload)
    {
        var material=findMaterial(subjectId);
        bool changed=Observe(session,material,catalog,query);
        if(material!=null&&TryParseParentMaterialIds(payload,out var parents))
        {
            foreach(var parentId in parents)
            {
                if(string.Equals(parentId,subjectId,StringComparison.Ordinal))continue;
                if(InheritClone(session,parentId,subjectId,material,catalog,query))changed=true;
            }
        }
        return changed;
    }

    private static bool ProcessEquivalentRekey(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload)
    {
        var material=findMaterial(subjectId);
        if(material==null||!TryParseParentMaterialIds(payload,out var parents))return false;
        bool changed=Observe(session,material,catalog,query);
        foreach(var parentId in parents)
        {
            if(string.Equals(parentId,subjectId,StringComparison.Ordinal))continue;
            if(InheritClone(session,parentId,subjectId,material,catalog,query))changed=true;
        }
        return changed;
    }

    private static bool ProcessGeneBank(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload)
    {
        if(!TryParseGeneBankTarget(payload,subjectId,out var targetId,out var parents))return false;
        var material=findMaterial(targetId);
        if(material==null)return false;
        bool changed=Observe(session,material,catalog,query);
        foreach(var parentId in parents)
        {
            if(string.Equals(parentId,targetId,StringComparison.Ordinal))continue;
            if(InheritClone(session,parentId,targetId,material,catalog,query))changed=true;
        }
        return changed;
    }

    private static bool ProcessClonal(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload)
    {
        if(!TryParseClonalPayload(payload,subjectId,out var parentId))return false;
        var child=findMaterial(subjectId);
        bool changed=InheritClone(session,parentId,subjectId,child,catalog,query);
        if(Observe(session,child,catalog,query))changed=true;
        return changed;
    }

    private static bool ProcessHarvest(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload)
    {
        if(!TryParseHarvestPayload(subjectId,payload,out var outputs,out var sexualOffspringId))
            return false;
        bool changed=false;
        foreach(var outputId in outputs)
        {
            var material=findMaterial(outputId);
            if(material==null)continue;
            if(string.Equals(outputId,sexualOffspringId,StringComparison.Ordinal))
            {
                // 有性繁殖子代即使与亲本基因型恰好相同也不继承掌握结论。
                _=session.InheritSexualOffspringDetection(subjectId,outputId,material,catalog,query);
            }
            else if(InheritClone(session,subjectId,outputId,material,catalog,query))
            {
                changed=true;
            }
            if(Observe(session,material,catalog,query))changed=true;
        }
        return changed;
    }

    private static bool ProcessNursery(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload)
    {
        if(!TryParseNurseryPayload(payload,subjectId,out var sourceId,out var outputs))return false;
        bool changed=false;
        foreach(var outputId in outputs)
        {
            var material=findMaterial(outputId);
            if(material==null)continue;
            if(InheritClone(session,sourceId,outputId,material,catalog,query))changed=true;
            if(Observe(session,material,catalog,query))changed=true;
        }
        return changed;
    }

    private static bool Observe(CodexSession session,TrackedMaterial? material,GeneticsCatalog catalog,
        IGeneticsQuery query)
    {
        if(material==null)return false;
        return session.ObserveMaterial(material,ObserveMode.Observe,catalog,query)==CodexMutationResult.Applied;
    }

    private static bool InheritClone(CodexSession session,string? parentMaterialId,string cloneMaterialId,
        TrackedMaterial? cloneMaterial,GeneticsCatalog catalog,IGeneticsQuery query)
    {
        if(cloneMaterial==null||string.IsNullOrWhiteSpace(parentMaterialId))return false;
        return session.InheritCloneDetection(parentMaterialId,cloneMaterialId,cloneMaterial,catalog,query)==
            CodexMutationResult.Applied;
    }

    internal static bool TryParseClonalPayload(string? payload,string outputMaterialId,out string? parentMaterialId)
    {
        parentMaterialId=null;
        if(string.IsNullOrWhiteSpace(payload)||string.IsNullOrWhiteSpace(outputMaterialId)||
            payload.Length>MaximumPayloadLength)return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            if(!TryGetPlan(document.RootElement,out var plan))return false;
            if(!TryGetChanges(plan,out var changes))return false;
            foreach(var change in changes.EnumerateArray())
            {
                if(!change.TryGetProperty("Before",out var before)||before.ValueKind!=JsonValueKind.Object)
                    continue;
                string? id=ReadMaterialId(before);
                if(!string.IsNullOrWhiteSpace(id)&&
                    !string.Equals(id,outputMaterialId,StringComparison.Ordinal))
                {
                    parentMaterialId=id;
                    return true;
                }
            }
        }
        catch(JsonException){}
        catch(InvalidOperationException){}
        return false;
    }

    internal static bool TryParseParentMaterialIds(string? payload,out IReadOnlyList<string> parentMaterialIds)
    {
        parentMaterialIds=Array.Empty<string>();
        if(string.IsNullOrWhiteSpace(payload)||payload.Length>MaximumPayloadLength)return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            if(!TryGetPlan(document.RootElement,out var plan))return false;
            if(!TryGetChanges(plan,out var changes))return false;
            var result=new List<string>();
            foreach(var change in changes.EnumerateArray())
            {
                if(change.ValueKind!=JsonValueKind.Object||
                    !change.TryGetProperty("Before",out var before)||before.ValueKind!=JsonValueKind.Object)
                    continue;
                string? id=ReadMaterialId(before);
                if(!string.IsNullOrWhiteSpace(id)&&!result.Contains(id!,StringComparer.Ordinal))
                    result.Add(id!);
            }
            if(result.Count==0)return false;
            parentMaterialIds=result;
            return true;
        }
        catch(JsonException){}
        catch(InvalidOperationException){}
        return false;
    }

    internal static bool TryParseGeneBankTarget(string? payload,string subjectId,out string targetMaterialId,
        out IReadOnlyList<string> parentMaterialIds)
    {
        targetMaterialId=subjectId??string.Empty;
        parentMaterialIds=Array.Empty<string>();
        if(string.IsNullOrWhiteSpace(payload)||payload.Length>MaximumPayloadLength)return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            var root=document.RootElement;
            if(root.ValueKind!=JsonValueKind.Object)return false;
            if(root.TryGetProperty("OutputMaterialId",out var output)&&output.ValueKind==JsonValueKind.String)
            {
                string? value=output.GetString();
                if(!string.IsNullOrWhiteSpace(value))targetMaterialId=value!;
            }
            var parents=new List<string>();
            foreach(var property in new[]{"SourceMaterialId","TargetMaterialId"})
            {
                if(root.TryGetProperty(property,out var parent)&&parent.ValueKind==JsonValueKind.String)
                {
                    string? value=parent.GetString();
                    if(!string.IsNullOrWhiteSpace(value)&&!parents.Contains(value!,StringComparer.Ordinal))
                        parents.Add(value!);
                }
            }
            if(TryGetPlan(root,out var plan)&&TryGetChanges(plan,out var changes))
            {
                foreach(var change in changes.EnumerateArray())
                {
                    if(change.ValueKind!=JsonValueKind.Object||
                        !change.TryGetProperty("Before",out var before)||before.ValueKind!=JsonValueKind.Object)
                        continue;
                    string? id=ReadMaterialId(before);
                    if(!string.IsNullOrWhiteSpace(id)&&!parents.Contains(id!,StringComparer.Ordinal))
                        parents.Add(id!);
                }
            }
            parentMaterialIds=parents;
            return !string.IsNullOrWhiteSpace(targetMaterialId)&&parents.Count>0;
        }
        catch(JsonException){}
        catch(InvalidOperationException){}
        return false;
    }

    internal static bool TryParseHarvestPayload(string plantMaterialId,string? payload,
        out IReadOnlyList<string> outputMaterialIds,out string? sexualOffspringMaterialId)
    {
        outputMaterialIds=Array.Empty<string>();
        sexualOffspringMaterialId=null;
        if(string.IsNullOrWhiteSpace(plantMaterialId)||string.IsNullOrWhiteSpace(payload)||
            payload.Length>MaximumPayloadLength)return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            var root=document.RootElement;
            if(!TryGetPlan(root,out var plan))return false;
            var outputs=ReadOutputMaterialIds(plan);
            if(outputs.Count==0)return false;
            outputMaterialIds=outputs;
            if(root.TryGetProperty("cycle",out var cycleElement)&&
                cycleElement.ValueKind==JsonValueKind.Number&&cycleElement.TryGetInt64(out long cycle)&&
                cycle>=0)
            {
                string offspringId=PollinationOffspringRegistration.MaterialId(plantMaterialId,cycle);
                if(outputs.Contains(offspringId,StringComparer.Ordinal))sexualOffspringMaterialId=offspringId;
            }
            return true;
        }
        catch(JsonException){}
        catch(InvalidOperationException){}
        catch(ArgumentException){}
        catch(OverflowException){}
        return false;
    }

    internal static bool TryParseNurseryPayload(string? payload,string subjectId,out string sourceMaterialId,
        out IReadOnlyList<string> outputMaterialIds)
    {
        sourceMaterialId=subjectId??string.Empty;
        outputMaterialIds=Array.Empty<string>();
        if(string.IsNullOrWhiteSpace(payload)||payload.Length>MaximumPayloadLength)return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            var root=document.RootElement;
            if(root.TryGetProperty("SourceMaterialId",out var source)&&source.ValueKind==JsonValueKind.String)
            {
                string? value=source.GetString();
                if(!string.IsNullOrWhiteSpace(value))sourceMaterialId=value;
            }
            if(!TryGetPlan(root,out var plan))return false;
            var outputs=ReadOutputMaterialIds(plan);
            if(outputs.Count==0)return false;
            outputMaterialIds=outputs;
            return true;
        }
        catch(JsonException){}
        catch(InvalidOperationException){}
        catch(ArgumentException){}
        return false;
    }

    private static bool TryGetPlan(JsonElement root,out JsonElement plan)
    {
        plan=default;
        if(root.ValueKind!=JsonValueKind.Object)return false;
        if(root.TryGetProperty("plan",out plan)&&plan.ValueKind==JsonValueKind.Object)return true;
        if(root.TryGetProperty("Plan",out plan)&&plan.ValueKind==JsonValueKind.Object)return true;
        return false;
    }

    private static bool TryGetChanges(JsonElement plan,out JsonElement changes)
    {
        changes=default;
        return plan.TryGetProperty("Changes",out changes)&&changes.ValueKind==JsonValueKind.Array;
    }

    private static IReadOnlyList<string> ReadOutputMaterialIds(JsonElement plan)
    {
        var result=new List<string>();
        if(!TryGetChanges(plan,out var changes))return result;
        foreach(var change in changes.EnumerateArray())
        {
            if(change.ValueKind!=JsonValueKind.Object)continue;
            if(change.TryGetProperty("Before",out var before)&&before.ValueKind!=JsonValueKind.Null)
                continue;
            if(!change.TryGetProperty("After",out var after)||after.ValueKind!=JsonValueKind.Object)
                continue;
            string? id=ReadMaterialId(after);
            if(!string.IsNullOrWhiteSpace(id)&&!result.Contains(id,StringComparer.Ordinal))result.Add(id!);
        }
        return result;
    }

    private static string? ReadMaterialId(JsonElement slot)
    {
        if(slot.ValueKind!=JsonValueKind.Object||!slot.TryGetProperty("MaterialId",out var value)||
            value.ValueKind!=JsonValueKind.String)return null;
        string? id=value.GetString();
        return string.IsNullOrWhiteSpace(id)?null:id;
    }
}
