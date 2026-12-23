using Anichron.API.Security;

namespace Anichron.API.Tests.Unit.Security;

/// <summary>A hasher whose every reservation is the one given, or that is busy.</summary>
/// <param name="hashing">The reservation each call gets.</param>
internal sealed class FakePasswordHasher(IPasswordHashing hashing) : IPasswordHasher
{
    internal bool Busy { get; set; }

    internal int Reservations { get; private set; }

    public ValueTask<IPasswordHashing> ReserveAsync(CancellationToken ct)
    {
        if (Busy)
            throw new PasswordHashingBusyException();
        Reservations++;
        return ValueTask.FromResult(hashing);
    }
}
