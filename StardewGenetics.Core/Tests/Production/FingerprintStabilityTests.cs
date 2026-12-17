using StardewGenetics.Core.Content;
using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Definitions;
using StardewGenetics.Core.Integration;
using StardewGenetics.Core.Runtime;

namespace StardewGenetics.Tests;

public sealed class FingerprintStabilityTests
{
    [Fact]
    public void CanonicalJsonRefactorPreservesFixedContentFingerprint()
    {
        var pack=new GeneticContentPack
        {
            OwnerId="pack.a",Version="1.0",FormatVersion=1,
            Dependencies=new[]{"dep.b","dep.a"}
        };
        Assert.Equal("sg-content-v1:657f4052610d8c0a3975f511940fa9ce47d1bd8b6cef36f8d1239e17ccac34be",
            ContentFingerprint.Compute(new[]{pack}));
    }

    [Fact]
    public void CanonicalJsonRefactorPreservesFixedEffectiveRuleFingerprint()
        =>Assert.Equal("sg-effective-v2:d61cfb0859f4fa2aa3419b444c2f46f3c2e930ef0e724aa1c4550336e977c400",
            FixedRuleFingerprint());

    private static string FixedRuleFingerprint()
    {
        var core=new GeneticsCore();
        var schema=new SchemaReference("pack.schema",1);
        Assert.Empty(core.Definitions.RegisterSchema(new GenomeSchema(schema,
            new[]{new ChromosomeSpec(1,100)},
            new[]{new LocusSpec("A",1,10,new[]{new AlleleSpec("a",0)})})));
        Assert.Empty(core.Definitions.RegisterSpecies(new SpeciesDefinition("pack.plant",schema,2,
            new Dictionary<string,IReadOnlyList<string>>{["A"]=new[]{"a","a"}})));
        Assert.True(core.Bindings.Register(new("game","plant",MaterialRoles.Plant,"pack.plant")));
        core.FreezeRules();
        return core.EffectiveRuleFingerprint!;
    }

    [Fact]
    public void RuntimeRevisionIncludesEffectiveRuleComponentStably()
    {
        string Compute(string rulesFingerprint,bool reverse)
        {
            var components=new[]
            {
                new RuntimeComponent("host","1.0","host-code"),
                new RuntimeComponent("core","1","core-code"),
                new RuntimeComponent("game","1.6","game-api"),
                new RuntimeComponent("rules","1",rulesFingerprint)
            };
            return RuntimeRevision.Compute("content",
                reverse?components.Reverse():components);
        }
        var first=Compute("rules-a",false);
        Assert.Equal(first,Compute("rules-a",true));
        Assert.NotEqual(first,Compute("rules-b",false));
        Assert.Equal(ContentFingerprint.Compute(new[]{new GeneticContentPack{OwnerId="a",Version="1",FormatVersion=1}}),
            ContentFingerprint.Compute(new[]{new GeneticContentPack{OwnerId="a",Version="1",FormatVersion=1}}));
    }

    [Fact]
    public void HandshakeCompatibilityRequiresMatchingRuntimeRevision()
    {
        var expected=new GeneticHandshake(1,"save",RuntimeRevision.Compute("content",
            new[]{new RuntimeComponent("rules","1","rules-a")}));
        Assert.True(GeneticHostProtocol.HandshakesMatch(expected,expected with { }));
        Assert.False(GeneticHostProtocol.HandshakesMatch(expected,expected with
        {
            RuntimeRevision=RuntimeRevision.Compute("content",
                new[]{new RuntimeComponent("rules","1","rules-b")})
        }));
    }
}
