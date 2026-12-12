using System;
using StardewModdingAPI;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics;

/// <summary>加载遗传模板和玩家设置。</summary>
public sealed class ModEntry : Mod
{
    internal ModConfig Settings { get; private set; } = null!;
    /// <summary>当前配置对应的遗传服务。</summary>
    public GeneticsService Genetics { get; private set; } = null!;

    /// <summary>合并玩家设置并注册游戏事件。</summary>
    public override void Entry(IModHelper helper)
    {
        try
        {
            Game.CropBinding.Register(this, LoadRules());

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
    internal GeneticsConfig LoadRules()
    {
        var config = Helper.Data.ReadJsonFile<GeneticsConfig>("genetics.json")
            ?? throw new InvalidOperationException("未能读取 genetics.json。");
        var settings = Helper.ReadConfig<ModConfig>();
        bool updated = settings.ApplyTo(config);
        var service = new GeneticsService(config, allowStabilityMutation: settings.AllowStabilityMutation);
        if (updated)
            Helper.WriteConfig(settings);
        Genetics = service;
        Settings = settings;
        return config;
    }
}
