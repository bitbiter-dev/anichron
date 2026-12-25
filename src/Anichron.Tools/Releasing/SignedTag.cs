using Anichron.Tools.Terminal;

namespace Anichron.Tools.Releasing;

/// <summary>Signs a release's tag with a touched key and pushes it, which starts the release workflow.</summary>
/// <param name="prompts">What it asks.</param>
/// <param name="seams">What it runs.</param>
/// <param name="home">The maintainer's home folder.</param>
internal sealed class SignedTag(Prompts prompts, ReleaseSeams seams, string home)
{
    private readonly string sshFolder = Path.Combine(home, ".ssh");

    /// <summary>The keys this machine can sign a release of <paramref name="commit"/> with: those the commit itself lists.</summary>
    /// <param name="commit">The commit.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">There is none.</exception>
    public async Task<IReadOnlyList<SigningKey>> KeysAsync(string commit, CancellationToken ct)
        => await seams.Git.SignersAsync(commit, ct) is { } signers && SigningKey.Find(signers, sshFolder) is { Count: > 0 } keys
            ? keys
            : throw new ToolStopException($"this machine has none of the keys that may sign this commit: no key in its .github/release-signers has its .pub file in {sshFolder}");

    /// <summary>Signs and pushes the tag; only a tag the workflow would accept is pushed.</summary>
    /// <param name="record">The release.</param>
    /// <param name="keys">The keys to choose from.</param>
    /// <param name="ct">A signal.</param>
    /// <exception cref="ToolStopException">The signature or the push was refused.</exception>
    public async Task PushAsync(ReleaseRecord record, IReadOnlyList<SigningKey> keys, CancellationToken ct)
    {
        var key = keys.Count == 1
            ? keys[0]
            : await prompts.PickAsync("Which key signs?", keys, key => $"{key.Principal} ({Path.GetFileName(key.PublicKey)})", ct);
        await prompts.SayAsync($"Next, your {key.Principal} key signs {record.Tag} on {record.CommitLabel()}.\n{seams.Ink.Warning("Pushing the tag starts the release and can't be undone.")}\n");
        if (key.NeedsPluggingIn)
            await prompts.SayAsync("Plug in your security key.\n");
        var step = "sign and push";
        while (true)
        {
            await prompts.ChooseAsync([Choice.Enter(step), Choice.Stop], ct);
            await prompts.SayAsync("Touch the key when it asks.\n");
            if (await seams.Git.SignTagAsync(record.Tag, record.Commit, key, ct))
                break;
            await prompts.SayAsync($"{seams.Ink.Error($"The tag wasn't signed.{(key.NeedsPluggingIn ? " Is your security key plugged in?" : "")}")}\n");
            step = "try again";
        }

        if (!await seams.Scripts.IsSignedAsync(record.Tag, ct))
        {
            await seams.Git.DeleteTagAsync(record.Tag, ct);
            throw new ToolStopException("the release workflow would refuse that signature, so the tag was not pushed");
        }

        if (!await seams.Git.PushTagAsync(record.Tag, ct))
            throw new ToolStopException($"{record.Tag} was not pushed");
        await prompts.SayAsync($"Signed and pushed {record.Tag}.\n");
    }
}
