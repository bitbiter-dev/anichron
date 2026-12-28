using Anichron.Tools.HandsOn;
using System.Text.Json.Nodes;

namespace Anichron.Tools.Tests.Unit.HandsOn;

public sealed class ChecksTests : IDisposable
{
    private const string Allowed = "(fast, normal, expire-session, unlock, due, delete)";

    private const string NoSentence = "is not one sentence, a capital or a backtick first, a full stop last and no colon inside";

    private readonly ScratchDirectory folder = new(Path.GetTempPath(), "hands-on-checks-");
    private readonly FakeTestbed testbed = new();

    public void Dispose() => folder.Dispose();

    private Task<Checklist> ReadAsync(Action<ChecklistFiles>? change = null)
    {
        var files = HandsOnFixture.Files();
        change?.Invoke(files);
        return Checks.ReadAsync(files.WriteTo(folder.Path), testbed, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task ValidFiles_AreReadInTheIndexsOrder_WithWhatACheckLeavesOut()
    {
        var checklist = await ReadAsync();

        checklist.Devices.Should().Equal(new Device("phone", "Phone"), new Device("laptop", "Laptop"));
        checklist.Conditions.Should().Equal(
            new Condition("reduce-motion", "Reduce Motion", "Turn Reduce Motion on.", "Turn Reduce Motion off."),
            new Condition("dark", "Dark appearance", "Set the device to dark.", "Set the device to light."));
        checklist.Areas.Should().BeEquivalentTo(
            [
                new Area("session", "Session", "Signing in and out.", "Signed out", "Sign in and out.")
                {
                    Setup = [["fast"]],
                    Reset = [["normal"], ["unlock"]],
                    Steps =
                    [
                        new Step("Do A.")
                        {
                            Command = ["expire-session", "mira"],
                            Checks = [new Check("session.a", "Do A.", "Check A.", Blocking: true) { Devices = ["phone", "laptop"], Refs = ["#1"] }],
                        },
                        new Step("Do B.") { Wait = 3, Checks = [new Check("session.b", "Do B.", "Check B.", Blocking: false) { Devices = ["phone"] }] },
                        new Step("Do C.") { Checks = [new Check("session.c", "Do C.", "Check C.", Blocking: true) { Devices = ["laptop"] }] },
                        new Step("Do D.") { Checks = [new Check("session.d", "Do D.", "Check D.", Blocking: true) { Devices = ["phone"], NotCovered = true }] },
                    ],
                },
                new Area("home", "Home", "Home's cards.", "Signed in, on Home", "Scroll.")
                {
                    Steps =
                    [
                        new Step("Do home A.") { Checks = [new Check("home.a", "Do home A.", "Home A.", Blocking: false) { Devices = ["phone", "laptop"], Refs = ["#2", "#3"] }] },
                        new Step("Do home B.") { Checks = [new Check("home.b", "Do home B.", "Home B.", Blocking: true) { Devices = ["phone"] }] },
                    ],
                },
            ],
            options => options.WithStrictOrdering());
    }

    [Fact]
    public async Task TheAreas_ComeInTheIndexsOrder()
        => (await ReadAsync(f => f.Index["areas"] = new JsonArray("home", "session"))).Areas.Select(area => area.Id).Should().Equal("home", "session");

    [Fact]
    public async Task DevicesRefsAndBlocking_ComeFromTheNearestThatSaysThem()
    {
        var checklist = await ReadAsync(f =>
        {
            f.Areas["home"]!["devices"] = new JsonArray("both");
            f.Areas["home"]!["refs"] = new JsonArray("#7");
            f.Areas["home"]!["blocking"] = true;
            f.Areas["home"]!["steps"] = JsonNode.Parse(
                """
                [
                  { "do": "Look.", "setup": [["delete"]], "checks": [{ "id": "home.area", "see": "It shows.", "needs": "dark" }] },
                  { "do": "Tap.", "devices": ["phone"], "refs": [], "blocking": false, "checks": [
                    { "id": "home.step", "see": "It opens." },
                    { "id": "home.check", "see": "It closes.", "devices": ["laptop"], "refs": ["#8"], "blocking": true }] }
                ]
                """);
        });

        var home = checklist.Areas[1];
        home.Steps[0].Setup.Should().ContainSingle().Which.Should().Equal("delete");
        home.Checks.Select(check => $"{check.Id} [{string.Join(' ', check.Devices)}] [{string.Join(' ', check.Refs)}] {check.Blocking} {check.Needs}")
            .Should().Equal("home.area [phone laptop] [#7] True dark", "home.step [phone] [] False ", "home.check [laptop] [#8] True ");
    }

    [Fact]
    public async Task ACheck_HasTheCasesOfItsActionAndItsExpectation_OnceEach()
    {
        var checklist = await ReadAsync(f =>
        {
            f.StepsOf("home")[0]!["do"] = "Open the `undated` case.";
            f.CheckOf("home", 0)["see"] = "`burst` follows `undated`.";
        });

        checklist.Areas[1].Checks.First().Cases.Should().Equal("undated", "burst");
    }

    [Fact]
    public async Task FilesThatBreakRules_StopWithEachOne()
    {
        var read = () => ReadAsync(f =>
        {
            f.CheckOf("home", 1)["id"] = "session.a";
            f.CheckOf("session", 1).AsObject().Remove("blocking");
        });

        (await read.Should().ThrowAsync<ToolStopException>())
            .WithMessage("check session.b: no blocking on it, its step or its area\nduplicate check id session.a");
    }

    [Theory]
    [InlineData("checks.json", "{")]
    [InlineData("checks.json", null)]
    [InlineData("areas/home.json", "{")]
    public async Task AFileThatIsNotJson_OrNotThere_IsRefused(string name, string? content)
    {
        var index = HandsOnFixture.Files().WriteTo(folder.Path);
        var file = Path.Combine(folder.Path, name);
        if (content is null)
            File.Delete(file);
        else
            await File.WriteAllTextAsync(file, content, TestContext.Current.CancellationToken);

        var read = () => Checks.ReadAsync(index, testbed, TestContext.Current.CancellationToken);

        (await read.Should().ThrowAsync<ToolStopException>()).WithMessage($"{file} cannot be read: ?*");
    }

    [Theory]
    [InlineData("checks.json", /*lang=json,strict*/ """{ "devices": {}, "devices": {} }""", "devices")]
    [InlineData("areas/home.json", /*lang=json,strict*/ """{ "steps": [{ "wait": 1, "wait": 2 }] }""", "wait")]
    public async Task AFileWithAFieldTwice_IsRefusedByItsNameAndTheFields(string name, string content, string field)
    {
        var index = HandsOnFixture.Files().WriteTo(folder.Path);
        var file = Path.Combine(folder.Path, name);
        await File.WriteAllTextAsync(file, content, TestContext.Current.CancellationToken);

        var read = () => Checks.ReadAsync(index, testbed, TestContext.Current.CancellationToken);

        (await read.Should().ThrowAsync<ToolStopException>()).WithMessage($"{file} cannot be read: *{field}*");
    }

    [Fact]
    public async Task OnlyTheAreasJsonFiles_AreRead_InTheirNamesOrder()
    {
        var files = HandsOnFixture.Files();
        foreach (var name in new[] { "zoom", "about", "search" })
            files.Areas[name] = new JsonObject();
        var index = files.WriteTo(folder.Path);
        await File.WriteAllTextAsync(Path.Combine(folder.Path, "areas", "notes.txt"), "{", TestContext.Current.CancellationToken);

        var read = () => Checks.ReadAsync(index, testbed, TestContext.Current.CancellationToken);

        (await read.Should().ThrowAsync<ToolStopException>()).Which.Message.Split('\n').Should().StartWith(
            [
                "area about: the index doesn't list areas/about.json",
                "area search: the index doesn't list areas/search.json",
                "area zoom: the index doesn't list areas/zoom.json",
            ]);
    }

    [Fact]
    public async Task AnIndexWithoutAnAreasFolder_MissesEachArea()
    {
        var index = HandsOnFixture.Files().WriteTo(folder.Path);
        Directory.Delete(Path.Combine(folder.Path, "areas"), recursive: true);

        var read = () => Checks.ReadAsync(index, testbed, TestContext.Current.CancellationToken);

        (await read.Should().ThrowAsync<ToolStopException>()).WithMessage("area session: areas/session.json is missing\narea home: areas/home.json is missing");
    }

    [Theory]
    [InlineData("arities", "commands' arguments")]
    [InlineData("cases", "cases' ids")]
    public async Task WithoutTheTestbedsListings_NoFileIsRead(string listing, string said)
    {
        testbed.Failing.Add(listing);

        var read = () => ReadAsync();

        (await read.Should().ThrowAsync<ToolStopException>()).WithMessage($"cannot read the {said} from /repo/scripts/testbed.sh");
    }

    private static JsonArray Cases => ["undated", "scenario-move"];

    private static IReadOnlyList<string> Validate(Action<ChecklistFiles>? change = null)
    {
        var files = HandsOnFixture.Files();
        change?.Invoke(files);
        return Checks.Validate(files.Index, files.Areas, FakeTestbed.Commands, Cases);
    }

    [Fact]
    public void ValidFiles_HaveNoErrors() => Validate().Should().BeEmpty();

    [Fact]
    public void AnAreaFileTheIndexDoesNotList_Fails()
        => Validate(f => f.Areas["search"] = new JsonObject()).Should().Equal("area search: the index doesn't list areas/search.json");

    [Fact]
    public void AListedAreaWithoutItsFile_Fails()
        => Validate(f => f.Areas.Remove("home")).Should().Equal("area home: areas/home.json is missing");

    [Fact]
    public void AnAreaWhoseIdIsNotItsFilesName_Fails()
        => Validate(f => f.Areas["home"]!["id"] = "house").Should().Equal("area home: its file's id is house");

    [Fact]
    public void AnAreaListedTwice_Fails()
        => Validate(f => f.Index["areas"]!.AsArray().Add("home")).Should().Equal("duplicate area id home");

    [Fact]
    public void DuplicatesAreListedInIdOrder_AcrossTheFiles()
        => Validate(f =>
            {
                f.CheckOf("home", 0)["id"] = "session.c";
                f.CheckOf("home", 1)["id"] = "session.a";
            })
            .Should().Equal("duplicate check id session.a", "duplicate check id session.c");

    [Theory]
    [InlineData("id", "a string")]
    [InlineData("name", "a string")]
    [InlineData("summary", "a string")]
    [InlineData("startIn", "a string")]
    [InlineData("tapAround", "a string")]
    [InlineData("steps", "an array")]
    public void AnAreaMissingAField_Fails(string field, string type)
        => Validate(f => f.Areas["home"]!.AsObject().Remove(field)).Should().Equal($"area home: {field} is missing or not {type}");

    [Theory]
    [InlineData("do", "a string")]
    [InlineData("checks", "an array")]
    public void AStepMissingAField_Fails(string field, string type)
        => Validate(f => f.StepsOf("home")[1]!.AsObject().Remove(field)).Should().Equal($"area home, step 2: {field} is missing or not {type}");

    [Fact]
    public void ACheckMissingItsExpectation_Fails()
        => Validate(f => f.CheckOf("home", 0).AsObject().Remove("see")).Should().Equal("check home.a: see is missing or not a string");

    [Fact]
    public void AFieldTheFormatDoesNotList_Fails()
        => Validate(f =>
            {
                f.Index["group"] = new JsonObject();
                f.Index["conditions"]![0]!["needs"] = "dark";
                f.Areas["home"]!["wait"] = 3;
                f.StepsOf("home")[0]!["see"] = "It shows.";
                f.CheckOf("home", 0)["blockng"] = false;
                f.CheckOf("home", 1)["need"] = "dark";
            })
            .Should().Equal(
                "index: unknown field group",
                "condition reduce-motion: unknown field needs",
                "area home: unknown field wait",
                "area home, step 1: unknown field see",
                "check home.a: unknown field blockng",
                "check home.b: unknown field need");

    [Fact]
    public void EveryFieldTheFormatLists_Passes()
        => Validate(f =>
            {
                var home = f.Areas["home"]!;
                home["devices"] = new JsonArray("both");
                home["refs"] = new JsonArray("#7");
                home["blocking"] = true;
                home["setup"] = new JsonArray();
                home["reset"] = new JsonArray();
                home["steps"] = JsonNode.Parse(
                    """
                    [{ "do": "Look.", "devices": ["phone"], "refs": [], "blocking": false, "setup": [["delete"]], "command": ["unlock"], "wait": 3, "checks": [
                      { "id": "home.a", "see": "It shows.", "devices": ["laptop"], "refs": ["#8"], "blocking": true, "needs": "dark", "notCovered": "Takes hours." }] }]
                    """);
            })
            .Should().BeEmpty();

    [Theory]
    [InlineData("false")]
    [InlineData("null")]
    [InlineData("\"\"")]
    [InlineData("\" \"")]
    public void ANotCoveredWithoutAReason_Fails(string value)
        => Validate(f => f.CheckOf("home", 0)["notCovered"] = JsonNode.Parse(value)).Should().Equal("check home.a: notCovered is not a reason");

    [Theory]
    [InlineData("[]")]
    [InlineData("\"phone\"")]
    [InlineData("null")]
    public void AGroupWithoutADevice_Fails(string members)
        => Validate(f => f.Index["groups"]!["none"] = JsonNode.Parse(members)).Should().Equal("group none: a list of at least one device");

    [Fact]
    public void AnAreaWithoutAStep_AndAStepWithoutACheck_Fail()
        => Validate(f =>
            {
                f.Areas["session"]!["steps"] = new JsonArray();
                f.StepsOf("home")[1]!["checks"] = new JsonArray();
            })
            .Should().Equal("area session: steps is empty", "area home, step 2: checks is empty");

    [Fact]
    public void AnIdThatIsNoString_Fails()
        => Validate(f => f.CheckOf("home", 0)["id"] = 7).Should().Equal("check 7: id is missing or not a string");

    [Fact]
    public void ChecksWithoutIds_AreNamedByAQuestionMark_AndAreDuplicatesNamedNull()
        => Validate(f =>
            {
                f.CheckOf("home", 0).AsObject().Remove("id");
                f.CheckOf("home", 1).AsObject().Remove("id");
            })
            .Should().Equal("check ?: id is missing or not a string", "check ?: id is missing or not a string", "duplicate check id null");

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("1")]
    [InlineData("true")]
    public void AnActionOfAnotherType_Fails(string value)
        => Validate(f => f.StepsOf("home")[0]!["do"] = JsonNode.Parse(value)).Should().Equal("area home, step 1: do is missing or not a string");

    [Fact]
    public void AnAreaThatIsNoObject_MissesEveryField()
        => Validate(f => f.Areas["home"] = new JsonArray()).Should().HaveCount(6).And.HaveElementAt(0, "area home: id is missing or not a string");

    [Theory]
    [InlineData("open it.")]
    [InlineData("Open it")]
    [InlineData("Open it: it shows.")]
    [InlineData("Open it. It shows.")]
    [InlineData("Is it open? It shows.")]
    [InlineData("It says \"Nothing yet.\" in the middle.")]
    [InlineData("It opens (at once!) and stays.")]
    [InlineData("")]
    public void AnActionOrExpectationThatIsNoOneSentence_Fails(string sentence)
        => Validate(f =>
            {
                f.StepsOf("home")[0]!["do"] = sentence;
                f.CheckOf("home", 0)["see"] = sentence;
            })
            .Should().Equal($"area home, step 1: do {NoSentence}", $"check home.a: see {NoSentence}");

    [Theory]
    [InlineData("`undated` shows at 10:30.")]
    [InlineData("Über v1.2 stands \"Nothing yet\", and /day/2026 opens.")]
    public void OneSentence_Passes(string sentence)
        => Validate(f => f.CheckOf("home", 0)["see"] = sentence).Should().BeEmpty();

    private static string Words(int count) => $"Go{string.Concat(Enumerable.Repeat(" on", count - 1))}.";

    [Fact]
    public void AnActionAndAnExpectation_HaveACapOnTheirWords()
    {
        Validate(f =>
        {
            f.StepsOf("home")[0]!["do"] = Words(30);
            f.CheckOf("home", 0)["see"] = Words(25);
        }).Should().BeEmpty();
        Validate(f =>
        {
            f.StepsOf("home")[0]!["do"] = Words(31);
            f.CheckOf("home", 0)["see"] = Words(26);
        }).Should().Equal("area home, step 1: do has 31 words, over 30", "check home.a: see has 26 words, over 25");
    }

    [Fact]
    public void AConditionInTheText_Fails()
        => Validate(f =>
            {
                f.StepsOf("home")[0]!["do"] = "Turn on reduce motion.";
                f.CheckOf("home", 0)["see"] = "It cuts in Reduce Motion.";
            })
            .Should().Equal(
                "area home, step 1: do names the condition Reduce Motion, which needs says",
                "check home.a: see names the condition Reduce Motion, which needs says");

    [Fact]
    public void ACaseTheTestbedDoesNotDefine_Fails()
        => Validate(f =>
            {
                f.StepsOf("home")[0]!["do"] = "Open `undated`, `scenario-mvoe` and `CHECKLIST.md`.";
                f.CheckOf("home", 0)["see"] = "The `scenario-move` and the `burst` case show.";
            })
            .Should().Equal("area home, step 1: unknown case scenario-mvoe", "area home, step 1: unknown case CHECKLIST.md", "check home.a: unknown case burst");

    [Fact]
    public void AnUnknownCondition_Fails()
        => Validate(f => f.CheckOf("home", 0)["needs"] = "motion").Should().Equal("check home.a: unknown condition motion");

    [Fact]
    public void ANullCondition_Fails()
        => Validate(f => f.CheckOf("home", 0)["needs"] = null).Should().Equal("check home.a: unknown condition null");

    [Fact]
    public void ACheckIdEndingInAnythingElse_Fails()
        => Validate(f => f.CheckOf("home", 0)["id"] = "home.anything-else")
            .Should().Equal("check home.anything-else: ids ending in .anything-else are reserved for anything-else entries");

    [Theory]
    [InlineData("0")]
    [InlineData("-5")]
    [InlineData("1.5")]
    [InlineData("\"60\"")]
    [InlineData("99999999999")]
    [InlineData("null")]
    public void AWaitThatIsNoPositiveWholeNumber_Fails(string wait)
        => Validate(f => f.StepsOf("session")[1]!["wait"] = JsonNode.Parse(wait))
            .Should().Equal("area session, step 2: wait is not a positive whole number of seconds");

    [Fact]
    public void AnUnknownDevice_Fails_WhereverItStands()
        => Validate(f =>
            {
                f.Areas["home"]!["devices"] = new JsonArray("tablet");
                f.StepsOf("home")[1]!["devices"] = new JsonArray("both", "tv");
                f.CheckOf("home", 1)["devices"] = new JsonArray("phone", 3);
            })
            .Should().Equal("area home: unknown device tablet", "area home, step 2: unknown device tv", "check home.b: unknown device 3");

    [Theory]
    [InlineData("devices", "\"phone\"", "an array")]
    [InlineData("refs", "\"#1\"", "an array")]
    [InlineData("blocking", "\"yes\"", "a boolean")]
    [InlineData("blocking", "null", "a boolean")]
    public void ASharedFieldOfAnotherType_Fails(string field, string value, string type)
        => Validate(f => f.StepsOf("home")[1]![field] = JsonNode.Parse(value)).Should().Equal($"area home, step 2: {field} is not {type}");

    [Fact]
    public void ARefThatIsNoString_Fails()
        => Validate(f => f.CheckOf("session", 1)["refs"] = new JsonArray("#1", 2, null))
            .Should().Equal("check session.b: ref 2 is not a string", "check session.b: ref null is not a string");

    [Theory]
    [InlineData(null)]
    [InlineData("[]")]
    public void ACheckWithoutDevices_Fails(string? devices)
        => Validate(f =>
            {
                f.CheckOf("home", 1).AsObject().Remove("devices");
                if (devices is not null)
                    f.CheckOf("home", 1)["devices"] = JsonNode.Parse(devices);
            })
            .Should().Equal("check home.b: no devices on it, its step or its area");

    [Fact]
    public void AValueThatRepeatsWhatItInherits_Fails()
        => Validate(f =>
            {
                f.Areas["home"]!["devices"] = new JsonArray("laptop", "phone");
                f.Areas["home"]!["refs"] = new JsonArray("#3", "#2");
                f.Areas["home"]!["blocking"] = false;
                f.StepsOf("home")[1]!["blocking"] = false;
            })
            .Should().Equal(
                "check home.a: devices repeats what it inherits",
                "check home.a: refs repeats what it inherits",
                "check home.a: blocking repeats what it inherits",
                "area home, step 2: blocking repeats what it inherits");

    [Fact]
    public void NoRefsWhereNoneAreInherited_AreARepeat()
        => Validate(f => f.CheckOf("home", 1)["refs"] = new JsonArray()).Should().Equal("check home.b: refs repeats what it inherits");

    [Fact]
    public void ACommandOutsideTheListing_FailsNamingTheAllowedOnes()
        => Validate(f => f.StepsOf("session")[0]!["command"] = new JsonArray("reset"))
            .Should().Equal($"area session, step 1: [\"reset\"] is not a command a step may run {Allowed}");

    [Theory]
    [InlineData("""["unlock","mira"]""")]
    [InlineData("[\"expire-session\"]")]
    [InlineData("[]")]
    [InlineData("""["unlock",1]""")]
    [InlineData("""["expire-session",1]""")]
    [InlineData("[1]")]
    [InlineData("\"unlock\"")]
    [InlineData("null")]
    public void ACommandThatIsNoListOfTheRightArguments_Fails(string command)
        => Validate(f =>
            {
                f.Areas["session"]!["reset"]![1] = JsonNode.Parse(command);
                f.StepsOf("home")[1]!["setup"] = new JsonArray(JsonNode.Parse(command));
            })
            .Should().Equal(
                $"area session: {command} is not a command a step may run {Allowed}",
                $"area home, step 2: {command} is not a command a step may run {Allowed}");

    [Fact]
    public void ACommandWithItsArguments_Passes()
        => Validate(f => f.Areas["home"]!["setup"] = new JsonArray(new JsonArray("due", "crawl"))).Should().BeEmpty();

    [Theory]
    [InlineData("setup")]
    [InlineData("reset")]
    public void ASetupOrResetThatIsNoList_Fails(string field)
        => Validate(f => f.Areas["session"]![field] = "fast").Should().Equal($"area session: {field} is a list of commands");

    [Fact]
    public void ANullSetup_IsNone()
        => Validate(f => f.Areas["session"]!["setup"] = null).Should().BeEmpty();

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""["phone"]""")]
    [InlineData(/*lang=json,strict*/ """{"phone":"Phone","laptop":1}""")]
    [InlineData(/*lang=json,strict*/ """{"phone":"Phone","laptop":null}""")]
    public void TheIndex_NeedsItsDevices(string devices)
        => Validate(f => f.Index["devices"] = JsonNode.Parse(devices)).Should().HaveElementAt(0, "devices: an object of device id to name");

    [Fact]
    public void AGroup_NamesKnownDevices_AndIsNone()
        => Validate(f => f.Index["groups"] = JsonNode.Parse("""{ "both": ["phone", "laptop"], "phone": ["laptop"], "more": ["both", 1] }"""))
            .Should().Equal("group phone: a device has that id", "group more: unknown device both", "group more: unknown device 1");

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    public void TheIndex_NeedsItsConditions(string conditions)
        => Validate(f => f.Index["conditions"] = JsonNode.Parse(conditions)).Should().Equal("conditions: a list");

    [Theory]
    [InlineData("id", "?")]
    [InlineData("name", "dark")]
    [InlineData("set", "dark")]
    [InlineData("unset", "dark")]
    public void AConditionMissingAField_Fails(string field, string named)
        => Validate(f => f.Index["conditions"]![1]!.AsObject().Remove(field)).Should().Equal($"condition {named}: {field} is missing or not a string");

    [Fact]
    public void AConditionDeclaredTwice_Fails()
        => Validate(f => f.Index["conditions"]![1]!["id"] = "reduce-motion").Should().Equal("duplicate condition id reduce-motion");

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[1]")]
    [InlineData("""["home",1]""")]
    public void TheIndex_NeedsItsAreas(string areas)
        => Validate(f =>
            {
                f.Index["areas"] = JsonNode.Parse(areas);
                f.Areas.Clear();
            })
            .Should().HaveElementAt(0, "areas: a list of area ids");

    [Fact]
    public void AnIndexThatIsNoObject_NeedsEverything()
        => Checks.Validate(new JsonArray(), new Dictionary<string, JsonNode?>(), FakeTestbed.Commands, Cases)
            .Should().Equal("devices: an object of device id to name", "conditions: a list", "areas: a list of area ids");
}
