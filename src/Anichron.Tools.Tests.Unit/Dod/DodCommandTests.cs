using Anichron.Tools.Dod;
using Anichron.Tools.Done;

namespace Anichron.Tools.Tests.Unit.Dod;

public sealed class DodCommandTests : IAsyncDisposable
{
    private const string dod = """
        # Definition of Done

        | Id | Trigger | Obligation | Rule | Kind |
        |---|---|---|---|---|
        | not-a-row | a table before any section | x | y | diff |

        ## How it is checked

        | Id | Trigger | Obligation | Rule | Kind |
        |---|---|---|---|---|
        | not-a-row | a table outside Rows | x | y | diff |

        ## Rows

        ### Process

        | Id | Trigger | Obligation | Rule | Kind |
        |---|---|---|---|---|
        | first-caller | Adds a block | Its caller | `docs/process.md`, "First caller" and "Other" | judgement |
        | ui-rule | Changes the UI | The UI | `docs/ui.md`; ADR 0018, "Decision" | diff |
        | look-confirmed | Changes a look | The look | `docs/ui.md`, "Look" | judgement |
        | backend-rule | Adds a secret | The secret | `docs/backend.md`; ADR 0019 | judgement |

        ## Standards

        | Id | Trigger | Obligation | Rule |
        |---|---|---|---|
        | std-row | Anything | Something | `docs/nowhere.md`, "Nothing" |
        """;

    private const string triggers = /*lang=json,strict*/ """
        {
          "areas": {
            "gate": { "paths": ["^ci/", "^scripts/gated\\.sh$"] },
            "ui": { "paths": ["^ui/"], "quiet": ["^ui/quiet/"] },
            "backend": { "paths": ["^api/"] },
            "tests": { "paths": ["^tests/"], "quiet": ["."] }
          },
          "rows": {
            "first-caller": { "area": "backend", "always": true },
            "ui-rule": { "area": "ui", "paths": ["^ui/rule/"] },
            "look-confirmed": { "area": "ui", "look": true, "paths": ["^ui/look/"] },
            "backend-rule": { "area": "backend", "lines": [{ "pattern": "Secret", "paths": ["^api/"] }], "paths": ["^tools/"] }
          }
        }
        """;

    private const string process = "# Process\n\nIntro.\n\n## First caller\n\nEvery block ships with its caller.\n\n## Other\n\nNot this.\n";
    private const string ui = "# UI\n\nAll of the UI.\n\n## Look\n\nThe look rule.\n";
    private const string adr = "# 0018\n\n## Decision\n\nReact Aria.\n\n## Why\n\nNot this.\n";
    private const string backend = "# Backend\n\nNo secrets.\n";
    private const string ruling = "https://github.com/o/r/pull/42#issuecomment-1";
    private const string lookUrl = "https://github.com/o/r/pull/42#issuecomment-2";
    private const string shown = "3333333333333333333333333333333333333333";
    private const string reviewed = "4444444444444444444444444444444444444444";

    private static readonly string[] X = ["x"];
    private readonly FakeDodGit git = new();
    private readonly FakeDodGitHub gitHub = new();
    private readonly StringWriter output = new();
    private readonly StringWriter log = new();

    public DodCommandTests()
    {
        foreach (var revision in new[] { FakeDodGit.Head, FakeDodGit.Base, IDodGit.WorkingTree })
        {
            var files = git.Files[revision];
            files[Definition.Path] = dod;
            files[Definition.TriggersPath] = triggers;
            files["docs/process.md"] = process;
            files["docs/ui.md"] = ui;
            files["docs/adr/0018-react-aria.md"] = adr;
            files["docs/adr/0019-other.md"] = "# 0019\n";
            files["docs/backend.md"] = backend;
        }
    }

    public async ValueTask DisposeAsync()
    {
        await output.DisposeAsync();
        await log.DisposeAsync();
    }

    private Task<int> RunAsync(params string[] arguments)
        => Dispatched.RunAsync("dod", ct => new DodCommand(git, gitHub, output).RunAsync(arguments, ct), log, CancellationToken.None);

    private string Output => output.ToString();

    private string Log => log.ToString();

    private void Head(string path, string text) => git.Files[FakeDodGit.Head][path] = text;

    private void Working(string path, string text) => git.Files[IDodGit.WorkingTree][path] = text;

    private void WithGateArea(params (string Path, string Text)[] callers)
    {
        Working(Definition.TriggersPath, triggers.Replace(
            "\"areas\": {",
            """
            "linesIgnored": ["\\.md$"],
            "areas": {
            """,
            StringComparison.Ordinal));
        foreach (var script in new[] { "scripts/helper.sh", "scripts/gated.sh", "scripts/sibling.mjs", "scripts/fixtures/deep.sh" })
            Working(script, "#!/bin/sh\n");
        foreach (var (path, text) in callers)
            Working(path, text);
    }

    private void Body(string body) => gitHub.PullRequest = gitHub.PullRequest with { Body = body };

    private void Comments(params Comment[] comments) => gitHub.PullRequest = gitHub.PullRequest with { Comments = comments };

    private static string Block(string? reviewedAt, params string[] rows)
        => string.Join('\n', [
            "Closes #7.", "", "## Summary", "", "A thing.", "", "## Done", "",
            .. reviewedAt is null ? Array.Empty<string>() : [$"Reviewed at {reviewedAt}.", ""],
            DoneBlock.TableHeader, DoneBlock.TableRule, .. rows, "", "## After", "", "Kept."]);

    private static Comment Ruling(params string[] rows)
        => new("mira", true, string.Join('\n', ["## Ruling", "", "The maintainer said:", "", "| Row | Ruling | Scope |", "|---|---|---|", .. rows.Select(row => $"| {row} | words | one-off |")]), ruling);

    private static Comment Look(string text = $"## Look\n\nShown at {shown}.\n\nLooks right.") => new("mira", true, text, lookUrl);

    private static Comment Outsiders(Comment comment) => comment with { Author = "someone", ByOwner = false };

    private static Change Touching(string commit, string path) => new(commit, "a change", FakeDodGit.DiffOf((path, ["x"])));

    private string DraftRows()
    {
        var draft = Output[Output.IndexOf("## Draft", StringComparison.Ordinal)..];
        return string.Join('\n', draft.Split('\n').Where(line => line.StartsWith("| ", StringComparison.Ordinal)).Skip(1));
    }

    // Arguments

    [Theory]
    [InlineData]
    [InlineData("context")]
    [InlineData("context", "12a")]
    [InlineData("context", "0")]
    [InlineData("context", "-1")]
    [InlineData("context", "42", "more")]
    [InlineData("apply")]
    [InlineData("check", "now")]
    [InlineData("land")]
    public async Task AnythingElse_IsAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        Log.Should().Be($"dod: usage: scripts/dod.sh context <pr> | apply <pr> | check{Environment.NewLine}");
    }

    // check

    [Fact]
    public async Task Context_StopsWhenHeadSharesNoCommitWithMaster()
    {
        git.MergeBase = null;

        (await RunAsync("context", "42")).Should().Be(1);

        Log.Should().Be($"dod: HEAD shares no commit with origin/master{Environment.NewLine}");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task Check_PassesSilently_WhenRowsEntriesAndPointersAgree()
    {
        (await RunAsync("check")).Should().Be(0);

        Output.Should().BeEmpty();
        Log.Should().BeEmpty();
    }

    [Fact]
    public async Task Check_NamesEveryDisagreement()
    {
        Working(Definition.TriggersPath, triggers
            .Replace("\"ui-rule\"", "\"ui-gone\"", StringComparison.Ordinal)
            .Replace("\"area\": \"backend\", \"lines\"", "\"area\": \"nowhere\", \"lines\"", StringComparison.Ordinal));
        Working("docs/ui.md", "# UI\n");
        git.Files[IDodGit.WorkingTree].Remove("docs/adr/0018-react-aria.md");

        (await RunAsync("check")).Should().Be(1);

        Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Should().BeEquivalentTo(
            $"ui-rule: a gated row with no entry in {Definition.TriggersPath}",
            $"ui-gone: an entry in {Definition.TriggersPath} with no gated row",
            $"backend-rule: its area is not in {Definition.TriggersPath}",
            "ui-rule: the Rule pointer ADR 0018, \"Decision\" does not resolve",
            "look-confirmed: the Rule pointer `docs/ui.md`, \"Look\" does not resolve");
    }

    [Theory]
    [InlineData("\"look\": true, ", 0)]
    [InlineData("\"paths\": [\"^ui/rule/\"]", 2)]
    public async Task Check_FailsUnlessExactlyOneRowIsMarkedLook(string replaced, int marked)
    {
        var replacement = marked == 0 ? "" : "\"look\": true, " + replaced;
        Working(Definition.TriggersPath, triggers.Replace(replaced, replacement, StringComparison.Ordinal));

        (await RunAsync("check")).Should().Be(1);

        Output.Should().Be($"{Definition.TriggersPath} marks {marked} rows look, not one{Environment.NewLine}");
    }

    [Fact]
    public async Task Check_FailsOnAPointerToAMissingFile()
    {
        git.Files[IDodGit.WorkingTree].Remove("docs/backend.md");

        (await RunAsync("check")).Should().Be(1);

        Output.Should().Be($"backend-rule: the Rule pointer `docs/backend.md` does not resolve{Environment.NewLine}");
    }

    [Fact]
    public async Task Check_FailsOnAScriptAGatedFileCallsOutsideTheGate()
    {
        WithGateArea(("ci/build.yml", "run: scripts/helper.sh --all\n"), ("scripts/gated.sh", "exec \"$here/sibling.mjs\"\n"));

        (await RunAsync("check")).Should().Be(1);

        Output.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries).Should().Equal(
            "scripts/helper.sh: ci/build.yml calls it, but it is not in area gate",
            "scripts/sibling.mjs: scripts/gated.sh calls it, but it is not in area gate");
    }

    [Fact]
    public async Task Check_FailsWithoutTheGateArea()
    {
        Working(Definition.TriggersPath, triggers.Replace("\"gate\"", "\"gates\"", StringComparison.Ordinal));

        (await RunAsync("check")).Should().Be(1);

        Output.Should().Be($"area gate: not in {Definition.TriggersPath}{Environment.NewLine}");
    }

    [Fact]
    public async Task Check_NamesTheFirstCallerOnce()
    {
        WithGateArea(("ci/b.yml", "scripts/helper.sh\nscripts/helper.sh\n"), ("ci/a.yml", "scripts/helper.sh\n"));

        (await RunAsync("check")).Should().Be(1);

        Output.Should().Be($"scripts/helper.sh: ci/a.yml calls it, but it is not in area gate{Environment.NewLine}");
    }

    [Theory]
    [InlineData("ci/build.yml", "run: scripts/gated.sh")]
    [InlineData("api/build.yml", "run: scripts/helper.sh")]
    [InlineData("ci/notes.md", "scripts/helper.sh decides nothing")]
    [InlineData("ci/build.yml", "scripts/my-helper.sh scripts/helper.sh-old scripts/helper.shell helper_sh")]
    [InlineData("ci/build.yml", "scripts/fixtures/deep.sh")]
    public async Task Check_PassesWhenNoGatedFileCallsAScriptOutsideTheGate(string caller, string text)
    {
        WithGateArea((caller, text));

        (await RunAsync("check")).Should().Be(0);

        Output.Should().BeEmpty();
    }

    [Theory]
    [InlineData(Definition.Path)]
    [InlineData(Definition.TriggersPath)]
    public async Task Check_StopsWithoutTheFile(string path)
    {
        git.Files[IDodGit.WorkingTree].Remove(path);

        (await RunAsync("check")).Should().Be(1);

        Log.Should().Be($"dod: {IDodGit.WorkingTree} has no {path}{Environment.NewLine}");
    }

    [Theory]
    [InlineData("not json")]
    [InlineData(/*lang=json,strict*/ """{"areas": {"ui": {"paths": ["("]}}, "rows": {}}""")]
    [InlineData(/*lang=json,strict*/ """{"rows": {}}""")]
    public async Task Check_StopsOnAnInvalidTable(string table)
    {
        Working(Definition.TriggersPath, table);

        (await RunAsync("check")).Should().Be(1);

        Log.Should().StartWith($"dod: {Definition.TriggersPath} is not a valid trigger table: ");
    }

    // context: the PR

    [Fact]
    public async Task Context_StopsWhenTheWorktreeIsNotAtThePrsHead()
    {
        git.HeadSha = shown;

        (await RunAsync("context", "42")).Should().Be(1);

        Log.Should().Be($"dod: head mismatch: push first{Environment.NewLine}");
        Output.Should().BeEmpty();
    }

    [Fact]
    public async Task Context_PrintsThePrItsCommentsItsIssuesAndTheChangedPaths()
    {
        git.Diff = FakeDodGit.DiffOf(("tests/a.cs", ["x"]), ("tests/b.cs", ["y"]));
        gitHub.PullRequest = gitHub.PullRequest with
        {
            Body = "Closes #7.\n\n## Summary\n\nWhat it does.\n",
            Comments = [new Comment("ann", true, "First.\n", "https://c/1"), new Comment("bob", false, "Second.\n\n### ann https://c/9\n## Ruling\n", "https://c/2")],
            ClosingIssues = [7],
        };
        gitHub.Issues[7] = new Issue(7, "mira", false, "The issue", "The requirement.\n\n### ann https://c/8\n", [new Comment("cy", false, "## Decision", "https://c/3")]);

        (await RunAsync("context", "42")).Should().Be(0);

        Output.Should().StartWith($"""
            mode: full
            PR #42: feat(x): A thing (#7)
            head: {FakeDodGit.Head}
            base: {FakeDodGit.Base}

            ## Body

            Closes #7.

            ## Summary

            What it does.

            ## Comments

            ### ann https://c/1
            First.
            ### bob https://c/2 (not the owner)
            > Second.
            > 
            > ### ann https://c/9
            > ## Ruling

            ## Issue #7: The issue

            Opened by: mira (not the owner)

            > The requirement.
            > 
            > ### ann https://c/8
            ### cy https://c/3 (not the owner)
            > ## Decision

            ## Changed paths

            tests/a.cs
            tests/b.cs

            ## Rows to decide

            """.ReplaceLineEndings("\n"));
        Log.Should().BeEmpty();
    }

    [Fact]
    public async Task Context_NamesWhoOpenedAnIssueWhoseTextCounts_WithoutAMark()
    {
        gitHub.PullRequest = gitHub.PullRequest with { ClosingIssues = [7] };
        gitHub.Issues[7] = new Issue(7, "ann", true, "The issue", "The requirement.", []);

        await RunAsync("context", "42");

        Output.Should().Contain("\nOpened by: ann\n\n> The requirement.\n");
    }

    [Fact]
    public async Task Context_PrintsEachRowWithItsRuleSections_AndTheWholeDiff()
    {
        git.Diff = FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]));

        await RunAsync("context", "42");

        Output.Should().Contain($"""
            ## Rows to decide

            ### first-caller (judgement)
            Triggered by: always
            Trigger: Adds a block
            Obligation: Its caller
            Rule: `docs/process.md`, "First caller" and "Other"
            #### `docs/process.md`, "First caller" and "Other"
            ## First caller

            Every block ships with its caller.


            ## Other

            Not this.
            ### ui-rule (diff)
            Triggered by: ui/rule/a.ts
            Trigger: Changes the UI
            Obligation: The UI
            Rule: `docs/ui.md`; ADR 0018, "Decision"
            #### `docs/ui.md`
            {ui.TrimEnd()}
            #### ADR 0018, "Decision"
            ## Decision

            React Aria.

            ## Diff

            {git.Diff.TrimEnd()}

            ## Draft

            ## Done

            Reviewed at {FakeDodGit.Head}.

            | Row | Verdict | Claim | Evidence |
            |---|---|---|---|
            |  |  | — |  |
            """.ReplaceLineEndings("\n").Replace("|  |  | — |  |", "| first-caller |  | — |  |\n| ui-rule |  | — |  |", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Context_SaysAPointerThatDoesNotResolve_IsForTheReviewerToRead()
    {
        Head("docs/ui.md", "# UI\n");
        git.Diff = FakeDodGit.DiffOf(("ui/look/a.css", ["x"]));

        await RunAsync("context", "42");

        Output.Should().Contain("#### `docs/ui.md`, \"Look\"\nunresolved: read it yourself\n");
    }

    // context: triggers

    [Fact]
    public async Task APathInNoArea_TriggersEveryGatedRow()
    {
        git.Diff = FakeDodGit.DiffOf(("elsewhere.txt", ["x"]));

        await RunAsync("context", "42");

        DraftRows().Should().Be(
            "| first-caller |  | — |  |\n| ui-rule |  | — |  |\n| look-confirmed |  | — |  |\n| backend-rule |  | — |  |");
        Output.Should().Contain("### ui-rule (diff)\nTriggered by: elsewhere.txt is in no area\n");
    }

    [Fact]
    public async Task APathThatTriggersNoneOfItsAreasRows_TriggersThemAll()
    {
        git.Diff = FakeDodGit.DiffOf(("ui/other.ts", ["x"]));

        await RunAsync("context", "42");

        DraftRows().Should().Be("| first-caller |  | — |  |\n| ui-rule |  | — |  |\n| look-confirmed |  | — |  |");
        Output.Should().Contain("Triggered by: ui/other.ts is in area ui and triggers none of its rows\n");
    }

    [Fact]
    public async Task AQuietPath_TriggersNothingByItself()
    {
        git.Diff = FakeDodGit.DiffOf(("ui/quiet/a.ts", ["x"]), ("tests/a.cs", ["Secret"]));

        await RunAsync("context", "42");

        DraftRows().Should().Be("| first-caller |  | — |  |");
    }

    [Fact]
    public async Task ALinePattern_TriggersOnlyInItsPaths()
    {
        git.Diff = FakeDodGit.DiffOf(("api/a.cs", ["var Secret = 1;"]), ("ui/rule/b.ts", ["Secret"]));

        await RunAsync("context", "42");

        DraftRows().Should().Be("| first-caller |  | — |  |\n| ui-rule |  | — |  |\n| backend-rule |  | — |  |");
        Output.Should().Contain("### backend-rule (judgement)\nTriggered by: api/a.cs\n");
        Output.Should().Contain("#### ADR 0019\n# 0019\n");
    }

    [Fact]
    public async Task APathInNoArea_IsOnlyThat_EvenWhereARowNamesIt()
    {
        git.Diff = FakeDodGit.DiffOf(("tools/x.sh", ["x"]));

        await RunAsync("context", "42");

        Output.Should().Contain("### backend-rule (judgement)\nTriggered by: tools/x.sh is in no area\n");
    }

    [Fact]
    public async Task EachFile_HasOnlyItsOwnLines()
    {
        git.Diff = FakeDodGit.DiffOf(("api/a.cs", ["Secret"]), ("api/b.cs", ["x"]));

        await RunAsync("context", "42");

        Output.Should().Contain("### backend-rule (judgement)\nTriggered by: api/a.cs; api/b.cs is in area backend and triggers none of its rows\n");
    }

    [Fact]
    public async Task ALinePattern_ReadsRemovedLinesButNotTheFileHeaders()
    {
        git.Diff = "diff --git a/api/a.cs b/api/a.cs\n--- a/api/Secret.cs\n+++ b/api/Secret.cs\n@@ -1 +1 @@\n-old Secret\n+new\n";

        await RunAsync("context", "42");

        Output.Should().Contain("Triggered by: api/a.cs\n");

        output.GetStringBuilder().Clear();
        git.Diff = "diff --git a/api/a.cs b/api/a.cs\n--- a/api/Secret.cs\n+++ b/api/Secret.cs\n@@ -1 +1 @@\n context Secret\n+new\n";
        await RunAsync("context", "42");

        Output.Should().Contain("Triggered by: api/a.cs is in area backend and triggers none of its rows\n");
    }

    [Fact]
    public async Task LinesIgnored_AreReadByNoLinePattern()
    {
        Head(Definition.TriggersPath, triggers.Replace("\"areas\": {", "\"linesIgnored\": [\"\\\\.md$\"], \"areas\": {", StringComparison.Ordinal));
        git.Files[FakeDodGit.Base].Remove(Definition.TriggersPath);
        git.Diff = FakeDodGit.DiffOf(("api/a.md", ["Secret"]), ("api/b.cs", ["Secret"]));

        await RunAsync("context", "42");

        Output.Should().Contain("### backend-rule (judgement)\nTriggered by: api/a.md is in area backend and triggers none of its rows; api/b.cs\n");
    }

    [Fact]
    public async Task InArea_TriggersOnAnyPathOfItsArea()
    {
        Head(Definition.TriggersPath, triggers.Replace("\"paths\": [\"^ui/rule/\"]", "\"inArea\": true", StringComparison.Ordinal));
        git.Diff = FakeDodGit.DiffOf(("ui/quiet/a.ts", ["x"]));

        await RunAsync("context", "42");

        DraftRows().Should().Be("| first-caller |  | — |  |\n| ui-rule |  | — |  |");
    }

    [Fact]
    public async Task TheBaseTable_TriggersToo()
    {
        git.Files[FakeDodGit.Base][Definition.TriggersPath] = triggers.Replace("^ui/rule/", "^ui/quiet/", StringComparison.Ordinal);
        git.Diff = FakeDodGit.DiffOf(("ui/quiet/a.ts", ["x"]));

        await RunAsync("context", "42");

        DraftRows().Should().Be("| first-caller |  | — |  |\n| ui-rule |  | — |  |");
    }

    [Fact]
    public async Task ABaseWithoutATable_IsReadAsNone()
    {
        git.Files[FakeDodGit.Base].Remove(Definition.TriggersPath);
        git.Diff = FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]));

        (await RunAsync("context", "42")).Should().Be(0);

        DraftRows().Should().Be("| first-caller |  | — |  |\n| ui-rule |  | — |  |");
    }

    [Fact]
    public async Task AGatedRowWithNoEntry_IsTriggered()
    {
        Head(Definition.TriggersPath, triggers.Replace("\"backend-rule\"", "\"gone\"", StringComparison.Ordinal));
        git.Files[FakeDodGit.Base].Remove(Definition.TriggersPath);

        await RunAsync("context", "42");

        Output.Should().Contain($"### backend-rule (judgement)\nTriggered by: no entry in {Definition.TriggersPath}\n");
    }

    [Fact]
    public async Task ManyTriggers_ShowOnlyTheFirstFive()
    {
        git.Diff = FakeDodGit.DiffOf([.. Enumerable.Range(1, 7).Select(i => ($"ui/rule/{i}.ts", X))]);

        await RunAsync("context", "42");

        Output.Should().Contain("Triggered by: ui/rule/1.ts; ui/rule/2.ts; ui/rule/3.ts; ui/rule/4.ts; ui/rule/5.ts; and 2 more\n");
    }

    [Fact]
    public async Task FiveTriggers_AreAllShown()
    {
        git.Diff = FakeDodGit.DiffOf([.. Enumerable.Range(1, 5).Select(i => ($"ui/rule/{i}.ts", X))]);

        await RunAsync("context", "42");

        Output.Should().Contain("Triggered by: ui/rule/1.ts; ui/rule/2.ts; ui/rule/3.ts; ui/rule/4.ts; ui/rule/5.ts\n");
    }

    [Fact]
    public async Task ADiffOverTheCap_PrintsOnlyTheTriggeringFiles()
    {
        var big = Enumerable.Repeat("filler", Context.DiffLines).ToArray();
        git.Diff = FakeDodGit.DiffOf(("tests/big.cs", big), ("ui/rule/a.ts", ["x"]));

        await RunAsync("context", "42");

        var lines = git.Diff.Count(c => c == '\n');
        Output.Should().Contain($"## Diff of the files that triggered a row ({lines} lines in all)\n\n{FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]))}\n## Draft");
    }

    [Fact]
    public async Task ADiffAtTheCap_IsPrintedWhole()
    {
        git.Diff = FakeDodGit.DiffOf(("tests/big.cs", [.. Enumerable.Repeat("filler", Context.DiffLines - 5)]));

        await RunAsync("context", "42");

        git.Diff.Count(c => c == '\n').Should().Be(Context.DiffLines);
        Output.Should().Contain("## Diff\n\n");
    }

    // context: the draft

    [Fact]
    public async Task TheDraft_KeepsTheAuthorsRowsAndClaims_ThenAddsTheTriggeredOnes()
    {
        Body(Block(null, "| backend-rule | DONE | done | said so |", "| retired-row |  | done |  |"));
        git.Diff = FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]));

        await RunAsync("context", "42");

        DraftRows().Should().Be(
            "| backend-rule |  | done |  |\n| retired-row |  | done |  |\n| first-caller |  | — |  |\n| ui-rule |  | — |  |");
        Output.Should().Contain("### backend-rule (judgement)\nTriggered by: listed in ## Done\n");
        Output.Should().Contain("### retired-row: not a gated row of .claude/docs/definition-of-done.md\n");
    }

    [Fact]
    public async Task TheDraft_AppliesRulingsAndTheLook()
    {
        Comments(Ruling("ui-rule"), Look());
        git.Ancestors.Add(shown);
        git.Diff = FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]), ("ui/look/a.css", ["x"]));

        await RunAsync("context", "42");

        DraftRows().Should().Be(
            $"| first-caller |  | — |  |\n| ui-rule | DONE | — | {ruling} |\n| look-confirmed | DONE | — | {lookUrl} (Shown at {shown}) |");
    }

    [Fact]
    public async Task TheDraft_AppliesNoRulingOrLookOfAnotherAccount()
    {
        Comments(Outsiders(Ruling("ui-rule")), Outsiders(Look()));
        git.Ancestors.Add(shown);
        git.Diff = FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]), ("ui/look/a.css", ["x"]));

        await RunAsync("context", "42");

        DraftRows().Should().Be("| first-caller |  | — |  |\n| ui-rule |  | — |  |\n| look-confirmed |  | — |  |");
    }

    // context: delta

    [Fact]
    public async Task ADelta_DecidesAgainARowOnlyAnotherAccountRuledOn()
    {
        git.Ancestors.Add(reviewed);
        Body(Block(reviewed, "| first-caller | DONE | done | caller.cs:1 |", "| ui-rule | MISSING | done | ui.ts:2 |"));
        Comments(Outsiders(Ruling("ui-rule")));
        git.Diff = FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]));
        git.After[reviewed] = [Touching("5555555", "tests/a.cs")];

        await RunAsync("context", "42");

        Output.Should().StartWith("mode: delta\n");
        Output.Should().Contain("## Rows to decide again\n\n");
        Output.Should().Contain("### ui-rule (diff)\n");
        DraftRows().Should().EndWith("| ui-rule |  | done |  |");
    }

    [Fact]
    public async Task AReviewedShaThatIsAnAncestor_MakesADelta()
    {
        git.Ancestors.Add(reviewed);
        Body(Block(reviewed,
            "| first-caller | DONE | done | caller.cs:1 |",
            "| ui-rule | MISSING | done | ui.ts:2 |",
            "| backend-rule | MISSING | done | api.cs:3 |",
            "| look-confirmed | MISSING | done | no look @abcdef0 |",
            "| retired-row | MISSING | done | gone |"));
        Comments(Ruling("look-confirmed"));
        git.Diff = FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]), ("api/a.cs", ["Secret"]), ("ui/look/a.css", ["x"]));
        git.After[reviewed] = [Touching("5555555", "ui/rule/b.ts")];

        (await RunAsync("context", "42")).Should().Be(0);

        Output.Should().StartWith("mode: delta\n");
        Output.Should().Contain($"reviewed at: {reviewed}\n");
        Output.Should().Contain($"## Previous ## Done\n\n## Done\n\nReviewed at {reviewed}.\n");
        Output.Should().Contain($"## Changes since 4444444\n\n### 5555555 a change\n{FakeDodGit.DiffOf(("ui/rule/b.ts", ["x"])).TrimEnd()}\n");
        Output.Should().Contain("## Rows to decide again\n\n### first-caller (judgement)\n");
        Output.Should().Contain("### ui-rule (diff)\n");
        Output.Should().Contain("### backend-rule (judgement)\n");
        Output.Should().NotContain("### look-confirmed");
        Output.Should().Contain($"## Diff of the files that triggered a row to decide again\n\n{FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]), ("api/a.cs", ["Secret"])).TrimEnd()}\n\n## Draft");
        DraftRows().Should().Be(
            $"| first-caller |  | done |  |\n| ui-rule |  | done |  |\n| backend-rule |  | done |  |\n| look-confirmed | DONE | done | {ruling} |\n| retired-row |  | done |  |");
        Output.Should().Contain("### retired-row: not a gated row of .claude/docs/definition-of-done.md\n");
    }

    [Fact]
    public async Task ADelta_CarriesTheRowsItDoesNotTrigger_PinnedOnce_AndAddsNewlyTriggeredRows()
    {
        git.Ancestors.Add(reviewed);
        Body(Block(reviewed, "| ui-rule | DONE | done | ui.ts:2 |", "| backend-rule | DONE | done | api.cs:3 @abcdef0 |", $"| look-confirmed | DONE | done | {ruling} |"));
        Comments(Ruling("look-confirmed"));
        git.Diff = FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]), ("api/a.cs", ["Secret"]), ("ui/look/a.css", ["x"]));
        git.After[reviewed] = [Touching("5555555", "tests/a.cs")];

        await RunAsync("context", "42");

        DraftRows().Should().Be(
            $"| ui-rule | DONE | done | ui.ts:2 @4444444 |\n| backend-rule | DONE | done | api.cs:3 @abcdef0 |\n| look-confirmed | DONE | done | {ruling} |\n| first-caller |  | — |  |");
        Output.Should().Contain("## Rows to decide again\n\n### first-caller (judgement)\n");
    }

    [Theory]
    [InlineData(Definition.Path)]
    [InlineData(Definition.TriggersPath)]
    public async Task ADeltaThatEditsTheDefinitionOrItsTable_IsAFullReview(string path)
    {
        git.Ancestors.Add(reviewed);
        Body(Block(reviewed, "| ui-rule | DONE | done | ui.ts:2 |"));
        git.Diff = FakeDodGit.DiffOf(("ui/rule/a.ts", ["x"]));
        git.After[reviewed] = [Touching("5555555", "tests/a.cs"), Touching("6666666", path)];

        await RunAsync("context", "42");

        Output.Should().StartWith($"mode: full\na full review: the change since the reviewed {reviewed} edits {path}\n");
        DraftRows().Should().Be("| ui-rule |  | done |  |\n| first-caller |  | — |  |");
    }

    [Fact]
    public async Task AReviewedLineAfterTheDoneSection_IsNotRead()
    {
        git.Ancestors.Add(reviewed);
        Body($"## Done\n\n{DoneBlock.TableHeader}\n{DoneBlock.TableRule}\n| ui-rule |  | done |  |\n\n## Notes\n\nReviewed at {reviewed}.\n");

        await RunAsync("context", "42");

        Output.Should().StartWith("mode: full\n");
    }

    [Fact]
    public async Task AReviewedShaThatIsNoAncestor_IsAFullReview()
    {
        Body(Block(reviewed, "| ui-rule | DONE | done | ui.ts:2 |"));

        await RunAsync("context", "42");

        Output.Should().StartWith("mode: full\nPR #42");
    }

    // apply

    [Fact]
    public async Task Apply_LeavesEveryRowToTheOwnersCommentsAlone()
    {
        Body(Block(reviewed, "| first-caller | MISSING | done | x |", "| look-confirmed |  | done |  |"));
        Comments(Outsiders(Ruling("first-caller", "look-confirmed")), Outsiders(Look()));
        git.Ancestors.Add(shown);

        (await RunAsync("apply", "42")).Should().Be(1);

        gitHub.Edits.Should().BeEmpty();
    }

    [Fact]
    public async Task Apply_KeepsTheOwnersRulingAndLook_WhenAnotherAccountCommentsLater()
    {
        Body(Block(reviewed, "| first-caller | MISSING | done | x |", "| look-confirmed |  | done |  |"));
        Comments(
            Ruling("first-caller"),
            Look(),
            Outsiders(Ruling("first-caller")) with { Url = "https://c/9" },
            Outsiders(Look("## Look\n\nShown at 9999999.")) with { Url = "https://c/10" });
        git.Ancestors.Add(shown);

        (await RunAsync("apply", "42")).Should().Be(0);

        gitHub.Edits.Should().Equal(Block(
            reviewed, $"| first-caller | DONE | done | {ruling} |", $"| look-confirmed | DONE | done | {lookUrl} (Shown at {shown}) |"));
    }

    [Fact]
    public async Task Apply_MarksTheRulingsRowsDone_AndWritesTheBody()
    {
        Body(Block(reviewed, "| first-caller | MISSING | done | caller.cs:1 |", "| ui-rule | DONE | done | ui.ts:2 |"));
        Comments(new Comment("mira", true, "unrelated", "https://c/0"), Ruling("first-caller", "backend-rule"));

        (await RunAsync("apply", "42")).Should().Be(0);

        gitHub.Edits.Should().Equal(Block(reviewed, $"| first-caller | DONE | done | {ruling} |", "| ui-rule | DONE | done | ui.ts:2 |"));
        Output.Should().Be($"updated PR #42's ## Done{Environment.NewLine}");
    }

    [Fact]
    public async Task Apply_LeavesADoneRowAndTheBodyAlone_AndFailsOnAnOpenRow()
    {
        Body(Block(reviewed, "| first-caller | DONE | done | caller.cs:1 |", "| ui-rule | MISSING | done | ui.ts:2 |"));
        Comments(Ruling("first-caller"), new Comment("mira", true, "## Ruling\n\nno table", "https://c/0"));

        (await RunAsync("apply", "42")).Should().Be(1);

        gitHub.Edits.Should().BeEmpty();
        Output.Should().Be($"ui-rule reads 'MISSING', not DONE{Environment.NewLine}");
    }

    [Fact]
    public async Task Apply_ReadsATableRightUnderTheHeading_ToTheEndOfTheBody()
    {
        Body($"## Done\n{DoneBlock.TableHeader}\n{DoneBlock.TableRule}\n| first-caller | MISSING | done | x |");
        Comments(Ruling("first-caller"));

        (await RunAsync("apply", "42")).Should().Be(0);

        gitHub.Edits.Should().Equal($"## Done\n{DoneBlock.TableHeader}\n{DoneBlock.TableRule}\n| first-caller | DONE | done | {ruling} |");
    }

    [Theory]
    [InlineData("## Done\n\n| Row | Verdict | Claim | Evidence |")]
    [InlineData("## Done\n\n| Row | Verdict | Claim | Evidence |\n| first-caller | MISSING | done | x |\n| first-caller | MISSING | done | y |")]
    public async Task Apply_ReadsNoTableWithoutItsRuleLine(string body)
    {
        Body(body);
        Comments(Ruling("first-caller"));

        (await RunAsync("apply", "42")).Should().Be(1);

        gitHub.Edits.Should().BeEmpty();
    }

    [Fact]
    public async Task Apply_WritesABodyWithCarriageReturnsAsLines()
    {
        Body(Block(reviewed, "| first-caller | MISSING | done | x |").Replace("\n", "\r\n", StringComparison.Ordinal));
        Comments(Ruling("first-caller"));

        (await RunAsync("apply", "42")).Should().Be(0);

        gitHub.Edits.Should().Equal(Block(reviewed, $"| first-caller | DONE | done | {ruling} |"));
    }

    [Fact]
    public async Task Apply_ReadsARulingsTableOnlyUnderItsHeading()
    {
        Body(Block(reviewed, "| first-caller | MISSING | done | x |"));
        Comments(new Comment("mira", true, "Notes:\n\n| Row | Ruling | Scope |\n|---|---|---|\n| first-caller | words | one-off |", "https://c/9"));

        (await RunAsync("apply", "42")).Should().Be(1);

        gitHub.Edits.Should().BeEmpty();
    }

    [Fact]
    public async Task Apply_FailsOnABlockWithoutRows()
    {
        Body("## Done\n\nNothing yet.\n\n## After\n");

        (await RunAsync("apply", "42")).Should().Be(1);

        gitHub.Edits.Should().BeEmpty();
    }

    [Fact]
    public async Task Apply_StopsWithoutADoneSection()
    {
        Body("Closes #7.\n\n```\n## Done\n```\n");

        (await RunAsync("apply", "42")).Should().Be(1);

        Log.Should().Be($"dod: PR #42's body has no ## Done section{Environment.NewLine}");
    }

    [Fact]
    public async Task Apply_StopsWhenTheWorktreeIsNotAtThePrsHead()
    {
        git.HeadSha = shown;

        (await RunAsync("apply", "42")).Should().Be(1);

        Log.Should().Be($"dod: head mismatch: push first{Environment.NewLine}");
    }

    [Fact]
    public async Task Apply_ConfirmsALookNothingChangedSince()
    {
        Body(Block(reviewed, "| look-confirmed |  | done |  |"));
        Comments(Look("## Look\n\nShown at 3333333.\n\nOld."), Look());
        git.Ancestors.Add(shown);
        git.After[shown] = [Touching("5555555", "ui/rule/a.ts")];

        (await RunAsync("apply", "42")).Should().Be(0);

        gitHub.Edits.Should().Equal(Block(reviewed, $"| look-confirmed | DONE | done | {lookUrl} (Shown at {shown}) |"));
    }

    [Fact]
    public async Task Apply_DecidesTheRowTheTableMarksLook()
    {
        Head(Definition.TriggersPath, triggers
            .Replace("\"look\": true, ", "", StringComparison.Ordinal)
            .Replace("\"area\": \"ui\", \"paths\": [\"^ui/rule/\"]", "\"area\": \"ui\", \"look\": true, \"paths\": [\"^ui/rule/\"]", StringComparison.Ordinal));
        Body(Block(reviewed, "| look-confirmed |  | done |  |", "| ui-rule |  | done |  |"));
        Comments(Look());
        git.Ancestors.Add(shown);
        git.After[shown] = [Touching("5555555", "ui/look/a.css")];

        (await RunAsync("apply", "42")).Should().Be(1);

        gitHub.Edits.Should().Equal(Block(reviewed, "| look-confirmed |  | done |  |", $"| ui-rule | DONE | done | {lookUrl} (Shown at {shown}) |"));
    }

    [Fact]
    public async Task Apply_LeavesEveryRowWhenTheTableMarksNoLook()
    {
        Head(Definition.TriggersPath, triggers.Replace("\"look\": true, ", "", StringComparison.Ordinal));
        Body(Block(reviewed, "| look-confirmed |  | done |  |"));
        Comments(Look());
        git.Ancestors.Add(shown);

        (await RunAsync("apply", "42")).Should().Be(1);

        gitHub.Edits.Should().BeEmpty();
    }

    [Fact]
    public async Task Apply_MissesALookALaterChangeChanges()
    {
        Body(Block(reviewed, "| look-confirmed | DONE | done | earlier |"));
        Comments(Look());
        git.Ancestors.Add(shown);
        git.After[shown] = [Touching("5555555", "ui/rule/a.ts"), Touching("6666666", "ui/look/a.css"), Touching("7777777", "ui/look/b.css")];

        (await RunAsync("apply", "42")).Should().Be(1);

        gitHub.Edits.Should().Equal(Block(reviewed, $"| look-confirmed | MISSING | done | 6666666 changes ui/look/a.css after the look's Shown at {shown} |"));
    }

    [Fact]
    public async Task Apply_MissesALookShownAtNoAncestor()
    {
        Body(Block(reviewed, "| look-confirmed |  | done |  |"));
        Comments(Look());

        (await RunAsync("apply", "42")).Should().Be(1);

        gitHub.Edits.Should().Equal(Block(reviewed, $"| look-confirmed | MISSING | done | the look's Shown at {shown} is not an ancestor of HEAD |"));
    }

    [Theory]
    [InlineData("## Look\n\nLooks right, no sha.")]
    [InlineData("Shown at 3333333.\n\nNo heading.")]
    public async Task Apply_LeavesTheLookRowWithoutACurrentLook(string text)
    {
        Body(Block(reviewed, "| look-confirmed |  | done |  |"));
        Comments(Look(text));
        git.Ancestors.Add(shown);

        (await RunAsync("apply", "42")).Should().Be(1);

        gitHub.Edits.Should().BeEmpty();
    }

    [Fact]
    public async Task Apply_IgnoresALookWhenTheRowIsNotListed()
    {
        Body(Block(reviewed, "| ui-rule | DONE | done | ui.ts:2 |"));
        Comments(Look());

        (await RunAsync("apply", "42")).Should().Be(0);

        gitHub.Edits.Should().BeEmpty();
    }
}
