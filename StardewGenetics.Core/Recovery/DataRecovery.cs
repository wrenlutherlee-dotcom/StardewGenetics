using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.Recovery;

public enum RecoveryStrategy { Preserve, Migrate, Regenerate, Reject }
public sealed record DataOrigin(string OwnerId,string FormatId,int Version);
public sealed record RecoveryInput(DataOrigin Origin,string SpeciesId,GeneticMaterialKind Kind,string RawData);
public sealed record RecoveryRule(DataOrigin Origin,RecoveryStrategy Strategy,
    Func<RecoveryInput,GeneticRecord>? Transform=null);
public sealed record RecoveryPlan(RecoveryStrategy Strategy,RecoveryInput Original,
    GeneticRecord? Replacement=null,string? Error=null);

/// <summary>仅生成恢复计划，不修改存档或登记家系。宿主负责备份与原子提交。</summary>
public sealed class DataRecovery
{
    private readonly InitialMaterialFactory factory;
    private readonly MaterialValidation validation;
    private readonly Dictionary<DataOrigin,RecoveryRule> rules=new();
    private readonly DataOrigin current;
    public DataRecovery(DefinitionRegistry definitions,DataOrigin current)
    {
        if(!ValidOrigin(current)) throw new ArgumentException("Invalid current origin.");
        this.current=current;
        factory=new(definitions);
        validation=new(definitions);
    }
    private static bool ValidOrigin(DataOrigin origin)=>origin!=null &&
        !string.IsNullOrWhiteSpace(origin.OwnerId) && !string.IsNullOrWhiteSpace(origin.FormatId) && origin.Version>0;
    public bool Register(RecoveryRule rule)
    {
        if(rule==null || !ValidOrigin(rule.Origin) || rule.Origin==current ||
            !Enum.IsDefined(typeof(RecoveryStrategy),rule.Strategy) ||
            rule.Strategy==RecoveryStrategy.Migrate && rule.Transform==null ||
            (rule.Strategy==RecoveryStrategy.Preserve || rule.Strategy==RecoveryStrategy.Reject) && rule.Transform!=null)
            return false;
        return rules.TryAdd(rule.Origin,rule);
    }
    public RecoveryPlan Prepare(RecoveryInput input)
    {
        if(input==null || !ValidOrigin(input.Origin) || string.IsNullOrWhiteSpace(input.SpeciesId) ||
            input.RawData==null || !Enum.IsDefined(typeof(GeneticMaterialKind),input.Kind))
            throw new ArgumentException("Invalid recovery input.");
        if(input.Origin==current || !rules.TryGetValue(input.Origin,out var rule))
            return new(RecoveryStrategy.Preserve,input);
        if(rule.Strategy==RecoveryStrategy.Preserve || rule.Strategy==RecoveryStrategy.Reject)
            return new(rule.Strategy,input);
        try
        {
            if(rule.Strategy==RecoveryStrategy.Regenerate && input.Kind!=GeneticMaterialKind.Individual)
                return new(RecoveryStrategy.Preserve,input,Error:"core.recovery.special_material");
            var record=rule.Transform!=null?rule.Transform(input):factory.Create(input.SpeciesId);
            if(record==null || record.Material==null || record.Material.Identity==null ||
                record.Material.Kind!=input.Kind || record.Material.Identity.SpeciesId!=input.SpeciesId)
                return new(RecoveryStrategy.Preserve,input,Error:"core.recovery.identity_mismatch");
            if(rule.Strategy==RecoveryStrategy.Regenerate)
                record=record with {Lineage=null,MaterialId=null,Annotations=new()};
            if(validation.Validate(record,RuleCompatibility.Strict).Count!=0)
                return new(RecoveryStrategy.Preserve,input,Error:"core.recovery.invalid_replacement");
            return new(rule.Strategy,input,OperationRegistry.Snapshot(record));
        }
        catch(Exception)
        {
            return new(RecoveryStrategy.Preserve,input,Error:"core.recovery.transform_failed");
        }
    }
}
