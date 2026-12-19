using System.Reflection;
using HarmonyLib;

namespace StardewGenetics.Host;

/// <summary>统一解析并校验 Host 的 Harmony 补丁目标。</summary>
internal static class SmapiHarmonyTargets
{
    /// <summary>
    /// 仅接受目标类型自身声明的已实现非泛型方法，拒绝继承未重写、抽象或泛型方法；
    /// 需要覆盖共享基类方法时必须显式指定基类并结合实例类型门禁限定作用范围。
    /// </summary>
    internal static MethodInfo Declared(Type type,string name,Type[]? parameters=null)
    {
        ArgumentNullException.ThrowIfNull(type);
        if(string.IsNullOrWhiteSpace(name))throw new ArgumentException("Method name is required.",nameof(name));
        var target=AccessTools.Method(type,name,parameters);
        if(target==null)
            throw new InvalidOperationException($"Vanilla method unavailable: {type.FullName}.{name}");
        if(target.DeclaringType!=type)
            throw new InvalidOperationException(
                $"Harmony target {type.FullName}.{name} is inherited from {target.DeclaringType?.FullName ?? "<unknown>"}; patch the declared base method with an explicit scope gate instead.");
        if(target.IsAbstract||target.ContainsGenericParameters)
            throw new InvalidOperationException(
                $"Harmony target {type.FullName}.{name} must be an implemented non-generic method.");
        return target;
    }
}
