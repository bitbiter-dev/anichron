using Anichron.Testing.Files;

namespace Anichron.Tests.Integration;

public sealed class PostgresServerTests
{
    [Fact]
    public void Image_IsThePostgresImageTheComposeFileDeploys()
    {
        var compose = File.ReadAllLines(RepositoryFile.Find("src/docker-compose.yml"));

        compose.Select(line => line.Trim())
            .Should().ContainSingle(line => line.StartsWith("image: postgres:", StringComparison.Ordinal))
            .Which.Should().Be($"image: {PostgresServer.Image}");
    }
}
