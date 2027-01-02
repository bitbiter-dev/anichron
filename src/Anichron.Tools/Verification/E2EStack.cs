using Anichron.Tools.Processes;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Anichron.Tools.Verification;

/// <summary>Runs a check with the variables that lead it to the stack.</summary>
/// <param name="environment">The variables.</param>
/// <param name="ct">A signal.</param>
internal delegate Task<int> OnStack(IReadOnlyDictionary<string, string> environment, CancellationToken ct);

/// <summary>
/// The stack of <c>src/docker-compose.e2e.yml</c> on images built from the checkout, up for one run of a check. The
/// caller holds the checkout's own lock, so whatever already has the stack's name is a leftover. A stack of a
/// checkout that is gone is one too.
/// </summary>
/// <param name="seams">What the tool runs against, its working directory the checkout.</param>
internal sealed class E2EStack(ToolSeams seams)
{
    private const string docker = "docker";
    private const string composeFile = "src/docker-compose.e2e.yml";
    private const string logs = "src/Anichron.UI/test-results/stack.log";
    private const string judge = "scripts/stack-errors.sh";

    private readonly string root = seams.WorkingDirectory;
    private readonly string name = NameOf(seams.WorkingDirectory);

    private string ApiImage => Images(name)[0];

    private string WorkerImage => Images(name)[1];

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
    /// Builds the images, starts the stack, runs <paramref name="command"/>, judges the stack's logs and removes both,
    /// however it ends. Returns the exit code of the first step that failed.
    /// </summary>
    /// <param name="command">Runs the check with the variables that lead it to the stack.</param>
    /// <param name="ct">A signal; the removal outlasts it.</param>
    public async Task<int> RunAsync(OnStack command, CancellationToken ct)
    {
        var cleared = await RemoveAsync($"clearing what an earlier run left of {name}", ct);
        if (cleared != 0)
            return cleared;

        await RemoveStrayStacksAsync(ct);
        ct.ThrowIfCancellationRequested();
        int exitCode;
        var removed = 0;
        try
        {
            exitCode = await BuildAndRunAsync(command, ct);
        }
        finally
        {
            removed = await RemoveAsync($"removing the stack {name}", ct);
        }

        return exitCode == 0 ? removed : exitCode;
    }

    private async Task<int> BuildAndRunAsync(OnStack command, CancellationToken ct)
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

    private async Task<int> StartAndRunAsync(OnStack command, CancellationToken ct)
    {
        var started = await StepAsync($"starting the stack {name}", Compose("up", "--detach", "--wait", "--quiet-pull"), ct);
        if (started != 0)
            return started;

        var published = await seams.Runner.RunAsync(docker, Compose("port", "anichron-tls", "8443"), root, ct);
        if (published.ExitCode != 0)
            return await FailedAsync("reading the stack's address", published.ExitCode, published.StandardError);

        var address = $"https://localhost:{published.StandardOutput.TrimEnd().Split(':')[^1]}";
        await SayAsync($"running on {address}");
        var tested = await command(new Dictionary<string, string>(Names) { ["E2E_BASE_URL"] = address }, ct);
        var judged = await StepAsync("looking for errors in the stack's logs", judge, ["e2e", "-f", composeFile], ct);
        return tested == 0 ? judged : tested;
    }

    private async Task SaveLogsAsync(CancellationToken ct)
    {
        await using var output = new StringWriter();
        var read = await DockerAsync(Compose("logs", "--no-color"), output, ct);
        if (read != 0)
        {
            await FailedAsync("reading the stack's logs", read, output.ToString());
            return;
        }

        var file = Path.Combine(root, logs);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        await File.WriteAllTextAsync(file, output.ToString(), CancellationToken.None);
        await SayAsync($"the stack's logs are in {logs}");
    }

    /// <summary>
    /// Removes the stacks of checkouts that are gone, which no run at their path will clear. One that stays fails nothing.
    /// </summary>
    /// <param name="ct">A signal; a removal outlasts it.</param>
    private async Task RemoveStrayStacksAsync(CancellationToken ct)
    {
        var listed = await seams.Runner.RunAsync(docker, ["compose", "ls", "--all", "--format", "json"], root, ct);
        if (listed.ExitCode != 0)
        {
            await FailedAsync("listing the stacks of other checkouts", listed.ExitCode, listed.StandardError);
            return;
        }

        List<ListedStack?>? stacks;
        try
        {
            stacks = JsonSerializer.Deserialize<List<ListedStack?>>(listed.StandardOutput, ListedJson);
        }
        catch (JsonException e)
        {
            await SayAsync($"cannot read the list of other checkouts' stacks: {e.Message}");
            return;
        }

        foreach (var (stray, file) in (stacks ?? []).OfType<ListedStack>())
        {
            var checkout = file.Replace($"/{composeFile}", "", StringComparison.Ordinal);
            if (stray == NameOf(checkout) && !Directory.Exists(checkout))
                await RemoveOnceAsync($"removing {stray}, whose checkout is gone", stray, []);
        }
    }

    private static JsonSerializerOptions ListedJson => new() { RespectNullableAnnotations = true, RespectRequiredConstructorParameters = true };

    private sealed record ListedStack(string Name, string ConfigFiles);

    /// <summary>
    /// Removes the stack, its volumes and its images; what is not there counts as removed. No signal stops it, but a
    /// terminal sends one to docker too, so a removal that failed under one starts again.
    /// </summary>
    /// <param name="what">What the run says it does.</param>
    /// <param name="ct">The signal.</param>
    private async Task<int> RemoveAsync(string what, CancellationToken ct)
    {
        string[] files = ["-f", composeFile];
        var exitCode = await RemoveOnceAsync(what, name, files);
        return exitCode != 0 && ct.IsCancellationRequested ? await RemoveOnceAsync($"{what} again", name, files) : exitCode;
    }

    private async Task<int> RemoveOnceAsync(string what, string project, string[] files)
    {
        var stack = await StepAsync(
            what, ["compose", "--project-name", project, .. files, "down", "--volumes", "--remove-orphans", "--timeout", "0"], CancellationToken.None);
        var images = Images(project);
        await using var output = new StringWriter();
        var untagged = await DockerAsync(["image", "rm", "--force", .. images], output, CancellationToken.None);
        if (untagged != 0)
            await FailedAsync($"removing {string.Join(" and ", images)}", untagged, output.ToString());
        return stack == 0 ? untagged : stack;
    }

    private string[] Compose(params string[] arguments) => ["compose", "--project-name", name, "-f", composeFile, .. arguments];

    private Task<int> StepAsync(string what, IReadOnlyList<string> arguments, CancellationToken ct) => StepAsync(what, docker, arguments, ct);

    private async Task<int> StepAsync(string what, string program, IReadOnlyList<string> arguments, CancellationToken ct)
    {
        await SayAsync(what);
        await using var output = new StringWriter();
        var exitCode = await ProgramAsync(program, arguments, output, ct);
        return exitCode == 0 ? 0 : await FailedAsync(what, exitCode, output.ToString());
    }

    private Task<int> DockerAsync(IReadOnlyList<string> arguments, TextWriter output, CancellationToken ct) => ProgramAsync(docker, arguments, output, ct);

    /// <summary>Runs a program until it ends by itself, so that nothing is still being made once a removal starts.</summary>
    /// <param name="program">The program.</param>
    /// <param name="arguments">Its arguments.</param>
    /// <param name="output">Where its output goes.</param>
    /// <param name="ct">Asks it to stop.</param>
    private Task<int> ProgramAsync(string program, IReadOnlyList<string> arguments, TextWriter output, CancellationToken ct)
        => CommandStart.RunAsync(program, output, () => seams.Runner.RunUntilItStopsAsync(program, arguments, root, Names, output, ct));

    private async Task<int> FailedAsync(string what, int exitCode, string output)
    {
        await SayAsync($"{what} failed, exit {exitCode}:\n{output.TrimEnd()}");
        return exitCode;
    }

    private Task SayAsync(string line) => seams.Say.WriteLineAsync(line);

    private static string[] Images(string project) => [$"anichron-api:{project}", $"anichron-worker:{project}"];
}
