using Anichron.Tools.Releasing;

namespace Anichron.Tools.Tests.Unit.Releasing;

/// <summary>
/// A repository that can release: its GitHub, git and scripts, whose answers a test changes. What changes something is
/// in <see cref="Changes"/>, in order; a pushed tag gets its draft, unless a test says otherwise.
/// </summary>
internal sealed class FakeRepository : IReleaseGitHub, IReleaseGit, IReleaseScripts
{
    public const string Url = "https://github.test/issues/7";

    public static string Sha(int n) => $"{n:x40}";

    public static TagRuleset Protection => new("tag", "active")
    {
        Conditions = new RulesetConditions { RefName = new RefNames { Include = ["refs/tags/v*"] } },
        Rules = [new RulesetRule("creation"), new RulesetRule("update"), new RulesetRule("deletion")],
        BypassActors = [new BypassActor(5, "RepositoryRole")],
    };

    public List<string> Changes { get; } = [];

    public List<TagRuleset> Rulesets { get; } = [Protection];

    public List<RecordIssue> Records { get; } = [];

    public Dictionary<string, string> Tags { get; } = new() { ["v1.0.0-alpha.1"] = Sha(900) };

    public List<ListedCommit> Commits { get; } = [.. Enumerable.Range(1, 12).Select(n => new ListedCommit(Sha(n), $"c{n}", $"change {n}"))];

    public HashSet<string> OffMaster { get; } = [];

    public HashSet<string> Unpublished { get; } = [];

    /// <summary>What a commit's <c>sha-</c> tag points to.</summary>
    public string Digests { get; set; } = "api@sha256:1";

    public string? VersionTaken { get; set; }

    public GateCheck? Gate { get; set; } = new("completed", "success", null);

    public Dictionary<string, List<GateIssue>> OpenIssues { get; } = [];

    public List<FloorReport> Floor { get; } = [new(Sha(3), [], []), new(Sha(2), [], [])];

    /// <summary>What is open of a commit's blocking hands-on checks; a commit not named has none.</summary>
    public Dictionary<string, string> OpenChecks { get; } = [];

    public Dictionary<string, ReleaseView> Releases { get; } = [];

    public string? Published { get; set; } = "v1.0.0-alpha.1";

    public string Configuration { get; set; } = "";

    /// <summary>What a look at the workflow's run answers, one after another; the last one stays.</summary>
    public Queue<Func<ReleaseRun?>> Runs { get; } = new([() => null]);

    public string FailedLog { get; set; } = "";

    /// <summary>Whether pushing a tag opens its draft at once.</summary>
    public bool OpensDraft { get; set; } = true;

    public Queue<bool> ScenarioRuns { get; } = new();

    public Queue<bool> Starts { get; } = new();

    public Queue<bool> Signatures { get; } = new();

    public bool Fetches { get; set; } = true;

    public bool Stops { get; set; } = true;

    public bool Accepts { get; set; } = true;

    public bool Pushes { get; set; } = true;

    /// <summary>Runs as a program that may ask at the terminal does.</summary>
    public Action OnProgram { get; set; } = () => { };

    public Action OnStart { get; set; } = () => { };

    public Dictionary<string, string?> Signers { get; } = [];

    /// <summary>The listed keys of a commit that <see cref="Signers"/> doesn't name.</summary>
    public string DefaultSigners { get; set; } = "";

    public SigningKey? SignedWith { get; private set; }

    public string? Notes { get; private set; }

    public ReleaseRecord Record => ReleaseRecord.Parse(Records.Single().Body)!;

    /// <summary>The body the release's issue was last given, closed or not.</summary>
    public string LastBody { get; private set; } = "";

    public void Draft(string tag) => Releases[tag] = new ReleaseView(true, "## What's Changed\n", $"https://github.test/{tag}");

    public Task<IReadOnlyList<TagRuleset>> RulesetsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<TagRuleset>>(Rulesets);

    public Task<IReadOnlyList<RecordIssue>> OpenRecordsAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<RecordIssue>>([.. Records]);

    public Task<RecordIssue> OpenRecordAsync(string title, string body, CancellationToken ct)
    {
        Changes.Add($"open {title}");
        LastBody = body;
        Records.Add(new RecordIssue(7, Url, body));
        return Task.FromResult(Records[^1]);
    }

    public Task EditRecordAsync(int number, string body, CancellationToken ct)
    {
        LastBody = body;
        Records[Records.FindIndex(record => record.Number == number)] = new RecordIssue(number, Url, body);
        return Task.CompletedTask;
    }

    public Task CloseRecordAsync(int number, bool completed, CancellationToken ct)
    {
        Changes.Add(completed ? $"close {number}" : $"give up {number}");
        Records.RemoveAll(record => record.Number == number);
        return Task.CompletedTask;
    }

    public Task<GateCheck?> GateAsync(string commit, CancellationToken ct) => Task.FromResult(Gate);

    public Task<IReadOnlyList<GateIssue>> OpenIssuesAsync(string label, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<GateIssue>>(OpenIssues.GetValueOrDefault(label) ?? []);

    public Task<ReleaseView?> ReleaseAsync(string tag, CancellationToken ct) => Task.FromResult(Releases.GetValueOrDefault(tag));

    public Task<string?> NewestPublishedAsync(CancellationToken ct) => Task.FromResult(Published);

    public Task<ReleaseRun?> RunAsync(string tag, CancellationToken ct) => Task.FromResult((Runs.Count > 1 ? Runs.Dequeue() : Runs.Peek())());

    public Task<string> FailedLogAsync(long id, CancellationToken ct) => Task.FromResult(FailedLog);

    public Task PublishAsync(string tag, string notes, CancellationToken ct)
    {
        Changes.Add($"publish {tag}");
        Notes = notes;
        Releases[tag] = Releases[tag] with { IsDraft = false };
        return Task.CompletedTask;
    }

    public Task<bool> FetchMasterAsync(CancellationToken ct)
    {
        OnProgram();
        return Task.FromResult(Fetches);
    }

    public Task<IReadOnlyDictionary<string, string>> TagsAsync(CancellationToken ct)
    {
        OnProgram();
        return Task.FromResult<IReadOnlyDictionary<string, string>>(new Dictionary<string, string>(Tags));
    }

    public Task<IReadOnlyList<ListedCommit>> MasterCommitsAsync(int count, CancellationToken ct)
        => Task.FromResult<IReadOnlyList<ListedCommit>>([.. Commits.Take(count)]);

    public Task<bool> IsOnMasterAsync(string commit, CancellationToken ct) => Task.FromResult(!OffMaster.Contains(commit));

    public Task<string?> SignersAsync(string commit, CancellationToken ct) => Task.FromResult(Signers.GetValueOrDefault(commit, DefaultSigners));

    public Task<string> ConfigurationChangesAsync(string tag, string commit, CancellationToken ct)
    {
        OnProgram();
        return Task.FromResult(Configuration.Length == 0 ? "" : $"{Configuration} {tag}..{commit}");
    }

    public Task<bool> SignTagAsync(string tag, string commit, SigningKey key, CancellationToken ct)
    {
        Changes.Add($"sign {tag} {commit}");
        SignedWith = key;
        OnProgram();
        return Task.FromResult(!Signatures.TryDequeue(out var signed) || signed);
    }

    public Task<bool> DeleteTagAsync(string tag, CancellationToken ct)
    {
        Changes.Add($"delete {tag}");
        return Task.FromResult(true);
    }

    public Task<bool> PushTagAsync(string tag, CancellationToken ct)
    {
        Changes.Add($"push {tag}");
        OnProgram();
        if (Pushes)
            Tags[tag] = Record.Commit;
        if (Pushes && OpensDraft)
            Draft(tag);
        return Task.FromResult(Pushes);
    }

    public Task<ImagesAnswer> ImagesAsync(string commit, string? version, CancellationToken ct)
    {
        if (Unpublished.Contains(commit))
            return Task.FromResult(new ImagesAnswer(null, $"no image of {commit}"));
        return Task.FromResult(version is not null && version == VersionTaken
            ? new ImagesAnswer(null, $"{version} is taken")
            : new ImagesAnswer(new PublishedImages($"sha-{commit[^3..]}", Digests), ""));
    }

    public Task<IReadOnlyList<FloorReport>> FloorAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<FloorReport>>(Floor);

    public Task<string?> OpenChecksAsync(string commit, CancellationToken ct) => Task.FromResult(OpenChecks.GetValueOrDefault(commit));

    public Task<bool> CheckScenariosAsync(PublishedImages images, CancellationToken ct)
    {
        Changes.Add($"scenarios {images.Tag}");
        return Task.FromResult(!ScenarioRuns.TryDequeue(out var passed) || passed);
    }

    public Task<bool> StartStackAsync(string imageTag, CancellationToken ct)
    {
        Changes.Add($"start {imageTag}");
        OnStart();
        ct.ThrowIfCancellationRequested();
        return Task.FromResult(!Starts.TryDequeue(out var started) || started);
    }

    public Task<bool> StopStackAsync(CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Changes.Add("stop");
        return Task.FromResult(Stops);
    }

    public Task<bool> IsSignedAsync(string tag, CancellationToken ct) => Task.FromResult(Accepts);
}
