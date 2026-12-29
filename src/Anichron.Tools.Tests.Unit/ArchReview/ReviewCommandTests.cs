using Anichron.Testing.Time;
using Anichron.Tools.ArchReview;

namespace Anichron.Tools.Tests.Unit.ArchReview;

public sealed class ReviewCommandTests : IDisposable
{
    private const string Usage = "usage: scripts/arch-review.sh range | file [--blocks <issue>]... '#<issue> <words>'... | close <issue> <commit> <comment-file>";
    private const string Head = "4444444444444444444444444444444444444444";

    private readonly IReviewGit git = Substitute.For<IReviewGit>();
    private readonly IReviewTracker tracker = Substitute.For<IReviewTracker>();
    private readonly Timeline timeline = new();
    private readonly StringWriter output = new();
    private readonly StringWriter log = new();
    private readonly ScratchDirectory files = new(Path.GetTempPath(), "arch-review-");
    private readonly Dictionary<string, string> refs = [];

    public ReviewCommandTests()
    {
        timeline.Clock.SetUtcNow(new DateTimeOffset(2026, 12, 28, 23, 30, 0, TimeSpan.Zero));
        timeline.Clock.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("ahead", TimeSpan.FromHours(1), "ahead", "ahead"));
        git.FetchMasterAsync(Arg.Any<CancellationToken>()).Returns(true);
        git.ReviewRefsAsync(Arg.Any<CancellationToken>()).Returns(refs);
        git.ResolveAsync("origin/master", Arg.Any<CancellationToken>()).Returns(Head);
        git.ResolveAsync("4444", Arg.Any<CancellationToken>()).Returns(Head);
        git.IsAncestorAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        git.PushAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(true);
        tracker.BlockersAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns([]);
        Issue(81, ["alpha"], null);
        Issue(82, ["ready-for-agent"], null);
        tracker.IssueAsync(20, Arg.Any<CancellationToken>()).Returns(new ReviewIssue(1020, 20, "open", [], null));
        File.WriteAllText(CommentFile, "\nHigh:\n- #7\n\n");
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private string CommentFile => Path.Combine(files.Path, "comment.md");

    private string Said => output.ToString().ReplaceLineEndings("\n");

    private string Stopped => log.ToString().ReplaceLineEndings("\n");

    public void Dispose()
    {
        files.Dispose();
        output.Dispose();
        log.Dispose();
    }

    private Task<int> RunAsync(params string[] arguments)
        => Dispatched.RunAsync(
            "arch-review", ct => new ReviewCommand(git, tracker, timeline.Clock, output).RunAsync(arguments, ct), log, Ct);

    private void Reviews(int count)
    {
        for (var day = 1; day <= count; day++)
            refs[$"refs/arch-review/2026-01-0{day}"] = $"{day}{day}{day}{day}";
    }

    private void Issue(int number, string[] labels, ReviewMilestone? milestone, string state = "open")
        => tracker.IssueAsync(number, Arg.Any<CancellationToken>()).Returns(new ReviewIssue(1000 + number, number, state, labels, milestone));

    private void Describes(int milestone, string description) => tracker.DescriptionAsync(milestone, Arg.Any<CancellationToken>()).Returns(description);

    private async Task NothingWrittenAsync()
    {
        await tracker.DidNotReceiveWithAnyArgs().DescribeAsync(default, default!, Ct);
        await tracker.DidNotReceiveWithAnyArgs().BlockAsync(default, default!, Ct);
        await tracker.DidNotReceiveWithAnyArgs().CloseAsync(default, default!, Ct);
        await git.DidNotReceiveWithAnyArgs().PushAsync(default!, default!, Ct);
    }

    [Theory]
    [InlineData(3, "review 4: the whole-codebase pass is due in review 5, or before a release tag")]
    [InlineData(4, "review 5: the whole-codebase pass is due")]
    [InlineData(5, "review 6: the whole-codebase pass is due in review 10, or before a release tag")]
    public async Task Range_IsWhatFollowsTheLastReview_AndEveryFifthTakesTheWholeCodebase(int reviews, string pass)
    {
        Reviews(reviews);

        (await RunAsync("range")).Should().Be(0);

        Said.Should().Be($"range: {reviews}{reviews}{reviews}{reviews}..{Head} (since refs/arch-review/2026-01-0{reviews})\n{pass}\n");
    }

    [Fact]
    public async Task Range_WithoutAReviewBefore_Stops()
    {
        (await RunAsync("range")).Should().Be(1);

        Stopped.Should().Be("arch-review: origin has no refs/arch-review/* ref; push one at the last reviewed commit\n");
    }

    [Fact]
    public async Task Range_WithoutAFetch_Stops()
    {
        Reviews(1);
        git.FetchMasterAsync(Arg.Any<CancellationToken>()).Returns(false);

        (await RunAsync("range")).Should().Be(1);

        Stopped.Should().Be("arch-review: origin/master was not fetched (above)\n");
    }

    [Fact]
    public async Task File_OrdersEachMilestoneInOneEdit_AndLinksTheMissingBlockers()
    {
        var (process, worker) = (new ReviewMilestone(12, "Process"), new ReviewMilestone(1, "Worker"));
        Issue(7, ["bug", "alpha"], process);
        Issue(8, ["alpha"], worker);
        Issue(9, ["v1.0", "beta"], process);
        Issue(10, ["alpha"], process);
        Describes(12, "Order:\n\nAlpha\n- #1 old\n\nBeta\n- #2 old");
        Describes(1, "Order:");
        Issue(83, ["v1.0"], null);
        tracker.BlockersAsync(82, Arg.Any<CancellationToken>()).Returns([8, 3]);

        (await RunAsync("file", "--blocks", "82", "--blocks", "83", "#7 a rule", "#8 decoding", "#9 a view", "#10 low findings")).Should().Be(0);

        await tracker.Received(1).DescribeAsync(
            12, "Order:\n\nAlpha\n- #7 a rule\n- #10 low findings\n- #1 old\n\nBeta\n- #9 a view\n- #2 old", Arg.Any<CancellationToken>());
        await tracker.Received(1).DescribeAsync(1, "Order:\n\nAlpha\n- #8 decoding", Arg.Any<CancellationToken>());
        await tracker.ReceivedWithAnyArgs(2).DescribeAsync(default, default!, Ct);
        await tracker.Received(1).BlockAsync(82, Arg.Is<ReviewIssue>(issue => issue.Id == 1007), Arg.Any<CancellationToken>());
        await tracker.DidNotReceive().BlockAsync(82, Arg.Is<ReviewIssue>(issue => issue.Id == 1008), Arg.Any<CancellationToken>());
        await tracker.Received(4).BlockAsync(83, Arg.Any<ReviewIssue>(), Arg.Any<CancellationToken>());
        Said.Should().Be(
            "#7, #9, #10 in the order of Process\n#8 in the order of Worker\n#7, #8, #9, #10 blocking #82\n#7, #8, #9, #10 blocking #83\n");
    }

    [Fact]
    public async Task File_AgainWithEveryEntryThere_EditsNothing()
    {
        Issue(7, ["alpha"], new ReviewMilestone(12, "Process"));
        Describes(12, "Order:\n\nAlpha\n- #7 a rule");

        (await RunAsync("file", "#7 a rule")).Should().Be(0);

        await NothingWrittenAsync();
        Said.Should().Be("#7 in the order of Process\n");
    }

    [Fact]
    public async Task File_AHighPriorityIssue_NeedsNoEntry_ButBlocks()
    {
        Issue(7, ["high-priority"], null);

        (await RunAsync("file", "--blocks", "81", "#7 a leak")).Should().Be(0);

        await tracker.Received(1).BlockAsync(81, Arg.Is<ReviewIssue>(issue => issue.Id == 1007), Arg.Any<CancellationToken>());
        await tracker.DidNotReceiveWithAnyArgs().DescribeAsync(default, default!, Ct);
        Said.Should().Be("#7 is high-priority, so it needs no entry\n#7 blocking #81\n");
    }

    [Theory]
    [InlineData("closed", "alpha", true, "#8 is closed, so nothing changed")]
    [InlineData("open", "alpha", false, "#8 has no milestone, so nothing changed")]
    [InlineData("open", "bug", true, "#8 has no release label, so nothing changed")]
    public async Task File_AnIssueThatHasNoPlace_StopsBeforeAnyChange(string state, string label, bool inMilestone, string why)
    {
        var milestone = new ReviewMilestone(12, "Process");
        Issue(7, ["alpha"], milestone);
        Issue(8, [label], inMilestone ? milestone : null, state);
        Describes(12, "Order:");

        (await RunAsync("file", "--blocks", "81", "#7 a rule", "#8 low findings")).Should().Be(1);

        Stopped.Should().Be($"arch-review: {why}\n");
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task File_AMilestoneWithoutAnOrder_StopsBeforeAnEarlierOneChanges()
    {
        Issue(6, ["alpha"], new ReviewMilestone(1, "Worker"));
        Issue(7, ["alpha"], new ReviewMilestone(12, "Process"));
        Describes(1, "Order:");
        Describes(12, "");

        (await RunAsync("file", "--blocks", "81", "#6 decoding", "#7 a rule")).Should().Be(1);

        Stopped.Should().Be("arch-review: the milestone Process has no line 'Order:', so nothing changed\n");
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task File_ToBlockAClosedIssue_StopsBeforeAnyChange()
    {
        Issue(7, ["alpha"], new ReviewMilestone(12, "Process"));
        Issue(81, ["alpha"], null, "closed");
        Describes(12, "Order:");

        (await RunAsync("file", "--blocks", "81", "#7 a rule")).Should().Be(1);

        Stopped.Should().Be("arch-review: #81 is closed, so nothing changed\n");
        await NothingWrittenAsync();
    }

    [Theory]
    [InlineData]
    [InlineData("ranges")]
    [InlineData("range", "now")]
    [InlineData("file")]
    [InlineData("file", "--blocks", "81")]
    [InlineData("file", "--blocks", "x", "#7 a rule")]
    [InlineData("file", "#7 a rule", "8 low findings")]
    [InlineData("file", "#7")]
    [InlineData("file", "#0 a rule")]
    [InlineData("file", "#7 a rule\nand more")]
    [InlineData("close", "20", "4444")]
    [InlineData("close", "-20", "4444", "comment.md")]
    public async Task AnyOtherArguments_AreAUsageError(params string[] arguments)
    {
        (await RunAsync(arguments)).Should().Be(2);

        Stopped.Should().Be($"arch-review: {Usage}\n");
        tracker.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task Close_MarksTheCommitOnTheLocalDate_ThenClosesWithTheRangeAboveTheComment()
    {
        Reviews(2);

        (await RunAsync("close", "20", "4444", CommentFile)).Should().Be(0);

        Received.InOrder(() =>
        {
            _ = git.PushAsync(Head, "refs/arch-review/2026-12-29", Arg.Any<CancellationToken>());
            _ = tracker.CloseAsync(
                20,
                "Reviewed `arch-review/2026-01-02..44444444`, marked as `refs/arch-review/2026-12-29`. This is review 3.\n\nHigh:\n- #7",
                Arg.Any<CancellationToken>());
        });
        Said.Should().Be("#20 closed, the review marked as refs/arch-review/2026-12-29\n");
    }

    [Fact]
    public async Task Close_AtTheLastReviewsCommit_Stops()
    {
        Reviews(1);
        refs["refs/arch-review/2026-12-28"] = Head;

        (await RunAsync("close", "20", "4444", CommentFile)).Should().Be(1);

        Stopped.Should().Be($"arch-review: {Head} is where the last review ended, refs/arch-review/2026-12-28\n");
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task Close_AClosingThatFailsAfterThePush_GivesTheCommentToCloseItWith()
    {
        Reviews(1);
        tracker.CloseAsync(20, Arg.Any<string>(), CancellationToken.None)
            .Returns(Task.FromException(new GitHubException("issue close", "HTTP 502", unreachable: true)));

        (await RunAsync("close", "20", "4444", CommentFile)).Should().Be(1);

        Stopped.Should().Be(string.Join(
            "\narch-review: ",
            "arch-review: gh issue close failed: HTTP 502",
            "The review is marked as refs/arch-review/2026-12-29, but #20 may still be open; close it by hand with this comment:",
            "",
            "Reviewed `arch-review/2026-01-01..44444444`, marked as `refs/arch-review/2026-12-29`. This is review 2.",
            "",
            "High:",
            "- #7\n"));
    }

    [Theory]
    [InlineData("#7 is given twice, so nothing changed", "#7 a rule", "#7 again")]
    [InlineData("#7 is given twice, so nothing changed", "--blocks", "7", "#7 a rule")]
    public async Task File_AnIssueGivenTwice_StopsBeforeAnyChange(string why, params string[] arguments)
    {
        (await RunAsync(["file", .. arguments])).Should().Be(1);

        Stopped.Should().Be($"arch-review: {why}\n");
        tracker.ReceivedCalls().Should().BeEmpty();
    }

    [Fact]
    public async Task File_AFindingForALaterRelease_CannotBlockAnEarlierOnes()
    {
        var milestone = new ReviewMilestone(12, "Process");
        Issue(7, ["alpha"], milestone);
        Issue(8, ["beta"], milestone);
        Describes(12, "Order:");

        (await RunAsync("file", "--blocks", "81", "#7 a rule", "#8 a view")).Should().Be(1);

        Stopped.Should().Be("arch-review: #8 is for a later release than #81, so it can't block it and nothing changed; file it in a call of its own\n");
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task Close_APushThatFails_LeavesTheIssueOpen()
    {
        Reviews(1);
        git.PushAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(false);

        (await RunAsync("close", "20", "4444", CommentFile)).Should().Be(1);

        Stopped.Should().Be("arch-review: refs/arch-review/2026-12-29 was not pushed (above), so #20 stays open\n");
        await tracker.DidNotReceiveWithAnyArgs().CloseAsync(default, default!, Ct);
    }

    [Fact]
    public async Task Close_ACommitNotOnMaster_Stops()
    {
        Reviews(1);
        git.IsAncestorAsync(Head, "origin/master", Arg.Any<CancellationToken>()).Returns(false);

        (await RunAsync("close", "20", "4444", CommentFile)).Should().Be(1);

        Stopped.Should().Be($"arch-review: {Head} is not on origin/master\n");
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task Close_ACommitBeforeTheLastReview_Stops()
    {
        Reviews(1);
        git.IsAncestorAsync("1111", Head, Arg.Any<CancellationToken>()).Returns(false);

        (await RunAsync("close", "20", "4444", CommentFile)).Should().Be(1);

        Stopped.Should().Be($"arch-review: {Head} is before the last review, refs/arch-review/2026-01-01\n");
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task Close_AnUnknownCommit_Stops()
    {
        Reviews(1);
        git.ResolveAsync("none", Arg.Any<CancellationToken>()).Returns((string?)null);

        (await RunAsync("close", "20", "none", CommentFile)).Should().Be(1);

        Stopped.Should().Be("arch-review: there is no commit none\n");
        await NothingWrittenAsync();
    }

    [Fact]
    public async Task Close_AnIssueClosedAlready_Stops()
    {
        Reviews(1);
        Issue(20, [], null, "closed");

        (await RunAsync("close", "20", "4444", CommentFile)).Should().Be(1);

        Stopped.Should().Be("arch-review: #20 is closed already\n");
        await NothingWrittenAsync();
    }

    [Theory]
    [InlineData("missing.md")]
    [InlineData("blank.md")]
    public async Task Close_WithoutAComment_Stops(string name)
    {
        Reviews(1);
        await File.WriteAllTextAsync(Path.Combine(files.Path, "blank.md"), " \n", Ct);
        var file = Path.Combine(files.Path, name);

        (await RunAsync("close", "20", "4444", file)).Should().Be(1);

        Stopped.Should().Be($"arch-review: no comment in {file}\n");
        await NothingWrittenAsync();
    }
}
