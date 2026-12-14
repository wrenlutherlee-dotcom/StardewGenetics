using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class PropertyApplicationTests
{
    private sealed class Adapter:IPropertyWriteAdapter
    {
        public PropertyObservation Current=new("plant",1,new[]{new ObservedNumericProperty("growth",100)},
            new[]{new ObservedDiscreteProperty("color",new[]{"red"})});
        public bool FailAfterWrite;
        public int Writes;
        public PropertyObservation? Read(string subjectId)=>Current;
        public bool TryApply(PropertyWritePlan plan)
        {
            if(!plan.Matches(Current))return false;
            Writes++;
            Current=new(Current.SubjectId,Current.Revision+1,
                plan.Numeric.Select(w=>new ObservedNumericProperty(w.PropertyId,w.After)).ToArray(),
                plan.Discrete.Select(w=>new ObservedDiscreteProperty(w.PropertyId,w.After)).ToArray());
            return !FailAfterWrite;
        }
    }
    private static PropertyWritePlan Plan(Adapter adapter,double value,string color)=>
        PropertyWritePlanning.Prepare(adapter.Current,new[]{new NumericPropertyTarget("growth",100,value)},
            new[]{new DiscretePropertyTarget("color",new[]{color})})!;
    [Fact]
    public void AppliesAbsoluteValuesAndRejectsStalePlan()
    {
        var adapter=new Adapter();
        var plan=Plan(adapter,125,"blue");
        Assert.Equal(PropertyApplicationStatus.Applied,PropertyApplication.Apply(adapter,plan));
        Assert.Equal(125d,adapter.Current.Numeric.Single().Value);
        Assert.Equal("blue",adapter.Current.Discrete.Single().Values.Single());
        Assert.Equal(PropertyApplicationStatus.Conflict,PropertyApplication.Apply(adapter,plan));
        Assert.Equal(PropertyApplicationStatus.Unchanged,PropertyApplication.Apply(adapter,Plan(adapter,125,"blue")));
        Assert.Equal(1,adapter.Writes);
    }
    [Fact]
    public void UnexpectedWriteOutcomeRequiresRecovery()
    {
        var adapter=new Adapter {FailAfterWrite=true};
        Assert.Equal(PropertyApplicationStatus.RecoveryRequired,PropertyApplication.Apply(adapter,Plan(adapter,125,"blue")));
        Assert.Equal(1,adapter.Writes);
    }
}
