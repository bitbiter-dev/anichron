using Anichron.Testing.Files;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Anichron.Tests.Integration;

public sealed class PostgresServerTests(PostgresServer server)
{
    [Fact]
    public void Image_IsThePostgresImageTheComposeFileDeploys()
    {
        var compose = File.ReadAllLines(RepositoryFile.Find("src/docker-compose.yml"));

        compose.Select(line => line.Trim())
            .Should().ContainSingle(line => line.StartsWith("image: postgres:", StringComparison.Ordinal))
            .Which.Should().Be($"image: {PostgresServer.Image}");
    }

    [Fact]
    public async Task CreateMigratedDatabaseAsync_ConnectsWithoutTheRightToChangeTheSchemaAsync()
    {
        var ct = TestContext.Current.CancellationToken;
        await using var db = PostgresServer.Context(await server.CreateMigratedDatabaseAsync(ct));

        var create = () => db.Database.ExecuteSqlRawAsync("CREATE TABLE \"Smuggled\" (\"Id\" int)", ct);

        (await create.Should().ThrowAsync<PostgresException>())
            .Which.SqlState.Should().Be(PostgresErrorCodes.InsufficientPrivilege);
    }
}
