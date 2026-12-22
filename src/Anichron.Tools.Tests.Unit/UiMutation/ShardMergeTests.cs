using Anichron.Tools.UiMutation;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.UiMutation;

/// <summary>
/// Shard 1 ran on everything but src/b.ts and carries the baseline's src/b.ts; shard 2 ran on src/b.ts alone and
/// carries the baseline's src/a.ts and src/c.ts. The two runs numbered the same tests differently.
/// </summary>
public sealed class ShardMergeTests : IDisposable
{
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private const string Setup = "fedcba9876543210fedcba9876543210fedcba98";

    private static readonly string[] Config = ["src/**/*.ts", "!src/**/*.test.ts"];

    private readonly DirectoryInfo root = Directory.CreateTempSubdirectory("shard-merge-");
    private readonly StringWriter log = new();
    private readonly JsonObject one = JsonNode.Parse("""
        {"schemaVersion": "1.0",
         "config": {"mutate": ["src/**/*.ts", "!src/**/*.test.ts", "!src/b.ts"]},
         "files": {
           "src/a.ts": {"language": "typescript", "source": "a", "mutants": [
             {"id": "0", "status": "Killed", "killedBy": ["0"], "coveredBy": ["0", "1"]},
             {"id": "1", "status": "Killed", "killedBy": ["1"], "coveredBy": ["1"]}]},
           "src/b.ts": {"language": "typescript", "source": "b", "mutants": [
             {"id": "9", "status": "Survived", "statusReason": "carried", "coveredBy": []}]},
           "src/c.ts": {"language": "typescript", "source": "c", "mutants": [
             {"id": "2", "status": "NoCoverage"}]}},
         "testFiles": {
           "src/a.test.ts": {"tests": [
             {"id": "0", "name": "a one", "location": {"start": {"line": 3, "column": 3}}},
             {"id": "1", "name": "a two", "location": {"start": {"line": 7, "column": 3}}}]},
           "src/b.test.ts": {"tests": [
             {"id": "2", "name": "b one", "location": {"start": {"line": 2, "column": 3}}},
             {"id": "3", "name": "b one", "location": {"start": {"line": 9, "column": 3}}}]}}}
        """)!.AsObject();

    private readonly JsonObject two = JsonNode.Parse("""
        {"schemaVersion": "1.0",
         "config": {"mutate": ["src/b.ts"]},
         "files": {
           "src/a.ts": {"language": "typescript", "source": "a", "mutants": [
             {"id": "0", "status": "Survived", "statusReason": "carried", "coveredBy": []}]},
           "src/b.ts": {"language": "typescript", "source": "b", "mutants": [
             {"id": "0", "status": "Killed", "killedBy": ["0"], "coveredBy": ["0", "2"]},
             {"id": "1", "status": "Killed", "killedBy": ["3"], "coveredBy": ["3"]},
             {"id": "2", "status": "Timeout", "static": true}]},
           "src/c.ts": {"language": "typescript", "source": "c", "mutants": [
             {"id": "0", "status": "Survived", "statusReason": "carried"}]}},
         "testFiles": {
           "src/b.test.ts": {"tests": [
             {"id": "0", "name": "b one", "location": {"start": {"line": 2, "column": 3}}},
             {"id": "3", "name": "b one", "location": {"start": {"line": 9, "column": 3}}}]},
           "src/a.test.ts": {"tests": [
             {"id": "1", "name": "a two", "location": {"start": {"line": 7, "column": 3}}},
             {"id": "2", "name": "a one", "location": {"start": {"line": 3, "column": 3}}}]}}}
        """)!.AsObject();

    private readonly JsonObject three = JsonNode.Parse("""
        {"schemaVersion": "1.0",
         "config": {"mutate": ["src/c.ts"]},
         "files": {
           "src/b.ts": {"language": "typescript", "source": "b", "mutants": [
             {"id": "0", "status": "Survived", "statusReason": "carried", "coveredBy": []}]},
           "src/c.ts": {"language": "typescript", "source": "c", "mutants": [
             {"id": "0", "status": "Killed", "killedBy": ["5"], "coveredBy": ["5"]}]}},
         "testFiles": {
           "src/a.test.ts": {"tests": [
             {"id": "5", "name": "a two", "location": {"start": {"line": 7, "column": 3}}}]}}}
        """)!.AsObject();

    private PlanFile plan = new(2, Config, [["src/b.ts"]], Full: false);

    public void Dispose()
    {
        log.Dispose();
        root.Delete(recursive: true);
    }

    private string PlanPath => Path.Combine(root.FullName, "plan.json");

    private string Shards => Path.Combine(root.FullName, "shards");

    private string Output => Path.Combine(root.FullName, "out");

    private BaselineFiles Shard(int shard) => new(Path.Combine(Shards, $"{shard}"));

    private BaselineFiles Merged => new(Output);

    private void WriteShard(int shard, JsonObject report, string? commit = Commit, string? setup = Setup)
    {
        Directory.CreateDirectory(Shard(shard).Directory);
        File.WriteAllText(Shard(shard).Report, report.ToJsonString());
        if (commit is not null)
            File.WriteAllText(Shard(shard).CommitFile, $"{commit}\n");
        if (setup is not null)
            File.WriteAllText(Shard(shard).SetupFile, $"{setup}\n");
    }

    private Task MergeAsync() => MergeAsync(null);

    private Task MergeAsync(int? estimate)
    {
        plan.Write(PlanPath, estimate is { } total ? new ShardSplit(plan.Split, total, []) : null);
        return ShardMerge.MergeAsync(PlanPath, Shards, Output, log);
    }

    private static string Warning(int estimate, int reTested)
        => $"::warning::the plan estimated {estimate} re-tests, the shards re-tested {reTested}: Estimates no longer follows StrykerJS's reuse rules\n";

    private async Task<JsonObject> MergedAsync()
    {
        WriteShard(1, one);
        WriteShard(2, two);
        await MergeAsync();
        return JsonNode.Parse(await File.ReadAllTextAsync(Merged.Report))!.AsObject();
    }

    private async Task RefusedAsync(string message)
    {
        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>().WithMessage($"merge refused: {message}");
        Directory.Exists(Output).Should().BeFalse();
    }

    private async Task RefusedJoinAsync(string message)
    {
        WriteShard(1, one);
        WriteShard(2, two);
        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>().WithMessage($"merge refused: {message}");
        Directory.EnumerateFileSystemEntries(Output).Should().BeEmpty();
    }

    private static string Statuses(JsonObject report, string path)
        => string.Join(' ', report["files"]![path]!["mutants"]!.AsArray().Select(mutant => mutant!["status"]!.GetValue<string>()));

    [Fact]
    public async Task APlanWithNoShard_HasNothingToMerge()
    {
        plan = new PlanFile(0, Config, [], Full: false);

        await MergeAsync();

        log.ToString().Should().Be($"the plan lists no shard; nothing to mutate{Environment.NewLine}");
        Directory.Exists(Output).Should().BeFalse();
    }

    [Fact]
    public async Task OneShard_PassesThroughUnchanged()
    {
        plan = new PlanFile(1, Config, [], Full: false);
        one["config"]!["mutate"] = new JsonArray([.. Config.Select(entry => JsonValue.Create(entry))]);
        WriteShard(1, one);

        await MergeAsync();

        (await File.ReadAllBytesAsync(Merged.Report, TestContext.Current.CancellationToken)).Should().Equal(await File.ReadAllBytesAsync(Shard(1).Report, TestContext.Current.CancellationToken));
        Merged.Commit.Should().Be(Commit);
        Merged.Setup.Should().Be(Setup);
        log.ToString().Should().BeEmpty();
    }

    [Theory]
    [InlineData(126, true)]
    [InlineData(125, false)]
    [InlineData(74, true)]
    [InlineData(75, false)]
    public async Task TwoShards_WarnWhenTheEstimateLandsBeyondTheToleranceOfWhatTheyReTested(int estimate, bool warns)
    {
        WriteShard(1, one);
        WriteShard(2, two);
        Shard(1).RecordReTests(60);
        Shard(2).RecordReTests(40);

        await MergeAsync(estimate);

        log.ToString().Should().Be(warns ? Warning(estimate, 100) : "");
    }

    [Fact]
    public async Task TheShardsReTests_LeaveOutTheIgnoredMutantsAsTheEstimateDoes()
    {
        one["files"]!["src/a.ts"]!["mutants"]!.AsArray().Add(JsonNode.Parse(/*lang=json,strict*/ """{"id": "5", "status": "Ignored"}"""));
        WriteShard(1, one);
        WriteShard(2, two);
        Shard(1).RecordReTests(60);
        Shard(2).RecordReTests(40);

        await MergeAsync(124);

        log.ToString().Should().Be(Warning(124, 99));
    }

    [Fact]
    public async Task OneShard_WarnsWhenTheEstimateLandsFarFromWhatItReTested()
    {
        plan = new PlanFile(1, Config, [], Full: false);
        one["config"]!["mutate"] = new JsonArray([.. Config.Select(entry => JsonValue.Create(entry))]);
        WriteShard(1, one);
        Shard(1).RecordReTests(10);

        await MergeAsync(20);

        log.ToString().Should().Be(Warning(20, 10));
    }

    [Fact]
    public async Task APlanWithoutAnEstimate_IsNotCompared()
    {
        WriteShard(1, one);
        WriteShard(2, two);
        Shard(1).RecordReTests(600);
        Shard(2).RecordReTests(400);

        await MergeAsync();

        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task AShardThatLoggedNoReTests_WarnsThatTheLogWentUnread()
    {
        WriteShard(1, one);
        WriteShard(2, two);
        Shard(1).RecordReTests(600);

        await MergeAsync(10);

        log.ToString().Should().Be("::warning::shard 2 logged no reused count: StrykerLog no longer reads StrykerJS's log, and the estimate goes unchecked\n");
    }

    [Fact]
    public async Task AFullPlan_LogsNoReusedCountAndIsNotCompared()
    {
        plan = new PlanFile(2, Config, [["src/b.ts"]], Full: true);
        WriteShard(1, one);
        WriteShard(2, two);

        await MergeAsync(10);

        log.ToString().Should().BeEmpty();
    }

    [Fact]
    public async Task OneShardThatRecordedNothing_PassesOnlyItsReport()
    {
        plan = new PlanFile(1, Config, [], Full: false);
        one["config"]!["mutate"] = new JsonArray([.. Config.Select(entry => JsonValue.Create(entry))]);
        WriteShard(1, one, commit: null, setup: null);

        await MergeAsync();

        Directory.EnumerateFiles(Output).Select(Path.GetFileName).Should().Equal("stryker-incremental.json");
    }

    [Fact]
    public async Task OneShardThatWasNarrowed_IsRefused()
    {
        plan = new PlanFile(1, Config, [], Full: false);
        WriteShard(1, one);

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>().WithMessage(
            """merge refused: shard 1 mutated ["src/**/*.ts","!src/**/*.test.ts","!src/b.ts"], the plan gives it ["src/**/*.ts","!src/**/*.test.ts"]""");
        Directory.EnumerateFileSystemEntries(Output).Should().BeEmpty();
    }

    [Fact]
    public async Task OneShardOfAnUnknownSchema_IsRefused()
    {
        plan = new PlanFile(1, Config, [], Full: false);
        one["config"]!["mutate"] = new JsonArray([.. Config.Select(entry => JsonValue.Create(entry))]);
        one["schemaVersion"] = "2";
        WriteShard(1, one);

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>()
            .WithMessage("merge refused: unknown schema version 2; merge knows version 1.0");
        Directory.EnumerateFileSystemEntries(Output).Should().BeEmpty();
    }

    [Fact]
    public Task ShardsThatAgreeOnAnUnknownSchema_AreRefused()
    {
        one["schemaVersion"] = "2";
        two["schemaVersion"] = "2";

        return RefusedJoinAsync("unknown schema version 2; merge knows version 1.0");
    }

    [Fact]
    public Task ShardsWithDifferentThresholds_AreRefused()
    {
        one["thresholds"] = JsonNode.Parse("""{"high": 100, "low": 100, "break": 100}""");
        two["thresholds"] = JsonNode.Parse("""{"high": 100, "low": 100, "break": 90}""");

        return RefusedJoinAsync("thresholds differ between the reports");
    }

    [Fact]
    public async Task OneShardWithoutAConfig_IsRefused()
    {
        plan = new PlanFile(1, Config, [], Full: false);
        one.Remove("config");
        WriteShard(1, one);

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>()
            .WithMessage("""merge refused: shard 1 mutated null, the plan gives it ["src/**/*.ts","!src/**/*.test.ts"]""");
    }

    [Fact]
    public async Task TwoShards_EachOwnTheirFiles()
    {
        var merged = await MergedAsync();

        Statuses(merged, "src/a.ts").Should().Be("Killed Killed");
        Statuses(merged, "src/c.ts").Should().Be("NoCoverage");
        Statuses(merged, "src/b.ts").Should().Be("Killed Killed Timeout");
        merged["files"]!.AsObject().Select(file => file.Key).Should().Equal("src/a.ts", "src/c.ts", "src/b.ts");
    }

    [Fact]
    public async Task TwoShards_MapShardTwosTestsToShardOnesByFileNameAndPosition()
    {
        var merged = await MergedAsync();

        merged["files"]!["src/b.ts"]!["mutants"]!.ToJsonString().Should().Be(
            /*lang=json,strict*/ """[{"id":"3","status":"Killed","killedBy":["2"],"coveredBy":["2","0"]},{"id":"4","status":"Killed","killedBy":["3"],"coveredBy":["3"]},{"id":"5","status":"Timeout","static":true}]""");
        merged["files"]!["src/a.ts"]!["mutants"]!.ToJsonString().Should().Be(
            /*lang=json,strict*/ """[{"id":"0","status":"Killed","killedBy":["0"],"coveredBy":["0","1"]},{"id":"1","status":"Killed","killedBy":["1"],"coveredBy":["1"]}]""");
    }

    [Fact]
    public async Task TwoShards_KeepShardOnesTestsAndTheRestOfItsReport()
    {
        var merged = await MergedAsync();

        merged["testFiles"]!.ToJsonString().Should().Be(one["testFiles"]!.ToJsonString());
        merged.Select(property => property.Key).Should().Equal("schemaVersion", "config", "files", "testFiles");
        merged["config"]!.ToJsonString().Should().Be(one["config"]!.ToJsonString());
        Merged.Commit.Should().Be(Commit);
        Merged.Setup.Should().Be(Setup);
        (await File.ReadAllTextAsync(Merged.Report, TestContext.Current.CancellationToken)).Should().StartWith("{\n  \"schemaVersion\"").And.EndWith("}\n");
    }

    [Fact]
    public async Task TwoShardsThatRecordedNoCommit_RecordNone()
    {
        WriteShard(1, one, commit: null, setup: null);
        WriteShard(2, two, commit: null, setup: null);

        await MergeAsync();

        Merged.Exists.Should().BeTrue();
        File.Exists(Merged.CommitFile).Should().BeFalse();
        File.Exists(Merged.SetupFile).Should().BeFalse();
    }

    [Fact]
    public async Task AListedFileWithNoMutantsLeftInShardTwo_HasNoEntry()
    {
        two["files"]!.AsObject().Remove("src/b.ts");

        var merged = await MergedAsync();

        merged["files"]!.AsObject().Select(file => file.Key).Should().Equal("src/a.ts", "src/c.ts");
    }

    [Fact]
    public async Task AMissingPlan_IsRefused()
    {
        var missing = Path.Combine(root.FullName, "none.json");

        await FluentActions.Awaiting(() => ShardMerge.MergeAsync(missing, Shards, Output, log))
            .Should().ThrowAsync<ToolStopException>().WithMessage($"merge refused: no plan at {missing}");
    }

    private void ThreeShards()
    {
        plan = new PlanFile(3, Config, [["src/b.ts"], ["src/c.ts"]], Full: false);
        one["config"]!["mutate"] = new JsonArray("src/**/*.ts", "!src/**/*.test.ts", "!src/b.ts", "!src/c.ts");
        WriteShard(1, one);
        WriteShard(2, two);
    }

    [Fact]
    public async Task ThreeShards_EachOwnTheirFilesWithTheirTestsMappedOntoShardOnes()
    {
        ThreeShards();
        WriteShard(3, three);

        await MergeAsync();

        var merged = JsonNode.Parse(await File.ReadAllTextAsync(Merged.Report, TestContext.Current.CancellationToken))!.AsObject();
        merged["files"]!.AsObject().Select(file => file.Key).Should().Equal("src/a.ts", "src/b.ts", "src/c.ts");
        Statuses(merged, "src/b.ts").Should().Be("Killed Killed Timeout");
        merged["files"]!["src/c.ts"]!["mutants"]!.ToJsonString().Should().Be(
            /*lang=json,strict*/ """[{"id":"5","status":"Killed","killedBy":["1"],"coveredBy":["1"]}]""");
        Merged.Commit.Should().Be(Commit);
    }

    [Fact]
    public async Task AMissingThirdShardReport_IsRefused()
    {
        ThreeShards();

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>().WithMessage("merge refused: shard 3 wrote no report");
    }

    [Fact]
    public async Task AThirdShardThatRecordedAnotherCommit_IsRefused()
    {
        ThreeShards();
        WriteShard(3, three, commit: "1111111111111111111111111111111111111111");

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>().WithMessage("merge refused: the shards recorded different commits");
    }

    [Fact]
    public async Task AThirdShardThatRecordedAnotherSetup_IsRefused()
    {
        ThreeShards();
        WriteShard(3, three, setup: "1111111111111111111111111111111111111111");

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>().WithMessage("merge refused: the shards recorded different setups");
    }

    [Fact]
    public async Task AThirdShardOfAnotherSchema_IsRefused()
    {
        ThreeShards();
        three["schemaVersion"] = "2";
        WriteShard(3, three);

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>().WithMessage("merge refused: schema versions differ: 1.0, 2");
    }

    [Fact]
    public async Task AThirdShardNotNarrowedToItsFiles_IsRefused()
    {
        ThreeShards();
        three["config"]!["mutate"] = new JsonArray("src/b.ts", "src/c.ts");
        WriteShard(3, three);

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>()
            .WithMessage("""merge refused: shard 3 mutated ["src/b.ts","src/c.ts"], the plan gives it ["src/c.ts"]""");
    }

    [Fact]
    public async Task AFileNoShardOwns_IsRefusedWithTheShardWhoseReportHoldsIt()
    {
        ThreeShards();
        three["files"]!["src/d.ts"] = JsonNode.Parse("""{"mutants": []}""");
        WriteShard(3, three);

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>()
            .WithMessage("merge refused: src/d.ts is in shard 3's report, but no shard owns it");
    }

    [Fact]
    public async Task AThirdShardsTestShardOneLacks_NamesTheThirdShard()
    {
        ThreeShards();
        three["testFiles"]!["src/a.test.ts"]!["tests"]![0]!["name"] = "a renamed";
        WriteShard(3, three);

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>()
            .WithMessage("""merge refused: shard 3's test ["src/a.test.ts","a renamed",7,3] is not exactly one test of shard 1""");
    }

    [Fact]
    public Task AMissingShardReport_IsRefused()
    {
        WriteShard(1, one);

        return RefusedAsync("shard 2 wrote no report");
    }

    [Fact]
    public Task AMissingFirstShardReport_IsRefused()
    {
        WriteShard(2, two);

        return RefusedAsync("shard 1 wrote no report");
    }

    [Fact]
    public Task ShardTwoNotNarrowedToThePlansList_IsRefused()
    {
        two["config"]!["mutate"] = new JsonArray("src/b.ts", "src/c.ts");

        return RefusedJoinAsync("""shard 2 mutated ["src/b.ts","src/c.ts"], the plan gives it ["src/b.ts"]""");
    }

    [Fact]
    public Task ShardOneThatAlsoMutatedTheListedFile_IsRefused()
    {
        one["config"]!["mutate"] = new JsonArray([.. Config.Select(entry => JsonValue.Create(entry))]);

        return RefusedJoinAsync("""shard 1 mutated ["src/**/*.ts","!src/**/*.test.ts"], the plan gives it ["src/**/*.ts","!src/**/*.test.ts","!src/b.ts"]""");
    }

    [Theory]
    [InlineData("1111111111111111111111111111111111111111", Setup, "commits")]
    [InlineData(Commit, "1111111111111111111111111111111111111111", "setups")]
    [InlineData(null, Setup, "commits")]
    [InlineData(Commit, null, "setups")]
    public async Task ShardsThatRecordedDifferently_AreRefused(string? commit, string? setup, string kind)
    {
        WriteShard(1, one);
        WriteShard(2, two, commit, setup);

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>()
            .WithMessage($"merge refused: the shards recorded different {kind}");
    }

    [Fact]
    public async Task OnlyTheSecondShardRecordingACommit_IsRefused()
    {
        WriteShard(1, one, commit: null);
        WriteShard(2, two);

        await FluentActions.Awaiting(MergeAsync).Should().ThrowAsync<ToolStopException>()
            .WithMessage("merge refused: the shards recorded different commits");
    }

    [Fact]
    public Task ShardsWithDifferentSchemaVersions_AreRefused()
    {
        two["schemaVersion"] = "2";

        return RefusedJoinAsync("schema versions differ: 1.0, 2");
    }

    [Fact]
    public Task AFileInShardTwosReportThatNoShardOwns_IsRefused()
    {
        two["files"]!["src/d.ts"] = new JsonObject { ["mutants"] = new JsonArray() };
        two["files"]!["src/e.ts"] = new JsonObject { ["mutants"] = new JsonArray() };

        return RefusedJoinAsync("src/d.ts, src/e.ts is in shard 2's report, but no shard owns it");
    }

    [Fact]
    public Task ATestIdShardTwosReportDoesNotList_IsRefused()
    {
        two["files"]!["src/b.ts"]!["mutants"]![0]!["coveredBy"]!.AsArray().Add("7");

        return RefusedJoinAsync("shard 2 names test 7, which its report does not list");
    }

    [Fact]
    public Task AShardTwoTestShardOneDidNotRun_IsRefused()
    {
        two["testFiles"]!["src/b.test.ts"]!["tests"]![0]!["name"] = "b renamed";

        return RefusedJoinAsync("""shard 2's test ["src/b.test.ts","b renamed",2,3] is not exactly one test of shard 1""");
    }

    [Fact]
    public Task AShardTwoTestAtAnotherPosition_IsRefused()
    {
        two["testFiles"]!["src/b.test.ts"]!["tests"]![0]!["location"]!["start"]!["column"] = 4;

        return RefusedJoinAsync("""shard 2's test ["src/b.test.ts","b one",2,4] is not exactly one test of shard 1""");
    }

    [Fact]
    public Task AShardTwoTestOnAnotherLine_IsRefused()
    {
        two["testFiles"]!["src/b.test.ts"]!["tests"]![0]!["location"]!["start"]!["line"] = 4;

        return RefusedJoinAsync("""shard 2's test ["src/b.test.ts","b one",4,3] is not exactly one test of shard 1""");
    }

    [Fact]
    public Task ATestTwoTestsOfShardOneShare_IsRefused()
    {
        one["testFiles"]!["src/b.test.ts"]!["tests"]![1]!["location"]!["start"]!["line"] = 2;

        return RefusedJoinAsync("""shard 2's test ["src/b.test.ts","b one",2,3] is not exactly one test of shard 1""");
    }

    [Fact]
    public Task ATestTwoTestsOfShardTwoShare_IsRefused()
    {
        two["testFiles"]!["src/b.test.ts"]!["tests"]![1]!["location"]!["start"]!["line"] = 2;

        return RefusedJoinAsync("""shard 2 runs more than one test ["src/b.test.ts","b one",2,3]""");
    }

    [Fact]
    public async Task OneShard_ReplacesWhatAnEarlierMergeLeft()
    {
        plan = new PlanFile(1, Config, [], Full: false);
        one["config"]!["mutate"] = new JsonArray([.. Config.Select(entry => JsonValue.Create(entry))]);
        WriteShard(1, one);
        Directory.CreateDirectory(Output);
        Merged.Record("stale", "stale");
        await File.WriteAllTextAsync(Merged.Report, "{}", TestContext.Current.CancellationToken);

        await MergeAsync();

        (await File.ReadAllTextAsync(Merged.Report, TestContext.Current.CancellationToken)).Should().Be(one.ToJsonString());
        Merged.Commit.Should().Be(Commit);
        Merged.Setup.Should().Be(Setup);
    }

    [Fact]
    public async Task ATestFileWithoutTests_HasNoneToMap()
    {
        one["testFiles"]!["src/c.test.ts"] = new JsonObject();
        two["testFiles"]!["src/c.test.ts"] = new JsonObject();

        (await MergedAsync())["testFiles"]!.AsObject().Select(file => file.Key).Should().Contain("src/c.test.ts");
    }

    [Fact]
    public async Task TwoAlikeTestsNoShardTwoMutantNames_StillMerge()
    {
        one["testFiles"]!["src/a.test.ts"]!["tests"]!.AsArray().Add(JsonNode.Parse("""{"id": "4", "name": "a three", "location": {"start": {"line": 11, "column": 3}}}"""));
        one["testFiles"]!["src/a.test.ts"]!["tests"]!.AsArray().Add(JsonNode.Parse("""{"id": "5", "name": "a three", "location": {"start": {"line": 11, "column": 3}}}"""));
        two["testFiles"]!["src/a.test.ts"]!["tests"]!.AsArray().Add(JsonNode.Parse("""{"id": "8", "name": "a three", "location": {"start": {"line": 11, "column": 3}}}"""));
        two["testFiles"]!["src/a.test.ts"]!["tests"]!.AsArray().Add(JsonNode.Parse("""{"id": "9", "name": "a three", "location": {"start": {"line": 11, "column": 3}}}"""));

        (await MergedAsync())["files"]!.AsObject().Count.Should().Be(3);
    }

    [Fact]
    public Task ATestWithoutAName_IsKeyedByWhatItHas()
    {
        two["testFiles"]!["src/b.test.ts"]!["tests"]![0]!.AsObject().Remove("name");
        two["testFiles"]!["src/b.test.ts"]!["tests"]![0]!.AsObject().Remove("location");

        return RefusedJoinAsync("""shard 2's test ["src/b.test.ts",null,null,null] is not exactly one test of shard 1""");
    }

    [Fact]
    public async Task ReportsWithoutTestFiles_MergeMutantsThatNameNoTest()
    {
        one.Remove("testFiles");
        two.Remove("testFiles");
        two["files"]!["src/b.ts"] = JsonNode.Parse("""{"mutants": [{"id": "0", "status": "NoCoverage", "coveredBy": []}]}""");

        var merged = await MergedAsync();

        merged["files"]!["src/b.ts"]!["mutants"]!.ToJsonString().Should().Be(/*lang=json,strict*/ """[{"id":"3","status":"NoCoverage","coveredBy":[]}]""");
    }
}
