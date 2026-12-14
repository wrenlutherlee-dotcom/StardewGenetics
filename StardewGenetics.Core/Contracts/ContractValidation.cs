namespace StardewGenetics.Core.Contracts;

/// <summary>与语言无关的基础数据错误，不代替物种或结构定义校验。</summary>
public enum ContractError
{
    InvalidVersion, InvalidIdentity, InvalidKind, InvalidPloidy,
    InvalidChromosome, InvalidLocus, InvalidAllele, InvalidLineage, InvalidAnnotations, InvalidMaterialId
}

public static class ContractValidation
{
    public static IReadOnlyList<ContractError> Validate(GeneticRecord? record)
    {
        var errors = new List<ContractError>();
        if (record == null || record.DataVersion <= 0)
            errors.Add(ContractError.InvalidVersion);
        var material = record?.Material;
        if (material == null || material.Identity is not { IsValid: true })
            errors.Add(ContractError.InvalidIdentity);
        if (material != null)
        {
            if (!Enum.IsDefined(typeof(GeneticMaterialKind), material.Kind))
                errors.Add(ContractError.InvalidKind);
            if (material.Ploidy < 0 || material.Kind == GeneticMaterialKind.Individual && material.Ploidy == 0)
                errors.Add(ContractError.InvalidPloidy);
            if (material.Chromosomes == null || material.Chromosomes.Any(p => p.Key <= 0 || p.Value < 0))
                errors.Add(ContractError.InvalidChromosome);
            if (material.Genes == null)
                errors.Add(ContractError.InvalidLocus);
            else
            {
                if (material.Genes.Keys.Any(string.IsNullOrWhiteSpace))
                    errors.Add(ContractError.InvalidLocus);
                if (material.Genes.Values.Any(v => v == null || v.Count == 0 || v.Any(string.IsNullOrWhiteSpace)))
                    errors.Add(ContractError.InvalidAllele);
            }
        }
        if (record?.Lineage is { } lineage &&
            (!Enum.IsDefined(typeof(LineageStatus), lineage.Status) || lineage.Generation < 0 ||
             string.IsNullOrWhiteSpace(lineage.FamilyId) ||
             lineage.Status != LineageStatus.Known && lineage.Generation != null))
            errors.Add(ContractError.InvalidLineage);
        if (record?.MaterialId != null && string.IsNullOrWhiteSpace(record.MaterialId))
            errors.Add(ContractError.InvalidMaterialId);
        if (record != null && !GeneticAnnotations.IsValid(record.Annotations, material?.Kind))
            errors.Add(ContractError.InvalidAnnotations);
        return errors.AsReadOnly();
    }
}
