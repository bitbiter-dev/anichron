namespace Anichron.Tools.Reports;

/// <summary>The checkout the tool runs in.</summary>
internal interface ICheckout
{
    /// <summary>Its top level.</summary>
    /// <param name="ct">A signal.</param>
    /// <exception cref="GitException">It runs in none.</exception>
    Task<string> TopLevelAsync(CancellationToken ct);
}
