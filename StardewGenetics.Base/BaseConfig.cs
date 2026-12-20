namespace StardewGenetics.Base;

/// <summary>Base 玩家本地偏好配置；不包含主机权威科研难度或存档玩法状态。</summary>
internal sealed class BaseConfig
{
    internal const string DefaultOpenCodexKey="F7";
    internal const string DefaultInspectKey="LeftShift";
    internal const string DefaultOpenGeneBankKey="F9";
    internal const string DefaultUprootKey="MouseRight";
    internal const string DefaultUprootModifier="LeftShift";

    /// <summary>创建默认玩家偏好配置以支持 SMAPI 配置读写。</summary>
    public BaseConfig(){}

    /// <summary>打开遗传图鉴的主键名称。</summary>
    public string OpenCodexKey {get;set;}=DefaultOpenCodexKey;

    /// <summary>查看悬停物品或指针处植株遗传详情的主键名称。</summary>
    public string InspectKey {get;set;}=DefaultInspectKey;

    /// <summary>打开官方种质资源库的主键名称；默认 F9，避免与图鉴 F7、检视 Shift 冲突。</summary>
    public string OpenGeneBankKey {get;set;}=DefaultOpenGeneBankKey;

    /// <summary>田间取苗的按键名称；默认鼠标右键，与修饰键同时按下生效。</summary>
    public string UprootKey {get;set;}=DefaultUprootKey;

    /// <summary>田间取苗所需的修饰键名称；默认左 Shift。</summary>
    public string UprootModifier {get;set;}=DefaultUprootModifier;

    /// <summary>是否在遗传材料悬停提示中追加遗传信息摘要。</summary>
    public bool ShowGeneticTooltips {get;set;}=true;

    /// <summary>是否在悬停提示中显示详情入口提示。</summary>
    public bool ShowInspectHints {get;set;}=true;

    /// <summary>是否启用开发诊断遗传资源浏览器；默认关闭，避免绕过正式玩法可见性限制。</summary>
    public bool EnableDeveloperDiagnostics {get;set;}=false;

    /// <summary>是否显示首次品鉴非阻塞反馈；关闭后仍正常记录个人与共享品鉴状态。</summary>
    public bool ShowTastingFeedback {get;set;}=true;

    /// <summary>是否显示遗传学经验即时增长提示；关闭后不影响实际经验发放、科研发现、每日实践汇总及技能升级。</summary>
    public bool ShowExperienceFeedback {get;set;}=true;

    /// <summary>每位玩家最多保存的首次品鉴记录数；默认 16384，规范化时夹取到安全硬上限。</summary>
    public int MaxTastingRecordsPerPlayer {get;set;}=TastingContract.DefaultMaxRecordsPerPlayer;

    /// <summary>修正空或非法本地偏好字段，缺失字段恢复默认值。</summary>
    internal void Normalize()
    {
        if(string.IsNullOrWhiteSpace(OpenCodexKey))OpenCodexKey=DefaultOpenCodexKey;
        else OpenCodexKey=OpenCodexKey.Trim();
        if(string.IsNullOrWhiteSpace(InspectKey))InspectKey=DefaultInspectKey;
        else InspectKey=InspectKey.Trim();
        if(string.IsNullOrWhiteSpace(OpenGeneBankKey))OpenGeneBankKey=DefaultOpenGeneBankKey;
        else OpenGeneBankKey=OpenGeneBankKey.Trim();
        if(string.IsNullOrWhiteSpace(UprootKey))UprootKey=DefaultUprootKey;
        else UprootKey=UprootKey.Trim();
        if(string.IsNullOrWhiteSpace(UprootModifier))UprootModifier=DefaultUprootModifier;
        else UprootModifier=UprootModifier.Trim();
        MaxTastingRecordsPerPlayer=MaxTastingRecordsPerPlayer<=0
            ?TastingContract.DefaultMaxRecordsPerPlayer
            :Math.Min(MaxTastingRecordsPerPlayer,TastingContract.HardMaxRecordsPerPlayer);
    }

    /// <summary>
    /// Restore player-adjustable preferences shown in the optional config menu.
    /// Internal safety gates and capacity limits are intentionally left unchanged.
    /// </summary>
    internal void ResetExposedPreferences()
    {
        OpenCodexKey=DefaultOpenCodexKey;
        InspectKey=DefaultInspectKey;
        OpenGeneBankKey=DefaultOpenGeneBankKey;
        UprootKey=DefaultUprootKey;
        UprootModifier=DefaultUprootModifier;
        ShowGeneticTooltips=true;
        ShowInspectHints=true;
        ShowTastingFeedback=true;
        ShowExperienceFeedback=true;
    }
}
