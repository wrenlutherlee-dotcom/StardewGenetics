using StardewGenetics.Core.Definitions;

namespace StardewGenetics.Core.Reproduction;

/// <summary>
/// 物种策略创建上下文；通用分离/克隆算法通过 Default 复用，
/// 物种策略仅补充物种特有的配子或克隆行为。
/// </summary>
public sealed record GeneticKernelContext(string SpeciesId,GenomeSchema Schema,SpeciesDefinition Species,
    SegregationOptions Segregation,IGeneticKernel Default);

/// <summary>物种策略工厂；返回 null 表示按当前请求拒绝核可用。</summary>
public delegate IGeneticKernel? GeneticKernelFactory(Random random,GeneticKernelContext context);

/// <summary>启动阶段注册的物种特定遗传策略；ID 与物种均受所有者命名空间约束。</summary>
public sealed record SpeciesKernelRegistration(string Id,string SpeciesId,string Version,GeneticKernelFactory Create);

/// <summary>面向查询与指纹的物种策略描述符，不暴露执行委托。</summary>
public sealed record SpeciesKernelDescriptor(string Id,string SpeciesId,string Version);
