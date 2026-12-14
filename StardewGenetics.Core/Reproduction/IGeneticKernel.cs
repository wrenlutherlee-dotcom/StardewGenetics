using StardewGenetics.Core.Contracts;

namespace StardewGenetics.Core.Reproduction;

/// <summary>生殖算法边界；不负责家系、突变生命周期或宿主资源。</summary>
public interface IGeneticKernel
{
    GeneticRecord Extract(GeneticRecord parent);
    GeneticRecord CloneGeneticContent(GeneticRecord parent);
}
