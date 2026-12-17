namespace ContentPatcher;

/// <summary>
/// Content Patcher 公开 API 的最小就绪契约，与 Content Patcher 的公开属性
/// <c>IContentPatcherAPI.IsConditionsApiReady</c> 对应。
/// 仅通过 SMAPI GetApi 代理读取此属性，不引用 Content Patcher 程序集，也不解析其补丁格式。
/// </summary>
public interface IContentPatcherAPI
{
    /// <summary>Content Patcher 的条件与补丁标记是否已经完成初始化并可安全读取最终资产。</summary>
    bool IsConditionsApiReady {get;}
}
