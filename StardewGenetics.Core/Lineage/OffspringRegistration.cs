using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Reproduction;

namespace StardewGenetics.Core.Lineage;

/// <summary>在宿主确认产物后统一登记；计算及预览阶段不修改家系库。</summary>
public sealed class OffspringRegistration
{
    private readonly LineageService lineage;
    public OffspringRegistration(LineageService lineage)=>this.lineage=lineage;

    public GeneticRecord Register(ReproductionOutcome outcome,string nodeId,string ruleId,
        ReproductionMode mode,GeneticRecord first,GeneticRecord? second=null,string? newFamilyId=null,
        HybridFamilyPolicy policy=HybridFamilyPolicy.NewFamily)
    {
        if(outcome.Status!=ReproductionStatus.Formed || outcome.Offspring==null ||
            !Enum.IsDefined(typeof(ReproductionMode),mode))
            throw new ArgumentException("No formed offspring.");
        if(mode==ReproductionMode.Clonal)
        {
            if(second!=null) throw new ArgumentException("Cloning requires one parent.");
            return Attach(outcome.Offspring,nodeId,ruleId,LineageOperation.Clonal,new[]{first},newFamilyId,policy);
        }
        if(mode==ReproductionMode.SelfFertilization)
            return Attach(outcome.Offspring,nodeId,ruleId,LineageOperation.Sexual,new[]{first,first},newFamilyId,policy);
        if(second==null) throw new ArgumentException("Crossing requires two parents.");
        return Attach(outcome.Offspring,nodeId,ruleId,LineageOperation.Sexual,new[]{first,second},newFamilyId,policy);
    }

    public GeneticRecord RegisterFusion(FusionResult outcome,string nodeId,string ruleId,
        GeneticRecord firstGamete,GeneticRecord secondGamete,string? newFamilyId=null,
        HybridFamilyPolicy policy=HybridFamilyPolicy.NewFamily)
    {
        if(outcome.Status!=FusionStatus.Formed || outcome.Offspring==null ||
            firstGamete.Material.Kind!=GeneticMaterialKind.Gamete || secondGamete.Material.Kind!=GeneticMaterialKind.Gamete)
            throw new ArgumentException("No formed fusion offspring.");
        return Attach(outcome.Offspring,nodeId,ruleId,LineageOperation.Sexual,
            new[]{firstGamete,secondGamete},newFamilyId,policy);
    }

    private GeneticRecord Attach(GeneticRecord child,string nodeId,string ruleId,LineageOperation operation,
        IReadOnlyList<GeneticRecord> parents,string? newFamilyId,HybridFamilyPolicy policy)
    {
        if(child.Material.Kind!=GeneticMaterialKind.Individual || child.Lineage!=null || child.MaterialId!=null)
            throw new ArgumentException("Offspring must be an unregistered individual.");
        return lineage.Descend(child,nodeId,ruleId,operation,parents,newFamilyId,policy);
    }
}
