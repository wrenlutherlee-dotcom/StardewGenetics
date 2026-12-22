using System.Globalization;

namespace StardewGenetics.Base;

/// <summary>单次 SpaceCore 经验调用结果：正常返回、不可用、拒绝或异常/不确定；调用方绝不据此重试或补发。</summary>
internal enum ExperienceApplyResult
{
    Applied=0,
    Unavailable=1,
    Rejected=2,
    Uncertain=3
}

/// <summary>
/// 经验写入/职业查询的唯一游戏适配接口；实现只允许集中在 SpaceCore 适配边界，
/// 纯进度引擎通过此接口测试且不依赖第三方类型。
/// </summary>
internal interface ISkillExperienceGateway
{
    bool IsAvailable {get;}
    bool HasProfession(string key);
    ExperienceApplyResult TryAddExperienceOnce(int amount);
}

/// <summary>SpaceCore 权威技能进度的只读快照：用于界面概览与运行期升级提示，不写入或缓存为存档事实。</summary>
internal sealed record SkillProgressSnapshot(int Level,int Experience,int MaxLevel,IReadOnlyList<int> ExperienceCurve)
{
    internal bool Valid()=>MaxLevel==GeneticsSkillConfig.MaximumLevel&&Level>=0&&Level<=MaxLevel&&
        LevelFromExperience(Experience,ExperienceCurve)!=null;

    /// <summary>与 SpaceCore 基础等级阈值计算等价，仅接受完整有效的实时注册曲线和权威经验。</summary>
    internal static int? LevelFromExperience(int experience,IReadOnlyList<int>? curve)
    {
        if(experience<0||curve==null||curve.Count!=GeneticsSkillConfig.MaximumLevel)return null;
        int previous=0,level=0;
        foreach(int threshold in curve)
        {
            if(threshold<=previous||threshold>GeneticsSkillConfig.MaximumExperienceThreshold)return null;
            if(experience>=threshold)level++;
            previous=threshold;
        }
        return level;
    }
}

/// <summary>科研概览分组：仅含本地化安全文本，不携带内部事实键或隐藏遗传信息。</summary>
internal sealed record ProgressionOverviewGroup(string Header,IReadOnlyList<string> Lines);

/// <summary>科研概览纯数据模型，供图鉴视图模型与自动化测试复用。</summary>
internal sealed class ProgressionOverview
{
    internal string Title {get;init;}="";
    internal string SettlementStatus {get;init;}="";
    internal IReadOnlyList<ProgressionOverviewGroup> Groups {get;init;}=Array.Empty<ProgressionOverviewGroup>();
}

/// <summary>
/// 科研概览构建器：从 SpaceCore 进度快照、职业状态与 Codex 主机进度记录生成显示文本。
/// 严格区分已生效/计划/受阻效果，不把模拟、关闭期间未发放或调用不确定显示为已获得；
/// 客机不展示私有贡献，不输出内部标识、事实键或固定经验奖励表。
/// </summary>
internal static class ProgressionOverviewBuilder
{
    internal const int RecentDisplayLimit=6;

    private static readonly (string Key,string NameKey)[] ProfessionOrder=
    {
        ("breeder","skill.genetics.profession.breeder.name"),
        ("researcher","skill.genetics.profession.researcher.name"),
        ("selection_expert","skill.genetics.profession.selection_expert.name"),
        ("propagation_expert","skill.genetics.profession.propagation_expert.name"),
        ("gene_engineer","skill.genetics.profession.gene_engineer.name"),
        ("geneticist","skill.genetics.profession.geneticist.name")
    };

    internal static ProgressionOverview Build(CodexSession? session,ProgressionConfig? progressionConfig,
        GeneticsSkillConfig? skillConfig,GeneticsBrowserText text,string? playerId,
        SkillProgressSnapshot? progress,IReadOnlyCollection<string>? activeProfessions)
    {
        ArgumentNullException.ThrowIfNull(text);
        var config=progressionConfig!=null&&progressionConfig.Valid()?progressionConfig:ProgressionConfig.Default();
        var skill=skillConfig!=null&&skillConfig.Valid()?skillConfig:GeneticsSkillConfig.Default();
        bool guest=session?.Role==CodexSessionRole.Guest;
        var groups=new List<ProgressionOverviewGroup>
        {
            BuildSkillGroup(config,text,progress,guest),
            BuildProfessionGroup(skill,text,activeProfessions),
            BuildTechnologyGroup(config,text,progress),
            BuildPersonalGroup(session,text,playerId,guest),
            BuildRecentGroup(session,text,playerId,guest)
        };
        return new ProgressionOverview
        {
            Title=text.Text("progression.overview.title"),
            SettlementStatus=text.Text(guest
                ?"progression.overview.settlement.guest"
                :config.RealExperienceSettlementEnabled
                    ?"progression.overview.settlement.enabled"
                    :"progression.overview.settlement.disabled"),
            Groups=groups.AsReadOnly()
        };
    }

    private static ProgressionOverviewGroup BuildSkillGroup(ProgressionConfig config,GeneticsBrowserText text,
        SkillProgressSnapshot? progress,bool guest)
    {
        var lines=new List<string>();
        if(progress!=null&&progress.Valid())
        {
            lines.Add(text.Format("progression.overview.skill.level",progress.Level,progress.MaxLevel));
            if(progress.Level>=progress.MaxLevel)
                lines.Add(text.Format("progression.overview.skill.max",progress.Experience));
            else
            {
                int next=progress.ExperienceCurve[progress.Level];
                int current=progress.Level==0?0:progress.ExperienceCurve[progress.Level-1];
                lines.Add(text.Format("progression.overview.skill.next",progress.Experience,next,current));
            }
        }
        else
        {
            lines.Add(text.Text("progression.overview.skill.unavailable"));
        }
        lines.Add(text.Text(guest?"progression.overview.settlement.guest":
            config.RealExperienceSettlementEnabled?"progression.overview.settlement.enabled":
                "progression.overview.settlement.disabled"));
        return new ProgressionOverviewGroup(text.Text("progression.overview.skill.header"),lines.AsReadOnly());
    }

    private static ProgressionOverviewGroup BuildProfessionGroup(GeneticsSkillConfig skill,GeneticsBrowserText text,
        IReadOnlyCollection<string>? activeProfessions)
    {
        var active=activeProfessions==null
            ?null
            :new HashSet<string>(activeProfessions.Where(key=>!string.IsNullOrWhiteSpace(key)),StringComparer.Ordinal);
        var effects=skill.Effects;
        int breederReduction=Math.Clamp((int)Math.Round((1.0-effects.TraditionalBreedingCostMultiplier)*100,
            MidpointRounding.AwayFromZero),0,100);
        int propagationBonus=Math.Clamp((int)Math.Round((effects.PropagationEfficiencyMultiplier-1.0)*100,
            MidpointRounding.AwayFromZero),0,400);
        int nurseryResourceReduction=Math.Clamp((int)Math.Round((1.0-effects.NurseryResourceCostMultiplier)*100,
            MidpointRounding.AwayFromZero),0,100);
        var lines=new List<string>();
        if(active==null)lines.Add(text.Text("progression.overview.profession.unavailable"));
        foreach(var (key,nameKey) in ProfessionOrder)
        {
            string name=text.Text(nameKey);
            bool isActive=active!=null&&active.Contains(key);
            string state=active==null?text.Text("progression.overview.profession.unknown"):
                isActive?text.Text("progression.overview.profession.active"):
                text.Text("progression.overview.profession.inactive");
            string effect=key switch
            {
                "breeder"=>text.Format(isActive?"progression.overview.effect.breeder-active":
                    "progression.overview.effect.breeder-inactive",breederReduction),
                "researcher"=>text.Format(isActive?"progression.overview.effect.researcher-active":
                    "progression.overview.effect.researcher-inactive",effects.ResearcherResearchExperienceBonusPercent),
                "selection_expert"=>text.Format(isActive?"progression.overview.effect.selection-active":
                    "progression.overview.effect.selection-inactive",effects.SelectionBatchCapacityBonusPercent),
                "propagation_expert"=>text.Format(isActive?"progression.overview.effect.propagation-active":
                    "progression.overview.effect.propagation-inactive",propagationBonus,nurseryResourceReduction),
                "gene_engineer"=>text.Text("progression.overview.effect.gene-engineer"),
                "geneticist"=>text.Text("progression.overview.effect.geneticist"),
                _=>string.Empty
            };
            lines.Add($"{name} [{state}] {effect}");
        }
        return new ProgressionOverviewGroup(text.Text("progression.overview.profession.header"),lines.AsReadOnly());
    }

    private static ProgressionOverviewGroup BuildTechnologyGroup(ProgressionConfig config,GeneticsBrowserText text,
        SkillProgressSnapshot? progress)
    {
        bool settlementEnabled=config.RealExperienceSettlementEnabled;
        int level=progress!=null&&progress.Valid()?progress.Level:0;
        bool hasProfile=progress!=null&&progress.Valid();
        var lines=new List<string>();
        foreach(TechnologyKey key in TechnologyUnlockResolver.PlayerVisibleTechnologyKeys)
        {
            int configured=config.Technology.LevelFor(key);
            string name=text.Text("progression.overview.tech.key."+TechnologyKeyName(key));
            if(key is TechnologyKey.Codex or TechnologyKey.Observation or TechnologyKey.VanillaGenetics)
            {
                lines.Add(text.Format("progression.overview.tech.line.unlocked",name,0));
                if(key==TechnologyKey.VanillaGenetics)
                {
                    foreach(string capabilityKey in TechnologyUnlockResolver.BaselineCapabilityMessageKeys)
                        lines.Add(text.Format("progression.overview.tech.line.unlocked",text.Text(capabilityKey),0));
                }
                continue;
            }
            if(key is TechnologyKey.BreedingWorkbench or TechnologyKey.ArtificialHybridization)
            {
                int effective=TechnologyUnlockResolver.EffectiveWorkbenchUnlockLevel(config,settlementEnabled);
                if(!settlementEnabled&&configured>0)
                {
                    lines.Add(text.Format("progression.overview.tech.line.safety",name,effective,configured));
                }
                else
                {
                    bool unlocked=hasProfile&&level>=effective;
                    lines.Add(text.Format(unlocked
                        ?"progression.overview.tech.line.unlocked"
                        :"progression.overview.tech.line.locked",name,effective));
                }
                continue;
            }
            if(key is TechnologyKey.ProfessionTier1 or TechnologyKey.ProfessionTier2)
            {
                int nativeLevel=key==TechnologyKey.ProfessionTier1?5:10;
                bool unlocked=hasProfile&&level>=nativeLevel;
                lines.Add(text.Format(unlocked
                    ?"progression.overview.tech.line.native-unlocked"
                    :"progression.overview.tech.line.native-locked",name,nativeLevel,configured));
                continue;
            }
            if(key is TechnologyKey.GeneEngineeringBasic or TechnologyKey.GeneEngineeringAdvanced)
            {
                int effective=TechnologyUnlockResolver.EffectiveUnlockLevel(config,key);
                bool unlocked=hasProfile&&level>=effective;
                lines.Add(text.Format(unlocked
                    ?"progression.overview.tech.line.unlocked"
                    :"progression.overview.tech.line.locked",name,effective));
            }
        }
        return new ProgressionOverviewGroup(text.Text("progression.overview.technology.header"),lines.AsReadOnly());
    }

    private static ProgressionOverviewGroup BuildPersonalGroup(CodexSession? session,GeneticsBrowserText text,
        string? playerId,bool guest)
    {
        var lines=new List<string>();
        if(guest)
        {
            lines.Add(text.Text("progression.overview.personal.guest"));
            return new ProgressionOverviewGroup(text.Text("progression.overview.personal.header"),lines.AsReadOnly());
        }
        if(session?.State==null||!ContributionIdentity.ValidToken(playerId))
        {
            lines.Add(text.Text("progression.overview.personal.unavailable"));
            return new ProgressionOverviewGroup(text.Text("progression.overview.personal.header"),lines.AsReadOnly());
        }
        var awards=session.State.ResearchAwards.Where(item=>
            string.Equals(item.PlayerId,playerId,StringComparison.Ordinal)).ToArray();
        lines.Add(text.Format("progression.overview.personal.total",awards.Length));
        foreach(ResearchKind kind in Enum.GetValues<ResearchKind>())
        {
            int count=awards.Count(item=>item.Kind==kind);
            if(count>0)lines.Add($"{ResearchKindLabel(kind,text)}: {count}");
        }
        int legacy=session.State.Contributions.Count(item=>
            string.Equals(item.PlayerId,playerId,StringComparison.Ordinal));
        if(legacy>0)lines.Add(text.Format("progression.overview.personal.legacy",legacy));
        return new ProgressionOverviewGroup(text.Text("progression.overview.personal.header"),lines.AsReadOnly());
    }

    private static ProgressionOverviewGroup BuildRecentGroup(CodexSession? session,GeneticsBrowserText text,
        string? playerId,bool guest)
    {
        var lines=new List<string>();
        if(guest)
        {
            lines.Add(text.Text("progression.overview.recent.guest"));
            return new ProgressionOverviewGroup(text.Text("progression.overview.recent.header"),lines.AsReadOnly());
        }
        if(session?.State==null||!ContributionIdentity.ValidToken(playerId))
        {
            lines.Add(text.Text("progression.overview.personal.unavailable"));
            return new ProgressionOverviewGroup(text.Text("progression.overview.recent.header"),lines.AsReadOnly());
        }
        var recent=session.State.ResearchAwards
            .Where(item=>string.Equals(item.PlayerId,playerId,StringComparison.Ordinal))
            .OrderByDescending(item=>item.GameDay)
            .ThenByDescending(item=>item.AwardId,StringComparer.Ordinal)
            .Take(RecentDisplayLimit)
            .ToArray();
        if(recent.Length==0)
        {
            lines.Add(text.Text("progression.overview.recent.empty"));
            return new ProgressionOverviewGroup(text.Text("progression.overview.recent.header"),lines.AsReadOnly());
        }
        foreach(var award in recent)
        {
            string status=award.RewardState switch
            {
                ResearchRewardState.Granted=>text.Text("progression.overview.award.granted"),
                ResearchRewardState.Attempted=>text.Text("progression.overview.award.attempted"),
                _=>text.Text("progression.overview.award.unsettled")
            };
            lines.Add(text.Format("progression.overview.recent.line",
                ResearchKindLabel(award.Kind,text),award.GameDay,status));
        }
        return new ProgressionOverviewGroup(text.Text("progression.overview.recent.header"),lines.AsReadOnly());
    }

    internal static string ResearchKindLabel(ResearchKind kind,GeneticsBrowserText text)=>kind switch
    {
        ResearchKind.Species=>text.Text("progression.research.kind.species"),
        ResearchKind.Allele=>text.Text("progression.research.kind.allele"),
        ResearchKind.Trait=>text.Text("progression.research.kind.trait"),
        ResearchKind.Structure=>text.Text("progression.research.kind.structure"),
        ResearchKind.RareMutation=>text.Text("progression.research.kind.rare_mutation"),
        ResearchKind.CrossSpeciesHybrid=>text.Text("progression.research.kind.cross_species_hybrid"),
        ResearchKind.StableVariety=>text.Text("progression.research.kind.stable_variety"),
        ResearchKind.Commission=>text.Text("progression.research.kind.commission"),
        ResearchKind.GeneEngineering=>text.Text("progression.research.kind.gene_engineering"),
        _=>text.Text("progression.research.kind.unknown")
    };

    private static string TechnologyKeyName(TechnologyKey key)=>key switch
    {
        TechnologyKey.Codex=>"codex",
        TechnologyKey.Observation=>"observation",
        TechnologyKey.VanillaGenetics=>"vanilla_genetics",
        TechnologyKey.BreedingWorkbench=>"breeding_workbench",
        TechnologyKey.ArtificialHybridization=>"artificial_hybridization",
        TechnologyKey.GeneBankRecipe=>"gene_bank_recipe",
        TechnologyKey.VarietyResearch=>"variety_research",
        TechnologyKey.ProfessionTier1=>"profession_tier1",
        TechnologyKey.GeneEngineeringBasic=>"gene_engineering_basic",
        TechnologyKey.GeneEngineeringAdvanced=>"gene_engineering_advanced",
        TechnologyKey.ProfessionTier2=>"profession_tier2",
        _=>"unknown"
    };
}
