using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit;

public sealed class OutsideTheCheckoutTests
{
    [Fact]
    public void TheTestProcess_WorksOutsideTheCheckout()
    {
        var checkout = RepositoryFiles.Root() + Path.DirectorySeparatorChar;

        (Directory.GetCurrentDirectory() + Path.DirectorySeparatorChar).Should().NotStartWith(checkout);
    }

    [Fact]
    public async Task AGitCommandStartedWithoutAWorkingDirectory_FindsNoRepository()
    {
        var result = await new BoundedRunner().RunAsync("git", ["rev-parse", "--show-toplevel"], "", TestContext.Current.CancellationToken);

        result.ExitCode.Should().NotBe(0);
        result.StandardError.Should().Contain("not a git repository");
    }
}
