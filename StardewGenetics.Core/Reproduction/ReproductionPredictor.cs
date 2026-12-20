using System.Collections.ObjectModel;
using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Operations;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Core.Reproduction;

/// <summary>
/// 纯繁殖预测实现：兼容性判断不消耗随机；精确分布仅枚举可低成本确定的配子组合，
/// 对重组、非整倍体、随机发育失败、突变触发等组合明确返回能力限制。
/// </summary>
internal sealed class ReproductionPredictor
{
    internal const int MaxCombinationsLimit=100_000;
    private readonly GeneticsCore core;
    private readonly MaterialCompatibilityCompletion compatibility;
    internal ReproductionPredictor(GeneticsCore core)
    {
        this.core=core;
        compatibility=new(core.Definitions);
    }

    private sealed class ThrowRandom:Random
    {
        public override int Next()=>throw new InvalidOperationException("Unexpected random draw.");
        public override int Next(int maxValue)=>throw new InvalidOperationException("Unexpected random draw.");
        public override int Next(int minValue,int maxValue)=>throw new InvalidOperationException("Unexpected random draw.");
        public override long NextInt64()=>throw new InvalidOperationException("Unexpected random draw.");
        public override long NextInt64(long maxValue)=>throw new InvalidOperationException("Unexpected random draw.");
        public override long NextInt64(long minValue,long maxValue)=>throw new InvalidOperationException("Unexpected random draw.");
        public override double NextDouble()=>throw new InvalidOperationException("Unexpected random draw.");
        public override void NextBytes(byte[] buffer)=>throw new InvalidOperationException("Unexpected random draw.");
        public override void NextBytes(Span<byte> buffer)=>throw new InvalidOperationException("Unexpected random draw.");
    }

    internal ReproductionCompatibility CheckCompatibility(string ruleId,ReproductionParent first,
        ReproductionParent? second)
    {
        ReproductionDefinition? rule=null;
        if(!string.IsNullOrWhiteSpace(ruleId))core.ReproductionRules.TryGet(ruleId,out rule);
        if(first==null||first.Record==null||second!=null&&second.Record==null)
        {
            var errors=Array.AsReadOnly(new[]{ReproductionError.InvalidParent});
            return new(ruleId??"",false,rule?.Mode,rule?.Transfer,rule?.Transfer==TransferMode.Pollination,
                rule?.Mode==ReproductionMode.Clonal,errors,ReproductionStatus.Rejected);
        }
        var eligibility=new ReproductionEligibility(core.ReproductionRules,core.Validation,
            record=>core.Development.Evaluate(record).Viable);
        var eligibilityErrors=eligibility.Check(ruleId??"",first,second);
        if(eligibilityErrors.Count>0)
            return new(ruleId??"",false,rule?.Mode,rule?.Transfer,rule?.Transfer==TransferMode.Pollination,
                rule?.Mode==ReproductionMode.Clonal,Array.AsReadOnly(eligibilityErrors.ToArray()),
                ReproductionStatus.Rejected);
        ReproductionStatus? blocking=null;
        if(rule!.Mode!=ReproductionMode.Clonal &&
            (!core.Development.Evaluate(first.Record).Fertile||
             second!=null&&!core.Development.Evaluate(second.Record).Fertile))
            blocking=ReproductionStatus.ParentInfertile;
        return new(ruleId!,blocking==null,rule.Mode,rule.Transfer,
            rule.Transfer==TransferMode.Pollination,rule.Mode==ReproductionMode.Clonal,
            Array.Empty<ReproductionError>(),blocking);
    }

    internal ReproductionPrediction Predict(string ruleId,ReproductionParent first,ReproductionParent? second,
        Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring,int maxCombinations)
    {
        if(maxCombinations<=0)throw new ArgumentOutOfRangeException(nameof(maxCombinations));
        if(string.IsNullOrWhiteSpace(ruleId))throw new ArgumentException("Rule ID required.",nameof(ruleId));
        if(first==null)throw new ArgumentNullException(nameof(first));
        if(second!=null&&second.Record==null)throw new ArgumentException("Invalid second parent.",nameof(second));
        int cap=Math.Min(maxCombinations,MaxCombinationsLimit);
        var compatibility=CheckCompatibility(ruleId,first,second);
        if(!compatibility.Compatible)
        {
            if(compatibility.Errors.Contains(ReproductionError.UnknownRule))
                return Unsupported("core.prediction.unknown_rule",cap);
            string limitation=compatibility.BlockingStatus==ReproductionStatus.ParentInfertile
                ?"core.prediction.parent_infertile":"core.prediction.incompatible_parents";
            return new(ReproductionPredictionCapability.Unsupported,limitation,
                Array.Empty<ReproductionPredictionOutcome>(),0,cap);
        }
        if(!core.ReproductionRules.TryGet(ruleId,out var rule)||rule==null)
            return Unsupported("core.prediction.unknown_rule",cap);
        return rule.Mode==ReproductionMode.Clonal
            ?PredictClonal(rule,first,cap)
            :PredictSexual(rule,first,second!,resolveOffspring,cap);
    }

    private static ReproductionPrediction Unsupported(string limitation,int cap,long total=0)=>
        new(ReproductionPredictionCapability.Unsupported,limitation,
            Array.Empty<ReproductionPredictionOutcome>(),total,cap);

    private ReproductionPrediction PredictClonal(ReproductionDefinition rule,ReproductionParent parent,int cap)
    {
        var species=parent.Record.Material.Identity.SpeciesId;
        if(core.ExportSpeciesKernels().Any(k=>k.SpeciesId==species))
            return Unsupported("core.prediction.custom_kernel",cap);
        if(!core.Definitions.TryGetSchema(parent.Record.Material.Identity.Schema,out var schema)||schema==null)
            return Unsupported("core.prediction.unknown_schema",cap);
        if(!compatibility.TryComplete(parent.Record,out var completedParent))
            return Unsupported("core.prediction.invalid_parent",cap);
        var limitation=DeterministicOffspringLimitation(rule.Id,species,schema);
        if(limitation!=null)return Unsupported(limitation,cap);
        IGeneticKernel? kernel;
        try{kernel=core.ResolveKernel(species,new Random(0));}
        catch(Exception){return Unsupported("core.prediction.kernel_unavailable",cap);}
        if(kernel==null)return Unsupported("core.prediction.kernel_unavailable",cap);
        GeneticRecord child;
        try{child=kernel.CloneGeneticContent(completedParent);}
        catch(ArgumentException){return Unsupported("core.prediction.invalid_parent",cap);}
        ReproductionOutcome outcome;
        try
        {
            outcome=core.CreateDeterministicOffspringDevelopment().Complete(child,rule.Id,
                new[]{parent.IndividualId},new ThrowRandom(),rule.ParentPloidy,
                completedParent.Material.Ploidy,completedParent.Material.Ploidy);
        }
        catch(InvalidOperationException){return Unsupported("core.prediction.unexpected_randomness",cap);}
        var entry=new ReproductionPredictionOutcome(1,outcome.Status,outcome.Offspring,outcome.Assessment,outcome.Fusion);
        return new(ReproductionPredictionCapability.Exact,null,
            Array.AsReadOnly(new[]{entry}),1,cap);
    }

    private ReproductionPrediction PredictSexual(ReproductionDefinition rule,ReproductionParent first,
        ReproductionParent? second,Func<GeneticRecord,GeneticRecord,string?>? resolveOffspring,int cap)
    {
        var donor=rule.Mode==ReproductionMode.SelfFertilization?first:second!;
        if(!core.Definitions.TryGetSchema(first.Record.Material.Identity.Schema,out var schema)||schema==null)
            return Unsupported("core.prediction.unknown_schema",cap);
        if(donor.Record.Material.Identity.Schema!=schema.Identity)
            return Unsupported("core.prediction.incompatible_schema",cap);
        if(!compatibility.TryComplete(first.Record,out var completedFirst) ||
            !compatibility.TryComplete(donor.Record,out var completedDonor))
            return Unsupported("core.prediction.invalid_parent",cap);
        bool self=rule.Mode==ReproductionMode.SelfFertilization;
        if(self) completedDonor=completedFirst;
        var normalizedFirst=new ReproductionParent(first.IndividualId,completedFirst);
        var normalizedDonor=new ReproductionParent(donor.IndividualId,completedDonor);
        var firstSpecies=completedFirst.Material.Identity.SpeciesId;
        var limitation=GameteEnumerationLimitation(normalizedFirst,firstSpecies,schema);
        if(limitation!=null)return Unsupported(limitation,cap);
        var donorSpecies=completedDonor.Material.Identity.SpeciesId;
        limitation=GameteEnumerationLimitation(normalizedDonor,donorSpecies,schema);
        if(limitation!=null)return Unsupported(limitation,cap);

        if(!CountGametes(completedFirst,schema,core.SegregationOptionsFor(firstSpecies),out long firstCount) ||
            !CountGametes(completedDonor,schema,core.SegregationOptionsFor(donorSpecies),out long donorCount))
            return new(ReproductionPredictionCapability.LimitExceeded,"core.prediction.combination_limit",
                Array.Empty<ReproductionPredictionOutcome>(),long.MaxValue,cap);
        long total=MultiplySaturated(firstCount,donorCount);
        if(total>cap||total==long.MaxValue)
            return new(ReproductionPredictionCapability.LimitExceeded,"core.prediction.combination_limit",
                Array.Empty<ReproductionPredictionOutcome>(),total,cap);

        var gametesA=new List<GeneticRecord>();
        if(!EnumerateGametes(completedFirst,schema,core.SegregationOptionsFor(firstSpecies),
                gametesA,cap))return new(ReproductionPredictionCapability.LimitExceeded,
                "core.prediction.combination_limit",Array.Empty<ReproductionPredictionOutcome>(),total,cap);
        var gametesB=self&&ReferenceEquals(donor,first)
            ?gametesA:new List<GeneticRecord>();
        if(!ReferenceEquals(gametesB,gametesA)&&
            !EnumerateGametes(completedDonor,schema,core.SegregationOptionsFor(donorSpecies),gametesB,cap))
            return new(ReproductionPredictionCapability.LimitExceeded,"core.prediction.combination_limit",
                Array.Empty<ReproductionPredictionOutcome>(),total,cap);

        var counts=new Dictionary<string,long>(StringComparer.Ordinal);
        var representatives=new Dictionary<string,ReproductionPredictionOutcome>(StringComparer.Ordinal);
        var checkedTargets=new Dictionary<string,string?>(StringComparer.Ordinal);
        foreach(var ga in gametesA)
            foreach(var gb in gametesB)
            {
                ReproductionOutcome outcome;
                if(ga.Material.Genes.Count==0||gb.Material.Genes.Count==0)
                    outcome=new(ReproductionStatus.NoGamete);
                else
                {
                    var fusion=core.Fusion.Combine(ga,gb,resolveOffspring,
                        (x,y)=>x==rule.SpeciesId&&rule.CompatibleSpecies.Contains(y,StringComparer.Ordinal),
                        rule.Fusion);
                    if(fusion.Status!=FusionStatus.Formed||fusion.Offspring==null)
                        outcome=new(ReproductionStatus.FusionFailed,Fusion:fusion.Status);
                    else
                    {
                        var targetSpecies=fusion.Offspring.Material.Identity.SpeciesId;
                        if(!checkedTargets.TryGetValue(targetSpecies,out var targetLimitation))
                        {
                            if(core.Definitions.TryGetSchema(fusion.Offspring.Material.Identity.Schema,out var targetSchema)&&
                                targetSchema!=null)
                                targetLimitation=DeterministicOffspringLimitation(rule.Id,targetSpecies,targetSchema);
                            else targetLimitation="core.prediction.unknown_schema";
                            checkedTargets.Add(targetSpecies,targetLimitation);
                        }
                        if(targetLimitation!=null)
                            return Unsupported(targetLimitation,cap,total);
                        var parents=second==null?new[]{first.IndividualId}:
                            new[]{first.IndividualId,second.IndividualId};
                        int secondPloidy=self
                            ?completedFirst.Material.Ploidy
                            :completedDonor.Material.Ploidy;
                        try
                        {
                            outcome=core.CreateDeterministicOffspringDevelopment().Complete(
                                fusion.Offspring,rule.Id,parents,new ThrowRandom(),rule.ParentPloidy,
                                completedFirst.Material.Ploidy,secondPloidy);
                        }
                        catch(InvalidOperationException){return Unsupported("core.prediction.unexpected_randomness",cap,total);}
                    }
                }
                string key=OutcomeKey(outcome,schema);
                counts[key]=counts.GetValueOrDefault(key)+1;
                if(!representatives.ContainsKey(key))
                    representatives.Add(key,new ReproductionPredictionOutcome(1,outcome.Status,
                        outcome.Offspring,outcome.Assessment,outcome.Fusion));
            }
        long observed=counts.Values.Sum();
        if(observed!=total)
            return new(ReproductionPredictionCapability.LimitExceeded,"core.prediction.combination_limit",
                Array.Empty<ReproductionPredictionOutcome>(),total,cap);
        var outcomes=counts.Select(pair=>representatives[pair.Key] with {
                Probability=pair.Value/(double)total
            }).OrderByDescending(o=>o.Probability)
            .ThenBy(o=>OutcomeKey(new(o.Status,o.Offspring,o.Assessment,o.Fusion),schema),StringComparer.Ordinal)
            .ToArray();
        return new(ReproductionPredictionCapability.Exact,null,Array.AsReadOnly(outcomes),total,cap);
    }

    private string? DeterministicOffspringLimitation(string ruleId,string targetSpecies,GenomeSchema schema)
    {
        var trigger=core.BirthTriggerFor(ruleId);
        if(!string.IsNullOrWhiteSpace(trigger))
        {
            if(core.Mutations.Export().Any(m=>m.Schema==schema.Identity&&m.TriggerId==trigger&&
                (m.SpeciesId==null||m.SpeciesId==targetSpecies)))
                return "core.prediction.mutation_rules";
            if(core.Mutations.ExportStabilityRules().Any(r=>r.Schema==schema.Identity&&r.TriggerId==trigger&&
                (r.SpeciesId==null||r.SpeciesId==targetSpecies)))
                return "core.prediction.mutation_rules";
        }
        var development=core.Development.Export().FirstOrDefault(r=>r.SpeciesId==targetSpecies);
        if(development!=null&&development.RandomDevelopmentFailureChance>0)
            return "core.prediction.random_development";
        return null;
    }

    private string? GameteEnumerationLimitation(ReproductionParent parent,string species,GenomeSchema schema)
    {
        if(core.ExportSpeciesKernels().Any(k=>k.SpeciesId==species))
            return "core.prediction.custom_kernel";
        var options=core.SegregationOptionsFor(species);
        if(options==null||options.Mode!=SegregationMode.SingleGamete||
            !double.IsFinite(options.NondisjunctionChance)||options.NondisjunctionChance!=0||
            !double.IsFinite(options.LossChance)||options.LossChance!=0||
            !double.IsFinite(options.RecombinationPer100)||options.RecombinationPer100!=0||
            !Enum.IsDefined(typeof(OddSplit),options.Odd)||
            options.Odd==OddSplit.Random&&schema.Chromosomes.Any(c=>
                parent.Record.Material.Chromosomes.GetValueOrDefault(c.Number,parent.Record.Material.Ploidy)%2==1))
            return "core.prediction.segregation_rule";
        if(schema.Loci.Any(l=>!CopyPositions.TryGet(parent.Record.Material,l.Id,l.Chromosome,out _)))
            return "core.prediction.unknown_phase";
        try
        {
            var nondisjunction=core.Interactions.Evaluate(parent.Record,"segregation","nondisjunction_chance",0);
            if((nondisjunction.Blocked?0:nondisjunction.Value)!=0)
                return "core.prediction.interaction_rule";
            var recombination=core.Interactions.Evaluate(parent.Record,"segregation","recombination_rate",0);
            if((recombination.Blocked?0:recombination.Value)!=0)
                return "core.prediction.interaction_rule";
        }
        catch(ArgumentException){return "core.prediction.invalid_parent";}
        return null;
    }

    private static int SelectedCount(int copies,SegregationOptions options)=>
        copies/2+(options.Odd==OddSplit.UpperFirst&&copies%2==1?1:0);

    private static long MultiplySaturated(long left,long right)
    {
        if(left<=0||right<=0)return 0;
        if(left>long.MaxValue/right)return long.MaxValue;
        return left*right;
    }

    private static long OrderedSelectionCount(int copies,int selected)
    {
        long result=1;
        for(int i=0;i<selected;i++)
        {
            int factor=copies-i;
            if(factor<=0)return 0;
            result=MultiplySaturated(result,factor);
        }
        return result;
    }

    private static bool CountGametes(GeneticRecord parent,GenomeSchema schema,SegregationOptions options,out long count)
    {
        count=1;
        var m=parent.Material;
        foreach(var chromosome in schema.Chromosomes.OrderBy(c=>c.Number))
        {
            int copies=m.Chromosomes.GetValueOrDefault(chromosome.Number,m.Ploidy);
            if(copies<0)return false;
            int selected=SelectedCount(copies,options);
            long per=OrderedSelectionCount(copies,selected);
            if(per==0)return false;
            count=MultiplySaturated(count,per);
        }
        return count>0;
    }

    private static bool EnumerateGametes(GeneticRecord parent,GenomeSchema schema,SegregationOptions options,
        List<GeneticRecord> results,int limit)
    {
        var m=parent.Material;
        var chromosomes=schema.Chromosomes.OrderBy(c=>c.Number).ToArray();
        var perChromosome=new List<int[]>[chromosomes.Length];
        for(int ci=0;ci<chromosomes.Length;ci++)
        {
            int copies=m.Chromosomes.GetValueOrDefault(chromosomes[ci].Number,m.Ploidy);
            int selected=SelectedCount(copies,options);
            perChromosome[ci]=OrderedSelections(copies,selected);
            if(perChromosome[ci].Count==0)return false;
        }
        var chosen=new int[chromosomes.Length][];
        bool Aborted()=>results.Count>limit;
        void Recurse(int index)
        {
            if(Aborted())return;
            if(index==chromosomes.Length)
            {
                results.Add(BuildGamete(parent,schema,chromosomes,chosen));
                return;
            }
            foreach(var selection in perChromosome[index])
            {
                chosen[index]=selection;
                Recurse(index+1);
                if(Aborted())return;
            }
        }
        Recurse(0);
        return results.Count<=limit;
    }

    private static List<int[]> OrderedSelections(int copies,int selected)
    {
        var result=new List<int[]>();
        var used=new bool[copies];
        var current=new int[selected];
        void Recurse(int depth)
        {
            if(depth==selected){result.Add((int[])current.Clone());return;}
            for(int i=0;i<copies;i++)
            {
                if(used[i])continue;
                used[i]=true;current[depth]=i;
                Recurse(depth+1);
                used[i]=false;
            }
        }
        Recurse(0);
        return result;
    }

    private static GeneticRecord BuildGamete(GeneticRecord parent,GenomeSchema schema,
        ChromosomeSpec[] chromosomes,int[][] chosen)
    {
        var m=parent.Material;
        var counts=new Dictionary<int,int>();
        var genes=new Dictionary<string,IReadOnlyList<string>>(StringComparer.Ordinal);
        var positions=new Dictionary<string,IReadOnlyList<int>>(StringComparer.Ordinal);
        for(int ci=0;ci<chromosomes.Length;ci++)
        {
            var chromosome=chromosomes[ci];
            var selection=chosen[ci];
            int copies=m.Chromosomes.GetValueOrDefault(chromosome.Number,m.Ploidy);
            counts[chromosome.Number]=selection.Length;
            if(selection.Length==0)continue;
            foreach(var locus in schema.Loci.Where(l=>l.Chromosome==chromosome.Number)
                .OrderBy(l=>l.Position).ThenBy(l=>l.Id,StringComparer.Ordinal))
            {
                if(!m.Genes.TryGetValue(locus.Id,out var alleles))continue;
                CopyPositions.TryGet(m,locus.Id,chromosome.Number,out var indices);
                var slots=new string?[copies];
                for(int i=0;i<indices.Count&&i<alleles.Count;i++)slots[indices[i]]=alleles[i];
                var selected=selection.Select(i=>slots[i]).ToArray();
                var present=Enumerable.Range(0,selected.Length).Where(i=>selected[i]!=null).ToArray();
                if(present.Length==0)continue;
                genes[locus.Id]=Array.AsReadOnly(present.Select(i=>selected[i]!).ToArray());
                if(present.Length!=selected.Length)
                    positions[locus.Id]=Array.AsReadOnly(present);
            }
        }
        bool empty=genes.Count==0;
        var material=new GeneticMaterial(m.Identity,GeneticMaterialKind.Gamete,
            empty?0:counts.Values.DefaultIfEmpty(0).Max(),
            new ReadOnlyDictionary<int,int>(empty?new Dictionary<int,int>():counts),
            new ReadOnlyDictionary<string,IReadOnlyList<string>>(genes)) {
                CopyIndices=new ReadOnlyDictionary<string,IReadOnlyList<int>>(empty?
                    new Dictionary<string,IReadOnlyList<int>>():positions)
            };
        return new GeneticRecord(parent.DataVersion,material,parent.Lineage);
    }

    private static string OutcomeKey(ReproductionOutcome outcome,GenomeSchema schema)
    {
        if(outcome.Offspring==null)
            return $"{(int)outcome.Status}|{outcome.Fusion?.ToString()??string.Empty}|";
        var child=outcome.Offspring;
        var material=child.Material;
        var chromosomeKeys=new List<string>();
        foreach(var chromosome in schema.Chromosomes.OrderBy(c=>c.Number))
        {
            int copies=material.Chromosomes.GetValueOrDefault(chromosome.Number,material.Ploidy);
            var loci=schema.Loci.Where(l=>l.Chromosome==chromosome.Number)
                .OrderBy(l=>l.Id,StringComparer.Ordinal).ToArray();
            var slots=Enumerable.Range(0,copies).Select(_=>new string?[loci.Length]).ToArray();
            for(int j=0;j<loci.Length;j++)
            {
                var locus=loci[j];
                if(!material.Genes.TryGetValue(locus.Id,out var alleles)||
                    !CopyPositions.TryGet(material,locus.Id,chromosome.Number,out var positions))continue;
                for(int k=0;k<positions.Count&&k<alleles.Count;k++)
                    if(positions[k]>=0&&positions[k]<copies)slots[positions[k]][j]=alleles[k];
            }
            var signatures=slots.Select(alleles=>{
                var builder=new System.Text.StringBuilder();
                foreach(var allele in alleles)
                {
                    if(allele==null){builder.Append("!;");continue;}
                    builder.Append(allele.Length.ToString(System.Globalization.CultureInfo.InvariantCulture));
                    builder.Append(':').Append(allele).Append(';');
                }
                return builder.ToString();
            }).OrderBy(s=>s,StringComparer.Ordinal);
            chromosomeKeys.Add(chromosome.Number.ToString(System.Globalization.CultureInfo.InvariantCulture)+
                ":"+copies.ToString(System.Globalization.CultureInfo.InvariantCulture)+":"+
                string.Join("|",signatures));
        }
        string annotations=System.Text.Json.JsonSerializer.Serialize(child.Annotations);
        string lineage=System.Text.Json.JsonSerializer.Serialize(child.Lineage);
        return $"{(int)outcome.Status}|{outcome.Fusion?.ToString()??string.Empty}|"+
            $"{material.Identity.SpeciesId}|{material.Identity.Schema.Id}:{material.Identity.Schema.Version}|"+
            $"{(material.Identity.RuleFingerprint??string.Empty)}|{(int)material.Kind}|{material.Ploidy}|"+
            $"{string.Join(";",chromosomeKeys)}|{annotations}|{lineage}";
    }
}
