namespace StardewGenetics.Game;

/// <summary>计算一次提取或组合的扣料数和产物位置，不修改背包。</summary>
public readonly record struct BreedingSlots(int Output, int FirstCost, int SecondCost)
{
    /// <summary>连续操作只复用原材料引用，同格已选的份数也要预留，不能自动选中回填的产物。</summary>
    public static bool CanReuse(object original, object? current, int remaining, int reserved, int unitCost = 1) =>
        ReferenceEquals(original, current) && reserved >= 0 && unitCost > 0 && remaining / unitCost > reserved;

    /// <summary>计算选中堆可完成的次数，同堆自交每次扣两枚。</summary>
    public static int BatchCount(int first, int? second, bool sameSlot) =>
        second == null ? first : sameSlot ? first / 2 : Math.Min(first, second.Value);

    /// <summary>整批预留。先填可合并的旧堆，再用空格和扣空的材料格，失败时不返回部分计划。</summary>
    public static bool TryBatch(IReadOnlyList<int> stacks, int first, int? second, int times,
        IReadOnlyList<int> quantities, Func<int, int, int> capacity,
        out List<(int Group, int Slot, int Count, bool Merge)> placements, int unitCost = 1)
    {
        placements = new();
        if (times < 1 || first < 0 || first >= stacks.Count ||
            second is int j && (j < 0 || j >= stacks.Count) ||
            unitCost < 1 || times > stacks[first] / unitCost || (unitCost != 1 && first == second) ||
            times > BatchCount(stacks[first], second is int s ? stacks[s] : null, first == second))
            return false;
        var costs = new Dictionary<int,int> { [first] = times * unitCost };
        if (second is int k) costs[k] = costs.GetValueOrDefault(k) + times;
        return TryPlace(stacks, costs, quantities, capacity, out placements);
    }

    /// <summary>按解锁容量和真实格号读取，未分配与空格等价，非空工具至少占一格。</summary>
    public static int[] Snapshot(int unlocked, int count, Func<int,int?> read) =>
        Enumerable.Range(0, unlocked).Select(i => i < count && read(i) is int n ? Math.Max(1,n) : 0).ToArray();

    /// <summary>验证全部扣料及合堆，空产出也可能是已完成的受精尝试。</summary>
    public static bool TryPlace(IReadOnlyList<int> stacks, IReadOnlyDictionary<int,int> costs, IReadOnlyList<int> quantities,
        Func<int,int,int> capacity, out List<(int Group, int Slot, int Count, bool Merge)> placements, bool mergeRemainders = false)
    {
        placements = new();
        if (costs.Any(p => p.Key < 0 || p.Key >= stacks.Count || p.Value <= 0 || p.Value > stacks[p.Key])) return false;
        var empty = new Queue<int>();
        var existing = new List<int>();
        for (int i = 0; i < stacks.Count; i++)
        {
            int cost = costs.GetValueOrDefault(i);
            if (stacks[i] == cost) empty.Enqueue(i);
            else if (cost == 0 || mergeRemainders) existing.Add(i);
        }
        var plan = new List<(int, int, int, bool)>();
        for (int group = 0; group < quantities.Count; group++)
        {
            int left = quantities[group];
            if (left <= 0) return false;
            // 同一遗传身份的产物已预先归组，一个旧堆最多接收一组。
            for (int i = 0; i < existing.Count && left > 0; i++)
            {
                int slot = existing[i];
                int move = Math.Min(left, capacity(group, slot));
                if (move <= 0) continue;
                plan.Add((group, slot, move, true));
                left -= move;
                existing.RemoveAt(i--);
            }
            while (left > 0)
            {
                if (!empty.TryDequeue(out int slot)) return false;
                int move = Math.Min(left, capacity(group, -1));
                if (move <= 0) return false;
                plan.Add((group, slot, move, false));
                left -= move;
            }
        }
        placements = plan;
        return true;
    }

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
