namespace Anichron.Tools.Tests.Unit.Land;

/// <summary>Puts the process back in the directory it was in when created, for tests that move it.</summary>
internal sealed class KeptCurrentDirectory : IDisposable
{
    private readonly string before = Directory.GetCurrentDirectory();

    public void Dispose() => Directory.SetCurrentDirectory(before);
}
