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
        int[]? blockedBy = null,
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
            blockedBy ?? [],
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
            Issue(502, "ready-for-agent,alpha", "Epic A", title: "Issue 502 | piped"),
            Issue(503, "ready-for-agent,alpha", "Epic A", blockedBy: [502]),
            Issue(510, "ready-for-agent,alpha", "Epic B"),
            Issue(511, "ready-for-agent,alpha"),
            Issue(512, "ready-for-agent,v1.0"),
            Issue(520, "needs-design,alpha", "Epic A"),
            Issue(521, "needs-design,alpha", comments: NoteThenDecision),
            Issue(522, "needs-design,alpha", blockedBy: [502, 501]),
            Issue(530, "needs-triage,alpha", "Epic A", children: [531]),
            Issue(531, "ready-for-agent,alpha", "Epic A", parent: 530),
            Issue(540, "needs-triage,alpha"),
            Issue(541, "needs-design,alpha", comments: OpenQuestions),
            Issue(542, "ready-for-human,alpha", "Epic A", comments: OpenQuestions),
            Issue(543, "ready-for-human,v1.0"),
            Issue(544, "ready-for-human,alpha", blockedBy: [561]),
            Issue(545, "ready-for-human"),
            Issue(546, "ready-for-human,alpha", assignees: ["mira"]),
            Issue(550, "enhancement,alpha", author: "github-actions"),
            Issue(551, "idea"),
            Issue(554, "needs-info,v1.0"),
            Issue(555, "ready-for-agent", assignees: ["alice"]),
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

            | # | Title | Status | Labels | Why |
            |---|-------|--------|--------|-----|
            | #560 | Issue 560 | Ready | high-priority | ready; no milestone |
            | #562 | Issue 562 | Ready for maintainer | high-priority | ready; no milestone |
            | #563 | Issue 563 | Parent | needs-triage, high-priority | open sub-issues #564; no milestone |
            | #564 | Issue 564 | Parent | needs-triage | open sub-issues #565; no milestone; child of #563 |
            | #565 | Issue 565 | Ready |  | ready; no milestone; child of #564 |

            5 issues.

            ## Ready to implement

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #501 | Issue 501 | alpha | ready; Epic A, order 1; blocks #522 |
            | #510 | Issue 510 | alpha | ready; Epic B, order 1 |
            | #502 | Issue 502 \| piped | alpha | ready; Epic A, order 3; blocks #503, #522 |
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
            | #541 | Issue 541 | needs-design, alpha | open questions unanswered; no milestone |

            2 issues.

            ## Ready for the maintainer

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #542 | Issue 542 | alpha | ready; Epic A, not in its order |
            | #543 | Issue 543 | v1.0 | ready; no milestone |

            2 issues.

            ## In progress

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #561 | Issue 561 | ready-for-agent, alpha, high-priority | PR #601; no milestone; blocks #544 |
            | #546 | Issue 546 | ready-for-human, alpha | assigned to mira; no milestone |
            | #580 | Issue 580 | ready-for-agent, alpha | PR #602; no milestone |
            | #555 | Issue 555 | ready-for-agent | assigned to alice; no milestone |

            4 issues.

            ## Blocked

            | # | Title | Blocked by | Labels | Why |
            |---|-------|------------|--------|-----|
            | #503 | Issue 503 | #502 | ready-for-agent, alpha | otherwise ready; Epic A, order 4 |
            | #522 | Issue 522 | #501, #502 | needs-design, alpha | needs a design; no milestone |
            | #544 | Issue 544 | #561 | ready-for-human, alpha | otherwise ready; no milestone |

            3 issues.

            ## Needs info

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #554 | Issue 554 | v1.0 | needs-info; no milestone |

            1 issue.

            ## Needs relabelling

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #550 | Issue 550 | enhancement, alpha | no state label; no milestone |
            | #570 | Issue 570 | ready-for-agent, beta | fails readiness; no milestone |

            2 issues.

            ## Parents

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #530 | Issue 530 | needs-triage, alpha | open sub-issues #531; Epic A, order 5 |

            1 issue.

            ## Ideas

            | # | Title | Labels |
            |---|-------|--------|
            | #551 | Issue 551 | idea |

            1 issue.

            ## No release label

            | # | Title | Status | Labels | Why |
            |---|-------|--------|--------|-----|
            | #552 | Issue 552 | Ready |  | ready; no milestone |
            | #553 | Issue 553 | Needs grilling |  | needs-triage; no milestone |
            | #545 | Issue 545 | Ready for maintainer |  | ready; no milestone |
            | #555 | Issue 555 | In progress | ready-for-agent | assigned to alice; no milestone |
            | #592 | Action Required: Fix Renovate Configuration | Needs relabelling |  | no state label; no milestone |
            | #593 | Dependency Dashboard | Needs relabelling |  | no state label; no milestone |

            6 issues.

            """);
    }

    [Fact]
    public void AReleaseFilter_KeepsHighPriorityInProgressAndNoRelease_AndLeavesEmptyOptionalTablesOut()
    {
        Render(Fixture(), new Filters(["v2.0"], [], [])).Should().Be("""
            ## High priority

            | # | Title | Status | Labels | Why |
            |---|-------|--------|--------|-----|
            | #560 | Issue 560 | Ready | high-priority | ready; no milestone |
            | #562 | Issue 562 | Ready for maintainer | high-priority | ready; no milestone |
            | #563 | Issue 563 | Parent | needs-triage, high-priority | open sub-issues #564; no milestone |
            | #564 | Issue 564 | Parent | needs-triage | open sub-issues #565; no milestone; child of #563 |
            | #565 | Issue 565 | Ready |  | ready; no milestone; child of #564 |

            5 issues.

            ## Ready to implement

            None.

            ## Needs a design (`/design-issue <n>`)

            None.

            ## Needs grilling with the maintainer

            None.

            ## Ready for the maintainer

            None.

            ## In progress

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #561 | Issue 561 | ready-for-agent, alpha, high-priority | PR #601; no milestone; blocks #544 |
            | #546 | Issue 546 | ready-for-human, alpha | assigned to mira; no milestone |
            | #580 | Issue 580 | ready-for-agent, alpha | PR #602; no milestone |
            | #555 | Issue 555 | ready-for-agent | assigned to alice; no milestone |

            4 issues.

            ## Blocked

            None.

            ## No release label

            | # | Title | Status | Labels | Why |
            |---|-------|--------|--------|-----|
            | #552 | Issue 552 | Ready |  | ready; no milestone |
            | #553 | Issue 553 | Needs grilling |  | needs-triage; no milestone |
            | #545 | Issue 545 | Ready for maintainer |  | ready; no milestone |
            | #555 | Issue 555 | In progress | ready-for-agent | assigned to alice; no milestone |
            | #592 | Action Required: Fix Renovate Configuration | Needs relabelling |  | no state label; no milestone |
            | #593 | Dependency Dashboard | Needs relabelling |  | no state label; no milestone |

            6 issues.

            """);
    }

    [Fact]
    public void FiltersNarrowATable_ButKeepHighPriority()
    {
        Render(Fixture(), new Filters(["v1.0"], [], ["ready"])).Should().Be("""
            ## High priority

            | # | Title | Status | Labels | Why |
            |---|-------|--------|--------|-----|
            | #560 | Issue 560 | Ready | high-priority | ready; no milestone |
            | #562 | Issue 562 | Ready for maintainer | high-priority | ready; no milestone |
            | #563 | Issue 563 | Parent | needs-triage, high-priority | open sub-issues #564; no milestone |
            | #564 | Issue 564 | Parent | needs-triage | open sub-issues #565; no milestone; child of #563 |
            | #565 | Issue 565 | Ready |  | ready; no milestone; child of #564 |

            5 issues.

            ## Ready to implement

            | # | Title | Labels | Why |
            |---|-------|--------|-----|
            | #512 | Issue 512 | v1.0 | ready; no milestone |

            1 issue.

            """);
    }

    [Fact]
    public void AnEmptyOptionalTableNamedByTable_SaysNone()
    {
        Section(Render(Fixture(), new Filters(["v1.0"], [], ["ideas"])), "## Ideas").Should().Be("## Ideas\n\nNone.\n");
    }

    [Fact]
    public void AMilestoneFilter_NarrowsEveryTableButHighPriorityAndInProgress()
    {
        var report = Render(Fixture(), new Filters([], ["Epic B"], []));

        Rows(Section(report, "## High priority")).Should().Equal(560, 562, 563, 564, 565);
        Rows(Section(report, "## Ready to implement")).Should().Equal(510);
        Section(report, "## Needs grilling with the maintainer").Should().EndWith("\n\nNone.\n");
        Rows(Section(report, "## In progress")).Should().Equal(561, 546, 580, 555);
        Section(report, "## No release label").Should().EndWith("\n\nNone.\n");
    }

    private static string Why(string report, int number)
        => report.Split('\n').Single(line => line.StartsWith($"| #{number} |", StringComparison.Ordinal));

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

        Why(report, 1).Should().Be("| #1 | Issue 1 | needs-design, alpha | note approved, still needs-design; no milestone |");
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
    public void AnApprovedNoteOnABlockedIssue_NeedsRelabelling()
    {
        Why(Render(Of(Issue(1, "needs-design,alpha", blockedBy: [9, 8], comments:
            [
                Comment("2026-01-01", "## Design note\n\nOne."),
                Comment("2026-01-02", "design APPROVED"),
            ]))), 1)
            .Should().Be("| #1 | Issue 1 | needs-design, alpha | note approved, still needs-design; no milestone; blocked by #8, #9 |");
    }

    [Theory]
    [InlineData("## Decision\n\nThe new table.", "| #1 | Issue 1 | alpha | needs-design, no note; no milestone |")]
    [InlineData("Design approved.", "| #1 | Issue 1 | needs-design, alpha | open questions unanswered; no milestone |")]
    [InlineData("A heading later:\n## Decisions\n", "| #1 | Issue 1 | needs-design, alpha | open questions unanswered; no milestone |")]
    public void OnlyADecisionAnswersOpenQuestions(string answer, string row)
    {
        Why(Render(Of(Issue(1, "needs-design,alpha", comments: [.. OpenQuestions, Comment("2026-01-02", answer)]))), 1)
            .Should().Be(row);
    }

    [Fact]
    public void OpenQuestionsWithNothingAfter_EvenAtTheSameMoment_AreOpen()
    {
        Why(Render(Of(Issue(1, "needs-design,alpha", comments: [.. OpenQuestions, Comment("2026-01-01", "## Decision\n\nSame moment.")]))), 1)
            .Should().Be("| #1 | Issue 1 | needs-design, alpha | open questions unanswered; no milestone |");
    }

    [Theory]
    [InlineData(null, "| #1 | Issue 1 | needs-design, alpha | open objection; no milestone |")]
    [InlineData("## Decision\n\nNo flag.", "| #1 | Issue 1 | alpha | needs-design, no note; no milestone |")]
    [InlineData("Design approved.", "| #1 | Issue 1 | alpha | needs-design, no note; no milestone |")]
    [InlineData("Fine by me.", "| #1 | Issue 1 | needs-design, alpha | open objection; no milestone |")]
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
            .Should().Be("| #1 | Issue 1 | needs-design, alpha | open questions unanswered; no milestone |");
    }

    [Fact]
    public void AReadyIssue_IgnoresItsThread()
    {
        Why(Render(Of(Issue(1, "ready-for-agent,alpha", comments: [.. OpenQuestions, Comment("2026-01-02", "## Objection\n\nNo.")]))), 1)
            .Should().Be("| #1 | Issue 1 | alpha | ready; no milestone |");
    }

    [Theory]
    [InlineData("needs-triage,needs-design", "| #1 | Issue 1 | needs-triage, needs-design, alpha | state labels needs-triage, needs-design; no milestone |")]
    [InlineData("needs-info,ready-for-agent", "| #1 | Issue 1 | needs-info, ready-for-agent, alpha | state labels needs-info, ready-for-agent; no milestone |")]
    [InlineData("needs-design,ready-for-agent", "| #1 | Issue 1 | needs-design, ready-for-agent, alpha | state labels needs-design, ready-for-agent; no milestone |")]
    [InlineData("enhancement", "| #1 | Issue 1 | enhancement, alpha | no state label; no milestone |")]
    public void StateLabels_DecideWhereAnIssueGoes(string labels, string row)
    {
        Why(Render(Of(Issue(1, labels + ",alpha"))), 1).Should().Be(row);
    }

    [Theory]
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
    public void AStateLabelTheReportDoesNotKnow_NeedsRelabelling()
    {
        var report = Render(Of(Issue(1, "needs-review,alpha")) with { StateLabels = ["needs-review"] });

        Rows(Section(report, "## Needs relabelling")).Should().Equal(1);
        Why(report, 1).Should().Be("| #1 | Issue 1 | needs-review, alpha | unknown state label needs-review; no milestone |");
    }

    [Fact]
    public void AnIssueThatNeedsInfo_SaysSoWhateverItsThread()
    {
        Rows(Section(Render(Of(Issue(1, "needs-info,alpha", comments: OpenQuestions))), "## Needs info")).Should().Equal(1);
    }

    [Fact]
    public void ABlockedIssueThatNeedsGrilling_StaysThere_AndNamesItsBlockers()
    {
        var report = Render(Of(Issue(1, "needs-triage,alpha", blockedBy: [9, 8])));

        Rows(Section(report, "## Needs grilling with the maintainer")).Should().Equal(1);
        Why(report, 1).Should().Be("| #1 | Issue 1 | alpha | needs-triage; no milestone; blocked by #8, #9 |");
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
            Issue(2, "ready-for-agent,alpha", "Epic"),
            Issue(3, "ready-for-agent,alpha", "Epic"),
            Issue(4, "ready-for-agent,alpha", "Epic"),
            Issue(5, "ready-for-agent,alpha", "Other"),
            Issue(6, "ready-for-agent,alpha", "Epic"),
            Issue(7, "ready-for-agent,alpha", blockedBy: [3, 2]),
            Issue(8, "ready-for-agent,alpha", blockedBy: [3])) with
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
    public void ATable_ShowsEveryRow()
    {
        var ready = Section(Render(Of([.. Enumerable.Range(1, 30).Select(n => Issue(n, "ready-for-agent,alpha"))])), "## Ready to implement");

        Rows(ready).Should().Equal(Enumerable.Range(1, 30));
        ready.Should().EndWith("\n\n30 issues.\n");
    }

    [Fact]
    public void FiveIdeas_AreAllShown()
    {
        Section(Render(Of([.. Enumerable.Range(1, 5).Select(n => Issue(n, "idea"))])), "## Ideas").Should().EndWith("\n\n5 issues.\n");
    }

    [Fact]
    public void Ideas_ShowTheFiveLowestNumbered()
    {
        var ideas = Section(Render(Of([.. IdeaNumbers.Select(n => Issue(n, "idea"))])), "## Ideas");

        Rows(ideas).Should().Equal(1, 2, 3, 5, 7);
        ideas.Should().EndWith("\n\n5 of 6 shown.\n");
    }

    [Fact]
    public void TheNoReleaseTable_ListsEveryStatusInTheReportsOrder_AndNoIdea()
    {
        var report = Render(Of(
            Issue(1, "idea"),
            Issue(2, "needs-triage", children: [3]),
            Issue(3),
            Issue(4, "needs-info"),
            Issue(5, "ready-for-agent", blockedBy: [3]),
            Issue(6, "ready-for-agent", assignees: ["mira"]),
            Issue(7, "ready-for-human"),
            Issue(8, "needs-triage"),
            Issue(9, "needs-design"),
            Issue(10, "ready-for-agent"),
            Issue(11, "idea", assignees: ["mira"])));

        var table = Section(report, "## No release label");
        Rows(table).Should().Equal(10, 9, 8, 7, 6, 5, 4, 3, 2);
        table.Split('\n').Where(line => line.StartsWith("| #", StringComparison.Ordinal)).Skip(1).Select(line => line.Split(" | ")[2]).Should().Equal(
            "Ready", "Needs design", "Needs grilling", "Ready for maintainer", "In progress", "Blocked", "Needs info", "Needs relabelling", "Parent");
        Why(table, 5).Should().Be("| #5 | Issue 5 | Blocked | ready-for-agent | otherwise ready; no milestone; blocked by #3 |");
        Rows(Section(report, "## Ideas")).Should().Equal(1);
        Rows(Section(report, "## In progress")).Should().Equal(6, 11);
    }

    [Fact]
    public void HighPriority_ShowsABlockedIssuesBlockers_AndAnIdea()
    {
        var report = Render(Of(Issue(1, "ready-for-agent,high-priority", blockedBy: [9]), Issue(2, "idea,high-priority")));

        Why(report, 1).Should().Be("| #1 | Issue 1 | Blocked | ready-for-agent, high-priority | otherwise ready; no milestone; blocked by #9 |");
        Why(report, 2).Should().Be("| #2 | Issue 2 | Idea | idea, high-priority | idea; no milestone |");
        report.Should().NotContain("## Ideas");
    }

    [Fact]
    public void HighPriority_ListsAChildOnce_AndIgnoresAMissingChild()
    {
        var report = Render(Of(
            Issue(1, "needs-triage,high-priority", children: [3, 99]),
            Issue(2, "needs-triage,high-priority", children: [3]),
            Issue(3, "ready-for-agent,high-priority", parent: 1)));

        Rows(Section(report, "## High priority")).Should().Equal(1, 2, 3);
    }

    [Fact]
    public void HighPriority_RanksAReleaseAfterNone()
    {
        Rows(Section(Render(Of(Issue(1, "ready-for-agent,alpha,high-priority"), Issue(2, "ready-for-agent,high-priority"))), "## High priority"))
            .Should().Equal(2, 1);
    }

    [Fact]
    public void HighPriorityInProgress_LeadsInProgress_AndLeavesHighPriority()
    {
        var report = Render(Of(
            Issue(1, "ready-for-agent,alpha", assignees: ["mira"]),
            Issue(2, "ready-for-agent,beta,high-priority", assignees: ["mira"]),
            Issue(3, "needs-triage,high-priority", children: [4]),
            Issue(4, "ready-for-agent", parent: 3, assignees: ["mira"]),
            Issue(5, "ready-for-agent,alpha,high-priority", assignees: ["mira"])));

        Rows(Section(report, "## High priority")).Should().Equal(3);
        Rows(Section(report, "## In progress")).Should().Equal(5, 2, 4, 1);
        Section(report, "## No release label").Should().EndWith("\n\nNone.\n");
    }

    [Fact]
    public void ACellEscapesEveryPipe()
    {
        Why(Render(Of(Issue(1, "ready-for-agent,alpha", "A|B", title: "x | y | z"))), 1)
            .Should().Be(@"| #1 | x \| y \| z | alpha | ready; A\|B, not in its order |");
    }

    [Fact]
    public void ADeletedAuthorsDashboard_IsListed()
    {
        Why(Render(Of(Issue(1, title: "Dependency Dashboard", author: null))), 1).Should().Be("| #1 | Dependency Dashboard | Needs relabelling |  | no state label; no milestone |");
    }

    [Fact]
    public void RenovatesDashboard_IsLeftOutWhateverTheLoginsCase()
    {
        Render(Of(Issue(1, title: "Dependency Dashboard", author: "RenovateBot"))).Should().NotContain("#1");
    }

    [Fact]
    public void OpenPrsWorktreesAndAssignees_PutAnIssueInProgress()
    {
        var snapshot = Of([.. ClaimedNumbers
            .Select(n => Issue(n, "needs-triage,alpha", assignees: n == 308 ? ["mira", "alice"] : null))]) with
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

        var report = Render(snapshot);

        Rows(Section(report, "## Needs grilling with the maintainer")).Should().Equal(5, 6, 12, 17, 304, 2026);
        Rows(Section(report, "## In progress")).Should().Equal(9, 301, 302, 303, 306, 307, 308, 309, 310, 1088);
        Why(report, 301).Should().Be("| #301 | Issue 301 | needs-triage, alpha | PR #401, PR #404, PR #1000; no milestone |");
        Why(report, 306).Should().Be("| #306 | Issue 306 | needs-triage, alpha | worktree feat/306-307-later; no milestone |");
        Why(report, 308).Should().Be("| #308 | Issue 308 | needs-triage, alpha | assigned to mira, assigned to alice; no milestone |");
    }

    [Fact]
    public void AWorktreeOnAnOpenPrsBranch_IsLeftToThePr()
    {
        var snapshot = Of(Issue(1, "ready-for-agent,alpha", assignees: ["mira"])) with
        {
            PullRequests = [new(401, "feat: x (#1)", "feat/1-x", [1])],
            WorktreeBranches = ["feat/1-x", "feat/1-y"],
        };

        Why(Render(snapshot), 1).Should().Be("| #1 | Issue 1 | ready-for-agent, alpha | PR #401, worktree feat/1-y, assigned to mira; no milestone |");
    }

    [Fact]
    public void ASkippedIssueInProgress_StaysOut()
    {
        Render(Of(Issue(1, "wontfix,alpha", assignees: ["mira"]))).Should().NotContain("#1");
    }

    [Fact]
    public void AHighPriorityParentInProgress_LeavesItsChildrenToTheirOwnTables()
    {
        var snapshot = Of(Issue(1, "needs-triage,high-priority", children: [2]), Issue(2, "ready-for-agent,alpha", parent: 1));
        var report = Render(snapshot with { WorktreeBranches = ["feat/1-x"] });

        report.Should().NotContain("## High priority");
        Rows(Section(report, "## In progress")).Should().Equal(1);
        Rows(Section(report, "## Ready to implement")).Should().Equal(2);
        Why(report, 2).Should().Be("| #2 | Issue 2 | alpha | ready; no milestone; child of #1 |");
    }

    [Theory]
    [InlineData("ready-for-agent")]
    [InlineData("ready-for-human")]
    public void AReadyIssueTheReadinessScriptFails_NeedsRelabelling(string label)
    {
        Why(Render(Of(Issue(1, $"{label},alpha")) with { PassReadiness = new HashSet<int>() }), 1)
            .Should().Be($"| #1 | Issue 1 | {label}, alpha | fails readiness; no milestone |");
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
        Why(report, 2).Should().Be("| #2 | Issue 2 | needs-design, alpha | open objection; no milestone |");
    }

    [Theory]
    [InlineData("ready", "## Ready to implement")]
    [InlineData("design", "## Needs a design (`/design-issue <n>`)")]
    [InlineData("grilling", "## Needs grilling with the maintainer")]
    [InlineData("human", "## Ready for the maintainer")]
    [InlineData("in-progress", "## In progress")]
    [InlineData("blocked", "## Blocked")]
    [InlineData("needs-info", "## Needs info")]
    [InlineData("relabel", "## Needs relabelling")]
    [InlineData("parents", "## Parents")]
    [InlineData("ideas", "## Ideas")]
    [InlineData("no-release", "## No release label")]
    public void ATableNamedAlone_IsTheOnlyTablePrinted(string table, string heading)
    {
        var report = Render(Fixture(), new Filters([], [], [table]));

        report.Split('\n').Where(line => line.StartsWith("## ", StringComparison.Ordinal))
            .Should().Equal("## High priority", heading);
    }

    private static string Section(string report, string heading)
    {
        var start = report.IndexOf(heading + "\n", StringComparison.Ordinal);
        start.Should().BeGreaterThanOrEqualTo(0, $"the report has {heading}");
        var end = report.IndexOf("\n## ", start + 1, StringComparison.Ordinal);
        return end < 0 ? report[start..] : report[start..end];
    }

    private static IEnumerable<int> Rows(string table)
        => table.Split('\n').Where(line => line.StartsWith("| #", StringComparison.Ordinal) && char.IsAsciiDigit(line[3]))
            .Select(line => int.Parse(line[3..line.IndexOf(' ', 3)], System.Globalization.CultureInfo.InvariantCulture));
}
