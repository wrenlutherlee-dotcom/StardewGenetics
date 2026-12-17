namespace StardewGenetics.Host;

internal enum HostPlantingMutationStatus { Applied, Rejected, RecoveryRequired }

/// <summary>
/// 一次种植的实体变更。PlantCrop 必须只在原版种植判定成功后返回 true；
/// 各回滚委托必须针对本次操作捕获的精确对象和原始状态执行幂等补偿。
/// </summary>
internal sealed record HostPlantingPhysicalMutation(
    Func<bool> PlantCrop,
    Func<bool> RemoveCrop,
    Func<bool> BindCrop,
    Func<bool> RemoveBinding,
    Func<bool> ConsumeSeed,
    Func<bool> RestoreSeed,
    Func<bool>? ApplyTransplant=null,
    Func<bool>? RestoreTransplant=null);

/// <summary>
/// 按“创建作物 → 写入遗传绑定 → 消耗种子”顺序执行种植实体变更；
/// 任一步骤失败时由通用批次按逆序补偿，无法证明恢复则要求隔离。
/// </summary>
internal static class HostPlantingMutationBatch
{
    internal static HostPlantingMutationStatus Apply(HostPlantingPhysicalMutation? mutation)
    {
        if(mutation==null||mutation.PlantCrop==null||mutation.RemoveCrop==null||
            mutation.BindCrop==null||mutation.RemoveBinding==null||
            mutation.ConsumeSeed==null||mutation.RestoreSeed==null||
            (mutation.ApplyTransplant==null)!=(mutation.RestoreTransplant==null))
            return HostPlantingMutationStatus.Rejected;

        var steps=new List<HostSlotMutation>
        {
            // 原版 HoeDirt.plant 必须在此委托中执行；失败时不得继续消耗种子。
            new HostSlotMutation(mutation.PlantCrop,mutation.RemoveCrop),
            // 新 Crop 必须绑定到候选 Core 个体后，才能扣减玩家种子。
            new HostSlotMutation(mutation.BindCrop,mutation.RemoveBinding)
        };
        if(mutation.ApplyTransplant!=null&&mutation.RestoreTransplant!=null)
            steps.Add(new HostSlotMutation(mutation.ApplyTransplant,mutation.RestoreTransplant));
        steps.Add(new HostSlotMutation(mutation.ConsumeSeed,mutation.RestoreSeed));
        var result=HostSlotMutationBatch.Apply(steps);
        return result switch
        {
            PlayerSlotWriteStatus.Applied=>HostPlantingMutationStatus.Applied,
            PlayerSlotWriteStatus.Rejected=>HostPlantingMutationStatus.Rejected,
            _=>HostPlantingMutationStatus.RecoveryRequired
        };
    }
}