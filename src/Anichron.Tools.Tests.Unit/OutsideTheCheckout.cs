[assembly: AssemblyFixture(typeof(Anichron.Tools.Tests.Unit.OutsideTheCheckout))]

namespace Anichron.Tools.Tests.Unit;

/// <summary>Runs the test process in a new empty temporary directory, outside any git repository.</summary>
internal sealed class OutsideTheCheckout : IDisposable
{
    private readonly DirectoryInfo fence = Directory.CreateTempSubdirectory("tools-tests-");

    public OutsideTheCheckout()
    {
        Directory.SetCurrentDirectory(fence.FullName);
        Environment.SetEnvironmentVariable("GIT_CEILING_DIRECTORIES", fence.Parent?.FullName);
        Environment.SetEnvironmentVariable("GIT_DIR", null);
        Environment.SetEnvironmentVariable("GIT_WORK_TREE", null);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(Path.GetTempPath());
        fence.Delete(recursive: true);
    }
}
