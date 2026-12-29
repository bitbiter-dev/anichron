using Anichron.Tools.Terminal;
using System.Text;

namespace Anichron.Tools.HandsOn;

/// <summary>Runs testbed commands where the maintainer sees them, each after the line that runs it.</summary>
/// <param name="testbed">The running testbed.</param>
/// <param name="prompts">Says the line.</param>
/// <param name="output">Where a command's output goes.</param>
internal sealed class TestbedCommands(ITestbed testbed, Prompts prompts, TextWriter output)
{
    public Task<bool> RunAsync(IReadOnlyList<string> command, CancellationToken ct) => RunAsync(command, new StringBuilder(), ct);

    /// <summary>Runs one command; whether it succeeded.</summary>
    /// <param name="command">The command and its arguments.</param>
    /// <param name="log">Gains the line and the output.</param>
    /// <param name="ct">A signal.</param>
    public async Task<bool> RunAsync(IReadOnlyList<string> command, StringBuilder log, CancellationToken ct)
    {
        var line = $"$ scripts/testbed.sh {string.Join(' ', command)}\n";
        await prompts.SayAsync($"  {line}");
        log.Append(line);
        await using var logged = new StringWriter(log);
        await using var both = new TeeWriter(output, logged);
        return await testbed.RunAsync(command, both, ct);
    }

    /// <summary>What the testbed says of its cases, to show later; empty without one.</summary>
    /// <param name="cases">Their ids.</param>
    /// <param name="ct">A signal.</param>
    public async Task<string> LinksAsync(IReadOnlyList<string> cases, CancellationToken ct)
    {
        await using var links = new StringWriter();
        if (cases.Count > 0)
            await testbed.RunAsync(["links", .. cases], links, ct);
        return links.ToString();
    }
}
