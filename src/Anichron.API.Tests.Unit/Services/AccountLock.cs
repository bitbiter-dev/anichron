using Anichron.Core.Data.Repository;
using Anichron.Core.Domain;

namespace Anichron.API.Tests.Unit.Services;

/// <summary>Stands in for the lock <see cref="IUserRepository.ChangeAccountAsync{T}"/> takes: runs each change on one user and records it.</summary>
internal sealed class AccountLock
{
    private readonly Func<Guid, User?> find;

    private AccountLock(Func<Guid, User?> find) => this.find = find;

    /// <summary>The user ids locked, in order.</summary>
    public List<Guid> Locked { get; } = [];

    /// <summary>The stamps renewed, in order.</summary>
    public List<Guid> Renewals { get; } = [];

    /// <summary>Whether a change is running under the lock.</summary>
    public bool Held { get; private set; }

    /// <summary>How many changes returned, so the lock saved them.</summary>
    public int Saved { get; private set; }

    /// <summary>Makes <paramref name="users"/> run every change with result <typeparamref name="T"/> on <paramref name="user"/>.</summary>
    /// <typeparam name="T">The result of the changes the lock runs.</typeparam>
    /// <param name="users">The substituted repository.</param>
    /// <param name="user">The user each change gets; <see langword="null"/> when gone.</param>
    /// <returns>The lock, to assert on.</returns>
    public static AccountLock On<T>(IUserRepository users, User? user) => On<T>(users, _ => user);

    /// <summary>Makes <paramref name="users"/> run every change with result <typeparamref name="T"/> on the user <paramref name="find"/> gives for the locked id.</summary>
    /// <typeparam name="T">The result of the changes the lock runs.</typeparam>
    /// <param name="users">The substituted repository.</param>
    /// <param name="find">The user a change gets for an id; <see langword="null"/> when gone.</param>
    /// <returns>The lock, to assert on.</returns>
    public static AccountLock On<T>(IUserRepository users, Func<Guid, User?> find) => new AccountLock(find).Serving<T>(users);

    /// <summary>Makes <paramref name="users"/> run the changes with result <typeparamref name="T"/> under this lock too.</summary>
    /// <typeparam name="T">The result of the changes the lock runs.</typeparam>
    /// <param name="users">The substituted repository.</param>
    /// <returns>This lock.</returns>
    public AccountLock Serving<T>(IUserRepository users)
    {
        users.ChangeAccountAsync(Arg.Any<Guid>(), Arg.Any<Func<User?, Action<Guid>, Task<T>>>(), Arg.Any<CancellationToken>())
            .Returns(call => RunAsync(call.ArgAt<Guid>(0), call.ArgAt<Func<User?, Action<Guid>, Task<T>>>(1)));
        return this;
    }

    private async Task<T> RunAsync<T>(Guid userId, Func<User?, Action<Guid>, Task<T>> change)
    {
        var user = find(userId);
        Locked.Add(userId);
        Held = true;
        try
        {
            var result = await change(user, Renewals.Add);
            Saved++;
            return result;
        }
        finally
        {
            Held = false;
        }
    }
}
