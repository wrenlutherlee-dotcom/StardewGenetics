using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Core.Persistence;

internal static class JournalSaveValidation
{
    internal static IEnumerable<GeneticRecord> Records(CoreSaveSnapshot snapshot)
    {
        foreach(var e in snapshot.OperationJournal??Array.Empty<Operations.CalculationEntry<Engineering.OperationResult>>())
            if(e?.Result?.Products!=null)
                foreach(var p in e.Result.Products) if(p!=null) yield return p;
        foreach(var e in snapshot.ReproductionJournal??Array.Empty<Operations.CalculationEntry<ReproductionOutcome>>())
            if(e?.Result?.Offspring is {} child) yield return child;
    }

    internal static bool Valid(CoreSaveSnapshot snapshot,DefinitionRegistry definitions)
    {
        var validation=new MaterialValidation(definitions);
        return (snapshot.OperationJournal==null || snapshot.OperationJournal.All(e=>
            e?.Result?.Products!=null && e.Result.Success==(e.Result.Products.Count>0) &&
            e.Result.Products.All(p=>p!=null && validation.Validate(p).Count==0))) &&
            (snapshot.ReproductionJournal==null || snapshot.ReproductionJournal.All(e=>
                e?.Result!=null && Enum.IsDefined(typeof(ReproductionStatus),e.Result.Status) &&
                (e.Result.Status!=ReproductionStatus.Formed || e.Result.Offspring!=null) &&
                (e.Result.Offspring==null || validation.Validate(e.Result.Offspring).Count==0) &&
                (e.Result.Assessment==null || e.Result.Assessment.Abnormalities!=null && e.Result.Assessment.Reasons!=null)));
    }
}
