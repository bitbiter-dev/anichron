using Anichron.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Anichron.API.Services;

internal static class Reapply
{
    /// <summary>Runs <paramref name="attempt"/> again on freshly loaded state when its save lost to a concurrent change.</summary>
    /// <typeparam name="T">The attempt's result.</typeparam>
    /// <param name="unitOfWork">Forgets the stale state between the attempts.</param>
    /// <param name="attempt">Loads, changes and saves; its change must be an absolute set, so applying it twice is applying it once.</param>
    internal static async Task<T> OnceAsync<T>(IUnitOfWork unitOfWork, Func<Task<T>> attempt)
    {
        try
        {
            return await attempt();
        }
        catch (DbUpdateConcurrencyException)
        {
            unitOfWork.DiscardTracked();
            return await attempt();
        }
    }
}
