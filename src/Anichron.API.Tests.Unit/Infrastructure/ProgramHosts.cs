namespace Anichron.API.Tests.Unit.Infrastructure;

/// <summary>The tests that start the real <c>Program</c>, one at a time: each start rewrites the same <c>app.ini</c>.</summary>
[CollectionDefinition(Name)]
public sealed class ProgramHosts
{
    public const string Name = "Program hosts";

    private ProgramHosts() { }
}
