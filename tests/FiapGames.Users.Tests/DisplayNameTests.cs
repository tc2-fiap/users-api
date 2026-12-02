using FiapGames.Users.Api.Domain;

namespace FiapGames.Users.Tests;

public class DisplayNameTests
{
    [Theory]
    [InlineData("Ana Maria Souza", "Ana S.")]
    [InlineData("Ana Souza", "Ana S.")]
    [InlineData("  ana   souza ", "ana S.")]
    [InlineData("Ana", "Ana")]
    [InlineData("", "Jogador")]
    [InlineData("   ", "Jogador")]
    [InlineData(null, "Jogador")]
    [InlineData("Ana 3", "Ana")]
    public void Mask_KeepsTheFirstNameAndTheInitialOfTheLastOne(string? name, string expected) =>
        Assert.Equal(expected, DisplayName.Mask(name));
}
