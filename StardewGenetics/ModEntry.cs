using System;
using StardewModdingAPI;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics;

public sealed class ModEntry : Mod
{
    public GeneticsService Genetics { get; private set; } = null!;

    public override void Entry(IModHelper helper)
    {
        try
        {
            GeneticsConfig config = helper.Data.ReadJsonFile<GeneticsConfig>("genetics.json")
                ?? throw new InvalidOperationException("未能读取 genetics.json。");

            Genetics = new GeneticsService(config);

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
