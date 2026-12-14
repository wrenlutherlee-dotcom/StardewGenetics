using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Expression;
using StardewGenetics.Core.Reproduction;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Core.Api;

/// <summary>Alpha 查询契约：不提供注册、随机运算或存档写入能力。</summary>
public interface IGeneticsQuery
{
    IReadOnlyList<MaterialError> Validate(GeneticRecord record);
    DevelopmentAssessment AssessDevelopment(GeneticRecord record);
    IReadOnlyList<PhenotypeEffect> EvaluatePhenotype(GeneticRecord record);
    bool Equivalent(GeneticRecord first,GeneticRecord second);
}

internal sealed class GeneticsQuery : IGeneticsQuery
{
    private readonly GeneticsCore core;
    internal GeneticsQuery(GeneticsCore core)=>this.core=core;
    public IReadOnlyList<MaterialError> Validate(GeneticRecord record)=>
        Array.AsReadOnly(core.Validation.Validate(record).ToArray());

    public DevelopmentAssessment AssessDevelopment(GeneticRecord record)
    {
        var result=core.Development.Evaluate(record);
        return result with {
            Abnormalities=Array.AsReadOnly(result.Abnormalities.ToArray()),
            Reasons=Array.AsReadOnly(result.Reasons.ToArray())
        };
    }

    public IReadOnlyList<PhenotypeEffect> EvaluatePhenotype(GeneticRecord record)=>
        Array.AsReadOnly(core.Phenotypes.Evaluate(record).Select(e=>e with {
            DiscreteValues=Array.AsReadOnly(e.DiscreteValues.ToArray()),
            Contributors=Array.AsReadOnly(e.Contributors.ToArray()),
            Interactions=Array.AsReadOnly(e.Interactions.ToArray())
        }).ToArray());

    public bool Equivalent(GeneticRecord first,GeneticRecord second)=>core.Equivalence.Equivalent(first,second);
}
