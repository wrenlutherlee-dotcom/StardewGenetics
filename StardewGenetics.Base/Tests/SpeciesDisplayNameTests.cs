using StardewGenetics.Core.Api;

namespace StardewGenetics.Base.Tests;

public sealed class SpeciesDisplayNameTests
{
    [Fact]
    public void MissingTranslationUsesLocalizedCropDisplayNameWithStableFallbacks()
    {
        const string autoSpecies="StardewGenetics.Base.species.crop.auto.37260ed71e303655e35b0449c00f99f01dee990b36d4cc13af23d619fc7bcf2e";
        try
        {
            GeneticsBrowserText.ConfigureSpeciesDisplayNameFallback(
                speciesId=>speciesId==autoSpecies?"咬人瓜":null);
            var text=new GeneticsBrowserText(key=>key=="species.unknown"?"未知物种":null);
            Assert.Equal("咬人瓜",text.DisplaySpeciesName(autoSpecies));
            Assert.Equal("咬人瓜",text.SpeciesName(autoSpecies));
            Assert.Equal("未知物种",text.DisplaySpeciesName("Example.StillMissing"));
            Assert.Equal("Example.StillMissing",text.SpeciesName("Example.StillMissing"));

            var translated=new GeneticsBrowserText(key=>key switch
            {
                "species."+autoSpecies=>"本地化物种名",
                "species.unknown"=>"未知物种",
                _=>null
            });
            Assert.Equal("本地化物种名",translated.DisplaySpeciesName(autoSpecies));
            Assert.Equal("本地化物种名",translated.SpeciesName(autoSpecies));
        }
        finally
        {
            GeneticsBrowserText.ConfigureSpeciesDisplayNameFallback(null);
        }
    }

    [Fact]
    public void ResolverUsesExplicitHarvestBindingAndFailsClosedWithoutGameName()
    {
        var (_,catalog)=B2TestSupport.LoadOfficial();
        var requested=new List<string>();
        string? Name(string qualifiedItemId)
        {
            requested.Add(qualifiedItemId);
            return qualifiedItemId switch
            {
                "(O)24"=>"Parsnip Harvest Name",
                "(O)472"=>"Parsnip Seeds Name",
                _=>null
            };
        }
        Assert.Equal("Parsnip Harvest Name",
            SpeciesDisplayNames.Resolve(catalog,BaseOfficialContent.ParsnipSpeciesId,Name));
        Assert.Equal("(O)24",requested[0]);
        Assert.Null(SpeciesDisplayNames.Resolve(catalog,"Example.Unregistered.Species",Name));
        Assert.Null(SpeciesDisplayNames.Resolve(catalog,BaseOfficialContent.ParsnipSpeciesId,_=>null));
        Assert.Null(SpeciesDisplayNames.Resolve(catalog,BaseOfficialContent.ParsnipSpeciesId,
            _=>throw new InvalidOperationException("lookup failed")));
        Assert.Null(SpeciesDisplayNames.Resolve(null,BaseOfficialContent.ParsnipSpeciesId,Name));
    }
}
