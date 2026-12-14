using StardewGenetics.Core.Api;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class ResourceSessionTests
{
    [Fact]
    public void ExtensionDataIsOwnerAndSaveScoped()
    {
        var core=new GeneticsCore();
        var save=core.CreateSave("a");
        Assert.True(save.Extensions.TryWrite("pack.a","key",1,"a",0));
        Assert.True(save.Extensions.TryWrite("pack.b","key",1,"b",0));
        var session=new ResourceSession(save,(owner,kind,id)=>id!="denied");
        var a=session.ForOwner("pack.a");
        var b=session.ForOwner("pack.b");
        Assert.Equal("a",a.ReadExtensionData("key")!.Payload);
        Assert.Equal("b",b.ReadExtensionData("key")!.Payload);
        Assert.Null(a.FindMaterial("missing"));
        Assert.Empty(a.GetHistory("missing"));
        Assert.Null(a.FindLineage("missing"));
        Assert.Empty(a.GetAncestors("missing"));
        Assert.Throws<UnauthorizedAccessException>(()=>a.FindMaterial("denied"));
        var other=new ResourceSession(core.CreateSave("b"),(_,_,_)=>true);
        Assert.Null(other.ForOwner("pack.a").ReadExtensionData("key"));
        session.Close();
        Assert.Throws<InvalidOperationException>(()=>a.ReadExtensionData("key"));
    }
}
