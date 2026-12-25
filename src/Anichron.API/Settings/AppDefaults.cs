using System.Diagnostics.CodeAnalysis;

namespace Anichron.API.Settings;

[SuppressMessage("Minor Code Smell", "S1075:URIs should not be hardcoded")]
internal static class AppDefaults
{
    internal static class Pwned
    {
        internal const string Url = "https://api.pwnedpasswords.com/";
        internal const int TimeoutInSeconds = 5;
    }

    internal static class Jwt
    {
        internal const int AccessTokenMinutes = 15;
        internal const int RefreshTokenDays = 60;
    }

    internal static class Password
    {
        internal const int MinLength = 12;
        internal const int MaxLength = 128;
        internal const bool CheckPwned = true;
    }

    internal static class Credential
    {
        internal const int MaxLength = 1024;
    }

    internal static class Username
    {
        internal const int MinLength = 3;
        internal const int MaxLength = 32;
    }

    internal static class Email
    {
        internal const int MaxLength = 256;
    }

    internal static class Argon2
    {
        internal const int Parallelism = 4;
        internal const int Iterations = 3;
        internal const int MemoryKiB = 65_536;
        internal const int SaltLength = 16;
        internal const int HashLength = 32;

        /// <summary>The hashes that run at once, each taking <see cref="MemoryKiB"/>.</summary>
        internal const int ConcurrentHashes = 4;

        /// <summary>The reservations that wait for a hash beyond <see cref="ConcurrentHashes"/>; the next is answered busy.</summary>
        internal const int QueuedHashes = 16;

        internal const int BusyRetryAfterSeconds = 1;
    }

    internal static class RateLimit
    {
        internal static class Sensitive
        {
            internal const int PermitLimit = 10;
            internal const int WindowSeconds = 60;
            internal const int Segments = 6;
        }

        internal static class Refresh
        {
            internal const int PermitLimit = 60;
            internal const int WindowMinutes = 15;
            internal const int Segments = 3;
        }

        internal static class Purges
        {
            internal const int PermitLimit = 30;
            internal const int WindowSeconds = 60;
            internal const int Segments = 6;
        }
    }

    internal static class RequestBody
    {
        internal const int MaxBytes = 64 * 1024;
    }

    internal static class Login
    {
        internal const int FailureFloorMilliseconds = 1_000;
    }

    internal static class Database
    {
        internal const int ConnectTimeoutSeconds = 5;
        internal const int RetryAfterSeconds = 5;
    }

    internal static class Startup
    {
        internal const int MaxDbRetryAttempts = 10;
        internal const int DbRetryDelaySeconds = 5;
        internal const string AdminDefaultUsername = "admin";
        internal const string AdminDefaultMail = "admin@localhost";
    }
}
