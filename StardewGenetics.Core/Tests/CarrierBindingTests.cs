using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Engineering;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class CarrierBindingTests
{
    [Fact]
    public void GenericCarrierAcceptsEmptyAndCompatibleMaterialFromDifferentSpecies()
    {
        var core=new GeneticsCore();
        var registry=new RegistrationSession(core).ForOwner("pack");
        var schema=new SchemaReference("pack.schema",1);
        Assert.Equal(RegistrationStatus.Registered,registry.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        foreach(var id in new[]{"pack.first","pack.second"})
            Assert.Equal(RegistrationStatus.Registered,registry.RegisterSpecies(new SpeciesDefinition(id,schema,2,
                new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var mapping=new SpeciesBinding("stardew","(O)carrier","item",""){CarrierDefinitionId="pack.carrier"};
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate,registry.RegisterBinding(mapping));
        Assert.Equal(RegistrationStatus.Registered,registry.RegisterCarrier(new CarrierDefinition("pack.carrier",2,new[]{GeneticMaterialKind.Individual})));
        Assert.Equal(RegistrationStatus.Registered,registry.RegisterBinding(mapping));
        Assert.True(CarrierBindingValidation.Accepts(mapping,core.Carriers,null));
        foreach(var id in new[]{"pack.first","pack.second"})
            Assert.True(CarrierBindingValidation.Accepts(mapping,core.Carriers,core.InitialMaterials.Create(id)));
        Assert.False(CarrierBindingValidation.Accepts(mapping with {SpeciesId="pack.first"},core.Carriers,null));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate,registry.RegisterBinding(mapping));
        core.FreezeRules();
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate,registry.RegisterBinding(mapping with {ObjectId="other"}));
    }
}
