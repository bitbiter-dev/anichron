using System.ComponentModel;
using System.Security.Cryptography;
using System.Text;

namespace Anichron.Tools.Verification;

/// <summary>
/// The stack of <c>src/docker-compose.e2e.yml</c> on images built from the checkout, up for one run of a check. The
/// caller holds the checkout's own lock, so whatever already has the stack's name is a leftover.
/// </summary>
/// <param name="root">The checkout.</param>
/// <param name="seams">What the tool runs against.</param>
internal sealed class E2EStack(string root, ToolSeams seams)
{
    private const string docker = "docker";
    private const string logs = "src/Anichron.UI/test-results/stack.log";

    private readonly string name = NameOf(root);

    private string ApiImage => $"anichron-api:{name}";

    private string WorkerImage => $"anichron-worker:{name}";

    private Dictionary<string, string> Names => new()
    {
        ["COMPOSE_PROJECT_NAME"] = name,
        ["E2E_API_IMAGE"] = ApiImage,
        ["E2E_WORKER_IMAGE"] = WorkerImage,
        ["E2E_PORT"] = "0",
    };

    /// <summary>The compose project and image tag of a checkout.</summary>
    /// <param name="checkout">Its real path.</param>
    public static string NameOf(string checkout)
        => $"anichron-e2e-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(checkout)))[..12]}";

    /// <summary>
    /// Builds the images, starts the stack, runs <paramref name="command"/> and removes both, however it ends. Returns
    /// the exit code of the first step that failed.
    /// </summary>
    /// <param name="command">Runs the check with the variables that lead it to the stack.</param>
    /// <param name="ct">A signal; the removal outlasts it.</param>
    public async Task<int> RunAsync(Func<IReadOnlyDictionary<string, string>, CancellationToken, Task<int>> command, CancellationToken ct)
    {
        var cleared = await RemoveAsync($"clearing what an earlier run left of {name}", ct);
        if (cleared != 0)
            return cleared;

        int exitCode;
        var removed = 0;
        try
        {
            exitCode = await BuildAndRunAsync(command, ct);
        }
        finally
        {
            removed = await RemoveAsync($"removing the stack {name}", CancellationToken.None);
        }

        return exitCode == 0 ? removed : exitCode;
    }

    private async Task<int> BuildAndRunAsync(Func<IReadOnlyDictionary<string, string>, CancellationToken, Task<int>> command, CancellationToken ct)
    {
        foreach (var (image, dockerfile) in new[] { (ApiImage, "src/Anichron.API/Dockerfile"), (WorkerImage, "src/Anichron.Worker/Dockerfile") })
        {
            var built = await StepAsync($"building {image}", ["build", "-f", dockerfile, "-t", image, "src"], ct);
            if (built != 0)
                return built;
        }

        var exitCode = await StartAndRunAsync(command, ct);
        if (exitCode != 0)
            await SaveLogsAsync(ct);
        return exitCode;
    }

    private async Task<int> StartAndRunAsync(Func<IReadOnlyDictionary<string, string>, CancellationToken, Task<int>> command, CancellationToken ct)
    {
        var started = await StepAsync($"starting the stack {name}", Compose("up", "--detach", "--wait", "--quiet-pull"), ct);
        if (started != 0)
            return started;

        var published = await seams.Runner.RunAsync(docker, Compose("port", "anichron-tls", "8443"), root, ct);
        if (published.ExitCode != 0)
            return await FailedAsync("reading the stack's address", published.ExitCode, published.StandardError);

        var address = $"https://localhost:{published.StandardOutput.TrimEnd().Split(':')[^1]}";
        await SayAsync($"running on {address}");
        return await command(new Dictionary<string, string>(Names) { ["E2E_BASE_URL"] = address }, ct);
    }

    private async Task SaveLogsAsync(CancellationToken ct)
    {
        var file = Path.Combine(root, logs);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await using (var output = File.CreateText(file))
            await DockerAsync(Compose("logs", "--no-color"), output, ct);
        await SayAsync($"the stack's logs are in {logs}");
    }

    /// <summary>Removes the stack, its volumes and its images; what is not there counts as removed.</summary>
    /// <param name="what">What the run says it does.</param>
    /// <param name="ct">A signal.</param>
    private async Task<int> RemoveAsync(string what, CancellationToken ct)
    {
        var stack = await StepAsync(what, Compose("down", "--volumes", "--remove-orphans", "--timeout", "0"), ct);
        string[] images = [ApiImage, WorkerImage];
        await using var output = new StringWriter();
        var untagged = await DockerAsync(["image", "rm", "--force", .. images], output, ct);
        if (untagged != 0)
            await FailedAsync($"removing {string.Join(" and ", images)}", untagged, output.ToString());
        return stack == 0 ? untagged : stack;
    }

    private string[] Compose(params string[] arguments) => ["compose", "--project-name", name, "-f", "src/docker-compose.e2e.yml", .. arguments];

    private async Task<int> StepAsync(string what, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        await SayAsync(what);
        await using var output = new StringWriter();
        var exitCode = await DockerAsync(arguments, output, ct);
        return exitCode == 0 ? 0 : await FailedAsync(what, exitCode, output.ToString());
    }

    /// <summary>Runs docker until it ends by itself, so that nothing is still being made once a removal starts.</summary>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="output">Where its output goes.</param>
    /// <param name="ct">Asks it to stop.</param>
    private async Task<int> DockerAsync(IReadOnlyList<string> arguments, TextWriter output, CancellationToken ct)
    {
        try
        {
            return await seams.Runner.RunUntilItStopsAsync(docker, arguments, root, Names, output, ct);
        }
        catch (Win32Exception error)
        {
            await output.WriteLineAsync($"cannot start {docker}: {error.Message}".AsMemory(), CancellationToken.None);
            return CheckRunner.NotStarted;
        }
    }

    private async Task<int> FailedAsync(string what, int exitCode, string output)
    {
        await SayAsync($"{what} failed, exit {exitCode}:\n{output.TrimEnd()}");
        return exitCode;
    }

    private Task SayAsync(string line) => seams.Say.WriteLineAsync(line);
}
