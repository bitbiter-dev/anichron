namespace Anichron.Tools.Stryker.Runs;

/// <summary>Why a step ended in its initial test run, before it tested a mutant.</summary>
/// <param name="Kind"><see cref="FailedTests"/>, <see cref="TimeLimit"/> or <see cref="ErrorOutsideATest"/>.</param>
/// <param name="Tests">The names of the failed tests.</param>
/// <param name="Seed">The seed its test order was shuffled with.</param>
internal sealed record InitialRunFailure(string Kind, IReadOnlyList<string> Tests, int Seed)
{
    public const string FailedTests = "failed tests";
    public const string TimeLimit = "time limit";
    public const string ErrorOutsideATest = "error outside a test";
}
