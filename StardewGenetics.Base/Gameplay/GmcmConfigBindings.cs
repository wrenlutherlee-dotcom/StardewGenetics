namespace StardewGenetics.Base;

/// <summary>可选 GMCM 适配器与纯配置持久化测试共享的字段 ID、难度枚举与本地化键映射。</summary>
internal static class GmcmConfigBindings
{
    internal const string FieldOpenCodexKey="OpenCodexKey";
    internal const string FieldInspectKey="InspectKey";
    internal const string FieldOpenGeneBankKey="OpenGeneBankKey";
    internal const string FieldUprootKey="UprootKey";
    internal const string FieldUprootModifier="UprootModifier";
    internal const string FieldShowGeneticTooltips="ShowGeneticTooltips";
    internal const string FieldShowInspectHints="ShowInspectHints";
    internal const string FieldShowTastingFeedback="ShowTastingFeedback";
    internal const string FieldShowExperienceFeedback="ShowExperienceFeedback";
    internal const string FieldResearchDifficulty="ResearchDifficulty";

    internal static readonly string[] DifficultyValues=
    {
        nameof(ResearchDifficulty.Casual),
        nameof(ResearchDifficulty.Normal),
        nameof(ResearchDifficulty.Hard),
        nameof(ResearchDifficulty.Hardcore)
    };

    internal static readonly string[] LocalPreferenceFieldIds=
    {
        FieldOpenCodexKey,FieldInspectKey,FieldOpenGeneBankKey,FieldUprootKey,FieldUprootModifier,
        FieldShowGeneticTooltips,FieldShowInspectHints,FieldShowTastingFeedback,FieldShowExperienceFeedback
    };

    /// <summary>将科研难度格式化为 GMCM 下拉选项使用的稳定枚举名称。</summary>
    internal static string FormatDifficulty(ResearchDifficulty difficulty)=>
        Enum.IsDefined(typeof(ResearchDifficulty),difficulty)?difficulty.ToString():nameof(ResearchDifficulty.Normal);

    /// <summary>仅接受四个稳定难度名称（忽略大小写）；拒绝数值字符串、空值与未定义值。</summary>
    internal static bool TryParseDifficulty(string? value,out ResearchDifficulty difficulty)
    {
        difficulty=ResearchDifficulty.Normal;
        if(string.IsNullOrWhiteSpace(value))return false;
        string trimmed=value.Trim();
        foreach(string name in DifficultyValues)
        {
            if(!string.Equals(name,trimmed,StringComparison.OrdinalIgnoreCase))continue;
            return Enum.TryParse(name,false,out difficulty)&&Enum.IsDefined(typeof(ResearchDifficulty),difficulty);
        }
        return false;
    }

    /// <summary>科研难度名称的现有 i18n 键（与图鉴/详情共用同一组 difficulty.* 资源）。</summary>
    internal static string DifficultyTranslationKey(ResearchDifficulty difficulty)=>difficulty switch
    {
        ResearchDifficulty.Casual=>"difficulty.casual",
        ResearchDifficulty.Normal=>"difficulty.normal",
        ResearchDifficulty.Hard=>"difficulty.hard",
        ResearchDifficulty.Hardcore=>"difficulty.hardcore",
        _=>"difficulty.normal"
    };
}
