namespace StardewGenetics.Core.Data;

/// <summary>互作条件按固定地址和实际副本匹配。先乘后加，最终受目标性状上限约束。</summary>
public sealed record InteractionRule
{
    public string First { get; init; } = "";
    public string FirstAllele { get; init; } = "";
    public string Second { get; init; } = "";
    public string SecondAllele { get; init; } = "";
    public string Scope { get; init; } = "SameLocus";
    public string Target { get; init; } = "";
    public double Factor { get; init; } = 1;
    public double Add { get; init; }
    public bool Lethal { get; init; }

    internal bool Matches(GenomeData genome, IReadOnlyDictionary<string,LocusAddress> layout)
    {
        if (!genome.Genes.TryGetValue(First,out var a) || !genome.Genes.TryGetValue(Second,out var b))
            return false;
        if (Scope == "SameLocus")
            return a.Alleles.Any(x => x.Id == FirstAllele) && b.Alleles.Any(x => x.Id == SecondAllele)
                && (FirstAllele != SecondAllele || a.Alleles.Count(x => x.Id == FirstAllele) >= 2);
        if (!layout.TryGetValue(First,out var left) || !layout.TryGetValue(Second,out var right)) return false;
        if ((Scope == "DifferentChromosomes") != (left.Chromosome != right.Chromosome)) return false;
        return Scope == "SameCopy"
            ? a.Alleles.Zip(b.Alleles).Any(p => p.First.Id == FirstAllele && p.Second.Id == SecondAllele)
            : a.Alleles.Any(x => x.Id == FirstAllele) && b.Alleles.Any(x => x.Id == SecondAllele);
    }
}
