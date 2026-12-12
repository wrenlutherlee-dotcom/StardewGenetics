using System;
using StardewModdingAPI;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics;

/// <summary>玩家可以调整的自然突变选项。</summary>
public sealed class ModConfig
{
    /// <summary>是否允许稳定性位点本身自然突变。</summary>
    public bool AllowStabilityMutation { get; set; }
}

/// <summary>加载遗传模板和玩家设置。</summary>
public sealed class ModEntry : Mod
{
    public GeneticsService Genetics { get; private set; } = null!;

    public override void Entry(IModHelper helper)
    {
        try
        {
            GeneticsConfig config = helper.Data.ReadJsonFile<GeneticsConfig>("genetics.json")
                ?? throw new InvalidOperationException("未能读取 genetics.json。");

            Genetics = new GeneticsService(config,
                allowStabilityMutation: helper.ReadConfig<ModConfig>().AllowStabilityMutation);

            Monitor.Log(
                $"遗传系统初始化成功。SchemaId: {Genetics.SchemaId}",
                LogLevel.Info);
        }
        catch (Exception ex)
        {
            Monitor.Log($"遗传系统初始化失败：{ex}", LogLevel.Error);
            throw;
        }
    }
}
