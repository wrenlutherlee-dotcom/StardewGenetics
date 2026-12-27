using System.Text.Json;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Events;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;

namespace StardewGenetics.Base;

/// <summary>可信知识事件处理结果：知识是否变化，以及仅由本次新增知识产生的科研事实（不直接发放经验）。</summary>
internal sealed record KnowledgeEventResult(bool Changed,IReadOnlyList<ResearchFact> ResearchFacts)
{
    internal static readonly KnowledgeEventResult Empty=new(false,Array.Empty<ResearchFact>());
}

/// <summary>
/// 正常玩法遗传知识获取入口：仅复用既有观察与克隆继承逻辑，消耗/收获/繁殖事件中不新增检测、
/// 不自动写入完整掌握结论。B5.3 额外返回由本次真实新增知识产生的研究事实，不在此处记录贡献或经验。
/// 有性繁殖子代不继承亲本掌握结论。
/// </summary>
internal static class CodexKnowledgeEvents
{
    internal const int MaximumPayloadLength=1_000_000;
    internal const string NurseryEventType="core.breeding.nursery";
    internal const string BreedingStartEventType="core.breeding.start";
    internal const string GeneBankDepositEventType="core.gene_bank.deposit";
    internal const string GeneBankWithdrawEventType="core.gene_bank.withdraw";
    internal const string GeneBankMergeEventType="core.gene_bank.merge";
    internal const string GameteEngineeringEventType="core.engineering.gamete";

    /// <summary>
    /// 处理一条已提交的宿主/核心事件；仅当会话为主机可写状态且事件合法时才会修改图鉴知识。
    /// 返回是否实际产生了知识变化。
    /// </summary>
    internal static bool Process(CodexSession? session,GeneticsCatalog? catalog,IGeneticsQuery? query,
        Func<string?,TrackedMaterial?>? findMaterial,string? eventType,string? subjectId,string? payload)=>
        ProcessDetailed(session,catalog,query,findMaterial,eventType,subjectId,payload).Changed;

    /// <summary>
    /// 处理一条已提交的宿主/核心事件并返回新增知识事实；无效、只读或客机会话返回空结果。
    /// 科研奖励的归属、去重、递减与结算由上层进度逻辑独立完成。
    /// </summary>
    internal static KnowledgeEventResult ProcessDetailed(CodexSession? session,GeneticsCatalog? catalog,
        IGeneticsQuery? query,Func<string?,TrackedMaterial?>? findMaterial,string? eventType,
        string? subjectId,string? payload)
    {
        if(session==null||catalog==null||query==null||findMaterial==null||
            string.IsNullOrWhiteSpace(eventType)||string.IsNullOrWhiteSpace(subjectId)||
            string.IsNullOrWhiteSpace(payload)||payload.Length>MaximumPayloadLength)return KnowledgeEventResult.Empty;
        if(!session.CanWriteSharedState)return KnowledgeEventResult.Empty;
        try
        {
            var collector=new FactCollector();
            bool changed;
            switch(eventType)
            {
                case GeneticEventTypes.Planting:
                    changed=ProcessPlanting(session,catalog,query,findMaterial,subjectId,payload,collector);
                    break;
                case GeneticEventTypes.Maturity:
                    changed=Observe(session,findMaterial(subjectId),catalog,query,collector);
                    break;
                case GeneticEventTypes.ClonalPropagated:
                    changed=ProcessClonal(session,catalog,query,findMaterial,subjectId,payload,collector);
                    break;
                case GeneticEventTypes.Harvest:
                    changed=ProcessHarvest(session,catalog,query,findMaterial,subjectId,payload,collector);
                    break;
                case GeneticEventTypes.BatchSplit:
                case GeneticEventTypes.BatchMerge:
                    changed=ProcessEquivalentRekey(session,catalog,query,findMaterial,subjectId,payload,collector);
                    break;
                case NurseryEventType:
                    changed=ProcessNursery(session,catalog,query,findMaterial,subjectId,payload,collector);
                    break;
                case GeneBankDepositEventType:
                case GeneBankWithdrawEventType:
                case GeneBankMergeEventType:
                    changed=ProcessGeneBank(session,catalog,query,findMaterial,subjectId,payload,collector);
                    break;
                case BreedingStartEventType:
                    // 人工有性繁殖批次的子代为新的有性结果，不继承亲本掌握结论，也不在批次创建时自动观察。
                    changed=false;
                    break;
                case GameteEngineeringEventType:
                    changed=ProcessGameteEngineering(session,catalog,query,findMaterial,payload,collector);
                    break;
                default:
                    changed=false;
                    break;
            }
            return changed||collector.Count>0?new KnowledgeEventResult(changed,collector.Facts):KnowledgeEventResult.Empty;
        }
        catch(Exception)
        {
            return KnowledgeEventResult.Empty;
        }
    }

    private sealed class FactCollector
    {
        private readonly List<ResearchFact> facts=new();
        private readonly HashSet<string> seen=new(StringComparer.Ordinal);
        internal int Count=>facts.Count;
        internal IReadOnlyList<ResearchFact> Facts=>facts.Count==0?Array.Empty<ResearchFact>():facts.AsReadOnly();

        internal void Add(DiscoveryChange change)
        {
            if(change.SpeciesDiscovered&&!string.IsNullOrWhiteSpace(change.SpeciesId)&&
                !string.IsNullOrWhiteSpace(change.SchemaId))
            {
                AddFact(ResearchKind.Species,ContributionIdentity.SpeciesReference(
                    change.SpeciesId,change.SchemaId,change.SchemaVersion));
            }
            if(!string.IsNullOrWhiteSpace(change.SpeciesId)&&!string.IsNullOrWhiteSpace(change.SchemaId))
            {
                foreach(var effectId in change.TraitsAdded)
                {
                    if(string.IsNullOrWhiteSpace(effectId))continue;
                    AddFact(ResearchKind.Trait,ContributionIdentity.TraitReference(
                        change.SpeciesId,change.SchemaId,change.SchemaVersion,effectId));
                }
            }
        }

        private void AddFact(ResearchKind kind,string factKey)
        {
            string key=((int)kind).ToString(System.Globalization.CultureInfo.InvariantCulture)+"|"+factKey;
            if(seen.Add(key))facts.Add(new ResearchFact(kind,factKey));
        }
    }

    private static bool ProcessPlanting(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload,FactCollector collector)
    {
        var material=findMaterial(subjectId);
        bool changed=Observe(session,material,catalog,query,collector);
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
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload,FactCollector collector)
    {
        var material=findMaterial(subjectId);
        if(material==null||!TryParseParentMaterialIds(payload,out var parents))return false;
        bool changed=Observe(session,material,catalog,query,collector);
        foreach(var parentId in parents)
        {
            if(string.Equals(parentId,subjectId,StringComparison.Ordinal))continue;
            if(InheritClone(session,parentId,subjectId,material,catalog,query))changed=true;
        }
        return changed;
    }

    private static bool ProcessGeneBank(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload,FactCollector collector)
    {
        if(!TryParseGeneBankTarget(payload,subjectId,out var targetId,out var parents))return false;
        var material=findMaterial(targetId);
        if(material==null)return false;
        bool changed=Observe(session,material,catalog,query,collector);
        foreach(var parentId in parents)
        {
            if(string.Equals(parentId,targetId,StringComparison.Ordinal))continue;
            if(InheritClone(session,parentId,targetId,material,catalog,query))changed=true;
        }
        return changed;
    }

    private static bool ProcessClonal(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload,FactCollector collector)
    {
        if(!TryParseClonalPayload(payload,subjectId,out var parentId))return false;
        var child=findMaterial(subjectId);
        bool changed=InheritClone(session,parentId,subjectId,child,catalog,query);
        if(Observe(session,child,catalog,query,collector))changed=true;
        return changed;
    }

    private static bool ProcessHarvest(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload,FactCollector collector)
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
            if(Observe(session,material,catalog,query,collector))changed=true;
        }
        return changed;
    }

    private static bool ProcessNursery(CodexSession session,GeneticsCatalog catalog,IGeneticsQuery query,
        Func<string?,TrackedMaterial?> findMaterial,string subjectId,string payload,FactCollector collector)
    {
        if(!TryParseNurseryPayload(payload,subjectId,out var sourceId,out var outputs))return false;
        bool changed=false;
        foreach(var outputId in outputs)
        {
            var material=findMaterial(outputId);
            if(material==null)continue;
            if(InheritClone(session,sourceId,outputId,material,catalog,query))changed=true;
            if(Observe(session,material,catalog,query,collector))changed=true;
        }
        return changed;
    }

    private static bool ProcessGameteEngineering(CodexSession session,GeneticsCatalog catalog,
        IGeneticsQuery query,Func<string?,TrackedMaterial?> findMaterial,string payload,FactCollector collector)
    {
        if(!TryParseGameteEngineeringOutputIds(payload,out var outputIds))return false;
        bool changed=false;
        foreach(var outputId in outputIds)
            if(Observe(session,findMaterial(outputId),catalog,query,collector))changed=true;
        return changed;
    }

    /// <summary>读取已提交完整配子工程事件的产物身份；只解析当前格式并拒绝空/重复/超量载荷。</summary>
    internal static bool TryParseGameteEngineeringOutputIds(string? payload,out IReadOnlyList<string> outputIds)
    {
        outputIds=Array.Empty<string>();
        if(string.IsNullOrWhiteSpace(payload)||payload.Length>MaximumPayloadLength)return false;
        try
        {
            using var document=JsonDocument.Parse(payload);
            var root=document.RootElement;
            if(root.ValueKind!=JsonValueKind.Object||
                !root.TryGetProperty("Kind",out var kind)||kind.ValueKind!=JsonValueKind.String||
                kind.GetString()!="gamete"||!root.TryGetProperty("Outputs",out var outputs)||
                outputs.ValueKind!=JsonValueKind.Array)return false;
            var list=new List<string>();
            var seen=new HashSet<string>(StringComparer.Ordinal);
            foreach(var output in outputs.EnumerateArray())
            {
                if(list.Count>=64||output.ValueKind!=JsonValueKind.Object||
                    !output.TryGetProperty("MaterialId",out var id)||id.ValueKind!=JsonValueKind.String)
                    return false;
                string? value=id.GetString();
                if(string.IsNullOrWhiteSpace(value)||!seen.Add(value))return false;
                list.Add(value);
            }
            if(list.Count==0)return false;
            outputIds=Array.AsReadOnly(list.ToArray());
            return true;
        }
        catch(JsonException){}
        catch(InvalidOperationException){}
        return false;
    }

    private static bool Observe(CodexSession session,TrackedMaterial? material,GeneticsCatalog catalog,
        IGeneticsQuery query,FactCollector collector)
    {
        if(material==null)return false;
        var result=session.ObserveMaterialTracked(material,ObserveMode.Observe,catalog,query,out var change);
        if(result!=CodexMutationResult.Applied)return false;
        collector.Add(change);
        return true;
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
            bool hasBefore=change.TryGetProperty("Before",out var before)&&before.ValueKind==JsonValueKind.Object;
            if(!change.TryGetProperty("After",out var after)||after.ValueKind!=JsonValueKind.Object)
                continue;
            if(hasBefore&&string.Equals(ReadMaterialId(before),ReadMaterialId(after),StringComparison.Ordinal)&&
                ReadQuantity(after)<=ReadQuantity(before))
                continue;
            string? id=ReadMaterialId(after);
            if(!string.IsNullOrWhiteSpace(id)&&!result.Contains(id,StringComparer.Ordinal))result.Add(id!);
        }
        return result;
    }

    private static int ReadQuantity(JsonElement slot)
    {
        foreach(string name in new[]{"Quantity","quantity"})
        {
            if(slot.TryGetProperty(name,out var value)&&value.ValueKind==JsonValueKind.Number&&
                value.TryGetInt32(out int quantity))return quantity;
        }
        return 0;
    }

    private static string? ReadMaterialId(JsonElement slot)
    {
        if(slot.ValueKind!=JsonValueKind.Object||!slot.TryGetProperty("MaterialId",out var value)||
            value.ValueKind!=JsonValueKind.String)return null;
        string? id=value.GetString();
        return string.IsNullOrWhiteSpace(id)?null:id;
    }
}
