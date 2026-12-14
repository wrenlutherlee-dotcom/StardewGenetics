using StardewGenetics.Core.Content;

namespace StardewGenetics.Tests;

public sealed class ContentPackLoaderTests
{
    private static ContentPackSource Pack(string id,string dependencies="[]")=>new(id,
        "{\"FormatVersion\":1,\"OwnerId\":\""+id+"\",\"Version\":\"1.0\",\"Dependencies\":"+dependencies+"}");
    [Fact]
    public void DependenciesAndManifestAreValidated()
    {
        Assert.NotNull(ContentPackLoader.Load(new[]{Pack("b","[\"a\"]"),Pack("a")}).Core);
        Assert.Null(ContentPackLoader.Load(new[]{Pack("b","[\"a\"]")}).Core);
        Assert.Null(ContentPackLoader.Load(new[]{Pack("a","[\"b\"]"),Pack("b","[\"a\"]")}).Core);
        Assert.Null(ContentPackLoader.Load(new[]{Pack("a"),Pack("a")}).Core);
        Assert.Null(ContentPackLoader.Load(new[]{new ContentPackSource("a","{}")}).Core);
    }
}
