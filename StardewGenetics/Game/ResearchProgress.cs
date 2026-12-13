using System.Text.Json;
using System.Text.Json.Serialization;
using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Game;

/// <summary>个人科研档案。只保存事实，等级及委托进度从唯一记录推导。</summary>
public sealed class ResearchProgress
{
    internal static readonly int[] Thresholds = { 0, 100, 380, 770, 1300, 2150, 3300, 4800, 6900, 10000, 15000 };
    internal static readonly (string Key, string Hint)[] First =
    {
        ("Self", "自交 · 在育种台用实验植株自交，获得可种植种子"),
        ("Rename", "改名 · 给正常种子命名"),
        ("Register", "登记 · 在登记页收录种子或收获物")
    };
    internal static readonly (string Key, string Hint)[] Second =
    {
        ("Extract", "独立提取 · 在基因工作台提取配子"),
        ("Combine", "配子组合 · 让同源配子形成可种植种子"),
        ("Copy", "复制 · 用承载物复制配子"),
        ("Cut", "剪切 · 选择要保留的染色体或等位基因"),
        ("Delete", "删除 · 删除选中的染色体或等位基因"),
        ("Insert", "新增 · 把万能供体并入目标配子"),
        ("Separate", "完全分离 · 用两个承载物分开非空配子"),
    };

    /// <summary>已完成的操作及特殊发现。</summary>
    public HashSet<string> Steps { get; init; } = new();
    /// <summary>按现象保存首次发现的实际样本描述，旧档默认为空。</summary>
    public Dictionary<string, string> Discoveries { get; init; } = new();

    /// <summary>同一种现象只记录一次，不能覆盖首次证据。</summary>
    public bool Discover(string id, string evidence) =>
        GeneticDiscovery.Catalog.Any(d => d.Id == id) && !string.IsNullOrWhiteSpace(evidence)
        && Discoveries.TryAdd(id, evidence);

    /// <summary>接触过的作物。</summary>
    public HashSet<string> Contacts { get; init; } = new();
    /// <summary>已观察作物来源。</summary>
    public HashSet<string> Crops { get; init; } = new();
    /// <summary>鉴定的等位基因。</summary>
    public HashSet<string> Alleles { get; init; } = new();
    /// <summary>按位点保存倍性及规范化副本组合。</summary>
    public Dictionary<string, HashSet<string>> Types { get; init; } = new();
    /// <summary>已观察的性状。</summary>
    public HashSet<string> Traits { get; init; } = new();
    /// <summary>五级路线与十级专精。</summary>
    [JsonInclude] public string Path { get; private set; } = "";
    /// <summary>十级职业选择。</summary>
    [JsonInclude] public string Specialty { get; private set; } = "";
    /// <summary>旧档补录已完成。</summary>
    public bool Migrated { get; set; }

    internal int TypeCount => Types.Values.Sum(v => Math.Min(5, v.Count));
    internal bool Passed(bool advanced) => (advanced ? Second : First).All(x => Steps.Contains(x.Key))
        || (advanced ? Specialty != "" || Enum.GetNames<EngineeringAction>().All(Steps.Contains)
                     : Path != "" || new[] { "Extract", "Combine", "Rename", "Register" }.All(Steps.Contains));

    /// <summary>记录已结籽的传统繁殖数量，计数不直接奖励经验。</summary>
    public int Offspring { get; set; }
    /// <summary>其中无法萌发的数量。</summary>
    public int Nonviable { get; set; }

    /// <summary>科研等级、职业与一次实习权限需同时满足。</summary>
    public bool CanEngineer(EngineeringAction op, ModConfig config) =>
        config.Rules.EngineeringEnabled && (config.EnableGeneEngineering || Unlocked(op.ToString(),config) && Allows(op)
            && (op != EngineeringAction.Induce || CanEditGenes(config)));

    /// <summary>高级工程可选单个基因，具体操作仍需校验职业与实习权限。</summary>
    public bool CanEditGenes(ModConfig config) => config.EnableGeneEngineering ||
        Unlocked("AdvancedEngineering",config) && Path != "";

    /// <summary>校验亲本完整分离的专属路线和配置等级。</summary>
    public bool CanSplit(ModConfig config) => Path == "育种" && Unlocked("Split",config);

    /// <summary>科研等级检查，不改变配子本身的来源属性。</summary>
    public bool CanPair(GameteData a, GameteData b, ModConfig config) =>
        Unlocked("Combine",config) && (a.SourceId == b.SourceId || Unlocked("Universal",config));
    internal IEnumerable<(string Name, int Count, int Goal)> Studies()
    {
        foreach (int n in new[] { 5, 10, 15, 20, 25, 30 }) yield return (L.T("ui.observe-different-crops"), Crops.Count, n);
        foreach (int n in new[] { 8, 12, 16, 20 }) yield return (L.T("ui.identify-alleles"), Alleles.Count, n);
        foreach (int n in new[] { 10, 15, 20, 25 }) yield return (L.T("ui.identify-locus-combinations-up-to-5"), TypeCount, n);
        foreach (int n in new[] { 3, 5, 7 }) yield return (L.T("ui.observe-different-traits"), Traits.Count, n);
        yield return (L.T("ui.discover-a-variety-with-at-least"), Steps.Contains("Stable") ? 1 : 0, 1);
    }

    /// <summary>经验保留超过门槛的部分，允许跳过部分委托。</summary>
    public int? SettledScore { get; set; }
    /// <summary>已通过工程突破或在免工程规则下正式达到满级。</summary>
    public bool CompletedEngineeringGate { get; set; }
    public decimal EarnedExperience { get; set; }
    /// <summary>已满足的技术等级门槛，职业与材料条件仍然独立检查。</summary>
    public HashSet<string> Technologies { get; set; } = new();
    private decimal rate = 1;
    private bool engineering = true;

    /// <summary>旧档先按原值结算，之后只给新增成果应用倍率。</summary>
    public void UseSettings(ModConfig settings)
    {
        if (SettledScore == null)
        {
            EarnedExperience = Score;
            SettledScore = Score;
        }
        rate = (decimal)settings.Rules.ExperienceRate;
        engineering = settings.Rules.EngineeringEnabled;
    }

    /// <summary>保存时固化历史奖励与技术门槛。保留不足一点的经验。</summary>
    public void Settle(ModConfig settings)
    {
        EarnedExperience = Total;
        SettledScore = Score;
        int level = Level;
        if (level == 10) CompletedEngineeringGate = true;
        foreach (string key in ModConfig.Technologies)
            if (level >= settings.Required(key)) Technologies.Add(key);
    }

    internal bool Unlocked(string key, ModConfig settings) => Technologies.Contains(key) || Level >= settings.Required(key);
    private decimal Total => SettledScore is int prior
        ? Math.Min(18750m,EarnedExperience + Math.Max(0, Score - prior) * rate) : Score;
    /// <summary>已结算与待保存的科研经验合计。</summary>
    [JsonIgnore] public int Experience => (int)Total;
    private int Score => Math.Min(18750,
        Math.Min(46, Crops.Count) * 100 + Math.Min(26, Alleles.Count) * 50
        + Math.Min(40, TypeCount) * 30 + Math.Min(8, Traits.Count) * 100
        + Studies().Count(s => s.Count >= s.Goal) * 525
        + (Passed(false) ? 700 : 0) + (Passed(true) ? 700 : 0)
        + Steps.Count(s => s is "Self" or "Cross" or "自然异交" or "自然自交" or "人工授粉" or "Segregation" or "Abnormal"
            || s.StartsWith("Ploidy:", StringComparison.Ordinal)) * 100
        + GeneticDiscovery.Catalog.Count(d => Discoveries.ContainsKey(d.Id)) * 150);

    /// <summary>关键实验未完成时保留经验，等待突破。</summary>
    [JsonIgnore] public int Level
    {
        get
        {
            int xp = Experience;
            int level = Array.FindLastIndex(Thresholds, t => xp >= t);
            return Math.Min(level, !Passed(false) ? 4 : Path == "" ? 5 : engineering && !CompletedEngineeringGate && !Passed(true) ? 9 : 10);
        }
    }

    /// <summary>达到科研五级即授予两张工程配方，无需先选职业。</summary>
    [JsonIgnore] public bool EngineeringRecipesUnlocked => Level >= 5;

    /// <summary>亲本完整分离仅在选择传统育种并达到指定等级后开放。</summary>
    [JsonIgnore] public bool CanSplitParent => Path == "育种" && Level >= ParentSplitLevel;
    internal const int ParentSplitLevel = 7;
    internal static string ParentSplitHint => L.T("ui.parent-separation-requires-breeder-and-research", ParentSplitLevel);

    /// <summary>选择职业，只能选择当前路线允许的专精。</summary>
    public bool Choose(bool left)
    {
        if (Level >= 5 && Path == "") Path = left ? "育种" : "工程";
        else if (Level == 10 && Specialty == "")
            Specialty = Path == "育种" ? (left ? "双份取样" : "诱导育种") : (left ? "高效复制" : "高效诱导");
        else return false;
        return true;
    }

    /// <summary>传统路线可以在教程中实习每种高级操作一次。</summary>
    public bool Allows(EngineeringAction action) => Path != "" && (Permanent(action)
        || !Steps.Contains(action.ToString()));

    internal bool Permanent(EngineeringAction action) => Path == "工程"
        || action is EngineeringAction.Purify or EngineeringAction.Copy
        || (action == EngineeringAction.Induce && Specialty == "诱导育种");

    internal static string TypeKey(int ploidy, IEnumerable<string> copies) =>
        ploidy + ":" + JsonSerializer.Serialize(copies.OrderBy(a => a, StringComparer.Ordinal).ToArray());

    /// <summary>记录观察结果与鉴定副本，重复登记不重复计分。</summary>
    public void Observe(GeneticsService service, GenomeData genome, ModConfig? config = null)
    {
        if (!service.CanSeedGerminate(genome)) return;
        Contacts.Add(genome.SourceId);
        Crops.Add(genome.SourceId);
        foreach (string rule in service.InteractionsOf(genome)) Traits.Add("Interaction:" + rule);
        var t = service.GetCropTraits(genome);
        var env = GeneticsService.EnvironmentOf(genome);
        if (env.Cold > 0) Traits.Add("Environment.C");
        if (env.Heat > 0) Traits.Add("Environment.T");
        if (env.Drought > 0) Traits.Add("Environment.D");
        if (GeneticsService.BlueFraction(genome) is double blue)
            Traits.Add(blue == 0 ? "FlowerColor.Red" : blue == 1 ? "FlowerColor.Blue" : "FlowerColor.Mixed");
        if (service.HasGrowthSynergy(genome)) Traits.Add("Environment.D+GrowthRate");
        if (t.Growth > 0) Traits.Add("GrowthRate");
        if (t.Regrowth > 0) Traits.Add("RegrowthRate");
        if (t.ExtraYield > 0) Traits.Add("Yield");
        if (t.Nutrition > 0) Traits.Add("Nutrition");
        if (t.Healing > 0) Traits.Add("Healing");
        if (t.Value > 0) Traits.Add("Value");
        if (t.QualityRank > 0) Traits.Add("Quality");
        if (genome.Genes.ContainsKey("Stability")) Traits.Add("Stability");
        if (service.IsStableVariety(genome)) Steps.Add("Stable");
        int level = Level;
        if (config != null && level >= config.Required("Ploidy")) Steps.Add("Ploidy:" + genome.Ploidy);
        bool full = config == null || level >= config.Required("Genotype");
        if (!full && level < config!.Required("Partial")) return;
        foreach (var (id, gene) in genome.Genes.OrderBy(p => p.Key, StringComparer.Ordinal).Take(full ? int.MaxValue : 1))
        {
            if (!Types.TryGetValue(id, out var types)) Types[id] = types = new();
            var copies = gene.Alleles.Select(a => a.Id).ToArray();
            types.Add(TypeKey(genome.Ploidy, copies));
            foreach (var copy in copies) Alleles.Add(id + "\u001f" + copy);
        }
    }
}
