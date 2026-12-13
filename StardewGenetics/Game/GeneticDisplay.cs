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
            (Names.ContainsKey(g.Id) && g.Id is not ("FlowerColor" or "Cold" or "Heat" or "Drought") ? "" : g.Id + "=") + Copies(g.Copies)));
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
                reasons.Add(L.T("ui.ploidy-x-outside-x", genome.Ploidy, Math.Max(2, p - 1), p + 1));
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

    /// <summary>显示当前物品的基因组效果，不包含肥料或职业加成。</summary>
    public string Describe(GenomeData genome, bool regrows, int level = 10)
    {
        var lines = new List<string>();
        bool ploidy = level >= settings.Required("Ploidy");
        if (settings.ShowGenotype && level >= settings.Required("Genotype"))
            lines.Add(GenotypeLine(ploidy ? genome.Ploidy : -1, genome.Genes.Select(p => (p.Key, p.Value.Alleles))));
        else if (settings.ShowGenotype && level >= settings.Required("Partial") && genome.Genes.Count > 0)
        {
            var first = genome.Genes.OrderBy(p => p.Key, StringComparer.Ordinal).First();
            lines.Add(L.T("ui.partial-test", L.Label(Names.GetValueOrDefault(first.Key, first.Key)), Copies(first.Value.Alleles)));
        }
        if (ploidy && settings.ShowGenotype && level >= settings.Required("Genotype"))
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
        if (settings.ShowPhenotype)
        {
            if (!genetics.CanSeedGerminate(genome))
                lines.Add(L.T("ui.nonviable-seed") + (ploidy ? "\n" + SeedFailure(genome) : L.T("ui.diagnosis-at-research-level", settings.Required("Ploidy"))));
            else
            {
                var traits = genetics.GetCropTraits(genome);
                if (genetics.IsAsexual(genome.SourceId)) lines.Add(L.T("ui.gen-asexual"));
                if (genome.Genes.Keys.Any(id => id is "Cold" or "Heat" or "Drought")) lines.Add(Resistance(genome));
                if (GeneticsService.BlueFraction(genome) is double blue) lines.Add(Blend(blue));
                foreach (var rule in genetics.InteractionsOf(genome)) lines.Add(L.T("ui.chromosome-rule",rule));
                if (genetics.HasGrowthSynergy(genome)) lines.Add(L.T("ui.gen-synergy"));
                if (genome.Genes.ContainsKey("GrowthRate")) lines.Add(L.T("ui.growth-time", traits.Growth));
                if (regrows && genome.Genes.ContainsKey("RegrowthRate")) lines.Add(L.T("ui.regrowth-time", traits.Regrowth));
                if (genome.Genes.ContainsKey("Yield")) lines.Add(L.T("ui.extra-yield-2") + Bonus(traits.ExtraYield));
                if (traits.QualityRank > 0) lines.Add(L.T("ui.harvest-quality") + Quality(traits.QualityRank));
                if (traits.Value > 0) lines.Add(L.T("ui.base-price", traits.Value));
                if (traits.Nutrition > 0) lines.Add(L.T("ui.energy-2", traits.Nutrition));
                if (traits.Healing > 0) lines.Add(L.T("ui.health-2", traits.Healing));
                lines.Add(L.T("ui.genetic-stability-2", 1 - genetics.GetMaturityMutationChance(genome)));
            }
        }
        return string.Join("\n", lines);
    }

    /// <summary>随机正常单倍配子结合条件下，首个发生分离的位点的理论比例。</summary>
    public static string? Forecast(GenomeData a, GenomeData b)
    {
        if (a.SourceId != b.SourceId || a.SchemaId != b.SchemaId || a.Ploidy != 2 || b.Ploidy != 2) return null;
        foreach (var (id, gene) in a.Genes)
        {
            if (!b.Genes.TryGetValue(id, out var other) || gene.Alleles.Count != 2 || other.Alleles.Count != 2) continue;
            var groups = (from x in gene.Alleles from y in other.Alleles
                          select string.CompareOrdinal(x.Id, y.Id) <= 0 ? (x.Id, y.Id) : (y.Id, x.Id))
                          .GroupBy(pair => pair).ToArray();
            if (groups.Length < 2) continue;
            string ratios = string.Join("  ", groups.Select(g => $"{g.Key.Item1}/{g.Key.Item2} {g.Count()*25}%"));
            return L.T("ui.normal-segregation-before-fertility-and-germination", L.Label(Names.GetValueOrDefault(id,id)), ratios);
        }
        return null;
    }

    /// <summary>配子没有成株性状，仅展示携带的副本。</summary>
    public string Describe(GameteData gamete, int level = 10) => !settings.ShowGenotype || level < settings.Required("Extract") || level < settings.Required("Genotype") ? "" :
        level < settings.Required("Ploidy") ? GenotypeLine(-1, gamete.Genes.Select(p => (p.Key, p.Value))) :
        gamete.Ploidy == 0 ? L.T("ui.zero-ploidy-no-copies") :
        GenotypeLine(gamete.Ploidy, gamete.Genes.Select(p => (p.Key, p.Value))) +
        "\n" + string.Join("  ", gamete.Genes.OrderBy(p => genetics.Address(gamete.SourceId,p.Key).Chromosome)
            .ThenBy(p => genetics.Address(gamete.SourceId,p.Key).Position).Select(p =>
            {
                var address = genetics.Address(gamete.SourceId,p.Key);
                return $"Chr{address.Chromosome}:{address.Position} {string.Join("/", p.Value.Select(x => x.Id))}";
            }));

    internal sealed record Chapter(string Title, (string Copies, string Effect)[] Rows, string Legend = "");

    /// <summary>按当前配置生成二倍体对照页，示例只在独立的模板副本中计算。</summary>
    public IEnumerable<string> Guide(GeneticsConfig config) => BuildGuide(config)
        .GroupBy(page => page.Title).Select(tab =>
            string.Join("\n", tab.SelectMany(page => page.Rows).Select(r => $"{r.Copies}    {r.Effect}")
                .Prepend(tab.First().Legend).Prepend(tab.Key)));

    internal IEnumerable<Chapter> BuildGuide(GeneticsConfig config, Func<string, string[], bool>? known = null)
    {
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
            foreach (var group in rows.Chunk(3))
                yield return new Chapter($"{L.Label(title)}（{id}）", group, legend);
        }
    }
}
