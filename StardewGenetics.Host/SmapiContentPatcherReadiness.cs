using System.Reflection;
using StardewModdingAPI;

namespace StardewGenetics.Host;

/// <summary>
/// 通过 Content Patcher 公开 API 对象的 IsConditionsApiReady 属性探测其初始化完成状态，
/// 不直接引用 Content Patcher 程序集，也不解析其内容包补丁格式。
/// </summary>
internal sealed class SmapiContentPatcherReadiness
{
    internal const string ModId="Pathoschild.ContentPatcher";
    private readonly IModHelper helper;
    private PropertyInfo? readinessProperty;
    private bool propertyResolved;

    internal SmapiContentPatcherReadiness(IModHelper helper)=>this.helper=helper;

    internal ContentPatcherReadiness Probe()
    {
        if(!helper.ModRegistry.IsLoaded(ModId))return ContentPatcherReadiness.NotInstalled;
        try
        {
            var api=helper.ModRegistry.GetApi(ModId);
            if(api==null)return ContentPatcherReadiness.Unavailable;
            if(!propertyResolved)
            {
                propertyResolved=true;
                var property=api.GetType().GetProperty("IsConditionsApiReady",
                    BindingFlags.Public|BindingFlags.Instance);
                if(property!=null&&property.PropertyType==typeof(bool)&&
                    property.GetIndexParameters().Length==0)
                    readinessProperty=property;
            }
            if(readinessProperty==null)return ContentPatcherReadiness.Unavailable;
            return readinessProperty.GetValue(api) is true
                ?ContentPatcherReadiness.Ready
                :ContentPatcherReadiness.NotReady;
        }
        catch
        {
            return ContentPatcherReadiness.Unavailable;
        }
    }
}
