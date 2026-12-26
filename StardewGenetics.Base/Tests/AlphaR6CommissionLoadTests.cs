namespace StardewGenetics.Base.Tests;

/// <summary>
/// Alpha R6 读档恢复回归：原版 SaveGame 读档枚举器在 Context.IsWorldReady 仍为 false 时调用
/// RefreshQuestOfTheDay；日常委托后置无法当场生成育种委托，必须等待世界就绪后按同一日期
/// 的确定性 RNG 再刷新一次，否则已保存日期上本应出现的育种委托会被原版每日任务覆盖。
/// </summary>
public sealed class AlphaR6CommissionLoadTests
{
    [Fact]
    public void DailyCommissionRestoreWaitsForWorldReadyAndRefreshesAfterSaveLoad()
    {
        string runtime=File.ReadAllText(Path.Combine(B2TestSupport.BaseDirectory(),
            "Commissions","CommissionRuntime.cs"));
        Assert.Contains("private bool dailyCommissionRestorePending;",runtime,StringComparison.Ordinal);
        int saveLoaded=runtime.IndexOf("internal void OnSaveLoaded()",StringComparison.Ordinal);
        Assert.True(saveLoaded>=0);
        Assert.Contains("dailyCommissionRestorePending=true;",
            runtime.Substring(saveLoaded,runtime.IndexOf("internal void OnReturnedToTitle()",
                saveLoaded,StringComparison.Ordinal)-saveLoaded),StringComparison.Ordinal);
        Assert.Contains("TryRestoreDailyCommissionAfterLoad();",runtime,StringComparison.Ordinal);
        Assert.Contains("Game1.RefreshQuestOfTheDay();",runtime,StringComparison.Ordinal);
        int wait=runtime.IndexOf("if(!Context.IsWorldReady||!Context.IsMainPlayer||Context.ScreenId!=0||Game1.player==null)return;",
            StringComparison.Ordinal);
        int refresh=runtime.IndexOf("Game1.RefreshQuestOfTheDay();",StringComparison.Ordinal);
        Assert.True(wait>=0&&refresh>wait);
        Assert.Contains("requireSaveAvailable:false",runtime.Substring(wait,refresh-wait),StringComparison.Ordinal);
    }
}
