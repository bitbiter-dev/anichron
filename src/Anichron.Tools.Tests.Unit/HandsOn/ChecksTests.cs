using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class ChecksTests : IDisposable
{
    private readonly ScratchDirectory folder = new(Path.GetTempPath(), "hands-on-checks-");
    private readonly FakeTestbed testbed = new();

    public void Dispose() => folder.Dispose();

    private string ChecksFile => Path.Combine(folder.Path, "checks.json");

    private async Task<Checklist> ReadAsync(string text)
    {
        await File.WriteAllTextAsync(ChecksFile, text, TestContext.Current.CancellationToken);
        return await Checks.ReadAsync(ChecksFile, testbed, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task AValidFile_IsReadInItsOrder_WithWhatACheckLeavesOut()
    {
        var checklist = await ReadAsync(HandsOnFixture.Text);

        checklist.Devices.Should().Equal(new Device("phone", "Phone"), new Device("laptop", "Laptop"));
        checklist.Areas.Should().BeEquivalentTo(
            [
                new Area("session", "Session", "Signing in and out.", "Signed out", "Sign in and out.")
                {
                    Setup = [["fast"]],
                    Reset = [["normal"], ["unlock"]],
                    Checks =
                    [
                        new Check("session.a", "Check A", Blocking: true) { Devices = ["phone", "laptop"], Refs = ["#1"], Command = ["expire-session", "mira"] },
                        new Check("session.b", "Check B", Blocking: false) { Devices = ["phone"], Wait = 3 },
                        new Check("session.c", "Check C", Blocking: true) { Devices = ["laptop"] },
                        new Check("session.d", "Check D", Blocking: true) { Devices = ["phone"], NotCovered = true },
                    ],
                },
                new Area("home", "Home", "Home's cards.", "Signed in, on Home", "Scroll.")
                {
                    Checks =
                    [
                        new Check("home.a", "Home A", Blocking: false) { Devices = ["phone", "laptop"], Refs = ["#2", "#3"] },
                        new Check("home.b", "Home B", Blocking: true) { Devices = ["phone"] },
                    ],
                },
            ],
            options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task AFileThatBreaksRules_StopsWithEachOne()
    {
        var checks = HandsOnFixture.Checks();
        checks["areas"]![1]!["id"] = "session";
        checks["areas"]![0]!["checks"]![1]!.AsObject().Remove("blocking");

        var read = () => ReadAsync(checks.ToJsonString());

        (await read.Should().ThrowAsync<ToolStopException>())
            .WithMessage("check session.b: blocking is missing or not a boolean\nduplicate area id session");
    }

    [Theory]
    [InlineData("{")]
    [InlineData(null)]
    public async Task AFileThatIsNotJson_OrNotThere_IsRefused(string? text)
    {
        var read = () => text is null ? Checks.ReadAsync(ChecksFile, testbed, TestContext.Current.CancellationToken) : ReadAsync(text);

        (await read.Should().ThrowAsync<ToolStopException>()).WithMessage($"{ChecksFile} is not valid JSON");
    }

    [Theory]
    [InlineData("arities", "commands' arguments")]
    [InlineData("cases", "cases' ids")]
    public async Task WithoutTheTestbedsListings_NoFileIsRead(string listing, string said)
    {
        testbed.Failing.Add(listing);

        var read = () => ReadAsync(HandsOnFixture.Text);

        (await read.Should().ThrowAsync<ToolStopException>()).WithMessage($"cannot read the {said} from /repo/scripts/testbed.sh");
    }

    private static JsonArray Cases => ["undated", "scenario-move"];

    private static IReadOnlyList<string> Validate(Action<JsonNode>? change = null)
    {
        var checks = HandsOnFixture.Checks();
        change?.Invoke(checks);
        return Checks.Validate(checks, FakeTestbed.Commands, Cases);
    }

    [Fact]
    public void AValidFile_HasNoErrors() => Validate().Should().BeEmpty();

    [Fact]
    public void ADuplicateCheckId_Fails()
        => Validate(c => c["areas"]![1]!["checks"]![0]!["id"] = "session.a").Should().Equal("duplicate check id session.a");

    [Fact]
    public void ADuplicateAreaId_Fails()
        => Validate(c => c["areas"]![1]!["id"] = "session").Should().Equal("duplicate area id session");

    [Fact]
    public void DuplicatesAreListedInIdOrder()
        => Validate(c =>
            {
                c["areas"]![1]!["checks"]![0]!["id"] = "session.c";
                c["areas"]![1]!["checks"]![1]!["id"] = "session.a";
            })
            .Should().Equal("duplicate check id session.a", "duplicate check id session.c");

    [Fact]
    public void ACheckMissingAField_Fails()
        => Validate(c => c["areas"]![0]!["checks"]![1]!.AsObject().Remove("blocking"))
            .Should().Equal("check session.b: blocking is missing or not a boolean");

    [Theory]
    [InlineData("id", "string")]
    [InlineData("name", "string")]
    [InlineData("summary", "string")]
    [InlineData("startIn", "string")]
    [InlineData("tapAround", "string")]
    [InlineData("checks", "array")]
    public void AnAreaMissingAField_Fails(string field, string type)
    {
        var errors = Validate(c => c["areas"]![1]!.AsObject().Remove(field));

        errors[0].Should().Be($"area {(field == "id" ? "?" : "home")}: {field} is missing or not a {type}");
    }

    [Theory]
    [InlineData("id", "string")]
    [InlineData("text", "string")]
    [InlineData("devices", "array")]
    [InlineData("refs", "array")]
    public void ACheckWithAFieldOfAnotherType_Fails(string field, string type)
    {
        var errors = Validate(c => c["areas"]![1]!["checks"]![0]![field] = field == "id" ? 7 : JsonValue.Create(true));

        errors.Should().StartWith($"check {(field == "id" ? "7" : "home.a")}: {field} is missing or not a {type}");
    }

    [Fact]
    public void AnAreaWhoseStartInIsNotAString_Fails()
        => Validate(c => c["areas"]![0]!["startIn"] = new JsonArray("Signed out"))
            .Should().Equal("area session: startIn is missing or not a string");

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("\"60\"")]
    [InlineData("99999999999")]
    public void AWaitThatIsNoPositiveWholeNumber_Fails(string wait)
        => Validate(c => c["areas"]![0]!["checks"]![1]!["wait"] = JsonNode.Parse(wait))
            .Should().Equal("check session.b: wait is not a positive whole number of seconds");

    [Fact]
    public void AnUnknownDevice_Fails()
        => Validate(c => c["areas"]![1]!["checks"]![1]!["devices"] = new JsonArray("phone", "tablet", 3))
            .Should().Equal("check home.b: unknown device tablet", "check home.b: unknown device 3");

    [Fact]
    public void ACommandOutsideTheListing_FailsNamingTheAllowedOnes()
        => Validate(c => c["areas"]![0]!["checks"]![0]!["command"] = new JsonArray("reset"))
            .Should().Equal("check session.a: [\"reset\"] is not a command a check may run (fast, normal, expire-session, unlock, due, delete)");

    [Theory]
    [InlineData("""["unlock","mira"]""")]
    [InlineData("[\"expire-session\"]")]
    [InlineData("[]")]
    [InlineData("""["unlock",1]""")]
    [InlineData("[1]")]
    [InlineData("\"unlock\"")]
    public void ACommandThatIsNoListOfTheRightArguments_Fails(string command)
        => Validate(c => c["areas"]![0]!["reset"]![1] = JsonNode.Parse(command))
            .Should().Equal($"area session: {command} is not a command a check may run (fast, normal, expire-session, unlock, due, delete)");

    [Fact]
    public void ACommandWithItsArguments_Passes()
        => Validate(c => c["areas"]![1]!["setup"] = new JsonArray(new JsonArray("due", "crawl"))).Should().BeEmpty();

    [Theory]
    [InlineData("setup")]
    [InlineData("reset")]
    public void ASetupOrResetThatIsNoList_Fails(string field)
        => Validate(c => c["areas"]![0]![field] = "fast").Should().Equal("area session: setup and reset are lists of commands");

    [Fact]
    public void ANullSetup_IsNone()
        => Validate(c => c["areas"]![0]!["setup"] = null).Should().BeEmpty();

    [Fact]
    public void ACaseTheTestbedDoesNotDefine_Fails()
        => Validate(c => c["areas"]![1]!["checks"]![0]!["text"] = "Open `undated`, `scenario-mvoe` and `CHECKLIST.md`, then `scenario-move`.")
            .Should().Equal("check home.a: unknown case scenario-mvoe", "check home.a: unknown case CHECKLIST.md");

    [Fact]
    public void ACheckIdEndingInAnythingElse_Fails()
        => Validate(c => c["areas"]![1]!["checks"]![0]!["id"] = "home.anything-else")
            .Should().Equal("check home.anything-else: ids ending in .anything-else are reserved for anything-else entries");

    [Theory]
    [InlineData(/*lang=json,strict*/ """{"areas":[]}""", "devices: an object of device id to name")]
    [InlineData(/*lang=json,strict*/ """{"devices":{},"areas":[]}""", "devices: an object of device id to name")]
    [InlineData(/*lang=json,strict*/ """{"devices":["phone"],"areas":[]}""", "devices: an object of device id to name")]
    [InlineData(/*lang=json,strict*/ """{"devices":{"phone":"Phone","laptop":1},"areas":[]}""", "devices: an object of device id to name")]
    [InlineData(/*lang=json,strict*/ """{"devices":{"phone":null},"areas":[]}""", "devices: an object of device id to name")]
    [InlineData(/*lang=json,strict*/ """{"devices":{"phone":"Phone"}}""", "areas: a list")]
    [InlineData(/*lang=json,strict*/ """{"devices":{"phone":"Phone"},"areas":{}}""", "areas: a list")]
    public void TheTopLevel_NeedsDevicesAndAreas(string document, string error)
        => Checks.Validate(JsonNode.Parse(document), FakeTestbed.Commands, Cases).Should().Equal(error);

    [Fact]
    public void ACheckWithoutDevicesOrAnAreaWithoutChecks_IsReportedOnce()
        => Checks.Validate(
                JsonNode.Parse("""
                    {"devices":{"phone":"Phone"},"areas":[{"id":"a","name":"A","summary":"S","startIn":"I","tapAround":"T"},
                      {"id":"b","name":"B","summary":"S","startIn":"I","tapAround":"T","checks":[{"id":"b.1","text":"x","blocking":true,"refs":[]}]}]}
                    """),
                FakeTestbed.Commands,
                Cases)
            .Should().Equal("area a: checks is missing or not a array", "check b.1: devices is missing or not a array");

    [Fact]
    public void ACheckWithoutAnId_IsNamedByAQuestionMark()
        => Validate(c => c["areas"]![0]!["checks"]![1]!.AsObject().Remove("id"))
            .Should().Equal("check ?: id is missing or not a string");

    [Fact]
    public void ARefThatIsNoString_Fails()
        => Validate(c => c["areas"]![0]!["checks"]![1]!["refs"] = new JsonArray("#1", 2, null))
            .Should().Equal("check session.b: ref 2 is not a string", "check session.b: ref null is not a string");

    [Fact]
    public void ANullCommandInASetup_Fails()
        => Validate(c => c["areas"]![1]!["setup"] = new JsonArray((JsonNode?)null))
            .Should().Equal("area home: null is not a command a check may run (fast, normal, expire-session, unlock, due, delete)");

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("1")]
    [InlineData("true")]
    public void AFieldOfAnotherType_Fails(string value)
        => Validate(c => c["areas"]![0]!["checks"]![1]!["text"] = JsonNode.Parse(value))
            .Should().Equal("check session.b: text is missing or not a string");

    [Fact]
    public void ACommandWithAWordThatIsNoString_Fails()
        => Validate(c => c["areas"]![0]!["checks"]![0]!["command"] = new JsonArray("due", 1))
            .Should().Equal("check session.a: [\"due\",1] is not a command a check may run (fast, normal, expire-session, unlock, due, delete)");

    [Fact]
    public void ChecksWithoutIds_AreDuplicatesNamedNull()
        => Validate(c =>
            {
                c["areas"]![0]!["checks"]![0]!.AsObject().Remove("id");
                c["areas"]![0]!["checks"]![1]!.AsObject().Remove("id");
            })
            .Should().EndWith("duplicate check id null");
}
