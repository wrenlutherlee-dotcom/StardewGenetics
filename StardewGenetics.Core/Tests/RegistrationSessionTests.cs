using StardewGenetics.Core.Api;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class RegistrationSessionTests
{
    [Fact]
    public void OwnerAndCloseAreEnforced()
    {
        var core=new GeneticsCore();
        var session=new RegistrationSession(core);
        var a=session.ForOwner("Author.Pack");
        var b=session.ForOwner("Other.Pack");
        var id=new SchemaReference("Author.Pack.Schema",1);
        var schema=new GenomeSchema(id,new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("L",1,10,new[]{new AlleleSpec("A",1)})});
        Assert.Equal(RegistrationStatus.ForeignNamespace,b.RegisterSchema(schema));
        Assert.Equal(RegistrationStatus.Registered,a.RegisterSchema(schema));
        Assert.Equal(RegistrationStatus.InvalidOrDuplicate,a.RegisterSchema(schema));
        session.Close();
        Assert.Equal(RegistrationStatus.Closed,a.RegisterSchema(schema));
        Assert.Throws<InvalidOperationException>(()=>session.ForOwner("Author.Pack"));
    }
}
