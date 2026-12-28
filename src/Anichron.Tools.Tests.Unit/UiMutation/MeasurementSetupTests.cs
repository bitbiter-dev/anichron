using Anichron.Testing.Files;
using Anichron.Tools.Tests.Unit.Processes;
using Anichron.Tools.UiMutation;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>A real repository whose <c>first</c> commit holds the UI's setup, its manifest and a two-document lockfile.</summary>
public sealed class MeasurementSetupTests : IAsyncLifetime
{
    private const string Lockfile = """
        ---
        lockfileVersion: '9.0'

        importers:

          .:
            packageManagerDependencies:
              pnpm:
                specifier: 12.29.0
                version: 12.29.0

        packages:

          '@pnpm/exe@12.29.0':
            resolution: {integrity: sha512-a}

        ---
        lockfileVersion: '9.0'

        patchedDependencies:
          '@stryker-mutator/vitest-runner@10.1.1': 80facb92

        importers:

          .:
            dependencies:
              react:
                specifier: 19.2.0
                version: 19.2.0
            devDependencies:
              '@testing-library/dom':
                specifier: 10.4.2
                version: 10.4.2
              vitest:
                specifier: 5.1.2
                version: 5.1.2(@types/node@25.0.0)(jsdom@31.1.0)

        packages:

          '@stryker-mutator/vitest-runner@10.1.1':
            resolution: {integrity: sha512-b}

          '@testing-library/dom@10.4.2':
            resolution: {integrity: sha512-c}

          '@testing-library/react@16.3.3':
            resolution: {integrity: sha512-l}

          '@types/node@25.0.0':
            resolution: {integrity: sha512-d}

          '@vitejs/plugin-react-swc@4.0.0':
            resolution: {integrity: sha512-m}

          '@vitejs/plugin-react@6.3.1':
            resolution: {integrity: sha512-n}

          '@vitest/runner@5.1.2':
            resolution: {integrity: sha512-e}

          axe-core@4.14.1:
            resolution: {integrity: sha512-o}

          babel-plugin-react-compiler@1.0.0:
            resolution: {integrity: sha512-p}

          jsdom@31.1.0:
            resolution: {integrity: sha512-f}

          ms@2.1.3:
            resolution: {integrity: sha512-k}

          msw@3.0.10:
            resolution: {integrity: sha512-g}

          msw@2.7.0:
            resolution: {integrity: sha512-h}

          react@19.2.0:
            resolution: {integrity: sha512-i}

          vite-node@5.1.2:
            resolution: {integrity: sha512-q}

          vite@8.4.2:
            resolution: {integrity: sha512-r}

          vitest-axe@0.1.0:
            resolution: {integrity: sha512-s}

          vitest@5.1.2:
            resolution: {integrity: sha512-j}

        snapshots:

          '@stryker-mutator/vitest-runner@10.1.1(patch_hash=80facb92)(vitest@5.1.2)':
            dependencies:
              '@stryker-mutator/api': 10.1.1

          '@testing-library/react@16.3.3(react@19.2.0)':
            dependencies:
              react: 19.2.0

          msw@3.0.10(typescript@6.0.2):
            dependencies:
              typescript: 6.0.2

          vitest@5.1.2(@types/node@25.0.0)(jsdom@31.1.0):
            dependencies:
              msw: 3.0.10(@types/node@25.0.0)

        """;

    private readonly ScratchDirectory root = new();
    private readonly BoundedRunner runner = new();
    private MeasurementSetup setup = null!;
    private string first = "";

    private string Repo => Path.Combine(root.Path, "repo");

    public async ValueTask InitializeAsync()
    {
        Directory.CreateDirectory(Repo);
        await GitAsync("init", "-q", "-b", "master");
        await GitAsync("config", "user.name", "mira");
        await GitAsync("config", "user.email", "mira@example.org");
        await GitAsync("config", "commit.gpgsign", "false");
        await GitAsync("config", "maintenance.auto", "false");
        Write("stryker.config.json", "{}\n");
        Write("vite.config.ts", "export {};\n");
        Write("patches/a.patch", "patch\n");
        Write("stryker/static-leaks.ts", "export {};\n");
        Write("package.json", "{}\n");
        Write("pnpm-lock.yaml", Lockfile);
        first = await CommitAsync();
        setup = new MeasurementSetup(new RepositoryPort(new GitCli(runner, Repo, TextWriter.Null)), CancellationToken.None);
    }

    public async ValueTask DisposeAsync()
    {
        await runner.DisposeAsync();
        root.Dispose();
    }

    [Fact]
    public void TheVersions_AreTheToolchainsResolvedPackagesInEveryDocumentWithoutPeersOnce()
        => MeasurementSetup.Versions(Lockfile).Should().Equal(
            "@stryker-mutator/vitest-runner@10.1.1",
            "@stryker-mutator/vitest-runner@10.1.1(patch_hash=80facb92)",
            "@testing-library/dom@10.4.2",
            "@testing-library/react@16.3.3",
            "@vitejs/plugin-react@6.3.1",
            "axe-core@4.14.1",
            "babel-plugin-react-compiler@1.0.0",
            "jsdom@31.1.0",
            "msw@2.7.0",
            "msw@3.0.10",
            "vite@8.4.2",
            "vitest-axe@0.1.0",
            "vitest@5.1.2");

    [Fact]
    public void APackageTheLockfileLacks_IsRefused()
        => FluentActions.Invoking(() => MeasurementSetup.Versions(Lockfile.Replace("vitest-axe@0.1.0:\n", "", StringComparison.Ordinal)))
            .Should().Throw<ToolStopException>()
            .WithMessage("src/Anichron.UI/pnpm-lock.yaml resolves no vitest-axe; cannot read the toolchain's versions");

    [Fact]
    public void AScopeTheLockfileLacks_IsRefused()
    {
        var lockfile = Lockfile
            .Replace("'@testing-library/dom@10.4.2':\n", "", StringComparison.Ordinal)
            .Replace("'@testing-library/react@16.3.3':\n", "", StringComparison.Ordinal)
            .Replace("'@testing-library/react@16.3.3(react@19.2.0)':\n", "", StringComparison.Ordinal);

        FluentActions.Invoking(() => MeasurementSetup.Versions(lockfile)).Should().Throw<ToolStopException>()
            .WithMessage("src/Anichron.UI/pnpm-lock.yaml resolves no @testing-library/*; cannot read the toolchain's versions");
    }

    [Fact]
    public void ALockfileWhoseKeysTakeAnotherShape_IsRefusedNamingEveryPackage()
    {
        const string slashed = """
            lockfileVersion: 5.4

            packages:

              /@stryker-mutator/core/10.1.1:
                resolution: {integrity: sha512-a}

              /vitest/5.1.2:
                resolution: {integrity: sha512-b}

            """;

        FluentActions.Invoking(() => MeasurementSetup.Versions(slashed)).Should().Throw<ToolStopException>().WithMessage(
            $"src/Anichron.UI/pnpm-lock.yaml resolves no {string.Join(' ', MeasurementSetup.Toolchain)}; cannot read the toolchain's versions");
    }

    [Fact]
    public async Task TheRepositorysLockfile_ResolvesTheWholeToolchain()
        => MeasurementSetup.Versions(await File.ReadAllTextAsync(RepositoryFile.Find(MeasurementSetup.Lockfile), TestContext.Current.CancellationToken))
            .Should().NotBeEmpty();

    [Fact]
    public void NoLockfile_HasNoVersions() => MeasurementSetup.Versions(null).Should().BeEmpty();

    [Fact]
    public async Task ALockfileChangeThatMovesNoToolchainVersion_KeepsTheSetup()
    {
        var before = await setup.FingerprintAsync(first);
        Write("package.json", /*lang=json,strict*/ "{\"name\":\"ui\"}\n");
        Write("pnpm-lock.yaml", Lockfile.Replace("19.2.0", "19.3.0", StringComparison.Ordinal).Replace("sha512-d", "sha512-z", StringComparison.Ordinal));
        await CommitAsync();

        (await setup.FingerprintAsync("HEAD")).Should().Be(before);
        (await setup.DiffersAsync(first, "HEAD")).Should().BeFalse();
    }

    [Theory]
    [InlineData("'@stryker-mutator/vitest-runner@10.1.1':\n", "'@stryker-mutator/vitest-runner@10.2.0':\n")]
    [InlineData("(patch_hash=80facb92)(vitest", "(vitest")]
    [InlineData("'@testing-library/dom@10.4.2':\n", "'@testing-library/dom@10.5.0':\n")]
    [InlineData("jsdom@31.1.0:\n", "jsdom@31.2.0:\n")]
    [InlineData("msw@2.7.0:\n", "msw@2.8.0:\n")]
    [InlineData("vitest@5.1.2:\n", "vitest@5.2.0:\n")]
    [InlineData("'@vitejs/plugin-react@6.3.1':\n", "'@vitejs/plugin-react@6.4.0':\n")]
    [InlineData("axe-core@4.14.1:\n", "axe-core@4.15.0:\n")]
    [InlineData("babel-plugin-react-compiler@1.0.0:\n", "babel-plugin-react-compiler@1.1.0:\n")]
    [InlineData("vite@8.4.2:\n", "vite@8.5.0:\n")]
    [InlineData("vitest-axe@0.1.0:\n", "vitest-axe@0.2.0:\n")]
    public async Task AToolchainVersionChange_ChangesTheSetup(string version, string moved)
    {
        var before = await setup.FingerprintAsync(first);
        Write("pnpm-lock.yaml", Lockfile.Replace(version, moved, StringComparison.Ordinal));
        await CommitAsync();

        (await setup.FingerprintAsync("HEAD")).Should().NotBe(before);
        (await setup.DiffersAsync(first, "HEAD")).Should().BeTrue();
    }

    [Theory]
    [InlineData("stryker.config.json")]
    [InlineData("vite.config.ts")]
    [InlineData("patches/a.patch")]
    [InlineData("stryker/static-leaks.ts")]
    public async Task AConfigurationPatchOrPluginChange_ChangesTheSetup(string path)
    {
        var before = await setup.FingerprintAsync(first);
        Write(path, "changed\n");
        await CommitAsync();

        (await setup.FingerprintAsync("HEAD")).Should().NotBe(before);
        (await setup.DiffersAsync(first, "HEAD")).Should().BeTrue();
    }

    [Fact]
    public async Task AnUnknownCommit_Differs()
    {
        (await setup.DiffersAsync("missing", "HEAD")).Should().BeTrue();
        (await setup.DiffersAsync("HEAD", "missing")).Should().BeTrue();
    }

    [Fact]
    public async Task TheDrift_IsTheChangedFilesThenTheLockfileWhenAToolchainVersionMoved()
    {
        Write("pnpm-lock.yaml", Lockfile.Replace("19.2.0", "19.3.0", StringComparison.Ordinal));
        Write("patches/b.patch", "patch\n");
        (await setup.DriftAsync(first)).Should().Equal("src/Anichron.UI/patches/b.patch");

        Write("pnpm-lock.yaml", Lockfile.Replace("jsdom@31.1.0:\n", "jsdom@31.2.0:\n", StringComparison.Ordinal));

        (await setup.DriftAsync(first)).Should().Equal("src/Anichron.UI/patches/b.patch", "src/Anichron.UI/pnpm-lock.yaml");
    }

    [Fact]
    public async Task ADeletedLockfile_MovesTheToolchain()
    {
        File.Delete(Path.Combine(Repo, "src/Anichron.UI/pnpm-lock.yaml"));

        (await setup.DriftAsync(first)).Should().Equal("src/Anichron.UI/pnpm-lock.yaml");
        (await setup.IsDirtyAsync()).Should().BeTrue();
    }

    [Fact]
    public async Task TheSetup_IsDirtyWhenAFileChangesOrAToolchainVersionMoves()
    {
        Write("pnpm-lock.yaml", Lockfile.Replace("19.2.0", "19.3.0", StringComparison.Ordinal));
        (await setup.IsDirtyAsync()).Should().BeFalse();

        Write("pnpm-lock.yaml", Lockfile.Replace("msw@3.0.10:\n", "msw@3.1.0:\n", StringComparison.Ordinal));
        (await setup.IsDirtyAsync()).Should().BeTrue();

        await GitAsync("add", "src/Anichron.UI/pnpm-lock.yaml");
        (await setup.IsDirtyAsync()).Should().BeTrue();

        Write("pnpm-lock.yaml", Lockfile);
        await GitAsync("add", "src/Anichron.UI/pnpm-lock.yaml");
        Write("vite.config.ts", "changed\n");
        (await setup.IsDirtyAsync()).Should().BeTrue();
    }

    private void Write(string path, string content)
    {
        var file = Path.Combine(Repo, UiPaths.UiDirectory, path);
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, content);
    }

    private async Task<string> GitAsync(params string[] arguments)
    {
        var result = await runner.RunAsync("git", arguments, Repo, CancellationToken.None);
        result.ExitCode.Should().Be(0, result.StandardError);
        return result.StandardOutput.TrimEnd();
    }

    private async Task<string> CommitAsync()
    {
        await GitAsync("add", "-A");
        await GitAsync("commit", "-q", "-m", "commit");
        return await GitAsync("rev-parse", "HEAD");
    }
}
