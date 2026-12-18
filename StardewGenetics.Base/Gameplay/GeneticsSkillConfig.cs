using System.Text.Json;

namespace StardewGenetics.Base;

/// <summary>遗传学技能职业定义：稳定键/完整标识、等级、前置职业、本地化键及图标精灵键。</summary>
internal sealed class GeneticsProfessionDefinition
{
    public string Key {get;set;}="";
    public string FullId {get;set;}="";
    public int Level {get;set;}
    public string? ParentKey {get;set;}
    public string NameKey {get;set;}="";
    public string DescriptionKey {get;set;}="";
    public string IconSpriteKey {get;set;}="";

    internal GeneticsProfessionDefinition Clone()=>new()
    {
        Key=Key,
        FullId=FullId,
        Level=Level,
        ParentKey=ParentKey,
        NameKey=NameKey,
        DescriptionKey=DescriptionKey,
        IconSpriteKey=IconSpriteKey
    };
}

/// <summary>
/// 遗传学职业技能效果方向配置：初始全部保持中性（1.0），仅记录后续接入的参数方向与安全范围，
/// 最终数值待 B10 集中平衡；尚未激活的职业不会改变任何玩法或遗传规则。
/// </summary>
internal sealed class GeneticsProfessionEffectConfig
{
    internal const double Neutral=1.0;
    internal const double MinimumCostMultiplier=0.25;
    internal const double MaximumCostMultiplier=1.0;
    internal const double MinimumEfficiencyMultiplier=1.0;
    internal const double MaximumEfficiencyMultiplier=4.0;
    internal const int MinimumBonusPercent=0;
    internal const int MaximumBonusPercent=100;

    /// <summary>育种家方向：育苗费与人工杂交费倍率（默认 0.75 即 -25%，范围 0.25..1.0）。</summary>
    public double TraditionalBreedingCostMultiplier {get;set;}=0.75;

    /// <summary>选育专家方向：提高筛选与定向选育效率（效率倍率，中性 1.0，范围 1.0..4.0）。</summary>
    public double SelectionEfficiencyMultiplier {get;set;}=Neutral;

    /// <summary>繁育专家方向：受控无性繁殖产出倍率（默认 1.25 即 +25%，范围 1.0..4.0）。</summary>
    public double PropagationEfficiencyMultiplier {get;set;}=1.25;

    /// <summary>繁育专家方向：育苗资源消耗倍率（默认 0.8 即 -20%，范围 0.25..1.0）。</summary>
    public double NurseryResourceCostMultiplier {get;set;}=0.8;

    /// <summary>研究员方向：降低科研与检测成本（成本倍率，中性 1.0，范围 0.25..1.0）。</summary>
    public double ResearchAndDetectionCostMultiplier {get;set;}=Neutral;

    /// <summary>基因工程师方向：降低基因工程综合金币费用（默认 0.75 即 -25%，范围 0.25..1.0；不折扣承载物消耗）。</summary>
    public double GeneEngineeringCostMultiplier {get;set;}=0.75;

    /// <summary>遗传学家方向：提高遗传分析与科研效率（效率倍率，中性 1.0，范围 1.0..4.0）。</summary>
    public double GeneticAnalysisEfficiencyMultiplier {get;set;}=Neutral;

    /// <summary>B5.3 研究员已接线效果：仅科研经验加成百分比（0..100，默认 25），不作用于实践。</summary>
    public int ResearcherResearchExperienceBonusPercent {get;set;}=25;

    /// <summary>B5.3 选育专家已接线效果：实验批次尝试容量加成百分比（0..100，默认 50），Host 仍校验上限。</summary>
    public int SelectionBatchCapacityBonusPercent {get;set;}=50;

    internal GeneticsProfessionEffectConfig Clone()=>new()
    {
        TraditionalBreedingCostMultiplier=TraditionalBreedingCostMultiplier,
        SelectionEfficiencyMultiplier=SelectionEfficiencyMultiplier,
        PropagationEfficiencyMultiplier=PropagationEfficiencyMultiplier,
        NurseryResourceCostMultiplier=NurseryResourceCostMultiplier,
        ResearchAndDetectionCostMultiplier=ResearchAndDetectionCostMultiplier,
        GeneEngineeringCostMultiplier=GeneEngineeringCostMultiplier,
        GeneticAnalysisEfficiencyMultiplier=GeneticAnalysisEfficiencyMultiplier,
        ResearcherResearchExperienceBonusPercent=ResearcherResearchExperienceBonusPercent,
        SelectionBatchCapacityBonusPercent=SelectionBatchCapacityBonusPercent
    };

    internal bool Valid()=>
        InRange(TraditionalBreedingCostMultiplier,MinimumCostMultiplier,MaximumCostMultiplier)&&
        InRange(SelectionEfficiencyMultiplier,MinimumEfficiencyMultiplier,MaximumEfficiencyMultiplier)&&
        InRange(PropagationEfficiencyMultiplier,MinimumEfficiencyMultiplier,MaximumEfficiencyMultiplier)&&
        InRange(NurseryResourceCostMultiplier,MinimumCostMultiplier,MaximumCostMultiplier)&&
        InRange(ResearchAndDetectionCostMultiplier,MinimumCostMultiplier,MaximumCostMultiplier)&&
        InRange(GeneEngineeringCostMultiplier,MinimumCostMultiplier,MaximumCostMultiplier)&&
        InRange(GeneticAnalysisEfficiencyMultiplier,MinimumEfficiencyMultiplier,MaximumEfficiencyMultiplier)&&
        ResearcherResearchExperienceBonusPercent>=MinimumBonusPercent&&
        ResearcherResearchExperienceBonusPercent<=MaximumBonusPercent&&
        SelectionBatchCapacityBonusPercent>=MinimumBonusPercent&&
        SelectionBatchCapacityBonusPercent<=MaximumBonusPercent;

    private static bool InRange(double value,double minimum,double maximum)=>
        double.IsFinite(value)&&value>=minimum&&value<=maximum;
}

/// <summary>
/// 遗传学科研技能配置契约：固定技能 ID、1～10 级严格递增累计经验曲线及 5/10 级职业结构；
/// 仅提供独立于外部技能框架的纯数据校验与安全默认值，不包含任何注册/持久化/经验写入实现。
/// </summary>
internal sealed class GeneticsSkillConfig
{
    internal const int CurrentFormatVersion=1;
    internal const int MaximumLevel=10;
    internal const string StableSkillId="StardewGenetics.Base.genetics";
    internal const string SkillNameKey="skill.genetics.name";
    internal const string SkillDescriptionKey="skill.genetics.description";
    internal const string IconTextureAsset="Mods/StardewGenetics.Base/Sprites/genetics_skill";
    internal const string SkillIconSprite="skill";
    internal const string ProfessionIdPrefix=BaseOfficialContent.OwnerId+".profession.";
    internal const int MaximumExperienceThreshold=10_000_000;

    /// <summary>原版风格 1～10 级累计经验阈值默认值：100、380、770、1300、2150、3300、4800、6900、10000、15000。</summary>
    internal static readonly int[] DefaultExperienceCurve=
    {
        100,380,770,1300,2150,3300,4800,6900,10000,15000
    };

    private static readonly (string Key,int Level,string? ParentKey)[] ProfessionLayout=
    {
        ("breeder",5,null),
        ("researcher",5,null),
        ("selection_expert",10,"breeder"),
        ("propagation_expert",10,"breeder"),
        ("gene_engineer",10,"researcher"),
        ("geneticist",10,"researcher")
    };

    public int FormatVersion {get;set;}=CurrentFormatVersion;
    public string SkillId {get;set;}=StableSkillId;
    public string NameKey {get;set;}=SkillNameKey;
    public string DescriptionKey {get;set;}=SkillDescriptionKey;
    public string IconTexture {get;set;}=IconTextureAsset;
    public string IconSpriteKey {get;set;}=SkillIconSprite;
    public int MaxLevel {get;set;}=MaximumLevel;
    public List<int> ExperienceCurve {get;set;}=DefaultExperienceCurve.ToList();
    public List<GeneticsProfessionDefinition> Professions {get;set;}=DefaultProfessions();
    public GeneticsProfessionEffectConfig Effects {get;set;}=new();

    internal static GeneticsSkillConfig Default()=>new();

    internal static string ProfessionFullIdFor(string key)=>ProfessionIdPrefix+key;

    internal static string ProfessionNameKeyFor(string key)=>"skill.genetics.profession."+key+".name";

    internal static string ProfessionDescriptionKeyFor(string key)=>"skill.genetics.profession."+key+".description";

    internal static string ProfessionIconSpriteKeyFor(string key)=>key;

    internal static List<GeneticsProfessionDefinition> DefaultProfessions()=>
        ProfessionLayout.Select(item=>new GeneticsProfessionDefinition
        {
            Key=item.Key,
            FullId=ProfessionFullIdFor(item.Key),
            Level=item.Level,
            ParentKey=item.ParentKey,
            NameKey=ProfessionNameKeyFor(item.Key),
            DescriptionKey=ProfessionDescriptionKeyFor(item.Key),
            IconSpriteKey=ProfessionIconSpriteKeyFor(item.Key)
        }).ToList();

    internal GeneticsSkillConfig Clone()=>new()
    {
        FormatVersion=FormatVersion,
        SkillId=SkillId,
        NameKey=NameKey,
        DescriptionKey=DescriptionKey,
        IconTexture=IconTexture,
        IconSpriteKey=IconSpriteKey,
        MaxLevel=MaxLevel,
        ExperienceCurve=ExperienceCurve?.ToList()??new List<int>(),
        Professions=Professions?.Where(item=>item!=null).Select(item=>item.Clone()).ToList()
            ??new List<GeneticsProfessionDefinition>(),
        Effects=Effects?.Clone()??new GeneticsProfessionEffectConfig()
    };

    internal bool Valid()
    {
        if(FormatVersion!=CurrentFormatVersion||
            !string.Equals(SkillId,StableSkillId,StringComparison.Ordinal)||
            !string.Equals(NameKey,SkillNameKey,StringComparison.Ordinal)||
            !string.Equals(DescriptionKey,SkillDescriptionKey,StringComparison.Ordinal)||
            !string.Equals(IconTexture,IconTextureAsset,StringComparison.Ordinal)||
            !string.Equals(IconSpriteKey,SkillIconSprite,StringComparison.Ordinal)||
            MaxLevel!=MaximumLevel||ExperienceCurve==null||ExperienceCurve.Count!=MaximumLevel||
            Professions==null||Professions.Count!=ProfessionLayout.Length||Effects==null||!Effects.Valid())
            return false;
        int previous=0;
        foreach(int threshold in ExperienceCurve)
        {
            if(threshold<=previous||threshold>MaximumExperienceThreshold)return false;
            previous=threshold;
        }
        var expected=ProfessionLayout.ToDictionary(item=>item.Key,StringComparer.Ordinal);
        var keys=new HashSet<string>(StringComparer.Ordinal);
        var fullIds=new HashSet<string>(StringComparer.Ordinal);
        foreach(var profession in Professions)
        {
            if(profession==null||string.IsNullOrWhiteSpace(profession.Key)||
                !keys.Add(profession.Key)||!expected.TryGetValue(profession.Key,out var layout)||
                profession.Level!=layout.Level||
                !string.Equals(profession.ParentKey,layout.ParentKey,StringComparison.Ordinal)||
                !string.Equals(profession.FullId,ProfessionFullIdFor(profession.Key),StringComparison.Ordinal)||
                !fullIds.Add(profession.FullId)||
                !string.Equals(profession.NameKey,ProfessionNameKeyFor(profession.Key),StringComparison.Ordinal)||
                !string.Equals(profession.DescriptionKey,ProfessionDescriptionKeyFor(profession.Key),StringComparison.Ordinal)||
                !string.Equals(profession.IconSpriteKey,ProfessionIconSpriteKeyFor(profession.Key),StringComparison.Ordinal))
                return false;
        }
        return keys.Count==expected.Count;
    }

    internal static bool TryParse(string? json,out GeneticsSkillConfig? config)
    {
        config=null;
        if(string.IsNullOrWhiteSpace(json)||json.Length>100_000)return false;
        GeneticsSkillConfig? parsed;
        try
        {
            parsed=JsonSerializer.Deserialize<GeneticsSkillConfig>(json,new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive=true
            });
        }
        catch(JsonException){return false;}
        catch(NotSupportedException){return false;}
        catch(ArgumentException){return false;}
        if(parsed==null||!parsed.Valid())return false;
        config=parsed;
        return true;
    }
}
