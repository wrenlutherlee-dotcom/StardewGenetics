using StardewGenetics.Core.Api;
using StardewGenetics.Host;

namespace StardewGenetics.Base;

/// <summary>
/// 世界已种植作物 Shift 悬停目标选择纯状态：只跟踪输入门禁、菜单/地图/存档边界与目标引用变化，
/// 不访问游戏对象、不创建或修改遗传实体，也不写入任何持久化数据。
/// </summary>
internal sealed class WorldCropHoverSelection
{
    private object? crop;
    private object? dirt;
    private object? location;
    private string? locationName;
    private string? seedId;
    private string? bindingRaw;
    private int tileX;
    private int tileY;
    private bool pot;
    private bool active;

    internal bool IsActive=>active;
    internal object? Crop=>crop;
    internal object? Dirt=>dirt;
    internal object? Location=>location;
    internal string? LocationName=>locationName;
    internal string? SeedId=>seedId;
    internal string? BindingRaw=>bindingRaw;
    internal int TileX=>tileX;
    internal int TileY=>tileY;
    internal bool IsPot=>pot;

    /// <summary>左 Shift 或右 Shift 任一按住即视为请求遗传摘要。</summary>
    internal static bool ShiftHeld(bool leftShift,bool rightShift)=>leftShift||rightShift;

    /// <summary>
    /// 仅当已加载存档、世界与当前屏幕可交互、未打开菜单、本地玩家有效、摘要配置开启且 Shift 按住时允许检视。
    /// </summary>
    internal static bool CanInspect(bool saveLoaded,bool worldReady,bool menuOpen,bool localPlayer,
        bool showTooltips,bool shiftHeld)=>
        saveLoaded&&worldReady&&!menuOpen&&localPlayer&&showTooltips&&shiftHeld;

    /// <summary>
    /// 更新当前悬停目标。缺少已绑定遗传材料、作物/土壤/地图/坐标任一字段无效或输入门禁关闭时立即清空；
    /// 同一目标重复调用不触发缓存重建，绑定、坐标、花盆或实体引用变化时返回目标变化。
    /// </summary>
    internal bool Update(bool allowed,object? location,string? locationName,int tileX,int tileY,
        object? crop,object? dirt,bool pot,string? seedId,string? bindingRaw,out bool targetChanged)
    {
        targetChanged=false;
        if(!allowed||location==null||string.IsNullOrWhiteSpace(locationName)||tileX<0||tileY<0||
            crop==null||dirt==null||string.IsNullOrWhiteSpace(seedId)||string.IsNullOrWhiteSpace(bindingRaw))
        {
            if(active)
            {
                Clear();
                targetChanged=true;
            }
            return false;
        }
        bool same=active&&ReferenceEquals(this.crop,crop)&&ReferenceEquals(this.dirt,dirt)&&
            ReferenceEquals(this.location,location)&&tileX==this.tileX&&tileY==this.tileY&&
            pot==this.pot&&string.Equals(seedId,this.seedId,StringComparison.Ordinal)&&
            string.Equals(bindingRaw,this.bindingRaw,StringComparison.Ordinal)&&
            string.Equals(locationName,this.locationName,StringComparison.Ordinal);
        if(same)return true;
        this.crop=crop;
        this.dirt=dirt;
        this.location=location;
        this.locationName=locationName;
        this.seedId=seedId;
        this.bindingRaw=bindingRaw;
        this.tileX=tileX;
        this.tileY=tileY;
        this.pot=pot;
        active=true;
        targetChanged=true;
        return true;
    }

    /// <summary>清空当前目标；返回此前是否存在活动目标。</summary>
    internal bool Clear()
    {
        bool wasActive=active;
        active=false;
        crop=null;
        dirt=null;
        location=null;
        locationName=null;
        seedId=null;
        bindingRaw=null;
        tileX=0;
        tileY=0;
        pot=false;
        return wasActive;
    }
}

/// <summary>
/// 世界作物遗传摘要求值纯逻辑：复用现有 CodexPresentation 与 GeneticsVisibility 规则，
/// 只读构造悬浮摘要，不写入图鉴知识或任何持久化状态。
/// </summary>
internal static class WorldCropTooltipEvaluator
{
    internal static GeneticTooltipOutcome Evaluate(HostMaterialEntityLookup? lookup,string? seedId,
        GeneticsCatalog? catalog,IGeneticsQuery? query,CodexSaveState? state,ResearchDifficulty difficulty,
        GeneticsBrowserText text,string? inspectKeyDisplay,MaterialVarietyPresentation? variety=null)
    {
        if(lookup==null)return GeneticTooltipRules.QueryFailed(text);
        if(lookup.Resolved&&lookup.Material!=null)
        {
            if(catalog==null||query==null||!catalog.RulesFrozen)
                return GeneticTooltipRules.QueryFailed(text);
            try
            {
                var presentation=CodexPresentation.BuildMaterial(lookup,null,catalog,query,state,difficulty,text,
                    inspectKeyDisplay,variety:variety);
                bool restricted=!string.IsNullOrWhiteSpace(presentation.Detail.Note)&&
                    string.Equals(presentation.Detail.Note,text.Text("material.note.restricted"),
                        StringComparison.Ordinal);
                return GeneticTooltipRules.ForResolved(presentation.Available,presentation.TooltipSuffix,
                    restricted,text);
            }
            catch(Exception)
            {
                return GeneticTooltipRules.RenderFailed(text);
            }
        }
        var identity=GeneticEntityIdentity.Classify(lookup,catalog,lookup.ObjectId??seedId);
        return GeneticTooltipRules.ForUnresolved(lookup.Status,identity,text);
    }
}
