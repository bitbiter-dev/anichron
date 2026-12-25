using Anichron.Tools.NextWork;

namespace Anichron.Tools.Tests.Unit.NextWork;

public sealed class ReportTests
{
    private static readonly string[] States = ["needs-triage", "needs-design", "ready-for-agent", "ready-for-human", "needs-info", "wontfix"];

    private static readonly IssueComment[] NoteThenDecision =
    [
        Comment("2026-01-01", "## Design note\n\n**Hard to reverse:** the public contract."),
        Comment("2026-01-02", "## Decision\n\nThe API writes it."),
    ];

    private static readonly IssueComment[] ApprovalBeforeNote =
    [
        Comment("2026-01-01", "Design approved: an earlier note."),
        Comment("2026-01-02", "## Design note\n\n**Hard to reverse:** nothing."),
    ];

    private static readonly int[] ClaimedNumbers = [301, 302, 303, 304, 306, 307, 308, 309, 310, 2026, 12, 17, 1088, 9, 5, 6];

    private static readonly int[] IdeaNumbers = [9, 3, 7, 1, 5, 2];

    private static readonly IssueComment[] OpenQuestions = [Comment("2026-01-01", "## Open questions\n\n1. Which table?")];

    private static IssueComment Comment(string day, string body) => new(body, DateTimeOffset.Parse($"{day}T00:00:00Z", System.Globalization.CultureInfo.InvariantCulture));

    private static OpenIssue Issue(
        int number,
        string labels = "",
        string? milestone = null,
        int blockedBy = 0,
        int blocking = 0,
        int? parent = null,
        int[]? children = null,
        string? title = null,
        string? author = "mira",
        string[]? assignees = null,
        IssueComment[]? comments = null)
        => new(
            number,
            $"https://github.com/o/r/issues/{number}",
            title ?? $"Issue {number}",
            "",
            author,
            labels.Split(',', StringSplitOptions.RemoveEmptyEntries),
            milestone,
            assignees ?? [],
            blockedBy,
            blocking,
            parent,
            children ?? [],
            comments ?? []);

    private static Snapshot Of(params OpenIssue[] issues) => new(
        issues, [], [], [], States, issues.Select(i => i.Number).ToHashSet());

    private static string Render(Snapshot snapshot, Filters? filters = null) => Report.Render(snapshot, filters ?? Filters.None);

    /// <summary>The report's fixture: every table, rank and exclusion at once.</summary>
    private static Snapshot Fixture()
    {
        OpenIssue[] issues =
        [
            Issue(501, "ready-for-agent,alpha", "Epic A"),
            Issue(502, "ready-for-agent,alpha", "Epic A", blocking: 2, title: "Issue 502 | piped"),
            Issue(503, "ready-for-agent,alpha", "Epic A", blockedBy: 1),
            Issue(510, "ready-for-agent,alpha", "Epic B"),
            Issue(511, "ready-for-agent,alpha"),
            Issue(512, "ready-for-agent,v1.0"),
            Issue(520, "needs-design,alpha", "Epic A"),
            Issue(521, "needs-design,alpha", comments: NoteThenDecision),
            Issue(522, "needs-design,alpha", blockedBy: 1),
            Issue(530, "needs-triage,alpha", "Epic A", children: [531]),
            Issue(531, "ready-for-agent,alpha", "Epic A", parent: 530),
            Issue(540, "needs-triage,alpha"),
            Issue(541, "needs-design,alpha", comments: OpenQuestions),
            Issue(542, "ready-for-human,alpha", "Epic A", comments: OpenQuestions),
            Issue(543, "ready-for-human,v1.0"),
            Issue(544, "ready-for-human,alpha", blockedBy: 2),
            Issue(545, "ready-for-human"),
            Issue(546, "ready-for-human,alpha", assignees: ["mira"]),
            Issue(550, "enhancement,alpha", author: "github-actions"),
            Issue(551, "idea"),
            Issue(552, "ready-for-agent"),
            Issue(553, "needs-triage"),
            Issue(560, "ready-for-agent,high-priority"),
            Issue(561, "ready-for-agent,alpha,high-priority"),
            Issue(562, "ready-for-human,high-priority"),
            Issue(563, "needs-triage,high-priority", children: [564]),
            Issue(564, "needs-triage", parent: 563, children: [565]),
            Issue(565, "ready-for-agent", parent: 564),
            Issue(570, "ready-for-agent,beta"),
            Issue(580, "ready-for-agent,alpha"),
            Issue(590, "wayfinder:map,alpha"),
            Issue(591, title: "Dependency Dashboard", author: "anichron-renovate"),
            Issue(593, title: "Dependency Dashboard"),
            Issue(592, title: "Action Required: Fix Renovate Configuration", author: "anichron-renovate"),
        ];
        return new Snapshot(
            issues,
            [
                new("Epic A", "Order: #501 → #999 (done) → #520 → #502 (#503 later) → #530. See #issuecomment-1."),
                new("Epic B", "Order: #510 → #501 (in Epic A)"),
            ],
            [new(601, "feat: on it (#561)", "x", []), new(602, "feat: also on it", "580-y", [])],
            ["master", "feat/306-307-later"],
            States,
            issues.Where(i => i.Number != 570).Select(i => i.Number).ToHashSet());
    }

    [Fact]
    public void TheReport_ClassifiesRanksAndRendersEveryTable()
    {
        Render(Fixture()).Should().Be("""
            ## High priority

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #560 | Issue 560 | high-priority | ready; no milestone |
            | #562 | Issue 562 | high-priority | ready; no milestone |
            | #565 | Issue 565 |  | ready; no milestone; child of #564 |

            3 issues.

            ## Ready to implement

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #501 | Issue 501 | alpha | ready; Epic A, order 1 |
            | #510 | Issue 510 | alpha | ready; Epic B, order 1 |
            | #502 | Issue 502 \| piped | alpha | ready; Epic A, order 3; blocks 2 |
            | #511 | Issue 511 | alpha | ready; no milestone |
            | #531 | Issue 531 | alpha | ready; Epic A, not in its order; child of #530 |
            | #512 | Issue 512 | v1.0 | ready; no milestone |

            6 issues.

            ## Needs a design (`/design-issue <n>`)

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #520 | Issue 520 | alpha | needs-design, no note; Epic A, order 2 |
            | #521 | Issue 521 | alpha | note awaits revision to its decision; no milestone |

            2 issues.

            ## Needs grilling with the maintainer

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #540 | Issue 540 | alpha | needs-triage; no milestone |
            | #541 | Issue 541 | alpha | open questions unanswered; no milestone |

            2 issues.

            ## Ready for the maintainer

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #542 | Issue 542 | alpha | ready; Epic A, not in its order |
            | #543 | Issue 543 | v1.0 | ready; no milestone |

            2 issues.

            ## No release label

            | # | Title | State | Labels | Why |
            |---|-------|-------|--------|-----|
            | #552 | Issue 552 | Ready |  | ready; no milestone |
            | #553 | Issue 553 | Grilling |  | needs-triage; no milestone |
            | #545 | Issue 545 | Human |  | ready; no milestone |

            3 issues.

            ## Ideas

            | # | Title | Labels |
            |---|-------|--------|
            | #551 | Issue 551 | idea |

            1 issue.

            **Also noted:**

            - #503 Issue 503: blocked by 1
            - #522 Issue 522: blocked by 1, needs a design
            - #544 Issue 544: blocked by 2
            - #550 Issue 550: no state label
            - #570 Issue 570: fails readiness
            - #592 Action Required: Fix Renovate Configuration: no state label
            - #593 Dependency Dashboard: no state label

            """);
    }

    [Fact]
    public void FiltersNarrowEveryTable_ButKeepHighPriority()
    {
        Render(Fixture(), new Filters(["v1.0"], [], ["ready"])).Should().Be("""
            ## High priority

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #560 | Issue 560 | high-priority | ready; no milestone |
            | #562 | Issue 562 | high-priority | ready; no milestone |
            | #565 | Issue 565 |  | ready; no milestone; child of #564 |

            3 issues.

            ## Ready to implement

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #512 | Issue 512 | v1.0 | ready; no milestone |

            1 issue.

            **Also noted:** none.

            """);
    }

    [Fact]
    public void EmptyOptionalTables_AreLeftOut()
    {
        Render(Fixture(), new Filters(["v1.0"], [], [])).Should().Be("""
            ## High priority

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #560 | Issue 560 | high-priority | ready; no milestone |
            | #562 | Issue 562 | high-priority | ready; no milestone |
            | #565 | Issue 565 |  | ready; no milestone; child of #564 |

            3 issues.

            ## Ready to implement

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #512 | Issue 512 | v1.0 | ready; no milestone |

            1 issue.

            ## Needs a design (`/design-issue <n>`)

            None.

            ## Needs grilling with the maintainer

            None.

            ## Ready for the maintainer

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #543 | Issue 543 | v1.0 | ready; no milestone |

            1 issue.

            **Also noted:** none.

            """);
    }

    [Fact]
    public void AnEmptyReadyForTheMaintainerTable_SaysNone()
    {
        Section(Render(Fixture(), new Filters(["beta"], [], [])), "## Ready for the maintainer")
            .Should().Be("## Ready for the maintainer\n\nNone.\n");
    }

    [Fact]
    public void AnEmptyOptionalTableNamedByTable_SaysNone()
    {
        Render(Fixture(), new Filters(["v1.0"], [], ["ideas"])).Should().Be("""
            ## High priority

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #560 | Issue 560 | high-priority | ready; no milestone |
            | #562 | Issue 562 | high-priority | ready; no milestone |
            | #565 | Issue 565 |  | ready; no milestone; child of #564 |

            3 issues.

            ## Ideas

            None.

            **Also noted:** none.

            """);
    }

    [Fact]
    public void AMilestoneFilter_NarrowsTheTables()
    {
        Render(Fixture(), new Filters([], ["Epic B"], ["ready", "grilling"])).Should().Be("""
            ## High priority

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #560 | Issue 560 | high-priority | ready; no milestone |
            | #562 | Issue 562 | high-priority | ready; no milestone |
            | #565 | Issue 565 |  | ready; no milestone; child of #564 |

            3 issues.

            ## Ready to implement

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #510 | Issue 510 | alpha | ready; Epic B, order 1 |

            1 issue.

            ## Needs grilling with the maintainer

            None.

            **Also noted:** none.

            """);
    }

    private static string Why(string report, int number)
        => report.Split('\n').Single(line => line.StartsWith($"| #{number} |", StringComparison.Ordinal) || line.StartsWith($"- #{number} ", StringComparison.Ordinal));

    [Theory]
    [InlineData("", "needs-design, no note")]
    [InlineData("decision", "note awaits revision to its decision")]
    [InlineData("approval-before-note", "note awaits review")]
    public void ADesignCandidate_SaysWhatItsNoteNeeds(string thread, string reason)
    {
        var comments = thread switch
        {
            "decision" => NoteThenDecision,
            "approval-before-note" => ApprovalBeforeNote,
            _ => [],
        };

        Why(Render(Of(Issue(1, "needs-design,alpha", comments: comments))), 1)
            .Should().Be($"| #1 | Issue 1 | alpha | {reason}; no milestone |");
    }

    [Fact]
    public void OnlyTheLatestOfTwoNotesCounts()
    {
        var report = Render(Of(
            Issue(1, "needs-design,alpha", comments:
            [
                Comment("2026-01-01", "## Design note\n\n**Hard to reverse:** the schema."),
                Comment("2026-01-02", "## Decision\n\nThe new table."),
                Comment("2026-01-03", "## Design note (revised)\n\n**Hard to reverse:** nothing."),
                Comment("2026-01-04", "  **Design approved**: the options are real."),
            ]),
            Issue(2, "needs-design,alpha", comments:
            [
                Comment("2026-01-01", "## Design note\n\nOne."),
                Comment("2026-01-02", "Design approved."),
                Comment("2026-01-03", "## Design note\n\nTwo."),
                Comment("2026-01-03", "Design approved, at the same moment."),
            ])));

        Why(report, 1).Should().Be("- #1 Issue 1: note approved, still needs-design");
        Why(report, 2).Should().Be("| #2 | Issue 2 | alpha | note awaits review; no milestone |");
    }

    [Fact]
    public void AnApprovalMustOpenItsComment()
    {
        Why(Render(Of(Issue(1, "needs-design,alpha", comments:
            [
                Comment("2026-01-01", "## Design note\n\nOne."),
                Comment("2026-01-02", "Looks fine.\nDesign approved."),
            ]))), 1)
            .Should().Be("| #1 | Issue 1 | alpha | note awaits review; no milestone |");
    }

    [Fact]
    public void AnApprovedNoteOnABlockedIssue_IsNotedAsApproved()
    {
        Why(Render(Of(Issue(1, "needs-design,alpha", blockedBy: 2, comments:
            [
                Comment("2026-01-01", "## Design note\n\nOne."),
                Comment("2026-01-02", "design APPROVED"),
            ]))), 1)
            .Should().Be("- #1 Issue 1: note approved, still needs-design");
    }

    [Theory]
    [InlineData("## Decision\n\nThe new table.", "| #1 | Issue 1 | alpha | needs-design, no note; no milestone |")]
    [InlineData("Design approved.", "| #1 | Issue 1 | alpha | open questions unanswered; no milestone |")]
    [InlineData("A heading later:\n## Decisions\n", "| #1 | Issue 1 | alpha | open questions unanswered; no milestone |")]
    public void OnlyADecisionAnswersOpenQuestions(string answer, string row)
    {
        Why(Render(Of(Issue(1, "needs-design,alpha", comments: [.. OpenQuestions, Comment("2026-01-02", answer)]))), 1)
            .Should().Be(row);
    }

    [Fact]
    public void OpenQuestionsWithNothingAfter_EvenAtTheSameMoment_AreOpen()
    {
        Why(Render(Of(Issue(1, "needs-design,alpha", comments: [.. OpenQuestions, Comment("2026-01-01", "## Decision\n\nSame moment.")]))), 1)
            .Should().Be("| #1 | Issue 1 | alpha | open questions unanswered; no milestone |");
    }

    [Theory]
    [InlineData(null, "| #1 | Issue 1 | alpha | open objection; no milestone |")]
    [InlineData("## Decision\n\nNo flag.", "| #1 | Issue 1 | alpha | needs-design, no note; no milestone |")]
    [InlineData("Design approved.", "| #1 | Issue 1 | alpha | needs-design, no note; no milestone |")]
    [InlineData("Fine by me.", "| #1 | Issue 1 | alpha | open objection; no milestone |")]
    public void AnObjection_IsOpenUntilADecisionOrApproval(string? answer, string row)
    {
        IssueComment[] comments = answer is null
            ? [Comment("2026-01-01", "## Objection\n\n**Asked to:** add a flag.")]
            : [Comment("2026-01-01", "## Objection\n\n**Asked to:** add a flag."), Comment("2026-01-02", answer)];

        Why(Render(Of(Issue(1, "needs-design,alpha", comments: comments))), 1).Should().Be(row);
    }

    [Fact]
    public void OpenQuestionsComeBeforeAnObjection()
    {
        Why(Render(Of(Issue(1, "needs-design,alpha", comments:
            [Comment("2026-01-01", "## Objection\n\nNo."), Comment("2026-01-02", "## Open questions\n\n1. Why?")]))), 1)
            .Should().Be("| #1 | Issue 1 | alpha | open questions unanswered; no milestone |");
    }

    [Fact]
    public void AReadyIssue_IgnoresItsThread()
    {
        Why(Render(Of(Issue(1, "ready-for-agent,alpha", comments: [.. OpenQuestions, Comment("2026-01-02", "## Objection\n\nNo.")]))), 1)
            .Should().Be("| #1 | Issue 1 | alpha | ready; no milestone |");
    }

    [Theory]
    [InlineData("needs-triage,needs-design", "| #1 | Issue 1 | alpha | needs-triage; no milestone |")]
    [InlineData("needs-design,ready-for-agent", "- #1 Issue 1: state labels needs-design, ready-for-agent")]
    [InlineData("enhancement", "- #1 Issue 1: no state label")]
    public void StateLabels_DecideWhereAnIssueGoes(string labels, string row)
    {
        Why(Render(Of(Issue(1, labels + ",alpha"))), 1).Should().Be(row);
    }

    [Theory]
    [InlineData("needs-info")]
    [InlineData("wontfix")]
    [InlineData("release-record")]
    [InlineData("wayfinder:map")]
    public void SkippedLabels_LeaveAnIssueOut(string label)
    {
        Render(Of(Issue(1, $"ready-for-agent,alpha,{label}"))).Should().NotContain("#1");
    }

    [Fact]
    public void ALabelThatOnlyStartsLikeWayfinder_IsNotSkipped()
    {
        Render(Of(Issue(1, "ready-for-agent,alpha,my-wayfinder:map"))).Should().Contain("| #1 |");
    }

    [Fact]
    public void AnIssueWithAStateButNoWork_IsLeftOut()
    {
        Render(Of(Issue(1, "needs-info-later,needs-triage-done,alpha")) with { StateLabels = ["needs-info-later"] })
            .Should().NotContain("#1");
    }

    [Fact]
    public void ReleaseLabels_RankByVersion_TheEarliestOfAnIssueCounting()
    {
        var report = Render(Of(
            Issue(1, "ready-for-agent,v2.0"),
            Issue(2, "ready-for-agent,v1.10"),
            Issue(3, "ready-for-agent,v1.2"),
            Issue(4, "ready-for-agent,v1.0"),
            Issue(5, "ready-for-agent,beta"),
            Issue(6, "ready-for-agent,v1.10,alpha"),
            Issue(7, "ready-for-agent,v1"),
            Issue(8, "ready-for-agent,v1.2.3"),
            Issue(9, "ready-for-agent,xv1.2")));

        Rows(Section(report, "## Ready to implement")).Should().Equal(6, 5, 4, 3, 2, 1);
        Rows(Section(report, "## No release label")).Should().Equal(7, 8, 9);
    }

    [Fact]
    public void WithinARelease_OrderThenBlockingThenNumberRank()
    {
        var snapshot = Of(
            Issue(1, "ready-for-agent,alpha", "Epic"),
            Issue(2, "ready-for-agent,alpha", "Epic", blocking: 1),
            Issue(3, "ready-for-agent,alpha", "Epic", blocking: 3),
            Issue(4, "ready-for-agent,alpha", "Epic"),
            Issue(5, "ready-for-agent,alpha", "Other"),
            Issue(6, "ready-for-agent,alpha", "Epic")) with
        {
            Milestones = [new("Epic", "#6, then #4 and #6 again"), new("Other", null), new("Unused", "#5")],
        };

        var report = Render(snapshot);

        Rows(Section(report, "## Ready to implement")).Should().Equal(6, 4, 3, 2, 1, 5);
        Why(report, 6).Should().Be("| #6 | Issue 6 | alpha | ready; Epic, order 1 |");
        Why(report, 4).Should().Be("| #4 | Issue 4 | alpha | ready; Epic, order 2 |");
        Why(report, 5).Should().Be("| #5 | Issue 5 | alpha | ready; Other, not in its order |");
    }

    [Fact]
    public void AnOrderSkipsClosedIssues()
    {
        var report = Render(Of(Issue(1, "ready-for-agent,alpha", "Epic")) with { Milestones = [new("Epic", "#9 → #1")] });

        Why(report, 1).Should().Be("| #1 | Issue 1 | alpha | ready; Epic, order 1 |");
    }

    [Fact]
    public void ATable_ShowsAtMostTen()
    {
        var report = Render(Of([.. Enumerable.Range(1, 11).Select(n => Issue(n, "ready-for-agent,alpha"))]));

        var ready = Section(report, "## Ready to implement");
        Rows(ready).Should().Equal(Enumerable.Range(1, 10));
        ready.Should().EndWith("\n\n10 of 11 shown.\n");
    }

    [Fact]
    public void TenRows_AreAllShown()
    {
        Section(Render(Of([.. Enumerable.Range(1, 10).Select(n => Issue(n, "ready-for-agent,alpha"))])), "## Ready to implement")
            .Should().EndWith("| #10 | Issue 10 | alpha | ready; no milestone |\n\n10 issues.\n");
    }

    [Fact]
    public void Ideas_ShowTheFiveLowestNumbered()
    {
        var ideas = Section(Render(Of([.. IdeaNumbers.Select(n => Issue(n, "idea"))])), "## Ideas");

        Rows(ideas).Should().Equal(1, 2, 3, 5, 7);
        ideas.Should().EndWith("\n\n5 of 6 shown.\n");
    }

    [Fact]
    public void TheNoReleaseTable_ShowsEveryRow()
    {
        Rows(Section(Render(Of([.. Enumerable.Range(1, 12).Select(n => Issue(n, "needs-triage"))])), "## No release label"))
            .Should().HaveCount(12);
    }

    [Fact]
    public void TheNoReleaseTable_ListsReadyThenDesignThenGrilling()
    {
        var report = Render(Of(Issue(1, "needs-triage"), Issue(2, "needs-design"), Issue(3, "ready-for-agent")));

        Rows(Section(report, "## No release label")).Should().Equal(3, 2, 1);
        Why(report, 2).Should().Be("| #2 | Issue 2 | Design |  | needs-design, no note; no milestone |");
    }

    [Fact]
    public void HighPriority_ListsANotedIssueAsAlsoNoted_AndAnIdea()
    {
        var report = Render(Of(Issue(1, "ready-for-agent,high-priority", blockedBy: 1), Issue(2, "idea,high-priority")));

        Why(report, 1).Should().Be("| #1 | Issue 1 | high-priority | also noted: blocked by 1 |");
        Why(report, 2).Should().Be("| #2 | Issue 2 | idea, high-priority | idea; no milestone |");
        report.Should().Contain("**Also noted:** none.").And.NotContain("## Ideas");
    }

    [Fact]
    public void HighPriority_ListsAChildOnce_AndIgnoresAMissingChild()
    {
        var report = Render(Of(
            Issue(1, "needs-triage,high-priority", children: [3, 99]),
            Issue(2, "needs-triage,high-priority", children: [3]),
            Issue(3, "ready-for-agent,high-priority", parent: 1)));

        Rows(Section(report, "## High priority")).Should().Equal(3);
    }

    [Fact]
    public void HighPriority_RanksAReleaseAfterNone()
    {
        Rows(Section(Render(Of(Issue(1, "ready-for-agent,alpha,high-priority"), Issue(2, "ready-for-agent,high-priority"))), "## High priority"))
            .Should().Equal(2, 1);
    }

    [Fact]
    public void ACellEscapesEveryPipe()
    {
        Why(Render(Of(Issue(1, "ready-for-agent,alpha", "A|B", title: "x | y | z"))), 1)
            .Should().Be(@"| #1 | x \| y \| z | alpha | ready; A\|B, not in its order |");
    }

    [Fact]
    public void ADeletedAuthorsDashboard_IsNoted()
    {
        Why(Render(Of(Issue(1, title: "Dependency Dashboard", author: null))), 1).Should().Be("- #1 Dependency Dashboard: no state label");
    }

    [Fact]
    public void RenovatesDashboard_IsLeftOutWhateverTheLoginsCase()
    {
        Render(Of(Issue(1, title: "Dependency Dashboard", author: "RenovateBot"))).Should().NotContain("#1");
    }

    [Fact]
    public void OpenPrsWorktreesAndAssignees_HideAnIssueInProgress()
    {
        var snapshot = Of([.. ClaimedNumbers
            .Select(n => Issue(n, "needs-triage,high-priority", assignees: n == 308 ? ["mira", "alice"] : null))]) with
        {
            PullRequests =
            [
                new(401, "feat: closes by keyword", "closing", [301]),
                new(402, "feat: named in the title (#302)", "named", []),
                new(403, "docs: a note", "docs/303-note", []),
                new(404, "feat: both (#301, #309)", "301-again", [301]),
                new(405, "chore(deps): Bump, after #304 (#9)", "dependabot/npm-3004a", []),
                new(406, "feat: (#310) in the middle", "a/b-5-c", []),
                new(1000, "feat: sorted as text", "301-310-x", []),
                new(1001, "feat: no issue is this big (#99999999999)", "99999999999-x", []),
            ],
            WorktreeBranches = ["master", "feat/306-307-later", "2026-12-17-cleanup", "fix/2026-12-17-1088-x", "6/7"],
        };

        Rows(Section(Render(snapshot), "## High priority")).Should().Equal(5, 6, 12, 17, 304, 2026);
    }

    [Fact]
    public void AnIssueInProgress_IsInNoTable()
    {
        Render(Of(Issue(1, "ready-for-agent,alpha", assignees: ["mira"]), Issue(2, "ready-for-agent,high-priority")) with { WorktreeBranches = ["feat/2-x"] })
            .Should().NotContain("#1").And.NotContain("#2").And.NotContain("## High priority");
    }

    [Fact]
    public void AHighPriorityParentInProgress_LeavesItsChildrenToTheirOwnTables()
    {
        var snapshot = Of(Issue(1, "needs-triage,high-priority", children: [2]), Issue(2, "ready-for-agent,alpha", parent: 1));
        var report = Render(snapshot with { WorktreeBranches = ["feat/1-x"] });

        report.Should().NotContain("## High priority").And.NotContain("| #1 |");
        Why(report, 2).Should().Be("| #2 | Issue 2 | alpha | ready; no milestone; child of #1 |");
    }

    [Theory]
    [InlineData("ready-for-agent")]
    [InlineData("ready-for-human")]
    public void AReadyIssueTheReadinessScriptFails_IsNoted(string label)
    {
        Why(Render(Of(Issue(1, $"{label},alpha")) with { PassReadiness = new HashSet<int>() }), 1)
            .Should().Be("- #1 Issue 1: fails readiness");
    }

    [Fact]
    public void AReadyForHumanIssue_SkipsItsThread()
    {
        Why(Render(Of(Issue(1, "ready-for-human,alpha", comments: OpenQuestions))), 1)
            .Should().Be("| #1 | Issue 1 | alpha | ready; no milestone |");
    }

    [Fact]
    public void AnotherHeadingAfterANoteOrObjection_SettlesNothing()
    {
        var report = Render(Of(
            Issue(1, "needs-design,alpha", comments: [Comment("2026-01-01", "## Design note\n\nOne."), Comment("2026-01-02", "## Notes\n\nTwo.")]),
            Issue(2, "needs-design,alpha", comments: [Comment("2026-01-01", "## Objection\n\nNo."), Comment("2026-01-02", "## Notes\n\nTwo.")])));

        Why(report, 1).Should().Be("| #1 | Issue 1 | alpha | note awaits review; no milestone |");
        Why(report, 2).Should().Be("| #2 | Issue 2 | alpha | open objection; no milestone |");
    }

    [Theory]
    [InlineData("ready", "## Ready to implement")]
    [InlineData("design", "## Needs a design (`/design-issue <n>`)")]
    [InlineData("grilling", "## Needs grilling with the maintainer")]
    [InlineData("human", "## Ready for the maintainer")]
    [InlineData("no-release", "## No release label")]
    [InlineData("ideas", "## Ideas")]
    public void ATableNamedAlone_IsTheOnlyTablePrinted(string table, string heading)
    {
        var report = Render(Fixture(), new Filters([], [], [table]));

        report.Split('\n').Where(line => line.StartsWith("## ", StringComparison.Ordinal))
            .Should().Equal("## High priority", heading);
    }

    [Fact]
    public void NotedAlone_PrintsOnlyAlsoNoted()
    {
        var report = Render(Fixture(), new Filters([], [], ["noted"]));

        report.Split('\n').Where(line => line.StartsWith("## ", StringComparison.Ordinal)).Should().Equal("## High priority");
        report.Should().Contain("- #503 Issue 503: blocked by 1\n");
    }

    private static string Section(string report, string heading)
    {
        var start = report.IndexOf(heading + "\n", StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, $"the report has {heading}");
        var end = report.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        var notes = report.IndexOf("\n**Also noted", start, StringComparison.Ordinal);
        return report[start..(end < 0 ? notes : Math.Min(end, notes))];
    }

    private static IEnumerable<int> Rows(string table)
        => table.Split('\n').Where(line => line.StartsWith("| #", StringComparison.Ordinal) && char.IsAsciiDigit(line[3]))
            .Select(line => int.Parse(line[3..line.IndexOf(' ', 3)], System.Globalization.CultureInfo.InvariantCulture));
}
