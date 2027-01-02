using Anichron.Tools.Processes;
using Anichron.Tools.Terminal;
using System.Text.Json;

namespace Anichron.Tools.Releasing;

/// <summary><see cref="IReleaseScripts"/> on the checkout's <c>scripts/</c>.</summary>
/// <param name="runner">Runs them.</param>
/// <param name="root">The checkout's root.</param>
/// <param name="output">Where the output the maintainer sees goes.</param>
/// <param name="ink">Whether a script colours what it shows.</param>
internal sealed class ReleaseScripts(IProcessRunner runner, string root, TextWriter output, Ink ink) : IReleaseScripts
{
    public async Task<ImagesAnswer> ImagesAsync(string commit, string? version, CancellationToken ct)
    {
        string[] free = version is null ? [] : ["--version", version];
        var result = await runner.RunAsync(Script("release-images.sh"), [.. free, commit], root, ct);
        if (result.ExitCode != 0)
            return new ImagesAnswer(null, result.StandardError.TrimEnd());
        var images = result.StandardOutput.TrimEnd().Split('\n').Select(line => line.Split('\t')).ToList();
        return new ImagesAnswer(new PublishedImages(images[0][1], string.Join(", ", images.Select(image => $"{image[0]}@{image[2]}"))), "");
    }

    public async Task<IReadOnlyList<FloorReport>> FloorAsync(CancellationToken ct)
    {
        var result = await runner.RunAsync(Script("hands-on.sh"), ["floor"], root, ct);
        return result.ExitCode == 0
            ? JsonSerializer.Deserialize<List<FloorReport>>(result.StandardOutput, JsonSerializerOptions.Web)!
            : throw new ToolStopException($"scripts/hands-on.sh floor failed: {result.StandardError.TrimEnd()}");
    }

    public async Task<string?> OpenChecksAsync(string commit, CancellationToken ct)
        => await runner.RunAsync(Script("hands-on.sh"), ["status", commit], root, ct) switch
        {
            { ExitCode: 0 } => null,
            { ExitCode: 3 } open => open.StandardOutput,
            var failed => throw new ToolStopException($"scripts/hands-on.sh status failed: {failed.StandardError.TrimEnd()}"),
        };

    public async Task<bool> CheckScenariosAsync(PublishedImages images, CancellationToken ct)
    {
        string Named(string name) => images.Digests.Split(", ").Single(image => image.Contains($"/{name}@", StringComparison.Ordinal));
        return await runner.RunUntilItStopsAsync(Script("testbed.sh"), ["check", Named("anichron-api"), Named("anichron-worker")], root, new Dictionary<string, string>(), output, ct) == 0;
    }

    public Task<bool> StartStackAsync(string imageTag, CancellationToken ct) => ShownAsync("release-stack.sh", ["start", imageTag], ct);

    public Task<bool> StopStackAsync(CancellationToken ct) => ShownAsync("release-stack.sh", ["stop"], ct);

    public Task<bool> IsSignedAsync(string tag, CancellationToken ct) => ShownAsync("release-signature.sh", [tag], ct);

    private async Task<bool> ShownAsync(string script, IReadOnlyList<string> arguments, CancellationToken ct)
        => await runner.StreamAsync("env", [$"ANICHRON_COLOR={(ink.IsOn ? "1" : "")}", Script(script), .. arguments], root, output, ct) == 0;

    private string Script(string name) => Path.Combine(root, "scripts", name);
}
