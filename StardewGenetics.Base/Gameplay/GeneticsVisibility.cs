namespace StardewGenetics.Base;

/// <summary>存档级科研难度；由主机权威维护并影响遗传信息可见性。</summary>
internal enum ResearchDifficulty
{
    Casual=0,
    Normal=1,
    Hard=2,
    Hardcore=3
}

/// <summary>
/// 遗传信息展示权限位；由科研难度映射，供全部玩家界面统一过滤。
/// 实际基因型/等位基因权限独立于知识掌握状态，Mastered 记录不再是访问前置条件。
/// </summary>
[Flags]
internal enum GeneticInfoAccess
{
    None=0,
    SpeciesIdentity=1<<0,
    ObservablePhenotype=1<<1,
    PhenotypeValues=1<<2,
    MaterialPloidy=1<<3,
    ChromosomeStructure=1<<4,
    SpeciesAlleleReference=1<<5,
    AlleleDominance=1<<6,
    TraitConditions=1<<7,
    ActualGenotype=1<<8,
    ActualAlleles=1<<9,
    LineageAndGeneration=1<<10,
    ExactOffspringPrediction=1<<11,
    UseEvaluationValues=1<<12
}

/// <summary>统一遗传信息可见性规则：四档科研难度按已确认权限矩阵过滤所有界面与检索数据。</summary>
internal static class GeneticsVisibility
{
    internal static readonly ResearchDifficulty[] All=
    {
        ResearchDifficulty.Casual,ResearchDifficulty.Normal,ResearchDifficulty.Hard,ResearchDifficulty.Hardcore
    };

    internal const GeneticInfoAccess CasualAccess=
        GeneticInfoAccess.SpeciesIdentity|GeneticInfoAccess.ObservablePhenotype|
        GeneticInfoAccess.PhenotypeValues|GeneticInfoAccess.MaterialPloidy|
        GeneticInfoAccess.ChromosomeStructure|GeneticInfoAccess.SpeciesAlleleReference|
        GeneticInfoAccess.AlleleDominance|GeneticInfoAccess.TraitConditions|
        GeneticInfoAccess.ActualGenotype|GeneticInfoAccess.ActualAlleles|
        GeneticInfoAccess.LineageAndGeneration|GeneticInfoAccess.ExactOffspringPrediction|
        GeneticInfoAccess.UseEvaluationValues;

    internal const GeneticInfoAccess NormalAccess=
        GeneticInfoAccess.SpeciesIdentity|GeneticInfoAccess.ObservablePhenotype|
        GeneticInfoAccess.PhenotypeValues|GeneticInfoAccess.MaterialPloidy|
        GeneticInfoAccess.SpeciesAlleleReference|GeneticInfoAccess.AlleleDominance|
        GeneticInfoAccess.ActualGenotype|GeneticInfoAccess.ActualAlleles|
        GeneticInfoAccess.LineageAndGeneration|GeneticInfoAccess.ExactOffspringPrediction|
        GeneticInfoAccess.UseEvaluationValues;

    internal const GeneticInfoAccess HardAccess=
        GeneticInfoAccess.SpeciesIdentity|GeneticInfoAccess.ObservablePhenotype|
        GeneticInfoAccess.PhenotypeValues|GeneticInfoAccess.MaterialPloidy|
        GeneticInfoAccess.LineageAndGeneration|GeneticInfoAccess.UseEvaluationValues;

    internal const GeneticInfoAccess HardcoreAccess=
        GeneticInfoAccess.SpeciesIdentity|GeneticInfoAccess.ObservablePhenotype;

    internal static GeneticInfoAccess AccessFor(ResearchDifficulty difficulty)=>difficulty switch
    {
        ResearchDifficulty.Casual=>CasualAccess,
        ResearchDifficulty.Normal=>NormalAccess,
        ResearchDifficulty.Hard=>HardAccess,
        ResearchDifficulty.Hardcore=>HardcoreAccess,
        _=>GeneticInfoAccess.None
    };

    internal static bool Allows(ResearchDifficulty difficulty,GeneticInfoAccess access)=>
        (AccessFor(difficulty)&access)==access;

    internal static bool CanObservePloidy(ResearchDifficulty difficulty)=>
        Allows(difficulty,GeneticInfoAccess.MaterialPloidy);
}
