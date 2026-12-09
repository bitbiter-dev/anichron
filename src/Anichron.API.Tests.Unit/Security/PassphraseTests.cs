using Anichron.API.Security;

namespace Anichron.API.Tests.Unit.Security;

public sealed class PassphraseTests
{
    [Fact]
    public void Words_IsTheEffLargeListWithoutItsHyphenatedEntries()
    {
        var words = Passphrase.Words();

        Assert.Multiple(() =>
        {
            words.Should().HaveCount(7772).And.OnlyHaveUniqueItems();
            words[0].Should().Be("abacus");
            words[^1].Should().Be("zoom");
            words.Should().OnlyContain(word => word.Length > 0 && word.All(char.IsAsciiLetterLower));
        });
    }

    [Fact]
    public void Generate_ReturnsThreeListedWordsJoinedByHyphens()
    {
        var words = Passphrase.Words();

        var parts = Passphrase.Generate().Split('-');

        parts.Should().HaveCount(3).And.OnlyContain(part => words.Contains(part));
    }
}
