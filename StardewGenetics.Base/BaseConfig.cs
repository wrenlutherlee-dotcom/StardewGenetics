namespace StardewGenetics.Base;

/// <summary>Base 玩家本地偏好配置；不包含主机权威科研难度或存档玩法状态。</summary>
internal sealed class BaseConfig
{
    internal const string DefaultOpenCodexKey="F7";
    internal const string DefaultInspectKey="F8";
    internal const string DefaultOpenGeneBankKey="F9";

    /// <summary>创建默认玩家偏好配置以支持 SMAPI 配置读写。</summary>
    public BaseConfig(){}

    /// <summary>打开遗传图鉴的主键名称。</summary>
    public string OpenCodexKey {get;set;}=DefaultOpenCodexKey;

    /// <summary>查看悬停物品或指针处植株遗传详情的主键名称。</summary>
    public string InspectKey {get;set;}=DefaultInspectKey;

    /// <summary>打开官方种质资源库的主键名称；默认 F9，避免与图鉴 F7、检视 F8 冲突。</summary>
    public string OpenGeneBankKey {get;set;}=DefaultOpenGeneBankKey;

    /// <summary>是否在遗传材料悬停提示中追加遗传信息摘要。</summary>
    public bool ShowGeneticTooltips {get;set;}=true;

    /// <summary>是否在悬停提示中显示详情入口提示。</summary>
    public bool ShowInspectHints {get;set;}=true;

    /// <summary>是否启用开发诊断遗传资源浏览器；默认关闭，避免绕过正式玩法可见性限制。</summary>
    public bool EnableDeveloperDiagnostics {get;set;}=false;

    /// <summary>修正空或非法本地偏好字段，缺失字段恢复默认值。</summary>
    internal void Normalize()
    {
        if(string.IsNullOrWhiteSpace(OpenCodexKey))OpenCodexKey=DefaultOpenCodexKey;
        else OpenCodexKey=OpenCodexKey.Trim();
        if(string.IsNullOrWhiteSpace(InspectKey))InspectKey=DefaultInspectKey;
        else InspectKey=InspectKey.Trim();
        if(string.IsNullOrWhiteSpace(OpenGeneBankKey))OpenGeneBankKey=DefaultOpenGeneBankKey;
        else OpenGeneBankKey=OpenGeneBankKey.Trim();
    }
}
