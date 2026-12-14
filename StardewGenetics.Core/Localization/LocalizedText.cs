namespace StardewGenetics.Localization;

/// <summary>由内容所有者解析翻译键；返回 null 表示缺失。核心不依赖游戏语言。</summary>
public interface IGeneticTextResolver
{
    string? Resolve(string ownerId, string key);
}

/// <summary>展示引用独立于遗传定义和规则指纹。</summary>
public sealed record LocalizedText(string OwnerId, string Key, string Fallback)
{
    public string Resolve(IGeneticTextResolver? resolver) =>
        resolver?.Resolve(OwnerId, Key) is { Length: > 0 } value ? value : Fallback;
}
