using Anichron.Core.Domain;
using Anichron.Testing.Data;

namespace Anichron.Core.Tests.Unit.Data;

public sealed class UnitOfWorkTests
{
    [Fact]
    public void DiscardTracked_ForgetsEveryTrackedChange()
    {
        using var db = AnichronDbContexts.InMemory();
        db.Users.Add(new User { Id = Guid.NewGuid(), Username = "mira", Email = "mira@example.com" });

        db.DiscardTracked();

        db.ChangeTracker.Entries().Should().BeEmpty();
    }
}
