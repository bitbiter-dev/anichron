using Anichron.Tools.Processes;
using Anichron.Tools.Releasing;
using Anichron.Tools.Terminal;
using Anichron.Tools.Tests.Unit.Processes;

namespace Anichron.Tools.Tests.Unit.Releasing;

public sealed class ReleaseGitPortTests : IAsyncLifetime
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private readonly StringWriter log = new();
    private GitRepositories repositories = null!;
    private ReleaseGitPort git = null!;

    public async ValueTask InitializeAsync()
    {
        repositories = await GitRepositories.CreateAsync();
        git = new ReleaseGitPort(new GitCli(repositories.Runner, repositories.Worktree, log), new Ink(false));
        (await git.FetchMasterAsync(Ct)).Should().BeTrue();
    }

    public async ValueTask DisposeAsync()
    {
        await repositories.DisposeAsync();
        await log.DisposeAsync();
    }

    private Task<string> OtherAsync(params string[] arguments) => repositories.GitAsync(repositories.Other, arguments);

    [Fact]
    public async Task MasterCommits_AreTheNewestFirst()
    {
        var head = await OtherAsync("rev-parse", "HEAD");

        (await git.MasterCommitsAsync(200, Ct)).Select(commit => commit.Subject).Should().Equal("master moved", "base");
        (await git.MasterCommitsAsync(1, Ct)).Should().ContainSingle().Which.Sha.Should().Be(head);
        (await git.IsOnMasterAsync(head, Ct)).Should().BeTrue();
        (await git.IsOnMasterAsync(repositories.Head0, Ct)).Should().BeFalse();
    }

    [Fact]
    public async Task MasterCommits_LeaveOutAMergesOwn()
    {
        await OtherAsync("checkout", "-q", "-b", "side");
        await repositories.CommitAsync(repositories.Other, "side.txt", "x\n", "on the side");
        await OtherAsync("checkout", "-q", "master");
        await OtherAsync("merge", "-q", "--no-ff", "-m", "merged", "side");
        await OtherAsync("push", "-q", "origin", "master");
        await git.FetchMasterAsync(Ct);

        (await git.MasterCommitsAsync(200, Ct)).Select(commit => commit.Subject).Should().Equal("merged", "master moved", "base");
    }

    [Fact]
    public async Task Tags_AreOriginsVersionTags_WithTheirCommits()
    {
        var head = await OtherAsync("rev-parse", "HEAD");
        await OtherAsync("tag", "v1.0.0-alpha.1", "HEAD^");
        await OtherAsync("-c", "tag.gpgSign=false", "tag", "-a", "-m", "x", "v1.0.0-alpha.2");
        await OtherAsync("tag", "nightly");
        await OtherAsync("push", "-q", "origin", "--tags");
        await OtherAsync("tag", "v9.0.0");

        (await git.TagsAsync(Ct)).Should().Equal(new Dictionary<string, string>
        {
            ["v1.0.0-alpha.1"] = await OtherAsync("rev-parse", "HEAD^"),
            ["v1.0.0-alpha.2"] = head,
        });
    }

    [Fact]
    public async Task ConfigurationChanges_AreThoseOfWhatASelfHosterReads()
    {
        await repositories.WorktreeGitAsync("tag", "v1.0.0-alpha.1");
        await OtherAsync("tag", "v1.0.0-alpha.1");
        await OtherAsync("push", "-q", "origin", "v1.0.0-alpha.1");
        Directory.CreateDirectory(Path.Combine(repositories.Other, "src"));
        Directory.CreateDirectory(Path.Combine(repositories.Other, "docs"));
        foreach (var file in (string[])["src/docker-compose.yml", "src/.env.example", "docs/self-hosting.md", "docs/other.md"])
            await File.WriteAllTextAsync(Path.Combine(repositories.Other, file), $"in {file}\n", Ct);
        var commit = await repositories.CommitAsync(repositories.Other, "x.txt", "x\n", "configuration");
        await OtherAsync("push", "-q", "origin", "HEAD:master");
        await git.FetchMasterAsync(Ct);

        var changes = await git.ConfigurationChangesAsync("v1.0.0-alpha.1", commit, Ct);

        changes.Split('\n').Where(line => line.StartsWith("+in", StringComparison.Ordinal))
            .Should().Equal("+in docs/self-hosting.md", "+in src/.env.example", "+in src/docker-compose.yml");
        changes.Should().NotContain("deleted");
    }

    [Theory]
    [InlineData(true, "--color=always")]
    [InlineData(false, "--color=never")]
    public async Task ConfigurationChanges_AreColouredByGit_OnATerminal(bool coloured, string option)
    {
        var runner = new ScriptedRunner(_ => ScriptedRunner.Ok("/top\n"));

        await new ReleaseGitPort(new GitCli(runner, "/top/src", log), new Ink(coloured)).ConfigurationChangesAsync("v1.0.0", "abc", Ct);

        runner.Calls[^1].Arguments.Should().ContainInOrder("diff", option, "v1.0.0", "abc");
    }

    [Theory]
    [InlineData(0, true, "")]
    [InlineData(1, false, "remote: refused\n")]
    public async Task WhatGitSaysOfAPush_IsShownOnlyWhenItFails(int exitCode, bool pushed, string shown)
    {
        var runner = new ScriptedRunner(call => call.Arguments.Contains("push") ? new ProcessResult(exitCode, "", "remote: refused\n") : ScriptedRunner.Ok("/top\n"));

        (await new ReleaseGitPort(new GitCli(runner, "/top/src", log), new Ink(false)).PushTagAsync("v1.0.0", Ct)).Should().Be(pushed);

        log.ToString().Should().Be(shown);
    }

    [Fact]
    public async Task ConfigurationChanges_SinceATagOriginLacks_Stop()
        => await FluentActions.Awaiting(() => git.ConfigurationChangesAsync("v9.9.9", "HEAD", Ct))
            .Should().ThrowAsync<ToolStopException>().WithMessage("cannot fetch v9.9.9");

    [Fact]
    public async Task Signers_AreTheCommitsOwn()
    {
        Directory.CreateDirectory(Path.Combine(repositories.Worktree, ".github"));
        await File.WriteAllTextAsync(Path.Combine(repositories.Worktree, ".github", "release-signers"), "# keys\n", Ct);
        var commit = await repositories.CommitAllAsync("signers");

        (await git.SignersAsync(commit, Ct)).Should().Be("# keys\n");
        (await git.SignersAsync(repositories.Head0, Ct)).Should().BeNull();
    }

    [Fact]
    public async Task ATag_IsPushed_AndDeletedOnlyHere()
    {
        await repositories.WorktreeGitAsync("tag", "v1.0.0-alpha.2");

        (await git.PushTagAsync("v1.0.0-alpha.2", Ct)).Should().BeTrue();
        (await git.DeleteTagAsync("v1.0.0-alpha.2", Ct)).Should().BeTrue();

        (await repositories.WorktreeGitAsync("tag", "--list")).Should().BeEmpty();
        (await git.TagsAsync(Ct)).Should().ContainKey("v1.0.0-alpha.2");
        (await git.PushTagAsync("v1.0.0-alpha.2", Ct)).Should().BeFalse();
        (await git.DeleteTagAsync("v1.0.0-alpha.2", Ct)).Should().BeFalse();
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(128, false)]
    public async Task SignTag_RunsAttached_WithTheKeysProgramAndVariables(int exitCode, bool succeeded)
    {
        var runner = new ScriptedRunner(call => call.Arguments.Contains("rev-parse") ? ScriptedRunner.Ok("/top\n") : new ProcessResult(exitCode, "", ""));
        var key = new SigningKey("touch-id", "/home/mira/.ssh/touch.pub");

        (await new ReleaseGitPort(new GitCli(runner, "/top/src", log), new Ink(false)).SignTagAsync("v1.0.0", "abc", key, Ct)).Should().Be(succeeded);

        runner.Calls[^1].FileName.Should().Be("git");
        runner.Calls[^1].Arguments.Should().Equal(
            "-c", "gpg.format=ssh", "-c", "gpg.ssh.program=/usr/bin/ssh-keygen", "-c", "user.signingKey=/home/mira/.ssh/touch.pub",
            "tag", "--force", "--sign", "--message", "v1.0.0", "v1.0.0", "abc");
        runner.Calls[^1].WorkingDirectory.Should().Be("/top");
        runner.Environments.Should().ContainSingle().Which.Should().ContainKey("SSH_SK_PROVIDER");
    }
}
