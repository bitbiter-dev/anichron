[assembly: AssemblyFixture(typeof(Anichron.Tools.Tests.Unit.OutsideTheCheckout))]

namespace Anichron.Tools.Tests.Unit;

/// <summary>Runs the test process in a new empty temporary directory, outside any git repository.</summary>
internal sealed class OutsideTheCheckout : IDisposable
{
    private readonly ScratchDirectory fence = new(Path.GetTempPath(), "tools-tests-");

    public OutsideTheCheckout()
    {
        Directory.SetCurrentDirectory(fence.Path);
        Environment.SetEnvironmentVariable("GIT_CEILING_DIRECTORIES", Path.GetDirectoryName(fence.Path));
        Environment.SetEnvironmentVariable("GIT_DIR", null);
        Environment.SetEnvironmentVariable("GIT_WORK_TREE", null);
    }

    public void Dispose()
    {
        Directory.SetCurrentDirectory(Path.GetTempPath());
        fence.Dispose();
    }
}
