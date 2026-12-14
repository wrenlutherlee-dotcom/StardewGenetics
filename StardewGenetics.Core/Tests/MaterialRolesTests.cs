using StardewGenetics.Core.Contracts;
using StardewGenetics.Core.Integration;
namespace StardewGenetics.Tests;
public sealed class MaterialRolesTests
{
    [Theory]
    [InlineData(MaterialRoles.Seed)]
    [InlineData(MaterialRoles.Plant)]
    [InlineData(MaterialRoles.Harvest)]
    [InlineData(MaterialRoles.Vegetative)]
    public void IndividualRoles(string role)=>Assert.Equal(GeneticMaterialKind.Individual,MaterialRoles.ExpectedKind(role));
    [Fact]
    public void GameteAndSporeAreNotInterchangeable()
    {
        Assert.Equal(GeneticMaterialKind.Gamete,MaterialRoles.ExpectedKind(MaterialRoles.Gamete));
        Assert.Null(MaterialRoles.ExpectedKind(MaterialRoles.Spore));
        Assert.Null(MaterialRoles.ExpectedKind(MaterialRoles.Item));
    }
}
