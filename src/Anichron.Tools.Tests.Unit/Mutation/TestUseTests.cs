using Anichron.Tools.Mutation;

namespace Anichron.Tools.Tests.Unit.Mutation;

public sealed class TestUseTests : IDisposable
{
    private readonly ScratchDirectory src = new(Path.GetTempPath(), "test-use-");

    public void Dispose() => src.Dispose();

    private void Write(string file, params string[] lines)
    {
        var path = Path.Combine(src.Path, "App.Tests.Unit", file);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, string.Join('\n', lines));
    }

    private IEnumerable<string> ReachedFrom(params string[] changed)
        => TestUse.Read(src.Path, "App").ReachedFrom(changed.Select(file => $"App.Tests.Unit/{file}")).Select(file => file["App.Tests.Unit/".Length..]);

    public static TheoryData<string> Declarations => [
        "class Helper {}",
        "internal sealed class Helper<T>(string root) : IDisposable",
        "public static partial class Helper",
        "file abstract class Helper",
        "public interface Helper",
        "internal enum Helper",
        "struct Helper",
        "public readonly ref struct Helper",
        "public unsafe struct Helper",
        "internal sealed record Helper(int A)",
        "public record class Helper;",
        "internal readonly record struct Helper(int A);",
        "[Collection(\"a\")] public sealed class Helper",
        "public delegate void Helper();",
        "internal delegate Task<int> Helper(string a);",
        "public delegate (int A, int B) Helper<T>(T a, (int, int) b);",
    ];

    [Theory]
    [MemberData(nameof(Declarations))]
    public void AFileThatNamesATopLevelType_UsesItsFile(string declaration)
    {
        Write("Support.cs", "namespace Tests;", "", declaration);
        Write("FooTests.cs", "class FooTests { object h = new Helper(); }");
        Write("BarTests.cs", "class BarTests { object h = new HelperFactory(); }");

        ReachedFrom("Support.cs").Should().Equal("FooTests.cs", "Support.cs");
        TestUse.Read(src.Path, "App").ActsUnnamed("App.Tests.Unit/Support.cs").Should().BeFalse();
    }

    [Theory]
    [InlineData("    public static int Twice(this int number) => 2 * number;")]
    [InlineData("    public static T Twice<T, TOther>(this T number) => number;")]
    [InlineData("    public static int Twice( [NotNull] this string text)")]
    public void AFileThatCallsAnExtensionMethod_UsesItsFile(string method)
    {
        Write("Support.cs", "static class Extensions", "{", method, "}");
        Write("FooTests.cs", "class FooTests { int a = 1.Twice(); }");

        ReachedFrom("Support.cs").Should().Equal("FooTests.cs", "Support.cs");
    }

    [Fact]
    public void AMemberThatIsNoExtension_IsNotFollowedByItsName()
    {
        Write("Support.cs", "class Helper", "{", "    Helper() : this(1) {}", "    int Twice(int thisOne) => Add(this, 1);", "    class Nested {}", "}");
        Write("FooTests.cs", "class FooTests { int Twice, Add, Nested; }");

        ReachedFrom("Support.cs").Should().Equal("Support.cs");
    }

    [Fact]
    public void AnAttribute_IsUsedByItsShortNameToo()
    {
        Write("SlowAttribute.cs", "sealed class SlowAttribute : Attribute;");
        Write("FooTests.cs", "[Slow] class FooTests {}");
        Write("BarTests.cs", "class BarTests { SlowAttribute a; }");

        ReachedFrom("SlowAttribute.cs").Should().Equal("BarTests.cs", "FooTests.cs", "SlowAttribute.cs");
    }

    [Fact]
    public void Use_IsFollowedThroughSupportFilesAndTestClasses_InACircleToo()
    {
        Write("Sub/Clock.cs", "class Clock { Host h; }");
        Write("Host.cs", "class Host { Clock c; }");
        Write("RoutesTests.cs", "class RoutesTests { static Host Table; }");
        Write("DocsTests.cs", "class DocsTests { object t = RoutesTests.Table; }");
        Write("OtherTests.cs", "class OtherTests {}");

        ReachedFrom("Sub/Clock.cs").Should().Equal("DocsTests.cs", "Host.cs", "RoutesTests.cs", "Sub/Clock.cs");
    }

    [Fact]
    public void SeveralChangedFiles_ReachWhatEachReaches()
    {
        Write("A.cs", "class Alpha {}");
        Write("B.cs", "class Beta {}");
        Write("FooTests.cs", "class FooTests { Alpha a; }");
        Write("BarTests.cs", "class BarTests { Beta b; }");

        ReachedFrom("B.cs", "A.cs").Should().Equal("A.cs", "B.cs", "BarTests.cs", "FooTests.cs");
    }

    [Theory]
    [InlineData("global using Tests.Helpers;")]
    [InlineData("  global  using static Tests.Helper;")]
    [InlineData("[assembly: AssemblyFixture(typeof(Helper))]")]
    [InlineData("[ module : SkipLocalsInit]")]
    [InlineData("    [ModuleInitializer]")]
    [InlineData("    extension(string text)")]
    [InlineData("    extension<T>(T value)")]
    public void AFileThatReachesOthersWithoutAName_ActsUnnamed(string line)
    {
        Write("Support.cs", "// first", line, "class Helper {}");

        TestUse.Read(src.Path, "App").ActsUnnamed("App.Tests.Unit/Support.cs").Should().BeTrue();
    }

    [Fact]
    public void AFileWithoutATopLevelType_ActsUnnamed()
    {
        Write("Support.cs", "// class Helper {}", "  class Indented {}");

        TestUse.Read(src.Path, "App").ActsUnnamed("App.Tests.Unit/Support.cs").Should().BeTrue();
    }
}
