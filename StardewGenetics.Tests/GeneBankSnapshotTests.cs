using StardewGenetics.Persistence;
using Xunit;

namespace StardewGenetics.Tests;

public class GeneBankSnapshotTests
{
    [Fact]
    public void SnapshotPreservesAllMetadataAndQuality()
    {
        var metadata = new Dictionary<string,string>
        {
            ["StardewGenetics.Core/Family1"] = "mixed",
            ["StardewGenetics.Core/FamilyProtected"] = "1",
            ["OtherMod/Custom"] = "原始数据",
            ["StardewGenetics.Core/Genome"] = "{\"alleles\":[1,2]}"
        };
        var original = new GeneBankSnapshot("(O)472", 4, metadata);
        Assert.True(GeneBankSnapshot.TryDecode(original.Encode(), out var restored));
        Assert.Equal(original.QualifiedItemId, restored!.QualifiedItemId);
        Assert.Equal(original.Quality, restored.Quality);
        Assert.Equal(original.Encode(), restored.Encode());
    }

    [Fact]
    public void MetadataOrderDoesNotChangeSnapshot()
    {
        var first = new GeneBankSnapshot("(O)472", 0, new() { ["b"]="2", ["a"]="1" });
        var second = new GeneBankSnapshot("(O)472", 0, new() { ["a"]="1", ["b"]="2" });
        Assert.Equal(first.Encode(), second.Encode());
    }

    [Fact]
    public void ColoredFlowerPreservesTintQualityAndFullMetadata()
    {
        const string old = "{\"QualifiedItemId\":\"(O)591\",\"Quality\":2,\"Metadata\":{\"family\":\"original\"}}";
        Assert.True(GeneBankSnapshot.TryDecode(old, out var legacy));
        Assert.Equal(old, legacy!.Encode());
        Assert.Null(legacy.Tint);

        var original = legacy with { Tint = new(0xff321499, true) };
        Assert.True(GeneBankSnapshot.TryDecode(original.Encode(), out var restored));
        Assert.Equal(original.Tint, restored!.Tint);
        Assert.Equal(2, restored.Quality);
        Assert.Equal("original", restored.Metadata["family"]);
        Assert.Equal(original.Encode(), restored.Encode());
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("{\"QualifiedItemId\":\"(BC)1\",\"Quality\":0,\"Metadata\":{}}")]
    [InlineData("{\"QualifiedItemId\":\"(O)472\",\"Quality\":-1,\"Metadata\":{}}")]
    [InlineData("")]
    [InlineData("{\"QualifiedItemId\":\"(O)472\",\"Metadata\":{}}")]
    [InlineData("{\"QualifiedItemId\":\"(O)472\",\"Quality\":0,\"Quality\":4,\"Metadata\":{}}")]
    [InlineData("{\"QualifiedItemId\":\"(O)472\",\"Quality\":0,\"Metadata\":{\"family\":\"a\",\"family\":\"b\"}}")]
    [InlineData("{\"QualifiedItemId\":\"(O)472\",\"Quality\":0,\"Metadata\":{},\"Metadata\":{}}")]
    [InlineData("{\"QualifiedItemId\":\"(O)472\",\"Quality\":0,\"Metadata\":{\"family\":null}}")]
    [InlineData("{\"QualifiedItemId\":\"(O)472\",\"Quality\":0,\"Metadata\":{},\"FutureState\":1}")]
    [InlineData("{\"QualifiedItemId\":\"(O)591\",\"Quality\":0,\"Metadata\":{},\"Tint\":null}")]
    [InlineData("{\"QualifiedItemId\":\"(O)591\",\"Quality\":0,\"Metadata\":{},\"Tint\":{\"PackedColor\":1}}")]
    public void InvalidSnapshotsAreRejected(string raw)
    {
        Assert.False(GeneBankSnapshot.TryDecode(raw, out var snapshot));
        Assert.Null(snapshot);
    }
}
