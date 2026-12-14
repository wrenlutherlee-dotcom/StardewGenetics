using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Reproduction;
using System.Globalization;

namespace StardewGenetics.Core.Engineering;

/// <summary>将个体分离接入统一操作；残留作为独立产物返回，不静默丢弃。</summary>
public static class SegregationOperations
{
    public const string Complete="core.engineering.separate";
    public const string Partial="core.engineering.partial_separate";

    public static bool Register(OperationRegistry registry,ChromosomeSegregation segregation,Random random)
    {
        OperationDefinition Define(string id,SegregationMode mode)=>new(id,1,GeneticMaterialKind.Individual,request=>{
            var parameters=request.Parameters;
            double loss=0;
            if(parameters!=null && parameters.TryGetValue("lossChance",out var raw) &&
                (!double.TryParse(raw,NumberStyles.Float,CultureInfo.InvariantCulture,out loss) ||
                 !double.IsFinite(loss) || loss<0 || loss>1 || mode!=SegregationMode.Partial && loss!=0))
                return new(false,Array.Empty<GeneticRecord>(),"core.operation.invalid_parameter");
            if(parameters!=null && parameters.Keys.Any(k=>k!="lossChance"))
                return new(false,Array.Empty<GeneticRecord>(),"core.operation.invalid_parameter");
            var outcome=segregation.Split(request.Inputs[0],new(mode,LossChance:loss),request.CalculationRandom??random);
            var products=outcome.Products.ToList();
            if(outcome.Residual!=null) products.Add(outcome.Residual);
            return new(true,products.AsReadOnly());
        });
        bool complete=registry.Register(Define(Complete,SegregationMode.Complete));
        bool partial=registry.Register(Define(Partial,SegregationMode.Partial));
        return complete && partial;
    }
}
