using StardewModdingAPI;
using StardewValley;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.History;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Materials;

namespace StardewGenetics.Host;

/// <summary>
/// 实验植株/遗传材料原生堆叠定向诊断（默认关闭）。仅在开发诊断环境通过环境变量
/// STARDEW_GENETICS_STACK_DIAGNOSTICS=1 或 Mod 目录 stack-diagnostics.enabled 标记文件启用；
/// 仅主机主玩家本地交互时输出，按失败位置与涉及材料去重限流，不在普通发布环境默认产生日志。
/// </summary>
internal static class HostStackDiagnostics
{
    private const int MaximumDistinctEntries=96;
    private static bool enabled;
    private static Action<string>? sink;
    private static readonly HashSet<string> Emitted=new(StringComparer.Ordinal);
    private static readonly object Sync=new();

    internal static bool Enabled=>enabled;

    internal static void Configure(string? modDirectory,Action<string>? log)
    {
        sink=log;
        bool marker=false;
        try
        {
            marker=!string.IsNullOrWhiteSpace(modDirectory)&&
                File.Exists(Path.Combine(modDirectory,"stack-diagnostics.enabled"));
        }
        catch(Exception)
        {
            marker=false;
        }
        string? env=null;
        try{env=Environment.GetEnvironmentVariable("STARDEW_GENETICS_STACK_DIAGNOSTICS");}
        catch(Exception){}
        enabled=marker||string.Equals(env,"1",StringComparison.OrdinalIgnoreCase)||
            string.Equals(env,"true",StringComparison.OrdinalIgnoreCase);
    }

    internal static void Reset()
    {
        lock(Sync)Emitted.Clear();
    }

    internal static void Trace(string key,string message)
    {
        if(!enabled||string.IsNullOrWhiteSpace(message))return;
        lock(Sync)
        {
            if(Emitted.Count>=MaximumDistinctEntries)return;
            if(!Emitted.Add(key??string.Empty))return;
        }
        try{sink?.Invoke("StackDiagnostics "+message);}
        catch(Exception){}
    }

    internal static string DescribeItem(Item? item)
    {
        if(item==null)return "<empty>";
        var view=SmapiItemFingerprint.View(item);
        string modData=string.Join(",",view.ModData
            .OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>pair.Key+"="+(pair.Key==HostStackContract.MaterialBindingKey||
                pair.Key==HostStackContract.CarrierBindingKey?"<binding>":pair.Value)));
        return $"type={view.RuntimeType} qid={view.QualifiedItemId} name={view.Name} stack={item.Stack} "+
            $"quality={view.Quality} color={view.Color?.ToString()??"null"} order={view.OrderData} "+
            $"maxStack={view.MaximumStackSize} modData=[{modData}] "+
            $"stableFp={HostStackContract.ComputeFingerprint(view,true)}";
    }

    internal static string DescribePair(Item? source,Item? target,SpeciesBindings? bindings,
        Func<string,TrackedMaterial?>? find,GeneticRecord? sourceRecord,GeneticRecord? targetRecord,
        MergePolicy? policy=null,string? mixedFamilyId=null,MaterialMergeService? merge=null)
    {
        string binding(Item? item)
        {
            if(item==null)return "<empty>";
            var lookup=HostMaterialEntityLookupLogic.ResolveItem(
                item.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)?raw:null,
                item.QualifiedItemId,item.Stack,
                saveId: find==null?"":Constants.SaveFolderName??"",bindings,find);
            return $"status={lookup.Status} role={lookup.Role??"null"} species={lookup.SpeciesId??"null"} "+
                $"material={lookup.MaterialId??"null"}";
        }
        string Fingerprint(Item? item)=>item==null?"<empty>":SmapiItemFingerprint.Compute(item,true);
        string Gameplay(Item? item)
        {
            if(item==null)return "<empty>";
            var pairs=item.modData.Pairs
                .Where(pair=>!HostStackContract.IsTechnicalMetadataKey(pair.Key))
                .OrderBy(pair=>pair.Key,StringComparer.Ordinal)
                .Select(pair=>pair.Key+"="+pair.Value);
            return "["+string.Join(",",pairs)+"]";
        }
        string Lineage(GeneticRecord? record)
        {
            if(record==null)return "<missing>";
            var line=record.Lineage;
            if(line==null)return "none";
            return $"status={line.Status} gen={(line.Generation?.ToString()??"null")} "+
                $"family={line.FamilyId} node={line.NodeId??"null"}";
        }
        string Equivalence()
        {
            if(merge==null||sourceRecord==null||targetRecord==null||policy==null)return "n/a";
            var result=merge.Prepare(sourceRecord,targetRecord,policy.Value,mixedFamilyId);
            return $"allowed={result.Allowed} error={result.Error??"null"}";
        }
        bool nativeCompatible=false;
        try
        {
            if(source!=null&&target!=null)
                nativeCompatible=SmapiBatchHook.WithVanillaCompatibility(()=>target.canStackWith(source));
        }
        catch(Exception){}
        string sourceStable=Fingerprint(source);
        string targetStable=Fingerprint(target);
        return $"source[{DescribeItem(source)} binding{{{binding(source)}}}] "+
            $"target[{DescribeItem(target)} binding{{{binding(target)}}}] "+
            $"nativeCanStackWith={nativeCompatible} stableFpEqual={sourceStable==targetStable} "+
            $"sourceStable={sourceStable} targetStable={targetStable} "+
            $"gameplaySource={Gameplay(source)} gameplayTarget={Gameplay(target)} "+
            $"lineageSource={Lineage(sourceRecord)} lineageTarget={Lineage(targetRecord)} "+
            $"lineageEqual={sourceRecord?.Lineage==targetRecord?.Lineage} "+
            $"genotypeEquivalent={Equivalence()} "+
            $"sourceRecordSpecies={sourceRecord?.Material?.Identity?.SpeciesId??"null"} "+
            $"targetRecordSpecies={targetRecord?.Material?.Identity?.SpeciesId??"null"}";
    }

    internal static string DescribeRecords(Item? source,Item? target,SpeciesBindings? bindings,
        Func<string,TrackedMaterial?>? find)
    {
        GeneticRecord? sourceRecord=null,targetRecord=null;
        if(find!=null)
        {
            if(source!=null&&source.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw)&&
                MaterialBindingCodec.TryDecode(raw,out var binding)&&binding!=null)
                sourceRecord=find(binding.MaterialId)?.Record;
            if(target!=null&&target.modData.TryGetValue(SmapiMaterialBinding.Key,out var raw2)&&
                MaterialBindingCodec.TryDecode(raw2,out var binding2)&&binding2!=null)
                targetRecord=find(binding2.MaterialId)?.Record;
        }
        return DescribePair(source,target,bindings,find,sourceRecord,targetRecord);
    }
}
