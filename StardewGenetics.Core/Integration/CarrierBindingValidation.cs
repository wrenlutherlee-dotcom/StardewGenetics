using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.Integration;

/// <summary>校验通用载体内容，不改变物种、权限或遗传结构。</summary>
public static class CarrierBindingValidation
{
    public static bool Accepts(SpeciesBinding binding,CarrierService carriers,GeneticRecord? content)
        =>binding.CarrierDefinitionId is { } id && binding.SpeciesId=="" &&
            carriers.IsValid(new GeneticCarrier("binding-validation",id,content));
}
