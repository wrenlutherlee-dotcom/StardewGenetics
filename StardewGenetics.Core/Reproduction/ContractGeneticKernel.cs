using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;

namespace StardewGenetics.Core.Reproduction;

/// <summary>直接使用新契约的分离与克隆实现；Extract 委托 ChromosomeSegregation.Split，
/// 因此支持 SegregationOptions.RecombinationPer100 交换重组。生产自然生殖默认参数为零，
/// 非零率仅在宿主显式配置或互作调整后生效；算法存在不等于已启用概率或完成实机验收。</summary>
public sealed class ContractGeneticKernel : IGeneticKernel
{
    private readonly MaterialValidation validation;
    private readonly ChromosomeSegregation segregation;
    private readonly SegregationOptions options;
    private readonly Random random;

    public ContractGeneticKernel(DefinitionRegistry definitions,ChromosomeSegregation segregation,
        SegregationOptions options,Random random)
    {
        if(options==null || options.Mode!=SegregationMode.SingleGamete)
            throw new ArgumentException("Single gamete segregation required.",nameof(options));
        validation=new(definitions);
        this.segregation=segregation;
        this.options=options;
        this.random=random;
    }

    public GeneticRecord Extract(GeneticRecord parent)
        =>segregation.Split(parent,options,random).Products.Single();

    public GeneticRecord CloneGeneticContent(GeneticRecord parent)
    {
        if(validation.Validate(parent).Count!=0 || parent.Material.Kind!=GeneticMaterialKind.Individual)
            throw new ArgumentException("Invalid clonal parent.",nameof(parent));
        // 新个体的出生记录、来源及家系由上层重新建立。
        return OperationRegistry.Snapshot(new GeneticRecord(parent.DataVersion,parent.Material));
    }
}
