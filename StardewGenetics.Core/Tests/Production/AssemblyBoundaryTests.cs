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
        Assert.Null(assembly.GetType("StardewGenetics.Persistence.LineageOperations"));
    }

    [Fact]
    public void ProductionCoreDoesNotReferenceGameOrModFrameworks()
    {
        var references=typeof(GeneticsCore).Assembly.GetReferencedAssemblies()
            .Select(name=>name.Name??string.Empty).ToArray();
        Assert.DoesNotContain(references,name=>name.StartsWith("StardewValley",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references,name=>name.StartsWith("StardewModdingAPI",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references,name=>name.Equals("0Harmony",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references,name=>name.StartsWith("HarmonyLib",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references,name=>name.Equals("StardewGenetics.Host",StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(references,name=>name.Equals("StardewGenetics.Base",StringComparison.OrdinalIgnoreCase));
    }
}
