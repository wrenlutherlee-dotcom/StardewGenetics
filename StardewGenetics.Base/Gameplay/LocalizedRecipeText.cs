namespace StardewGenetics.Base;

/// <summary>
/// 数据资产中延迟本地化文本的稳定标记格式与解析纯逻辑。
/// 游戏在消费 Data/Objects、Data/BigCraftables、Data/CraftingRecipes 的可标记文本时才解析，
/// 避免在资产编辑阶段把启动时的临时语言固化进缓存资产。
/// </summary>
internal static class LocalizedRecipeText
{
    internal const string TokenName="StardewGenetics.Base_LocalizedText";
    private const char EscapedSpace='\u00a0';

    /// <summary>生成延迟解析的本地化标记；回退文本为空时使用键本身。</summary>
    internal static string Token(string key,string? fallback)
    {
        if(string.IsNullOrWhiteSpace(key))return string.Empty;
        string normalizedKey=key.Trim();
        string normalizedFallback=string.IsNullOrWhiteSpace(fallback)?normalizedKey:fallback!.Trim();
        string escapedFallback=normalizedFallback
            .Replace('[',' ').Replace(']',' ').Replace(' ',EscapedSpace);
        return "["+TokenName+" "+normalizedKey+" "+escapedFallback+"]";
    }

    /// <summary>
    /// 解析标记参数：query[1] 为翻译键，query[2] 为可选回退文本；
    /// 翻译缺失、空白或仍为键本身时返回回退文本，不抛出异常。
    /// </summary>
    internal static bool TryResolve(string[]? query,Func<string,string?>? translate,out string replacement)
    {
        replacement=string.Empty;
        if(query==null||query.Length<2||string.IsNullOrWhiteSpace(query[1]))return false;
        string key=query[1].Trim();
        string fallback=query.Length>2&&!string.IsNullOrWhiteSpace(query[2])?query[2]:key;
        string? value=null;
        try{value=translate?.Invoke(key);}
        catch(Exception){value=null;}
        replacement=string.IsNullOrWhiteSpace(value)||
            string.Equals(value,key,StringComparison.Ordinal)||
            value!.StartsWith("(no translation:",StringComparison.Ordinal)
            ?fallback
            :value!;
        return true;
    }
}
