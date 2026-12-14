namespace StardewGenetics.Core;

/// <summary>持久化数据进入当前引擎时的历史规则标识策略。</summary>
public enum RuleCompatibility { Strict, Compatible, Ignore }

/// <summary>仅判断历史标识是否允许进入结构校验，不代表遗传数据有效。</summary>
public static class RuleCompatibilityPolicy
{
    public static bool Allows(string? stored, string current, RuleCompatibility policy) => policy switch
    {
        RuleCompatibility.Strict => !string.IsNullOrWhiteSpace(stored) && string.Equals(stored, current, StringComparison.Ordinal),
        RuleCompatibility.Compatible => !string.IsNullOrWhiteSpace(stored),
        RuleCompatibility.Ignore => true,
        _ => false
    };
}
