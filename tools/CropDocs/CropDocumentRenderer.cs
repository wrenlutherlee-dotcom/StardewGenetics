using System.Globalization;
using System.Text;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.CropDocs;

internal sealed class CropDocumentRenderer
{
    private static readonly SeasonFlags[] OrderedSeasons =
    {
        SeasonFlags.Spring, SeasonFlags.Summer, SeasonFlags.Fall, SeasonFlags.Winter
    };

    private static readonly string[] EffectOrder =
    {
        "growth_speed", "regrowth_speed", "yield_bonus", "market_value_multiplier", "flower_color",
        "cold_resistance", "heat_resistance", "drought_resistance", "continuous_harvest", "bird_resistance",
        "genetic_stability", "recombination_tendency", "sweetness", "acidity", "aroma", "spiciness",
        "nutrition_multiplier", "healing_multiplier", "processing_bonus", "fruit_gloss"
    };

    private readonly CropAnalysis analysis;
    private readonly OutputLanguage language;
    private readonly Dictionary<string, string> strings;
    private readonly StringBuilder md = new();

    private CropDocumentRenderer(CropAnalysis analysis, OutputLanguage language)
    {
        this.analysis = analysis;
        this.language = language;
        strings = language == OutputLanguage.English ? analysis.EnglishStrings : analysis.ChineseStrings;
        md.AppendLine();
    }

    internal static string Render(CropAnalysis analysis)
    {
        var header = new StringBuilder();
        header.AppendLine("# Stardew Genetics — Crop Genetics Reference / 作物遗传参考资料");
        header.AppendLine();
        header.AppendLine($"**Version {analysis.BaseManifestVersion} · Alpha.5-F · Public API {GeneticsApiVersion.Current}**");
        header.AppendLine();
        header.AppendLine("> Generated reference. Do not edit by hand; regenerate with `dotnet run --project tools/CropDocs -c Release --`.");
        header.AppendLine("> 自动生成参考资料，请勿手工修改；使用上方命令重新生成，使用 `--check` 进行逐字节一致性检查。");
        header.AppendLine(">");
        header.AppendLine($"> Formal genetic asset: `StardewGenetics.Base/assets/genetics.json` (content version `{analysis.GeneticsVersion}`, SHA-256 `{analysis.GeneticsSourceSha256}`).");
        header.AppendLine($"> 正式遗传资产：`StardewGenetics.Base/assets/genetics.json`（内容版本 `{analysis.GeneticsVersion}`，SHA-256 `{analysis.GeneticsSourceSha256}`）。");
        header.AppendLine($"> Official crop policy: `StardewGenetics.Base/Gameplay/CropResistanceRules.cs`; vanilla crop snapshot: `tools/CropDocs/data/vanilla_crops.json` (Stardew Valley `{analysis.Vanilla.GameVersion}`).");
        header.AppendLine($"> 官方作物策略：`StardewGenetics.Base/Gameplay/CropResistanceRules.cs`；原版作物快照：`tools/CropDocs/data/vanilla_crops.json`（星露谷 `{analysis.Vanilla.GameVersion}`）。");
        header.AppendLine(">");
        header.AppendLine("> English content appears first; 简体中文 follows. Both language sections are generated from the same model.");
        header.AppendLine("> 英文内容在前，简体中文在后；两种语言由同一数据模型生成，结构对应一致。");
        header.AppendLine("> This is an automated-reference candidate, not in-game acceptance. See `Docs/TESTING.md` for outstanding real-game checks.");
        header.AppendLine("> 本文件为自动化参考候选，不代表实机验收通过；待验证的实机项目见 `Docs/TESTING.md`。");
        header.AppendLine();
        string english = new CropDocumentRenderer(analysis, OutputLanguage.English).RenderLanguage();
        string chinese = new CropDocumentRenderer(analysis, OutputLanguage.Chinese).RenderLanguage();
        EnsureParallelStructure(english, chinese);
        header.AppendLine("## English");
        header.AppendLine();
        header.Append(english);
        header.AppendLine();
        header.AppendLine("## 简体中文");
        header.AppendLine();
        header.Append(chinese);
        return header.ToString().Replace("\r\n", "\n");
    }

    private static void EnsureParallelStructure(string english, string chinese)
    {
        var expected = Structure(english);
        var actual = Structure(chinese);
        if (expected != actual)
            throw new CropDocsException(
                $"English and Chinese generated structures differ: EN {expected}, ZH {actual}.");
    }

    private static (int Headings, int TableRows, int Bullets, int CodeFences) Structure(string text)
    {
        int headings = 0, tableRows = 0, bullets = 0, fences = 0;
        foreach (string line in text.Split('\n'))
        {
            if (line.StartsWith("#", StringComparison.Ordinal)) headings++;
            if (line.StartsWith("|", StringComparison.Ordinal)) tableRows++;
            if (line.StartsWith("- ", StringComparison.Ordinal)) bullets++;
            if (line.StartsWith("```", StringComparison.Ordinal)) fences++;
        }
        return (headings, tableRows, bullets, fences);
    }

    private string S(string english, string chinese) => language == OutputLanguage.English ? english : chinese;

    private string L(string key)
    {
        if (!strings.TryGetValue(key, out string? value) || string.IsNullOrWhiteSpace(value))
            throw new CropDocsException($"Missing {language} localization key '{key}'.");
        return value;
    }

    private string Name(CropModel crop) => language == OutputLanguage.English ? crop.EnglishName : crop.ChineseName;

    private string OtherName(CropModel crop) => language == OutputLanguage.English ? crop.ChineseName : crop.EnglishName;

    private string LocusName(string locusId) => L("locus." + locusId);

    private string EffectName(string suffix) => L("trait.effect." + suffix);

    private string EffectNameFromId(string effectId) =>
        EffectName(EffectImplementationCatalog.Suffix(effectId));

    private string SchemaFamily(GenomeSchema schema)
    {
        string id = schema.Identity.Id;
        if (id.Contains(".standard.", StringComparison.Ordinal)) return S("standard", "标准");
        if (id.Contains(".strawberry.", StringComparison.Ordinal)) return S("strawberry", "草莓");
        if (id.Contains(".grape.", StringComparison.Ordinal)) return S("grape", "葡萄");
        return id;
    }

    private string SeasonName(SeasonFlags season) => season switch
    {
        SeasonFlags.Spring => S("Spring", "春"),
        SeasonFlags.Summer => S("Summer", "夏"),
        SeasonFlags.Fall => S("Fall", "秋"),
        SeasonFlags.Winter => S("Winter", "冬"),
        _ => S("multiple", "多季")
    };

    private string SeasonList(SeasonFlags mask)
    {
        var names = OrderedSeasons.Where(season => (mask & season) != 0).Select(SeasonName).ToList();
        return names.Count == 0 ? S("none", "无") : string.Join(language == OutputLanguage.English ? ", " : "、", names);
    }

    private string SeasonList(VanillaCropEntry crop)
    {
        var names = OrderedSeasons.Where(season =>
                crop.Seasons.Contains(season.ToString(), StringComparer.Ordinal))
            .Select(SeasonName).ToList();
        return string.Join(language == OutputLanguage.English ? ", " : "、", names);
    }

    private string ToleranceName(ToleranceFlags flags)
    {
        bool cold = (flags & ToleranceFlags.Cold) != 0;
        bool heat = (flags & ToleranceFlags.Heat) != 0;
        if (cold && heat) return S("Cold or Heat", "耐寒或耐暑");
        if (cold) return S("Cold", "耐寒");
        if (heat) return S("Heat", "耐暑");
        return S("none", "无");
    }

    private string Num(double value) => value.ToString("0.######", CultureInfo.InvariantCulture);

    private string Percent(double value)
    {
        double percent = value * 100d;
        if (percent > 0d && percent < 0.000001d)
            return percent.ToString("0.######E+0", CultureInfo.InvariantCulture) + "%";
        if (percent >= 1d) return percent.ToString("0.##", CultureInfo.InvariantCulture) + "%";
        if (percent >= 0.01d) return percent.ToString("0.####", CultureInfo.InvariantCulture) + "%";
        return percent.ToString("0.######", CultureInfo.InvariantCulture) + "%";
    }

    private string TargetTitle(TargetTraitSpec spec) =>
        $"{spec.ReferenceId} ({LocusName(spec.LocusId)})";

    private string YesNo(bool value) => value ? S("Yes", "是") : S("No", "否");

    private string CopiesLabel(int count) => count == 1
        ? S("1 copy", "1 副本")
        : S($"{count} copies", $"{count} 副本");

    private void H(int level, string text)
    {
        EnsureBlankLine();
        md.Append('#', level);
        md.Append(' ');
        md.AppendLine(text);
        md.AppendLine();
    }

    private void P(string text)
    {
        EnsureBlankLine();
        md.AppendLine(text);
        md.AppendLine();
    }

    private void EnsureBlankLine()
    {
        if (md.Length == 0) return;
        if (md.Length >= 2 && md[^1] == '\n' && md[^2] == '\n') return;
        md.AppendLine();
    }

    private void Bullet(string text)
    {
        md.Append("- ");
        md.AppendLine(text);
    }

    private void Table(IReadOnlyList<string> headers, IEnumerable<IReadOnlyList<string>> rows)
    {
        md.Append("| ");
        md.Append(string.Join(" | ", headers.Select(Cell)));
        md.AppendLine(" |");
        md.Append("| ");
        md.Append(string.Join(" | ", headers.Select(_ => "---")));
        md.AppendLine(" |");
        foreach (var row in rows)
        {
            md.Append("| ");
            md.Append(string.Join(" | ", row.Select(Cell)));
            md.AppendLine(" |");
        }
        md.AppendLine();
    }

    private static string Cell(string value) =>
        value.Replace("|", "\\|", StringComparison.Ordinal)
            .Replace("\r\n", "<br>", StringComparison.Ordinal)
            .Replace("\n", "<br>", StringComparison.Ordinal);

    private string RenderLanguage()
    {
        RenderScope();
        RenderGlobalRules();
        RenderTraitReference();
        RenderReachability();
        RenderCropProfiles();
        RenderBreedingExamples();
        RenderMaintenance();
        return md.ToString().TrimEnd() + "\n";
    }

    private void RenderScope()
    {
        H(3, S("1. Scope, sources and data distinctions", "1. 适用范围、数据来源与三类遗传数据"));
        P(S(
            "This reference covers the **46 official cultivated crops** only. It is built from the formal genetic content asset, the Core definition/schema/template/founder data and phenotype calculation, the official crop-environment policy source, the official founder-source asset, Base English/Chinese localization, and a compact snapshot decoded from the installed Stardew Valley 1.6.15 crop data. It is deterministic: identical inputs produce identical bytes.",
            "本参考仅覆盖 **46 种官方常规作物**。数据来自正式遗传内容资产、Core 的定义/Schema/物种模板/始祖群与表型计算、官方作物环境策略源码、官方始祖来源资产、Base 中英文资源，以及由已安装的星露谷物语 1.6.15 作物数据解码出的紧凑快照。生成过程确定：相同输入产生完全相同的文件。"));
        P(S(
            $"The other **{analysis.WildTemplateCount}** official species are reserved wild templates, not additional supported crop profiles. Ordinary wild forage, seasonal wild seeds (495–498) and mixed seeds (770) remain vanilla; previously bound wild materials are retained. Eligible unconfigured third-party ordinary crops receive an independent species from the configurable default crop template at startup, unless an explicit mapping takes priority; they are not listed here, and special or ambiguous crops may still need a dedicated content pack. Giant crops from managed plants remain blocked. Do not mix with the frozen 0.8.x implementation.",
            $"其余 **{analysis.WildTemplateCount}** 种官方物种是预留野生模板，不是新增的正式作物。普通野外采集、四季野种（495–498）及混合种子（770）保持原版未管理行为；已有野生遗传绑定保留。合法且未显式配置的第三方常规作物在启动时使用可配置默认作物模板获得独立物种，显式映射优先；本文件不列出这些动态物种，特殊或歧义作物仍可能需要专用内容包。受管理植株的巨型化仍被阻止。不要与冻结的 0.8.x 实现混装。"));
        P(S(
            "The generated tables state what the current rules can reach; they do not change balance, add gameplay, grant content, or promise a successful random roll. The game UI remains authoritative for fees, visibility and current material state. Automated evidence is a candidate only; real-game acceptance is tracked separately.",
            "生成表说明当前规则下理论上可达的范围，不改变平衡、不新增玩法、不发放内容，也不保证随机结果。费用、可见性与当前材料状态以游戏内界面为准。自动化证据仅为验收候选，实机验收另行跟踪。"));

        H(4, S("Three different genetic data layers", "三类必须区分的遗传数据"));
        Table(new[]
        {
            S("Type", "类型"), S("Meaning", "含义"), S("What it is used for", "用途")
        }, new[]
        {
            new[] { S("Species template", "物种模板"), S("The species' fixed default genetic structure (`InitialGenes`): which loci are configured and the default allele copies.", "物种默认遗传结构（`InitialGenes`）：配置了哪些位点以及默认等位基因副本。"), S("Building default material; it is not one fixed genotype for every seed.", "构建默认材料；不是每粒种子的固定基因型。") },
            new[] { S("Founder population", "始祖群"), S("The actual probability distribution used when initial material is drawn: the default `InitialPopulation` and named `FounderPopulations`.", "初始材料抽取时使用的实际概率分布：默认 `InitialPopulation` 与命名 `FounderPopulations`。"), S("Explains how often carriers/alleles appear in new materials. Named pools may add alleles not present in the default pool.", "说明新材料中出现携带者/等位基因的频率。命名群体可包含默认池没有的等位基因。") },
            new[] { S("Individual genotype", "个体基因型"), S("The alleles, chromosome copies, sparse phases and missing copies actually carried by one material.", "某个具体材料实际携带的等位基因、染色体副本数、稀疏相位与缺失副本。"), S("Determines that material's phenotype, engineering legality and offspring; it can differ from both template and founder distribution.", "决定该材料的表型、工程合法性与后代；可与模板及始祖分布都不同。") }
        });
        P(S(
            "A locus listed in a Schema is not proof that the template carries it. A favorable template allele is not proof that a particular seed carries it. A positive founder probability is not proof that a particular material carries it. The reachability tables therefore keep Schema registration, template presence, founder presence and an actual individual's genotype separate.",
            "Schema 中登记某位点，不等于物种模板携带它；模板含有利等位基因，不等于某粒种子携带它；始祖群中概率为正，也不等于某个材料携带它。因此可达性表将 Schema 登记、模板存在、始祖群存在与具体个体的实际基因型分开。"));
    }

    private void RenderGlobalRules()
    {
        H(3, S("2. Global genetic rules", "2. 全局遗传规则"));

        H(4, S("Chromosomes and ploidy", "染色体与倍性"));
        P(S(
            "A Schema defines chromosome numbers and lengths. A normal individual records one copy count per chromosome and a ploidy. All 44 standard-Schema official crops are diploids in their templates; Strawberry is a tetraploid over 4 chromosomes; Grape is a triploid over 3 chromosomes. The exact chromosome count/lengths and per-species legal range are in each crop profile.",
            "Schema 定义染色体编号与长度。正常个体记录每条染色体的副本数与倍性。44 种标准 Schema 官方作物的模板为二倍体；草莓为 4 条染色体的四倍体；葡萄为 3 条染色体的三倍体。准确染色体数量/长度及每种作物的合法范围见各作物档案。"));
        P(S(
            "**Use the configured development rule, not an assumed generic window.** Core's general ploidy discussion describes a `max(2, p−1)..p+1` outer window, but the formal species `DevelopmentRule` is authoritative and currently narrower: every standard-Schema crop has viable/fertile ploidy **2 only**, Strawberry has **3–5**, and Grape has **2–4**. A child outside its species' configured viable/fertile range is not a normal seed/plant. A Schema-registered locus does not change that range.",
            "**必须使用实际配置的发育规则，不能想当然套用通用窗口。** Core 的一般倍性讨论给出 `max(2, p−1)..p+1` 的外层窗口，但正式物种 `DevelopmentRule` 才是权威规则，且当前更严格：全部标准 Schema 作物的存活/可育倍性**只有 2**，草莓为 **3–5**，葡萄为 **2–4**。超出物种实际存活/可育范围的后代不是正常种子/植株。Schema 登记某位点不会改变该范围。"));
        P(S(
            "Official `RequiredLoci` lists are empty; missing/extra chromosome allowances are zero and the random development-failure chance is zero. Chromosomes still participate in copy-count checks, independent of whether they carry visible genes.",
            "官方 `RequiredLoci` 列表为空；缺失/额外染色体允许值为零，随机发育失败率为零。即使某条染色体没有可见基因，它也参与副本数校验。"));

        H(4, S("Loci, alleles and genotypes", "位点、等位基因与基因型"));
        P(S(
            "A locus is identified by its ID and fixed chromosome coordinate. Its alleles are explicit, with a dominance value; the same coordinate on homologous copies holds alleles of that locus. A genotype is the allele multiset at a locus; `Aa` and `aA` are equivalent at that locus. Across loci on the same chromosome, the order and real copy positions form phase; manipulating a permutation of alleles can change linkage/recombination outcomes. Missing copies or a missing locus are legal material states for engineering, but are not the same as a homozygous favorable locus.",
            "位点由 ID 和固定染色体坐标共同定义。等位基因显式列出并带显性等级；同源副本的同一坐标上存放该位点的等位基因。单个位点的基因型是该位点的等位基因多重集合；在该位点上 `Aa` 与 `aA` 等价。同一条染色体上的多个位点，其顺序与真实副本位置构成相位；仅调换等位基因排列可能改变连锁/重组结果。缺失副本或缺失位点对工程材料是合法状态，但不等同于有利纯合。"));
        P(S(
            "A material may be sparse (only some loci present), unbalanced (locus copy counts differ) while in engineering, or carry zero-copy chromosomes. A final normal child must pass the species development rule and complete-structure check for the loci it actually carries. Missing copies are never auto-filled.",
            "工程中间材料可以是稀疏的（只携带部分位点）、不平衡的（各位点副本数不一致），或带有零副本染色体。最终正常子代必须通过物种发育规则，并对它实际携带的位点满足完整结构检查。缺失副本永不会被自动补齐。"));

        H(4, S("Dominance, recessiveness and dosage", "显性、隐性与剂量表达"));
        P(S(
            "Expression rules are read from the formal asset and evaluated by Core. A trait rule matches allele-copy conditions and has a priority; the highest-priority matching rule for an effect wins. A dosage rule maps allele values to chromosome copies, applies its baseline/clamp/priority, and is combined with other rules for that effect. A rule can be absent (no effect), present with zero, or blocked; only finite, non-blocked numeric values are used by the runtime policies. Interaction rules can add, multiply or block effects using allele conditions and same-chromosome phase, and are evaluated from the original genotype snapshot.",
            "表达规则来自正式资产并由 Core 计算。性状规则按等位基因副本条件匹配并带优先级；同一效果取最高优先级的匹配规则。剂量规则把等位基因值按染色体副本累计，应用基线、上下限与优先级，再与其他规则聚合。规则可能不存在（无效果）、存在但为零，或被阻断；运行时策略只接受有限且未阻断的数值。互作规则可按等位基因条件与同染色体相位执行加、乘或阻断，并从原始基因型快照读取，不递归推断。"));
        P(S(
            "The genetic data often uses dominance for standard diploid traits and chromosome-copy dosage for polyploids. The per-crop \"Core phenotype by favorable-copy count\" table is computed through Core using a representative genotype with 0..N favorable copies and the other copies carrying another allele; it includes the configured interactions. These values are phenotype ceilings, not guarantees that every allele combination is reachable.",
            "遗传数据通常用显性处理标准二倍体性状，并用染色体副本剂量处理多倍体。每种作物的“Core 表型：按有利副本数”表由 Core 用代表基因型计算（0..N 个有利副本，其余副本携带另一等位基因），并包含已配置互作。这些数值是表型上限，不保证每种等位基因组合都可达。"));

        H(4, S("Template, founder pool and individual", "模板、始祖群与个体"));
        P(S(
            "For a species, the template is the fixed default structure. The default founder pool is a weighted draw from `InitialPopulation`; named founder pools can be either weighted genotype lists or per-copy allele distributions. Each chromosome copy is drawn independently for an allele-distribution pool, so a copy-count distribution is binomial for that locus; weighted-genotype pools retain their joint genotype entries. An individual material stores the resulting concrete genotype, not the distribution. The crop profiles show allele marginals for every founder pool and target-locus favorable-copy distributions; they intentionally do not enumerate every whole-genome combination.",
            "对每个物种，模板是固定默认结构。默认始祖群从 `InitialPopulation` 按权重抽取；命名始祖群可以是加权基因型列表，也可以按每个染色体副本独立抽取等位基因的分布。等位基因分布池中每个副本独立抽取，因此某位点的有利副本数服从二项分布；加权基因型池保留其联合基因型条目。具体材料保存抽取后的真实基因型，而不是概率分布。作物档案给出每个始祖池的等位基因边际频率及目标位点的有利副本数分布，不枚举整个基因组的所有组合。"));

        H(4, S("Selfing, crossing and mutation", "自交、杂交与突变"));
        P(S(
            "Traditional breeding uses same-species selfing or crossing (including natural pollination and the breeding workbench). It can reshuffle and fix alleles already present in the parents, but it cannot create a locus that no parent carries. Normal cross-species combining is not enabled; authorized engineering donors are a separate engineering path, not ordinary breeding.",
            "传统育种使用同物种自交或杂交（包括自然授粉与育种工作台）。它可以重组并固定亲本已有的等位基因，但不能产生亲本没有的位点。普通跨物种组合未开放；经授权的工程供体属于另一条工程路径，不是日常传统育种。"));
        P(S(
            "Natural mutation happens at the configured maturity trigger and only changes existing allele copies according to direction rules; it never creates a new locus or changes ploidy/chromosome count. The Stability gate must be passed first. Among the six reference traits, the current official asset has favorable natural mutation directions for Cold/Heat/Drought and RegrowthRate where those loci exist, and no natural mutation direction for ContinuousHarvest or BirdResistance. Lv5/Lv8 engineering is not a natural mutation and does not inherit donor authorization to offspring.",
            "自然突变只发生在配置的成熟触发点，按方向规则改变已有的等位基因副本，不会创建新位点或改变倍性/染色体数。必须先通过稳定性门槛。六个参考性状中，当前正式资产在对应位点存在时为 Cold/Heat/Drought 与 RegrowthRate 配置了有利自然突变方向，ContinuousHarvest 与 BirdResistance 没有自然突变方向。Lv5/Lv8 工程不属于自然突变，供体授权也不会遗传给后代。"));

        H(4, S("Lv5 complete gamete engineering", "Lv5 完整配子工程"));
        P(S(
            "At Genetics Lv5 the complete-gamete workbench allows extracting a complete gamete from mature seed/harvest material (consuming the source), viewing/selecting/saving complete gametes, extracting or deleting chromosome copies, authorizing a donor gamete, inserting a donor chromosome into the target gamete, and fusing two chosen complete gametes into a seed that passes real structure/viability checks. It does not edit seeds, plants or harvests directly and does not provide single-locus selection or targeted allele replacement. Lv5 must not be represented by the old single-allele carrier.",
            "遗传学 Lv5 的完整配子工作台可从成熟种子/收获物提取完整配子（消耗来源材料），查看/选择/保存完整配子，提取或删除染色体副本，授权供体配子，将供体染色体插入目标配子，并融合两枚已选完整配子，产生必须通过真实结构/存活检查的种子。它不直接编辑种子、植株或收获物，也不提供单位点选择或精准等位基因替换。Lv5 不得用旧单等位基因载体代替。"));
        P(S(
            "For Lv5, a donor must carry the explicit `core.ignore_species_restriction` permission and the operation keeps the target's species identity. To introduce a locus that is absent from the target, Lv5 imports the whole donor chromosome (normally after deleting the target copy of that chromosome), so it preserves chromosome copy counts but can replace/drop other loci on that same chromosome copy. Both fusion gametes must carry the locus set expected by complete fusion; default strict fusion rejects a locus present on only one side (`IncompatibleCopies`). An authorized donor does not permit arbitrary cross-Schema fusion.",
            "Lv5 供体必须带有显式 `core.ignore_species_restriction` 权限，操作保持目标的物种身份。要引入目标原本缺失的位点，Lv5 导入整条供体染色体（通常先删除目标该号染色体副本），因此保留染色体副本数，但可能替换/丢失这条染色体副本上的其他位点。参与融合的两枚配子都必须携带完整融合所要求的位点集合；默认严格融合会拒绝仅在单侧出现的位点（`IncompatibleCopies`）。授权供体不等于允许任意跨 Schema 融合。"));

        H(4, S("Lv8 single-gene gamete engineering", "Lv8 配子单基因工程"));
        P(S(
            "At Genetics Lv8, on gametes only, the workbench adds single-gene extraction (retaining only that gene fragment), single-gene deletion, insertion of a gene copy into an absent registered locus or an empty copy position, and precise allele replacement by real copy position. To introduce an absent target locus, both fusion gametes must receive the locus; one-sided insertion is rejected by strict complete fusion. A locus not registered in the target's Schema cannot be introduced. The final normal child must still pass structure and viability checks.",
            "遗传学 Lv8 仅对配子提供单基因提取（只保留该基因片段）、单基因删除、向目标原本缺失但 Schema 已登记的合法位点或空缺副本插入基因副本、以及按真实副本位置精准替换等位基因。要引入目标缺失的位点，两枚融合配子都必须获得该位点；单侧插入会被严格完整融合拒绝。目标 Schema 未登记的位点不能引入。最终正常子代仍必须通过结构与存活检查。"));

        H(4, S("Structure, survival and fusion limits", "遗传结构、存活与融合限制"));
        Bullet(S(
            "Complete fusion enforces the same locus set/copy checks on both sides and requires the child to satisfy the target species' development rule. A sparse or unbalanced intermediate can be saved/edited, but it is not a normal viable offspring until complete and viable.",
            "完整融合要求两侧位点集合/副本检查一致，并要求子代满足目标物种的发育规则。稀疏或不平衡的中间材料可以保存/编辑，但在补全且存活前不是正常可存活后代。"));
        Bullet(S(
            "For the six reference loci, the profile's \"Core phenotype by favorable-copy count\" table shows the quantitative ceiling and the matrix shows the copies needed for each threshold. Those ceilings are conditional on having the required alleles and a legal complete structure; they do not imply acquisition.",
            "对六个参考位点，档案中的“Core 表型：按有利副本数”表给出定量上限，可达性矩阵给出达到各阈值所需的有利副本数。这些上限以拥有相应等位基因和合法完整结构为前提，不表示已经获得。"));
        Bullet(S(
            "Official crop profile survival ranges are fixed; engineering crossing a non-viable outcome is rejected by the normal viability assessment. No official crop has a required survival locus; a missing optional locus by itself is a structure/history question, not automatically a required-locus failure.",
            "官方作物档案的存活范围固定；工程结果不可存活时会被正常存活评估拒绝。官方作物没有必需存活位点；缺失可选位点本身属于结构/历史问题，不会仅因此触发必需位点失败。"));

        H(4, S("Research difficulty and information visibility", "科研难度与信息可见性"));
        Table(new[] { S("Difficulty", "难度"), S("Visible information", "可见信息") }, new[]
        {
            new[] { S("Casual", "休闲"), S("Full information, including chromosome structure, trait conditions, genotype, exact predictions and evaluations.", "完整遗传信息，包括染色体结构、性状条件、实际基因型、精确预测与评价。") },
            new[] { S("Normal", "普通"), S("Genotype, alleles, reference information, dominance, ploidy, lineage, exact phenotype and predictions; chromosome structure and trait conditions are hidden.", "基因型、等位基因、参考信息、显隐性、倍性、家系、精确表型及预测；隐藏染色体结构与性状条件。") },
            new[] { S("Hard", "困难"), S("Identity, phenotype (including values), ploidy, lineage and evaluations; genotype and exact predictions are hidden.", "物种身份、表型及数值、倍性、家系与用途评价；隐藏基因型与精确预测。") },
            new[] { S("Hardcore", "硬核"), S("Identity and qualitative observable phenotype only.", "仅物种身份与定性可观察表型。") }
        });
        P(S(
            "Difficulty changes what the player sees; it never changes the underlying genes, probabilities, thresholds or outcomes. This reference is written for a reader with full rules knowledge and does not override the in-game visibility level. Read-only observation and UI queries do not create knowledge, write materials or grant engineering permission.",
            "难度只改变玩家看到的信息，不改变底层基因、概率、阈值或结果。本参考按完整规则知识编写，不覆盖游戏内可见性档位。只读观察与界面查询不会创建知识、写入材料或授予工程权限。"));

        H(4, S("Legacy carriers, saves and codex data", "旧载体、旧存档与图鉴数据"));
        P(S(
            "Old single-allele carriers remain readable as history; they are never converted into, or treated as, complete gametes, and the old blank-carrier recipe is no longer granted to new players. Already-learned recipes, old items, records and receipts remain intact. Alpha.5 uses explicit one-shot definition migration at load; a locus deliberately removed under the current definition is not restored. Legacy codex entries that cannot be immediately reconstructed are preserved with their knowledge/detection levels rather than guessed or deleted, and a later exact observation may resolve them. Unknown or inconsistent old data fails closed. This document does not change those compatibility rules.",
            "旧单等位基因载体仅作为历史材料继续可读，不会被转换成完整配子，也不会被冒充为完整配子；旧空白载体配方不再向新玩家发放。已学配方、旧物品、记录与回执保留。Alpha.5 在读档时使用显式一次性定义迁移；进入当前定义后主动删除的位点不会恢复。无法立即重建的旧图鉴条目连同知识/检测等级原样保留，不猜测、不删除；以后精确观察可解析它们。未知或不一致的旧数据按失败关闭处理。本文件不改变这些兼容规则。"));
    }

    private void RenderTraitReference()
    {
        H(3, S("3. Resistance and functional trait reference", "3. 抗逆与功能型性状参考"));
        P(S(
            "All numeric values in this section are generated from Core phenotype evaluation and the official crop environment policy source. The six reference traits below are the same ones used by the reachability matrices and crop profiles. Their per-crop dose tables include engineering-only loci; they do not imply such a locus is present or obtainable.",
            "本节数值均由 Core 表型计算与官方作物环境策略源码生成。下面六个参考性状与可达性矩阵及作物档案一致。各作物的剂量表包含仅能通过工程引入的位点，并不表示该位点当前存在或一定能获得。"));

        RenderTemperatureTraits();
        RenderDroughtTrait();
        RenderContinuousHarvestTrait();
        RenderBirdResistanceTrait();
        RenderRegrowthTrait();
        RenderEffectStatus();
    }

    private void RenderTemperatureTraits()
    {
        var cold = analysis.TargetTraits.Single(trait => trait.Kind == TargetTraitKind.ColdTolerance);
        var heat = analysis.TargetTraits.Single(trait => trait.Kind == TargetTraitKind.HeatTolerance);
        H(4, S("ColdTolerance and HeatTolerance", "ColdTolerance 与 HeatTolerance"));
        P(S(
            "Cold Tolerance and Heat Resistance extend real crop growth/survival and planting beyond native seasons. Their thresholds are raw, unrounded values and comparisons include equality. Native seasons, greenhouses, Ginger Island, vanilla indoor pots and other season-ignoring environments keep vanilla behavior; resistance never bypasses land, location, occupancy, special-crop or third-party restrictions. A crop with multiple native seasons is checked from every native season and any legal path may satisfy the target season.",
            "耐寒与耐暑可扩展真实作物的跨季生长/存活与播种。阈值使用未四舍五入原值并包含边界值。原版适宜季节、温室、姜岛、原版室内花盆及其他不限季节环境保持原版；抗性不会绕过土地、地点、占用、特殊作物或第三方独立限制。具有多个原版适宜季节的作物会逐个原版季节检查，任一合法路径满足目标季节即可。"));
        H(5, S("Complete four-season path matrix", "完整四季路径矩阵"));
        var headers = new List<string> { S("Native season \\ Target season", "原版季节 \\ 目标季节") };
        headers.AddRange(OrderedSeasons.Select(SeasonName));
        var rows = new List<IReadOnlyList<string>>();
        foreach (var native in OrderedSeasons)
        {
            var row = new List<string> { SeasonName(native) };
            foreach (var target in OrderedSeasons)
            {
                if (native == target) { row.Add(S("Native (always allowed)", "原版（始终允许）")); continue; }
                var rules = analysis.Policy.SeasonRules.Where(rule =>
                    (rule.Native & native) != 0 && (rule.Target & target) != 0).ToList();
                if (rules.Count == 0) { row.Add(S("—", "—")); continue; }
                row.Add(string.Join("<br>", rules.Select(rule =>
                    $"{ToleranceName(rule.Required)}: {S("grow/survive", "生长/存活")} ≥{Percent(rule.GrowthThreshold)}, {S("planting", "播种")} ≥{Percent(rule.PlantThreshold)}")));
            }
            rows.Add(row);
        }
        Table(headers, rows);
        P(S(
            "Normal cross-season extension (between Spring/Fall and Summer, Spring/Fall and Winter, or Summer and Spring/Fall) requires **≥50% growth/survival** and **≥75% planting**. The Summer↔Winter extreme requires **≥75% growth/survival** and **100% planting**. Spring→Fall and Fall→Spring use the higher of Cold Tolerance and Heat Resistance (the cell says \"Cold or Heat\"); both derive from distinct loci, so the higher expressed value applies. The rows above show single-season origins; multi-native crops take the union of legal paths, so a threshold from any native season is enough.",
            "普通跨季扩展（春/秋与夏、春/秋与冬、夏与春/秋）要求**生长/存活 ≥50%**、**播种 ≥75%**。夏冬极端跨季要求**生长/存活 ≥75%**、**播种 100%**。春→秋与秋→春取耐寒和耐暑的较高值（单元格写“耐寒或耐暑”）；二者来自不同位点，因此取实际表达的较高值。上表按单一原版季节列出；多原版季节作物取合法路径并集，任一原版季节满足阈值即可。"));
        P(S(
            "Thresholds are inclusive and use raw values: 49.9999% does not pass a 50% growth threshold, while 50% does. A value that passes growth/survival does not automatically pass planting; in particular, a standard diploid's one-copy 60% may allow off-season growth/survival but cannot satisfy an off-season planting threshold of 75%. Use the per-crop matrices for exact copy requirements.",
            "阈值包含边界并使用原值：49.9999% 不满足 50% 生长阈值，而 50% 满足。满足生长/存活不代表自动满足播种；特别是标准二倍体单拷贝 60% 可满足部分跨季生长/存活，但不能满足 75% 的跨季播种阈值。具体副本要求见各作物矩阵。"));
        H(5, S("Core phenotype by Schema and favorable-copy count", "Core 表型：按 Schema 与有利副本数"));
        RenderTraitDoseTable(new[] { cold, heat });
        P(S(
            "Locus registration differs by Schema: standard has Cold and Heat; strawberry registers neither; grape registers Cold but not Heat. The `ColdTolerance`/`HeatTolerance` labels refer to the user-facing trait names; the formal locus IDs are `Cold` and `Heat`.",
            "各位点在不同 Schema 的登记不同：标准 Schema 有 Cold 与 Heat；草莓两者都未登记；葡萄登记 Cold 但没有 Heat。`ColdTolerance`/`HeatTolerance` 是参考名称，正式位点 ID 为 `Cold` 与 `Heat`。"));
    }

    private void RenderDroughtTrait()
    {
        H(4, "DroughtTolerance");
        P(S(
            "Drought Tolerance is deterministic protection against consecutive dry days, not a daily probability. The official policy reads the current expressed Drought value; a value below the first threshold gives vanilla no-growth behavior on a dry day. Real water from rain, sprinklers or manual watering resets the consecutive-dry count. Protection changes only the water argument used by daily growth; it never writes wetness, weather or sprinkler state and never calls growth, harvest or maturation itself.",
            "耐旱是对连续缺水天数的确定性保护，不是每日概率。官方策略读取当前表达的 Drought 值；低于第一阈值的数值在缺水日仍按原版不生长。实际降雨、洒水器或手动浇水会重置连续缺水计数。保护只调整每日生长使用的水分参数，不写地块湿润、天气或洒水器状态，也不会自行调用生长、收获或成熟。"));
        var rows = new List<IReadOnlyList<string>>();
        var droughtRules = analysis.Policy.DroughtRules.OrderBy(rule => rule.Threshold).ToList();
        rows.Add(new[] { $"< {Percent(droughtRules[0].Threshold)}", "0 (" + S("vanilla dry-day behavior", "原版缺水行为") + ")" });
        for (int index = 0; index < droughtRules.Count; index++)
        {
            var rule = droughtRules[index];
            string range = index == droughtRules.Count - 1
                ? $"≥ {Percent(rule.Threshold)}"
                : S($"{Percent(rule.Threshold)} to < {Percent(droughtRules[index + 1].Threshold)}",
                    $"{Percent(rule.Threshold)} 至 < {Percent(droughtRules[index + 1].Threshold)}");
            rows.Add(new[] { range, rule.ProtectedDays + " " + S("consecutive dry day(s) still grow", "个连续缺水日仍可生长") });
        }
        Table(new[] { S("Expressed value", "表达值"), S("Protection", "保护") }, rows);
        P(S(
            "Protection applies only after the required number of consecutive dry days is reached; beyond the protected count, vanilla no-growth resumes. `ConsecutiveDryDays` state is Host-private `Crop.modData` (not a Core save field) and is not a licence to alter soil or weather. The per-crop dose tables and matrices show the copy counts that produce 60% or 100% for the relevant Schema.",
            "达到规定的连续缺水天数后才提供保护；超过保护天数后恢复原版不生长。连续缺水状态由 Host 私有的 `Crop.modData` 保存（不是 Core 存档字段），不会修改地块或天气。各作物剂量表/矩阵给出对应 Schema 中产生 60% 或 100% 所需的副本数。"));
        H(5, S("Core phenotype by Schema and favorable-copy count", "Core 表型：按 Schema 与有利副本数"));
        RenderTraitDoseTable(new[] { analysis.TargetTraits.Single(trait => trait.Kind == TargetTraitKind.DroughtTolerance) });
    }

    private void RenderContinuousHarvestTrait()
    {
        var spec = analysis.TargetTraits.Single(trait => trait.Kind == TargetTraitKind.ContinuousHarvest);
        H(4, "ContinuousHarvest");
        P(S(
            "Continuous Harvest is an all-copy recessive condition. Every expected copy of the locus on the real chromosome structure must carry the favorable `Ch` allele; any unfavorable `ch`, a missing copy, or a suppressed/dosage-incomplete value prevents expression. A material carrying some `Ch` without full expression is displayed as carried-but-not-expressed and follows single-harvest behavior. A missing favorable homozygote must never be counted as homozygous because the Schema/template knows the locus. All 16 official natively repeat-harvesting crops start with every copy of this locus fixed to `Ch`; natively single-harvest crops do not carry it in their official templates.",
            "持续收获是全应有副本隐性条件。真实染色体结构上每个应有副本都必须携带有利等位基因 `Ch`；任何不利 `ch`、缺失副本、被抑制或剂量不足都会阻止表达。只携带部分 `Ch` 但未完整表达的材料会显示为“携带但未表达”，并按一次性收获处理。不能因为 Schema/模板知道某位点就把缺失副本算作有利纯合。官方 16 种原版重复收获作物的模板均固定为全部副本 `Ch`；原本一次性收获作物的官方模板不含该位点。"));
        P(S(
            "Only full expression keeps the plant after harvest. A natively repeat-harvesting crop uses its vanilla regrow days and base period; a natively single-harvest crop uses reliable vanilla mature days instead. With `M` = sum of vanilla `DaysInPhase` (no genetic growth speed and no fertilizer re-application), `lower = max(2, ceil(0.75 × M))`: if a valid RegrowthRate speed exists, `period = max(lower, ceil(M / speed))`; with no valid speed, the candidate remains `M`, so the result is `M`. This differs from the lower bound being a default. Missing, negative, all-zero, over-summing phase data or an overflowing result falls back to single-harvest behavior. Without expression, even a natively repeat-harvesting crop is removed after harvest.",
            "只有完整表达才在收获后保留植株。原版重复收获作物采用原版再生天数作为基础周期；原本一次性收获作物改为使用可靠的原版成熟天数。令 `M` 为原版 `DaysInPhase` 总和（不应用遗传初速和肥料二次修正），`lower = max(2, ceil(0.75 × M))`：若存在有效 RegrowthRate 速度，`period = max(lower, ceil(M / speed))`；没有有效速度时候选值保持为 `M`，因此结果是 `M`，而不是把 75% 下限当默认值。成熟数据缺失、负数、全零、求和溢出或结果溢出时回退为一次性收获。未表达时，原版重复收获作物也会在收获后移除。"));
        P(S(
            "The new period is initialized once after a successful harvest through the existing harvest transaction; it is not a change to first growth, a new growth stage, or a daily tick. The official definitions include no natural mutation direction for this locus; it enters a lineage through initial template/founder material or through engineering where the Schema and a donor permit it.",
            "新周期仅在成功收获后经既有收获事务初始化一次；它不是首次生长修改、不会新增生长阶段，也不会逐日重算。当前官方定义没有该位点的自然突变方向；它只能通过初始模板/始祖材料，或在 Schema 与供体允许时通过工程进入家系。"));
        H(5, S("Core phenotype by Schema and favorable-copy count", "Core 表型：按 Schema 与有利副本数"));
        RenderTraitDoseTable(new[] { spec });
    }

    private void RenderBirdResistanceTrait()
    {
        var spec = analysis.TargetTraits.Single(trait => trait.Kind == TargetTraitKind.BirdResistance);
        H(4, "BirdResistance");
        P(S(
            "Bird Resistance uses favorable `Br` copies: 0 copies = 0% protection, exactly 1 copy = 60%, and 2 or more copies = 100%. The check occurs only after a vanilla crow has already selected a managed crop and would destroy it after the scarecrow protection check. Resistance never creates additional crows, re-rolls targets, adds attacks, or changes scarecrows, unmanaged crops or crop removal outside that final branch. A successful check cancels only that selected destruction; a failed/unknown check uses the existing normal managed-crop removal and lifecycle path.",
            "抗鸟害按有利 `Br` 副本数计算：0 个 = 0% 保护，恰好 1 个 = 60%，2 个及以上 = 100%。只有原版乌鸦已经选中受管理作物、经过稻草人保护检查并准备销毁时才会判定。抗性不会新增乌鸦、重选目标、追加攻击，也不会改变稻草人、未管理作物或该最终分支之外的移除。抵抗成功只取消本次已选中的销毁；抵抗失败/无法确认时使用既有受管理作物移除与生命周期路径。"));
        P(S(
            "Partial resistance uses an independent deterministic roll bound to save/material/tile/date and does not disturb `Game1.random`; 0% gives no protection and 100% is immune. The official definitions include no natural mutation direction for this locus; initial template/founder material and authorized engineering are the acquisition routes. The per-crop tables show the exact copy counts and whether the locus is present in the template, founder pools or only reachable by engineering.",
            "部分抗性使用绑定存档/材料/地块/日期的独立确定性随机，不扰动 `Game1.random`；0% 不提供保护，100% 免疫。当前官方定义没有该位点的自然突变方向；获取途径为初始模板/始祖材料或授权的工程。各作物表给出准确副本数，以及该位点是在模板、始祖群中，还是只能通过工程引入。"));
        H(5, S("Core phenotype by Schema and favorable-copy count", "Core 表型：按 Schema 与有利副本数"));
        RenderTraitDoseTable(new[] { spec });
    }

    private void RenderRegrowthTrait()
    {
        var spec = analysis.TargetTraits.Single(trait => trait.Kind == TargetTraitKind.RegrowthRate);
        H(4, "RegrowthRate");
        P(S(
            "RegrowthRate shortens the period after harvest, not first growth. For a natively repeat-harvesting crop, each successful harvest computes `max(1, round(vanillaRegrowDays / speed, AwayFromZero))` from the current vanilla `RegrowDays`; the result is initialized once, is not cumulative across cycles, and is not recomputed on load/map changes. For a natively single-harvest crop, R alone has no harvest-cycle effect; it becomes relevant only after Continuous Harvest is fully expressed, where it is used as the `speed` in the new-period formula above. A speed at or below zero, a non-finite value, or an overflowing result falls back to vanilla timing.",
            "RegrowthRate 缩短收获后的再生周期，不改变首次生长。对原版重复收获作物，每次成功收获都从原版 `RegrowDays` 计算 `max(1, round(vanillaRegrowDays / speed, AwayFromZero))`；结果只初始化一次，不会跨周期累计，也不会在读档/切换地图时重算。对原本一次性收获的作物，单独 R 没有收获周期效果；只有持续收获完整表达后，R 才作为上述新周期公式中的 `speed` 生效。速度小于等于零、非有限或结果溢出时回退原版周期。"));
        P(S(
            "The official crop timing snapshot records the vanilla `RegrowDays` as `-1` for single-harvest crops (displayed as none/one-time) and the positive vanilla regrowth days otherwise. The table below gives the Core speed multiplier at 0..N favorable copies; the matrix and crop profiles show which crops already repeat natively and which would need both Continuous Harvest and R.",
            "官方作物时间快照中，一次性作物的原版 `RegrowDays` 为 `-1`（显示为无/一次性），其他作物为正的再生天数。下表给出 0..N 个有利副本下的 Core 速度倍率；矩阵与作物档案标明哪些作物原本重复收获，哪些需要同时获得持续收获与 R。"));
        H(5, S("Core phenotype by Schema and favorable-copy count", "Core 表型：按 Schema 与有利副本数"));
        RenderTraitDoseTable(new[] { spec });
    }

    private string TraitDoseValue(TargetTraitKind kind, double value) => kind switch
    {
        TargetTraitKind.ColdTolerance or TargetTraitKind.HeatTolerance or
            TargetTraitKind.DroughtTolerance or TargetTraitKind.BirdResistance => Percent(value),
        TargetTraitKind.RegrowthRate => "×" + Num(value),
        _ => Num(value)
    };

    private void RenderTraitDoseTable(IReadOnlyList<TargetTraitSpec> traits)
    {
        var rows = new List<IReadOnlyList<string>>();
        foreach (var trait in traits)
        {
            foreach (var schema in analysis.Schemas)
            {
                string label = $"{SchemaFamily(schema)} ({S("ploidy", "倍性")} {RepresentativePloidy(schema)})";
                if (!analysis.SchemaTraitDoses.TryGetValue(OfficialDataLoader.SchemaTraitKey(schema, trait), out var dose))
                {
                    rows.Add(new[] { TargetTitle(trait), label, S("not registered", "未登记"), "—", "—", "—", "—" });
                    continue;
                }
                var values = new List<string> { TargetTitle(trait), label };
                for (int copies = 0; copies <= 4; copies++)
                    values.Add(copies <= dose.Length - 1 ? TraitDoseValue(trait.Kind, dose[copies]) : "—");
                rows.Add(values);
            }
        }
        Table(new[]
        {
            S("Trait", "性状"), S("Schema / ploidy", "Schema / 倍性"),
            S("0 copies", "0 副本"), S("1 copy", "1 副本"), S("2 copies", "2 副本"),
            S("3 copies", "3 副本"), S("4 copies", "4 副本")
        }, rows);
    }

    private int RepresentativePloidy(GenomeSchema schema) =>
        analysis.Crops.FirstOrDefault(crop => crop.Schema == schema)?.Species.InitialPloidy
        ?? throw new CropDocsException($"No official crop uses Schema '{schema.Identity.Id}'.");

    private void RenderEffectStatus()
    {
        H(4, S("What is integrated in the current build", "当前版本已接入与未接入的效果"));
        P(S(
            "The table below is a status summary for the current Alpha.5-F code, not a claim of in-game acceptance. \"Integrated\" means a current game or Core mutation/segregation path consumes the effect under automated tests; real-game behavior is still pending. \"Partial\" means a limited player-facing feedback/preference path (tasting feedback and/or NPC preference matching), not a direct vanilla stat change. \"Not direct\" means the value is available to phenotype/use evaluation and configured preference content only, with no direct vanilla health/stamina/price/machine/appearance hook.",
            "下表是当前 Alpha.5-F 代码状态摘要，不代表实机验收通过。“已接入”表示当前游戏或 Core 突变/分离路径在自动化测试下消费该效果，真实游戏行为仍待验收。“部分接入”表示有限的玩家反馈/偏好路径（品鉴反馈和/或 NPC 偏好匹配），不是直接改变原版数值。“未直接接入”表示该数值只供表型/用途评价及已配置偏好内容使用，尚无直接的原版生命/体力/售价/机器/外观挂钩。"));
        var rows = new List<IReadOnlyList<string>>();
        var suffixes = EffectOrder.ToList();
        foreach (string extra in analysis.EffectStatus.Keys.OrderBy(key => key, StringComparer.Ordinal))
            if (!suffixes.Contains(extra, StringComparer.Ordinal)) suffixes.Add(extra);
        foreach (string suffix in suffixes)
        {
            string status = analysis.EffectStatus.GetValueOrDefault(suffix) ?? EffectImplementationCatalog.NonDirect;
            string statusText = status switch
            {
                EffectImplementationCatalog.Direct => S("Integrated (automated candidate; in-game pending)", "已接入（自动化候选；实机待验收）"),
                EffectImplementationCatalog.Partial => S("Partial / indirect only", "部分/仅间接接入"),
                _ => S("No direct game effect", "无直接游戏效果")
            };
            rows.Add(new[] { EffectName(suffix), statusText, EffectNote(suffix) });
        }
        Table(new[] { S("Effect", "效果"), S("Status", "状态"), S("Scope / boundary", "范围与边界") }, rows);
    }

    private string EffectNote(string suffix) => suffix switch
    {
        "growth_speed" => S("First growth only; it does not change regrowth. Original growth speed is read from current crop data, not hardcoded.", "仅首次生长，不改变再生；原版生长速度从当前作物数据读取，不硬编码。"),
        "regrowth_speed" => S("Native regrowth and expressed Continuous Harvest on previously single-harvest crops; one initialization per harvest.", "原版再生及原本一次性作物在持续收获完整表达后的再生；每次收获初始化一次。"),
        "yield_bonus" => S("Extra primary harvest after vanilla quantity; integer part guaranteed, fractional part rolled once; ordinary side products are not amplified.", "在原版数量之后增加主要收获物；整数部分固定、小数部分一次抽取；普通副产物不放大。"),
        "market_value_multiplier" => S("Item sale/shipping price path; seed pricing may separately use the breeding-value seed pricing policy.", "物品出售/出货价格路径；种子定价可另行使用繁育价值种子定价策略。"),
        "flower_color" => S("Bound dyeable flower/crop color and colored harvest output; it does not alter genetics of the colored object.", "已绑定可染色花卉/作物的颜色与彩色收获输出；不改变彩色物品的遗传信息。"),
        "cold_resistance" or "heat_resistance" or "drought_resistance" =>
            S("Real season growth/survival, planting or deterministic consecutive-dry protection as described above; no soil/weather writes.", "按上文影响真实跨季生长/存活、播种或确定性连续缺水保护；不写土壤/天气。"),
        "continuous_harvest" => S("Full-expression trigger for regrowth on every crop; native repeat crops use vanilla regrow days, single-harvest crops use the new-period formula, and any ch suppresses regrowth.", "所有作物再生的完整表达触发器；原版重复收获作物采用原版再生天数，原本一次性作物采用新周期公式，任一 ch 抑制表达且不进入再生。"),
        "bird_resistance" => S("Final crow destruction branch only; 0/60/100% thresholds; no extra crows, retargeting or attacks.", "仅最终乌鸦销毁分支；0/60/100% 阈值；不新增乌鸦、重选目标或攻击次数。"),
        "genetic_stability" => S("Maturity mutation gate from Stability; it does not remove segregation or make an unstable genotype impossible to differ in offspring.", "由 Stability 决定的成熟突变门槛；不会消除分离，也不保证不稳定基因型不会产生不同后代。"),
        "recombination_tendency" => S("Core segregation/recombination-rate logic; a phenotype display value, not a Host price or appearance hook.", "Core 分离/重组率逻辑；表型展示值，不是 Host 售价或外观挂钩。"),
        "sweetness" or "acidity" or "aroma" or "spiciness" =>
            S("Tasting feedback/record and configured NPC preference matching; no direct vanilla health/stamina/price/machine effect.", "品鉴反馈/记录及已配置 NPC 偏好匹配；无直接的原版生命/体力/售价/机器效果。"),
        "nutrition_multiplier" or "healing_multiplier" =>
            S("Phenotype/use evaluation and configured NPC preference content only; eating health/stamina is not multiplied by this mod yet.", "仅表型/用途评价与已配置 NPC 偏好内容；食用生命/体力尚未由本模组倍增。"),
        "processing_bonus" => S("Phenotype/use evaluation and configured NPC preference content only; processing runtime (machine time/yield/price) remains deferred.", "仅表型/用途评价与已配置 NPC 偏好内容；加工运行时（机器时间/产量/价格）仍暂缓。"),
        "fruit_gloss" => S("Phenotype/use evaluation and configured NPC preference content only; no appearance or price hook.", "仅表型/用途评价与已配置 NPC 偏好内容；无外观或售价挂钩。"),
        _ => S("See current source and testing documentation for this effect.", "请参阅当前源码与测试文档。")
    };

    private void RenderReachability()
    {
        H(3, S("4. 46-crop reachability analysis", "4. 46 种作物育种可达性分析"));
        P(S(
            "For each crop and each of the six reference traits, the tables answer the ten checks in this order: (1) is the target locus in the species template; (2) does the default founder pool contain the favorable allele; (3) can ordinary self/cross breeding from the default founder material obtain the trait without engineering or mutation; (4) does a current maturity mutation rule allow obtaining the favorable allele; (5) can Lv5 chromosome engineering introduce the target locus; (6) can Lv8 single-gene engineering introduce it; (7) is there a compatible donor; (8) what is the theoretical phenotype ceiling; (9) what conditions are needed for the actual gameplay thresholds; (10) what Schema or structure limitation applies?",
            "每个作物、每个参考性状的表按以下十项回答：(1) 物种模板是否含目标位点；(2) 默认始祖群是否含有利等位基因；(3) 不使用工程或突变时，默认始祖材料的普通自交/杂交能否获得该性状；(4) 当前成熟突变规则能否获得有利等位基因；(5) Lv5 染色体工程能否引入目标位点；(6) Lv8 单基因工程能否引入；(7) 是否存在兼容供体；(8) 理论表型上限是多少；(9) 达到实际游戏效果阈值需要什么条件；(10) 当前 Schema 或遗传结构限制是什么？"));
        P(S(
            "**Definitions.** The default founder pool is `InitialPopulation`; named `FounderPopulations` are shown separately in each profile. \"Traditional\" means template present plus a favorable allele in the default founder pool, with no mutation/engineering step. \"Mutation\" means a current `stardew.maturity` rule can change an allele already present at that locus into the favorable allele; mutation cannot create a missing locus, and the Stability gate still applies. \"Present\" in an engineering column means the template already carries the locus, so introduction is not needed. \"Yes\" means the locus can be introduced by that level; \"No (Schema)\" means it is not registered in the species Schema; \"No (no donor)\" means no official same-Schema donor carries a favorable allele. Every engineering donor must hold explicit `core.ignore_species_restriction` authorization, and a normal final child must pass complete-structure and viability checks.",
            "**定义。** 默认始祖群指 `InitialPopulation`；命名 `FounderPopulations` 在各作物档案中单独列出。“传统”指模板存在且默认始祖群含有利等位基因，不借助突变或工程。“突变”指当前 `stardew.maturity` 规则可把该位点现有等位基因变为有利等位基因；突变不能创建缺失位点，且仍受稳定性门槛约束。工程列中的“模板已有”表示模板已携带位点，无需引入；“是”表示该级别可引入；“否（Schema）”表示物种 Schema 未登记；“否（无供体）”表示没有官方同 Schema 供体携带有利等位基因。所有工程供体都必须有显式 `core.ignore_species_restriction` 授权，最终正常子代必须通过完整结构与存活检查。"));
        P(S(
            "**Do not conflate the three levels.** A theoretical ceiling (for example \"all copies Ch\" or \"2 dry days\") is the maximum phenotype if the required alleles and legal structure exist. Schema/structure legality is whether the species' Schema, development rule and a complete gamete/offspring allow that structure. Actual reachability is whether the template/founders, mutation, traditional breeding or Lv5/Lv8 with a real donor can produce it. In particular, a Schema-registered locus is often **not** in the species template and is **not** traditionally reachable; those rows show an engineering-only path or a Schema limit.",
            "**不得混淆三个层次。** 理论上限（如“全部副本 Ch”或“连续缺水保护 2 天”）是拥有所需等位基因和合法结构时的最大表型。遗传结构合法性指物种 Schema、发育规则以及完整配子/子代结构是否允许该结构。实际可达性指模板/始祖群、突变、传统育种或带真实供体的 Lv5/Lv8 能否产生它。特别地，Schema 已登记位点经常**不在**物种模板中，也**不能**通过传统育种获得；对应行会显示仅工程路径或 Schema 限制。"));

        H(4, S("Summary counts (46 official crops)", "汇总计数（46 种官方作物）"));
        var summaryRows = new List<IReadOnlyList<string>>();
        foreach (var trait in analysis.TargetTraits)
        {
            var facts = analysis.Crops.Select(crop => crop.Traits[trait.ReferenceId]).ToList();
            summaryRows.Add(new[]
            {
                TargetTitle(trait),
                facts.Count(item => item.TemplatePresent).ToString(CultureInfo.InvariantCulture),
                facts.Count(item => item.DefaultFounderFavorable).ToString(CultureInfo.InvariantCulture),
                facts.Count(item => item.TraditionalReachable).ToString(CultureInfo.InvariantCulture),
                facts.Count(item => item.MutationReachable).ToString(CultureInfo.InvariantCulture),
                facts.Count(item => item.Lv5 == EngineeringAvailability.CanIntroduce).ToString(CultureInfo.InvariantCulture),
                facts.Count(item => item.Lv8 == EngineeringAvailability.CanIntroduce).ToString(CultureInfo.InvariantCulture),
                facts.Count(item => item.DonorSpeciesId != null).ToString(CultureInfo.InvariantCulture),
                facts.Count(item => !item.SchemaRegistered).ToString(CultureInfo.InvariantCulture)
            });
        }
        Table(new[]
        {
            S("Trait", "性状"), S("Template", "模板"), S("Default founder", "默认始祖"), S("Traditional", "传统"),
            S("Mutation", "突变"), S("Lv5 new introduction", "Lv5 新引入"), S("Lv8 new introduction", "Lv8 新引入"),
            S("Has donor", "有供体"), S("Schema missing", "Schema 缺失")
        }, summaryRows);

        foreach (var trait in analysis.TargetTraits)
        {
            H(4, TargetTitle(trait));
            H(5, S("Reachability decision matrix", "可达性判定矩阵"));
            var decisionRows = analysis.Crops.Select(crop =>
            {
                var facts = crop.Traits[trait.ReferenceId];
                return (IReadOnlyList<string>)new[]
                {
                    Name(crop),
                    YesNo(facts.TemplatePresent),
                    YesNo(facts.DefaultFounderFavorable),
                    YesNo(facts.TraditionalReachable),
                    MutationCell(facts),
                    EngineeringCell(facts.Lv5, facts.SchemaRegistered, facts.DonorSpeciesId != null),
                    EngineeringCell(facts.Lv8, facts.SchemaRegistered, facts.DonorSpeciesId != null),
                    DonorCell(facts),
                    CeilingCell(facts)
                };
            }).ToList();
            Table(new[]
            {
                S("Crop", "作物"), S("Template", "模板"), S("Default founder", "默认始祖"),
                S("Traditional", "传统"), S("Mutation", "突变"), S("Lv5", "Lv5"), S("Lv8", "Lv8"),
                S("Compatible donor", "兼容供体"), S("Theoretical ceiling", "理论上限")
            }, decisionRows);

            H(5, S("Gameplay threshold and structural limit", "游戏效果阈值与结构限制"));
            var thresholdRows = analysis.Crops.Select(crop =>
            {
                var facts = crop.Traits[trait.ReferenceId];
                return (IReadOnlyList<string>)new[]
                {
                    Name(crop), ThresholdCell(crop, facts), LimitCell(crop, facts)
                };
            }).ToList();
            Table(new[]
            {
                S("Crop", "作物"), S("Threshold / needed copies", "阈值与所需副本"), S("Schema / genetic-structure limit", "Schema / 遗传结构限制")
            }, thresholdRows);
        }
    }

    private string MutationCell(TraitFacts facts)
    {
        if (facts.MutationReachable)
            return S("Yes", "是");
        if (!facts.TemplatePresent)
            return S("No (locus absent)", "否（位点缺失）");
        return S("No (no mutation rule)", "否（无突变规则）");
    }

    private string EngineeringCell(EngineeringAvailability availability, bool schemaRegistered, bool donor)
    {
        if (availability == EngineeringAvailability.Present) return S("Present", "模板已有");
        if (availability == EngineeringAvailability.CanIntroduce) return S("Yes", "是");
        return !schemaRegistered ? S("No (Schema)", "否（Schema）") : donor ? S("No", "否") : S("No (no donor)", "否（无供体）");
    }

    private string DonorCell(TraitFacts facts)
    {
        if (facts.DonorSpeciesId == null)
            return S("None", "无");
        var donor = analysis.Crops.FirstOrDefault(crop => crop.Species.Id == facts.DonorSpeciesId);
        string donorName = donor == null ? facts.DonorSpeciesId : Name(donor);
        return facts.DonorSameSpecies
            ? S($"Self ({donorName}; same species/Schema)", $"自身（{donorName}；同物种/Schema）")
            : S($"{donorName} (same Schema)", $"{donorName}（同 Schema）");
    }

    private string CeilingCell(TraitFacts facts)
    {
        if (!facts.SchemaRegistered || facts.Dose == null) return S("— (not registered)", "—（未登记）");
        return facts.Spec.Kind switch
        {
            TargetTraitKind.ColdTolerance or TargetTraitKind.HeatTolerance or TargetTraitKind.BirdResistance =>
                Percent(facts.CeilingValue) + " " + S("tolerance/resistance", "抗性"),
            TargetTraitKind.DroughtTolerance =>
                DroughtDays(facts.CeilingValue) + " " + S("protected dry day(s)", "个缺水保护日"),
            TargetTraitKind.ContinuousHarvest =>
                S($"all {facts.Dose.Length - 1} copies Ch (value {Num(facts.CeilingValue)})",
                    $"全部 {facts.Dose.Length - 1} 个副本为 Ch（数值 {Num(facts.CeilingValue)}）"),
            TargetTraitKind.RegrowthRate => "×" + Num(facts.CeilingValue),
            _ => Percent(facts.CeilingValue)
        };
    }

    private int DroughtDays(double value) =>
        analysis.Policy.DroughtRules.Where(rule => value + 1e-9 >= rule.Threshold)
            .Select(rule => rule.ProtectedDays).DefaultIfEmpty(0).Max();

    private int? MinimumCopies(TraitFacts facts, double threshold)
    {
        if (facts.Dose == null) return null;
        for (int copies = 0; copies < facts.Dose.Length; copies++)
            if (facts.Dose[copies] + 1e-9 >= threshold) return copies;
        return null;
    }

    private string ThresholdCell(CropModel crop, TraitFacts facts)
    {
        if (!facts.SchemaRegistered || facts.Dose == null)
            return S("Unavailable: the locus is not registered in this Schema.",
                "不可用：该位点未在当前 Schema 登记。");
        string prefix = facts.TemplatePresent ? "" : S("After engineering introduction: ", "工程引入后：");
        return prefix + facts.Spec.Kind switch
        {
            TargetTraitKind.ColdTolerance or TargetTraitKind.HeatTolerance => TemperatureThreshold(crop, facts),
            TargetTraitKind.DroughtTolerance => DroughtThreshold(facts),
            TargetTraitKind.ContinuousHarvest => ContinuousThreshold(crop, facts),
            TargetTraitKind.BirdResistance => BirdThreshold(facts),
            TargetTraitKind.RegrowthRate => RegrowthThreshold(crop, facts),
            _ => S("See profile.", "见作物档案。")
        };
    }

    private string TemperatureThreshold(CropModel crop, TraitFacts facts)
    {
        if (facts.SeasonTargets.Count == 0)
            return S("No additional season is unlocked from this crop's native seasons by this tolerance under the official matrix.",
                "按官方矩阵，该抗性不会为该作物当前原版季节集合解锁新的季节。");
        var groups = facts.SeasonTargets
            .GroupBy(target => (target.GrowthThreshold, target.PlantThreshold))
            .OrderBy(group => group.Key.PlantThreshold).ThenBy(group => group.Key.GrowthThreshold)
            .Select(group =>
            {
                int? grow = MinimumCopies(facts, group.Key.GrowthThreshold);
                int? plant = MinimumCopies(facts, group.Key.PlantThreshold);
                string seasons = string.Join(language == OutputLanguage.English ? ", " : "、",
                    group.Select(target => SeasonName(target.TargetSeason)));
                string growText = grow is int g ? Percent(group.Key.GrowthThreshold) + " (" + CopiesLabel(g) + ")" : Percent(group.Key.GrowthThreshold);
                string plantText = plant is int p ? Percent(group.Key.PlantThreshold) + " (" + CopiesLabel(p) + ")" : Percent(group.Key.PlantThreshold);
                return S($"{seasons}: grow/survive ≥{growText}, plant ≥{plantText}",
                    $"{seasons}：生长/存活 ≥{growText}，播种 ≥{plantText}");
            });
        return string.Join("; ", groups) + ".";
    }

    private string DroughtThreshold(TraitFacts facts)
    {
        var parts = new List<string>();
        foreach (var rule in analysis.Policy.DroughtRules.OrderBy(rule => rule.Threshold))
        {
            int? copies = MinimumCopies(facts, rule.Threshold);
            if (copies == null) continue;
            parts.Add(S($"{rule.ProtectedDays} dry day(s) at ≥{Percent(rule.Threshold)} ({CopiesLabel(copies.Value)})",
                $"{rule.ProtectedDays} 个连续缺水日：≥{Percent(rule.Threshold)}（{CopiesLabel(copies.Value)}）"));
        }
        return parts.Count == 0
            ? S("No drought protection threshold is reachable with the available copies.", "现有副本数无法达到任何耐旱保护阈值。")
            : string.Join("; ", parts) + ".";
    }

    private string ContinuousThreshold(CropModel crop, TraitFacts facts)
    {
        int copies = facts.Dose!.Length - 1;
        if (crop.Vanilla.RegrowDays > 0)
            return S($"All {CopiesLabel(copies)} must be Ch; when expressed, native repeat crop uses base {crop.Vanilla.RegrowDays} d and RegrowthRate; otherwise no regrowth.",
                $"全部 {copies} 个副本为 Ch；表达时原版重复收获作物采用基础 {crop.Vanilla.RegrowDays} 天并受 RegrowthRate 影响；未表达则不进入再生。");
        int mature = crop.Vanilla.DaysInPhase.Sum();
        double speed = crop.Traits["RegrowthRate"].CeilingValue;
        int? withSpeed = ContinuousPeriod(mature, speed);
        int? lower = LowerBound(mature);
        return S(
            $"All {CopiesLabel(copies)} must be Ch. New period: no R = {mature} d; with max R ×{Num(speed)} = {withSpeed?.ToString(CultureInfo.InvariantCulture) ?? "—"} d; lower bound {lower?.ToString(CultureInfo.InvariantCulture) ?? "—"} d.",
            $"全部 {copies} 个副本为 Ch。新周期：无 R = {mature} 天；最大 R ×{Num(speed)} = {withSpeed?.ToString(CultureInfo.InvariantCulture) ?? "—"} 天；下限 {lower?.ToString(CultureInfo.InvariantCulture) ?? "—"} 天。");
    }

    private static int? LowerBound(int mature)
    {
        if (mature <= 0) return null;
        long lower = Math.Max(2, (3L * mature + 3) / 4);
        return lower > int.MaxValue ? null : (int)lower;
    }

    private static int? ContinuousPeriod(int mature, double? speed)
    {
        if (mature <= 0) return null;
        long lower = Math.Max(2, (3L * mature + 3) / 4);
        long candidate = mature;
        if (speed is double value && double.IsFinite(value) && value > 0)
        {
            double requested = mature / value;
            if (double.IsFinite(requested) && requested <= int.MaxValue) candidate = (long)Math.Ceiling(requested);
        }
        long result = Math.Max(lower, candidate);
        return result > int.MaxValue ? null : (int)result;
    }

    private string BirdThreshold(TraitFacts facts)
    {
        int n = facts.Dose!.Length - 1;
        int? min60 = MinimumCopies(facts, 0.6);
        int? min100 = MinimumCopies(facts, 1.0);
        string one = n >= 1 ? Percent(facts.Dose[1]) : "—";
        string two = n >= 2 ? Percent(facts.Dose[2]) : "—";
        return S($"1 copy = {one}; 2+ copies = {two}; minimum copies for 60%/100% = {min60?.ToString(CultureInfo.InvariantCulture) ?? "—"}/{min100?.ToString(CultureInfo.InvariantCulture) ?? "—"}.",
            $"1 副本 = {one}；2+ 副本 = {two}；达到 60%/100% 所需最少副本数 = {min60?.ToString(CultureInfo.InvariantCulture) ?? "—"}/{min100?.ToString(CultureInfo.InvariantCulture) ?? "—"}。");
    }

    private string RegrowthThreshold(CropModel crop, TraitFacts facts)
    {
        var values = facts.Dose!;
        var parts = Enumerable.Range(0, values.Length).Select(copies =>
            S($"{CopiesLabel(copies)} = ×{Num(values[copies])}", $"{copies} 副本 = ×{Num(values[copies])}"));
        string all = string.Join("; ", parts) + ".";
        if (crop.Vanilla.RegrowDays > 0)
            return all + S($" Native repeat when Ch is expressed: period = max(1, round({crop.Vanilla.RegrowDays} / speed, AwayFromZero)); otherwise no regrowth.",
                $" 原版重复收获在 Ch 表达时：周期 = max(1, round({crop.Vanilla.RegrowDays} / speed, AwayFromZero))；未表达则不进入再生。");
        return all + S(" On this native single-harvest crop, R alone starts no regrowth; it acts only after Continuous Harvest is fully expressed.",
            " 本作物原本一次性收获，单独 R 不会启动再生；仅在持续收获完整表达后生效。");
    }

    private string LimitCell(CropModel crop, TraitFacts facts)
    {
        if (!facts.SchemaRegistered)
            return S(
                $"Locus `{facts.Spec.LocusId}` is not registered in `{crop.Schema.Identity.Id}`. Lv5 and Lv8 cannot introduce it and cross-Schema fusion is not allowed; a separately approved Schema/template change would be required.",
                $"位点 `{facts.Spec.LocusId}` 未在 `{crop.Schema.Identity.Id}` 登记。Lv5/Lv8 不能引入，且不允许跨 Schema 融合；需另行批准修改 Schema/模板。");
        var locus = crop.Schema.Loci.Single(item => item.Id == facts.Spec.LocusId);
        string range = S($"{crop.Development.MinViablePloidy}–{crop.Development.MaxViablePloidy}",
            $"{crop.Development.MinViablePloidy}–{crop.Development.MaxViablePloidy}");
        if (!facts.TemplatePresent)
        {
            var others = crop.TemplateLoci.Where(id => id != facts.Spec.LocusId)
                .Where(id => crop.Schema.Loci.Single(item => item.Id == id).Chromosome == locus.Chromosome)
                .Select(LocusName).ToList();
            string otherText = others.Count == 0
                ? S("no other template locus is on that chromosome", "该染色体上没有其他模板位点")
                : S("other template loci on that chromosome: ", "该染色体上的其他模板位点：") +
                    string.Join(language == OutputLanguage.English ? ", " : "、", others);
            return S(
                $"Template lacks this locus; founders and mutation cannot create it. Lv8 inserts into both fusion gametes (both sides must carry the same locus set); Lv5 replaces chromosome {locus.Chromosome} and may drop loci on that chromosome ({otherText}). Final child must be complete and viable (ploidy {range}).",
                $"模板不含该位点；始祖群与突变不能创建它。Lv8 需向两枚融合配子插入（两侧位点集合必须一致）；Lv5 会替换 {locus.Chromosome} 号染色体，可能丢失该染色体上的其他位点（{otherText}）。最终子代必须完整且可存活/可育（倍性 {range}）。");
        }
        return S(
            $"Template already carries the locus. Complete fusion requires both gametes to carry the locus set; the child must keep its real copies and pass viability/fertility (ploidy {range}). Missing copies are not auto-filled.",
            $"模板已携带该位点。完整融合要求两枚配子都携带该位点集合；子代必须保留其真实副本并通过存活/可育检查（倍性 {range}）。缺失副本不会自动补齐。");
    }

    private void RenderCropProfiles()
    {
        H(3, S("5. Official crop profiles (46)", "5. 46 种官方作物档案"));
        P(S(
            "The index preserves the crop names, seed-role IDs (including experimental seedlings), harvest IDs, complete-gamete IDs, initial ploidy and legal viable range used by the previous compatibility list. Each profile below adds chromosomes, Schema, vanilla seasons/timing, template genotype/alleles, founder distributions, direct expression rules, Core target-trait dose values, integrated-effect status and acquisition/reachability notes.",
            "索引保留此前兼容性清单中的作物名称、种子角色 ID（含实验幼苗）、收获物 ID、完整配子 ID、初始倍性与合法存活范围。下方各档案进一步给出染色体、Schema、原版季节/周期、模板基因型/等位基因、始祖分布、直接表达规则、Core 目标性状剂量、效果接入状态及获取/可达性说明。"));

        var indexRows = analysis.Crops.Select(crop => (IReadOnlyList<string>)new[]
        {
            Name(crop),
            crop.Slug,
            string.Join(", ", crop.SeedRoleIds),
            string.Join(", ", crop.HarvestIds),
            string.Join(", ", crop.GameteIds),
            crop.Species.InitialPloidy.ToString(CultureInfo.InvariantCulture),
            $"{crop.Development.MinViablePloidy}–{crop.Development.MaxViablePloidy}"
        }).ToList();
        Table(new[]
        {
            S("Crop", "作物"), S("Slug", "标识"), S("Seed-role IDs (including seedlings)", "种子角色 ID（含幼苗）"),
            S("Harvest IDs", "收获物 ID"), S("Gamete IDs", "配子 ID"), S("Initial ploidy", "初始倍性"),
            S("Legal viable ploidy", "合法存活倍性")
        }, indexRows);

        foreach (var crop in analysis.Crops) RenderCropProfile(crop);
    }

    private void RenderCropProfile(CropModel crop)
    {
        H(4, $"{Name(crop)} ({OtherName(crop)}) — `{crop.Slug}`");
        var identityRows = new List<IReadOnlyList<string>>
        {
            new[] { S("Names", "名称"), $"{crop.EnglishName} / {crop.ChineseName}" },
            new[] { S("Species ID", "物种 ID"), $"`{crop.Species.Id}`" },
            new[] { S("Schema", "Schema"), $"`{crop.Schema.Identity.Id}` (v{crop.Schema.Identity.Version})" },
            new[] { S("Chromosomes (count; lengths)", "染色体（条数；长度）"), $"{crop.Schema.Chromosomes.Count} ({string.Join(", ", crop.Schema.Chromosomes.OrderBy(item => item.Number).Select(item => $"{item.Number}:{item.Length}"))})" },
            new[] { S("Ploidy", "倍性"), S($"{crop.Species.InitialPloidy} initial; viable {crop.Development.MinViablePloidy}–{crop.Development.MaxViablePloidy}; fertile {crop.Development.MinFertilePloidy}–{crop.Development.MaxFertilePloidy}",
                $"{crop.Species.InitialPloidy} 初始；存活 {crop.Development.MinViablePloidy}–{crop.Development.MaxViablePloidy}；可育 {crop.Development.MinFertilePloidy}–{crop.Development.MaxFertilePloidy}") },
            new[] { S("Seed-role IDs (including seedlings)", "种子角色 ID（含幼苗）"), string.Join(", ", crop.SeedRoleIds) },
            new[] { S("Harvest IDs", "收获物 ID"), string.Join(", ", crop.HarvestIds) },
            new[] { S("Complete-gamete IDs", "完整配子 ID"), string.Join(", ", crop.GameteIds) },
            new[] { S("Plant-role IDs", "植株角色 ID"), string.Join(", ", crop.PlantIds) },
            new[] { S("Vanilla seasons", "原版适宜季节"), SeasonList(crop.Vanilla) },
            new[] { S("Vanilla maturity / regrowth", "原版成熟 / 再生"), S($"{crop.Vanilla.DaysInPhase.Sum()} d mature ({string.Join("+", crop.Vanilla.DaysInPhase)}); {(crop.Vanilla.RegrowDays > 0 ? crop.Vanilla.RegrowDays + " d regrowth" : "none (one-time harvest)")}",
                $"{crop.Vanilla.DaysInPhase.Sum()} 天成熟（{string.Join("+", crop.Vanilla.DaysInPhase)}）；{(crop.Vanilla.RegrowDays > 0 ? crop.Vanilla.RegrowDays + " 天再生" : "无（一次性收获）")}") },
            new[] { S("Vanilla harvest method", "原版收获方式"), crop.Vanilla.HarvestMethod == "Scythe" ? S("Scythe", "镰刀") : S("Grab", "手摘") }
        };
        Table(new[] { S("Field", "字段"), S("Value", "值") }, identityRows);

        P(S("**Template genotype** (`InitialGenes`, kept in listed copy order): " + string.Join("; ", crop.TemplateGenotype.Select(pair => $"`{pair.Key}` = {string.Join("/", pair.Value)}")) + ".",
            "**默认模板基因型**（`InitialGenes`，保留列出的副本顺序）：" + string.Join("；", crop.TemplateGenotype.Select(pair => $"`{pair.Key}` = {string.Join("/", pair.Value)}")) + "。"));
        var alleleParts = crop.TemplateLoci.Select(locusId =>
        {
            var locus = crop.Schema.Loci.Single(item => item.Id == locusId);
            return $"`{locusId}` {{{string.Join(", ", locus.Alleles.Select(allele => allele.Id))}}}";
        });
        P(S("**Template loci and available allele sets:** " + string.Join("; ", alleleParts) + ".",
            "**模板位点与可用等位基因集合：**" + string.Join("；", alleleParts) + "。"));
        P(crop.SchemaLociAbsentFromTemplate.Count == 0
            ? S("**Schema loci not in the template:** none.", "**Schema 中但不在模板的位点：**无。")
            : S("**Schema loci not in the template (engineering targets only when a compatible donor exists, subject to legality):** " + string.Join(", ", crop.SchemaLociAbsentFromTemplate.Select(LocusName)) + ".",
                "**Schema 中但不在模板的位点（仅当存在兼容供体且合法时可作为工程目标）：**" + string.Join("、", crop.SchemaLociAbsentFromTemplate.Select(LocusName)) + "。"));

        H(5, S("Founder populations", "始祖群分布"));
        BulletFounderPools(crop);

        H(5, S("Expression rules for template loci", "模板位点的表达规则"));
        var ruleRows = crop.LocusRules.Where(row => crop.TemplateLoci.Contains(row.Locus.Id, StringComparer.Ordinal))
            .Select(row => (IReadOnlyList<string>)new[]
            {
                $"`{row.Locus.Id}` ({LocusName(row.Locus.Id)})",
                string.Join(", ", row.Locus.Alleles.Select(allele => allele.Id)),
                DirectRulesText(row)
            }).ToList();
        Table(new[] { S("Locus", "位点"), S("Alleles", "等位基因"), S("Trait / dosage rules", "性状 / 剂量规则") }, ruleRows);
        if (crop.Interactions.Count > 0)
        {
            P(S("**Interactions applying to this crop** (Core applies these to the original genotype snapshot):",
                "**适用于本作物的互作**（Core 按原始基因型快照应用）："));
            foreach (var interaction in crop.Interactions) Bullet(InteractionText(interaction));
            md.AppendLine();
        }

        H(5, S("Core phenotype by favorable-copy count (reference traits)", "Core 表型：按有利副本数（参考性状）"));
        var doseRows = analysis.TargetTraits.Select(trait =>
        {
            var facts = crop.Traits[trait.ReferenceId];
            string state = !facts.SchemaRegistered ? S("not registered in Schema", "Schema 未登记")
                : facts.TemplatePresent ? S("template", "模板") : S("Schema only (not in template)", "仅 Schema（不在模板）");
            var row = new List<string> { TargetTitle(trait), state };
            for (int copies = 0; copies <= 4; copies++)
                row.Add(facts.Dose != null && copies < facts.Dose.Length
                    ? TraitDoseValue(trait.Kind, facts.Dose[copies]) : "—");
            return (IReadOnlyList<string>)row;
        }).ToList();
        Table(new[]
        {
            S("Trait", "性状"), S("Locus state", "位点状态"), S("0", "0"), S("1", "1"),
            S("2", "2"), S("3", "3"), S("4", "4")
        }, doseRows);
        P(S(
            "These values are computed by Core with exactly k favorable copies and the other copies carrying the other allele; \"—\" means the copy count exceeds this crop's ploidy. The same-Schema representative rows appear in section 3 by Schema. The per-crop reachability matrices state which of these values are actually obtainable.",
            "这些数值由 Core 用恰好 k 个有利副本、其余副本携带另一等位基因计算；“—”表示副本数超过该作物倍性。第 3 节按 Schema 给出同 Schema 代表行。各作物可达性矩阵说明这些数值实际能否获得。"));

        H(5, S("Integrated effects and acquisition routes", "已接入效果与获取途径"));
        Bullet(S("**Integrated game/Core path effects from template loci:** " + EffectList(crop.DirectEffects), "**模板位点中已接入游戏/Core 路径的效果：**" + EffectList(crop.DirectEffects)));
        Bullet(S("**Partial/indirect effects from template loci:** " + EffectList(crop.PartialEffects), "**模板位点中部分/间接接入的效果：**" + EffectList(crop.PartialEffects)));
        Bullet(S("**No direct game effect yet from template loci:** " + EffectList(crop.NonDirectEffects), "**模板位点中尚无直接游戏效果的效果：**" + EffectList(crop.NonDirectEffects)));
        Bullet(TraditionalSummary(crop));
        Bullet(EngineeringSummary(crop));
        Bullet(SchemaLimitSummary(crop));
        Bullet(MutationSummary(crop));
        Bullet(SourceSummary(crop));
        Bullet(S("**Favorable named-founder routes:** " + NamedFounderSummary(crop), "**命名始祖群中的有利路线：**" + NamedFounderSummary(crop)));
        md.AppendLine();
    }

    private string DirectRulesText(LocusRuleRow row)
    {
        var parts = new List<string>();
        foreach (var rule in row.TraitRules)
            parts.Add(S($"if {ConditionsText(rule.Conditions)} → {EffectNameFromId(rule.EffectId)} = {ValueText(rule.NumericValue, rule.DiscreteValue)} (priority {rule.Priority})",
                $"若 {ConditionsText(rule.Conditions)} → {EffectNameFromId(rule.EffectId)} = {ValueText(rule.NumericValue, rule.DiscreteValue)}（优先级 {rule.Priority}）"));
        foreach (var rule in row.DosageRules)
        {
            string alleleValues = string.Join(", ", rule.AlleleValues.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => $"{pair.Key}={Num(pair.Value)}"));
            string clamp = rule.Minimum == null && rule.Maximum == null ? S("no clamp", "不夹取")
                : S($"clamp {rule.Minimum?.ToString("0.####", CultureInfo.InvariantCulture) ?? "−∞"}–{rule.Maximum?.ToString("0.####", CultureInfo.InvariantCulture) ?? "+∞"}",
                    $"夹取 {rule.Minimum?.ToString("0.####", CultureInfo.InvariantCulture) ?? "−∞"}–{rule.Maximum?.ToString("0.####", CultureInfo.InvariantCulture) ?? "+∞"}");
            parts.Add(S($"dosage ({rule.Mode}, {rule.Basis}): {alleleValues}; baseline {Num(rule.Baseline)}; {clamp}; priority {rule.Priority}",
                $"剂量（{rule.Mode}，{rule.Basis}）：{alleleValues}；基线 {Num(rule.Baseline)}；{clamp}；优先级 {rule.Priority}"));
        }
        return parts.Count == 0 ? S("No direct rule (see interactions).", "无直接规则（见互作）。") : string.Join("<br>", parts);
    }

    private string ValueText(double? numeric, string? discrete) =>
        numeric is double value ? Num(value) : discrete ?? "—";

    private string ConditionsText(IReadOnlyList<AlleleCondition> conditions)
    {
        if (conditions.Count == 0) return S("always", "始终");
        return string.Join(language == OutputLanguage.English ? " and " : "且", conditions.Select(ConditionText));
    }

    private string ConditionText(AlleleCondition condition)
    {
        string amount = condition.Maximum is int max
            ? (max == condition.Minimum ? $"={condition.Minimum}" : $"={condition.Minimum}–{max}")
            : $"≥{condition.Minimum}";
        return $"`{condition.LocusId}` {condition.AlleleId} {amount}";
    }

    private string InteractionText(GeneInteractionRule rule)
    {
        var parts = new List<string>();
        if (rule.Conditions.Count > 0) parts.Add(ConditionsText(rule.Conditions));
        foreach (var phase in rule.PhaseConditions)
            parts.Add("[" + string.Join(" + ", phase.Alleles.Select(allele => $"`{allele.LocusId}` {allele.AlleleId}")) + " " + S("same chromosome copy", "同染色体副本") + "]");
        string when = parts.Count == 0 ? S("always", "始终") : string.Join(" " + S("and", "且") + " ", parts);
        string action = rule.Action switch
        {
            InteractionAction.Add => S("add", "加"),
            InteractionAction.Multiply => S("multiply", "乘"),
            InteractionAction.Block => S("block", "阻断"),
            _ => rule.Action.ToString()
        };
        return $"`{rule.StageId}` → `{rule.TargetId}`: {when} {action} {Num(rule.Value)} (priority {rule.Priority}).";
    }

    private void BulletFounderPools(CropModel crop)
    {
        foreach (var pool in crop.FounderPools)
        {
            string title = pool.IsDefault ? S("Default (`InitialPopulation`)", "默认（`InitialPopulation`）") : $"`{pool.Name}`";
            string basis = pool.Basis == "weighted"
                ? S($"weighted genotypes: {pool.EntryCount} entries, total weight {pool.WeightTotal}",
                    $"加权基因型：{pool.EntryCount} 条，总权重 {pool.WeightTotal}")
                : S($"allele distribution: {pool.DistributionLocusCount} loci drawn independently per copy; other template loci stay fixed",
                    $"等位基因分布：{pool.DistributionLocusCount} 个位点按每个副本独立抽取；其他模板位点保持固定");
            var alleleParts = pool.AlleleFrequencies.Select(pair =>
            {
                var locus = crop.Schema.Loci.Single(item => item.Id == pair.Key);
                var freq = string.Join("/", locus.Alleles.Select(allele =>
                    $"{allele.Id} {Percent(pair.Value.GetValueOrDefault(allele.Id, 0d))}"));
                return $"`{pair.Key}` {{{freq}}}";
            });
            var copiesParts = pool.FavorableCopyDistributions.Select(pair =>
            {
                string values = string.Join("/", pair.Value.Select((probability, copies) => $"{copies}:{Percent(probability)}"));
                return $"{LocusName(crop.Traits[pair.Key].Spec.LocusId)} {crop.Traits[pair.Key].FavorableAllele} copies [{values}]";
            });
            string copyText = copiesParts.Any()
                ? S("Favorable-copy distributions (target loci): ", "目标位点有利副本数分布：") + string.Join("; ", copiesParts) + "."
                : S("No reference target locus is carried by the template, so there is no favorable-copy target distribution.", "模板不携带任何参考目标位点，因此没有目标有利副本分布。");
            Bullet($"{title}: {basis}. {S("Allele marginals", "等位基因边际频率")}: {string.Join("; ", alleleParts)}. {copyText}");
        }
        md.AppendLine();
    }

    private string EffectList(IReadOnlyList<string> suffixes) =>
        suffixes.Count == 0 ? S("none", "无") : string.Join(language == OutputLanguage.English ? ", " : "、", suffixes.Select(EffectName));

    private string TraditionalSummary(CropModel crop)
    {
        var traits = analysis.TargetTraits.Where(trait => crop.Traits[trait.ReferenceId].TraditionalReachable)
            .Select(TargetTitle).ToList();
        return S("**Traditional reach from the default founders:** " + (traits.Count == 0 ? "none of the six reference traits." : string.Join(", ", traits) + "."),
            "**自默认始祖的普通育种可达：**" + (traits.Count == 0 ? "六个参考性状均不可达。" : string.Join("、", traits) + "。"));
    }

    private string EngineeringSummary(CropModel crop)
    {
        var intro = analysis.TargetTraits.Where(trait => crop.Traits[trait.ReferenceId].Lv5 == EngineeringAvailability.CanIntroduce)
            .Select(TargetTitle).ToList();
        var present = analysis.TargetTraits.Where(trait => crop.Traits[trait.ReferenceId].Lv5 == EngineeringAvailability.Present)
            .Select(TargetTitle).ToList();
        return S("**Lv5/Lv8 engineering range:** new introduction via a compatible donor: " + (intro.Count == 0 ? "none of the six reference traits" : string.Join(", ", intro)) +
            "; template-present (no introduction needed): " + (present.Count == 0 ? "none" : string.Join(", ", present)) + ". Lv8 is the precise single-gene route; Lv5 replaces whole chromosome copies.",
            "**Lv5/Lv8 工程范围：** 经兼容供体新引入：" + (intro.Count == 0 ? "六个参考性状均无" : string.Join("、", intro)) +
            "；模板已有（无需引入）：" + (present.Count == 0 ? "无" : string.Join("、", present)) + "。Lv8 为精准单基因路线；Lv5 替换整条染色体副本。");
    }

    private string SchemaLimitSummary(CropModel crop)
    {
        var unavailable = analysis.TargetTraits.Where(trait => !crop.Traits[trait.ReferenceId].SchemaRegistered)
            .Select(trait => trait.ReferenceId + " (" + LocusName(trait.LocusId) + ")").ToList();
        return S("**Not available under the current Schema:** " + (unavailable.Count == 0 ? "none of the six reference traits." : string.Join(", ", unavailable) + "."),
            "**当前 Schema 下不可用：**" + (unavailable.Count == 0 ? "六个参考性状均无。" : string.Join("、", unavailable) + "。"));
    }

    private string MutationSummary(CropModel crop)
    {
        var parts = new List<string>();
        foreach (var trait in analysis.TargetTraits)
        {
            var facts = crop.Traits[trait.ReferenceId];
            foreach (var mutation in facts.FavorableMutations)
                parts.Add($"`{mutation.LocusId}` {mutation.From}→{mutation.To} ({mutation.TriggerId}, weight {Num(mutation.Chance)})");
        }
        return parts.Count == 0
            ? S("**Favorable natural mutation rules:** none for the six reference traits on this crop.", "**有利自然突变规则：** 本作物六个参考性状均无。")
            : S("**Favorable natural mutation rules:** " + string.Join("; ", parts) + "; the Stability gate still applies.", "**有利自然突变规则：**" + string.Join("；", parts) + "；仍受稳定性门槛约束。");
    }

    private string SourceSummary(CropModel crop)
    {
        if (crop.Sources.Count == 0)
            return S("**Official founder-source mappings:** none.", "**官方始祖来源映射：**无。");
        var parts = crop.Sources.Select(mapping =>
        {
            string id = mapping.SourceId ?? S("any", "任意");
            string note = mapping.SourceType == "stardew.wild"
                ? S("reserved (ordinary wild-forage runtime closed)", "预留（普通野外采集运行时关闭）")
                : "";
            return $"{mapping.SourceType}:{id} → `{mapping.Population[(mapping.Population.LastIndexOf('.') + 1)..]}`{(note.Length > 0 ? " [" + note + "]" : "")}";
        });
        return S("**Official founder-source mappings:** " + string.Join("; ", parts) + ".", "**官方始祖来源映射：**" + string.Join("；", parts) + "。");
    }

    private string NamedFounderSummary(CropModel crop)
    {
        var found = new List<string>();
        foreach (var pool in crop.FounderPools.Where(pool => !pool.IsDefault))
            foreach (var pair in pool.FavorableFrequencies)
                if (pair.Value > 0)
                    found.Add($"{pool.Name}:{crop.Traits[pair.Key].Spec.ReferenceId}={Percent(pair.Value)}");
        return found.Count == 0
            ? S("none with a positive frequency for a reference target locus.", "没有任何参考目标位点具有正频率。")
            : string.Join("; ", found) + ".";
    }

    private void RenderBreedingExamples()
    {
        H(3, S("6. Breeding planning examples", "6. 育种规划示例"));
        P(S(
            "The six examples use the same crop models, Core phenotypes and official thresholds as the matrices. They are planning sketches, not new rules or guarantees: in-game material eligibility, donor authorization, inventory capacity, fees, research visibility and transaction checks still apply. Prefer the in-game prediction and preview before committing materials or gold.",
            "以下六个示例使用与矩阵相同的作物模型、Core 表型与官方阈值。它们是规划草图，不是新规则或保证；游戏内材料资格、供体授权、背包容量、费用、科研可见性和事务检查仍然生效。提交材料或金币前请以游戏内预测/预览为准。"));
        foreach (string slug in new[] { "parsnip", "potato", "cauliflower", "strawberry", "tomato", "grape" })
        {
            var crop = analysis.Crops.Single(item => item.Slug == slug);
            RenderExample(crop);
        }
    }

    private void RenderExample(CropModel crop)
    {
        H(4, $"{Name(crop)} ({OtherName(crop)}) — `{crop.Slug}`");
        string native = SeasonList(crop.Vanilla);
        string templateTargets = string.Join(", ", analysis.TargetTraits
            .Where(trait => crop.Traits[trait.ReferenceId].TemplatePresent).Select(TargetTitle));
        P(S($"**Reference snapshot:** ploidy {crop.Species.InitialPloidy} (viable/fertile {crop.Development.MinViablePloidy}–{crop.Development.MaxFertilePloidy}); native seasons: {native}; vanilla maturity {crop.Vanilla.DaysInPhase.Sum()} d, regrowth {(crop.Vanilla.RegrowDays > 0 ? crop.Vanilla.RegrowDays + " d" : "none")}; template reference loci: {(templateTargets.Length == 0 ? "none" : templateTargets)}.",
            $"**参考快照：** 倍性 {crop.Species.InitialPloidy}（存活/可育 {crop.Development.MinViablePloidy}–{crop.Development.MaxFertilePloidy}）；原版季节：{native}；原版成熟 {crop.Vanilla.DaysInPhase.Sum()} 天，再生 {(crop.Vanilla.RegrowDays > 0 ? crop.Vanilla.RegrowDays + " 天" : "无")}；模板参考位点：{(templateTargets.Length == 0 ? "无" : templateTargets)}。"));
        H(5, S("Multi-season adaptation", "多季节适应"));
        bool anySeasonRoute = false;
        foreach (var target in analysis.TargetTraits.Where(trait =>
            trait.Kind is TargetTraitKind.ColdTolerance or TargetTraitKind.HeatTolerance))
        {
            var facts = crop.Traits[target.ReferenceId];
            if (!facts.SchemaRegistered)
            {
                Bullet($"{TargetTitle(target)}: " + S("unavailable — the locus is not registered in this Schema; Lv5/Lv8 cannot add it.", "不可用：当前 Schema 未登记该位点；Lv5/Lv8 不能引入。"));
                continue;
            }
            if (facts.SeasonTargets.Count == 0)
            {
                Bullet($"{TargetTitle(target)}: " + S("does not add a season from this crop's native set under the official matrix, even at full expression.", "按官方矩阵，即使完整表达也不会为本作物原版季节集合增加新季节。"));
                continue;
            }
            anySeasonRoute = true;
            string thresholds = string.Join("; ", facts.SeasonTargets
                .GroupBy(item => (item.GrowthThreshold, item.PlantThreshold))
                .OrderBy(group => group.Key.PlantThreshold)
                .Select(group =>
                {
                    string seasons = string.Join(", ", group.Select(item => SeasonName(item.TargetSeason)));
                    int? grow = MinimumCopies(facts, group.Key.GrowthThreshold);
                    int? plant = MinimumCopies(facts, group.Key.PlantThreshold);
                    return $"{seasons} (grow/survive ≥{Percent(group.Key.GrowthThreshold)}: {(grow is int g ? CopiesLabel(g) : "—")}; plant ≥{Percent(group.Key.PlantThreshold)}: {(plant is int p ? CopiesLabel(p) : "—")})";
                }));
            string route = facts.TemplatePresent
                ? S("Route: the template/founders can supply it; self/cross and select at least the needed copy count.", "路线：模板/始祖群可提供；自交/杂交并选育到所需副本数。")
                : S($"Route: engineering only; use an authorized donor ({DonorDisplay(crop, facts)}). Lv8 inserts into both fusion gametes; Lv5 replaces chromosome {crop.Schema.Loci.Single(item => item.Id == target.LocusId).Chromosome} on both sides.", $"路线：仅工程；使用已授权供体（{DonorDisplay(crop, facts)}）。Lv8 向两枚融合配子插入；Lv5 在两侧替换 {crop.Schema.Loci.Single(item => item.Id == target.LocusId).Chromosome} 号染色体。");
            Bullet($"{TargetTitle(target)}: {thresholds}; {route}");
        }
        if (!anySeasonRoute)
            Bullet(S("No multi-season extension is available from the native set through current Schema tolerance loci.", "按当前 Schema 的抗性位点，无法从原版季节集合扩展多季节。"));
        var reachableSeasons = OfficialDataLoader.NativeMaskFor(crop);
        foreach (var target in analysis.TargetTraits.Where(trait =>
            trait.Kind is TargetTraitKind.ColdTolerance or TargetTraitKind.HeatTolerance))
        {
            var facts = crop.Traits[target.ReferenceId];
            if (facts.Lv5 == EngineeringAvailability.Unavailable) continue;
            foreach (var season in facts.SeasonTargets) reachableSeasons |= season.TargetSeason;
        }
        var missingSeasons = OrderedSeasons.Where(season => (reachableSeasons & season) == 0).ToList();
        Bullet(missingSeasons.Count == 0
            ? S("**Four-season outlook:** all four seasons have a native or registered/locus-based route, subject to meeting copy thresholds (planting thresholds still need the stated copies).", "**四季展望：** 四个季节均有原版或已登记位点路径，前提是满足副本阈值（播种阈值仍需达到指定副本数）。")
            : S("**Four-season outlook:** " + string.Join(", ", missingSeasons.Select(SeasonName)) +
                (missingSeasons.Count == 1 ? " remains" : " remain") +
                " unavailable under the current Schema; no Lv5/Lv8 path can add the missing tolerance locus.",
                "**四季展望：** " + string.Join("、", missingSeasons.Select(SeasonName)) + " 在当前 Schema 下仍不可用；没有 Lv5/Lv8 路径可添加缺失的抗性位点。"));

        H(5, S("Continuous harvest", "持续收获"));
        RenderExampleTrait(crop, TargetTraitKind.ContinuousHarvest, RegrowthExample);
        H(5, S("Bird resistance", "抗鸟害"));
        RenderExampleTrait(crop, TargetTraitKind.BirdResistance, null);

        H(5, S("Integrated route and limits", "综合路线与限制"));
        Bullet(TraditionalSummary(crop));
        Bullet(EngineeringSummary(crop));
        Bullet(SchemaLimitSummary(crop));
        Bullet(S("**Order of work:** fix traits already available from founders first; then introduce missing loci one at a time or in compatible groups, checking the locus set on both fusion gametes. Prefer Lv8 for absent loci when preservation of other loci on the chromosome matters. After fusion, verify viability and complete structure, then self/cross and select for the required copy count; natural mutation alone cannot create an absent locus or Ch/Br alleles. Exact fees, availability and visibility come from the in-game preview.", "**操作顺序：** 先固定始祖群已有的性状；再逐个或按兼容组合引入缺失位点，并检查两枚融合配子的位点集合。若需保留同染色体其他位点，缺失位点优先使用 Lv8；融合后确认存活与完整结构，再自交/杂交并选育到所需副本数。自然突变不能创建缺失位点或 Ch/Br 等位基因。具体费用、可用性与可见性以游戏内预览为准。"));
    }

    private string DonorDisplay(CropModel crop, TraitFacts facts)
    {
        if (facts.DonorSpeciesId == null) return S("no compatible", "无兼容");
        var donor = analysis.Crops.FirstOrDefault(item => item.Species.Id == facts.DonorSpeciesId);
        return donor == null ? facts.DonorSpeciesId : Name(donor);
    }

    private string? RegrowthExample(CropModel crop, TraitFacts facts)
    {
        if (crop.Vanilla.RegrowDays > 0)
            return S($"Cycle: when all copies are Ch, native repeat uses base {crop.Vanilla.RegrowDays} d and R shortens it by max(1, round(days / speed, AwayFromZero)); without full expression it is single-harvest.",
                $"周期：全部副本为 Ch 时，原版重复收获采用基础 {crop.Vanilla.RegrowDays} 天，R 按 max(1, round(天数 / 速度, AwayFromZero)) 缩短；未完整表达时按一次性收获处理。");
        int mature = crop.Vanilla.DaysInPhase.Sum();
        double speed = crop.Traits["RegrowthRate"].CeilingValue;
        return S($"Cycle: originally single-harvest; when all copies Ch are expressed, the new period is {mature} d without R and {ContinuousPeriod(mature, speed)?.ToString(CultureInfo.InvariantCulture) ?? "—"} d with max R ×{Num(speed)} (lower bound {LowerBound(mature)?.ToString(CultureInfo.InvariantCulture) ?? "—"} d).",
            $"周期：原本一次性收获；全部副本 Ch 完整表达后，无 R 时新周期为 {mature} 天；最大 R ×{Num(speed)} 时为 {ContinuousPeriod(mature, speed)?.ToString(CultureInfo.InvariantCulture) ?? "—"} 天（下限 {LowerBound(mature)?.ToString(CultureInfo.InvariantCulture) ?? "—"} 天）。");
    }

    private void RenderExampleTrait(CropModel crop, TargetTraitKind kind, Func<CropModel, TraitFacts, string?>? extra)
    {
        var trait = analysis.TargetTraits.Single(item => item.Kind == kind);
        var facts = crop.Traits[trait.ReferenceId];
        if (!facts.SchemaRegistered)
        {
            Bullet($"{TargetTitle(trait)}: " + S("unavailable — the locus is not registered in this Schema; no Lv5/Lv8 or ordinary breeding path can introduce it.", "不可用：当前 Schema 未登记该位点；Lv5/Lv8 或普通育种均不能引入。"));
            return;
        }
        string copyRequirement = kind switch
        {
            TargetTraitKind.ContinuousHarvest => S($"all {CopiesLabel(facts.Dose!.Length - 1)} must be Ch; any ch/missing copy suppresses.", $"全部 {facts.Dose!.Length - 1} 个真实副本必须为 Ch；任一 ch/缺失副本都会抑制。"),
            TargetTraitKind.BirdResistance => S($"copies: 1 = {Percent(facts.Dose![1])}, 2+ = {Percent(facts.Dose[2])}; use both copies (≥2) for 100%, not just one.", $"副本数：1 = {Percent(facts.Dose![1])}，2+ = {Percent(facts.Dose[2])}；要达到 100% 需 2 个及以上，而非只保留 1 个。"),
            _ => ""
        };
        string route;
        if (facts.TemplatePresent)
            route = S("Route: the template carries it and the default founder pool includes the favorable allele. Select carriers from the default/named pools and self/cross to the required copies; do not expect mutation to create extra copies at an absent locus.",
                "路线：模板已携带，默认始祖群包含有利等位基因。从默认/命名群体选择携带者并自交/杂交到所需副本数；不要指望突变在缺失位点处创建额外副本。");
        else
            route = S($"Route: not in the template or founder pools; engineering only. Use Lv8 single-gene insertion into both fusion gametes with an authorized donor ({DonorDisplay(crop, facts)}), or Lv5 chromosome replacement on both sides (chromosome {crop.Schema.Loci.Single(item => item.Id == trait.LocusId).Chromosome}).",
                $"路线：模板与始祖群均没有，仅工程可得。使用 Lv8，把供体位点插入两枚融合配子（需已授权供体：{DonorDisplay(crop, facts)}）；或 Lv5 在两侧替换 {crop.Schema.Loci.Single(item => item.Id == trait.LocusId).Chromosome} 号染色体。");
        string extraText = extra?.Invoke(crop, facts) ?? "";
        Bullet($"{TargetTitle(trait)}: {copyRequirement} {extraText} {route}".Trim());
    }

    private void RenderMaintenance()
    {
        H(3, S("7. Generation, dependencies and consistency checks", "7. 生成、依赖与一致性检查"));
        P(S(
            "The generator is an independent .NET console tool under `tools/CropDocs` (targeting the same `net6.0` runtime as Core). It references only the Core project for catalog loading, schema validation and phenotype evaluation; it does not reference the game, SMAPI, Host, Base or third-party assemblies and introduces no runtime mod dependency. It is intentionally outside the solution so normal mod builds and package contents do not change.",
            "生成器是位于 `tools/CropDocs` 的独立 .NET 控制台工具（与 Core 同为 `net6.0` 目标框架），仅引用 Core 项目加载目录、校验 Schema 并计算表型；不引用游戏、SMAPI、Host、Base 或第三方程序集，也不新增运行时模组依赖。它刻意不加入解决方案，因此不改变正常模组构建与包内容。"));
        P(S("**Commands (run from the repository root):**", "**命令（从仓库根目录运行）：**"));
        md.AppendLine("```powershell");
        md.AppendLine("dotnet build tools/CropDocs/CropDocs.csproj -c Release");
        md.AppendLine("dotnet run --project tools/CropDocs -c Release --");
        md.AppendLine("dotnet run --project tools/CropDocs -c Release -- --check");
        md.AppendLine("```");
        md.AppendLine();
        P(S(
            "Without `--check`, the tool writes `Docs/Other/Player/CROPS.md` atomically. With `--check`, it generates in memory and compares bytes; it exits 0 only on an exact match and exits 1 on a difference or missing file, without writing. `--output <path>` can target another path (relative to the repository root). Errors are explicit for missing files, invalid JSON, schema/definition mismatches, missing localization/placeholder definitions, unparseable policy, missing vanilla entries or invalid representative genotypes.",
            "不带 `--check` 时，工具原子写入 `Docs/Other/Player/CROPS.md`；带 `--check` 时在内存生成并逐字节比较，仅完全一致时退出 0，存在差异或文件缺失时退出 1 且不写入。可用 `--output <路径>` 指向其他路径（相对仓库根目录）。缺失文件、非法 JSON、Schema/定义不匹配、缺失本地化/占位定义、策略无法解析、缺少原版条目或代表基因型非法时，均给出明确错误。"));
        P(S("**Inputs and computation path:**", "**输入与计算路径：**"));
        Bullet("`StardewGenetics.Base/assets/genetics.json` — formal Schemas, species/templates, founder populations, bindings, effects, traits, dosage, mutations, interactions and development rules.");
        Bullet("`StardewGenetics.Base/assets/founder_sources.json` — official source-to-founder-population mappings; wild mappings are marked reserved.");
        Bullet("`StardewGenetics.Base/Gameplay/CropResistanceRules.cs` — official season-extension matrix and drought thresholds, parsed directly from `CropResistanceRules.OfficialPolicy`; no second balance definition is kept by this tool.");
        Bullet("`StardewGenetics.Base/i18n/default.json` and `zh.json` — crop, locus and effect display names in both languages.");
        Bullet("`tools/CropDocs/data/vanilla_crops.json` — compact, deterministic snapshot of the vanilla crops' seasons, `DaysInPhase`, `RegrowDays` and harvest method, decoded from the installed Stardew Valley `" + analysis.Vanilla.GameVersion + "` `" + analysis.Vanilla.Source + "` (XNB SHA-256 `" + analysis.Vanilla.SourceSha256 + "`). It carries no genetic rules or names.");
        Bullet("Core `IGeneticsQuery.EvaluatePhenotype` — used for every dose/ceiling table; representative genotypes are built from the official template by setting the target locus copies, then validated before evaluation.");
        md.AppendLine();
        P(S(
            "The same analysis model renders the English section first and the Chinese section second; both have the same table rows, crop order and numeric values. No timestamps, hostnames, absolute paths or random values are included, so repeated runs produce identical bytes. To refresh after a formal genetic asset/policy/localization/game-data change, run generation, then `--check`; review the diff and the automated/real-game status separately.",
            "同一分析模型先渲染英文、后渲染中文；两种语言具有相同的表格行、作物顺序与数值。输出不含时间戳、主机名、绝对路径或随机值，因此重复运行产生相同字节。正式遗传资产/策略/本地化/游戏数据变化后，请重新生成并运行 `--check`；差异审查与自动化/实机状态应分别记录。"));
    }
}
