using Anichron.Core.Domain;
using Anichron.Testing.Data;
using Anichron.Testing.Files;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata;

namespace Anichron.Core.Tests.Unit.Data;

public sealed class SchemaScriptTests
{
    private static string Normalise(string sql) => sql.ReplaceLineEndings("\n").Trim();

    [Fact]
    public void GenerateCreateScript_MatchesTheCommittedSchema()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var generated = context.Database.GenerateCreateScript();

        Normalise(generated).Should().Be(Normalise(File.ReadAllText(RepositoryFile.Find("docs/schema.sql"))),
            "docs/schema.sql is the authority on the schema; run scripts/derive-db-docs.sh if the model changed on purpose");
    }

    [Fact]
    public void Invites_XminIsAnOptimisticConcurrencyTokenGeneratedByTheDatabase()
    {
        using var context = AnichronDbContexts.NpgsqlModel();

        var xmin = context.Model.FindEntityType(typeof(Invite))!.FindProperty("xmin");

        xmin.Should().NotBeNull();
        xmin.IsConcurrencyToken.Should().BeTrue();
        xmin.ValueGenerated.Should().Be(ValueGenerated.OnAddOrUpdate);
        xmin.GetColumnName().Should().Be("xmin");
    }
}
