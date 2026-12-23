using System.Security.Cryptography;
using System.Text;

namespace Anichron.Infrastructure.Data;

/// <summary>
/// The SCRAM-SHA-256 verifier PostgreSQL stores for a password. A role statement that carries it leaves no password in
/// the server's log.
/// </summary>
public static class ScramVerifier
{
    private const int defaultIterations = 100_000;
    private const int saltLength = 16;

    /// <summary>A verifier with a new salt.</summary>
    /// <param name="password">The password, normalised as Npgsql does when it signs in.</param>
    public static string Of(string password) => Of(password, RandomNumberGenerator.GetBytes(saltLength), defaultIterations);

    internal static string Of(string password, byte[] salt, int iterations)
    {
        var salted = Rfc2898DeriveBytes.Pbkdf2(
            password.Normalize(NormalizationForm.FormKC), salt, iterations, HashAlgorithmName.SHA256, SHA256.HashSizeInBytes);
        var storedKey = SHA256.HashData(HMACSHA256.HashData(salted, "Client Key"u8));
        var serverKey = HMACSHA256.HashData(salted, "Server Key"u8);
        return $"SCRAM-SHA-256${iterations}:{Convert.ToBase64String(salt)}"
            + $"${Convert.ToBase64String(storedKey)}:{Convert.ToBase64String(serverKey)}";
    }
}
