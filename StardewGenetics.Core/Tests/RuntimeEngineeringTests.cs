using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class RuntimeEngineeringTests
{
    [Fact]
    public void RuntimeRegistersAllBuiltInEngineeringOperations()
    {
        var core=new GeneticsCore(()=>new Random(1));
        var expected=new[]{
            BasicOperations.Copy,BasicOperations.Unrestrict,BasicOperations.Restrict,
            ChromosomeEditing.Cut,ChromosomeEditing.Delete,ChromosomeEditing.Insert,
            SparseLocusEditing.Cut,SparseLocusEditing.Delete,SparseLocusEditing.Insert,
            LocusEditing.Replace,LocusEditing.Induce,
            SegregationOperations.Complete,SegregationOperations.Partial
        };
        Assert.Equal(expected.OrderBy(x=>x,StringComparer.Ordinal),core.Engineering.RegisteredIds());
        Assert.NotNull(core.Carriers);
        Assert.NotNull(core.Recipes);
    }
}
