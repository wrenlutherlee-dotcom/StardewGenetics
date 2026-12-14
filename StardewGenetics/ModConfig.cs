using StardewGenetics.Core.Data;

namespace StardewGenetics;

/// <summary>玩家可独立控制的信息展示、功能权限和遗传平衡参数。</summary>
public sealed class ModConfig
{
    /// <summary>用于补写旧版玩家配置中新增加的繁殖设置。</summary>
    public int ReproductionVersion { get; set; }
    /// <summary>快捷键默认值迁移版本。</summary>
    public int ShortcutVersion { get; set; }
    /// <summary>启动或读档时选择有效难度。</summary>
    public string Difficulty { get; set; } = "Normal";
    /// <summary>自定义难度继承的预设。</summary>
    public string CustomBase { get; set; } = "Normal";
    /// <summary>仅覆盖自定义模式填入的参数。</summary>
    public DifficultyProfile CustomOverrides { get; set; } = new();
    internal EffectiveSettings Rules { get; private set; } = new();
    internal static IEnumerable<string> Technologies => Defaults.Keys;
    internal static bool IsTechnology(string key) => Defaults.ContainsKey(key);

    /// <summary>解析预设并应用于刚加载的遗传数据，不回写预设值到个人配置。</summary>
    public void ResolveDifficulty(GeneticsConfig config, string json)
    {
        Rules = EffectiveSettings.Load(json,this);
        Rules.Apply(config);
    }

    /// <summary>显示偏好只能进一步隐藏已获授权的信息。未接入鉴定的样本默认未知。</summary>
    public bool Visible(GeneticInfo info, int level, bool identified = false)
    {
        if (info is GeneticInfo.Genotype or GeneticInfo.GameteComposition or GeneticInfo.Chromosomes && !ShowGenotype ||
            info is GeneticInfo.Phenotype or GeneticInfo.GeneticStability or GeneticInfo.MutationDetails && !ShowPhenotype)
            return false;
        int threshold = Required(info switch
        {
            GeneticInfo.Pedigree => "Family",
            GeneticInfo.Ploidy or GeneticInfo.Chromosomes or GeneticInfo.GeneticStability or GeneticInfo.MutationDetails => "Ploidy",
            GeneticInfo.GameteComposition => "Extract",
            GeneticInfo.CompatibilityDetails => "Combine",
            GeneticInfo.OffspringPrediction => "Statistics",
            GeneticInfo.Phenotype => "Natural",
            _ => "Genotype"
        });
        return Rules.Policy(info) switch
        {
            "Visible" => true,
            "ResearchUnlocked" => level >= threshold,
            "IdentificationRequired" => identified && level >= threshold,
            _ => false
        };
    }

    internal bool CanDiagnose(int level) => Visible(GeneticInfo.Ploidy,level) &&
        Visible(GeneticInfo.Genotype,level) && Visible(GeneticInfo.CompatibilityDetails,level) &&
        Visible(GeneticInfo.MutationDetails,level) && Visible(GeneticInfo.Chromosomes,level);


    /// <summary>允许通过 sg_inspect 查看未解锁的完整调试数据。</summary>
    public bool DeveloperMode { get; set; }

    /// <summary>每次工作台自交消耗同一堆的实验植株数量。</summary>
    public int SelfCost { get; set; } = 1;

    /// <summary>每件成熟收获物培育一株实验植株的费用，单位为金币。</summary>
    public int NurseryFee { get; set; } = 20;

    /// <summary>预览和提交共用同一费用，防止无成本育苗和批量溢出。</summary>
    public long NurseryTotal(int count) => (long)Math.Ceiling(Math.Clamp(NurseryFee, 1, 9999) * Rules.NurseryCostRate) * Math.Max(0, count);

    /// <summary>默认制种方式，Self 为自交，Clone 为无性克隆。</summary>
    public string SeedMakerMode { get; set; } = "Clone";
    /// <summary>按种子 ID 覆盖制种方式。</summary>
    public Dictionary<string,string> SeedMakerModes { get; set; } = new();
    /// <summary>判断作物是否按收获物原样制种。</summary>
    public bool Clones(string id) => string.Equals(SeedMakerModes?.GetValueOrDefault(id) ?? SeedMakerMode,
        "Clone", StringComparison.OrdinalIgnoreCase);

    /// <summary>默认授粉规则。</summary>
    public PollinationRule Pollination { get; set; } = new();
    /// <summary>按种子 ID 替换默认授粉规则。</summary>
    public Dictionary<string, PollinationRule> CropPollination { get; set; } = new();

    /// <summary>默认自然繁殖方式。</summary>
    public string NaturalReproduction { get; set; } = "Both";
    /// <summary>以种子 ID 为键的自然繁殖方式覆盖。</summary>
    public Dictionary<string,string> CropReproduction { get; set; } = new();

    /// <summary>只限田间授粉，不改变人工育种资格。</summary>
    public PollinationRule NaturalRule(string source)
    {
        string? mode = CropReproduction?.GetValueOrDefault(source);
        return (CropPollination?.GetValueOrDefault(source) ?? Pollination ?? new()).Restrict(
            mode is "Both" or "SelfOnly" or "CrossOnly" or "Sterile" ? mode : NaturalReproduction);
    }
    /// <summary>移栽实验植株节省的首次生长天数。</summary>
    public int SeedlingDays { get; set; } = 1;
    /// <summary>仅缩短首次生长，至少保留一天。</summary>
    public int TransplantDays(int days, bool breeder = false) =>
        Math.Max(1, days - Math.Clamp(SeedlingDays, 0, Math.Max(0, days)) - (breeder ? 1 : 0));

    private static readonly Dictionary<string,int> Defaults = new()
    {
        ["Natural"]=0, ["Self"]=1, ["Cross"]=1, ["Nursery"]=1, ["Family"]=2, ["Statistics"]=2,
        ["Partial"]=3, ["Genotype"]=4, ["Extract"]=5, ["Combine"]=6, ["Ploidy"]=7, ["Split"]=7,
        ["Copy"]=8, ["Cut"]=8, ["Separate"]=8, ["Delete"]=9, ["Insert"]=9,
        ["AdvancedEngineering"]=10, ["Induce"]=10, ["Purify"]=10, ["Universal"]=10
    };
    /// <summary>跨来源时按位点 ID 对应，重新读档生效。</summary>
    public bool? IgnoreCoordinates { get; set; }
    /// <summary>萌发允许缺少的染色体副本总数，重新读档生效。</summary>
    public int? MaxMissingChromosomes { get; set; }

    /// <summary>技术名称与最低科研等级。</summary>
    public Dictionary<string,int> ResearchLevels { get; set; } = new(Defaults);
    internal int Required(string key)
    {
        // 突破所需技术必须能在突破前使用。
        int ceiling = key switch
        {
            "Self" or "Nursery" => 4,
            "Extract" or "Combine" or "Cut" or "Copy" or "Separate" or "Insert" or "Delete" => 9,
            _ => 10
        };
        int fallback = Defaults.GetValueOrDefault(key);
        int required = Rules.Levels.GetValueOrDefault(key,ResearchLevels?.GetValueOrDefault(key, fallback) ?? fallback);
        return Math.Clamp(required, 0, ceiling);
    }
    internal int SelfUnits => Math.Clamp(Rules.SelfCost ?? SelfCost, 1, 999);

    /// <summary>打开科研中心的 SMAPI 按键名称，旧配置默认补入 F8。</summary>
    public string? ResearchCenterKey { get; set; }
    /// <summary>资源库快捷键，None 禁用。</summary>
    public string GeneBankKey { get; set; } = "F8";
    /// <summary>Free、PlacedTerminal 或 PhysicalOnly。</summary>
    public string GeneBankAccess { get; set; } = "PlacedTerminal";
    /// <summary>资源库按可见家系与世代细分；默认仅显示基因型分组。</summary>
    public bool GeneBankDetailedClassification { get; set; } = false;
    /// <summary>指向植株并按此键提取，None 禁用。</summary>
    public string UprootKey { get; set; } = "MouseRight";
    /// <summary>提取实验植株时需要按住的修饰键。</summary>
    public string UprootModifier { get; set; } = "LeftShift";
    /// <summary>提取前至少经历的实际生长天数，不能低于一天。</summary>
    public int UprootDays { get; set; } = 1;

    /// <summary>按已完成阶段及当前阶段累计苗龄，再生倒计时不算新生长天数。</summary>
    public static int GrowthDays(IEnumerable<int> phases, int current, int elapsed, bool regrowing) =>
        phases.Take(Math.Max(0, current)).Sum(d => Math.Max(0, d)) + (regrowing ? 0 : Math.Max(0, elapsed));

    /// <summary>幼苗不能在种下当天提取。</summary>
    public bool CanUproot(int grownDays) => grownDays >= Math.Max(1, UprootDays);
    /// <summary>显示当前基因组的性状效果。</summary>
    public bool ShowPhenotype { get; set; } = true;
    /// <summary>显示基因型与配子副本。</summary>
    public bool ShowGenotype { get; set; } = true;
    /// <summary>调试时放行配子工程操作，不解锁亲本完整分离或工程配方。</summary>
    public bool EnableGeneEngineering { get; set; }
    /// <summary>允许稳定性位点发生自然突变。</summary>
    public bool AllowStabilityMutation { get; set; }
    /// <summary>非商店掉落和奖励中的新种子每堆变异概率。</summary>
    public double? RewardSeedVariantChance { get; set; }
    /// <summary>按商店编号设置种子及作物每件出现变异的概率，星号用于其他商店。</summary>
    public Dictionary<string, double> ShopVariantChances { get; set; } = new();

    /// <summary>取得当前商店的单件变异概率。</summary>
    public double ShopChance(string? shopId) =>
        ShopVariantChances.GetValueOrDefault(shopId ?? "*", ShopVariantChances.GetValueOrDefault("*"));
    /// <summary>独立提取异常分离概率。</summary>
    public double? AbnormalSegregationChance { get; set; }
    /// <summary>普通组合直接生成异常种子的概率。</summary>
    public double? AbnormalSeedChance { get; set; }
    /// <summary>有稳定位点时乘以隐性副本占比的基础突变概率。</summary>
    public double? BaseMutationChance { get; set; }
    /// <summary>每个位点的条件突变概率。</summary>
    public Dictionary<string, double> MutationChances { get; set; } = new();
    /// <summary>按位点和方向保存的相对权重。</summary>
    public Dictionary<string, Dictionary<string, double>> MutationWeights { get; set; } = new();
    /// <summary>普通性状的基础效果及上限。</summary>
    public Dictionary<string, TraitEffect> TraitEffects { get; set; } = new();
    /// <summary>按位点设置第二个及以后正显性副本的额外倍率。</summary>
    public Dictionary<string, double> ExtraDominantBonuses { get; set; } = new();
    /// <summary>按种子 ID 新增或覆盖完整的初始模板，未指定的作物继续使用 genetics.json。</summary>
    public Dictionary<string, GenomeDefinition> InitialCrops { get; set; } = new();
    /// <summary>使用自定义产出方法、无法从名称识别的升级制种机 ID。</summary>
    public string[]? AdditionalSeedMakerIds { get; set; }

    /// <summary>将玩家设置应用到启动时的模板，返回是否需要保存新增的默认项。</summary>
    public bool ApplyTo(GeneticsConfig config)
    {
        bool updated = ReproductionVersion < 5 || AbnormalSegregationChance == null || AbnormalSeedChance == null || BaseMutationChance == null
            || AdditionalSeedMakerIds == null || string.IsNullOrWhiteSpace(ResearchCenterKey);
        if (ShortcutVersion < 1)
        {
            if (ResearchCenterKey == "F8") ResearchCenterKey = "F7";
            if (UprootKey == "F7") UprootKey = "MouseRight";
            ShortcutVersion = 1;
            updated = true;
        }
        if (ReproductionVersion < 2)
        {
            if (ReproductionVersion == 1)
            {
                if (SeedMakerMode == "Self") SeedMakerMode = "Clone";
                if (Pollination?.Radius == 3) Pollination.Radius = 1;
                ResearchLevels?.Remove("Manual");
            }
        }
        ReproductionVersion = Math.Max(5, ReproductionVersion);
        updated |= IgnoreCoordinates == null || MaxMissingChromosomes == null;
        config.IgnoreCoordinates = IgnoreCoordinates ??= config.IgnoreCoordinates;
        config.MaxMissingChromosomes = MaxMissingChromosomes ??= config.MaxMissingChromosomes;
        Pollination ??= new();
        ResearchLevels ??= new();
        foreach (var (key, level) in Defaults) updated |= ResearchLevels.TryAdd(key, level);
        if (string.IsNullOrWhiteSpace(ResearchCenterKey))
            ResearchCenterKey = "F7";
        AdditionalSeedMakerIds ??= Array.Empty<string>();
        updated |= RewardSeedVariantChance == null;
        double rewardChance = RewardSeedVariantChance ??= .05;
        if (!double.IsFinite(rewardChance) || rewardChance is < 0 or > 1)
            throw new ArgumentException("RewardSeedVariantChance 必须在 0 到 1 之间。");
        ShopVariantChances ??= new();
        updated |= ShopVariantChances.TryAdd("Joja", 1d / 500);
        updated |= ShopVariantChances.TryAdd("SeedShop", 1d / 300);
        updated |= ShopVariantChances.TryAdd("Traveler", .25);
        updated |= ShopVariantChances.TryAdd("*", 1d / 400);
        foreach (var (shop, chance) in ShopVariantChances)
            if (!double.IsFinite(chance) || chance is < 0 or > 1)
                throw new ArgumentException($"商店 {shop} 的 ShopVariantChances 必须在 0 到 1 之间。");
        config.AbnormalSegregationChance = AbnormalSegregationChance ??= config.AbnormalSegregationChance;
        config.AbnormalSeedChance = AbnormalSeedChance ??= config.AbnormalSeedChance;
        config.BaseMutationChance = BaseMutationChance ??= config.BaseMutationChance;
        foreach (var (seedId, definition) in InitialCrops)
        {
            if (definition.Genes.ContainsKey("Environment") && !config.Loci.ContainsKey("Environment") ||
                definition.Genes.TryGetValue("FlowerColor", out var colors) && colors.Any(id => id is "a" or "b")
                && config.Loci.TryGetValue("FlowerColor", out var pigment) && pigment.Alleles.Any(a => a.Id == "F+"))
            {
                var genes = definition.Genes.ToDictionary(p => p.Key, p => p.Value.ToArray());
                if (!Persistence.GenomeBinding.Migrate(genes, sort: false))
                    throw new ArgumentException($"作物 {seedId} 的新旧抗性位点冲突。");
                definition.Genes = genes.ToDictionary(p => p.Key, p => p.Value.ToList());
                updated = true;
            }
            config.Crops[seedId] = definition;
        }
        foreach (var (id, locus) in config.Loci)
        {
            updated |= MutationChances.TryAdd(id, locus.MutationChance);
            locus.MutationChance = MutationChances[id];
            if (locus.Effect != null)
            {
                updated |= TraitEffects.TryAdd(id, locus.Effect);
                updated |= ExtraDominantBonuses.TryAdd(id, locus.ExtraDominantBonus);
                locus.ExtraDominantBonus = ExtraDominantBonuses[id];
                locus.Effect = TraitEffects[id] ?? throw new ArgumentException($"性状 {id} 的效果不能为 null。");
            }
            if (!MutationWeights.TryGetValue(id, out var weights))
            {
                MutationWeights[id] = weights = new();
                updated = true;
            }
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < locus.Mutations.Count; i++)
            {
                var rule = locus.Mutations[i];
                string direction = $"{rule.From}→{rule.To}";
                string key = direction;
                for (int n = 2; !seen.Add(key); n++)
                    key = $"{direction} #{n}";
                updated |= weights.TryAdd(key, rule.Chance);
                locus.Mutations[i] = rule with { Chance = weights[key] };
            }
        }
        return updated;
    }
}
