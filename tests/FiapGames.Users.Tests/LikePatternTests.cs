using FiapGames.Shared.Infrastructure;

namespace FiapGames.Users.Tests;

public class LikePatternTests
{
    [Theory]
    [InlineData("hollow", "hollow")]
    [InlineData("100%", "100\\%")]
    [InlineData("a_b", "a\\_b")]
    [InlineData("%", "\\%")]
    [InlineData("\\", "\\\\")]
    [InlineData("\\%_", "\\\\\\%\\_")]
    public void Escape_MakesTheWildcardsLiteral(string input, string expected) =>
        Assert.Equal(expected, LikePattern.Escape(input));

    [Fact]
    public void TheEscapeCharacterIsABackslash() => Assert.Equal("\\", LikePattern.EscapeCharacter);
}
