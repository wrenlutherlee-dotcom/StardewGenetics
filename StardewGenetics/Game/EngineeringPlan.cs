using StardewGenetics.Core;

namespace StardewGenetics.Game;

/// <summary>工程操作的扣料与产物位置，重复格号表示从同一堆选取多件。</summary>
public sealed record EngineeringPlan(Dictionary<int, int> Costs, int[] Outputs)
{
    /// <summary>包括源配子在内需要选择的材料件数。</summary>
    public static int Inputs(EngineeringAction action) => action switch
    {
        EngineeringAction.Purify => 1,
        EngineeringAction.Separate => 3,
        _ => 2
    };

    /// <summary>先预留产物格，再由游戏层提交。复制时保留源配子。</summary>
    public static bool TryPlan(EngineeringAction action, int[] slots, int[] stacks, out EngineeringPlan plan, bool freeCarrier = false, int carrierUnits = 1)
    {
        plan = null!;
        if (!TryCosts(action, slots, stacks, out var costs, freeCarrier, carrierUnits)) return false;
        int count = action == EngineeringAction.Separate ? 2 : 1;
        var outputs = costs.Keys.Where(i => stacks[i] == costs[i])
            .Concat(Enumerable.Range(0, stacks.Length).Where(i => stacks[i] == 0)).Take(count).ToArray();
        if (outputs.Length != count) return false;
        plan = new EngineeringPlan(costs, outputs);
        return true;
    }

    /// <summary>单独校验扣料，实际产物生成后再预留可堆叠位置。</summary>
    public static bool TryCosts(EngineeringAction action, int[] slots, int[] stacks, out Dictionary<int,int> costs, bool freeCarrier, int carrierUnits)
    {
        costs = new();
        if (freeCarrier && action is not (EngineeringAction.Copy or EngineeringAction.Induce)) return false;
        if (slots.Length != (freeCarrier ? 1 : Inputs(action)) || slots.Any(i => i < 0 || i >= stacks.Length))
            return false;
        if (carrierUnits is < 1 or > 10) return false;
        for (int i = 0; i < slots.Length; i++)
        {
            int units = i == 0 || action == EngineeringAction.Insert ? 1 : carrierUnits;
            costs[slots[i]] = costs.GetValueOrDefault(slots[i]) + units;
        }
        if (costs.Any(p => stacks[p.Key] < p.Value)) return false;
        if (action == EngineeringAction.Copy && --costs[slots[0]] == 0)
            costs.Remove(slots[0]);
        return true;
    }
}
