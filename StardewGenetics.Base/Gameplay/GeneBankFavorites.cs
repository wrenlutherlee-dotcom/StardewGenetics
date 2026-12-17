using System.Text.Json;

namespace StardewGenetics.Base;

/// <summary>玩家个人收藏状态：按存档级玩家身份隔离，仅引用种质库记录标识，不代表材料所有权或副本。</summary>
internal sealed class GeneBankFavoritesState
{
    internal const int CurrentVersion=1;
    internal const int MaximumPlayers=32;
    internal const int MaximumFavoritesPerPlayer=10_000;

    internal int Version {get;set;}=CurrentVersion;
    internal Dictionary<string,List<string>> Players {get;set;}=new(StringComparer.Ordinal);

    internal IReadOnlyList<string> ForPlayer(string playerId)=>
        !string.IsNullOrWhiteSpace(playerId)&&Players.TryGetValue(playerId,out var ids)
            ?ids.ToArray()
            :Array.Empty<string>();

    internal bool Contains(string playerId,string recordId)=>
        !string.IsNullOrWhiteSpace(playerId)&&!string.IsNullOrWhiteSpace(recordId)&&
        Players.TryGetValue(playerId,out var ids)&&ids.Contains(recordId,StringComparer.Ordinal);

    /// <summary>切换个人收藏；返回 true 表示已添加，false 表示已取消。</summary>
    internal bool Toggle(string playerId,string recordId)
    {
        if(!GeneBankFavoritesCodec.ValidId(playerId)||!GeneBankFavoritesCodec.ValidId(recordId))
            throw new ArgumentException("Invalid favorite player or record id.");
        if(!Players.TryGetValue(playerId,out var ids))
        {
            ids=new List<string>();
            Players[playerId]=ids;
        }
        int index=ids.FindIndex(id=>string.Equals(id,recordId,StringComparison.Ordinal));
        if(index>=0)
        {
            ids.RemoveAt(index);
            if(ids.Count==0)Players.Remove(playerId);
            return false;
        }
        if(ids.Count>=MaximumFavoritesPerPlayer)
            throw new InvalidOperationException("Favorite limit reached.");
        ids.Add(recordId);
        ids.Sort(StringComparer.Ordinal);
        return true;
    }

    internal bool Remove(string playerId,string recordId)
    {
        if(!Players.TryGetValue(playerId,out var ids))return false;
        bool removed=ids.Remove(recordId);
        if(ids.Count==0)Players.Remove(playerId);
        return removed;
    }

    /// <summary>清除已不存在的记录引用；仅在玩家明确请求维护收藏时调用。</summary>
    internal int PruneMissing(string playerId,IReadOnlySet<string> validRecordIds)
    {
        if(!Players.TryGetValue(playerId,out var ids))return 0;
        int removed=ids.RemoveAll(id=>!validRecordIds.Contains(id));
        if(ids.Count==0)Players.Remove(playerId);
        return removed;
    }

    internal void PruneMissingForAllPlayers(IReadOnlySet<string> validRecordIds)
    {
        foreach(var id in Players.Keys.ToArray())PruneMissing(id,validRecordIds);
    }
}

/// <summary>个人收藏存档格式：版本化与严格校验，损坏或未知版本拒绝且不静默覆盖。</summary>
internal static class GeneBankFavoritesCodec
{
    internal const int MaximumJsonLength=2_000_000;

    private sealed class Dto
    {
        public int Version {get;set;}
        public Dictionary<string,List<string>>? Players {get;set;}
    }

    internal static bool ValidId(string? value)
    {
        if(string.IsNullOrWhiteSpace(value)||value.Length>256||value.Trim().Length!=value.Length)
            return false;
        foreach(char c in value)
            if(char.IsControl(c)||char.IsWhiteSpace(c))return false;
        return true;
    }

    internal static string Encode(GeneBankFavoritesState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        if(!Valid(state))throw new InvalidOperationException("Invalid gene bank favorites state.");
        var normalized=new Dto
        {
            Version=GeneBankFavoritesState.CurrentVersion,
            Players=state.Players.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
                .ToDictionary(pair=>pair.Key,
                    pair=>pair.Value.Distinct(StringComparer.Ordinal).OrderBy(id=>id,StringComparer.Ordinal).ToList(),
                    StringComparer.Ordinal)
        };
        return JsonSerializer.Serialize(normalized);
    }

    internal static bool TryDecode(string? json,out GeneBankFavoritesState? state)
    {
        state=null;
        if(string.IsNullOrWhiteSpace(json)||json.Length>MaximumJsonLength)return false;
        Dto? dto;
        try{dto=JsonSerializer.Deserialize<Dto>(json);}
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        if(dto==null||dto.Version!=GeneBankFavoritesState.CurrentVersion||dto.Players==null)return false;
        var candidate=new GeneBankFavoritesState
        {
            Version=dto.Version,
            Players=dto.Players.ToDictionary(pair=>pair.Key,
                pair=>pair.Value?.ToList()??new List<string>(),StringComparer.Ordinal)
        };
        if(!Valid(candidate))return false;
        candidate.Players=candidate.Players.OrderBy(pair=>pair.Key,StringComparer.Ordinal)
            .ToDictionary(pair=>pair.Key,
                pair=>pair.Value.Distinct(StringComparer.Ordinal).OrderBy(id=>id,StringComparer.Ordinal).ToList(),
                StringComparer.Ordinal);
        state=candidate;
        return true;
    }

    internal static bool Valid(GeneBankFavoritesState? state)
    {
        if(state==null||state.Version!=GeneBankFavoritesState.CurrentVersion||state.Players==null||
            state.Players.Count>GeneBankFavoritesState.MaximumPlayers)return false;
        foreach(var pair in state.Players)
        {
            if(!ValidId(pair.Key)||pair.Value==null||
                pair.Value.Count>GeneBankFavoritesState.MaximumFavoritesPerPlayer||
                pair.Value.Any(id=>!ValidId(id))||
                pair.Value.Distinct(StringComparer.Ordinal).Count()!=pair.Value.Count)return false;
        }
        return true;
    }
}
