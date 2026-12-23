namespace Anichron.Tools.Reports;

/// <summary><see cref="ICheckout"/> on the shared <see cref="GitCli"/>.</summary>
/// <param name="git">The checkout's git.</param>
internal sealed class CheckoutPort(GitCli git) : ICheckout
{
    public Task<string> TopLevelAsync(CancellationToken ct) => git.TopLevelAsync(ct);
}
