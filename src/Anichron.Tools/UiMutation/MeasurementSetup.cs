namespace Anichron.Tools.UiMutation;

/// <summary>
/// The measurement setup, what can change a mutant's result beyond the code and its tests: the UI's StrykerJS and
/// Vitest configuration, its patches and plugins, and the resolved versions of its test toolchain.
/// </summary>
/// <param name="repository">The checkout.</param>
internal sealed class MeasurementSetup(IRepository repository)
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
    public static IReadOnlyList<string> Toolchain => ["@stryker-mutator/*", "@testing-library/*", "jsdom", "msw", "vitest"];

    /// <summary>The setup's files, then the lockfile with the toolchain's packages.</summary>
    public static IReadOnlyList<string> Describe() => [.. Files, $"{Lockfile}: {string.Join(' ', Toolchain)}"];

    /// <summary>The fingerprint of <paramref name="commit"/>'s setup.</summary>
    /// <param name="commit">The commit.</param>
    public async Task<string> FingerprintAsync(string commit)
        => await repository.FingerprintAsync(commit, Files, Versions(await repository.ShowAsync(commit, Lockfile)));

    /// <summary>Whether the setup differs between <paramref name="from"/> and <paramref name="to"/>, or cannot be compared.</summary>
    /// <param name="from">The older commit.</param>
    /// <param name="to">The newer commit.</param>
    public async Task<bool> DiffersAsync(string from, string to)
        => await repository.DiffersAsync(from, to, Files)
            || !Versions(await repository.ShowAsync(from, Lockfile)).SequenceEqual(Versions(await repository.ShowAsync(to, Lockfile)));

    /// <summary>
    /// What of the setup the working tree changed since <paramref name="commit"/>, relative to the root: the changed
    /// files, then the lockfile when a toolchain version moved.
    /// </summary>
    /// <param name="commit">The commit.</param>
    public async Task<IReadOnlyList<string>> DriftAsync(string commit)
        => [.. await repository.ChangedSinceAsync(commit, Files), .. await ToolchainMovedAsync(commit) ? [Lockfile] : Array.Empty<string>()];

    /// <summary>Whether the working tree or index changes the setup.</summary>
    public async Task<bool> IsDirtyAsync() => await repository.IsDirtyAsync(Files) || await ToolchainMovedAsync("HEAD");

    /// <summary>The toolchain's resolved <c>name@version</c>s in <paramref name="lockfile"/>, sorted.</summary>
    /// <param name="lockfile">The lockfile's text, or <c>null</c> when there is none.</param>
    public static IReadOnlyList<string> Versions(string? lockfile)
        => [.. (lockfile ?? "").Split('\n')
            .Where(line => line.EndsWith(':'))
            .Select(line => line.Trim().TrimEnd(':').Trim('\'').Split('(')[0])
            .Where(IsToolchain)
            .Distinct()
            .Order(StringComparer.Ordinal)];

    private static bool IsToolchain(string entry)
    {
        var name = entry[..Math.Max(entry.LastIndexOf('@'), 0)];
        return Toolchain.Any(package => package.EndsWith('*') ? name.StartsWith(package[..^1], StringComparison.Ordinal) : name == package);
    }

    private async Task<bool> ToolchainMovedAsync(string commit)
    {
        var lockfile = Path.Combine(await repository.RootAsync(), Lockfile);
        var working = File.Exists(lockfile) ? await File.ReadAllTextAsync(lockfile) : null;
        return !Versions(await repository.ShowAsync(commit, Lockfile)).SequenceEqual(Versions(working));
    }
}
