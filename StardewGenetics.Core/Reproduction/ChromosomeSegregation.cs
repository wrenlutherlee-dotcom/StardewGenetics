using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using System.Collections.ObjectModel;

namespace StardewGenetics.Core.Reproduction;

public enum SegregationMode { SingleGamete, Complete, Partial }
public enum OddSplit { Random, LowerFirst, UpperFirst }
public sealed record SegregationOptions(SegregationMode Mode,OddSplit Odd=OddSplit.Random,
    double NondisjunctionChance=0,double LossChance=0,double RecombinationPer100=0);
public sealed record SegregationOutcome(IReadOnlyList<GeneticRecord> Products,GeneticRecord? Residual,
    IReadOnlyList<int> NondisjunctionChromosomes);

/// <summary>按同源染色体副本分配；不独立打乱位点。残留材料显式返回。</summary>
public sealed class ChromosomeSegregation
{
    private readonly DefinitionRegistry definitions;
    private readonly MaterialValidation validation;
    private readonly GeneInteractions? interactions;
    public ChromosomeSegregation(DefinitionRegistry definitions,GeneInteractions? interactions=null)
    { this.definitions=definitions; validation=new(definitions); this.interactions=interactions; }

    public SegregationOutcome Split(GeneticRecord parent,SegregationOptions options,Random random)
    {
        if(validation.Validate(parent).Count!=0 || parent.Material.Kind!=GeneticMaterialKind.Individual ||
            options==null || !Enum.IsDefined(typeof(SegregationMode),options.Mode) ||
            !Enum.IsDefined(typeof(OddSplit),options.Odd) ||
            !double.IsFinite(options.NondisjunctionChance) || options.NondisjunctionChance is <0 or >1 ||
            !double.IsFinite(options.LossChance) || options.LossChance is <0 or >1 ||
            !double.IsFinite(options.RecombinationPer100) || options.RecombinationPer100<0 ||
            options.Mode!=SegregationMode.Partial && options.LossChance!=0 ||
            !definitions.TryGetSchema(parent.Material.Identity.Schema,out var schema))
            throw new ArgumentException("Invalid segregation input.");
        var m=parent.Material;
        // 缺失位置必须明确，不能猜测相位。
        if(schema!.Loci.Any(l=>!CopyPositions.TryGet(m,l.Id,l.Chromosome,out _)))
            throw new ArgumentException("Unknown copy positions.",nameof(parent));
        var positions=Enumerable.Range(0,3).Select(_=>new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal)).ToArray();
        var counts=Enumerable.Range(0,3).Select(_=>new Dictionary<int,int>()).ToArray();
        var genes=Enumerable.Range(0,3).Select(_=>new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal)).ToArray();
        var abnormal=new List<int>();
        var effect=interactions?.Evaluate(parent,"segregation","nondisjunction_chance",options.NondisjunctionChance);
        double chance=effect==null?options.NondisjunctionChance:effect.Blocked?0:Math.Clamp(effect.Value,0,1);
        var rateEffect=interactions?.Evaluate(parent,"segregation","recombination_rate",options.RecombinationPer100);
        double rate=rateEffect==null?options.RecombinationPer100:rateEffect.Blocked?0:Math.Max(0,rateEffect.Value);
        bool upper=options.Odd==OddSplit.UpperFirst || options.Odd==OddSplit.Random && random.Next(2)==1;
        foreach(var chromosome in schema!.Chromosomes.OrderBy(c=>c.Number))
        {
            int n=m.Chromosomes.GetValueOrDefault(chromosome.Number,m.Ploidy);
            var order=Enumerable.Range(0,n).ToArray();
            for(int i=n-1;i>0;i--) { int j=random.Next(i+1); (order[i],order[j])=(order[j],order[i]); }
            var loci=schema.Loci.Where(l=>l.Chromosome==chromosome.Number && m.Genes.ContainsKey(l.Id))
                .OrderBy(l=>l.Position).ThenBy(l=>l.Id,StringComparer.Ordinal).ToArray();
            var recombinant=new Dictionary<string,string?[]>(StringComparer.Ordinal);
            foreach(var locus in loci)
            {
                var slots=new string?[n];
                CopyPositions.TryGet(m,locus.Id,locus.Chromosome,out var indices);
                for(int i=0;i<indices.Count;i++) slots[indices[i]]=m.Genes[locus.Id][i];
                recombinant.Add(locus.Id,slots);
            }
            // 互惠交换：每对同源副本在相邻位点之间交换后续来源，保留每个位点的等位基因总量。
            if(rate>0)
            {
                for(int pair=0;pair+1<n;pair+=2)
                {
                    int a=order[pair],b=order[pair+1];
                    bool swapped=false;
                    for(int l=0;l<loci.Length;l++)
                    {
                        if(l>0)
                        {
                            double distance=(long)loci[l].Position-loci[l-1].Position;
                            if(distance>0 && random.NextDouble()<Math.Min(.5,distance/100d*rate))
                                swapped=!swapped;
                        }
                        if(swapped)
                        {
                            var copies=recombinant[loci[l].Id];
                            (copies[a],copies[b])=(copies[b],copies[a]);
                        }
                    }
                }
            }
            int first=n/2+(upper?n%2:0);
            if(n>=2 && chance>0 && random.NextDouble()<chance)
            {
                first=random.Next(2)==0?0:n;
                abnormal.Add(chromosome.Number);
            }
            var groups=new[]{new List<int>(),new List<int>(),new List<int>()};
            for(int i=0;i<n;i++)
            {
                int group=i<first?0:1;
                if(options.Mode==SegregationMode.Partial && options.LossChance>0 && random.NextDouble()<options.LossChance)
                    group=2;
                groups[group].Add(order[i]);
            }
            for(int g=0;g<3;g++)
            {
                counts[g][chromosome.Number]=groups[g].Count;
                foreach(var locus in schema.Loci.Where(l=>l.Chromosome==chromosome.Number))
                    if(recombinant.TryGetValue(locus.Id,out var copies) && groups[g].Count>0)
                    {
                        var selected=groups[g].Select(i=>copies[i]).ToArray();
                        var present=Enumerable.Range(0,selected.Length).Where(i=>selected[i]!=null).ToArray();
                        if(present.Length==0) continue;
                        genes[g][locus.Id]=Array.AsReadOnly(present.Select(i=>selected[i]!).ToArray());
                        if(present.Length!=selected.Length)
                            positions[g][locus.Id]=Array.AsReadOnly(present);
                    }
            }
        }
        GeneticRecord Product(int g)
        {
            bool empty=genes[g].Count==0;
            var productCounts=empty?new Dictionary<int,int>():counts[g];
            var record=new GeneticRecord(parent.DataVersion,new GeneticMaterial(m.Identity,GeneticMaterialKind.Gamete,
                empty?0:counts[g].Values.DefaultIfEmpty(0).Max(),new ReadOnlyDictionary<int,int>(productCounts),
                new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes[g])) {
                CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(empty?
                    new Dictionary<string,IReadOnlyList<int>>():positions[g])
            },parent.Lineage);
            if(validation.Validate(record).Count!=0) throw new InvalidOperationException("Invalid segregation product.");
            return record;
        }
        var products=options.Mode==SegregationMode.SingleGamete?new[]{Product(0)}:new[]{Product(0),Product(1)};
        return new(Array.AsReadOnly(products),options.Mode==SegregationMode.Partial && counts[2].Values.Any(n=>n>0)?Product(2):null,
            abnormal.AsReadOnly());
    }
}
