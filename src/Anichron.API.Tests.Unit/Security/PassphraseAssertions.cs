using Anichron.API.Security;

namespace Anichron.API.Tests.Unit.Security;

internal static class PassphraseAssertions
{
    public static void ShouldBeThreeListedWords(this string passphrase)
        => passphrase.Split('-').Should().HaveCount(3).And.OnlyContain(word => Passphrase.Words().Contains(word));
}
