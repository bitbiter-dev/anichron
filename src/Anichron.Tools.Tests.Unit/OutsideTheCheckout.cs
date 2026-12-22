[assembly: AssemblyFixture(typeof(Anichron.Tools.Tests.Unit.OutsideTheCheckout))]

namespace Anichron.Tools.Tests.Unit;

/// <summary>
/// Runs the test process in a new empty temporary directory, where git finds no repository, so a command started
/// without a working directory can neither read nor write the checkout under test.
/// </summary>
public sealed class OutsideTheCheckout : IDisposable
{
    private readonly DirectoryInfo fence = Directory.CreateTempSubdirectory("tools-tests-");

    public OutsideTheCheckout()
    {
        Directory.SetCurrentDirectory(fence.FullName);
        Environment.SetEnvironmentVariable("GIT_CEILING_DIRECTORIES", fence.Parent?.FullName);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(Path.GetTempPath());
        fence.Delete(recursive: true);
    }
}
