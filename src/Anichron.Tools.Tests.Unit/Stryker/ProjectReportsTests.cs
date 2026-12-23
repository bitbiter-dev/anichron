using Anichron.Tools.Stryker;

namespace Anichron.Tools.Tests.Unit.Stryker;

public sealed class ProjectReportsTests
{
    [Fact]
    public void EachRunsArtifact_IsNamedAfterIt()
        => ProjectReports.Artifact("Anichron.Core (changed tests)").Should().Be("mutation-part-Anichron.Core (changed tests)");
}
