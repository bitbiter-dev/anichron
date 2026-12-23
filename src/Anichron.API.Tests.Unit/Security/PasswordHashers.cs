using Anichron.API.Security;

namespace Anichron.API.Tests.Unit.Security;

internal static class PasswordHashers
{
    extension(IPasswordHasher hasher)
    {
        internal async Task<bool> VerifiesAsync(string password, string? storedHash)
        {
            using var hashing = await hasher.ReserveAsync(TestContext.Current.CancellationToken);
            return hashing.Verify(password, storedHash);
        }
    }
}
