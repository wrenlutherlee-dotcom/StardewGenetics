using StardewValley;

namespace StardewGenetics.Base;

/// <summary>
/// 可信原版物品类别解析：仅使用当前真实物品实例类别或原版 Data/Objects 定义类别，
/// 经 EvaluationSubjectFactory 的统一数值映射转换为评价主体类别键；不根据名称/本地化文本猜测。
/// </summary>
internal static class TrustedItemCategoryResolver
{
    /// <summary>从真实游戏物品实例读取原版数值类别并映射；无法读取时返回 null。</summary>
    internal static string? FromItem(Item? item)
    {
        if(item==null)return null;
        try
        {
            return EvaluationSubjectFactory.CategoryForItemCategory(item.Category);
        }
        catch(Exception)
        {
            return null;
        }
    }

    /// <summary>
    /// 从可信 QualifiedItemId 查询原版 Data/Objects 定义类别并映射；
    /// 仅接受 "(O)..." 对象或已注册对象数据，非对象/未知/查询异常返回 null（安全不匹配类别规则）。
    /// </summary>
    internal static string? FromQualifiedItemId(string? qualifiedItemId)
    {
        if(string.IsNullOrWhiteSpace(qualifiedItemId))return null;
        string itemId=qualifiedItemId!;
        if(itemId.StartsWith("(O)",StringComparison.Ordinal))itemId=itemId[3..];
        if(itemId.Length==0||itemId.StartsWith("(",StringComparison.Ordinal))return null;
        try
        {
            if(Game1.objectData!=null&&Game1.objectData.TryGetValue(itemId,out var data)&&data!=null)
                return EvaluationSubjectFactory.CategoryForItemCategory(data.Category);
        }
        catch(Exception)
        {
        }
        return null;
    }
}
