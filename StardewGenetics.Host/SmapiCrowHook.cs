using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Host;

/// <summary>
/// 仅在原版 Farm.addCrows 已选中并准备销毁作物时建立作用域；不改变乌鸦生成、目标选择、
/// 概率或稻草人规则。真实抗性判定与受管理作物移除由回调复用既有 Host 事务接入。
/// </summary>
internal static class SmapiCrowHook
{
    [ThreadStatic] private static bool inCrowAttack;
    private static Func<HoeDirt,bool>? handleBoundCrop;

    internal static bool IsInCrowAttack=>inCrowAttack;

    internal static void Install(Harmony harmony,Func<HoeDirt,bool> handle,IMonitor? monitor=null)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(handle);
        var target=SmapiHarmonyTargets.Declared(typeof(Farm),nameof(Farm.addCrows),Type.EmptyTypes);
        if(target==null)throw new MissingMethodException("Farm.addCrows is unavailable.");
        handleBoundCrop=handle;
        harmony.Patch(target,
            prefix:new HarmonyMethod(typeof(SmapiCrowHook),nameof(CrowAttackPrefix)),
            postfix:new HarmonyMethod(typeof(SmapiCrowHook),nameof(CrowAttackPostfix)),
            finalizer:new HarmonyMethod(typeof(SmapiCrowHook),nameof(CrowAttackFinalizer)));
    }

    internal static bool TryHandleBoundCrop(HoeDirt dirt)
    {
        if(!inCrowAttack||dirt?.crop is not Crop crop||
            !crop.modData.ContainsKey(SmapiMaterialBinding.Key))
            return false;
        try{return handleBoundCrop?.Invoke(dirt)??true;}
        catch
        {
            // 未知异常时保留受管理作物，阻止原版在无生命周期记录的情况下删除它。
            return true;
        }
    }

    private static void CrowAttackPrefix(out bool __state)
    {
        __state=inCrowAttack;
        inCrowAttack=true;
    }

    private static void CrowAttackPostfix(bool __state)=>inCrowAttack=__state;

    private static Exception? CrowAttackFinalizer(Exception? __exception,bool __state)
    {
        inCrowAttack=__state;
        return __exception;
    }
}
