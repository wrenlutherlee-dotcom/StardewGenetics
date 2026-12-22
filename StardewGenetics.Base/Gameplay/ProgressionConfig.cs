using System.Globalization;
using System.Text.Json;

namespace StardewGenetics.Base;

/// <summary>B5.3 技术解锁项稳定键；4/7/9 不强行填充。</summary>
internal enum TechnologyKey
{
    Codex=0,
    Observation=1,
    VanillaGenetics=2,
    BreedingWorkbench=3,
    ArtificialHybridization=4,
    GeneBankRecipe=5,
    VarietyResearch=6,
    ProfessionTier1=7,
    GeneEngineeringBasic=8,
    GeneEngineeringAdvanced=9,
    ProfessionTier2=10
}

/// <summary>B5.3 科研经验基础值配置；最终数值在 B10 平衡，不随难度变化。</summary>
internal sealed class ResearchExperienceConfig
{
    internal const int MaximumBaseExperience=100_000;
    public int Species {get;set;}=25;
    public int Allele {get;set;}=20;
    public int Trait {get;set;}=40;
    public int Structure {get;set;}=100;
    public int RareMutation {get;set;}=150;
    public int CrossSpeciesHybrid {get;set;}=250;
    public int StableVariety {get;set;}=300;
    public int CommissionMinimum {get;set;}=50;
    public int CommissionMaximum {get;set;}=500;
    public int GeneEngineeringMinimum {get;set;}=50;
    public int GeneEngineeringMaximum {get;set;}=200;

    internal ResearchExperienceConfig Clone()=>new()
    {
        Species=Species,
        Allele=Allele,
        Trait=Trait,
        Structure=Structure,
        RareMutation=RareMutation,
        CrossSpeciesHybrid=CrossSpeciesHybrid,
        StableVariety=StableVariety,
        CommissionMinimum=CommissionMinimum,
        CommissionMaximum=CommissionMaximum,
        GeneEngineeringMinimum=GeneEngineeringMinimum,
        GeneEngineeringMaximum=GeneEngineeringMaximum
    };

    internal bool Valid()=>
        InRange(Species)&&InRange(Allele)&&InRange(Trait)&&InRange(Structure)&&
        InRange(RareMutation)&&InRange(CrossSpeciesHybrid)&&InRange(StableVariety)&&
        InRange(CommissionMinimum)&&InRange(CommissionMaximum)&&
        CommissionMinimum<=CommissionMaximum&&
        InRange(GeneEngineeringMinimum)&&InRange(GeneEngineeringMaximum)&&
        GeneEngineeringMinimum<=GeneEngineeringMaximum;

    private static bool InRange(int value)=>value>=0&&value<=MaximumBaseExperience;
}

/// <summary>
/// B5.3 实践经验与每日递减配置：前 T1 基础值 100%，T1..T2 为第二档，超过 T2 为第三档；
/// 倍率使用整数百分比和百分之一经验固定精度累计，避免逐次取整误差。
/// </summary>
internal sealed class PracticeExperienceConfig
{
    internal const int MaximumThreshold=1_000_000;
    internal const int MaximumMultiplierPercent=1000;
    internal const int MaximumDailyBaseCap=1_000_000;
    public int Sexual {get;set;}=5;
    public int Asexual {get;set;}=1;
    public int Nursery {get;set;}=2;
    public List<int> Thresholds {get;set;}=new(){50,150};
    public List<int> MultipliersPercent {get;set;}=new(){100,50,10};
    public int DailyBaseCap {get;set;}=10000;

    internal PracticeExperienceConfig Clone()=>new()
    {
        Sexual=Sexual,
        Asexual=Asexual,
        Nursery=Nursery,
        Thresholds=Thresholds?.ToList()??new List<int>(),
        MultipliersPercent=MultipliersPercent?.ToList()??new List<int>(),
        DailyBaseCap=DailyBaseCap
    };

    internal bool Valid()
    {
        if(Sexual<0||Sexual>10_000||Asexual<0||Asexual>10_000||Nursery<0||Nursery>10_000||
            DailyBaseCap<1||DailyBaseCap>MaximumDailyBaseCap||Thresholds==null||
            Thresholds.Count!=2||MultipliersPercent==null||MultipliersPercent.Count!=3)
            return false;
        int first=Thresholds[0],second=Thresholds[1];
        if(first<=0||second<=first||second>MaximumThreshold)return false;
        for(int index=0;index<MultipliersPercent.Count;index++)
        {
            int multiplier=MultipliersPercent[index];
            if(multiplier<0||multiplier>MaximumMultiplierPercent)return false;
            if(index>0&&multiplier>MultipliersPercent[index-1])return false;
        }
        return true;
    }
}

/// <summary>B5.3 技术解锁等级配置；观察和原版遗传固定 0 级，基础工作台/人工杂交在经验关闭时安全覆盖为 0 级。</summary>
internal sealed class TechnologyUnlockConfig
{
    public int Codex {get;set;}=0;
    public int Observation {get;set;}=0;
    public int VanillaGenetics {get;set;}=0;
    public int BreedingWorkbench {get;set;}=1;
    public int ArtificialHybridization {get;set;}=1;
    public int GeneBankRecipe {get;set;}=2;
    public int VarietyResearch {get;set;}=3;
    public int ProfessionTier1 {get;set;}=5;
    /// <summary>B6.3 确认：空白承载物/基因工程工作台配方与提取操作解锁等级 Lv.5</summary>
    public int GeneEngineeringBasic {get;set;}=5;
    /// <summary>B6.3 确认：精准等位基因编辑操作解锁等级 Lv.8</summary>
    public int GeneEngineeringAdvanced {get;set;}=8;
    public int ProfessionTier2 {get;set;}=10;

    internal TechnologyUnlockConfig Clone()=>new()
    {
        Codex=Codex,
        Observation=Observation,
        VanillaGenetics=VanillaGenetics,
        BreedingWorkbench=BreedingWorkbench,
        ArtificialHybridization=ArtificialHybridization,
        GeneBankRecipe=GeneBankRecipe,
        VarietyResearch=VarietyResearch,
        ProfessionTier1=ProfessionTier1,
        GeneEngineeringBasic=GeneEngineeringBasic,
        GeneEngineeringAdvanced=GeneEngineeringAdvanced,
        ProfessionTier2=ProfessionTier2
    };

    internal int LevelFor(TechnologyKey key)=>key switch
    {
        TechnologyKey.Codex=>Codex,
        TechnologyKey.Observation=>Observation,
        TechnologyKey.VanillaGenetics=>VanillaGenetics,
        TechnologyKey.BreedingWorkbench=>BreedingWorkbench,
        TechnologyKey.ArtificialHybridization=>ArtificialHybridization,
        TechnologyKey.GeneBankRecipe=>GeneBankRecipe,
        TechnologyKey.VarietyResearch=>VarietyResearch,
        TechnologyKey.ProfessionTier1=>ProfessionTier1,
        TechnologyKey.GeneEngineeringBasic=>GeneEngineeringBasic,
        TechnologyKey.GeneEngineeringAdvanced=>GeneEngineeringAdvanced,
        TechnologyKey.ProfessionTier2=>ProfessionTier2,
        _=>0
    };

    internal bool Valid()
    {
        if(Codex!=0||Observation!=0||VanillaGenetics!=0)return false;
        int[] values=
        {
            Codex,Observation,VanillaGenetics,BreedingWorkbench,ArtificialHybridization,GeneBankRecipe,
            VarietyResearch,ProfessionTier1,GeneEngineeringBasic,GeneEngineeringAdvanced,ProfessionTier2
        };
        int previous=0;
        foreach(int value in values)
        {
            if(value<previous||value>GeneticsSkillConfig.MaximumLevel)return false;
            previous=value;
        }
        return true;
    }
}

/// <summary>B5.3 完整成长配置：真实经验结算与每日实践汇总默认启用，科研/实践经验、递减阈值及技术等级保持既定值。</summary>
internal sealed class ProgressionConfig
{
    internal const int CurrentFormatVersion=1;
    public int FormatVersion {get;set;}=CurrentFormatVersion;
    public bool RealExperienceSettlementEnabled {get;set;}=true;
    public bool DailyPracticeSummaryEnabled {get;set;}=true;
    public ResearchExperienceConfig Research {get;set;}=new();
    public PracticeExperienceConfig Practice {get;set;}=new();
    public TechnologyUnlockConfig Technology {get;set;}=new();

    internal static ProgressionConfig Default()=>new();

    internal ProgressionConfig Clone()=>new()
    {
        FormatVersion=FormatVersion,
        RealExperienceSettlementEnabled=RealExperienceSettlementEnabled,
        DailyPracticeSummaryEnabled=DailyPracticeSummaryEnabled,
        Research=Research?.Clone()??new ResearchExperienceConfig(),
        Practice=Practice?.Clone()??new PracticeExperienceConfig(),
        Technology=Technology?.Clone()??new TechnologyUnlockConfig()
    };

    internal bool Valid()=>FormatVersion==CurrentFormatVersion&&Research!=null&&Practice!=null&&
        Technology!=null&&Research.Valid()&&Practice.Valid()&&Technology.Valid();

    /// <summary>校验配置文本并返回独立副本；不合法时返回 false，调用方使用安全默认值。</summary>
    internal static bool TryParse(string? json,out ProgressionConfig? config)
    {
        config=null;
        if(string.IsNullOrWhiteSpace(json)||json.Length>100_000)return false;
        ProgressionConfig? parsed;
        try
        {
            parsed=JsonSerializer.Deserialize<ProgressionConfig>(json,new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive=true
            });
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        if(parsed==null||!parsed.Valid())return false;
        config=parsed.Clone();
        return true;
    }
}

/// <summary>技术解锁提示分组：同一实际功能使用同一解锁等级与本地化文本，多项同时解锁时逐项提示且不重复。</summary>
internal sealed record TechnologyNoticeGroup(string Key,IReadOnlyList<TechnologyKey> Keys,TechnologyKey PrimaryKey,string MessageKey);

/// <summary>技术配置快照：用于轻量轮询时仅在结算开关或相关技术等级变化后执行配方同步与界面刷新。</summary>
internal readonly record struct TechnologyPolicySnapshot(
    bool SettlementEnabled,
    int WorkbenchConfiguredLevel,
    int HybridizationConfiguredLevel,
    int GeneEngineeringBasic,
    int GeneEngineeringAdvanced);

/// <summary>已知等级与配方知识之间的最小变更。</summary>
internal enum RecipeKnowledgeChange { None, Learn, Remove }

/// <summary>
/// 技术解锁与实际生效等级的统一权限来源：技术提示、制作配方、工作台开放、界面选项与操作执行
/// 均通过本解析器判定。经验结算关闭时基础工作台/人工杂交安全保持 0 级，避免默认关闭导致死锁；
/// 技能等级未知或非法时一律按未解锁（fail-closed）处理。
/// Alpha.2 玩家可见技术路线仅包含已落地技术；预留的种质库配方/品种研究键保留内部定义但退出玩家可见树、
/// 解锁通知与实际权限判定。
/// </summary>
internal static class TechnologyUnlockResolver
{
    internal const float LockedOptionOpacity=0.45f;

    /// <summary>当前版本玩家可见的正式技术键顺序；GeneBankRecipe/VarietyResearch 等预留键不在其中。</summary>
    internal static readonly IReadOnlyList<TechnologyKey> PlayerVisibleTechnologyKeys=new[]
    {
        TechnologyKey.Codex,TechnologyKey.Observation,TechnologyKey.VanillaGenetics,
        TechnologyKey.BreedingWorkbench,TechnologyKey.ArtificialHybridization,
        TechnologyKey.ProfessionTier1,TechnologyKey.GeneEngineeringBasic,
        TechnologyKey.GeneEngineeringAdvanced,TechnologyKey.ProfessionTier2
    };

    /// <summary>Lv.0 起不限等级提供的基础玩法能力（非技术解锁项），随科研概览与技术解锁列表统一显示。</summary>
    internal static readonly IReadOnlyList<string> BaselineCapabilityMessageKeys=new[]
    {
        "progression.overview.capability.gene_bank",
        "progression.overview.capability.variety_registry"
    };

    internal static readonly IReadOnlyList<TechnologyNoticeGroup> NoticeGroups=new[]
    {
        new TechnologyNoticeGroup("breeding",
            new[]{TechnologyKey.BreedingWorkbench,TechnologyKey.ArtificialHybridization},
            TechnologyKey.BreedingWorkbench,"progression.notice.unlock-workbench"),
        new TechnologyNoticeGroup("gene-engineering-basic",
            new[]{TechnologyKey.GeneEngineeringBasic},
            TechnologyKey.GeneEngineeringBasic,"progression.notice.unlock-gene-engineering-basic"),
        new TechnologyNoticeGroup("gene-engineering-advanced",
            new[]{TechnologyKey.GeneEngineeringAdvanced},
            TechnologyKey.GeneEngineeringAdvanced,"progression.notice.unlock-gene-engineering-advanced")
    };

    internal static bool IsPlayerVisibleTechnology(TechnologyKey key)=>key switch
    {
        TechnologyKey.GeneBankRecipe or TechnologyKey.VarietyResearch=>false,
        _=>true
    };

    private static ProgressionConfig SafeConfig(ProgressionConfig? config)=>
        config!=null&&config.Valid()?config:ProgressionConfig.Default();

    internal static TechnologyPolicySnapshot PolicySnapshot(ProgressionConfig? config)
    {
        var safe=SafeConfig(config);
        return new TechnologyPolicySnapshot(safe.RealExperienceSettlementEnabled,
            safe.Technology.BreedingWorkbench,safe.Technology.ArtificialHybridization,
            safe.Technology.GeneEngineeringBasic,safe.Technology.GeneEngineeringAdvanced);
    }

    internal static int ConfiguredWorkbenchLevel(TechnologyUnlockConfig? config)
    {
        if(config==null||!config.Valid())config=ProgressionConfig.Default().Technology;
        return Math.Max(config.BreedingWorkbench,config.ArtificialHybridization);
    }

    /// <summary>当前配置下实际用于工作台配方解锁的等级；真实经验关闭时强制 0 级（不撤销已学配方）。</summary>
    internal static int EffectiveWorkbenchUnlockLevel(ProgressionConfig? config)=>
        EffectiveWorkbenchUnlockLevel(config,config?.RealExperienceSettlementEnabled==true);

    internal static int EffectiveWorkbenchUnlockLevel(ProgressionConfig? config,bool settlementEnabled)
    {
        var safe=SafeConfig(config);
        return settlementEnabled?ConfiguredWorkbenchLevel(safe.Technology):0;
    }

    /// <summary>按技术键读取配置等级（不应用经验关闭安全覆盖）。</summary>
    internal static int ConfiguredLevel(ProgressionConfig? config,TechnologyKey key)=>
        SafeConfig(config).Technology.LevelFor(key);

    /// <summary>按技术键读取统一生效等级；基础工作台/人工杂交共用经验关闭安全覆盖。</summary>
    internal static int EffectiveUnlockLevel(ProgressionConfig? config,TechnologyKey key)=>
        EffectiveUnlockLevel(config,config?.RealExperienceSettlementEnabled==true,key);

    internal static int EffectiveUnlockLevel(ProgressionConfig? config,bool settlementEnabled,TechnologyKey key)
    {
        var safe=SafeConfig(config);
        return key is TechnologyKey.BreedingWorkbench or TechnologyKey.ArtificialHybridization
            ? EffectiveWorkbenchUnlockLevel(safe,settlementEnabled)
            : safe.Technology.LevelFor(key);
    }

    /// <summary>统一权限判定：未知/越界技能等级一律拒绝，不与配置 0 级混淆。</summary>
    internal static bool IsUnlocked(ProgressionConfig? config,int? skillLevel,TechnologyKey key)=>
        IsUnlocked(config,config?.RealExperienceSettlementEnabled==true,skillLevel,key);

    internal static bool IsUnlocked(ProgressionConfig? config,bool settlementEnabled,int? skillLevel,TechnologyKey key)
    {
        if(skillLevel is not int level||!HasKnownSkillLevel(level))return false;
        return level>=EffectiveUnlockLevel(config,settlementEnabled,key);
    }

    internal static bool HasKnownSkillLevel(int? level)=>level is int value&&value>=0&&
        value<=GeneticsSkillConfig.MaximumLevel;

    /// <summary>未知/非法等级不新增、不撤销配方知识；真实已知等级仍严格应用配置门槛。
    /// 配方知识不作为任何育种/工程操作的授权凭证。
    /// </summary>
    internal static RecipeKnowledgeChange ResolveRecipeKnowledge(bool alreadyKnown,int? skillLevel,int requiredLevel)
    {
        if(skillLevel is not int level||!HasKnownSkillLevel(level)||requiredLevel<0||
            requiredLevel>GeneticsSkillConfig.MaximumLevel)return RecipeKnowledgeChange.None;
        bool unlocked=level>=requiredLevel;
        return unlocked
            ?alreadyKnown?RecipeKnowledgeChange.None:RecipeKnowledgeChange.Learn
            :alreadyKnown?RecipeKnowledgeChange.Remove:RecipeKnowledgeChange.None;
    }

    /// <summary>原生 SpaceCore 制作配方的技能条件字段（Data/CraftingRecipes 第五字段）。
    /// 0 级仍由 Base 补发；10 级使用 Base 严格判定，避免 SpaceCore 升级界面以字符串包含判断将 10 误认成 1。
    /// </summary>
    internal static string SpaceCoreRecipeCondition(int requiredLevel)=>
        requiredLevel is >=1 and <=9
            ? GeneticsSkillConfig.StableSkillId+" "+requiredLevel.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : "null";

    internal static bool IsWorkbenchUnlocked(ProgressionConfig? config,int? skillLevel)=>
        IsUnlocked(config,skillLevel,TechnologyKey.BreedingWorkbench);

    internal static bool IsHybridizationUnlocked(ProgressionConfig? config,int? skillLevel)=>
        IsUnlocked(config,skillLevel,TechnologyKey.ArtificialHybridization);

    internal static bool IsGeneEngineeringBasicUnlocked(ProgressionConfig? config,int? skillLevel)=>
        IsUnlocked(config,skillLevel,TechnologyKey.GeneEngineeringBasic);

    internal static bool IsGeneEngineeringAdvancedUnlocked(ProgressionConfig? config,int? skillLevel)=>
        IsUnlocked(config,skillLevel,TechnologyKey.GeneEngineeringAdvanced);

    internal static int GroupUnlockLevel(ProgressionConfig? config,TechnologyNoticeGroup group)=>
        EffectiveUnlockLevel(config,group.PrimaryKey);

    internal static bool IsGroupUnlocked(ProgressionConfig? config,int? skillLevel,TechnologyNoticeGroup group)=>
        IsUnlocked(config,skillLevel,group.PrimaryKey);

    /// <summary>格式化界面与快捷键提示共用的解锁条件文本（所需技术等级与当前等级）。</summary>
    internal static string DescribeRequirement(GeneticsBrowserText text,ProgressionConfig? config,int? skillLevel,
        TechnologyKey key)
    {
        ArgumentNullException.ThrowIfNull(text);
        var safe=SafeConfig(config);
        int required=EffectiveUnlockLevel(safe,key);
        string current=skillLevel is int level&&level>=0&&level<=GeneticsSkillConfig.MaximumLevel
            ?string.Concat("Lv.",level.ToString(System.Globalization.CultureInfo.InvariantCulture))
            :text.Text("technology.unlock.unknown");
        return text.Format("technology.unlock.condition",text.Text("skill.genetics.name"),
            required.ToString(System.Globalization.CultureInfo.InvariantCulture),current);
    }

    internal static bool IsConfiguredUnlocked(TechnologyUnlockConfig? config,TechnologyKey key,int level)
    {
        if(config==null||!config.Valid())config=ProgressionConfig.Default().Technology;
        return level>=config.LevelFor(key);
    }

    internal static bool IsWorkbenchRecipeUnlocked(ProgressionConfig? config,int level,bool settlementEnabled)=>
        level>=EffectiveWorkbenchUnlockLevel(config,settlementEnabled);

    internal static bool ShouldLearnWorkbenchRecipe(bool alreadyKnown,ProgressionConfig? config,int level,bool settlementEnabled)=>
        alreadyKnown||IsWorkbenchRecipeUnlocked(config,level,settlementEnabled);
}
