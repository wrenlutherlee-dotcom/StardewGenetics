using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>仅依据完整可信权威快照维护个人收藏；来源不可用、不完整或未同步时绝不清理。</summary>
internal static class GeneBankFavoritesMaintenance
{
    private static bool Collect(IEnumerable<string?> recordIds,out HashSet<string> ids)
    {
        ids=new HashSet<string>(StringComparer.Ordinal);
        if(recordIds==null)return false;
        foreach(var id in recordIds)
        {
            if(!GeneBankFavoritesCodec.ValidId(id)||!ids.Add(id!))return false;
        }
        return true;
    }

    internal static bool TryHostRecordIds(HostGeneBankSnapshot? snapshot,out HashSet<string> ids)
    {
        ids=new HashSet<string>(StringComparer.Ordinal);
        if(snapshot==null||snapshot.Status!=HostGeneBankReadStatus.Available||snapshot.Records==null)
            return false;
        foreach(var record in snapshot.Records)
        {
            if(record==null||!GeneBankFavoritesCodec.ValidId(record.RecordId)||
                !GeneBankFavoritesCodec.ValidId(record.MaterialId)||record.Quantity<=0)return false;
        }
        return Collect(snapshot.Records.Select(record=>record?.RecordId),out ids);
    }

    internal static bool TryGuestRecordIds(GeneBankGuestSession? session,out HashSet<string> ids)
    {
        ids=new HashSet<string>(StringComparer.Ordinal);
        if(session==null||!session.IsSynchronized||session.Records==null)return false;
        return Collect(session.Records.Select(record=>record?.RecordId),out ids);
    }

    /// <summary>从权威主机快照清理当前玩家失效收藏；返回移除数量，仅在真实移除时触发保存回调。</summary>
    internal static int MaintainFromHost(GeneBankFavoritesState? favorites,string? playerId,
        HostGeneBankSnapshot? snapshot,bool writable,Action? onChanged=null)
    {
        if(!writable||favorites==null||!GeneBankFavoritesCodec.ValidId(playerId)||
            !TryHostRecordIds(snapshot,out var ids))return 0;
        int removed=favorites.PruneMissing(playerId!,ids);
        if(removed>0)onChanged?.Invoke();
        return removed;
    }

    /// <summary>从已同步校验的客机共享快照清理当前玩家失效收藏；未同步时绝不清理。</summary>
    internal static int MaintainFromGuest(GeneBankFavoritesState? favorites,string? playerId,
        GeneBankGuestSession? session,bool writable,Action? onChanged=null)
    {
        if(!writable||favorites==null||!GeneBankFavoritesCodec.ValidId(playerId)||
            !TryGuestRecordIds(session,out var ids))return 0;
        int removed=favorites.PruneMissing(playerId!,ids);
        if(removed>0)onChanged?.Invoke();
        return removed;
    }
}
