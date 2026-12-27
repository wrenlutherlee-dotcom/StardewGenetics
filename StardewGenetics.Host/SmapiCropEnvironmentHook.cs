using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Host;

/// <summary>
/// 原版作物环境的唯一 Harmony 接线：季节生长/存活读取、每日缺水参数与播种季节检查点。
/// 所有判定委托给 Host 的权威表型/注册策略，不在此处硬编码阈值，也不绕过其他原版种植检查。
/// </summary>
internal static class SmapiCropEnvironmentHook
{
    private static Func<Crop,GameLocation,bool>? canGrowInSeason;
    private static Func<Crop,int,int>? adjustDailyWater;
    private static MethodInfo? seasonAllowedMethod;

    internal static void Install(Harmony harmony,Func<Crop,GameLocation,bool> canGrow,
        Func<Crop,int,int> adjustWater)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentNullException.ThrowIfNull(canGrow);
        ArgumentNullException.ThrowIfNull(adjustWater);
        canGrowInSeason=canGrow;
        adjustDailyWater=adjustWater;
        seasonAllowedMethod=AccessTools.Method(typeof(SmapiCropEnvironmentHook),nameof(SeasonAllowed),
            new[]{typeof(List<Season>),typeof(Season)})
            ??throw new InvalidOperationException("Crop environment season helper is unavailable.");
        harmony.Patch(SmapiHarmonyTargets.Declared(typeof(Crop),nameof(Crop.IsInSeason),
                new[]{typeof(GameLocation)}),
            postfix:new HarmonyMethod(typeof(SmapiCropEnvironmentHook),nameof(IsInSeasonPostfix))
            {
                priority=Priority.Last
            });
        harmony.Patch(SmapiHarmonyTargets.Declared(typeof(Crop),nameof(Crop.newDay),new[]{typeof(int)}),
            prefix:new HarmonyMethod(typeof(SmapiCropEnvironmentHook),nameof(NewDayPrefix))
            {
                priority=Priority.First
            });
        harmony.Patch(SmapiHarmonyTargets.Declared(typeof(HoeDirt),nameof(HoeDirt.plant),
                new[]{typeof(string),typeof(Farmer),typeof(bool)}),
            transpiler:new HarmonyMethod(typeof(SmapiCropEnvironmentHook),nameof(PlantTranspiler)));
    }

    private static void IsInSeasonPostfix(Crop __instance,GameLocation location,ref bool __result)
    {
        if(__result||location==null||!Context.IsMainPlayer||canGrowInSeason==null)return;
        try{__result=canGrowInSeason(__instance,location);}
        catch(Exception){__result=false;}
    }

    private static void NewDayPrefix(Crop __instance,ref int __0)
    {
        if(!Context.IsMainPlayer||adjustDailyWater==null)return;
        try
        {
            int adjusted=adjustDailyWater(__instance,__0);
            if(adjusted==0||adjusted==1)__0=adjusted;
        }
        catch(Exception)
        {
            // 抗性信息/状态异常时保留原版水分参数，不阻断合法生长。
        }
    }

    /// <summary>
    /// 仅替换 HoeDirt.plant 中的 List&lt;Season&gt;.Contains 季节检查，使已由 Host 事务验证阈值的
    /// 精确种子可以在原版季节检查点放行；土地、地点、占用及特殊作物检查的原始代码保持不变。
    /// </summary>
    private static IEnumerable<CodeInstruction> PlantTranspiler(IEnumerable<CodeInstruction> instructions)
    {
        var contains=AccessTools.Method(typeof(List<Season>),nameof(List<Season>.Contains),new[]{typeof(Season)})
            ??throw new InvalidOperationException("Vanilla season membership check is unavailable.");
        var replacement=seasonAllowedMethod
            ??throw new InvalidOperationException("Crop environment season helper is unavailable.");
        bool replaced=false;
        foreach(var instruction in instructions)
        {
            if((instruction.opcode==OpCodes.Call||instruction.opcode==OpCodes.Callvirt)&&
                Equals(instruction.operand,contains))
            {
                var call=instruction.Clone();
                call.opcode=OpCodes.Call;
                call.operand=replacement;
                replaced=true;
                yield return call;
            }
            else yield return instruction;
        }
        if(!replaced)
            throw new InvalidOperationException("HoeDirt.plant season check was not found; crop environment hook aborted.");
    }

    private static bool SeasonAllowed(List<Season>? seasons,Season season)
    {
        if(seasons!=null&&seasons.Contains(season))return true;
        return Context.IsMainPlayer&&SmapiPlantingInputHook.IsSeasonExtensionAuthorized();
    }
}
