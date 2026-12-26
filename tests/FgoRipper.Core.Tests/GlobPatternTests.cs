using FgoRipper.Core.Manifest;
using Xunit;

namespace FgoRipper.Core.Tests;

public sealed class GlobPatternTests
{
    [Theory]
    [InlineData("Effect/weapon/*", "Effect/weapon/495", true)]
    [InlineData("Effect/weapon/*", "Effect/weapon/495/usm", true)]
    [InlineData("Effect/weapon/*", "Effect/talk/495", false)]
    [InlineData("Servants/704000", "Servants/704000", true)]
    [InlineData("Servants/704000", "Servants/7040000", false)]
    [InlineData("Effect/weapon/49?", "Effect/weapon/495", true)]
    [InlineData("Effect/weapon/49?", "Effect/weapon/4950", false)]
    [InlineData("*", "anything/at/all", true)]
    public void MatchesLikeAGlob(string pattern, string input, bool expected)
    {
        var matched = GlobPattern.ToRegex(pattern).IsMatch(input);
        Assert.Equal(expected, matched);
    }

    [Fact]
    public void MatchingIsCaseInsensitive()
        => Assert.Matches(GlobPattern.ToRegex("servants/*"), "Servants/704000");

    [Fact]
    public void RegexMetacharactersInThePatternAreLiteral()
        => Assert.Matches(GlobPattern.ToRegex("Effect/a+b"), "Effect/a+b");

    [Fact]
    public void DotIsNotAWildcard()
        => Assert.DoesNotMatch(GlobPattern.ToRegex("Effect.a"), "EffectXa");
}
