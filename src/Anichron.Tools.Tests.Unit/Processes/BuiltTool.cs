namespace Anichron.Tools.Tests.Unit.Processes;

/// <summary>What a test needs that starts the built tool as a process of its own.</summary>
internal static class BuiltTool
{
    /// <summary>Keeps the tools a script starts, which are the mutated build, out of Stryker's coverage (<c>docs/mutation-testing.md</c>).</summary>
    public const string OutsideStryker = "unset STRYKER_COVERAGE_FILE STRYKER_COVERAGE_EPOCH_FILE STRYKER_MUTANT_FILE";
}
