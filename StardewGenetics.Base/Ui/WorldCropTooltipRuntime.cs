using System.Globalization;
using Microsoft.Xna.Framework;
using StardewGenetics.Core.Api;
using StardewGenetics.Host;
using StardewModdingAPI;
using StardewModdingAPI.Events;
using StardewValley;
using StardewValley.Menus;
using StardewValley.Objects;
using StardewValley.TerrainFeatures;

namespace StardewGenetics.Base;

/// <summary>
/// 世界已种植作物 Shift 悬停遗传摘要运行时：使用 SMAPI 光标世界地块与输入状态定位当前地图地面/花盆作物，
/// 经 Host 只读检视与既有遗传摘要 Presenter 生成摘要，仅通过屏幕 HUD 渲染显示；不修改实体、绑定或持久化状态。
/// </summary>
internal sealed class WorldCropTooltipRuntime
{
    private const string CropBindingKey="StardewGenetics.Host/material";
    private readonly IModHelper helper;
    private readonly IMonitor monitor;
    private readonly BaseConfig config;
    private readonly CodexRuntime codexRuntime;
    private readonly WorldCropHoverSelection selection=new();
    private readonly InspectCache<object> summaryCache=new();
    private IGeneticsHostApi? hostApi;
    private IGeneticsHostEntityInspection? inspection;
    private GeneticsCatalog? catalog;
    private IGeneticsQuery? query;
    private bool saveLoaded;
    private long lastStateVersion=-1;
    private long lastHostRevision=-1;
    private object? activeCrop;
    private string? activeSignature;
    private string? activeSuffix;
    private bool inputFailureLogged;
    private bool queryFailureLogged;
    private bool drawFailureLogged;

    internal WorldCropTooltipRuntime(IModHelper helper,IMonitor monitor,BaseConfig config,CodexRuntime codexRuntime)
    {
        this.helper=helper??throw new ArgumentNullException(nameof(helper));
        this.monitor=monitor??throw new ArgumentNullException(nameof(monitor));
        this.config=config??throw new ArgumentNullException(nameof(config));
        this.codexRuntime=codexRuntime??throw new ArgumentNullException(nameof(codexRuntime));
    }

    internal string? ActiveSuffix=>activeSuffix;
    internal bool HasActiveSummary=>selection.IsActive&&!string.IsNullOrWhiteSpace(activeSuffix);

    /// <summary>接入 Host 正式只读实体检视 API；不注册写入入口、不创建绑定。</summary>
    internal void AttachHost(IGeneticsHostApi api,IGeneticsHostEntityInspection inspectionApi)
    {
        hostApi=api;
        inspection=inspectionApi;
        query=api.GetQuery();
        catalog=query?.GetCatalog();
        Invalidate();
    }

    internal void OnSaveLoaded()
    {
        saveLoaded=true;
        Invalidate();
    }

    internal void OnReturnedToTitle()
    {
        saveLoaded=false;
        Invalidate();
    }

    internal void OnHostSaveSessionChanged()=>Invalidate();

    /// <summary>清空当前悬停目标、摘要与缓存，确保菜单/地图/存档切换后不残留旧摘要。</summary>
    internal void Invalidate()
    {
        selection.Clear();
        activeCrop=null;
        activeSignature=null;
        activeSuffix=null;
        summaryCache.Clear();
        lastStateVersion=-1;
        lastHostRevision=-1;
    }

    private GeneticsBrowserText Text=>new(key=>helper.Translation.Get(key));

    /// <summary>每游戏节拍刷新输入状态、地图/菜单边界、光标世界地块与摘要缓存。</summary>
    internal void OnUpdateTicked()
    {
        if(!saveLoaded||hostApi==null||inspection==null||catalog==null||query==null)
        {
            if(selection.IsActive||activeSuffix!=null||activeCrop!=null)Invalidate();
            return;
        }
        long stateVersion=codexRuntime.CacheVersion;
        long hostRevision=inspection.InspectionRevision;
        if(stateVersion!=lastStateVersion||hostRevision!=lastHostRevision)
        {
            // 难度/知识/图鉴/品种或宿主检视代次变化时失效缓存，下一帧按最新状态重新求值。
            lastStateVersion=stateVersion;
            lastHostRevision=hostRevision;
            selection.Clear();
            activeCrop=null;
            activeSignature=null;
            activeSuffix=null;
            summaryCache.Clear();
        }
        bool leftShift;
        bool rightShift;
        try
        {
            leftShift=helper.Input.IsDown(SButton.LeftShift);
            rightShift=helper.Input.IsDown(SButton.RightShift);
        }
        catch(Exception ex)
        {
            if(!inputFailureLogged)
            {
                inputFailureLogged=true;
                monitor.Log($"Base world crop tooltip modifier input could not be recognized: {ex.GetType().Name}: {ex.Message}",
                    LogLevel.Warn);
            }
            leftShift=false;
            rightShift=false;
        }
        bool shiftHeld=WorldCropHoverSelection.ShiftHeld(leftShift,rightShift);
        bool worldReady=Context.IsWorldReady&&Context.ScreenId==0;
        bool menuOpen=Game1.activeClickableMenu!=null;
        bool localPlayer=Game1.player!=null&&Game1.player.IsLocalPlayer;
        bool allowed=WorldCropHoverSelection.CanInspect(saveLoaded,worldReady,menuOpen,localPlayer,
            config.ShowGeneticTooltips,shiftHeld);
        if(!allowed)
        {
            if(selection.IsActive||activeSuffix!=null||activeCrop!=null)Invalidate();
            return;
        }
        ICursorPosition cursor;
        try
        {
            // SMAPI 光标地块已按游戏缩放/视口换算；只使用鼠标实际悬停地块，绝不使用 GrabTile 或工具作用距离。
            cursor=helper.Input.GetCursorPosition();
        }
        catch(Exception ex)
        {
            if(!inputFailureLogged)
            {
                inputFailureLogged=true;
                monitor.Log($"Base world crop tooltip cursor position could not be recognized: {ex.GetType().Name}: {ex.Message}",
                    LogLevel.Warn);
            }
            if(selection.IsActive||activeSuffix!=null||activeCrop!=null)Invalidate();
            return;
        }
        var cursorTile=cursor.Tile;
        int tileX=(int)Math.Floor(cursorTile.X);
        int tileY=(int)Math.Floor(cursorTile.Y);
        var location=Game1.currentLocation;
        string? locationName=location?.NameOrUniqueName;
        Crop? crop=null;
        HoeDirt? dirt=null;
        bool pot=false;
        string? seedId=null;
        string? bindingRaw=null;
        if(location!=null&&locationName!=null&&tileX>=0&&tileY>=0)
        {
            var tile=new Vector2(tileX,tileY);
            if(location.terrainFeatures.TryGetValue(tile,out var feature)&&
                feature is HoeDirt fieldDirt&&fieldDirt.crop is Crop fieldCrop)
            {
                crop=fieldCrop;
                dirt=fieldDirt;
            }
            else if(location.Objects.TryGetValue(tile,out var obj)&&
                obj is IndoorPot indoorPot&&indoorPot.hoeDirt?.Value is HoeDirt potDirt&&
                potDirt.crop is Crop potCrop)
            {
                crop=potCrop;
                dirt=potDirt;
                pot=true;
            }
            if(crop!=null)
            {
                seedId=crop.netSeedIndex.Value;
                bindingRaw=crop.modData.TryGetValue(CropBindingKey,out var raw)?raw:null;
            }
        }
        bool hasTarget=selection.Update(allowed,location,locationName,tileX,tileY,crop,dirt,pot,
            seedId,bindingRaw,out bool targetChanged);
        if(!hasTarget)
        {
            if(targetChanged||activeSuffix!=null||activeCrop!=null)
            {
                activeCrop=null;
                activeSignature=null;
                activeSuffix=null;
                summaryCache.Clear();
            }
            return;
        }
        var selectedCrop=selection.Crop!;
        string signature=BuildSignature(selection.LocationName!,selection.TileX,selection.TileY,
            selection.IsPot,selection.SeedId!,selection.BindingRaw!);
        if(targetChanged)
        {
            activeCrop=null;
            activeSignature=null;
            activeSuffix=null;
        }
        if(summaryCache.TryGet(selectedCrop,signature,hostRevision,stateVersion,out var cachedSuffix))
        {
            ApplyResult(selectedCrop,signature,cachedSuffix);
            return;
        }
        string? suffix=null;
        try
        {
            var lookup=inspection.InspectEntity(BaseOfficialContent.OwnerId,selectedCrop);
            var difficulty=codexRuntime.Session.State?.Difficulty??ResearchDifficulty.Normal;
            MaterialVarietyPresentation? variety=null;
            if(lookup.Resolved&&lookup.Material?.Record?.Material!=null)
            {
                try
                {
                    variety=VarietyPresentation.ForMaterial(lookup.MaterialId,lookup.Material.Record,
                        codexRuntime.Session.State,catalog,query,difficulty,codexRuntime.VarietyLookup);
                }
                catch(Exception ex)
                {
                    monitor.Log($"Base world crop tooltip variety lookup failed: {ex.GetType().Name}",LogLevel.Trace);
                }
            }
            string? hint=config.ShowInspectHints?config.InspectKey:null;
            // 只读求值：不记录观察知识、不标记共享状态，不写入图鉴、绑定或持久化数据。
            var outcome=WorldCropTooltipEvaluator.Evaluate(lookup,selection.SeedId,catalog,query,
                codexRuntime.Session.State,difficulty,Text,hint,variety);
            suffix=outcome.State is GeneticTooltipState.Hidden or GeneticTooltipState.InputUnrecognized
                ?null
                :outcome.Suffix;
        }
        catch(Exception ex)
        {
            if(!queryFailureLogged)
            {
                queryFailureLogged=true;
                monitor.Log($"Base world crop tooltip evaluation failed: {ex.GetType().Name}: {ex.Message}",
                    LogLevel.Trace);
            }
            suffix=GeneticTooltipRules.QueryFailed(Text).Suffix;
        }
        summaryCache.Set(selectedCrop,signature,hostRevision,stateVersion,suffix);
        ApplyResult(selectedCrop,signature,suffix);
    }

    private void ApplyResult(object crop,string signature,string? suffix)
    {
        activeCrop=crop;
        activeSignature=signature;
        activeSuffix=suffix;
    }

    private static string BuildSignature(string locationName,int tileX,int tileY,bool pot,string seedId,
        string bindingRaw)=>string.Concat(locationName,"|",tileX.ToString(CultureInfo.InvariantCulture),"|",
            tileY.ToString(CultureInfo.InvariantCulture),"|",pot?"1":"0","|",seedId,"|",bindingRaw);

    /// <summary>世界 HUD 渲染阶段绘制当前摘要；菜单打开、地图切换、退出存档或目标失效时立即停止绘制。</summary>
    internal void Draw(RenderedHudEventArgs e)
    {
        if(!saveLoaded||string.IsNullOrWhiteSpace(activeSuffix)||!selection.IsActive)return;
        if(!Context.IsWorldReady||Context.ScreenId!=0||Game1.activeClickableMenu!=null)return;
        if(selection.Location==null||!ReferenceEquals(selection.Location,Game1.currentLocation))return;
        try
        {
            IClickableMenu.drawHoverText(e.SpriteBatch,activeSuffix,Game1.smallFont);
        }
        catch(Exception ex)
        {
            if(!drawFailureLogged)
            {
                drawFailureLogged=true;
                monitor.Log($"Base world crop tooltip could not be rendered: {ex.GetType().Name}: {ex.Message}",
                    LogLevel.Warn);
            }
        }
    }
}
