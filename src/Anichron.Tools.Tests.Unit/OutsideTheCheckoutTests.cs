using Anichron.Testing.Files;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

public sealed class OutsideTheCheckoutTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void TheTestProcess_WorksOutsideTheCheckout()
    {
        var checkout = Path.GetDirectoryName(RepositoryFile.Find("CLAUDE.md")) + Path.DirectorySeparatorChar;

        (Directory.GetCurrentDirectory() + Path.DirectorySeparatorChar).Should().NotStartWith(checkout);
    }

    [Fact]
    public async Task AGitCommandStartedWithoutAWorkingDirectory_FindsNoRepository()
    {
        await using var runner = new BoundedRunner();
        var result = await runner.RunAsync("git", ["rev-parse", "--show-toplevel"], workingDirectory: "", Ct);

        result.ExitCode.Should().NotBe(0);
        result.StandardError.Should().StartWith("fatal: not a git repository");
    }
}
