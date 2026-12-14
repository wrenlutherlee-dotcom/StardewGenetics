using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class AssemblyBoundaryTests
{
    [Fact]
    public void ProductionAssemblyDoesNotContainLegacyEngine()
    {
        var assembly=typeof(GeneticsCore).Assembly;
        Assert.Null(assembly.GetType("StardewGenetics.Core.GeneticsService"));
        Assert.Null(assembly.GetType("StardewGenetics.Core.GeneEditingService"));
        Assert.Null(assembly.GetType("StardewGenetics.Core.Reproduction.GeneticKernelAdapter"));
    }
}
