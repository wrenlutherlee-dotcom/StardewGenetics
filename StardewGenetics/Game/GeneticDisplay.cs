using StardewGenetics.Core;
using StardewGenetics.Core.Data;

namespace StardewGenetics.Game;

/// <summary>为物品提示和遗传图鉴生成只读文字，所有数值均来自遗传服务。</summary>
public sealed class GeneticDisplay
{
    private readonly GeneticsService genetics;
    private readonly ModConfig settings;
    private static readonly Dictionary<string, string> Names = new()
    {
        ["GrowthRate"] = "首次生长", ["RegrowthRate"] = "再生",
        ["Yield"] = "额外产量", ["Stability"] = "遗传稳定性",
        ["Quality"] = "品质保底", ["Value"] = "售价",
        ["Nutrition"] = "体力恢复", ["Healing"] = "生命恢复",
        ["Cold"] = "耐寒", ["Heat"] = "耐暑", ["Drought"] = "抗旱", ["FlowerColor"] = "花色"
    };

    /// <summary>使用本次启动的服务和显示开关。</summary>
    public GeneticDisplay(GeneticsService genetics, ModConfig settings)
    {
        this.genetics = genetics;
        this.settings = settings;
    }

    private static string Copies(IEnumerable<AlleleDefinition> alleles)
    {
        var ids = alleles.Select(a => a.Id).OrderBy(id => id, StringComparer.Ordinal).ToArray();
        return string.Join(ids.All(id => id.Length == 1) ? "" : "/", ids);
    }

    private static string GenotypeLine(int ploidy, IEnumerable<(string Id, List<AlleleDefinition> Copies)> genes)
    {
        var ordered = genes.OrderBy(g => g.Id switch
        {
            "GrowthRate" => 0, "Yield" => 1, "RegrowthRate" => 2, "Stability" => 3, _ => 4
        }).ThenBy(g => g.Id, StringComparer.Ordinal);
        return (ploidy < 0 ? L.T("ui.genotype") : L.T("ui.genotype-x", ploidy)) + string.Join(" ", ordered.Select(g =>
            (Names.ContainsKey(g.Id) ? "" : g.Id + "=") + Copies(g.Copies)));
    }

    // 资源库使用与详情相同的位点顺序，但单独按显示权限处理倍性。
    internal static string BankGenotype(IEnumerable<(string Id, List<AlleleDefinition> Copies)> genes)
    {
        string prefix = L.T("ui.genotype");
        return GenotypeLine(-1, genes)[prefix.Length..].Trim();
    }

    private static string Resistance(GenomeData genome)
    {
        var env = GeneticsService.EnvironmentOf(genome);
        return L.T("ui.gen-resists", env.Cold, env.Heat, env.Drought);
    }

    private static string Blend(double blue) => L.T("ui.gen-blend", 1 - blue, blue);

    private static string Quality(int rank) => rank switch
    {
        1 => L.T("ui.silver-or-better"), 2 => L.T("ui.gold-or-better"), 3 => L.T("ui.iridium"), _ => L.T("ui.no-minimum")
    };

    private static string Bonus(double yield)
    {
        decimal expected = (decimal)yield;
        int whole = (int)expected;
        decimal chance = expected - whole;
        return chance == 0 ? L.T("ui.items", whole) : L.T("ui.items-chance-of-one-more", whole, chance);
    }

    /// <summary>解释已保存的组合判定和当前萌发限制，不重新抽取。</summary>
    public string SeedFailure(GenomeData genome)
    {
        if (!genetics.ValidateSeedData(genome)) return L.T("ui.invalid-genetic-structure");
        if (string.IsNullOrWhiteSpace(genome.SourceId)) return L.T("ui.unknown-crop-source");
        var reasons = new List<string>();
        if (genome.Ploidy == 1) reasons.Add(L.T("ui.haploids-cannot-germinate"));
        else
        {
            if (genome.IsAbnormalSeed) reasons.Add(L.T("ui.random-pairing-failure-despite-a-normal"));
            if (genetics.OutsidePloidyWindow(genome))
            {
                int p = genetics.GetOriginalPloidy(genome.SourceId);
                reasons.Add(L.T("ui.ploidy-x-outside-x", genome.Ploidy, Math.Max(2, p - genome.BirthWindow), p + genome.BirthWindow));
            }
        }
        if (genetics.HasLethalInteraction(genome)) reasons.Add(L.T("ui.chromosome-lethal"));
        if (!genetics.ChromosomesViable(genome))
        {
            var diff = genetics.ChromosomeDifference(genome);
            reasons.Add(L.T("ui.chromosome-failure", diff.Missing, diff.Extra));
        }
        var missing = genetics.MissingRequiredLoci(genome).Select(id => L.Label(Names.GetValueOrDefault(id, id))).ToArray();
        if (missing.Length > 0) reasons.Add(L.T("ui.missing-required-loci") + string.Join("、", missing));
        return string.Join("。", reasons);
    }

    /// <summary>只读已存母株，不补建基因组或解析本轮授粉子代。</summary>
    public string DescribePlant(Persistence.GenomeBinding binding, string? data, string source, bool regrows, int level,
        string? cropName = null, string? family = null, Persistence.BreedingJournal? journal = null)
    {
        var lines = new List<string>();
        if (cropName != null) lines.Add(L.T("ui.crop-name",cropName));
        if (!settings.ShowGenotype && !settings.ShowPhenotype) return string.Join("\n",lines);
        bool valid = binding.TryDecode(data,out var plant) && plant.SourceId == source;
        if (valid && settings.Visible(GeneticInfo.Pedigree,level) &&
            family is not (null or "" or Persistence.FamilyStack.Mixed or Persistence.FamilyStack.Unknown) &&
            journal?.Entries.FirstOrDefault(e=>e.Family == family && binding.CanStack(e.Genome,data)) is { } entry)
            lines.Add(L.T("ui.registered-name",entry.Name));
        string text = valid ? Describe(plant,regrows,level) : "";
        lines.Add(L.T("ui.plant-title"));
        lines.Add(text.Length == 0 ? L.T("ui.info-unknown") : text);
        return string.Join("\n",lines);
    }

    /// <summary>显示当前物品的基因组效果，不包含肥料或职业加成。</summary>
    public string Describe(GenomeData genome, bool regrows, int level = 10)
    {
        var lines = new List<string>();
        bool ploidy = settings.Visible(GeneticInfo.Ploidy,level);
        bool genotype = settings.Visible(GeneticInfo.Genotype,level);
        if (genotype)
            lines.Add(GenotypeLine(ploidy ? genome.Ploidy : -1, genome.Genes.Select(p => (p.Key, p.Value.Alleles))));
        else if (settings.ShowGenotype && settings.Rules.Policy(GeneticInfo.Genotype) == "ResearchUnlocked" && level >= settings.Required("Partial") && genome.Genes.Count > 0)
        {
            var first = genome.Genes.OrderBy(p => p.Key, StringComparer.Ordinal).First();
            lines.Add(L.T("ui.partial-test", L.Label(Names.GetValueOrDefault(first.Key, first.Key)), Copies(first.Value.Alleles)));
        }
        if (!genotype && ploidy && settings.ShowGenotype) lines.Add(L.T("ui.info-ploidy",genome.Ploidy));
        if (ploidy && genotype && settings.Visible(GeneticInfo.Chromosomes,level))
        {
            lines.Add(L.T("ui.chromosome-set", genetics.ChromosomeCount(genome.SourceId), genome.Ploidy,
                (long)genetics.ChromosomeCount(genome.SourceId) * genome.Ploidy
                    - genetics.ChromosomeDifference(genome).Missing + genetics.ChromosomeDifference(genome).Extra));
            foreach (var group in genome.Genes.GroupBy(p => genetics.Address(genome.SourceId,p.Key).Chromosome)
                .Where(g => g.Key > 0).OrderBy(g => g.Key))
            {
                var loci = group.OrderBy(p => genetics.Address(genome.SourceId,p.Key).Position).ToArray();
                lines.Add($"Chr{group.Key} · " + string.Join(" / ", Enumerable.Range(0,loci[0].Value.Alleles.Count)
                    .Select(i => string.Join("–",loci.Select(p => p.Value.Alleles[i].Id)))));
            }
        }
        if (settings.Visible(GeneticInfo.Phenotype,level))
        {
            if (!genetics.CanSeedGerminate(genome))
                lines.Add(L.T("ui.nonviable-seed") + (settings.CanDiagnose(level) ? "\n" + SeedFailure(genome) : ""));
            else
            {
                var traits = genetics.GetCropTraits(genome);
                if (genetics.IsAsexual(genome.SourceId)) lines.Add(L.T("ui.gen-asexual"));
                else lines.Add(L.T("ui.natural-" + settings.NaturalRule(genome.SourceId).Mode()));
                if (settings.Visible(GeneticInfo.MutationDetails,level) && genome.Genes.Keys.Any(id => id is "Cold" or "Heat" or "Drought")) lines.Add(Resistance(genome));
                if (GeneticsService.BlueFraction(genome) is double blue) lines.Add(Blend(blue));
                if (genotype && settings.Visible(GeneticInfo.MutationDetails,level))
                {
                    foreach (var rule in genetics.InteractionsOf(genome)) lines.Add(L.T("ui.chromosome-rule",rule));
                    if (genetics.HasGrowthSynergy(genome)) lines.Add(L.T("ui.gen-synergy"));
                }
                if (traits.Growth > 0 || (genotype || settings.Visible(GeneticInfo.MutationDetails,level)) && genome.Genes.ContainsKey("GrowthRate")) lines.Add(L.T("ui.growth-time", traits.Growth));
                if (regrows && (traits.Regrowth > 0 || (genotype || settings.Visible(GeneticInfo.MutationDetails,level)) && genome.Genes.ContainsKey("RegrowthRate"))) lines.Add(L.T("ui.regrowth-time", traits.Regrowth));
                if (traits.ExtraYield > 0 || (genotype || settings.Visible(GeneticInfo.MutationDetails,level)) && genome.Genes.ContainsKey("Yield")) lines.Add(L.T("ui.extra-yield-2") + Bonus(traits.ExtraYield));
                if (traits.QualityRank > 0) lines.Add(L.T("ui.harvest-quality") + Quality(traits.QualityRank));
                if (traits.Value > 0) lines.Add(L.T("ui.base-price", traits.Value));
                if (traits.Nutrition > 0) lines.Add(L.T("ui.energy-2", traits.Nutrition));
                if (traits.Healing > 0) lines.Add(L.T("ui.health-2", traits.Healing));
                if (settings.Visible(GeneticInfo.GeneticStability,level)) lines.Add(L.T("ui.genetic-stability-2", 1 - genetics.GetMaturityMutationChance(genome)));
            }
        }
        if (lines.Count == 0 && settings.ShowGenotype && !genotype) return L.T("ui.info-unknown");
        return string.Join("\n", lines);
    }

    internal bool CanPredict(int level) =>
        settings.Visible(GeneticInfo.OffspringPrediction,level) && settings.Visible(GeneticInfo.CompatibilityDetails,level) &&
        (settings.Visible(GeneticInfo.Phenotype,level) || CanShowCopies(level));

    internal bool ShowPhase(int level) => CanShowCopies(level) && settings.Visible(GeneticInfo.Chromosomes,level);

    private bool CanShowCopies(int level) => !settings.Rules.TraitForecast &&
        settings.Visible(GeneticInfo.Genotype,level) && settings.Visible(GeneticInfo.Ploidy,level);

    /// <summary>完整预测文本。工作台在后台计算后再按当前权限格式化。</summary>
    public string? Predict(GenomeData a, GenomeData b, int level) =>
        CanPredict(level) && genetics.CanBreed(a,b) ? string.Join("\n",ForecastLines(genetics.PredictOffspring(a,b,phased:ShowPhase(level)),level)) : null;

    internal IEnumerable<string> ForecastLines(OffspringForecast data,int level)
    {
        if (!CanPredict(level)) yield break;
        yield return L.T(data.Estimated ? "ui.pred-estimate" : "ui.pred-exact",data.Viable,data.Attempts);
        yield return L.T("ui.pred-condition");
        if (data.Viable == 0) yield break;
        string Rate(int n) => $"{n/(double)data.Viable:0.###%}";
        string Name(string id) => L.Label(Names.GetValueOrDefault(id,id));
        if (CanShowCopies(level))
        {
            foreach (var locus in data.Loci.GroupBy(p=>p.Key.Locus))
                foreach (var p in locus.OrderByDescending(p=>p.Value))
                    yield return $"{Name(locus.Key)}    {p.Key.Copies}    {Rate(p.Value)}";
            yield return L.T(data.Phased ? "ui.pred-phase" : "ui.pred-unphased");
            yield return L.T("ui.pred-combinations",Rate(data.Viable-data.Remaining),Rate(data.Remaining));
            yield return string.Join(" · ",data.Loci.Keys.Select(k=>k.Locus).Distinct().Select(Name));
            foreach (var p in data.Combinations.OrderByDescending(p=>p.Value))
                yield return $"{p.Key}    {Rate(p.Value)}";
        }
        if (!settings.Visible(GeneticInfo.Phenotype,level)) yield break;
        yield return L.T("ui.pred-traits");
        foreach (var group in data.Traits.GroupBy(p=>p.Key.Trait))
        {
            string id = group.Key;
            if (id == "Stability" && !settings.Visible(GeneticInfo.GeneticStability,level) ||
                id is "Cold" or "Heat" or "Drought" && !settings.Visible(GeneticInfo.MutationDetails,level)) continue;
            if (group.Count() > 1 && id is not ("FlowerColor" or "Stability"))
                yield return L.T("ui.pred-positive", Name(id), Rate(group.Where(p=>p.Key.Value>0).Sum(p=>p.Value)));
            foreach (var p in group.OrderByDescending(p=>p.Value))
            {
                double value = p.Key.Value;
                string effect = id switch
                {
                    "Yield" => Bonus(value), "Quality" => Quality((int)value),
                    "FlowerColor" => Blend(value), _ => $"{value:0.##%}"
                };
                yield return $"{Name(id)}    {effect}    →    {Rate(p.Value)}";
            }
        }
    }

    /// <summary>仅列出二倍体正常分离时各位点的边际比例，不推断位点独立性。</summary>
    public static string? Forecast(GenomeData a, GenomeData b)
    {
        if (a.SourceId != b.SourceId || a.SchemaId != b.SchemaId || a.Ploidy != 2 || b.Ploidy != 2) return null;
        var lines = new List<string>();
        foreach (var (id, gene) in a.Genes)
        {
            if (!b.Genes.TryGetValue(id, out var other) || gene.Alleles.Count != 2 || other.Alleles.Count != 2) continue;
            var groups = (from x in gene.Alleles from y in other.Alleles
                          select string.CompareOrdinal(x.Id, y.Id) <= 0 ? (x.Id, y.Id) : (y.Id, x.Id))
                          .GroupBy(pair => pair).ToArray();
            string ratios = string.Join("  ", groups.Select(g => $"{g.Key.Item1}/{g.Key.Item2} {g.Count()*25}%"));
            lines.Add(L.T("ui.normal-segregation-before-fertility-and-germination", L.Label(Names.GetValueOrDefault(id,id)), ratios));
        }
        return lines.Count == 0 ? null : string.Join("\n",lines);
    }

    /// <summary>配子没有成株性状，仅展示携带的副本。</summary>
    public string Describe(GameteData gamete, int level = 10)
    {
        if (!settings.ShowGenotype || settings.Rules.Policy(GeneticInfo.GameteComposition) == "ResearchUnlocked" && level < settings.Required("Extract")) return "";
        bool ploidy = settings.Visible(GeneticInfo.Ploidy,level);
        if (!settings.Visible(GeneticInfo.GameteComposition,level))
            return ploidy ? L.T("ui.info-ploidy",gamete.Ploidy) : L.T("ui.info-unknown");
        string summary = gamete.Ploidy == 0 && ploidy ? L.T("ui.zero-ploidy-no-copies")
            : GenotypeLine(ploidy ? gamete.Ploidy : -1, gamete.Genes.Select(p => (p.Key,p.Value)));
        if (!ploidy || !settings.Visible(GeneticInfo.Chromosomes,level) || string.IsNullOrEmpty(gamete.SourceId))
            return summary;
        var lines = new List<string>{summary};
        var groups = gamete.Genes.ToLookup(p=>genetics.Address(gamete.SourceId,p.Key).Chromosome);
        var numbers = Enumerable.Range(1,genetics.ChromosomeCount(gamete.SourceId))
            .Union(gamete.Chromosomes.Keys).Union(groups.Select(g=>g.Key)).OrderBy(n=>n);
        foreach (int number in numbers)
        {
            // 按存储顺序列出每个位点的真实列表。不把不均衡片段补齐或推断为同一条染色体。
            var loci = groups[number].OrderBy(p=>genetics.Address(gamete.SourceId,p.Key).Position);
            string detail = string.Join(" · ",loci.Select(p=>
            {
                var pos = genetics.Address(gamete.SourceId,p.Key);
                string label = L.Label(Names.GetValueOrDefault(p.Key,p.Key));
                return (number > 0 ? $"{pos.Position} " : "") + label + " [" +
                    string.Join("/",p.Value.Select(a=>a.Id)) + "]";
            }));
            if (number == 0) lines.Add(L.T("ui.chr-unmapped",detail));
            else lines.Add(L.T("ui.chr-line",number,genetics.Copies(gamete.SourceId,gamete.Ploidy,gamete.Chromosomes,number),
                detail.Length == 0 ? L.T("ui.chr-empty") : detail));
        }
        return string.Join("\n",lines);
    }

    /// <summary>重载内容与翻页共用边界，空列表不索引。</summary>
    public static int GuideIndex(int current,int count,int step = 0)
    {
        if (count <= 1) return 0;
        return (int)Math.Clamp((long)Math.Clamp(current,0,count-1)+step,0,count-1);
    }

    internal sealed record Chapter(string Title, (string Copies, string Effect)[] Rows, string Legend = "", bool Notes = false);

    /// <summary>按当前配置生成二倍体对照页，示例只在独立的模板副本中计算。</summary>
    public IEnumerable<string> Guide(GeneticsConfig config) => BuildGuide(config)
        .GroupBy(page => page.Title).Select(tab =>
            string.Join("\n", tab.SelectMany(page => page.Rows).Select(r => $"{r.Copies}    {r.Effect}")
                .Prepend(string.Join("\n",tab.Select(p=>p.Legend).Distinct())).Prepend(tab.Key)));

    internal IEnumerable<Chapter> BuildGuide(GeneticsConfig config, Func<string, string[], bool>? known = null,
        Func<string,string>? cropName = null)
    {
        if (!settings.Visible(GeneticInfo.Genotype,10) || !settings.Visible(GeneticInfo.Phenotype,10)) yield break;
        string? source = config.Crops.FirstOrDefault(p => p.Value.Ploidy == 2).Key;
        if (source == null && config.Global.Ploidy != 2)
        {
            yield return new Chapter(L.T("ui.no-diploid-templates-available"), Array.Empty<(string, string)>());
            yield break;
        }
        if (source == null)
        {
            source = "StardewGenetics.Guide";
            while (config.Crops.ContainsKey(source))
                source += "_";
        }
        var example = genetics.CreateInitialGenome(source);
        foreach (var (id, title) in Names)
        {
            if (!config.Loci.TryGetValue(id, out var locus))
                continue;
            var rows = new List<(string, string)>();
            var discovered = new HashSet<string>();
            for (int i = 0; i < locus.Alleles.Count; i++)
            for (int j = i; j < locus.Alleles.Count; j++)
            {
                var gene = new Genotype { LocusId = id, Alleles = new() { locus.Alleles[i], locus.Alleles[j] } };
                if (known != null && !known(id, gene.Alleles.Select(a => a.Id).ToArray())) continue;
                foreach (var copy in gene.Alleles) discovered.Add(copy.Id);
                example.SetGene(gene);
                var traits = genetics.GetCropTraits(example);
                string effect = id switch
                {
                    "Cold" => L.T("ui.gen-cold") + $" {GeneticsService.EnvironmentOf(example).Cold:0%}",
                    "Heat" => L.T("ui.gen-heat") + $" {GeneticsService.EnvironmentOf(example).Heat:0%}",
                    "Drought" => L.T("ui.gen-dry") + $" {GeneticsService.EnvironmentOf(example).Drought:0%}",
                    "FlowerColor" => Blend(GeneticsService.BlueFraction(example) ?? 0),
                    "GrowthRate" => L.T("ui.faster", traits.Growth),
                    "RegrowthRate" => L.T("ui.faster-regrowing-crops", traits.Regrowth),
                    "Yield" => Bonus(traits.ExtraYield),
                    "Quality" => Quality(traits.QualityRank),
                    "Value" => L.T("ui.base-price", traits.Value),
                    "Nutrition" => L.T("ui.energy-2", traits.Nutrition),
                    "Healing" => L.T("ui.health-2", traits.Healing),
                    _ => $"{1 - genetics.GetMaturityMutationChance(example):0.##%}"
                };
                rows.Add((Copies(gene.Alleles), effect));
            }
            string legend = string.Join("      ", locus.Alleles.Where(a => discovered.Contains(a.Id)).Select(a => $"{a.Id} · {L.Label(a.Name)}"));
            bool resistance = id is "Cold" or "Heat" or "Drought";
            string heading = L.Label(title);
            foreach (var group in rows.Chunk(3))
                yield return new Chapter(heading, group, legend);
            if (!resistance) continue;
            string dose = L.T("ui.guide-dose",id switch { "Cold"=>"C", "Heat"=>"T", _=>"D" });
            if (id == "Drought")
            {
                yield return new Chapter(heading, new[]
                {
                    (L.T("ui.guide-water"),L.T("ui.guide-dry")),
                    (L.T("ui.guide-reset"),L.T("ui.guide-reset-text")),
                    (L.T(config.RequireSameCopy ? "ui.guide-same-copy" : "ui.guide-any-copy"),L.T("ui.guide-bonus",1+config.DroughtGrowthBonus))
                }, dose,true);
            }
            else
            {
                yield return new Chapter(heading,new[]
                {
                    (L.T("ui.guide-check"),L.T("ui.guide-survive",config.SurvivalThreshold)),
                    (L.T("ui.guide-sow"),L.T("ui.guide-plant",config.PlantingThreshold)),
                    (L.T(id == "Cold" ? "ui.guide-winter" : "ui.guide-summer"),
                        L.T("ui.guide-season-example",.6,.6>config.SurvivalThreshold?"✓":"×",.6>config.PlantingThreshold?"✓":"×"))
                }, dose,true);
            }
        }
        yield return new Chapter(L.T("ui.guide-pollination"),new[]
        {
            (L.T("ui.guide-neighbor"),L.T("ui.guide-donor")),
            (L.T("ui.guide-field"),L.T("ui.guide-same")),
            (L.T("ui.guide-default"),L.T("ui.natural-" + settings.NaturalRule("").Mode()))
        },L.T("ui.guide-isolation"),true);
        // 默认方式相同的作物共用说明，只列出行为不同的作物。
        var overrides = config.Crops.Where(p=>!genetics.IsAsexual(p.Key) &&
            settings.NaturalRule(p.Key).Mode() != settings.NaturalRule("").Mode());
        foreach (var batch in overrides.Chunk(3))
            yield return new Chapter(L.T("ui.guide-pollination"),batch.Select(p=>
                (cropName?.Invoke(p.Key) ?? p.Value.Name,L.T("ui.natural-" + settings.NaturalRule(p.Key).Mode()))).ToArray(),L.T("ui.guide-isolation"),true);
    }
}
