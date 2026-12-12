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
        ["Nutrition"] = "体力恢复", ["Healing"] = "生命恢复"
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
        return $"基因型（{ploidy} 倍） " + string.Join(" ", ordered.Select(g =>
            (Names.ContainsKey(g.Id) ? "" : g.Id + "=") + Copies(g.Copies)));
    }

    private static string Quality(int rank) => rank switch
    {
        1 => "至少银星", 2 => "至少金星", 3 => "至少铱星", _ => "无保底"
    };

    private static string Bonus(double yield)
    {
        decimal expected = (decimal)yield;
        int whole = (int)expected;
        decimal chance = expected - whole;
        return chance == 0 ? $"{whole} 件" : $"{whole} 件，另有 {chance:0.##%} 多 1 件";
    }

    /// <summary>显示当前物品的基因组效果，不包含肥料或职业加成。</summary>
    public string Describe(GenomeData genome, bool regrows)
    {
        var lines = new List<string>();
        if (settings.ShowGenotype)
            lines.Add(GenotypeLine(genome.Ploidy, genome.Genes.Select(p => (p.Key, p.Value.Alleles))));
        if (settings.ShowPhenotype)
        {
            if (!genetics.CanSeedGerminate(genome))
                lines.Add("异常种子，无法萌发");
            else
            {
                var traits = genetics.GetCropTraits(genome);
                if (genome.Genes.ContainsKey("GrowthRate")) lines.Add($"首次生长缩短 {traits.Growth:0.##%}");
                if (regrows && genome.Genes.ContainsKey("RegrowthRate")) lines.Add($"再生缩短 {traits.Regrowth:0.##%}");
                if (genome.Genes.ContainsKey("Yield")) lines.Add("额外产量 " + Bonus(traits.ExtraYield));
                if (traits.QualityRank > 0) lines.Add("收获品质 " + Quality(traits.QualityRank));
                if (traits.Value > 0) lines.Add($"原产物售价 +{traits.Value:0.##%}");
                if (traits.Nutrition > 0) lines.Add($"食用体力恢复 +{traits.Nutrition:0.##%}");
                if (traits.Healing > 0) lines.Add($"食用生命恢复 +{traits.Healing:0.##%}");
                lines.Add($"遗传稳定性 {1 - genetics.GetMaturityMutationChance(genome):0.##%}");
            }
        }
        return string.Join("\n", lines);
    }

    /// <summary>配子没有成株性状，仅展示携带的副本。</summary>
    public string Describe(GameteData gamete) => !settings.ShowGenotype ? "" :
        gamete.Ploidy == 0 ? "零倍配子，无基因副本" :
        GenotypeLine(gamete.Ploidy, gamete.Genes.Select(p => (p.Key, p.Value)));

    internal sealed record Chapter(string Title, (string Copies, string Effect)[] Rows, string Legend = "");

    /// <summary>按当前配置生成二倍体对照页，示例只在独立的模板副本中计算。</summary>
    public IEnumerable<string> Guide(GeneticsConfig config) => BuildGuide(config)
        .GroupBy(page => page.Title).Select(tab =>
            string.Join("\n", tab.SelectMany(page => page.Rows).Select(r => $"{r.Copies}    {r.Effect}")
                .Prepend(tab.First().Legend).Prepend(tab.Key)));

    internal IEnumerable<Chapter> BuildGuide(GeneticsConfig config)
    {
        string? source = config.Crops.FirstOrDefault(p => p.Value.Ploidy == 2).Key;
        if (source == null && config.Global.Ploidy != 2)
        {
            yield return new Chapter("当前模板没有二倍体，无法生成二倍体示例。", Array.Empty<(string, string)>());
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
            for (int i = 0; i < locus.Alleles.Count; i++)
            for (int j = i; j < locus.Alleles.Count; j++)
            {
                var gene = new Genotype { LocusId = id, Alleles = new() { locus.Alleles[i], locus.Alleles[j] } };
                example.SetGene(gene);
                var traits = genetics.GetCropTraits(example);
                string effect = id switch
                {
                    "GrowthRate" => $"缩短 {traits.Growth:0.##%}",
                    "RegrowthRate" => $"缩短 {traits.Regrowth:0.##%}（可再生作物）",
                    "Yield" => Bonus(traits.ExtraYield),
                    "Quality" => Quality(traits.QualityRank),
                    "Value" => $"原产物售价 +{traits.Value:0.##%}",
                    "Nutrition" => $"食用体力恢复 +{traits.Nutrition:0.##%}",
                    "Healing" => $"食用生命恢复 +{traits.Healing:0.##%}",
                    _ => $"{1 - genetics.GetMaturityMutationChance(example):0.##%}"
                };
                rows.Add((Copies(gene.Alleles), effect));
            }
            string legend = string.Join("      ", locus.Alleles.Select(a => $"{a.Id} · {a.Name}"));
            foreach (var group in rows.Chunk(3))
                yield return new Chapter($"{title}（{id}）", group, legend);
        }
    }
}
