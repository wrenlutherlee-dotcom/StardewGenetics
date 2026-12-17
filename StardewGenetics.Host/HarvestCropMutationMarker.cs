using System.Text.Json;

namespace StardewGenetics.Host;

/// <summary>可逆保存田间 Crop 的再生字段及非事务 ModData。</summary>
internal sealed record HarvestCropStateSnapshot(
    int Version,
    bool FullyGrown,
    int DayOfCurrentPhase,
    int CurrentPhase,
    IReadOnlyList<HarvestCropModDataEntry> ModData);

internal sealed record HarvestCropModDataEntry(string Key,string Value);

/// <summary>
/// 写入 Crop.modData 的收获恢复凭证。
/// Before 是唯一回滚来源；目标再生状态与阶段用于判断实体写入是否完整。
/// </summary>
internal sealed record HarvestCropMutationMarker(
    int Version,
    string SaveId,
    string TransactionId,
    string MaterialId,
    long Cycle,
    HarvestCropStateSnapshot Before,
    bool TargetFullyGrown,
    int TargetDayOfCurrentPhase,
    int TargetCurrentPhase,
    string Phase);

/// <summary>严格验证收获前态快照及可跨存档保存的实体变更凭证。</summary>
internal static class HarvestCropMutationMarkerCodec
{
    internal const string Key="StardewGenetics.Host/harvest-mutation";
    internal const string RemovalKey="StardewGenetics.Host/harvest-removal";
    private const int CurrentVersion=1;

    internal static HarvestCropStateSnapshot Capture(bool fullyGrown,int dayOfCurrentPhase,
        int currentPhase,IEnumerable<KeyValuePair<string,string>> modData)
    {
        ArgumentNullException.ThrowIfNull(modData);
        var entries=modData.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .Select(pair=>new HarvestCropModDataEntry(pair.Key,pair.Value)).ToArray();
        var snapshot=new HarvestCropStateSnapshot(CurrentVersion,fullyGrown,
            dayOfCurrentPhase,currentPhase,Array.AsReadOnly(entries));
        if(!IsValid(snapshot))throw new ArgumentException("Invalid Crop state snapshot.",nameof(modData));
        return snapshot;
    }

    internal static bool IsValid(HarvestCropStateSnapshot? snapshot)
    {
        if(snapshot==null||snapshot.Version!=CurrentVersion||
            snapshot.DayOfCurrentPhase<0||snapshot.CurrentPhase<0||snapshot.ModData==null)
            return false;
        var keys=new HashSet<string>(StringComparer.Ordinal);
        foreach(var entry in snapshot.ModData)
            if(entry==null||string.IsNullOrWhiteSpace(entry.Key)||entry.Value==null||
                !keys.Add(entry.Key)||entry.Key==Key)
                return false;
        return true;
    }

    internal static bool IsValid(HarvestCropMutationMarker? marker)
        =>marker!=null&&marker.Version==CurrentVersion&&
            !string.IsNullOrWhiteSpace(marker.SaveId)&&
            !string.IsNullOrWhiteSpace(marker.TransactionId)&&
            !string.IsNullOrWhiteSpace(marker.MaterialId)&&marker.Cycle>=0&&
            IsValid(marker.Before)&&marker.TargetDayOfCurrentPhase>=0&&
            marker.TargetCurrentPhase>=0&&marker.Phase is "prepared" or "applied";

    internal static string Encode(HarvestCropMutationMarker marker)
    {
        if(!IsValid(marker))throw new ArgumentException("Invalid harvest mutation marker.",nameof(marker));
        return JsonSerializer.Serialize(marker);
    }

    internal static bool TryDecode(string? raw,string saveId,string transactionId,
        string materialId,long cycle,[System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out HarvestCropMutationMarker? marker)
    {
        marker=null;
        if(string.IsNullOrWhiteSpace(raw)||string.IsNullOrWhiteSpace(saveId)||
            string.IsNullOrWhiteSpace(transactionId)||string.IsNullOrWhiteSpace(materialId)||cycle<0)
            return false;
        try
        {
            var decoded=JsonSerializer.Deserialize<HarvestCropMutationMarker>(raw);
            if(!IsValid(decoded)||decoded!.SaveId!=saveId||
                decoded.TransactionId!=transactionId||decoded.MaterialId!=materialId||
                decoded.Cycle!=cycle)return false;
            marker=decoded;
            return true;
        }
        catch(JsonException){return false;}
    }

    internal static string MarkApplied(HarvestCropMutationMarker marker)
    {
        if(!IsValid(marker)||marker.Phase!="prepared")
            throw new InvalidOperationException("Only a prepared harvest marker can be applied.");
        return Encode(marker with {Phase="applied"});
    }

    internal static bool MatchesBefore(HarvestCropMutationMarker marker,
        HarvestCropStateSnapshot? actual)
        =>IsValid(marker)&&IsValid(actual)&&
            marker.Before.FullyGrown==actual!.FullyGrown&&
            marker.Before.DayOfCurrentPhase==actual.DayOfCurrentPhase&&
            marker.Before.CurrentPhase==actual.CurrentPhase&&
            marker.Before.ModData.SequenceEqual(actual.ModData);

    internal static bool MatchesTarget(HarvestCropMutationMarker marker,
        bool fullyGrown,int dayOfCurrentPhase,int currentPhase)
        =>IsValid(marker)&&marker.Phase=="applied"&&
            fullyGrown==marker.TargetFullyGrown&&
            dayOfCurrentPhase==marker.TargetDayOfCurrentPhase&&
            currentPhase==marker.TargetCurrentPhase;
}

internal enum HostHarvestEntityState { Unknown, Before, RemovedCandidate, RegrowthAfter, Ambiguous }

/// <summary>只读分类已验证身份的收获实体，不授权恢复。</summary>
internal static class HostHarvestEntityInspector
{
    internal static HostHarvestEntityState Classify(HarvestCropMutationMarker? marker,
        bool regrows,bool hasCrop,HarvestCropStateSnapshot? actual)
    {
        if(!HarvestCropMutationMarkerCodec.IsValid(marker))return HostHarvestEntityState.Unknown;
        if(!hasCrop)return !regrows&&actual==null
            ?HostHarvestEntityState.RemovedCandidate:HostHarvestEntityState.Unknown;
        if(!HarvestCropMutationMarkerCodec.IsValid(actual))return HostHarvestEntityState.Unknown;
        var before=HarvestCropMutationMarkerCodec.MatchesBefore(marker!,actual);
        var after=regrows&&marker!.Before.ModData.SequenceEqual(actual!.ModData)&&
            HarvestCropMutationMarkerCodec.MatchesTarget(marker with {Phase="applied"},
                actual.FullyGrown,actual.DayOfCurrentPhase,actual.CurrentPhase);
        if(before&&after)return HostHarvestEntityState.Ambiguous;
        if(before)return HostHarvestEntityState.Before;
        return after?HostHarvestEntityState.RegrowthAfter:HostHarvestEntityState.Unknown;
    }
}
