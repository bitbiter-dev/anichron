namespace Anichron.Tools.UiMutation;

/// <summary>
/// The measurement setup, what can change a mutant's result beyond the code and its tests: the UI's StrykerJS and
/// Vitest configuration, its patches and plugins, and the resolved versions of its test toolchain.
/// </summary>
/// <param name="repository">The checkout.</param>
/// <param name="ct">Stops its git calls.</param>
internal sealed class MeasurementSetup(IRepository repository, CancellationToken ct)
{
    /// <summary>The configuration, patches and plugins, relative to the root.</summary>
    public static IReadOnlyList<string> Files
        => [
            $"{UiPaths.UiDirectory}/stryker.config.json",
            $"{UiPaths.UiDirectory}/vite.config.ts",
            $"{UiPaths.UiDirectory}/patches",
            $"{UiPaths.UiDirectory}/stryker",
        ];

    /// <summary>The lockfile the toolchain's versions are resolved in, relative to the root.</summary>
    public static string Lockfile => $"{UiPaths.UiDirectory}/pnpm-lock.yaml";

    /// <summary>The test toolchain's packages; a trailing <c>*</c> takes a whole scope.</summary>
    public static IReadOnlyList<string> Toolchain
        => [
            "@stryker-mutator/*",
            "@testing-library/*",
            "@vitejs/plugin-react",
            "axe-core",
            "babel-plugin-react-compiler",
            "jsdom",
            "msw",
            "vite",
            "vitest",
            "vitest-axe",
        ];

    /// <summary>The setup's files, then the lockfile with the toolchain's packages.</summary>
    public static IReadOnlyList<string> Describe() => [.. Files, $"{Lockfile}: {string.Join(' ', Toolchain)}"];

    /// <summary>The fingerprint of <paramref name="commit"/>'s setup.</summary>
    /// <param name="commit">The commit.</param>
    public async Task<string> FingerprintAsync(string commit)
        => await repository.FingerprintAsync(commit, Files, await VersionsAtAsync(commit), ct);

    /// <summary>Whether the setup differs between <paramref name="from"/> and <paramref name="to"/>, or cannot be compared.</summary>
    /// <param name="from">The older commit.</param>
    /// <param name="to">The newer commit.</param>
    public async Task<bool> DiffersAsync(string from, string to)
        => !await repository.HasCommitAsync(from, ct)
            || !await repository.HasCommitAsync(to, ct)
            || await FingerprintAsync(from) != await FingerprintAsync(to);

    /// <summary>
    /// What of the setup the working tree changed since <paramref name="commit"/>, relative to the root: the changed
    /// files, then the lockfile when a toolchain version moved.
    /// </summary>
    /// <param name="commit">The commit.</param>
    public async Task<IReadOnlyList<string>> DriftAsync(string commit)
        => [.. await repository.ChangedAsync(commit, Files, deleted: true, ct), .. await ToolchainMovedAsync(commit) ? [Lockfile] : Array.Empty<string>()];

    /// <summary>Whether the working tree or index changes the setup.</summary>
    public async Task<bool> IsDirtyAsync() => await repository.IsDirtyAsync(Files, ct) || await ToolchainMovedAsync("HEAD");

    /// <summary>The toolchain's resolved <c>name@version</c>s in <paramref name="lockfile"/>, each patched one also with its patch hash, sorted.</summary>
    /// <param name="lockfile">The lockfile's text, or <c>null</c> when there is none.</param>
    /// <exception cref="ToolStopException">A toolchain package matches nothing in the lockfile.</exception>
    public static IReadOnlyList<string> Versions(string? lockfile)
    {
        if (lockfile is null)
            return [];
        var versions = lockfile.Split('\n')
            .Where(line => line.EndsWith(':'))
            .Select(line => Resolved(line.Trim().TrimEnd(':').Trim('\'')))
            .Where(entry => Toolchain.Any(package => Matches(package, entry)))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToList();
        var unmatched = Toolchain.Where(package => !versions.Exists(entry => Matches(package, entry))).ToList();
        return unmatched.Count == 0
            ? versions
            : throw new ToolStopException($"{Lockfile} resolves no {string.Join(' ', unmatched)}; cannot read the toolchain's versions");
    }

    private static string Resolved(string key)
    {
        var parts = key.Split('(');
        return parts.Length > 1 && parts[1].StartsWith("patch_hash=", StringComparison.Ordinal) ? $"{parts[0]}({parts[1]}" : parts[0];
    }

    private static bool Matches(string package, string entry)
    {
        var name = entry[..Math.Max(entry.LastIndexOf('@'), 0)];
        return package.EndsWith('*') ? name.StartsWith(package[..^1], StringComparison.Ordinal) : name == package;
    }

    private async Task<bool> ToolchainMovedAsync(string commit)
        => !(await VersionsAtAsync(commit)).SequenceEqual(Versions(await repository.WorkingTextAsync(Lockfile, ct)));

    private async Task<IReadOnlyList<string>> VersionsAtAsync(string commit) => Versions(await repository.ShowAsync(commit, Lockfile, ct));
}
