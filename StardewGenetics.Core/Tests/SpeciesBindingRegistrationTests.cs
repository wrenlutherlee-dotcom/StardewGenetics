using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;
namespace StardewGenetics.Tests;
public sealed class SpeciesBindingRegistrationTests
{
    [Fact]
    public void MappingRequiresOwnerAndUniqueObjectRole()
    {
        var core=new GeneticsCore();
        var session=new RegistrationSession(core);
        var owner=session.ForOwner("pack");
        var schema=new SchemaReference("pack.schema",1);
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        var binding=new SpeciesBinding("stardew","(O)1","item","pack.plant");
        Assert.Equal(RegistrationStatus.ForeignNamespace,session.ForOwner("other").RegisterBinding(binding));
        Assert.Equal(RegistrationStatus.Registered,owner.RegisterBinding(binding));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate,owner.RegisterBinding(binding));
        Assert.Equal(binding,core.Bindings.Find("stardew","(O)1","item"));
        session.Close();
        Assert.Equal(RegistrationStatus.Closed,owner.RegisterBinding(binding));
        var observed=new ObservedInventorySlot(new("game","player","0"),"bound",1,RequireSpeciesMapping:true);
        Assert.Equal("unmapped-species",Assert.Single(InventoryScan.Scan("game",0,"save",new[]{observed},_=>null).Issues).Code);
        Assert.NotNull(InventoryScan.Scan("game",0,"save",new[]{observed with {Binding=null}},_=>null).Snapshot);
    }
}
