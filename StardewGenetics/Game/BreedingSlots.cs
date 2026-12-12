namespace StardewGenetics.Game;

/// <summary>计算一次提取或组合的扣料数和产物位置，不修改背包。</summary>
public readonly record struct BreedingSlots(int Output, int FirstCost, int SecondCost)
{
    /// <summary>完整分离时先同时预留两枚配子的空间。</summary>
    public static bool TrySeparate(IReadOnlyList<int> stacks, int first, out BreedingSlots plan, out int extra)
    {
        extra = -1;
        if (!TryPlan(stacks, first, null, out plan))
            return false;
        for (int i = 0; i < stacks.Count; i++)
        {
            if (i != plan.Output && stacks[i] == 0)
            {
                extra = i;
                return true;
            }
        }
        return false;
    }

    /// <summary>仅接受单行短名称。空白用于恢复物品原名。</summary>
    public static bool TryLabel(string text, out string label)
    {
        label = text.Trim();
        return label.Length <= 16 && !text.Any(c => char.IsControl(c) || char.IsSurrogate(c)
            || c is '[' or ']' or '#' or '^' or '{' or '}');
    }

    /// <summary>优先复用本次扣空的格子，同一格自交须持有两枚配子。</summary>
    public static bool TryPlan(IReadOnlyList<int> stacks, int first, int? second, out BreedingSlots plan)
    {
        plan = default;
        int cost = first == second ? 2 : 1;
        if (first < 0 || first >= stacks.Count || stacks[first] < cost ||
            second is int i && (i < 0 || i >= stacks.Count || stacks[i] < 1))
            return false;

        int other = second.HasValue && second != first ? 1 : 0;
        int output = stacks[first] == cost ? first :
            second is int slot && other == 1 && stacks[slot] == 1 ? slot : -1;
        for (int j = 0; output < 0 && j < stacks.Count; j++)
            if (stacks[j] == 0)
                output = j;
        if (output < 0)
            return false;
        plan = new BreedingSlots(output, cost, other);
        return true;
    }
}
