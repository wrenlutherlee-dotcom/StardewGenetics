using Xunit;

namespace StardewGenetics.Tests;

/// <summary>Alpha R01：Harmony 目标声明类型解析、菜单退出作用范围及安装回滚回归审计。</summary>
public sealed class AlphaR01HarmonyCompatibilityTests
{
    private static readonly string[] HostHookFiles=
    {
        "SmapiGrowthHook.cs",
        "SmapiFlowerColorHook.cs",
        "SmapiGiantCropHook.cs",
        "SmapiPlantingInputHook.cs",
        "SmapiPlantRemovalHook.cs",
        "SmapiMachineHook.cs",
        "SmapiContainerHook.cs",
        "SmapiMaturityHook.cs",
        "SmapiGroundPickupHook.cs",
        "SmapiWildForagePickupHook.cs",
        "SmapiSpecialOrderRewardHook.cs",
        "SmapiMailAttachmentHook.cs",
        "SmapiBatchHook.cs",
        "SmapiConsumptionHook.cs",
        "SmapiMarketPricingHook.cs"
    };

    [Fact]
    public void ShopMenuCleanupPatchTargetsDeclaredBaseMethodAndGatesRuntimeScope()
    {
        string consumption=Read("StardewGenetics.Host","SmapiConsumptionHook.cs");
        Assert.DoesNotContain("Patch(typeof(ShopMenu),\"cleanupBeforeExit\"",consumption,StringComparison.Ordinal);
        Assert.DoesNotContain("typeof(ShopMenu),\"cleanupBeforeExit\"",consumption,StringComparison.Ordinal);
        Assert.Contains("SmapiHarmonyTargets.Declared(typeof(IClickableMenu),\"cleanupBeforeExit\",Type.EmptyTypes)",
            consumption,StringComparison.Ordinal);
        Assert.Contains("harmony.Patch(cleanup,prefix:new HarmonyMethod(typeof(SmapiConsumptionHook),nameof(CleanupBeforeExitPrefix)))",
            consumption,StringComparison.Ordinal);
        Assert.Contains("Patch(typeof(ShopMenu),nameof(ShopMenu.emergencyShutDown),Type.EmptyTypes,nameof(CloseShopPrefix));",
            consumption,StringComparison.Ordinal);
        Assert.Contains("Patch(typeof(ShopMenu),\"tryToPurchaseItem\"",consumption,StringComparison.Ordinal);
        Assert.Contains("Patch(typeof(ShopMenu),nameof(ShopMenu.receiveLeftClick)",consumption,StringComparison.Ordinal);
        Assert.Contains("Patch(typeof(ShopMenu),nameof(ShopMenu.receiveRightClick)",consumption,StringComparison.Ordinal);
        Assert.Contains("Patch(typeof(SynchronizedShopStock),nameof(SynchronizedShopStock.UpdateLocalStockWithSyncedQuanitities)",
            consumption,StringComparison.Ordinal);
        Assert.Contains("Patch(typeof(ShopLocation),nameof(ShopLocation.DayUpdate)",consumption,StringComparison.Ordinal);

        string cleanup=Between(consumption,"private static bool CleanupBeforeExitPrefix(",
            "private static bool CloseShopPrefix(");
        Assert.Contains("IClickableMenu __instance",cleanup,StringComparison.Ordinal);
        Assert.Contains("__instance is not ShopMenu shop",cleanup,StringComparison.Ordinal);
        Assert.Contains("return true;",cleanup,StringComparison.Ordinal);
        Assert.Contains("return CloseShopPrefix(shop);",cleanup,StringComparison.Ordinal);
        Assert.DoesNotContain("RetireBuyback",cleanup,StringComparison.Ordinal);
        Assert.DoesNotContain("buybacks",cleanup,StringComparison.Ordinal);

        string close=Between(consumption,"private static bool CloseShopPrefix(",
            "private static HostSlotMutation? MoneyMutation(");
        Assert.Contains("Context.IsMainPlayer",close,StringComparison.Ordinal);
        Assert.Contains("buybacks.ContainsKey(__instance)",close,StringComparison.Ordinal);
        Assert.Contains("RetireBuyback(__instance)",close,StringComparison.Ordinal);
        Assert.Contains("block?.Invoke();",close,StringComparison.Ordinal);
        Assert.Contains("return false;",close,StringComparison.Ordinal);
    }

    [Fact]
    public void EveryHostHarmonyInstallTargetUsesDeclaredMethodGuard()
    {
        string guard=Read("StardewGenetics.Host","SmapiHarmonyTargets.cs");
        Assert.Contains("AccessTools.Method(type,name,parameters)",guard,StringComparison.Ordinal);
        Assert.Contains("target.DeclaringType!=type",guard,StringComparison.Ordinal);
        Assert.Contains("is inherited from",guard,StringComparison.Ordinal);
        Assert.Contains("target.IsAbstract||target.ContainsGenericParameters",guard,StringComparison.Ordinal);

        foreach(string file in HostHookFiles)
        {
            string source=Read("StardewGenetics.Host",file);
            Assert.Contains("harmony.Patch(",source,StringComparison.Ordinal);
            Assert.Contains("SmapiHarmonyTargets.Declared(",source,StringComparison.Ordinal);
            Assert.DoesNotContain("AccessTools.Method(",source,StringComparison.Ordinal);
        }

        string entry=Read("StardewGenetics.Host","ModEntry.cs");
        int install=entry.IndexOf("SmapiGrowthHook.Install(",StringComparison.Ordinal);
        Assert.True(install>=0);
        int rollback=entry.IndexOf("RollbackHarmonyPatches(harmony);",install,StringComparison.Ordinal);
        Assert.True(rollback>install);
        int catchBlock=entry.LastIndexOf("catch",rollback,StringComparison.Ordinal);
        Assert.True(catchBlock>install&&catchBlock<rollback);
        int rethrow=entry.IndexOf("throw;",rollback,StringComparison.Ordinal);
        Assert.True(rethrow>rollback);
        Assert.Contains("harmony.UnpatchAll(ModManifest.UniqueID);",entry,StringComparison.Ordinal);
    }

    private static string Between(string source,string start,string end)
    {
        int first=source.IndexOf(start,StringComparison.Ordinal);
        Assert.True(first>=0,$"Missing start: {start}");
        int last=source.IndexOf(end,first,StringComparison.Ordinal);
        Assert.True(last>first,$"Missing end: {end}");
        return source[first..last];
    }

    private static string RepoRoot()
    {
        var directory=new DirectoryInfo(AppContext.BaseDirectory);
        while(directory!=null)
        {
            if(File.Exists(Path.Combine(directory.FullName,"AGENTS.md")))return directory.FullName;
            directory=directory.Parent;
        }
        throw new InvalidOperationException("Repository root not found.");
    }

    private static string Read(params string[] parts)=>File.ReadAllText(
        Path.Combine(new[]{RepoRoot()}.Concat(parts).ToArray()));
}
