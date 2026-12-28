namespace Anichron.Tools.Tests.Unit;

public sealed class ProjectReferencesTests : IDisposable
{
    private readonly ScratchDirectory src = new(Path.GetTempPath(), "references-");

    public ProjectReferencesTests()
    {
        Project("Core");
        Project("Worker", "Core");
        Project("Tools");
        Project("Core.Tests.Unit", "Core");
        Project("Worker.Tests.Unit", "Worker");
        Project("Tools.Tests.Unit", "Tools");
        Project("Tests.Integration", "Worker");
    }

    public void Dispose() => src.Dispose();

    private void Project(string name, params string[] references)
    {
        var folder = Directory.CreateDirectory(Path.Combine(src.Path, name)).FullName;
        File.WriteAllText(
            Path.Combine(folder, $"{name}.csproj"),
            $"<Project><ItemGroup>{string.Concat(references.Select(to => $"<ProjectReference Include=\"..\\{to}\\{to}.csproj\" />"))}</ItemGroup></Project>");
    }

    [Fact]
    public void AProject_IsBuiltFromItselfAndWhatItReferencesDirectlyOrNot()
        => ProjectReferences.BuiltFrom(src.Path, ["Worker.Tests.Unit"]).Should().Equal("Worker.Tests.Unit", "Worker", "Core");

    [Fact]
    public void AFolderWithoutAProject_IsBuiltFromNothing()
        => ProjectReferences.BuiltFrom(src.Path, ["Gone", "Tools"]).Should().Equal("Tools");

    [Fact]
    public void AChangedProject_IsTestedByEveryUnitTestProjectBuiltFromIt()
        => ProjectReferences.UnitTestsOf(src.Path, ["Core"]).Should().Equal("Core.Tests.Unit", "Worker.Tests.Unit");

    [Fact]
    public void AChangedTestProject_IsTestedByItself()
        => ProjectReferences.UnitTestsOf(src.Path, ["Tools.Tests.Unit"]).Should().Equal("Tools.Tests.Unit");

    [Fact]
    public void AnIntegrationTestProject_IsNoUnitTests()
        => ProjectReferences.UnitTestsOf(src.Path, ["Tests.Integration"]).Should().BeEmpty();
}
